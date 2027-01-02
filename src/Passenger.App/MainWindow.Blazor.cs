using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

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
            return IntoCodeFixes(file, offset);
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
        foreach ((TextRange range, StrangerMark stranger) in features.BlazorMarksOn<StrangerMark>(line))
        {
            if (stranger.Meant is { } meant)
            {
                fixes.Add(new EditorFix(AssistWords.ParameterMeant(Words.Code(meant)), AssistWords.ParameterUnknownDetail, range, meant));
            }
            int start = range.Start;
            while (start > 0 && char.IsWhiteSpace(file.Text.Snapshot[start - 1]))
            {
                start--;
            }
            fixes.Add(new EditorFix(AssistWords.ParameterRemoved(Words.Code(stranger.Name)), AssistWords.ParameterUnknownDetail, new TextRange(start, range.Start - start + stranger.Length), string.Empty));
        }
        foreach ((TextRange range, FormMark form) in features.BlazorMarksOn<FormMark>(line))
        {
            string written = $"{form.Attribute}=\"{form.Free}\"";
            // A name shared is the attribute marked; a form with none has the tag's name marked, which it goes after.
            fixes.Add(form.Shared ? new EditorFix(AssistWords.FormNameChanged(Words.Code(form.Free)), AssistWords.FormNameDetail, range, written)
                : new EditorFix(AssistWords.FormNameAdded(Words.Code(form.Attribute)), AssistWords.FormNameDetail, new TextRange(range.End, 0), " " + written));
        }
        foreach ((_, StaticMark still) in features.BlazorMarksOn<StaticMark>(line).Take(1))
        {
            fixes.Add(RenderModeFix(file, still));
        }
        return fixes;
    }

    /// <summary>Move into @code, offered on the line that names a code-behind's class.</summary>
    private IReadOnlyList<EditorFix> IntoCodeFixes(OpenDocument file, int offset)
    {
        if (!file.Path.EndsWith(RazorFiles.Component + ".cs", StringComparison.OrdinalIgnoreCase) || Navigation.CodeBehind.PartnerOf(file.Path) is not { } markup || file.Syntax is not { } syntax)
        {
            return [];
        }
        TextSnapshot text = file.Text.Snapshot;
        int line = text.GetLineFromOffset(offset);
        return syntax.Current.Root.DescendantNodes().OfType<Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax>()
                .Any(c => c.Identifier.ValueText == Path.GetFileNameWithoutExtension(markup) && c.Identifier.SpanStart <= text.Length && text.GetLineFromOffset(c.Identifier.SpanStart) == line)
            ? [new EditorFix(AssistWords.MoveIntoCode, AssistWords.RefactoringKind, new TextRange(offset, 0), string.Empty) { Elsewhere = (_, _) => assist.MoveIntoCodeAsync(file) }]
            : [];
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

    /// <summary>A component moved into the client's folder with what is nested under it, the files that show it following as
    /// they follow any move of it, one command of Undo.</summary>
    private async Task<RefactorOutcome> MoveToClientAsync(UnsentMark unsent)
    {
        string file = PathNames.Canonical(unsent.File);
        string client = PathNames.Canonical(unsent.Client);
        Words title = AssistWords.MoveComponent(component: Words.Code(unsent.Component), client: Words.Verbatim(Path.GetFileNameWithoutExtension(client)));
        using CommandHistory.Recording recording = Editors.Commands.RecordWrites(title);
        (IReadOnlyList<string> put, Words? said, IReadOnlyList<string> followed) = await PutWithinAsync([file], Path.GetDirectoryName(client)!, copy: false, recording);
        if (put.Count == 0)
        {
            return RefactorOutcome.Refused(said ?? AssistWords.ComponentNotMoved(Words.Verbatim(Path.GetFileName(file))));
        }
        Words moved = AssistWords.ComponentMoved(component: Words.Code(unsent.Component), client: Words.Verbatim(Path.GetFileNameWithoutExtension(client)));
        return new RefactorOutcome(said is null ? moved : Clauses.Then(moved, said), null,
            [.. put.Take(1).Concat(followed).Distinct(PathNames.Comparer).Select(static p => new RefactoredFile(p, RefactoredChange.Changed, []))], []);
    }
}
