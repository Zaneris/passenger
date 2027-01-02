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
    /// to it is marked with, read by Passenger's extension from the code as the server holds it; none for a Razor or Visual Basic file, nor in a
    /// folder holding no Reqnroll or SpecFlow project, whose files ask nothing of the extension.</summary>
    internal async Task<IReadOnlyList<Diagnostic>> StepFindingsAsync(LspDocument lsp, CancellationToken cancel)
    {
        if (!lsp.IsCSharp || service.Session is not { } roslyn || service.HoldsStepDefinitions?.Invoke() != true)
        {
            return [];
        }
        TextSnapshot text = document.Text.Snapshot;
        string path = document.Path;
        StepsFound found;
        try
        {
            found = await roslyn.ExtensionAsync<StepsFound>(Handlers.StepBindings, new StepsRequest([], File: path), cancel);
        }
        catch (LanguageServerFailed)
        {
            return [];
        }
        // Each expression is parsed and each place's path made canonical: a file may hold hundreds of definitions.
        return await BackgroundWork.Run(() => Miscounted(found, text, path), cancel);
    }

    /// <summary>The marks of the definitions <paramref name="found"/> in the file at <paramref name="path"/> whose parameters no
    /// step's arguments fit, placed in its <paramref name="text"/>.</summary>
    private static IReadOnlyList<Diagnostic> Miscounted(StepsFound found, TextSnapshot text, string path)
    {
        ServerLines lines = ServerLines.Of(text);
        List<Diagnostic> marked = [];
        // A base class's definition is read once for each class deriving from it.
        HashSet<(int, int)> seen = [];
        foreach (ProjectStep step in found.Projects.SelectMany(p => p.Steps))
        {
            if ((step.Definition.ExpressionAt ?? step.Definition.MethodAt) is not { } at || !PathNames.Same(at.Path, path)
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
