using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.Text;

namespace Passenger.Roslyn.Extension;

/// <summary>The counts of the signposts above a document's declarations on screen, in one request: each declaration's
/// usages, the places Find Usages finds for it (<see cref="UsesAsync"/>), and what implements, overrides or derives from
/// it, found in-process; asked for, the places its usages count, so a list of them is the count's own. What was found is
/// kept for each version of the solution, so scrolling back over what was counted, or pressing what was, asks nothing
/// again.</summary>
public sealed class Signposts : IExtensionDocumentMessageHandler<SignpostsAsked, SignpostsFound>
{
    private static readonly ConditionalWeakTable<Solution, Found> Kept = [];

    public async Task<SignpostsFound> ExecuteAsync(SignpostsAsked message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        Document document = context.Document();
        Solution solution = context.Solution;
        SourceText text = await document.GetTextAsync(cancellationToken).ConfigureAwait(false);
        SemanticModel? model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        SyntaxNode? root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        Found kept = Kept.GetOrCreateValue(solution);
        List<SignpostCount> counts = [];
        foreach (Place at in message.At)
        {
            ISymbol? symbol = model is null || root is null || at.Line >= text.Lines.Count ? null
                : DeclaredAt(model, root, WrittenPlaces.Offset(text, at), cancellationToken);
            if (symbol is null)
            {
                counts.Add(new SignpostCount(null, null));
                continue;
            }
            (ProjectId, string) key = (document.Project.Id, symbol.GetDocumentationCommentId() ?? symbol.ToDisplayString());
            IReadOnlyList<(Document Document, TextSpan Span)>? uses = null;
            if (message.Usages && !kept.Uses.TryGetValue(key, out uses))
            {
                uses = kept.Uses[key] = await UsesAsync(symbol, solution, cancellationToken).ConfigureAwait(false);
            }
            int? inheriting = null;
            if (message.Inheriting && !kept.Inheriting.TryGetValue(key, out inheriting))
            {
                inheriting = kept.Inheriting[key] = await InheritingAsync(symbol, solution, cancellationToken).ConfigureAwait(false);
            }
            counts.Add(new SignpostCount(uses?.Count, inheriting,
                message.Places && uses is not null ? await PlacesAsync(uses, cancellationToken).ConfigureAwait(false) : null));
        }
        return new SignpostsFound(counts);
    }

    /// <summary>The symbol a declaration whose name stands at a position declares.</summary>
    private static ISymbol? DeclaredAt(SemanticModel model, SyntaxNode root, int position, CancellationToken cancel)
    {
        SyntaxToken token = root.FindToken(position);
        for (SyntaxNode? node = token.Parent; node is not null; node = node.Parent)
        {
            if (model.GetDeclaredSymbol(node, cancel) is { } declared)
            {
                return declared;
            }
        }
        return null;
    }

    /// <summary>The places that use a symbol as the server's Find Usages finds them, by its search from a symbol: its own uses,
    /// those using it unnamed among them (a target-typed <c>new()</c>, a foreach's GetEnumerator), a type's constructors'
    /// calls, and the uses of what it reaches one way through its hierarchy (an interface or virtual member's implementations
    /// and overrides, the member an implementation or override stands for); no declaration, none a <c>#line hidden</c> hides,
    /// each once, in the order found.</summary>
    private static async Task<IReadOnlyList<(Document Document, TextSpan Span)>> UsesAsync(ISymbol symbol, Solution solution, CancellationToken cancel)
    {
        HashSet<(DocumentId, TextSpan)> seen = [];
        List<(Document, TextSpan)> places = [];
        foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(symbol, solution, FindReferencesSearchOptions.GetFeatureOptionsForStartingSymbol(symbol), cancel).ConfigureAwait(false))
        {
            foreach (ReferenceLocation place in referenced.Locations)
            {
                TextSpan span = place.Location.SourceSpan;
                if (place.Location.SourceTree is { } tree && !tree.IsHiddenPosition(span.Start, cancel) && seen.Add((place.Document.Id, span)))
                {
                    places.Add((place.Document, span));
                }
            }
        }
        return places;
    }

    /// <summary>The places a count counted as the server names them: their documents' URIs and their ends.</summary>
    private static async Task<IReadOnlyList<UriSpan>> PlacesAsync(IReadOnlyList<(Document Document, TextSpan Span)> uses, CancellationToken cancel)
    {
        List<UriSpan> named = new(uses.Count);
        foreach ((Document document, TextSpan span) in uses)
        {
            named.Add(await PartialHalf.SpanAsync(document, span, cancel).ConfigureAwait(false));
        }
        return named;
    }

    /// <summary>What one version of the solution was found to have: each symbol's uses and what inherits from it, by the
    /// project declaring it and its id, which another project may give a symbol of its own.</summary>
    private sealed class Found
    {
        public ConcurrentDictionary<(ProjectId, string), IReadOnlyList<(Document Document, TextSpan Span)>> Uses { get; } = [];

        public ConcurrentDictionary<(ProjectId, string), int?> Inheriting { get; } = [];
    }

    /// <summary>What implements an interface or its member, overrides an abstract or virtual member, or derives from an
    /// abstract class; null for a symbol nothing may.</summary>
    private static async Task<int?> InheritingAsync(ISymbol symbol, Solution solution, CancellationToken cancel) => symbol switch
    {
        INamedTypeSymbol { TypeKind: TypeKind.Interface } type =>
            (await SymbolFinder.FindImplementationsAsync(type, solution, transitive: true, cancellationToken: cancel).ConfigureAwait(false)).Count(),
        INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: true } type =>
            (await SymbolFinder.FindDerivedClassesAsync(type, solution, transitive: true, cancellationToken: cancel).ConfigureAwait(false)).Count(),
        INamedTypeSymbol => null,
        { IsStatic: true } or { IsSealed: true } => null,
        { ContainingType.TypeKind: TypeKind.Interface } =>
            (await SymbolFinder.FindImplementationsAsync(symbol, solution, cancellationToken: cancel).ConfigureAwait(false)).Count(),
        { IsAbstract: true } or { IsVirtual: true } =>
            (await SymbolFinder.FindOverridesAsync(symbol, solution, cancellationToken: cancel).ConfigureAwait(false)).Count(),
        _ => null,
    };
}
