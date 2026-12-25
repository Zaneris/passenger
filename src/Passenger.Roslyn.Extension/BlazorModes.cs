using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>Where a Blazor component runs, and the mistakes in it that only a run would show (<see cref="BlazorModes"/>).</summary>
public sealed class BlazorComponent : IExtensionWorkspaceMessageHandler<BlazorAsked, BlazorFound>
{
    public Task<BlazorFound> ExecuteAsync(BlazorAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        BlazorModes.OfAsync(context.Solution, message, cancellationToken);
}

/// <summary>A web program's components as the code shows them: which component shows which and in what render mode, from the
/// C# Razor's generator makes, so where each runs follows from every place that shows it. One shown some way not read here
/// (named by <c>typeof</c>, given a mode by an expression, of a library others may use) runs nobody knows where, and nothing
/// is said of it: a mistake is told only where every way there is leads to it.</summary>
internal sealed class BlazorModes
{
    private const string Components = "Microsoft.AspNetCore.Components.";
    private const string RenderModeAttribute = Components + "RenderModeAttribute";

    /// <summary>The components that show a program's pages, by the names a tag gives them.</summary>
    private static readonly HashSet<string> Routers = new(StringComparer.Ordinal)
    {
        Components + "Routing.Router", Components + "RouteView", Components + "Authorization.AuthorizeRouteView",
    };

    private readonly Solution solution;
    private readonly CancellationToken cancel;
    private readonly IReadOnlyList<Served> programs;

    /// <summary>Each component of the programs' projects, by its type's name.</summary>
    private readonly Dictionary<string, Component> components = new(StringComparer.Ordinal);

    private readonly HashSet<string> mentioned = new(StringComparer.Ordinal);
    private readonly Dictionary<ProjectId, HostCode> hosts = [];
    private readonly Dictionary<string, Placed> placed = new(StringComparer.Ordinal);

    /// <summary>The document of each tree read of a component.</summary>
    private readonly Dictionary<SyntaxTree, Document> documents = [];

    /// <summary>A program as the solution holds it: its project, those it reaches, and those its pages run in the browser, a
    /// client first.</summary>
    private sealed record Served(Project Program, HashSet<ProjectId> Reached, IReadOnlyList<Project> InBrowser);

    private sealed record Component(ComponentReading Code, Project Project, string Path);

    private enum Runs
    {
        Unknown,
        Static,
        Server,
        Browser,
        Auto,
    }

    /// <summary>Where a component runs, the place that sets it, and the route of a page showing it.</summary>
    private sealed record Placed(Runs Runs, BlazorPlace? SetBy = null, string? Route = null)
    {
        public static readonly Placed Unknown = new(Runs.Unknown);
    }

    private BlazorModes(Solution solution, IReadOnlyList<Served> programs, CancellationToken cancel)
    {
        this.solution = solution;
        this.programs = programs;
        this.cancel = cancel;
    }

    public static async Task<BlazorFound> OfAsync(Solution solution, BlazorAsked asked, CancellationToken cancel)
    {
        if (!asked.Path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase)
            || DocumentIdsOf(solution, asked.Path).Select(solution.GetAdditionalDocument).FirstOrDefault(static d => d is not null) is not { FilePath: { } path, Project: { } project })
        {
            return BlazorFound.Nothing;
        }
        Dictionary<string, Project> projects = new(PathNames.Comparer);
        foreach (Project each in solution.Projects)
        {
            // A project of several frameworks is read once, in the first.
            if (each.FilePath is { } file)
            {
                projects.TryAdd(file, each);
            }
        }
        ProjectDependencyGraph graph = solution.GetProjectDependencyGraph();
        List<Served> mine = [];
        foreach (BlazorProgram program in asked.Programs)
        {
            if (projects.TryGetValue(program.Project, out Project? served))
            {
                HashSet<ProjectId> reached = [served.Id, .. graph.GetProjectsThatThisProjectTransitivelyDependsOn(served.Id)];
                if (reached.Contains(project.Id))
                {
                    mine.Add(new Served(served, reached, [.. program.InBrowser.Select(b => projects.GetValueOrDefault(b)).OfType<Project>()]));
                }
            }
        }
        if (mine.Count == 0)
        {
            return BlazorFound.Nothing;
        }
        BlazorModes modes = new(solution, mine, cancel);
        await modes.ReadAsync().ConfigureAwait(false);
        return modes.components.Values.FirstOrDefault(c => c.Path == path) is { } component
            ? await modes.FoundAsync(component, OutsideShows(solution, project)).ConfigureAwait(false) : BlazorFound.Nothing;
    }

    /// <summary>Whether a desktop or mobile app of the solution shows the project's components in a web view of its own, where
    /// each is interactive.</summary>
    private static bool OutsideShows(Solution solution, Project project) =>
        solution.GetProjectDependencyGraph().GetProjectsThatTransitivelyDependOnThisProject(project.Id).Append(project.Id)
            .Select(solution.GetProject).OfType<Project>().Any(p => p.MetadataReferences.Any(r => Path.GetFileName(r.Display) is { } name
                && name.StartsWith("Microsoft.AspNetCore.Components.WebView", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Every component of the programs' projects read, and what the programs' own C# shows and registers.</summary>
    private async Task ReadAsync()
    {
        foreach (Project project in programs.SelectMany(static p => p.Reached).Distinct().Select(solution.GetProject).OfType<Project>())
        {
            HostCode host = new();
            hosts[project.Id] = host;
            foreach (Document document in project.Documents)
            {
                if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is { } root)
                {
                    host.Add(root, document);
                }
            }
            mentioned.UnionWith(host.Mentions);
            IReadOnlyDictionary<string, string> made = SymbolNames.RazorFilesOf(project);
            if (made.Count == 0)
            {
                continue;
            }
            foreach (SourceGeneratedDocument document in await project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false))
            {
                if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root)
                {
                    continue;
                }
                if (ComponentReading.Of(root) is not { } code)
                {
                    // A page's or view's code, whose component tag names what it shows by typeof.
                    mentioned.UnionWith(HostCode.MentionsIn(root));
                    continue;
                }
                mentioned.UnionWith(code.Mentions);
                if (SymbolNames.RazorFileOf(document, made) is { } path)
                {
                    documents[root.SyntaxTree] = document;
                    components[code.Name] = components.TryGetValue(code.Name, out Component? part) ? part with { Code = part.Code.With(code) } : new Component(code, project, path);
                }
            }
        }
    }

    private async Task<BlazorFound> FoundAsync(Component component, bool outside)
    {
        Placed runs = outside ? Placed.Unknown : await PlacedAsync(component.Code.Name).ConfigureAwait(false);
        List<BlazorNotSent> unsent = [];
        foreach ((string type, ExpressionSyntax mode) in component.Code.Uses.Where(static u => u.Mode is not null).Select(static u => (u.Type, u.Mode!))
            .Concat(component.Code.Mode is { } own ? [(component.Code.Name, own)] : []))
        {
            if (await KindAsync(mode).ConfigureAwait(false) is Runs.Browser or Runs.Auto && Unsent(component, type) is ({ } holder, { } client)
                && (mode == component.Code.Mode ? await OwnWrittenAsync(component, mode).ConfigureAwait(false) : Written(component, mode)) is ({ } at, { } end))
            {
                string space = client.DefaultNamespace ?? string.Empty;
                unsent.Add(new BlazorNotSent(at, end, SimpleName(type), Path.GetFileNameWithoutExtension(holder.FilePath) ?? holder.Name, components.GetValueOrDefault(type)?.Path, client.FilePath!, space, Unseeing(type, space)));
            }
        }
        List<BlazorDeadHandler> dead = [];
        if (runs.Runs == Runs.Static)
        {
            foreach (ExpressionSyntax handler in component.Code.Handlers)
            {
                if (Written(component, handler) is ({ } at, { } end))
                {
                    dead.Add(new BlazorDeadHandler(at, end, runs.Route));
                }
            }
        }
        return new BlazorFound(Said(runs), component.Code.Routes.Count > 0, unsent,
            runs.Runs is Runs.Browser or Runs.Auto ? await UnregisteredAsync(component).ConfigureAwait(false) : [],
            dead, dead.Count > 0 ? await WouldRunAsync(component).ConfigureAwait(false) : null, DirectivesLine(component));
    }

    /// <summary>The components showing one that do not use a namespace, each by the line a directive of theirs goes on.</summary>
    private IReadOnlyList<BlazorPlace> Unseeing(string type, string space) => space.Length == 0 ? [] :
        [.. components.Values.Where(c => c.Code.Name != type && c.Code.Uses.Any(u => u.Type == type) && !c.Code.Usings.Contains(space) && !c.Code.Name.StartsWith($"{space}.", StringComparison.Ordinal))
            .Select(c => new BlazorPlace(c.Path, new Place(DirectivesLine(c), 0)))];

    /// <summary>The line under a component's own routes and usings; the first where it has none.</summary>
    private int DirectivesLine(Component component) => component.Code.Directives.Select(d => Written(component, d) is ({ } at, _) ? at.Line + 1 : 0).DefaultIfEmpty(0).Max();

    /// <summary>Where a component runs as it is told: one of a program with no interactive component at all, or of an app that
    /// runs whole in the browser, is not, as every component there runs alike.</summary>
    private BlazorMode? Said(Placed runs) => runs.Runs switch
    {
        Runs.Server => new BlazorMode(BlazorRuns.Server, runs.SetBy),
        Runs.Browser when runs.SetBy is not null => new BlazorMode(BlazorRuns.Browser, runs.SetBy),
        Runs.Auto => new BlazorMode(BlazorRuns.Auto, runs.SetBy),
        Runs.Static when components.Values.Any(static c => c.Code.Mode is not null || c.Code.Uses.Any(static u => u.Mode is not null)) => new BlazorMode(BlazorRuns.Static, null),
        _ => null,
    };

    /// <summary>Where a component runs: in the mode it gives itself, else where every place that shows it says alike.</summary>
    private async Task<Placed> PlacedAsync(string name)
    {
        if (placed.TryGetValue(name, out Placed? known))
        {
            return known;
        }
        // Shown by what it shows itself: that way round says nothing of its own.
        placed[name] = Placed.Unknown;
        return placed[name] = await PlacingAsync(name).ConfigureAwait(false);
    }

    private async Task<Placed> PlacingAsync(string name)
    {
        if (!components.TryGetValue(name, out Component? component) || await TypeOfAsync(component).ConfigureAwait(false) is not { } type)
        {
            return Placed.Unknown;
        }
        if (component.Code.Mode is { } own)
        {
            return new Placed(await KindAsync(own).ConfigureAwait(false), await OwnWrittenAsync(component, own).ConfigureAwait(false) is ({ } at, _) ? new BlazorPlace(component.Path, at) : null);
        }
        if (GivesItselfMode(type) || mentioned.Contains(SimpleName(name)) || !IsPrograms(component.Project))
        {
            return Placed.Unknown;
        }
        List<Placed> ways = [];
        foreach (Component parent in components.Values)
        {
            foreach (ComponentUse use in parent.Code.Uses.Where(u => u.Type == name))
            {
                ways.Add(use.Within ? Placed.Unknown : use.Mode is { } mode ? new Placed(await KindAsync(mode).ConfigureAwait(false), PlaceOf(parent, mode))
                    : parent.Code.Name == name ? Placed.Unknown : await PlacedAsync(parent.Code.Name).ConfigureAwait(false));
            }
        }
        foreach (HostCode host in hosts.Values)
        {
            if (host.Roots.Contains(SimpleName(name)))
            {
                ways.Add(new Placed(Runs.Static));
            }
            if (host.InBrowserRoots.Contains(SimpleName(name)))
            {
                ways.Add(new Placed(Runs.Browser));
            }
        }
        if (component.Code.Routes is [var route, ..])
        {
            Component[] routers = [.. components.Values.Where(static c => c.Code.Uses.Any(static u => Routers.Contains(u.Type)))];
            if (routers.Length == 0)
            {
                return Placed.Unknown;
            }
            foreach (Component router in routers)
            {
                Placed shown = await PlacedAsync(router.Code.Name).ConfigureAwait(false);
                // What a static page shows is static there, whichever page is asked for.
                ways.Add(shown.Runs == Runs.Static ? shown with { Route = route } : shown);
            }
        }
        return ways is [var first, ..] && ways.All(w => w.Runs == first.Runs) && first.Runs != Runs.Unknown && !hosts.Values.Any(static h => h.InteractiveOtherwise)
            ? first with { Route = ways.Select(static w => w.Route).FirstOrDefault(static r => r is not null) } : Placed.Unknown;
    }

    /// <summary>Whether a project is a program of those asked about, or a client one serves: no code outside the solution shows
    /// its components, as another's may a library's.</summary>
    private bool IsPrograms(Project project) => programs.Any(p => p.Program.Id == project.Id || p.InBrowser is [var client, ..] && client.Id == project.Id);

    /// <summary>Whether a component's class, or one it derives from, is given a render mode by an attribute.</summary>
    private static bool GivesItselfMode(INamedTypeSymbol type)
    {
        for (INamedTypeSymbol? at = type; at is not null; at = at.BaseType)
        {
            foreach (AttributeData attribute in at.GetAttributes())
            {
                for (INamedTypeSymbol? of = attribute.AttributeClass; of is not null; of = of.BaseType)
                {
                    if (of.ToDisplayString() == RenderModeAttribute)
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private async Task<INamedTypeSymbol?> TypeOfAsync(Component component) =>
        await component.Project.GetCompilationAsync(cancel).ConfigureAwait(false) is { } compilation ? compilation.Assembly.GetTypeByMetadataName(component.Code.Name) : null;

    /// <summary>The mode an expression gives where the compiler binds it to one of Blazor's own; unknown for any other, one a
    /// condition or a member of the person's own decides too.</summary>
    private async Task<Runs> KindAsync(ExpressionSyntax mode)
    {
        while (mode is ParenthesizedExpressionSyntax inside)
        {
            mode = inside.Expression;
        }
        if (await ModelAsync(mode).ConfigureAwait(false) is not { } model)
        {
            return Runs.Unknown;
        }
        string? named = mode is BaseObjectCreationExpressionSyntax ? model.GetTypeInfo(mode, cancel).Type?.ToDisplayString()
            : model.GetSymbolInfo(mode, cancel).Symbol is IPropertySymbol { IsStatic: true } property ? property.ToDisplayString() : null;
        return named switch
        {
            Components + "Web.RenderMode.InteractiveServer" or Components + "Web.InteractiveServerRenderMode" => Runs.Server,
            Components + "Web.RenderMode.InteractiveWebAssembly" or Components + "Web.InteractiveWebAssemblyRenderMode" => Runs.Browser,
            Components + "Web.RenderMode.InteractiveAuto" or Components + "Web.InteractiveAutoRenderMode" => Runs.Auto,
            _ => Runs.Unknown,
        };
    }

    /// <summary>The compiler's binding of the tree a part of a component is in.</summary>
    private Task<SemanticModel?> ModelAsync(SyntaxNode node) => documents[node.SyntaxTree].GetSemanticModelAsync(cancel);

    /// <summary>Where a part of a component's code is written in its Razor file.</summary>
    private (Place At, Place End)? Written(Component component, SyntaxNode node) =>
        PlacesIn(node.SyntaxTree, node.SyntaxTree.GetText(cancel), node.Span, component.Path, razor: true, cancel);

    /// <summary>Where a component writes its own mode, which the generator maps to no line: the one line of its file with
    /// <c>@rendermode</c> and that mode; null where none, or more than one, is it.</summary>
    private async Task<(Place At, Place End)?> OwnWrittenAsync(Component component, ExpressionSyntax mode)
    {
        if (Written(component, mode) is { } mapped)
        {
            return mapped;
        }
        if (DocumentIdsOf(solution, component.Path).Select(solution.GetAdditionalDocument).FirstOrDefault(static d => d is not null) is not { } razor)
        {
            return null;
        }
        string said = mode.ToString();
        (Place, Place)[] lines = [.. (await razor.GetTextAsync(cancel).ConfigureAwait(false)).Lines.Select(line => (line.LineNumber, Text: line.ToString()))
            .Where(line => line.Text.TrimStart().StartsWith("@rendermode ", StringComparison.Ordinal) && line.Text.Contains(said, StringComparison.Ordinal))
            .Select(line => (line.LineNumber, At: line.Text.IndexOf(said, StringComparison.Ordinal)))
            .Select(line => (new Place(line.LineNumber, line.At), new Place(line.LineNumber, line.At + said.Length)))];
        return lines is [var only] ? only : null;
    }

    private BlazorPlace? PlaceOf(Component component, ExpressionSyntax mode) => Written(component, mode) is ({ } at, _) ? new BlazorPlace(component.Path, at) : null;

    /// <summary>The project a component given a mode of the browser's is in, whose code no program sends there, and the client
    /// that would; null where one does, or where it is no project's of the solution.</summary>
    private (Project Holder, Project Client)? Unsent(Component shows, string type)
    {
        if (!components.TryGetValue(type, out Component? shown) || programs.Any(p => p.InBrowser.Any(b => b.Id == shown.Project.Id))
            || programs.FirstOrDefault(p => p.InBrowser is [{ FilePath: not null }, ..] && p.Reached.Contains(shows.Project.Id)) is not { } program)
        {
            return null;
        }
        // A client may take the built assembly itself.
        return programs.SelectMany(static p => p.InBrowser).Any(p => p.MetadataReferences.Any(r => string.Equals(Path.GetFileNameWithoutExtension(r.Display), shown.Project.AssemblyName, StringComparison.OrdinalIgnoreCase)))
            ? null : (shown.Project, program.InBrowser[0]);
    }

    /// <summary>The services of the person's own a component run in the browser injects that no client registers: told only
    /// where every call given the client's services is read, or is one of Microsoft's, which know no type of theirs.</summary>
    private async Task<IReadOnlyList<BlazorUnregistered>> UnregisteredAsync(Component component)
    {
        if (component.Code.Injects.Count == 0)
        {
            return [];
        }
        Served[] serving = [.. programs.Where(p => p.InBrowser.Any(b => b.Id == component.Project.Id))];
        if (serving.Select(static p => p.InBrowser[0]).DistinctBy(static p => p.Id).ToArray() is not [{ FilePath: { } client } first]
            || hosts.GetValueOrDefault(first.Id)?.Builds is not { } builds)
        {
            return [];
        }
        RegisteredServices registered = new();
        foreach (Project sent in serving.SelectMany(static p => p.InBrowser).DistinctBy(static p => p.Id))
        {
            foreach (Document document in sent.Documents)
            {
                if (await registered.AddAsync(document, solution, cancel).ConfigureAwait(false) is false)
                {
                    return [];
                }
            }
        }
        List<BlazorUnregistered> found = [];
        foreach (PropertyDeclarationSyntax inject in component.Code.Injects)
        {
            if ((await ModelAsync(inject).ConfigureAwait(false))?.GetDeclaredSymbol(inject, cancel) is not IPropertySymbol { Type: INamedTypeSymbol { NullableAnnotation: not NullableAnnotation.Annotated } service } property
                || property.GetAttributes().Any(static a => a.NamedArguments.Length > 0) || solution.GetProject(service.ContainingAssembly) is null || registered.Has(service)
                || Written(component, inject.Type) is not ({ } at, { } end))
            {
                continue;
            }
            found.Add(new BlazorUnregistered(at, end, service.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat), client, builds));
        }
        return found;
    }

    /// <summary>The mode that would make a static component interactive, as its own code names it: one its program turns on and
    /// its project's place allows; null where it turns on none, or where the component takes markup, which no mode carries.</summary>
    private async Task<string?> WouldRunAsync(Component component)
    {
        if (await TypeOfAsync(component).ConfigureAwait(false) is not { } type
            || type.GetMembers().OfType<IPropertySymbol>().Any(static p => p.Type.Name == "RenderFragment")
            || await ModelAsync(component.Code.Handlers[0]).ConfigureAwait(false) is not { } model)
        {
            return null;
        }
        bool sent = programs.Any(p => p.InBrowser.Any(b => b.Id == component.Project.Id));
        bool server = hosts.Values.Any(static h => h.TurnsOnServer);
        bool browser = sent && hosts.Values.Any(static h => h.TurnsOnBrowser);
        string? mode = server && browser ? "InteractiveAuto" : browser ? "InteractiveWebAssembly" : server ? "InteractiveServer" : null;
        if (mode is null)
        {
            return null;
        }
        int at = component.Code.Handlers[0].SpanStart;
        return model.LookupSymbols(at, name: mode).Any(static s => s is IPropertySymbol) ? mode
            : model.LookupNamespacesAndTypes(at, name: "RenderMode").Any(static s => s.ToDisplayString() == Components + "Web.RenderMode") ? $"RenderMode.{mode}"
            : $"{Components}Web.RenderMode.{mode}";
    }

    /// <summary>A type's own name, of its metadata name.</summary>
    private static string SimpleName(string metadata)
    {
        string name = metadata[(metadata.LastIndexOf('.') + 1)..];
        return name.IndexOf('`') is int arity and >= 0 ? name[..arity] : name;
    }
}
