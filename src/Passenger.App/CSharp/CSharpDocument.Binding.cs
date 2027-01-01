using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

public sealed partial class CSharpDocument
{
    private const string BindingDiagnosticSource = "Passenger.Binding";

    /// <summary>The names the file gives ASP.NET for a model (<c>[Bind]</c>, TryUpdateModel, the class of its <c>[MetadataType]</c>) that it finds
    /// no property for, each a warning where it stands: the code builds, and the field is silently not filled in, or not checked. Asked only of a
    /// file that gives any.</summary>
    internal async Task<IReadOnlyList<Diagnostic>> BindingFindingsAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (!lsp.IsCSharp || !Holds(["Bind", "UpdateModel", "MetadataType"]))
        {
            return [];
        }
        IReadOnlyList<BoundMissing> missing;
        try
        {
            missing = await lsp.BoundMissingAsync(cancel);
        }
        catch (LanguageServerFailed)
        {
            // The file's other findings stand; these are asked for again at its next pull.
            return [];
        }
        return [.. missing.Select(m => Own(BindingDiagnosticSource, m.Cased is { } cased
                ? AssistWords.BoundNameCased(name: Words.Verbatim(m.Name), property: Words.Verbatim(cased))
                : m.Metadata is { } metadata ? AssistWords.BoundTwinMissing(metadata: Words.Verbatim(metadata), model: Words.Verbatim(m.Model), name: Words.Verbatim(m.Name))
                : AssistWords.BoundNameMissing(model: Words.Verbatim(m.Model), name: Words.Verbatim(m.Name)),
            new LspRange(new LspPosition(m.Start.Line, m.Start.Character), new LspPosition(m.End.Line, m.End.Character)), m))];
    }
}
