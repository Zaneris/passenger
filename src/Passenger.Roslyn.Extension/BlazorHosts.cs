using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using static Passenger.Roslyn.Extension.SyntaxReads;

namespace Passenger.Roslyn.Extension;

/// <summary>What the C# of a project hosting Blazor components says of them, by its syntax: the roots it maps, the render modes
/// it turns on, where a client's program is built, and every type it names otherwise.</summary>
internal sealed class HostCode
{
    private static readonly ConditionalWeakTable<SyntaxTree, Calls> Read = [];

    /// <summary>The components <c>MapRazorComponents</c> serves, drawn on the server.</summary>
    public HashSet<string> Roots { get; } = new(StringComparer.Ordinal);

    /// <summary>The components a client's program puts in its page itself (<c>RootComponents.Add</c>), run in the browser.</summary>
    public HashSet<string> InBrowserRoots { get; } = new(StringComparer.Ordinal);

    public HashSet<string> Mentions { get; } = new(StringComparer.Ordinal);

    public bool TurnsOnServer { get; private set; }

    public bool TurnsOnBrowser { get; private set; }

    /// <summary>Whether it shows components some way of its own that makes them interactive (a hub of the older hosting, a
    /// component as an element of the page's).</summary>
    public bool InteractiveOtherwise { get; private set; }

    /// <summary>Where a client's program is built, its services registered by then.</summary>
    public BlazorPlace? Builds { get; private set; }

    private sealed record Calls(IReadOnlyList<(string Name, string? Type, InvocationExpressionSyntax Call)> Named, IReadOnlySet<string> Mentions);

    public void Add(SyntaxNode root, Document document)
    {
        Calls calls = Read.GetValue(root.SyntaxTree, _ => CallsIn(root));
        Mentions.UnionWith(calls.Mentions);
        foreach ((string name, string? type, InvocationExpressionSyntax call) in calls.Named)
        {
            switch (name)
            {
                case "MapRazorComponents" when type is not null:
                    Roots.Add(type);
                    break;
                case "Add" when type is not null:
                    InBrowserRoots.Add(type);
                    break;
                case "AddInteractiveServerRenderMode":
                    TurnsOnServer = true;
                    break;
                case "AddInteractiveWebAssemblyRenderMode":
                    TurnsOnBrowser = true;
                    break;
                case "MapBlazorHub" or "RegisterCustomElement" or "RegisterForJavaScript":
                    InteractiveOtherwise = true;
                    break;
                case "Build" when document.FilePath is { } path:
                    SyntaxNode statement = call.FirstAncestorOrSelf<StatementSyntax>() ?? (SyntaxNode)call;
                    Builds ??= new BlazorPlace(path, PlaceOf(statement.GetLocation().GetLineSpan().StartLinePosition));
                    break;
            }
        }
    }

    /// <summary>The last word of every type a tree names by <c>typeof</c> or gives a method.</summary>
    public static IReadOnlySet<string> MentionsIn(SyntaxNode root) => Read.GetValue(root.SyntaxTree, _ => CallsIn(root)).Mentions;

    private static Calls CallsIn(SyntaxNode root)
    {
        List<(string, string?, InvocationExpressionSyntax)> named = [];
        HashSet<string> mentions = new(StringComparer.Ordinal);
        bool client = root.DescendantTokens().Any(static t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText == "WebAssemblyHostBuilder");
        foreach (SyntaxNode node in root.DescendantNodes())
        {
            switch (node)
            {
                case TypeOfExpressionSyntax type when !ComponentReading.NamesAssembly(type):
                    Mention(type.Type);
                    break;
                case InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name: var called, Expression: var on } } call:
                    string? given = called is GenericNameSyntax { TypeArgumentList.Arguments: [NameSyntax only] } ? ComponentReading.Last(only) : null;
                    string name = called.Identifier.ValueText;
                    switch (name)
                    {
                        case "MapRazorComponents":
                        case "Add" when given is not null && on.ToString().EndsWith("RootComponents", StringComparison.Ordinal):
                        case "AddInteractiveServerRenderMode" or "AddInteractiveWebAssemblyRenderMode" or "MapBlazorHub" or "RegisterCustomElement" or "RegisterForJavaScript":
                        case "Build" when client && call.ArgumentList.Arguments.Count == 0:
                            named.Add((name, given, call));
                            break;
                        default:
                            if (called is GenericNameSyntax generic)
                            {
                                foreach (TypeSyntax argument in generic.TypeArgumentList.Arguments)
                                {
                                    Mention(argument);
                                }
                            }
                            break;
                    }
                    break;
                case BaseObjectCreationExpressionSyntax or GenericNameSyntax { Parent: not MemberAccessExpressionSyntax }:
                    foreach (GenericNameSyntax generic in node.DescendantNodesAndSelf().OfType<GenericNameSyntax>())
                    {
                        foreach (TypeSyntax argument in generic.TypeArgumentList.Arguments)
                        {
                            Mention(argument);
                        }
                    }
                    break;
            }
        }
        return new Calls(named, mentions);

        void Mention(TypeSyntax type)
        {
            foreach (SimpleNameSyntax name in type.DescendantNodesAndSelf().OfType<SimpleNameSyntax>())
            {
                mentions.Add(name.Identifier.ValueText);
            }
        }
    }
}

/// <summary>The services code registers, read as the compiler binds it: every type named in a call given the services, a
/// method of the person's own read where it is written. A call of another's library, or one that registers a type not
/// written there, may register anything.</summary>
internal sealed class RegisteredServices
{
    private readonly HashSet<string> names = new(StringComparer.Ordinal);

    /// <summary>Whether a service's type is named by a call that registers services, whatever its type arguments.</summary>
    public bool Has(INamedTypeSymbol service) => names.Contains(service.OriginalDefinition.ToDisplayString());

    /// <summary>Takes in what a document registers; false where it may register what is not written there.</summary>
    public async Task<bool> AddAsync(Document document, Solution solution, CancellationToken cancel)
    {
        if (await document.GetSyntaxRootAsync(cancel).ConfigureAwait(false) is not { } root
            || !root.DescendantTokens().Any(static t => t.IsKind(SyntaxKind.IdentifierToken) && t.ValueText is "Services" or "IServiceCollection" or "ServiceCollection" or "ConfigureContainer"))
        {
            return true;
        }
        if (await document.GetSemanticModelAsync(cancel).ConfigureAwait(false) is not { } model)
        {
            return false;
        }
        // A type of another library's made with them may register anything too.
        if (root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>().Any(made => model.GetSymbolInfo(made, cancel).Symbol is IMethodSymbol constructor
            && constructor.Parameters.Any(static p => IsServices(p.Type)) && solution.GetProject(constructor.ContainingAssembly) is null))
        {
            return false;
        }
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            bool given = call.Expression is MemberAccessExpressionSyntax { Expression: var on } && IsServices(model.GetTypeInfo(on, cancel).Type)
                || call.ArgumentList.Arguments.Any(a => IsServices(model.GetTypeInfo(a.Expression, cancel).Type));
            if (model.GetSymbolInfo(call, cancel).Symbol is not IMethodSymbol method)
            {
                // One not bound, as while it is typed.
                if (given)
                {
                    return false;
                }
                continue;
            }
            if (method.Name == "ConfigureContainer")
            {
                return false;
            }
            if (!given && !TakesServices(method))
            {
                continue;
            }
            if (solution.GetProject(method.ContainingAssembly) is not null)
            {
                // One a generator writes is read by nobody here.
                if ((method.PartialImplementationPart ?? method).DeclaringSyntaxReferences.Any(r => solution.GetDocument(r.SyntaxTree) is null or SourceGeneratedDocument))
                {
                    return false;
                }
                continue;
            }
            // The plain collection's own members take a descriptor made anywhere.
            if (method.ContainingAssembly.Name is not { } assembly || !assembly.StartsWith("Microsoft.", StringComparison.Ordinal) || method.Name is "Add" or "Insert" or "TryAdd" or "TryAddEnumerable" or "Replace")
            {
                return false;
            }
            if (method.Parameters.Any(static p => p.Type is { Name: "Type", ContainingNamespace.Name: "System" })
                && call.ArgumentList.Arguments.Any(a => model.GetTypeInfo(a.Expression, cancel).Type is { Name: "Type", ContainingNamespace.Name: "System" } && a.Expression is not TypeOfExpressionSyntax))
            {
                return false;
            }
            foreach (ITypeSymbol type in method.TypeArguments.Concat(call.ArgumentList.DescendantNodes().OfType<TypeSyntax>().Select(t => model.GetSymbolInfo(t, cancel).Symbol).OfType<ITypeSymbol>()))
            {
                names.Add(type.OriginalDefinition.ToDisplayString());
            }
        }
        return true;
    }

    private static bool TakesServices(IMethodSymbol method) => IsServices(method.ReceiverType) || (method.ReducedFrom ?? method).Parameters.Any(static p => IsServices(p.Type));

    private static bool IsServices(ITypeSymbol? type) => type is not null && (Is(type) || type.AllInterfaces.Any(Is));

    /// <summary>Whether a type is the services' collection, or a client's program being built, which holds it.</summary>
    private static bool Is(ITypeSymbol type) => type is { Name: "IServiceCollection", ContainingNamespace: { Name: "DependencyInjection", ContainingNamespace.Name: "Extensions" } }
        or { Name: "WebAssemblyHostBuilder" };
}
