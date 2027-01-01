using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;

namespace Passenger.App.CSharp;

public sealed partial class CSharpDocument
{
    private const string BindingDiagnosticSource = "Passenger.Binding";

    /// <summary>The names in the file's <c>[Bind]</c>s that ASP.NET finds no property for, each a warning where it stands: the code builds,
    /// and the field is silently not filled in. Asked only of a file that writes the attribute.</summary>
    internal async Task<IReadOnlyList<Diagnostic>> BindingFindingsAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (!lsp.IsCSharp || !Holds(["Bind"]))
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
                : AssistWords.BoundNameMissing(model: Words.Verbatim(m.Model), name: Words.Verbatim(m.Name)),
            new LspRange(new LspPosition(m.Start.Line, m.Start.Character), new LspPosition(m.End.Line, m.End.Character)), m))];
    }
}
