using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.Text;
using Passenger.Core;

namespace Passenger.Roslyn.Extension;

/// <summary>The counts of the signposts above a document's declarations on screen, in one request: each declaration's
/// usages, the places Find Usages finds for it (<see cref="UsesAsync"/>), those in generated code apart, and what implements, overrides or derives from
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
        List<ISymbol?> symbols = [.. message.At.Select(at => model is null || root is null || at.Line >= text.Lines.Count ? null
            : DeclaredAt(model, root, WrittenPlaces.Offset(text, at), cancellationToken))];
        return await CountedAsync(solution, document.Project.Id, model?.Compilation, symbols, message, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The counts of symbols a project declares, in the order given, null where none is.</summary>
    internal static async Task<SignpostsFound> CountedAsync(Solution solution, ProjectId project, Compilation? compilation, IReadOnlyList<ISymbol?> symbols, SignpostsAsked message, CancellationToken cancellationToken)
    {
        Found kept = Kept.GetOrCreateValue(solution);
        List<SignpostCount> counts = [];
        foreach (ISymbol? symbol in symbols)
        {
            // Each count reads every project that may use the symbol: none is begun while a person's question is answered.
            await AskedFirst.AnsweredAsync(cancellationToken).ConfigureAwait(false);
            if (symbol is null)
            {
                counts.Add(new SignpostCount(null, null));
                continue;
            }
            (ProjectId, string) key = (project, symbol.GetDocumentationCommentId() ?? symbol.ToDisplayString());
            IReadOnlyList<Use>? uses = null;
            if (message.Usages && !kept.Uses.TryGetValue(key, out uses))
            {
                uses = kept.Uses[key] = await UsesAsync(symbol, solution, cancellationToken).ConfigureAwait(false);
            }
            int? inheriting = null;
            if (message.Inheriting && !kept.Inheriting.TryGetValue(key, out inheriting))
            {
                inheriting = kept.Inheriting[key] = await InheritingAsync(symbol, solution, cancellationToken).ConfigureAwait(false);
            }
            int? yours = uses?.Count(u => !u.Generated);
            counts.Add(new SignpostCount(yours, inheriting,
                message.Places && uses is not null ? await PlacesAsync(uses, cancellationToken).ConfigureAwait(false) : null,
                yours == 0 && OutsideCalls.Reach(symbol, compilation!, cancellationToken), (uses?.Count - yours) ?? 0));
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

    /// <summary>The places that use a symbol as the server's Find Usages finds them from it: its uses, unnamed ones too (a
    /// target-typed <c>new()</c>), its constructors' calls, and those of what it reaches one way through its hierarchy; no
    /// declaration, none a <c>#line hidden</c> hides but where its generator maps it (a Razor component's tag). Each place in
    /// the code counts once, in the order found, however many frameworks or projects compile its file; a generator's by the
    /// place it maps to, which is the person's code, else by its file in its project, which is generated.</summary>
    private static async Task<IReadOnlyList<Use>> UsesAsync(ISymbol symbol, Solution solution, CancellationToken cancel)
    {
        ConcurrentDictionary<string, HashSet<TextSpan>> seen = new(PathNames.Comparer);
        HashSet<UriSpan> mapped = [];
        List<Use> places = [];
        Dictionary<DocumentId, bool> generatedIn = [];
        foreach (ReferencedSymbol referenced in await SymbolFinder.FindReferencesAsync(symbol, solution, FindReferencesSearchOptions.GetFeatureOptionsForStartingSymbol(symbol), cancel).ConfigureAwait(false))
        {
            foreach (ReferenceLocation place in referenced.Locations)
            {
                TextSpan span = place.Location.SourceSpan;
                if (place.Location.SourceTree is not { } tree || !seen.GetOrAdd(FileOf(place.Document), _ => []).Add(span))
                {
                    continue;
                }
                UriSpan? written = place.Document is SourceGeneratedDocument generated ? await WrittenPlaces.MappedAsync(generated, span, cancel).ConfigureAwait(false) : null;
                if (written is null ? !tree.IsHiddenPosition(span.Start, cancel) : mapped.Add(written))
                {
                    if (!generatedIn.TryGetValue(place.Document.Id, out bool made))
                    {
                        generatedIn[place.Document.Id] = made = await GeneratedDocuments.IsGeneratedAsync(place.Document, cancel).ConfigureAwait(false);
                    }
                    places.Add(new Use(place.Document, span, made && written is null));
                }
            }
        }
        return places;
    }

    /// <summary>The file a document is of, the same in each framework and project compiling it; a generator's in its project's,
    /// as another's may write one of the same name.</summary>
    private static string FileOf(Document document) => document is SourceGeneratedDocument ? $"{document.Project.FilePath}\n{document.FilePath}" : document.FilePath ?? document.Id.ToString();

    /// <summary>The places a signpost counted, a use in generated code taken back to where it was written as the server takes a
    /// reference's, so the list is Find Usages' own: one written of no line stays in the generated code.</summary>
    private static async Task<IReadOnlyList<UriSpan>> PlacesAsync(IReadOnlyList<Use> uses, CancellationToken cancel)
    {
        List<UriSpan> named = new(uses.Count);
        foreach ((Document document, TextSpan span, _) in uses)
        {
            UriSpan? written = document is SourceGeneratedDocument generated
                ? await WrittenPlaces.MappedAsync(generated, span, cancel).ConfigureAwait(false) : null;
            named.Add(written ?? await PartialHalf.SpanAsync(document, span, cancel).ConfigureAwait(false));
        }
        return named;
    }

    /// <summary>A place using a symbol, and whether it is in generated code (<see cref="GeneratedDocuments"/>).</summary>
    private readonly record struct Use(Document Document, TextSpan Span, bool Generated);

    /// <summary>What one version of the solution was found to have: each symbol's uses and what inherits from it, by the
    /// project declaring it and its id, which another project may give a symbol of its own.</summary>
    private sealed class Found
    {
        public ConcurrentDictionary<(ProjectId, string), IReadOnlyList<Use>> Uses { get; } = [];

        public ConcurrentDictionary<(ProjectId, string), int?> Inheriting { get; } = [];
    }

    /// <summary>How many types or members implement an interface or its member, override an abstract or virtual member, or
    /// derive from an abstract class, found from the symbol as each target framework of its project has it (its linked
    /// symbols), as a project referencing another of them uses that one, each counted once by where it is declared, as
    /// Go to Implementation lists them; null for a symbol nothing may.</summary>
    private static async Task<int?> InheritingAsync(ISymbol symbol, Solution solution, CancellationToken cancel)
    {
        if (!Inheritable(symbol))
        {
            return null;
        }
        HashSet<(string?, TextSpan)> declared = [];
        foreach (ISymbol linked in await SymbolFinder.FindLinkedSymbolsAsync(symbol, solution, cancel).ConfigureAwait(false))
        {
            foreach (ISymbol inheriting in await InheritorsAsync(linked, solution, cancel).ConfigureAwait(false))
            {
                if (inheriting.Locations.FirstOrDefault() is { } place)
                {
                    declared.Add((place.SourceTree?.FilePath, place.SourceSpan));
                }
            }
        }
        return declared.Count;
    }

    /// <summary>Whether anything may implement, override or derive from a symbol (<see cref="InheritorsAsync"/>).</summary>
    private static bool Inheritable(ISymbol symbol) => symbol switch
    {
        INamedTypeSymbol { TypeKind: TypeKind.Interface } or INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: true } => true,
        INamedTypeSymbol or { IsStatic: true } or { IsSealed: true } => false,
        { ContainingType.TypeKind: TypeKind.Interface } or { IsAbstract: true } or { IsVirtual: true } => true,
        _ => false,
    };

    /// <summary>What implements, overrides or derives from a symbol that anything may (<see cref="Inheritable"/>).</summary>
    private static async Task<IEnumerable<ISymbol>> InheritorsAsync(ISymbol symbol, Solution solution, CancellationToken cancel) => symbol switch
    {
        INamedTypeSymbol { TypeKind: TypeKind.Interface } type =>
            await SymbolFinder.FindImplementationsAsync(type, solution, transitive: true, cancellationToken: cancel).ConfigureAwait(false),
        INamedTypeSymbol type => await SymbolFinder.FindDerivedClassesAsync(type, solution, transitive: true, cancellationToken: cancel).ConfigureAwait(false),
        { ContainingType.TypeKind: TypeKind.Interface } => await SymbolFinder.FindImplementationsAsync(symbol, solution, cancellationToken: cancel).ConfigureAwait(false),
        _ => await SymbolFinder.FindOverridesAsync(symbol, solution, cancellationToken: cancel).ConfigureAwait(false),
    };
}

/// <summary>The counts of the signposts above what a Razor file's <c>@code</c> declares (<see cref="Signposts"/>): each member found
/// in the C# Razor's generator makes of the file, by the place its name is written at in the file itself. A member is one symbol
/// however many documents the generator makes, and one with what the code-behind declares, so nothing counts twice.</summary>
public sealed class RazorSignposts : IExtensionWorkspaceMessageHandler<RazorSignpostsAsked, SignpostsFound>
{
    public async Task<SignpostsFound> ExecuteAsync(RazorSignpostsAsked message, ExtensionWorkspaceMessageContext context, CancellationToken cancellationToken)
    {
        Solution solution = context.Solution;
        if (SyntaxReads.MarkupAt(solution, message.Path) is not { } razor)
        {
            return new SignpostsFound([.. message.Of.At.Select(static _ => new SignpostCount(null, null))]);
        }
        SourceText text = await razor.GetTextAsync(cancellationToken).ConfigureAwait(false);
        int[] asked = [.. message.Of.At.Select(at => at.Line >= text.Lines.Count ? -1 : Changes.OffsetIn(text, at))];
        Dictionary<int, ISymbol> declared = [];
        Compilation? compilation = null;
        IReadOnlyDictionary<string, string> files = SymbolNames.RazorFilesOf(razor.Project);
        foreach (SourceGeneratedDocument made in await razor.Project.GetSourceGeneratedDocumentsAsync(cancellationToken).ConfigureAwait(false))
        {
            if (SymbolNames.RazorFileOf(made, files) != razor.FilePath || await made.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root
                || await made.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
            {
                continue;
            }
            compilation = model.Compilation;
            foreach ((SyntaxNode node, TextSpan name) in Names(root))
            {
                if (await MadeCode.SourceOfAsync(solution, made, name, cancellationToken).ConfigureAwait(false) is { } at && at.File.Id == razor.Id && asked.Contains(at.Span.Start)
                    && model.GetDeclaredSymbol(node, cancellationToken) is { } symbol)
                {
                    declared.TryAdd(at.Span.Start, symbol);
                }
            }
        }
        return await Signposts.CountedAsync(solution, razor.Project.Id, compilation, [.. asked.Select(a => declared.GetValueOrDefault(a))], message.Of, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>What a file declares that a signpost may stand above, each with where its name is.</summary>
    private static IEnumerable<(SyntaxNode Node, TextSpan Name)> Names(SyntaxNode root) => root.DescendantNodes(static n => n is not (BlockSyntax or ArrowExpressionClauseSyntax or EqualsValueClauseSyntax)).Select(static node => (node, (node switch
    {
        BaseTypeDeclarationSyntax type => type.Identifier,
        DelegateDeclarationSyntax type => type.Identifier,
        MethodDeclarationSyntax method => method.Identifier,
        ConstructorDeclarationSyntax constructor => constructor.Identifier,
        PropertyDeclarationSyntax property => property.Identifier,
        IndexerDeclarationSyntax indexer => indexer.ThisKeyword,
        EventDeclarationSyntax happening => happening.Identifier,
        EnumMemberDeclarationSyntax member => member.Identifier,
        OperatorDeclarationSyntax operation => operation.OperatorToken,
        VariableDeclaratorSyntax { Parent.Parent: BaseFieldDeclarationSyntax } field => field.Identifier,
        _ => default,
    }).Span)).Where(static n => n.Item2.Length > 0);
}
