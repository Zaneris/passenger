using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Extensions;
using Microsoft.CodeAnalysis.OrganizeImports;
using Microsoft.CodeAnalysis.RemoveUnnecessaryImports;
using Microsoft.CodeAnalysis.Shared.Extensions;

namespace Passenger.Roslyn.Extension;

/// <summary>A document's usings tidied as the server's own code cleanup tidies them: those nothing needs removed, then the
/// rest put in the order its .editorconfig asks, by the server's services for each, with no analyzer run and no list of
/// fixes made, as the edits to the document's text.</summary>
public sealed class TidyUsings : IExtensionDocumentMessageHandler<UsingsAsked, UsingsTidied>
{
    public async Task<UsingsTidied> ExecuteAsync(UsingsAsked message, ExtensionDocumentMessageContext context, CancellationToken cancellationToken)
    {
        Document document = context.Document();
        Document removed = await document.GetRequiredLanguageService<IRemoveUnnecessaryImportsService>()
            .RemoveUnnecessaryImportsAsync(document, cancellationToken).ConfigureAwait(false);
        OrganizeImportsOptions options = await removed.GetOrganizeImportsOptionsAsync(cancellationToken).ConfigureAwait(false);
        Document sorted = await removed.GetRequiredLanguageService<IOrganizeImportsService>()
            .OrganizeImportsAsync(removed, options, cancellationToken).ConfigureAwait(false);
        bool anyRemoved = await ChangedAsync(document, removed, cancellationToken).ConfigureAwait(false);
        bool anySorted = await ChangedAsync(removed, sorted, cancellationToken).ConfigureAwait(false);
        return new UsingsTidied(anyRemoved, anySorted, await Changes.BetweenAsync(document.Project.Solution, sorted.Project.Solution, cancellationToken).ConfigureAwait(false));
    }

    private static async Task<bool> ChangedAsync(Document before, Document after, CancellationToken cancel) =>
        before != after && !(await before.GetTextAsync(cancel).ConfigureAwait(false)).ContentEquals(await after.GetTextAsync(cancel).ConfigureAwait(false));
}
