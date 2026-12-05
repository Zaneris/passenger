using Passenger.App.Bdd;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Workspace.Gherkin;

namespace Passenger.App.CSharp;

public sealed partial class CSharpDocument
{
    private const string StepsDiagnosticSource = "Passenger.Steps";

    /// <summary>The file's regular-expression step definitions whose methods take more or fewer parameters than their steps give
    /// (<see cref="StepCounts.Miscounted"/>), each an error on its expression (else its method's name) in the words a step bound
    /// to it is marked with, read by Passenger's extension from the code as the server holds it; none for a Razor file.</summary>
    internal async Task<IReadOnlyList<Diagnostic>> StepFindingsAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (lsp.IsRazor || service.Session is not { } roslyn)
        {
            return [];
        }
        TextSnapshot text = document.Text.Snapshot;
        StepsFound found;
        try
        {
            found = await roslyn.ExtensionAsync<StepsFound>(Handlers.StepBindings, new StepsRequest([], File: document.Path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
        ServerLines lines = ServerLines.Of(text);
        List<Diagnostic> marked = [];
        // A base class's definition is read once for each class deriving from it.
        HashSet<(int, int)> seen = [];
        foreach (ProjectStep step in found.Projects.SelectMany(p => p.Steps))
        {
            if ((step.Definition.ExpressionAt ?? step.Definition.MethodAt) is not { } at || !PathNames.Same(at.Path, document.Path)
                || !seen.Add((at.At.Line, at.At.Character)) || StepCounts.Miscounted(StepCatalog.BindingOf(step)) is not { } said)
            {
                continue;
            }
            int start = lines.OffsetOf(at.At.Line, at.At.Character);
            marked.Add(new Diagnostic
            {
                Range = new LspRange(lines.PositionOf(start), lines.PositionOf(Math.Min(text.Length, start + at.Length))),
                Severity = DiagnosticSeverity.Error,
                Source = StepsDiagnosticSource,
                Message = said.English,
                Worded = said,
            });
        }
        return marked;
    }
}
