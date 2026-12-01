using System.Composition;
using System.Text.Json.Serialization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.LanguageServer;
using Microsoft.CodeAnalysis.LanguageServer.Handler;
using Microsoft.CodeAnalysis.MetadataAsSource;
using Microsoft.CodeAnalysis.Options;
using Microsoft.CodeAnalysis.Shared.Extensions;
using Roslyn.LanguageServer.Protocol;
using LspLocation = Roslyn.LanguageServer.Protocol.Location;

namespace Passenger.Roslyn.Extension;

internal sealed record HoverDeclarationParams(
    [property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
    [property: JsonPropertyName("symbolKey")] string SymbolKey);

/// <summary><see cref="ExtensionMethods.HoverDeclaration"/>: where the symbol a part of a hover's signature names by its key
/// (<see cref="CodePart.Declaration"/>) is declared (<see cref="LibraryCode.DeclaredAsync"/>); none where the key names
/// nothing in the document's compilation now. Asked only as a part is clicked.</summary>
[ExportCSharpVisualBasicStatelessLspService(typeof(HoverDeclarations)), Shared]
[Method(ExtensionMethods.HoverDeclaration)]
[method: ImportingConstructor]
internal sealed class HoverDeclarations(IGlobalOptionService options, IMetadataAsSourceFileService metadata)
    : ILspServiceDocumentRequestHandler<HoverDeclarationParams, LspLocation[]>
{
    public bool MutatesSolutionState => false;

    public bool RequiresLSPSolution => true;

    public TextDocumentIdentifier GetTextDocumentIdentifier(HoverDeclarationParams request) => request.TextDocument;

    public async Task<LspLocation[]> HandleRequestAsync(HoverDeclarationParams request, RequestContext context, CancellationToken cancellationToken)
    {
        if (await context.GetDocumentAsync(cancellationToken).ConfigureAwait(false) is not { } document
            || await document.Project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation
            || Resolve(request.SymbolKey, compilation, cancellationToken) is not { } symbol)
        {
            return [];
        }
        Microsoft.CodeAnalysis.Workspace workspace = await context.GetRequiredWorkspaceAsync(cancellationToken).ConfigureAwait(false);
        return await LibraryCode.DeclaredAsync(symbol, document.Project, workspace, metadata, options, cancellationToken).ConfigureAwait(false);
    }

    private static ISymbol? Resolve(string key, Compilation compilation, CancellationToken cancel)
    {
        ISymbol? symbol = SymbolKey.ResolveString(key, compilation, cancellationToken: cancel).Symbol;
        return (symbol is IAliasSymbol alias ? alias.Target : symbol)?.GetOriginalUnreducedDefinition();
    }
}
