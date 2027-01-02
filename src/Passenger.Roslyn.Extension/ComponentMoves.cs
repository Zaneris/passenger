using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>What follows Razor components and pages moved to other folders (<see cref="ComponentMoves"/>), asked before they move.</summary>
public sealed class ComponentsMoved : IExtensionWorkspaceMessageHandler<ComponentsMoving, ComponentsFollow>
{
    public Task<ComponentsFollow> ExecuteAsync(ComponentsMoving message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        ComponentMoves.FollowAsync(context.Solution, message, cancellationToken);
}

/// <summary>A component's namespace is its folder's, so moving its file moves its class: the files that name it are given a
/// using of where it is now, its code-behind the namespace, and the file itself the usings its old folder gave it and its
/// new one does not. Read from the C# Razor's generator makes, before the move. The namespace a folder gives is worked out
/// as Razor works it out, and only trusted where that gives the one the component has now.</summary>
internal sealed partial class ComponentMoves
{
    /// <summary>A Razor file of a project, the code made of it, and where it goes: its own path where it stays.</summary>
    private sealed record RazorFile(AdditionalDocument Document, SourceText Text, string Path, string To, Project Project, Project Target, List<SourceGeneratedDocument> Made);

    /// <summary>A component's class moved: the namespace it leaves and the one it comes to.</summary>
    private sealed record Moved(INamedTypeSymbol Type, RazorFile File, string From, string Space);

    /// <summary>The usings a Razor file has in scope, plain ones by namespace, static ones by type and an alias with what it is
    /// ("Item = Shop.Stock.Item"), and the namespace it is in.</summary>
    private sealed record Scope(IReadOnlySet<string> Usings, string Space)
    {
        public bool Has(string payload) => Usings.Contains(payload) || !payload.StartsWith(Static, StringComparison.Ordinal) && TypeMoves.Visible(payload, Space);
    }

    private const string Static = "static ";
    private const string Is = " = ";
    private const string ImportsName = "_Imports.razor";

    /// <summary>The namespace Razor puts a page's class in where nothing gives one.</summary>
    private const string PagesSpace = "AspNetCoreGeneratedDocument";

    private readonly Solution solution;
    private readonly IReadOnlyList<(string From, string To)> moves;

    /// <summary>Whether they are copied: what is copied follows as if moved, and nothing else changes.</summary>
    private readonly bool copies;
    private readonly CancellationToken cancel;
    private readonly Dictionary<string, RazorFile> files = new(PathNames.Comparer);

    /// <summary>The classes moved, by their full names as they are.</summary>
    private readonly Dictionary<string, Moved> moved = new(StringComparer.Ordinal);

    /// <summary>What the C# aliases and static usings of classes moved name once they are, each by its file and as written.</summary>
    private readonly Dictionary<(DocumentId File, string Using), TypeSyntax> aliases = [];

    private readonly List<UseLeft> left = [];

    /// <summary>What each file moved to another project names that the project does not reach.</summary>
    private readonly Dictionary<RazorFile, SortedSet<string>> absent = [];

    private readonly Dictionary<ProjectId, IReadOnlySet<string>> reached = [];
    private readonly Dictionary<DocumentId, RazorEdits> edits = [];

    private ComponentMoves(Solution solution, ComponentsMoving asked, CancellationToken cancel)
    {
        this.solution = solution;
        this.cancel = cancel;
        moves = [.. asked.Moves.Select(m => (m.From, m.To))];
        copies = asked.Copies;
    }

    public static async Task<ComponentsFollow> FollowAsync(Solution solution, ComponentsMoving asked, CancellationToken cancel)
    {
        ComponentMoves following = new(solution, asked, cancel);
        await following.ReadAsync().ConfigureAwait(false);
        return following.files.Values.Any(static f => f.To != f.Path) ? await following.FollowedAsync().ConfigureAwait(false) : ComponentsFollow.Nothing;
    }

    /// <summary>The solution's projects, one of several frameworks as its first.</summary>
    private IEnumerable<Project> Projects => solution.Projects.Where(static p => p.FilePath is not null).DistinctBy(static p => p.FilePath!, PathNames.Comparer);

    /// <summary>Every Razor file of the solution with the code made of it,
    /// and the classes whose namespace the moves change.</summary>
    private async Task ReadAsync()
    {
        Project[] projects = [.. Projects];
        foreach (Project project in projects)
        {
            IReadOnlyDictionary<string, string> razors = SymbolNames.RazorFilesOf(project);
            if (razors.Count == 0)
            {
                continue;
            }
            foreach (AdditionalDocument document in project.AdditionalDocuments.Where(static d => RazorFiles.Is(d.FilePath)))
            {
                string to = PathNames.AfterMoves(document.FilePath!, moves);
                files.TryAdd(document.FilePath!, new RazorFile(document, await document.GetTextAsync(cancel).ConfigureAwait(false), document.FilePath!, to, project,
                    to == document.FilePath ? project : HolderOf(projects, to) ?? project, []));
            }
            foreach (SourceGeneratedDocument made in await project.GetSourceGeneratedDocumentsAsync(cancel).ConfigureAwait(false))
            {
                if (SymbolNames.RazorFileOf(made, razors) is { } path)
                {
                    files[path].Made.Add(made);
                }
            }
        }
        foreach (RazorFile file in files.Values.Where(static f => f.To != f.Path && f.Path.EndsWith(RazorFiles.Component, StringComparison.OrdinalIgnoreCase) && !IsImports(f.Path)))
        {
            await MoveAsync(file).ConfigureAwait(false);
        }
    }

    private async Task MoveAsync(RazorFile file)
    {
        foreach (SourceGeneratedDocument made in file.Made)
        {
            if (await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root || ComponentReading.Of(root) is not { } code
                || (await file.Project.GetCompilationAsync(cancel).ConfigureAwait(false))?.Assembly.GetTypeByMetadataName(code.Name) is not { } type)
            {
                continue;
            }
            string from = Interfaces.Namespace(type);
            if (SpaceOf(file, moving: false) != from)
            {
                left.Add(new UseLeft(file.Path, new Place(0, 0), Wordings.ComponentMoveUnread(type.Name)));
                return;
            }
            moved[FullName(type)] = new Moved(type, file, from, SpaceOf(file, moving: true));
            return;
        }
    }

    /// <summary>The project a path is in, by its folder: the nearest above it.</summary>
    private static Project? HolderOf(IEnumerable<Project> projects, string path) =>
        projects.Where(p => PathNames.IsUnder(path, Path.GetDirectoryName(p.FilePath!)!)).MaxBy(static p => Path.GetDirectoryName(p.FilePath!)!.Length);

    private static bool IsImports(string path) =>
        Path.GetFileName(path) is { } name && (name.Equals(ImportsName, StringComparison.OrdinalIgnoreCase) || name.Equals(PageImportsName, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the file is called whose lines reach a Razor file from the folders over it.</summary>
    private static string ImportsNameOf(RazorFile file) => IsPage(file.Path) ? PageImportsName : ImportsName;

    /// <summary>The namespace a Razor file gives its class, now or once moved: its own <c>@namespace</c>, else that of the
    /// nearest file of imports giving one with the folders below it, else its project's root namespace with the folders below
    /// the project's, which a page does not take.</summary>
    private string SpaceOf(RazorFile file, bool moving)
    {
        if (SpaceIn(file.Text) is { } own)
        {
            return own;
        }
        string folder = Path.GetDirectoryName(moving ? file.To : file.Path)!;
        Project project = moving ? file.Target : file.Project;
        foreach ((string at, RazorFile imports) in ImportsOver(file, moving))
        {
            if (SpaceIn(imports.Text) is { } space)
            {
                return Below(space, at, folder);
            }
        }
        return IsPage(file.Path) ? PagesSpace : Below(RootOf(project), Path.GetDirectoryName(project.FilePath!)!, folder);
    }

    /// <summary>The _Imports.razor files that reach a component, or the _ViewImports.cshtml files a page, the nearest first, each
    /// with its folder, now or once moved.</summary>
    private IEnumerable<(string Folder, RazorFile File)> ImportsOver(RazorFile file, bool moving) =>
        FilesOver(file, path => Path.GetFileName(path).Equals(ImportsNameOf(file), StringComparison.OrdinalIgnoreCase), moving);

    /// <summary>The Razor files of a name in a file's folder and those over it in its project, the nearest first.</summary>
    private IEnumerable<(string Folder, RazorFile File)> FilesOver(RazorFile file, Func<string, bool> named, bool moving)
    {
        string folder = Path.GetDirectoryName(moving ? file.To : file.Path)!;
        string top = Path.GetDirectoryName((moving ? file.Target : file.Project).FilePath!)!;
        return files.Values.Where(f => named(f.Path)).Select(f => (Folder: Path.GetDirectoryName(moving ? f.To : f.Path)!, File: f))
            .Where(f => PathNames.Within(folder, f.Folder) && PathNames.Within(f.Folder, top)).OrderByDescending(static f => f.Folder.Length);
    }

    /// <summary>A project's root namespace as its build gives it to Razor.</summary>
    private static string RootOf(Project project) =>
        project.AnalyzerOptions.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue("build_property.RootNamespace", out string? given) && given is { Length: > 0 } ? given
        : project.DefaultNamespace is { Length: > 0 } root ? root : project.AssemblyName;

    private static string? SpaceIn(SourceText text) => Written(text).Select(static l => NamespaceLine().Match(l.ToString())).LastOrDefault(static m => m.Success)?.Groups[1].Value;

    /// <summary>A namespace with the folders from one down to another after it, each made an identifier as Razor makes it.</summary>
    private static string Below(string space, string from, string to) => PathNames.Same(from, to) || PathNames.Relative(to, from) is not { } below ? space
        : string.Join('.', below.Split('/', '\\').Select(Identifier).Prepend(space));

    private static string Identifier(string folder)
    {
        string name = string.Concat(folder.Select(static c => SyntaxFacts.IsIdentifierPartCharacter(c) ? c : '_'));
        return name.Length > 0 && !SyntaxFacts.IsIdentifierStartCharacter(name[0]) ? "_" + name : name;
    }

    private static string FullName(INamedTypeSymbol type) => Interfaces.Namespace(type) is { Length: > 0 } space ? $"{space}.{type.MetadataName}" : type.MetadataName;

    private async Task<ComponentsFollow> FollowedAsync()
    {
        Dictionary<string, IReadOnlyList<string>> gone = await GoneAsync().ConfigureAwait(false);
        Solution after = await WithCodeAsync(gone).ConfigureAwait(false);
        foreach (RazorFile file in files.Values.Where(f => !copies || f.To != f.Path))
        {
            await FollowRazorAsync(file, gone).ConfigureAwait(false);
        }
        after = await WithConventionsAsync(after).ConfigureAwait(false);
        foreach ((DocumentId id, RazorEdits written) in edits)
        {
            after = after.WithAdditionalDocumentText(id, written.Changed());
        }
        IReadOnlyList<FileChange> changes = (await Changes.BetweenAsync(solution, after, cancel).ConfigureAwait(false)).Changes;
        List<TextHeld> texts = [];
        foreach (FileChange change in changes)
        {
            texts.Add(new TextHeld(change.Path, await DocumentTexts.HashOfAsync(solution, change.Path, cancel).ConfigureAwait(false)));
        }
        return new ComponentsFollow(changes, texts, left,
            [.. absent.Select(static a => new ComponentLacks(Path.GetFileNameWithoutExtension(a.Key.Path), Path.GetFileNameWithoutExtension(a.Key.Target.FilePath!), [.. a.Value]))], gave, warned);
    }

    /// <summary>The namespaces the moves leave with no type in them or below, which a using would then name in vain, each with
    /// those its classes come to.</summary>
    private async Task<Dictionary<string, IReadOnlyList<string>>> GoneAsync()
    {
        Dictionary<string, IReadOnlyList<string>> gone = new(StringComparer.Ordinal);
        // Razor makes a class of an _Imports.razor and of a page as well, which goes with its folder and which nothing names.
        HashSet<string> imports = new(files.Values.Where(static f => f.To != f.Path && IsImports(f.Path)).Select(f => $"{SpaceOf(f, moving: false)}.{Path.GetFileNameWithoutExtension(f.Path)}"), StringComparer.Ordinal);
        foreach (RazorFile page in files.Values.Where(static f => f.To != f.Path && IsPage(f.Path)))
        {
            foreach (SourceGeneratedDocument made in page.Made)
            {
                imports.UnionWith((await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!.DescendantNodes().OfType<ClassDeclarationSyntax>().Take(1).Select(c => $"{SpaceOf(page, moving: false)}.{c.Identifier.ValueText}"));
            }
        }
        foreach (IGrouping<string, Moved> leaving in moved.Values.Where(m => !copies && m.From.Length > 0 && m.From != m.Space).GroupBy(static m => m.From, StringComparer.Ordinal))
        {
            bool stands = false;
            foreach (Project project in solution.Projects)
            {
                stands |= TypeMoves.Namespace(await project.GetCompilationAsync(cancel).ConfigureAwait(false), leaving.Key) is { } space && Holds(space);
            }
            if (!stands && !moved.Values.Any(m => TypeMoves.Visible(leaving.Key, m.Space)))
            {
                gone[leaving.Key] = [.. leaving.Select(static m => m.Space).Distinct(StringComparer.Ordinal)];
            }
        }
        return gone;

        bool Holds(INamespaceSymbol space) => space.GetTypeMembers().Any(t => !moved.ContainsKey(FullName(t)) && !imports.Contains(FullName(t))) || space.GetNamespaceMembers().Any(Holds);
    }

    /// <summary>The usings in scope of a Razor file now, or once the moves are made: its own, its folders' and those Razor gives
    /// every file.</summary>
    private async Task<Scope> ScopeAsync(RazorFile file, bool moving, Dictionary<string, IReadOnlyList<string>> gone)
    {
        HashSet<string> usings = new(StringComparer.Ordinal);
        foreach (SourceGeneratedDocument made in file.Made)
        {
            foreach (UsingDirectiveSyntax given in Usings((await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!))
            {
                bool written = (await MadeCode.SourceOfAsync(solution, made, given.NamespaceOrType.Span, cancel).ConfigureAwait(false))?.File is not null;
                if (!written)
                {
                    usings.Add(Payload(given));
                }
            }
        }
        foreach (SourceText text in ImportsOver(file, moving).Select(static f => f.File.Text).Append(file.Text))
        {
            foreach (Match line in Written(text).Select(static l => UsingLine().Match(l.ToString())).Where(static m => m.Success))
            {
                usings.UnionWith(moving ? After(PayloadOf(line), gone) : [PayloadOf(line)]);
            }
        }
        return new Scope(usings, SpaceOf(file, moving));
    }

    private static IEnumerable<UsingDirectiveSyntax> Usings(SyntaxNode root) =>
        root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<UsingDirectiveSyntax>();

    private static string Payload(UsingDirectiveSyntax given) =>
        PayloadOf(!given.StaticKeyword.IsKind(SyntaxKind.None), given.Alias?.Name.Identifier.ValueText, given.NamespaceOrType.ToString());

    private static string PayloadOf(Match line) => PayloadOf(line.Groups[1].Success, line.Groups[2].Success ? line.Groups[2].Value : null, line.Groups[3].Value);

    private static string PayloadOf(bool isStatic, string? alias, string target) =>
        (isStatic ? Static : string.Empty) + (alias is null ? string.Empty : alias + Is) + target.Replace("global::", string.Empty, StringComparison.Ordinal);

    /// <summary>What a using names, after the word or the alias before it.</summary>
    private static int TargetOf(string payload) => payload.IndexOf(Is, StringComparison.Ordinal) is >= 0 and int at ? at + Is.Length : payload.StartsWith(Static, StringComparison.Ordinal) ? Static.Length : 0;

    /// <summary>A using as it reads once the moves are made: of a namespace now gone, those its classes come to; an alias or a
    /// static one of a class moved, or of what is in it, the same of the class where it comes to.</summary>
    private IReadOnlyList<string> After(string payload, Dictionary<string, IReadOnlyList<string>> gone)
    {
        int at = TargetOf(payload);
        string target = payload[at..];
        if (at == 0)
        {
            return gone.GetValueOrDefault(target) ?? [payload];
        }
        if (gone.GetValueOrDefault(target) is [var one])
        {
            return [payload[..at] + one];
        }
        foreach (Moved each in moved.Values.Where(static m => m.From != m.Space))
        {
            string was = Joined(each.From, each.Type.Name);
            if (target.StartsWith(was, StringComparison.Ordinal) && (target.Length == was.Length || target[was.Length] is '.' or '<'))
            {
                return [payload[..at] + Joined(each.Space, each.Type.Name) + target[was.Length..]];
            }
        }
        return [payload];
    }

    private static string Joined(string space, string name) => space.Length > 0 ? $"{space}.{name}" : name;

    /// <summary>A Razor file's names of the classes moved made to find them, a name written whole by its new namespace and any
    /// other by a using; a file moved itself also given the usings of what it names that its new folder does not.</summary>
    private async Task FollowRazorAsync(RazorFile file, Dictionary<string, IReadOnlyList<string>> gone)
    {
        HashSet<string> needed = new(StringComparer.Ordinal);
        bool moves = file.To != file.Path;
        IReadOnlyList<Imported> carried = moves && !IsImports(file.Path) && !IsPageStart(file.Path) ? await CarriedAsync(file).ConfigureAwait(false) : [];
        if (moves && IsPage(file.Path) && !IsImports(file.Path) && !IsPageStart(file.Path))
        {
            SayStarts(file);
        }
        Scope? was = moves ? await ScopeAsync(file, moving: false, gone).ConfigureAwait(false) : null;
        foreach (SourceGeneratedDocument made in file.Made)
        {
            SyntaxNode root = (await made.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            await WithoutGoneAsync(made, root, gone).ConfigureAwait(false);
            if (!moves && !moved.Values.Any(m => m.From != m.Space && root.DescendantTokens().Any(t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == m.Type.Name)))
            {
                continue;
            }
            SemanticModel model = (await made.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
            foreach (SimpleNameSyntax name in root.DescendantNodes().OfType<SimpleNameSyntax>())
            {
                if (name.FirstAncestorOrSelf<UsingDirectiveSyntax>() is not null)
                {
                    continue;
                }
                if (AliasOf(model, name) is { } alias)
                {
                    if (was?.Has(alias) == true)
                    {
                        needed.Add(alias);
                    }
                    continue;
                }
                // A page's class is named by no one but the code made of it, whose names of it go with it.
                if (Named(model.GetSymbolInfo(name, cancel).Symbol) is not { } named || IsPage(file.Path) && named.Type.DeclaringSyntaxReferences.Any(r => r.SyntaxTree.FilePath == root.SyntaxTree.FilePath))
                {
                    continue;
                }
                Moved? follows = moved.GetValueOrDefault(FullName(named.Type));
                if (await IsAbsentAsync(file, named.Type, follows).ConfigureAwait(false))
                {
                    continue;
                }
                (AdditionalDocument File, SourceText Text, TextSpan Span)? source = await MadeCode.SourceOfAsync(solution, made, name.Span, cancel).ConfigureAwait(false);
                if (source is { } other && other.File.Id != file.Document.Id)
                {
                    // An imports file's own name, found as that file is, but on a line the file is to have itself now.
                    int line = other.Text.Lines.GetLineFromPosition(other.Span.Start).LineNumber;
                    if (named.Payload is { } brought && was?.Has(brought) == true && Bare(name) && carried.Any(c => c.File.Document.Id == other.File.Id && c.Line == line))
                    {
                        needed.Add(brought);
                    }
                    continue;
                }
                bool written = source is not null;
                if (follows is not null && follows.From != follows.Space && !SymbolEqualityComparer.Default.Equals(named.Type, OwnType(file)))
                {
                    if (!Sees(file.Target, follows.File.Target))
                    {
                        left.Add(new UseLeft(file.Path, new Place(0, 0), Wordings.ComponentOutOfReach(follows.Type.Name, follows.File.Target.AssemblyName, file.Target.AssemblyName)));
                        continue;
                    }
                    if (written ? await WrittenWholeAsync(made, model, name, follows).ConfigureAwait(false) : TagsWhole(file, follows))
                    {
                        continue;
                    }
                    needed.Add(follows.Space);
                }
                else if (was is not null && named.Payload is { } payload && was.Has(payload) && (!written && !IsPage(file.Path) || Bare(name)))
                {
                    if (!await IsHiddenAsync(file, named.Type, model.GetSymbolInfo(name, cancel).Symbol).ConfigureAwait(false))
                    {
                        needed.Add(payload);
                    }
                    else if (source is { } own)
                    {
                        EditsOf(file).Replace(new TextSpan(own.Span.Start, 0), Interfaces.Namespace(named.Type) + ".");
                    }
                }
            }
        }
        // A page's own lines of tag helpers run after those its folders gave it, and still do.
        int helpers = DirectivesIn(file).Where(static d => d.Kind is AddHelper or RemoveHelper).Select(static d => d.Line).DefaultIfEmpty(-1).First();
        foreach (Imported line in carried)
        {
            EditsOf(file).Give(line.Written, line.Kind is AddHelper or RemoveHelper && helpers >= 0 ? helpers : null);
        }
        if (carried.Count > 0)
        {
            gave.Add(new ImportsGave(file.Path, [.. carried.Select(static c => c.Written)]));
        }
        if (needed.Count == 0)
        {
            return;
        }
        Scope now = await ScopeAsync(file, moving: true, gone).ConfigureAwait(false);
        foreach (string payload in needed.Where(static p => p.Length > 0).SelectMany(p => After(p, gone)).Distinct(StringComparer.Ordinal).Where(p => !now.Has(p))
            .OrderBy(static p => p.Contains(Is, StringComparison.Ordinal)).ThenBy(static p => p, StringComparer.Ordinal))
        {
            EditsOf(file).Use(payload);
        }
    }

    /// <summary>Whether another type of a type's name stands in the namespace a file comes to, which its bare name would then mean
    /// whatever its usings: a page's <c>@model EditModel</c> among another folder's pages.</summary>
    private async Task<bool> IsHiddenAsync(RazorFile file, INamedTypeSymbol type, ISymbol? named)
    {
        string space = SpaceOf(file, moving: true);
        return named is INamedTypeSymbol or IMethodSymbol { MethodKind: MethodKind.Constructor } && Interfaces.Namespace(type) != space && !moved.ContainsKey(Joined(space, type.MetadataName))
            && (await file.Target.GetCompilationAsync(cancel).ConfigureAwait(false))?.GetTypeByMetadataName(Joined(space, type.MetadataName)) is not null;
    }

    /// <summary>Whether a type a file names is out of reach of the other project the file comes to, kept to be said.</summary>
    private async Task<bool> IsAbsentAsync(RazorFile file, INamedTypeSymbol type, Moved? follows)
    {
        if (file.Target.Id == file.Project.Id || follows?.File.Target.Id == file.Target.Id || type.ContainingAssembly is not { } assembly
            || await file.Target.GetCompilationAsync(cancel).ConfigureAwait(false) is not { } there)
        {
            return false;
        }
        if (!reached.TryGetValue(file.Target.Id, out IReadOnlySet<string>? names))
        {
            reached[file.Target.Id] = names = new HashSet<string>(there.ReferencedAssemblyNames.Select(static a => a.Name).Append(there.Assembly.Name), StringComparer.Ordinal);
        }
        if (names.Contains(assembly.Name))
        {
            return false;
        }
        if (!absent.TryGetValue(file, out SortedSet<string>? lacking))
        {
            absent[file] = lacking = new SortedSet<string>(StringComparer.Ordinal);
        }
        lacking.Add(type.Name);
        return true;
    }

    /// <summary>The using that gives the alias a name is; null for any other name.</summary>
    private string? AliasOf(SemanticModel model, SimpleNameSyntax name) =>
        name is IdentifierNameSyntax bare && model.GetAliasInfo(bare, cancel)?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax(cancel) is UsingDirectiveSyntax given ? Payload(given) : null;

    private INamedTypeSymbol? OwnType(RazorFile file) => moved.Values.FirstOrDefault(m => m.File == file)?.Type;

    /// <summary>The type a name stands for with the using that brings it: the namespace of a type or of an extension method's
    /// class, or a static using of the type a bare static member is of; null for a name that needs none.</summary>
    private static (INamedTypeSymbol Type, string? Payload)? Named(ISymbol? symbol) => symbol switch
    {
        INamedTypeSymbol { TypeKind: not TypeKind.Error, ContainingType: null } type => (type.OriginalDefinition, Interfaces.Namespace(type)),
        IMethodSymbol { MethodKind: MethodKind.Constructor, ContainingType: { ContainingType: null } type } => (type.OriginalDefinition, Interfaces.Namespace(type)),
        IMethodSymbol { IsExtensionMethod: true, ContainingType: { } type } => (type.OriginalDefinition, Interfaces.Namespace(type)),
        IFieldSymbol or IPropertySymbol or IMethodSymbol when symbol is { IsStatic: true, ContainingType: { } type } => (type.OriginalDefinition, Static + type.ToDisplayString()),
        _ => null,
    };

    /// <summary>Whether a name is written without what holds it, so a using finds it; an extension method's always is.</summary>
    private static bool Bare(SimpleNameSyntax name) => name.Parent switch
    {
        QualifiedNameSyntax qualified => qualified.Right != name,
        AliasQualifiedNameSyntax => false,
        MemberAccessExpressionSyntax access when access.Name == name => access.Expression is not NameSyntax and not MemberAccessExpressionSyntax || access.Parent is InvocationExpressionSyntax,
        _ => true,
    };

    private bool Sees(Project from, Project to) => from.Id == to.Id || solution.GetProjectDependencyGraph().GetProjectsThatThisProjectTransitivelyDependsOn(from.Id).Contains(to.Id);

    /// <summary>A name written with its namespace given the new one; false for one written bare.</summary>
    private async Task<bool> WrittenWholeAsync(SourceGeneratedDocument made, SemanticModel model, SimpleNameSyntax name, Moved follows)
    {
        ExpressionSyntax? holder = name.Parent switch
        {
            QualifiedNameSyntax qualified when qualified.Right == name => qualified.Left,
            MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
            _ => null,
        };
        if (holder is null)
        {
            return false;
        }
        if (model.GetSymbolInfo(holder, cancel).Symbol is INamespaceSymbol && await MadeCode.SourceOfAsync(solution, made, holder.Span, cancel).ConfigureAwait(false) is { } at
            && files.TryGetValue(at.File.FilePath!, out RazorFile? file))
        {
            EditsOf(file).Replace(at.Span, (holder.ToString().StartsWith("global::", StringComparison.Ordinal) ? "global::" : string.Empty) + follows.Space);
        }
        return true;
    }

    /// <summary>A component's tags written with its namespace given the new one; whether the file has no other.</summary>
    private bool TagsWhole(RazorFile file, Moved follows)
    {
        string text = file.Text.ToString();
        string name = Regex.Escape(follows.Type.Name);
        bool bare = Regex.IsMatch(text, $@"</?{name}(?=[\s/>])", RegexOptions.CultureInvariant);
        foreach (Match tag in Regex.Matches(text, $@"(?<=</?){Regex.Escape(follows.From)}(?=\.{name}[\s/>])", RegexOptions.CultureInvariant))
        {
            EditsOf(file).Replace(new TextSpan(tag.Index, tag.Length), follows.Space);
        }
        return !bare;
    }

    /// <summary>A Razor file's usings of what the moves take elsewhere made ones of where it comes to; one of a namespace now
    /// gone taken out where there is more than one such place or the file has it already.</summary>
    private async Task WithoutGoneAsync(SourceGeneratedDocument made, SyntaxNode root, Dictionary<string, IReadOnlyList<string>> gone)
    {
        foreach (UsingDirectiveSyntax given in Usings(root))
        {
            string payload = Payload(given);
            IReadOnlyList<string> now = After(payload, gone);
            if (now is [var same] && same == payload || await MadeCode.SourceOfAsync(solution, made, given.NamespaceOrType.Span, cancel).ConfigureAwait(false) is not { } at
                || !files.TryGetValue(at.File.FilePath!, out RazorFile? file))
            {
                continue;
            }
            bool one = now.Count == 1 && !at.Text.Lines.Any(l => UsingLine().Match(l.ToString()) is { Success: true } line && PayloadOf(line) == now[0]);
            TextLine row = at.Text.Lines.GetLineFromPosition(at.Span.Start);
            EditsOf(file).Replace(one ? at.Span : row.SpanIncludingLineBreak, one ? now[0][TargetOf(now[0])..] : string.Empty);
        }
    }

    private RazorEdits EditsOf(RazorFile file)
    {
        if (!edits.TryGetValue(file.Document.Id, out RazorEdits? written))
        {
            edits[file.Document.Id] = written = new RazorEdits(file.Text);
        }
        return written;
    }

    /// <summary>The C# that names the classes moved, and their code-behinds put in the namespaces they come to, as Move to
    /// Namespace changes a type's: each name written whole for the simplifier to shorten. The classes are the generator's,
    /// who moves none of them here, so each stands in its new namespace as an empty part while the names are shortened.</summary>
    private async Task<Solution> WithCodeAsync(Dictionary<string, IReadOnlyList<string>> gone)
    {
        Moved[] renamed = [.. moved.Values.Where(static m => m.From != m.Space && m.Space.Length > 0)];
        if (renamed.Length == 0)
        {
            return solution;
        }
        DocumentEditors editors = new(cancel);
        Dictionary<DocumentId, Moved> behind = [];
        foreach (Project project in Projects)
        {
            foreach (Document document in project.Documents.Where(d => !copies || d.FilePath is { } path && moves.Any(m => PathNames.Within(path, m.From))))
            {
                if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root
                    || !root.DescendantTokens().Any(t => t.IsKind(SyntaxKind.IdentifierToken) && renamed.Any(m => m.Type.Name == t.ValueText)))
                {
                    continue;
                }
                SemanticModel model = (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false))!;
                Moved? own = root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).OfType<ClassDeclarationSyntax>()
                    .Select(c => model.GetDeclaredSymbol(c, cancel) is { } type ? renamed.FirstOrDefault(m => FullName(m.Type) == FullName(type)) : null).FirstOrDefault(static m => m is not null);
                if (own is not null)
                {
                    if (root.DescendantNodes(static n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                            .Count(static n => n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax) != 1
                        || root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Count() != 1)
                    {
                        left.Add(new UseLeft(document.FilePath!, new Place(0, 0), Wordings.ComponentCodeLeft(own.Type.Name, own.Space)));
                        continue;
                    }
                    behind[document.Id] = own;
                }
                await FollowCodeAsync(document, root, model, own, editors).ConfigureAwait(false);
            }
        }
        Solution after = editors.Into(solution);
        foreach ((DocumentId id, Moved own) in behind)
        {
            SyntaxNode root = (await after.GetDocument(id)!.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            BaseNamespaceDeclarationSyntax space = root.DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single();
            after = after.WithDocumentSyntaxRoot(id, root.ReplaceNode(space, space.WithName(SyntaxFactory.ParseName(own.Space).WithTriviaFrom(space.Name))));
        }
        after = await WithoutGoneAsync(after, gone).ConfigureAwait(false);
        List<DocumentId> changed = [.. after.GetChanges(solution).GetProjectChanges().SelectMany(static p => p.GetChangedDocuments(onlyGetDocumentsWithTextChanges: true))];
        // Beside the class Razor makes of a file where it was, a using of where it goes would leave its name meaning either.
        after = after.RemoveAdditionalDocuments([.. renamed.Where(_ => changed.Count > 0).Select(static m => m.File.Document.Id)]);
        foreach (Moved each in renamed.Where(_ => changed.Count > 0))
        {
            string parameters = each.Type.TypeParameters.Length == 0 ? string.Empty : $"<{string.Join(", ", each.Type.TypeParameters.Select(static p => p.Name))}>";
            after = after.AddDocument(DocumentId.CreateNewId(each.File.Target.Id), $"{each.Type.Name}.standing.cs", $"namespace {each.Space} {{ public partial class {each.Type.Name}{parameters} {{ }} }}");
        }
        Solution followed = solution;
        foreach (DocumentId id in changed)
        {
            Document tidied = await Changes.TidiedAsync(after.GetDocument(id)!, cancel, Formatter.Annotation).ConfigureAwait(false);
            after = tidied.Project.Solution;
            followed = followed.WithDocumentText(id, await tidied.GetTextAsync(cancel).ConfigureAwait(false));
        }
        // Last, or the simplifier would write a class's alias for its name.
        foreach (IGrouping<DocumentId, KeyValuePair<(DocumentId File, string Using), TypeSyntax>> file in aliases.GroupBy(static a => a.Key.File))
        {
            SyntaxNode root = (await followed.GetDocument(file.Key)!.GetSyntaxRootAsync(cancel).ConfigureAwait(false))!;
            followed = followed.WithDocumentSyntaxRoot(file.Key, root.ReplaceNodes(Usings(root).Where(u => aliases.ContainsKey((file.Key, Payload(u)))),
                (given, current) => current.WithNamespaceOrType(aliases[(file.Key, Payload(given))].WithTriviaFrom(current.NamespaceOrType))));
        }
        return followed;
    }

    /// <summary>A C# file's names of the classes moved, and in a code-behind its names of what is in the namespace it leaves,
    /// each written whole.</summary>
    private async Task FollowCodeAsync(Document document, SyntaxNode root, SemanticModel model, Moved? own, DocumentEditors editors)
    {
        foreach (SimpleNameSyntax name in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            if (name.FirstAncestorOrSelf<UsingDirectiveSyntax>() is { } given)
            {
                if ((given.Alias is not null || !given.StaticKeyword.IsKind(SyntaxKind.None)) && model.GetSymbolInfo(name, cancel).Symbol is INamedTypeSymbol used
                    && moved.GetValueOrDefault(FullName(used.OriginalDefinition)) is { } aliased && aliased.From != aliased.Space)
                {
                    NameSyntax old = name.Parent is QualifiedNameSyntax { Right: var last } holder && last == name ? holder : name;
                    aliases[(document.Id, Payload(given))] = given.NamespaceOrType.ReplaceNode(old, SyntaxFactory.QualifiedName(SyntaxFactory.ParseName(aliased.Space), name.WithoutTrivia())).WithoutTrivia();
                }
                continue;
            }
            if (name.Parent is NameColonSyntax or NameEqualsSyntax || AliasOf(model, name) is not null
                || Named(model.GetSymbolInfo(name, cancel).Symbol) is not ({ } type, _) || type.Name != name.Identifier.ValueText)
            {
                continue;
            }
            Moved? follows = moved.GetValueOrDefault(FullName(type));
            if (own is not null && await IsAbsentAsync(own.File, type, follows).ConfigureAwait(false))
            {
                continue;
            }
            bool whole = name.Parent is QualifiedNameSyntax { Right: var right } && right == name || name.Parent is MemberAccessExpressionSyntax { Name: var member } && member == name;
            if (follows is not null && follows.From != follows.Space)
            {
                if (own?.Space == follows.Space && !whole)
                {
                    continue;
                }
                if (!Sees(own?.File.Target ?? document.Project, follows.File.Target))
                {
                    left.Add(new UseLeft(document.FilePath!, PlaceAt(await document.GetTextAsync(cancel).ConfigureAwait(false), name.SpanStart),
                        Wordings.ComponentOutOfReach(type.Name, follows.File.Target.AssemblyName, document.Project.AssemblyName)));
                    continue;
                }
                SyntaxNode replaced = whole ? name.Parent! : name;
                (await editors.OfAsync(document).ConfigureAwait(false)).ReplaceNode(replaced,
                    (current, _) => TypeMoves.Qualified(follows.Space, whole ? ((ExpressionSyntax)current).ChildNodes().OfType<SimpleNameSyntax>().Last() : (SimpleNameSyntax)current, current));
            }
            else if (own is not null && !whole && Interfaces.Namespace(type) is { Length: > 0 } space && TypeMoves.Visible(space, own.From) && !TypeMoves.Visible(space, own.Space))
            {
                (await editors.OfAsync(document).ConfigureAwait(false)).ReplaceNode(name, (current, _) => TypeMoves.Qualified(space, (SimpleNameSyntax)current, current));
            }
        }
    }

    /// <summary>The C# usings of a namespace now gone taken out, the names they brought having been written whole, and an alias
    /// of one kept to be made one of where its classes come to.</summary>
    private async Task<Solution> WithoutGoneAsync(Solution after, Dictionary<string, IReadOnlyList<string>> gone)
    {
        foreach (DocumentId id in gone.Count == 0 ? [] : after.Projects.SelectMany(static p => p.DocumentIds).ToList())
        {
            if (await after.GetDocument(id)!.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root || !Usings(root).Any(u => gone.ContainsKey(Payload(u)[TargetOf(Payload(u))..])))
            {
                continue;
            }
            foreach (UsingDirectiveSyntax alias in Usings(root).Where(static u => u.Alias is not null))
            {
                if (After(Payload(alias), gone) is [var now] && now != Payload(alias))
                {
                    aliases[(id, Payload(alias))] = SyntaxFactory.ParseTypeName(now[TargetOf(now)..]);
                }
            }
            after = after.WithDocumentSyntaxRoot(id, root.RemoveNodes(Usings(root).Where(u => gone.ContainsKey(Payload(u))), SyntaxRemoveOptions.KeepNoTrivia)!);
        }
        return after;
    }

    /// <summary>A Razor file's lines but for those within a comment, where a directive gives nothing.</summary>
    private static IEnumerable<TextLine> Written(SourceText text)
    {
        MatchCollection comments = CommentBlock().Matches(text.ToString());
        return text.Lines.Where(l => !comments.Any(c => c.Index < l.Start && l.Start < c.Index + c.Length));
    }

    [GeneratedRegex(@"@\*.*?\*@", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex CommentBlock();

    [GeneratedRegex(@"^\s*@namespace\s+([\w.]+)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex NamespaceLine();

    [GeneratedRegex(@"^\s*@using\s+(static\s+)?(?:(\w+)\s*=\s*)?(.+?)\s*;?\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex UsingLine();

    /// <summary>What a Razor file is changed to: stretches replaced, and usings on lines of their own after its directives.</summary>
    private sealed class RazorEdits(SourceText text)
    {
        private readonly Dictionary<TextSpan, string> replaced = [];
        private readonly List<string> usings = [];
        private readonly List<string> lines = [];

        public void Replace(TextSpan span, string written) => replaced[span] = written;

        public void Use(string payload) => usings.Add("@using " + payload);

        /// <summary>A directive the file is to have itself: over the line given, else under its usings.</summary>
        public void Give(string directive, int? over = null)
        {
            if (over is { } line)
            {
                TextSpan at = new(text.Lines[line].Start, 0);
                replaced[at] = replaced.GetValueOrDefault(at) + directive + TypeMoves.LineBreakOf(text);
                return;
            }
            lines.Add(directive);
        }

        public SourceText Changed()
        {
            // In turn, as a line taken out may be the one the others go under.
            SourceText now = text.WithChanges(replaced.OrderBy(static r => r.Key.Start).ThenBy(static r => r.Key.Length).Select(static r => new TextChange(r.Key, r.Value)));
            if (usings.Count + lines.Count == 0)
            {
                return now;
            }
            (int at, string written) = TypeMoves.AtTop(now, string.Join(TypeMoves.LineBreakOf(now), usings.Concat(lines)));
            return now.WithChanges(new TextChange(new TextSpan(at, 0), written));
        }
    }
}
