using System.Composition;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CodeAnalysis.LanguageServer.Handler.TypeHierarchy;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Microsoft.CodeAnalysis.Text;
using Microsoft.CodeAnalysis.TypeHierarchy;
using Roslyn.LanguageServer.Protocol;

namespace Passenger.Roslyn.Extension;

/// <summary><see cref="ExtensionMethods.Subtypes"/>: typeHierarchy/subtypes, the types deriving from the item's type or
/// implementing it, found from the type as every project compiling its file has it (its linked symbols: a file another
/// project links, each framework of a multi-targeted project), each once by where it is declared, its item made by the
/// server's own parts. Null where the item's type is no longer there.</summary>
[Method(ExtensionMethods.Subtypes)]
internal sealed class LinkedSubtypesHandler : ILspServiceDocumentRequestHandler<TypeHierarchySubtypesParams, TypeHierarchyItem[]?>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => true;

    public TextDocumentIdentifier GetTextDocumentIdentifier(TypeHierarchySubtypesParams request) => TypeHierarchyHelpers.GetResolveData(request.Item).TextDocument;

    public async Task<TypeHierarchyItem[]?> HandleRequestAsync(TypeHierarchySubtypesParams request, RequestContext context, CancellationToken cancellationToken)
    {
        Document document = await context.GetRequiredDocumentAsync(cancellationToken).ConfigureAwait(false);
        Solution solution = document.Project.Solution;
        if (await TypeHierarchyHelpers.GetTypeSymbolAsync(request.Item, solution, cancellationToken).ConfigureAwait(false) is not { } type)
        {
            return null;
        }
        ITypeHierarchyService hierarchy = document.GetRequiredLanguageService<ITypeHierarchyService>();
        HashSet<(string?, TextSpan)> declared = [];
        List<TypeHierarchyItem> items = [];
        foreach (INamedTypeSymbol linked in (await SymbolFinder.FindLinkedSymbolsAsync(type, solution, cancellationToken).ConfigureAwait(false)).OfType<INamedTypeSymbol>())
        {
            foreach (INamedTypeSymbol derived in await hierarchy.GetDerivedTypesAndImplementationsAsync(solution, linked, transitive: false, cancellationToken).ConfigureAwait(false))
            {
                if (derived.Locations.FirstOrDefault(l => l.IsInSource) is { } place && !declared.Add((place.SourceTree?.FilePath, place.SourceSpan)))
                {
                    continue;
                }
                if (await TypeHierarchyHelpers.CreateItemAsync(derived, solution, cancellationToken).ConfigureAwait(false) is { } item)
                {
                    items.Add(item);
                }
            }
        }
        return [.. items];
    }
}

[ExportCSharpVisualBasicLspServiceFactory(typeof(LinkedSubtypesHandler), WellKnownLspServerKinds.Any)]
[Shared]
internal sealed class LinkedSubtypesHandlerFactory : ILspServiceFactory
{
    public ILspService CreateILspService(LspServices lspServices, WellKnownLspServerKinds serverKind) => new LinkedSubtypesHandler();
}
