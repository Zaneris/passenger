using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.App;

/// <summary>The fixes of a Blazor component's mistakes of where it runs (<see cref="CSharpDocument.BlazorFindingsAsync"/>): a
/// component moved to the client that is sent to the browser, the place a service is registered there opened, and
/// <c>@rendermode</c> given to a component nothing makes interactive.</summary>
public partial class MainWindow
{
    private IReadOnlyList<EditorFix> BlazorFixes(OpenDocument file, int offset)
    {
        if (session.CSharp?.For(file) is not { Lsp: { IsRazor: true } lsp } features)
        {
            return [];
        }
        int line = lsp.PositionOf(offset).Line;
        List<EditorFix> fixes = [];
        foreach ((TextRange range, UnsentMark unsent) in features.BlazorMarksOn<UnsentMark>(line).DistinctBy(m => m.Mark.Component))
        {
            fixes.Add(new EditorFix(AssistWords.MoveComponent(component: Words.Code(unsent.Component), client: Words.Verbatim(Path.GetFileNameWithoutExtension(unsent.Client))), AssistWords.ComponentUnsentDetail, range, string.Empty)
            {
                Elsewhere = (_, _) => MoveToClientAsync(unsent),
            });
        }
        foreach ((TextRange range, UnregisteredMark lacks) in features.BlazorMarksOn<UnregisteredMark>(line).DistinctBy(m => m.Mark.Service))
        {
            string program = PathNames.Canonical(lacks.Program.Path);
            fixes.Add(new EditorFix(AssistWords.OpenToRegister(program: Words.Verbatim(Path.GetFileName(program)), service: Words.Code(lacks.Service)), AssistWords.ServiceUnregisteredDetail, range, string.Empty)
            {
                Answers = true,
                Opens = () => NavigateTo(program, new LspPosition(lacks.Program.At.Line, lacks.Program.At.Character)),
            });
        }
        foreach ((_, StaticMark still) in features.BlazorMarksOn<StaticMark>(line).Take(1))
        {
            fixes.Add(RenderModeFix(file, still));
        }
        return fixes;
    }

    /// <summary><c>@rendermode</c> written under the component's own directives, worked out again as it is chosen.</summary>
    private EditorFix RenderModeFix(OpenDocument file, StaticMark still)
    {
        TextSnapshot text = file.Text.Snapshot;
        int at = still.Line < text.LineCount ? text.GetLineStart(still.Line) : text.Length;
        string written = Directive(text, at, $"@rendermode {still.Mode}", file.Text.LineEnding);
        return new EditorFix(AssistWords.AddRenderMode(Words.Code($"@rendermode {still.Mode}")), AssistWords.NothingInteractiveDetail, new TextRange(at, 0), string.Empty)
        {
            Edits = [new TextEdit(at, 0, written)],
            Again = _ => session.CSharp?.For(file)?.BlazorMarksOn<StaticMark>(null) is [(_, var now), ..] ? RenderModeFix(file, now) : null,
        };
    }

    /// <summary>A directive on a line of its own from a line's start, or after a last line that ends in no break.</summary>
    private static string Directive(TextSnapshot text, int at, string directive, string eol) =>
        at > 0 && at == text.Length && text[at - 1] is not ('\n' or '\r') ? eol + directive : directive + eol;

    /// <summary>A component moved into the client's folder with what is nested under it, and each file showing it given the
    /// <c>@using</c> it lacks for its namespace there, one command of Undo.</summary>
    private async Task<RefactorOutcome> MoveToClientAsync(UnsentMark unsent)
    {
        string file = PathNames.Canonical(unsent.File);
        string client = PathNames.Canonical(unsent.Client);
        Words title = AssistWords.MoveComponent(component: Words.Code(unsent.Component), client: Words.Verbatim(Path.GetFileNameWithoutExtension(client)));
        using CommandHistory.Recording recording = Editors.Commands.RecordWrites(title);
        (IReadOnlyList<string> put, Words? unput) = await PutWithinAsync([file], Path.GetDirectoryName(client)!, copy: false, recording);
        if (put.Count == 0)
        {
            return RefactorOutcome.Refused(unput ?? AssistWords.ComponentNotMoved(Words.Verbatim(Path.GetFileName(file))));
        }
        List<RefactoredFile> changed = [new RefactoredFile(put[0], RefactoredChange.Changed, [])];
        if (unsent.Unseeing.Count > 0)
        {
            XamlFileChange[] usings = [.. unsent.Unseeing.Select(u => new XamlFileChange(PathNames.Canonical(u.Path), text => Using(text, u.At.Line, unsent.Namespace)))];
            foreach (XamlFileChange each in usings)
            {
                recording.Watch(each.Path);
            }
            if (await assist.ChangeFilesAsync(title, usings, recording) is { } refused)
            {
                return RefactorOutcome.Refused(await recording.TakenBackAsync(refused));
            }
            if (await recording.LandedAsync(waiting => status.Text = waiting) is [(string unwritten, Exception why), ..])
            {
                return RefactorOutcome.Refused(await recording.TakenBackAsync(WorkspaceEdits.Unwritten(unwritten, why)));
            }
            changed.AddRange(usings.Select(u => new RefactoredFile(u.Path, RefactoredChange.Changed, [])));
        }
        return new RefactorOutcome(AssistWords.ComponentMoved(component: Words.Code(unsent.Component), client: Words.Verbatim(Path.GetFileNameWithoutExtension(client))), null, changed, []);
    }

    /// <summary>The edit giving a component's text <c>@using</c> of a namespace on a line.</summary>
    private static IReadOnlyList<TextEdit> Using(string text, int line, string space)
    {
        TextSnapshot snapshot = TextSnapshot.From(text);
        int at = line < snapshot.LineCount ? snapshot.GetLineStart(line) : snapshot.Length;
        return [new TextEdit(at, 0, Directive(snapshot, at, $"@using {space}", TextDocument.DetectLineEnding(text)))];
    }
}
