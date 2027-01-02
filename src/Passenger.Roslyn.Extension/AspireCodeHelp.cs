using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.Text;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>Reads a deliberately bounded, straight-line AppHost through Roslyn, never through resource-name heuristics.</summary>
public sealed class AspireCodeHelp : IExtensionDocumentMessageHandler<AspireHelpRequest, AspireHelp>
{
    public Task<AspireHelp> ExecuteAsync(AspireHelpRequest message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken) =>
        AspireSource.HelpAsync(context.Document(), message.At, message.Explain, message.Given, cancellationToken);
}

/// <summary>Recomputes a missing edge before applying it, so a previously offered fix cannot add a duplicate reference.</summary>
public sealed class AspireReferenceFix : IExtensionDocumentMessageHandler<AspireFixRequest, Refactored>
{
    public async Task<Refactored> ExecuteAsync(AspireFixRequest message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        Document document = context.Document();
        AspireHelp help = await AspireSource.HelpAsync(document, null, false, null, cancellationToken).ConfigureAwait(false);
        return help.Missing.FirstOrDefault(m => m.Service == message.Service && m.Resource == message.Resource
            && Compare(m.Start, message.At) <= 0 && Compare(message.At, m.End) <= 0)?.Fix
            ?? new Refactored(Wordings.AspireFixStale, []);
    }

    private static int Compare(Place left, Place right) => left.Line == right.Line ? left.Character.CompareTo(right.Character) : left.Line.CompareTo(right.Line);
}

/// <summary>Rename of a resource's name across its AppHost and the services that read it, worked out again as it is made.</summary>
public sealed class AspireRename : IExtensionDocumentMessageHandler<AspireRenameRequest, AspireRenaming>
{
    public Task<AspireRenaming> ExecuteAsync(AspireRenameRequest message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken) =>
        AspireSource.RenameAsync(context.Document(), message.At, message.NewName, message.Given, cancellationToken);
}

/// <summary>A resource of an AppHost of another language renamed where that AppHost's services read it, worked out from the
/// solution as it stands; the AppHost's own names are Passenger's to rename.</summary>
public sealed class AspireRenameReads : IExtensionWorkspaceMessageHandler<AspireRenameReadsRequest, Refactored>
{
    public Task<Refactored> ExecuteAsync(AspireRenameReadsRequest message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        AspireSource.RenameReadsAsync(context.Solution, message.Given, message.Name, message.NewName, cancellationToken);
}

/// <summary>The parameters an AppHost's file declares that take their value from its configuration alone.</summary>
public sealed class AspireParameters : IExtensionDocumentMessageHandler<AspireParametersRequest, AspireParametersFound>
{
    public Task<AspireParametersFound> ExecuteAsync(AspireParametersRequest message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken) =>
        AspireSource.ParametersAsync(context.Document(), cancellationToken);
}

/// <summary>The names an AppHost's file adds resources by that Aspire refuses.</summary>
public sealed class AspireNames : IExtensionDocumentMessageHandler<AspireNamesRequest, AspireNamesFound>
{
    public Task<AspireNamesFound> ExecuteAsync(AspireNamesRequest message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken) =>
        AspireSource.NamesAsync(context.Document(), cancellationToken);
}

/// <summary>The project resources an AppHost proves, each with where it is declared and that file's fingerprint.</summary>
public sealed class AspireRunResources : IExtensionWorkspaceMessageHandler<AspireResourcesRequest, AspireRunResourcesResult>
{
    public Task<AspireRunResourcesResult> ExecuteAsync(AspireResourcesRequest message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        AspireSource.RunResourcesAsync(context.Solution, message.AppHost, cancellationToken);
}

/// <summary>The connection strings projects' code reads (<see cref="AspireSource.ConnectionUses"/>) and, asked, every
/// configuration key it reads or binds (<see cref="ConfigurationSource"/>), from one walk of its documents.</summary>
public sealed class ConnectionReads : IExtensionWorkspaceMessageHandler<ConnectionReadsRequest, ConnectionReadsFound>
{
    public Task<ConnectionReadsFound> ExecuteAsync(ConnectionReadsRequest message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken) =>
        AspireSource.ConnectionReadsAsync(context.Solution, message.Projects, cancellationToken, message.Keys, message.File);
}

internal static class AspireSource
{
    private const string Builder = "Aspire.Hosting.ApplicationModel.IResourceBuilder<T>";
    private const string ConnectionResource = "Aspire.Hosting.ApplicationModel.IResourceWithConnectionString";

    /// <summary>A resource of an AppHost's graph; a C# AppHost's with its local, the local's declaration and its name's
    /// expression, none of which an AppHost of another language's given graph has.</summary>
    private sealed record Resource(ILocalSymbol? Symbol, string Name, string? ProjectPath, bool Connection, bool Discovery, VariableDeclaratorSyntax? Declaration,
        ExpressionSyntax? NameExpression)
    {
        /// <summary>Whether a reference to it or from it can be written: a given graph's resource its AppHost keeps in a name.</summary>
        public bool Kept { get; init; } = true;
    }
    /// <summary>An AppHost's proven graph: its resources, which reads which, and those whose environment it sets by hand
    /// (WithEnvironment), which may give a connection string by a name no resource has; a given graph (an AppHost of another
    /// language's, <see cref="AspireGivenGraph"/>) has no document or text of the solution's.</summary>
    private sealed record Graph(Document? Document, SourceText? Text, IReadOnlyList<Resource> Resources, HashSet<(string Service, string Target)> Edges,
        HashSet<string> Environed);
    private sealed record Use(ExpressionSyntax Expression, string Name, bool Connection);

    public static async Task<AspireRunResourcesResult> RunResourcesAsync(Solution solution, string appHost, CancellationToken cancel)
    {
        Project? project = solution.Projects.FirstOrDefault(candidate => SamePath(candidate.FilePath, appHost));
        if (project is null)
        {
            return new([], Wordings.AppHostNotLoaded);
        }
        List<AspireRunResource> resources = [];
        foreach (Document document in project.Documents)
        {
            cancel.ThrowIfCancellationRequested();
            if (await BoundAsync(document, cancel).ConfigureAwait(false) is not ({ } root, { } model) || document.FilePath is null)
            {
                continue;
            }
            SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
            string hash = TextHash.Of(text.ToString());
            foreach (InvocationExpressionSyntax added in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                if (AspireServices.CalledAs(added) is null || model.GetSymbolInfo(added, cancel).Symbol is not IMethodSymbol method
                    || await ServiceAsync(added, method, model, project.FilePath, cancel).ConfigureAwait(false) is not ({ } name, { } projectPath))
                {
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(name))
                {
                    resources.Add(new(name, projectPath, document.FilePath, PlaceAt(text, added.SpanStart), hash));
                }
            }
        }
        if (resources.GroupBy(resource => resource.Name, StringComparer.Ordinal).Any(group => group.Count() > 1))
        {
            return new([], Wordings.AppHostResourcesTwice);
        }
        return new(resources);
    }

    public static async Task<AspireHelp> HelpAsync(Document document, Place? at, bool explain, AspireGivenGraph? given, CancellationToken cancel)
    {
        List<string>? evidence = explain ? [] : null;
        AspireHelp help = await ReadHelpAsync(document, at, given, evidence, cancel).ConfigureAwait(false);
        evidence?.Add(string.Create(CultureInfo.InvariantCulture, $"Result: {help.Missing.Count} missing references"));
        return help with { Evidence = evidence is null ? null : string.Join("\n", evidence.Take(30)) };
    }

    private static async Task<AspireHelp> ReadHelpAsync(Document document, Place? at, AspireGivenGraph? given, List<string>? evidence, CancellationToken cancel)
    {
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false);
        SemanticModel? model = await document.GetSemanticModelAsync(cancel).ConfigureAwait(false);
        evidence?.Add($"Document: {document.FilePath}; project: {document.Project.FilePath}; syntax errors: {root?.ContainsDiagnostics}");
        if (root is null || model is null || document.Project.FilePath is null)
        {
            return new AspireHelp(null, null, [], []);
        }
        if (evidence is not null)
        {
            evidence.AddRange(model.GetDiagnostics(cancellationToken: cancel).Where(d => d.Severity == DiagnosticSeverity.Error).Take(5).Select(d => d.ToString()));
        }
        if (await HostAsync(document, given, evidence, cancel).ConfigureAwait(false) is not ({ } host, var service))
        {
            return new AspireHelp(null, null, [], []);
        }
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        List<AspireMissingReference> missing = [];
        List<AspireUnknownConnection> unknown = [];
        if (service is not null && !root.ContainsDiagnostics)
        {
            foreach (Use use in Uses(root, model, evidence, cancel))
            {
                evidence?.Add($"Semantic resource use: {use.Name}; connection: {use.Connection}");
                Resource? target = host.Resources.SingleOrDefault(r => string.Equals(r.Name, use.Name, StringComparison.OrdinalIgnoreCase)
                    && (use.Connection ? r.Connection : r.Discovery && !r.Connection));
                if (target is null && use.Connection && !host.Environed.Contains(service.Name)
                    && !host.Resources.Any(r => string.Equals(r.Name, use.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    // A name no resource has, which the service's own settings may give.
                    Read? read = use.Expression is LiteralExpressionSyntax written ? ReadOf(written, model, cancel) : null;
                    TextSpan name = read is { Exact: true } ? read.Name : use.Expression.Span;
                    unknown.Add(new AspireUnknownConnection(PlaceAt(text, name.Start), PlaceAt(text, name.End), use.Name, read is { Exact: true },
                        document.Project.FilePath, [.. host.Resources.Where(r => r.Connection).Select(r => r.Name)]));
                    continue;
                }
                if (target is null || target == service || host.Edges.Contains((service.Name, target.Name)))
                {
                    continue;
                }
                Refactored? fix = host.Document is null ? null : ReferenceFix(host, service, target);
                evidence?.Add($"Missing edge: {service.Name} -> {target.Name}; fix available: {fix is not null}");
                // A given graph's AppHost is Passenger's to write in its own language, where it keeps both in names.
                if (fix is not null || host.Document is null && service.Kept && target.Kept)
                {
                    missing.Add(new AspireMissingReference(PlaceAt(text, use.Expression.SpanStart), PlaceAt(text, use.Expression.Span.End), service.Name, target.Name, fix));
                }
            }
        }
        if (at is null)
        {
            return new AspireHelp(null, null, [], missing, Unknown: unknown);
        }
        int offset = await Changes.OffsetAsync(document, at, cancel).ConfigureAwait(false);
        LiteralExpressionSyntax? literal = root.FindToken(Math.Clamp(offset, 0, Math.Max(0, root.FullSpan.End - 1))).Parent?.AncestorsAndSelf()
            .OfType<LiteralExpressionSyntax>().FirstOrDefault();
        if (literal is null || !literal.IsKind(SyntaxKind.StringLiteralExpression) || !literal.Token.Text.StartsWith('"')
            || literal.Token.Text.StartsWith("\"\"\"", StringComparison.Ordinal) || offset <= literal.SpanStart
            || literal.Parent is not ArgumentSyntax argument || argument.Parent?.Parent is not InvocationExpressionSyntax call
            || model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol called)
        {
            return new AspireHelp(null, null, [], missing, Unknown: unknown);
        }
        int contentEnd = literal.Token.Text.Length > 1 && literal.Token.Text.EndsWith('"') ? literal.Span.End - 1 : literal.Span.End;
        if (offset > contentEnd)
        {
            return new AspireHelp(null, null, [], missing, Unknown: unknown);
        }
        bool connection = NamesConnection(called, call, argument);
        bool resourceName = called.ContainingType.ToDisplayString() == "Aspire.Hosting.ApplicationModel.ResourceNotificationService"
            && called.ContainingAssembly.Name == "Aspire.Hosting" && called.Name == "WaitForResourceAsync"
            && AspireProjectDeclaration.Parameter(called, call, argument)?.Name == "resourceName";
        string[] names = connection && service is not null
            ? [.. host.Resources.Where(r => r.Connection && host.Edges.Contains((service.Name, r.Name))).Select(r => r.Name).Order(StringComparer.Ordinal)]
            : resourceName ? [.. host.Resources.Select(r => r.Name).Order(StringComparer.Ordinal)] : [];
        return new AspireHelp(PlaceAt(text, literal.SpanStart + 1), PlaceAt(text, contentEnd), names, missing, Unknown: unknown);
    }

    /// <summary>The AppHost graph a document's project is in, with the resource the project is: the given graph of its
    /// AppHost of another language where Passenger gives one (<see cref="Given"/>), else its C# AppHost's
    /// (<see cref="HostOfAsync"/>).</summary>
    private static async Task<(Graph Host, Resource? Service)?> HostAsync(Document document, AspireGivenGraph? given, List<string>? evidence, CancellationToken cancel) =>
        given is not null ? Given(given, document.Project.FilePath, evidence) : await HostOfAsync(document, evidence, cancel).ConfigureAwait(false);

    /// <summary>A given graph (<see cref="AspireGivenGraph"/>) and the one resource of it that runs a project; null where none
    /// or more than one does.</summary>
    private static (Graph Host, Resource? Service)? Given(AspireGivenGraph given, string? project, List<string>? evidence)
    {
        Graph graph = GraphOf(given);
        Resource[] services = [.. graph.Resources.Where(r => SamePath(r.ProjectPath, project))];
        evidence?.Add(string.Create(CultureInfo.InvariantCulture, $"Given AppHost: {given.AppHost}; service matches: {services.Length}"));
        return services.Length == 1 ? (graph, services[0]) : null;
    }

    /// <summary>A given graph as the help reads a graph: no document, no declarations.</summary>
    private static Graph GraphOf(AspireGivenGraph given) =>
        new(null, null, [.. given.Resources.Select(r => new Resource(null, r.Name, r.Project, r.Connection, r.Discovery, null, null) { Kept = r.Kept })],
            [.. given.Edges.Select(e => (e.Service, e.Target))], new HashSet<string>(given.Environed, StringComparer.Ordinal));

    /// <summary>The one AppHost whose proven graph a document's project is in, with the resource the project is (null for the
    /// AppHost's own document); null when no AppHost, or more than one, can be proven to run it.</summary>
    private static async Task<(Graph Host, Resource? Service)?> HostOfAsync(Document document, List<string>? evidence, CancellationToken cancel)
    {
        List<(Graph Graph, Resource? Service)> matches = [];
        foreach (Project project in document.Project.Solution.Projects)
        {
            cancel.ThrowIfCancellationRequested();
            if (!project.MetadataReferences.OfType<PortableExecutableReference>().Any(r => Path.GetFileName(r.FilePath) == "Aspire.Hosting.dll")
                && !project.ProjectReferences.Any(r => project.Solution.GetProject(r.ProjectId)?.AssemblyName == "Aspire.Hosting"))
            {
                continue;
            }
            Compilation? compilation = await project.GetCompilationAsync(cancel).ConfigureAwait(false);
            if (compilation?.GetTypeByMetadataName("Aspire.Hosting.IDistributedApplicationBuilder") is null)
            {
                continue;
            }
            List<Graph> graphs = [];
            bool unsupported = false;
            foreach (Document source in project.Documents)
            {
                SyntaxNode? syntax = await source.GetSyntaxRootAsync(cancel).ConfigureAwait(false);
                SemanticModel? semantic = await source.GetSemanticModelAsync(cancel).ConfigureAwait(false);
                if (syntax is null || semantic is null || !syntax.DescendantNodes().OfType<InvocationExpressionSyntax>()
                    .Any(i => semantic.GetSymbolInfo(i, cancel).Symbol is IMethodSymbol method && IsCreateBuilder(method)))
                {
                    if (syntax?.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(i => i.Expression switch
                        {
                            MemberAccessExpressionSyntax member => member.Name.Identifier.ValueText == "CreateBuilder",
                            IdentifierNameSyntax name => name.Identifier.ValueText == "CreateBuilder",
                            _ => false,
                        }) == true)
                    {
                        unsupported = true;
                    }
                    continue;
                }
                Graph? graph = await ReadGraphAsync(source, syntax, semantic, cancel).ConfigureAwait(false);
                evidence?.Add($"AppHost: {source.FilePath}; graph proven: {graph is not null}");
                if (graph is null)
                {
                    unsupported = true;
                }
                else
                {
                    graphs.Add(graph);
                }
            }
            if (unsupported || graphs.Count > 1)
            {
                return null;
            }
            if (graphs.Count == 0)
            {
                continue;
            }
            Graph selected = graphs[0];
            Resource[] services = [.. selected.Resources.Where(r => SamePath(r.ProjectPath, document.Project.FilePath))];
            evidence?.Add(string.Create(CultureInfo.InvariantCulture, $"Service matches in {selected.Document?.FilePath}: {services.Length}"));
            if (evidence is not null)
            {
                Compilation? hostCompilation = await selected.Document!.Project.GetCompilationAsync(cancel).ConfigureAwait(false);
                INamedTypeSymbol? discovery = hostCompilation?.GetTypeByMetadataName("Aspire.Hosting.IResourceWithServiceDiscovery");
                evidence.Add($"Discovery capability: {discovery?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; assembly: {discovery?.ContainingAssembly.Identity}");
                evidence.AddRange(selected.Resources.Take(10).Select(r => $"Resource: {r.Name}; project: {r.ProjectPath}; connection: {r.Connection}; discovery: {r.Discovery}"));
                foreach (Resource resource in selected.Resources.Where(r => r.ProjectPath is not null).Take(3))
                {
                    INamedTypeSymbol? type = ResourceType(resource.Symbol!.Type);
                    evidence.Add($"Resource type for {resource.Name}: {type?.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}; assembly: {type?.ContainingAssembly.Identity}; nullable: {type?.NullableAnnotation}; interfaces: {string.Join(", ", type?.AllInterfaces.Take(16).Select(i => i.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)) ?? [])}");
                }
                evidence.AddRange(selected.Edges.Take(10).Select(e => $"Reference: {e.Service} -> {e.Target}"));
            }
            if (services.Length > 1)
            {
                return null;
            }
            if (services.Length == 1)
            {
                matches.Add((selected, services[0]));
            }
            else if (document.Project.Id == project.Id)
            {
                matches.Add((selected, null));
            }
        }
        evidence?.Add(string.Create(CultureInfo.InvariantCulture, $"Unambiguous AppHost/service matches: {matches.Count}"));
        return matches.Count == 1 ? matches[0] : null;
    }

    private static async Task<Graph?> ReadGraphAsync(Document document, SyntaxNode root, SemanticModel model, CancellationToken cancel)
    {
        if (root is not CompilationUnitSyntax unit || document.FilePath is null || unit.ContainsDiagnostics || unit.ContainsDirectives
            || model.GetDiagnostics(cancellationToken: cancel).Any(d => d.Severity == DiagnosticSeverity.Error)
            || unit.Members.Any(m => m is not GlobalStatementSyntax)
            || unit.Members.OfType<GlobalStatementSyntax>().Any(g => g.Statement is not LocalDeclarationStatementSyntax and not ExpressionStatementSyntax)
            || root.DescendantNodes().Any(n => n is AnonymousFunctionExpressionSyntax or AssignmentExpressionSyntax
                or ObjectCreationExpressionSyntax or ImplicitObjectCreationExpressionSyntax))
        {
            return null;
        }
        InvocationExpressionSyntax[] calls = [.. root.DescendantNodes().OfType<InvocationExpressionSyntax>()];
        if (calls.Count(i => model.GetSymbolInfo(i, cancel).Symbol is IMethodSymbol method && IsCreateBuilder(method)) != 1)
        {
            return null;
        }
        foreach (InvocationExpressionSyntax call in calls)
        {
            if (model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol method || !Official(method)
                || call.ArgumentList.Arguments.Any(a => model.GetTypeInfo(a.Expression, cancel).Type?.TypeKind == TypeKind.Delegate)
                || IsCreateBuilder(method) && call.ArgumentList.Arguments.Any(a => a.Expression is not IdentifierNameSyntax
                    || AspireProjectDeclaration.Parameter(method, call, a)?.Name != "args"
                    || model.GetTypeInfo(a.Expression, cancel).Type is not IArrayTypeSymbol { ElementType.SpecialType: SpecialType.System_String }))
            {
                return null;
            }
        }
        List<Resource> resources = [];
        foreach (VariableDeclaratorSyntax declaration in root.DescendantNodes().OfType<VariableDeclaratorSyntax>())
        {
            if (model.GetDeclaredSymbol(declaration, cancel) is not ILocalSymbol local || ResourceType(local.Type) is not { } resourceType)
            {
                continue;
            }
            if (declaration.Initializer?.Value is not InvocationExpressionSyntax initializer)
            {
                return null;
            }
            InvocationExpressionSyntax? add = Chain(initializer).FirstOrDefault(i => model.GetSymbolInfo(i, cancel).Symbol is IMethodSymbol m
                && m.Name.StartsWith("Add", StringComparison.Ordinal) && m.Parameters.Any(p => p.GetAttributes().Any(a =>
                    a.AttributeClass?.ToDisplayString() == "Aspire.Hosting.ApplicationModel.ResourceNameAttribute")));
            if (add is null || model.GetSymbolInfo(add, cancel).Symbol is not IMethodSymbol method || !Official(method))
            {
                return null;
            }
            ArgumentSyntax? nameArgument = add.ArgumentList.Arguments.FirstOrDefault(a => AspireProjectDeclaration.Parameter(method, add, a)
                ?.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "Aspire.Hosting.ApplicationModel.ResourceNameAttribute") == true);
            if (nameArgument is null || Constant(nameArgument.Expression, model, cancel) is not { } name)
            {
                return null;
            }
            string? projectPath = null;
            if (AspireServices.Of(method) is not null)
            {
                projectPath = (await ServiceAsync(add, method, model, document.Project.FilePath, cancel).ConfigureAwait(false))?.Project;
                if (projectPath is null)
                {
                    return null;
                }
            }
            resources.Add(new Resource(local, name, projectPath, Implements(resourceType, model.Compilation.GetTypeByMetadataName(ConnectionResource)),
                Implements(resourceType, model.Compilation.GetTypeByMetadataName("Aspire.Hosting.IResourceWithServiceDiscovery")), declaration, nameArgument.Expression));
        }
        if (resources.GroupBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1))
        {
            return null;
        }
        HashSet<(string Service, string Target)> edges = [];
        HashSet<string> environed = new(StringComparer.Ordinal);
        HashSet<string> declaredNames = new(StringComparer.OrdinalIgnoreCase);
        foreach (InvocationExpressionSyntax call in calls)
        {
            IMethodSymbol method = (IMethodSymbol)model.GetSymbolInfo(call, cancel).Symbol!;
            ArgumentSyntax? resourceName = call.ArgumentList.Arguments.FirstOrDefault(a => AspireProjectDeclaration.Parameter(method, call, a)
                ?.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "Aspire.Hosting.ApplicationModel.ResourceNameAttribute") == true);
            if (method.Name.StartsWith("Add", StringComparison.Ordinal) && resourceName is not null)
            {
                if (Constant(resourceName.Expression, model, cancel) is not { } name
                    || !declaredNames.Add(name) || !resources.Any(r => r.Declaration!.Span.Contains(call.Span)))
                {
                    return null;
                }
            }
            if (method.Name == "Build" && resources.Any(r => r.Declaration!.SpanStart > call.SpanStart))
            {
                return null;
            }
            if (method.Name == "WithReference")
            {
                if (method.ContainingType.ToDisplayString() != "Aspire.Hosting.ResourceBuilderExtensions"
                    || call.ArgumentList.Arguments.Count != 1 || call.Expression is not MemberAccessExpressionSyntax member)
                {
                    return null;
                }
                Resource? source = Receiver(member.Expression, call, resources, model, cancel);
                Resource? target = resources.FirstOrDefault(r => SymbolEqualityComparer.Default.Equals(r.Symbol,
                    model.GetSymbolInfo(call.ArgumentList.Arguments[0].Expression, cancel).Symbol));
                if (source is null || target is null || !SymbolEqualityComparer.Default.Equals(ResourceType(model.GetTypeInfo(member.Expression, cancel).Type), ResourceType(source.Symbol!.Type)))
                {
                    return null;
                }
                edges.Add((source.Name, target.Name));
            }
            else if (method.Name is "WaitFor" or "WaitForStart" or "WaitForCompletion" && method.ContainingType.ToDisplayString() == "Aspire.Hosting.ResourceBuilderExtensions")
            {
                // An order of starting, which gives the waiting resource nothing to read: no edge.
            }
            else if (call.ArgumentList.Arguments.Any(a => ResourceType(model.GetTypeInfo(a.Expression, cancel).Type) is not null))
            {
                return null;
            }
            else if (method.Name.StartsWith("WithEnvironment", StringComparison.Ordinal) && call.Expression is MemberAccessExpressionSyntax set
                && Receiver(set.Expression, call, resources, model, cancel) is { } environment)
            {
                environed.Add(environment.Name);
            }
        }
        return new Graph(document, await document.GetTextAsync(cancel).ConfigureAwait(false), resources, edges, environed);
    }

    private static Resource? Receiver(ExpressionSyntax expression, InvocationExpressionSyntax call, IReadOnlyList<Resource> resources, SemanticModel model, CancellationToken cancel)
    {
        while (expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax member })
        {
            expression = member.Expression;
        }
        if (expression is IdentifierNameSyntax)
        {
            Resource? direct = resources.FirstOrDefault(r => SymbolEqualityComparer.Default.Equals(r.Symbol, model.GetSymbolInfo(expression, cancel).Symbol));
            if (direct is not null)
            {
                return direct;
            }
        }
        return call.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault() is { } declaration
            ? resources.FirstOrDefault(r => r.Declaration == declaration) : null;
    }

    private static Refactored? ReferenceFix(Graph graph, Resource service, Resource target)
    {
        if (graph.Document is null || graph.Text is null || service is not { Symbol: { } serviceSymbol, Declaration: { } serviceDeclaration }
            || target is not { Symbol: { } targetSymbol, Declaration: { } targetDeclaration })
        {
            return null;
        }
        GlobalStatementSyntax? serviceStatement = serviceDeclaration.Ancestors().OfType<GlobalStatementSyntax>().FirstOrDefault();
        GlobalStatementSyntax? targetStatement = targetDeclaration.Ancestors().OfType<GlobalStatementSyntax>().FirstOrDefault();
        if (serviceStatement is null || targetStatement is null || serviceStatement.Parent != targetStatement.Parent)
        {
            return null;
        }
        GlobalStatementSyntax later = serviceStatement.Span.End >= targetStatement.Span.End ? serviceStatement : targetStatement;
        if (serviceSymbol.DeclaringSyntaxReferences.Length != 1 || targetSymbol.DeclaringSyntaxReferences.Length != 1
            || serviceDeclaration.Parent is not VariableDeclarationSyntax { Variables.Count: 1 }
            || targetDeclaration.Parent is not VariableDeclarationSyntax { Variables.Count: 1 })
        {
            return null;
        }
        string newline = graph.Text.ToString().Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        Place insertion = PlaceAt(graph.Text, later.FullSpan.End);
        string prefix = later.FullSpan.End > 0 && graph.Text[later.FullSpan.End - 1] is not ('\r' or '\n') ? newline : string.Empty;
        string change = prefix + serviceDeclaration.Identifier.Text + ".WithReference(" + targetDeclaration.Identifier.Text + ");" + newline;
        return new Refactored(null, [new FileChange(graph.Document.FilePath!, false, [new Edit(insertion, insertion, change)])]);
    }

    /// <summary>Each read of a resource a service's document makes: the connection strings it reads (<see cref="ConnectionUses"/>)
    /// and the services an HttpClient's base address discovers.</summary>
    private static IEnumerable<Use> Uses(SyntaxNode root, SemanticModel model, List<string>? evidence, CancellationToken cancel)
    {
        foreach (Use use in ConnectionUses(root, model, cancel))
        {
            yield return use;
        }
        foreach (AssignmentExpressionSyntax assignment in root.DescendantNodes().OfType<AssignmentExpressionSyntax>())
        {
            if (evidence is not null)
            {
                ISymbol? assigned = model.GetSymbolInfo(assignment.Left, cancel).Symbol;
                evidence.Add($"Assignment symbol: {assigned?.ToDisplayString()}; assembly: {assigned?.ContainingAssembly?.Name}; value type: {model.GetTypeInfo(assignment.Right, cancel).Type?.ToDisplayString()}");
            }
            if (model.GetSymbolInfo(assignment.Left, cancel).Symbol is not IPropertySymbol property || property.Name != "BaseAddress"
                || property.ContainingType.ToDisplayString() != "System.Net.Http.HttpClient" || property.ContainingAssembly.Name != "System.Net.Http")
            {
                continue;
            }
            ArgumentListSyntax? arguments = assignment.Right switch
            {
                ObjectCreationExpressionSyntax creation when model.GetTypeInfo(creation, cancel).Type?.ToDisplayString() == "System.Uri" => creation.ArgumentList,
                ImplicitObjectCreationExpressionSyntax creation when model.GetTypeInfo(creation, cancel).Type?.ToDisplayString() == "System.Uri" => creation.ArgumentList,
                _ => null,
            };
            if (arguments?.Arguments.FirstOrDefault()?.Expression is not { } uriExpression
                || Constant(uriExpression, model, cancel) is not { } uri)
            {
                continue;
            }
            int separator = uri.IndexOf("://", StringComparison.Ordinal);
            if (separator <= 0 || uri[..separator].ToLowerInvariant() is not ("http" or "https" or "http+https" or "https+http"))
            {
                continue;
            }
            string authority = uri[(separator + 3)..].Split('/', '?', '#')[0];
            if (authority.Length > 0 && !authority.Contains(':') && !authority.Contains('@'))
            {
                yield return new Use(uriExpression, authority, false);
            }
        }
    }

    /// <summary>The connection strings a document's code reads, each where its name is written: the constant argument of
    /// GetConnectionString or of a client integration's connectionName, and a <c>ConnectionStrings:</c> key in a string. Only
    /// a call by one of their names the compilation can call (<see cref="NamesConnections"/>) is bound.</summary>
    private static IEnumerable<Use> ConnectionUses(SyntaxNode root, SemanticModel model, CancellationToken cancel)
    {
        HashSet<ExpressionSyntax> named = [];
        (bool extensions, bool integrations) = Connecting(model.Compilation);
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (!NamesConnections(CalledBy(call), extensions, integrations) || model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol method)
            {
                continue;
            }
            ArgumentSyntax? argument = call.ArgumentList.Arguments.FirstOrDefault(a => NamesConnection(method, call, a));
            if (argument is not null && Constant(argument.Expression, model, cancel) is { } name)
            {
                named.Add(argument.Expression);
                yield return new Use(argument.Expression, name, true);
            }
        }
        foreach (LiteralExpressionSyntax literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
        {
            if (!named.Contains(literal) && literal.IsKind(SyntaxKind.StringLiteralExpression)
                && literal.Token.ValueText.StartsWith("ConnectionStrings:", StringComparison.OrdinalIgnoreCase)
                && ReadOf(literal, model, cancel) is { Connection: true } read)
            {
                yield return new Use(literal, read.Value, true);
            }
        }
    }

    /// <summary>Whether a document can read a connection string, by its syntax alone: a call of GetConnectionString or of an
    /// Add method (a client integration's), or a string that names a <c>ConnectionStrings:</c> key; only such a document's
    /// semantics are read.</summary>
    private static bool MayReadConnections(SyntaxNode root) =>
        root.DescendantNodes().Any(node => node switch
        {
            InvocationExpressionSyntax call => NamesConnections(NameOf(call.Expression), true, true),
            LiteralExpressionSyntax literal => literal.IsKind(SyntaxKind.StringLiteralExpression)
                && literal.Token.ValueText.StartsWith("ConnectionStrings:", StringComparison.OrdinalIgnoreCase),
            _ => false,
        });

    /// <summary>Whether a call by this name can name a connection string (<see cref="NamesConnection"/>): GetConnectionString,
    /// where its class is there to call, or an Add method of a longer name (every client integration's that takes a
    /// connectionName: AddRedisClient, never a collection's Add) where a client integration's assembly is.</summary>
    private static bool NamesConnections(string? name, bool extensions, bool integrations) =>
        name == "GetConnectionString" ? extensions : integrations && name is ['A', 'd', 'd', _, ..];

    /// <summary>What a compilation can call that names a connection string: GetConnectionString's class, and a client
    /// integration's assembly, referenced or its own.</summary>
    private static (bool Extensions, bool Integrations) Connecting(Compilation compilation) =>
        (!compilation.GetTypesByMetadataName("Microsoft.Extensions.Configuration.ConfigurationExtensions").IsEmpty,
            compilation.ReferencedAssemblyNames.Append(compilation.Assembly.Identity).Any(assembly => ClientIntegration(assembly.Name)));

    /// <summary>Whether an assembly is an Aspire client integration's, not the AppHost's.</summary>
    private static bool ClientIntegration(string assembly) =>
        assembly.StartsWith("Aspire.", StringComparison.Ordinal) && !assembly.StartsWith("Aspire.Hosting", StringComparison.Ordinal);

    /// <summary>What each project's code read, by its version: a project's documents are looked at again only once one of
    /// them, or a project it references, has changed. The connection strings and the configuration keys come of one walk.</summary>
    private static readonly SolutionKept<ProjectId, (VersionStamp Version, IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys)> ConnectionsRead =
        SolutionKept.ByProject<(VersionStamp, IReadOnlyList<ConnectionRead>, IReadOnlyList<ConfigurationKey>)>();

    /// <summary>What each document's code read, so an edit reads again only what it can change.</summary>
    private static readonly DocumentReadsKept<(IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys)> DocumentsRead = new();

    /// <summary>The connection strings the projects' code reads (<see cref="ConnectionUses"/>), each where its name is
    /// written, and with <see cref="ConnectionReadsRequest.Keys"/> the configuration keys it reads or binds
    /// (<see cref="ConfigurationSource"/>), the JSON files it adds by name and whether it gives configuration otherwise: every
    /// target framework's build of a project, each read once. With <paramref name="file"/>, only that file's code.</summary>
    public static async Task<ConnectionReadsFound> ConnectionReadsAsync(Solution solution, IReadOnlyList<string> projects, CancellationToken cancel, bool keys = false,
        string? file = null)
    {
        List<ConnectionRead> reads = [];
        List<ConfigurationKey> configured = [];
        List<ConfigurationFile> files = [];
        List<string> unseen = [];
        ConnectionsRead.LetGoOfGone(solution);
        System.Collections.Concurrent.ConcurrentDictionary<ProjectId, (VersionStamp Version, IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys)> read =
            ConnectionsRead.Of(solution);
        foreach (string path in projects)
        {
            HashSet<(string Name, string File, int Line, int Character)> seen = [];
            HashSet<(string Key, string Kind, string? File, int Line, int Character)> keyed = [];
            foreach (Project project in solution.Projects.Where(p => SamePath(p.FilePath, path)))
            {
                (IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys) known;
                if (file is not null)
                {
                    known = await ReadAsync(path, project, DocumentIdsOf(solution, file).Where(id => id.ProjectId == project.Id).Select(project.GetDocument)
                        .OfType<Document>(), cancel).ConfigureAwait(false);
                }
                else
                {
                    VersionStamp version = await project.GetDependentVersionAsync(cancel).ConfigureAwait(false);
                    if (!read.TryGetValue(project.Id, out (VersionStamp Version, IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys) kept) || kept.Version != version)
                    {
                        (IReadOnlyList<ConnectionRead> found, IReadOnlyList<ConfigurationKey> named) =
                            await ReadAsync(path, project, project.Documents.Where(d => d.FilePath is not null), cancel).ConfigureAwait(false);
                        kept = (version, found, named);
                        read[project.Id] = kept;
                    }
                    known = (kept.Reads, kept.Keys);
                }
                reads.AddRange(known.Reads.Where(r => seen.Add((r.Name, r.Path, r.At.Line, r.At.Character))).Select(r => r with { Project = path }));
                if (keys)
                {
                    configured.AddRange(known.Keys.Where(k => k.Kind is not (ConfigurationSource.Loaded or ConfigurationSource.Unseen) && keyed.Add((k.Key, k.Kind, k.Path, k.At?.Line ?? -1, k.At?.Character ?? -1)))
                        .Select(k => k with { Project = path }));
                    files.AddRange(known.Keys.Where(k => k.Kind == ConfigurationSource.Loaded).Select(k => new ConfigurationFile(path, k.Key)));
                    if (known.Keys.Any(k => k.Kind == ConfigurationSource.Unseen))
                    {
                        unseen.Add(path);
                    }
                }
            }
        }
        return new ConnectionReadsFound(reads, keys ? configured : null, keys ? [.. files.Distinct()] : null, keys ? [.. unseen.Distinct()] : null);
    }

    /// <summary>The connection strings and configuration keys the documents of <paramref name="project"/> (the one at
    /// <paramref name="path"/>) read, each document's kept while what it was read from stands (<see cref="DocumentReadsKept{T}"/>).</summary>
    private static async Task<(IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys)> ReadAsync(string path, Project project,
        IEnumerable<Document> documents, CancellationToken cancel)
    {
        IReadOnlyList<(IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys)> each =
            await DocumentsRead.OfAsync(project, documents, (document, stop) => ReadAsync(path, document, stop), cancel).ConfigureAwait(false);
        return ([.. each.SelectMany(e => e.Reads)], [.. each.SelectMany(e => e.Keys)]);
    }

    /// <summary>The connection strings and configuration keys a document's code reads, of the project at
    /// <paramref name="path"/>: a document whose syntax can read neither is never bound.</summary>
    private static async Task<DocumentReadsKept<(IReadOnlyList<ConnectionRead> Reads, IReadOnlyList<ConfigurationKey> Keys)>.Read> ReadAsync(string path,
        Document document, CancellationToken cancel)
    {
        if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root)
        {
            return new(([], []), false);
        }
        bool connections = MayReadConnections(root);
        bool configuration = ConfigurationSource.MayRead(root);
        if (!connections && !configuration)
        {
            return new(([], []), false);
        }
        if (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model)
        {
            return new(([], []), true);
        }
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        IReadOnlyList<ConnectionRead> found = connections
            ? [.. ConnectionUses(root, model, cancel).Select(use =>
                new ConnectionRead(path, use.Name, document.FilePath!, PlaceAt(text, use.Expression.SpanStart), PlaceAt(text, use.Expression.Span.End)))]
            : [];
        IReadOnlyList<ConfigurationKey> named = configuration ? [.. ConfigurationSource.Read(path, document.FilePath!, root, model, text, cancel)] : [];
        return new((found, named), true);
    }

    /// <summary>Whether an argument is the name of a connection string a service reads: GetConnectionString's, or an Aspire
    /// client integration's connectionName (AddNpgsqlDataSource, AddRedisClient, AddSqlServerDbContext and the rest).</summary>
    private static bool NamesConnection(IMethodSymbol method, InvocationExpressionSyntax call, ArgumentSyntax argument) =>
        AspireProjectDeclaration.Parameter(method, call, argument)?.Name is { } parameter
        && (IsConnectionString(method) && parameter == "name"
            || parameter == "connectionName" && ClientIntegration(method.ContainingAssembly.Name));

    private static bool IsConnectionString(IMethodSymbol method) => method.Name == "GetConnectionString"
        && method.ContainingType.ToDisplayString() == "Microsoft.Extensions.Configuration.ConfigurationExtensions"
        && method.ContainingAssembly.Name == "Microsoft.Extensions.Configuration.Abstractions";

    private static bool IsCreateBuilder(IMethodSymbol method) => method.Name == "CreateBuilder"
        && method.ContainingType.ToDisplayString() == "Aspire.Hosting.DistributedApplication" && method.ContainingAssembly.Name == "Aspire.Hosting";

    private static bool Official(IMethodSymbol method) => method.ContainingNamespace.ToDisplayString().StartsWith("Aspire.Hosting", StringComparison.Ordinal)
        && (method.ContainingAssembly.Name == "Aspire.Hosting" || method.ContainingAssembly.Name.StartsWith("Aspire.Hosting.", StringComparison.Ordinal));

    private static INamedTypeSymbol? ResourceType(ITypeSymbol? type) => type is INamedTypeSymbol named
        ? new[] { named }.Concat(named.AllInterfaces).FirstOrDefault(t => t.OriginalDefinition.ToDisplayString() == Builder)?.TypeArguments.FirstOrDefault() as INamedTypeSymbol
        : null;

    private static bool Implements(INamedTypeSymbol type, INamedTypeSymbol? capability) => capability is not null
        && (SymbolEqualityComparer.Default.Equals(type, capability) || type.AllInterfaces.Any(i => SymbolEqualityComparer.Default.Equals(i, capability)));

    private static IEnumerable<InvocationExpressionSyntax> Chain(InvocationExpressionSyntax invocation)
    {
        yield return invocation;
        if (invocation.Expression is MemberAccessExpressionSyntax { Expression: InvocationExpressionSyntax previous })
        {
            foreach (InvocationExpressionSyntax call in Chain(previous))
            {
                yield return call;
            }
        }
    }

    /// <summary>The resource a call of Aspire's that adds a service names (<see cref="AspireServices"/>) and the project it adds,
    /// by its Projects type or its path from the AppHost's folder (<paramref name="appHost"/>'s, its project's file), each as
    /// the compilation knows it; null for another call.</summary>
    internal static async Task<(string? Name, string? Project)?> ServiceAsync(InvocationExpressionSyntax call, IMethodSymbol method, SemanticModel model,
        string? appHost, CancellationToken cancel)
    {
        if (AspireServices.Of(method) is not { } adding)
        {
            return null;
        }
        AspireServices.Service service = AspireServices.Read(call, adding, argument => AspireProjectDeclaration.Parameter(method, call, argument)?.Name);
        string? project = method.TypeArguments is [INamedTypeSymbol metadata]
            ? await AspireProjectDeclaration.MetadataPathAsync(metadata, model.Compilation, cancel).ConfigureAwait(false)
            : Constant(service.Path, model, cancel) is { } path ? AspireServices.ProjectOf(path, AppHostDirectory(model.Compilation, appHost)) : null;
        return (Constant(service.Name, model, cancel), project);
    }

    /// <summary>The AppHost's folder, its relative paths' start: as its build records it (Aspire's <c>apphostprojectpath</c>,
    /// read in any letter case), else the folder of its project's file, <paramref name="project"/>.</summary>
    internal static string? AppHostDirectory(Compilation compilation, string? project)
    {
        string[] directories = [.. compilation.Assembly.GetAttributes()
            .Where(a => a.AttributeClass?.ToDisplayString() == "System.Reflection.AssemblyMetadataAttribute")
            .Where(a => a.ConstructorArguments is [{ Value: string key }, { Value: string }] && key.Equals("AppHostProjectPath", StringComparison.OrdinalIgnoreCase))
            .Select(a => (string)a.ConstructorArguments[1].Value!)];
        return directories.Length == 1 ? directories[0] : Path.GetDirectoryName(project);
    }

    /// <summary>A resource's name as a service writes it in a string: the name of a connection string it reads (an argument
    /// of GetConnectionString or a client integration, a <c>ConnectionStrings:</c> key) or of a service it discovers (an
    /// <c>https+http://</c> address's host, a <c>services:</c> key), with the stretch of the literal that is the name;
    /// <paramref name="Exact"/> when that stretch is the name as written, so it can be replaced (no escapes in the literal).</summary>
    private sealed record Read(LiteralExpressionSyntax Literal, TextSpan Name, string Value, bool Connection, bool Exact);

    private static Read? ReadOf(LiteralExpressionSyntax literal, SemanticModel model, CancellationToken cancel)
    {
        if (!literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            return null;
        }
        string value = literal.Token.ValueText;
        bool exact = literal.Token.Text == "\"" + value + "\"";
        Read Named(int at, int length, bool connection) =>
            new(literal, exact ? new TextSpan(literal.SpanStart + 1 + at, length) : literal.Span, value.Substring(at, length), connection, exact);
        if (literal.Parent is ArgumentSyntax argument && argument.Parent?.Parent is InvocationExpressionSyntax call
            && model.GetSymbolInfo(call, cancel).Symbol is IMethodSymbol method && NamesConnection(method, call, argument))
        {
            return value.Length > 0 ? Named(0, value.Length, true) : null;
        }
        int scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme > 0 && value[..scheme].ToLowerInvariant() is "http" or "https" or "http+https" or "https+http")
        {
            string authority = value[(scheme + 3)..].Split('/', '?', '#')[0];
            string host = authority.Split(':')[0];
            return host.Length > 0 && !authority.Contains('@', StringComparison.Ordinal) ? Named(scheme + 3, host.Length, false) : null;
        }
        foreach ((string prefix, bool connection) in new[] { ("services:", false), ("ConnectionStrings:", true) })
        {
            if (value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                string name = value[prefix.Length..].Split(':')[0];
                return name.Length > 0 ? Named(prefix.Length, name.Length, connection) : null;
            }
        }
        return null;
    }

    /// <summary>The resource a read names in its AppHost's graph: the one of that name (letter case aside, as configuration
    /// keys are) that gives what is read, else the one of that name.</summary>
    private static Resource? Named(Graph host, Read read)
    {
        Resource[] named = [.. host.Resources.Where(r => string.Equals(r.Name, read.Value, StringComparison.OrdinalIgnoreCase))];
        return named.FirstOrDefault(r => read.Connection ? r.Connection : r.Discovery) ?? (named.Length == 1 ? named[0] : null);
    }

    /// <summary>The string literal at an offset of a document, and what it reads, when it names a resource.</summary>
    private static async Task<(SyntaxNode Root, SemanticModel Model, Read Read)?> ReadAtAsync(Document document, Place at, CancellationToken cancel)
    {
        if (await BoundAsync(document, cancel).ConfigureAwait(false) is not ({ } root, { } model))
        {
            return null;
        }
        int offset = await Changes.OffsetAsync(document, at, cancel).ConfigureAwait(false);
        SyntaxToken token = root.FindToken(Math.Clamp(offset, 0, Math.Max(0, root.FullSpan.End - 1)));
        return token.IsKind(SyntaxKind.StringLiteralToken) && token.Parent is LiteralExpressionSyntax literal
            && literal.SpanStart < offset && offset <= literal.Span.End && ReadOf(literal, model, cancel) is { } read
            ? (root, model, read) : null;
    }

    /// <summary>Where the resource a service names at a place is declared in its AppHost: the AppHost's file and the start of
    /// the name in its Add call; none where the place names no resource of a proven graph.</summary>
    public static async Task<AspireProjectTarget> DeclarationAsync(Document document, Place at, CancellationToken cancel)
    {
        if (await ReadAtAsync(document, at, cancel).ConfigureAwait(false) is not { Read: { } read }
            || await HostOfAsync(document, null, cancel).ConfigureAwait(false) is not ({ } host, _)
            || Named(host, read) is not { } resource)
        {
            return new AspireProjectTarget(null);
        }
        int start = resource.NameExpression is LiteralExpressionSyntax { Token.Text: ['"', ..] } named ? named.SpanStart + 1 : resource.NameExpression!.SpanStart;
        return new AspireProjectTarget(host.Document!.FilePath, PlaceAt(host.Text!, start));
    }

    /// <summary>Rename of the resource whose name is at a place (where a service reads it, or where its AppHost declares it):
    /// its name, the stretch of it there, and with a new name the edits that rename it where the AppHost declares it and
    /// wherever its AppHost's services read it, worked out from the solution as it stands; no name where none is. By a given
    /// graph (an AppHost of another language's), the services' reads alone, the AppHost's own names being Passenger's.</summary>
    public static async Task<AspireRenaming> RenameAsync(Document document, Place at, string? newName, AspireGivenGraph? given, CancellationToken cancel)
    {
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false);
        if (root is null || await HostAsync(document, given, null, cancel).ConfigureAwait(false) is not ({ } host, _))
        {
            return new AspireRenaming(null, null, null, null);
        }
        Resource? resource = null;
        TextSpan span = default;
        if (await ReadAtAsync(document, at, cancel).ConfigureAwait(false) is { Read: { } read } && Named(host, read) is { } found)
        {
            (resource, span) = (found, read.Name);
        }
        else if (host.Document?.Id == document.Id)
        {
            int offset = await Changes.OffsetAsync(document, at, cancel).ConfigureAwait(false);
            resource = host.Resources.FirstOrDefault(r => r.NameExpression is LiteralExpressionSyntax literal && literal.SpanStart < offset && offset <= literal.Span.End);
            span = resource?.NameExpression is LiteralExpressionSyntax named && NameSpan(named) is { } exact ? exact : resource?.NameExpression?.Span ?? default;
        }
        if (resource is null)
        {
            return new AspireRenaming(null, null, null, null);
        }
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        AspireRenaming described = new(resource.Name, PlaceAt(text, span.Start), PlaceAt(text, span.End), null);
        if (newName is null)
        {
            return described;
        }
        if (Refused(host, resource, newName) is { } refused)
        {
            return described with { Made = refused };
        }
        Dictionary<string, List<Edit>> edits = new(StringComparer.Ordinal);
        if (host.Document is not null)
        {
            if (resource.NameExpression is not LiteralExpressionSyntax declared || NameSpan(declared) is not { } declaredName)
            {
                return described with { Made = new Refactored(Wordings.ResourceNotPlainlyNamed(resource.Name), []) };
            }
            edits[host.Document.FilePath!] = [new Edit(PlaceAt(host.Text!, declaredName.Start), PlaceAt(host.Text!, declaredName.End), newName)];
        }
        return described with { Made = await ReadsRenamedAsync(document.Project.Solution, host, resource, newName, edits, cancel).ConfigureAwait(false) };
    }

    /// <summary>A given graph's resource (an AppHost of another language's) renamed where its services read it: the edits, or
    /// why it is not renamed; no change where the graph has no resource of that name.</summary>
    public static async Task<Refactored> RenameReadsAsync(Solution solution, AspireGivenGraph given, string name, string newName, CancellationToken cancel)
    {
        Graph host = GraphOf(given);
        if (host.Resources.FirstOrDefault(r => r.Name == name) is not { } resource)
        {
            return new Refactored(null, []);
        }
        return Refused(host, resource, newName) ?? await ReadsRenamedAsync(solution, host, resource, newName, [], cancel).ConfigureAwait(false);
    }

    /// <summary>Why a resource cannot take a new name: one Aspire's rule refuses, or another resource's.</summary>
    private static Refactored? Refused(Graph host, Resource resource, string newName) =>
        AspireServices.ResourceNameProblem(newName) is { } wrong ? new Refactored(wrong, [])
        : host.Resources.Any(r => r != resource && string.Equals(r.Name, newName, StringComparison.OrdinalIgnoreCase))
            ? new Refactored(Wordings.ResourceNamedAlready(newName), []) : null;

    /// <summary><paramref name="edits"/> with a resource renamed wherever its AppHost's services read it, by each read's
    /// literal written plainly; why not where one is written otherwise.</summary>
    private static async Task<Refactored> ReadsRenamedAsync(Solution solution, Graph host, Resource resource, string newName, Dictionary<string, List<Edit>> edits,
        CancellationToken cancel)
    {
        HashSet<string> projects = [.. host.Resources.Select(r => r.ProjectPath).OfType<string>()];
        foreach (Project project in solution.Projects.Where(p => projects.Any(path => SamePath(path, p.FilePath))))
        {
            foreach (Document source in project.Documents)
            {
                if (await BoundAsync(source, cancel).ConfigureAwait(false) is not ({ } sourceRoot, { } model) || source.FilePath is null)
                {
                    continue;
                }
                SourceText sourceText = await source.GetTextAsync(cancel).ConfigureAwait(false);
                foreach (LiteralExpressionSyntax literal in sourceRoot.DescendantNodes().OfType<LiteralExpressionSyntax>())
                {
                    if (ReadOf(literal, model, cancel) is not { } use || Named(host, use) != resource)
                    {
                        continue;
                    }
                    if (!use.Exact)
                    {
                        return new Refactored(Wordings.ResourceReadEscaped(Path.GetFileName(source.FilePath) ?? string.Empty, resource.Name), []);
                    }
                    if (!edits.TryGetValue(source.FilePath, out List<Edit>? file))
                    {
                        edits[source.FilePath] = file = [];
                    }
                    file.Add(new Edit(PlaceAt(sourceText, use.Name.Start), PlaceAt(sourceText, use.Name.End), newName));
                }
            }
        }
        return new Refactored(null, [.. edits.Select(e => new FileChange(e.Key, false, e.Value))]);
    }

    /// <summary>Each AddParameter of a document that gives no value of its own (only a name, and whether it is a secret), so the
    /// AppHost takes it from its configuration's Parameters:NAME, with where its name is written; one made optional
    /// (<see cref="MadeOptional"/>) is left out, as its AppHost asks for none.</summary>
    public static async Task<AspireParametersFound> ParametersAsync(Document document, CancellationToken cancel)
    {
        if (await BoundAsync(document, cancel).ConfigureAwait(false) is not ({ } root, { } model))
        {
            return new AspireParametersFound([]);
        }
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        List<AspireParameter> found = [];
        InvocationExpressionSyntax[] calls = [.. root.DescendantNodes().OfType<InvocationExpressionSyntax>()];
        foreach (InvocationExpressionSyntax call in calls)
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AddParameter" }
                || model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol { Name: "AddParameter" } method
                || method.ContainingType.ToDisplayString() != "Aspire.Hosting.ParameterResourceBuilderExtensions" || method.ContainingAssembly.Name != "Aspire.Hosting")
            {
                continue;
            }
            string? name = null;
            ExpressionSyntax? written = null;
            bool secret = false;
            bool valued = false;
            foreach (ArgumentSyntax argument in call.ArgumentList.Arguments)
            {
                Optional<object?> constant = model.GetConstantValue(argument.Expression, cancel);
                switch (AspireProjectDeclaration.Parameter(method, call, argument)?.Name)
                {
                    case "name" when constant is { HasValue: true, Value: string named }:
                        (name, written) = (named, argument.Expression);
                        break;
                    case "secret" when constant is { HasValue: true, Value: bool isSecret }:
                        secret = isSecret;
                        break;
                    default:
                        // A value, a default or a getter of its own: the configuration is not all it has.
                        valued = true;
                        break;
                }
            }
            if (name is not null && written is not null && !valued && !MadeOptional(call, calls, model, cancel))
            {
                TextSpan span = written is LiteralExpressionSyntax literal && NameSpan(literal) is { } exact ? exact : written.Span;
                found.Add(new AspireParameter(name, secret, PlaceAt(text, span.Start), PlaceAt(text, span.End)));
            }
        }
        return new AspireParametersFound(found);
    }

    /// <summary>What is wrong with the names a document adds resources by, read by the one check every AppHost's language
    /// takes (<see cref="AspireServices.AddedNameProblems"/>): each Add call of a parameter Aspire marks as a resource's name
    /// (ResourceNameAttribute) given a constant. A name Aspire's rule refuses is left to Aspire's own analyzer where the
    /// project carries it, which marks it as it builds.</summary>
    public static async Task<AspireNamesFound> NamesAsync(Document document, CancellationToken cancel)
    {
        if (await BoundAsync(document, cancel).ConfigureAwait(false) is not ({ } root, { } model))
        {
            return new AspireNamesFound([]);
        }
        bool looped = root.DescendantNodes().Any(n => n is GotoStatementSyntax);
        List<(string Name, bool Once, TextSpan At)> added = [];
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: ['A', 'd', 'd', ..] }
                || model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol method)
            {
                continue;
            }
            ArgumentSyntax? named = call.ArgumentList.Arguments.FirstOrDefault(a => AspireProjectDeclaration.Parameter(method, call, a)
                ?.GetAttributes().Any(attribute => attribute.AttributeClass?.ToDisplayString() == "Aspire.Hosting.ApplicationModel.ResourceNameAttribute") == true);
            if (named is not null && Constant(named.Expression, model, cancel) is { } name)
            {
                TextSpan at = named.Expression is LiteralExpressionSyntax literal && NameSpan(literal) is { } exact ? exact : named.Expression.Span;
                added.Add((name, !looped && RunsOnce(call), at));
            }
        }
        bool analyzed = document.Project.AnalyzerReferences.Any(a => a.Display == "Aspire.Hosting.Analyzers");
        IReadOnlyList<Wording?> problems = AspireServices.AddedNameProblems([.. added.Select(a => (a.Name, a.Once))]);
        SourceText text = await document.GetTextAsync(cancel).ConfigureAwait(false);
        return new AspireNamesFound([.. added.Zip(problems)
            .Where(found => found.Second is not null && !(analyzed && AspireServices.ResourceNameProblem(found.First.Name) is not null))
            .Select(found => new AspireNameProblem(PlaceAt(text, found.First.At.Start), PlaceAt(text, found.First.At.End), found.Second!))]);
    }

    /// <summary>Whether a call runs once as the AppHost runs: a top-level statement's, nothing around it that branches, loops
    /// or is a function called later.</summary>
    private static bool RunsOnce(InvocationExpressionSyntax call) =>
        call.Ancestors().Any(a => a is GlobalStatementSyntax) && !call.Ancestors().Any(a => a is IfStatementSyntax or SwitchStatementSyntax
            or SwitchExpressionSyntax or CommonForEachStatementSyntax or ForStatementSyntax or WhileStatementSyntax or DoStatementSyntax
            or ConditionalExpressionSyntax or ConditionalAccessExpressionSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax
            or CatchClauseSyntax or BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression or (int)SyntaxKind.LogicalAndExpression
                or (int)SyntaxKind.LogicalOrExpression });

    /// <summary>Whether the parameter an AddParameter adds is made optional: the last of Aspire's AsOptional and AsRequired
    /// called on it, in the call's chain or, after, on the local it is kept in, is AsOptional.</summary>
    private static bool MadeOptional(InvocationExpressionSyntax added, IReadOnlyList<InvocationExpressionSyntax> calls, SemanticModel model, CancellationToken cancel)
    {
        bool? optional = null;
        ExpressionSyntax outer = added;
        while (outer.Parent is MemberAccessExpressionSyntax access && access.Expression == outer && access.Parent is InvocationExpressionSyntax chained)
        {
            optional = Optionality(chained, model, cancel) ?? optional;
            outer = chained;
        }
        if (outer.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator }
            && model.GetDeclaredSymbol(declarator, cancel) is ILocalSymbol local)
        {
            foreach (InvocationExpressionSyntax later in calls)
            {
                if (later.SpanStart > declarator.Span.End && later.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax kept }
                    && kept.Identifier.ValueText == local.Name && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(kept, cancel).Symbol, local))
                {
                    optional = Optionality(later, model, cancel) ?? optional;
                }
            }
        }
        return optional == true;
    }

    /// <summary>What a call says of a parameter's need of a value: true for Aspire's AsOptional, false for its AsRequired,
    /// null for any other call.</summary>
    private static bool? Optionality(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancel) =>
        call.Expression is MemberAccessExpressionSyntax { Name.Identifier.ValueText: "AsOptional" or "AsRequired" }
        && model.GetSymbolInfo(call, cancel).Symbol is IMethodSymbol { Name: "AsOptional" or "AsRequired" } method && method.ContainingAssembly.Name == "Aspire.Hosting"
            ? method.Name == "AsOptional" : null;

    /// <summary>The stretch of a plain string literal that is its text, between its quotes; null for one written otherwise
    /// (escapes, verbatim, raw), whose text is not its characters one for one.</summary>
    private static TextSpan? NameSpan(LiteralExpressionSyntax literal) =>
        literal.IsKind(SyntaxKind.StringLiteralExpression) && literal.Token.Text == "\"" + literal.Token.ValueText + "\""
            ? new TextSpan(literal.SpanStart + 1, literal.Token.ValueText.Length) : null;

}
