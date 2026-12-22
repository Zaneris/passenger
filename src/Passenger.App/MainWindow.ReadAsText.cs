using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Passenger.App.Vcs;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Read as Text: what the thing with the keys says, opened as plain text in the one view a screen reader reads
/// line by line (<see cref="PlainTextView"/>), Escape giving the keys back to where they were: in the terminal its last
/// command and output, in a diff its changes, in the Tests window the chosen test's result, in Problems the chosen problem,
/// in the status bar its last message, in the editor the problems on the caret's line, what the card at the caret says and
/// what the editor draws above, after and over the line (a signpost's counts, or why it has none; a stop's values and run
/// time, pinned values, code a stop won't run).</summary>
public partial class MainWindow
{
    /// <summary>A thing's text to read: what it is, how it is read, and what is said where it says nothing.</summary>
    private sealed record Readable(Words Title, Func<CancellationToken, Task<string>> Text, Words None);

    private void AddReadAsText()
    {
        actions!.Add(new IdeAction(AppActions.ReadAsText, ActionTitles.ReadAsText, ActionGroups.View, context => IdeErrors.Observe(ReadAsTextAsync(context)))
        {
            WhyNot = context => context.ByAgent ? Refusals.AsksThePerson
                : Reading(context.Focused) is not null ? Refusals.ReadingAlready(KeyWords.Of(Avalonia.Input.Key.Escape))
                : ReadableAt(context) is null ? Refusals.NothingToRead
                : null,
            Menus = [new MenuPlace("View", 1, 3)],
            FromTerminal = true,
            Words = ["Accessible View", "Plain Text", "Screen Reader", "Read Aloud"],
        });
    }

    /// <summary>The text view open, while one is.</summary>
    public PlainTextView? PlainText => popups.Open as PlainTextView;

    /// <summary>Opens what the thing with the keys says as plain text (<see cref="ReadableAt"/>), or says why it cannot.</summary>
    private async Task ReadAsTextAsync(ActionContext context)
    {
        UiThread.Check();
        if (ReadableAt(context) is not { } readable)
        {
            Refuse(Refusals.NothingToRead);
            return;
        }
        string text = await readable.Text(CancellationToken.None);
        if (text.Length == 0)
        {
            Refuse(readable.None);
            return;
        }
        ShowAsText(readable.Title, text);
    }

    /// <summary>Text shown in the view to read, which has the keys until Escape or Close gives them back.</summary>
    public PlainTextView ShowAsText(Words title, string text)
    {
        UiThread.Check();
        PlainTextView view = new(title, text, () => popups.Close());
        popups.Show(view);
        return view;
    }

    /// <summary>The view an element is in, while it is in one.</summary>
    private static PlainTextView? Reading(object? focused) =>
        (focused as Visual)?.FindAncestorOfType<PlainTextView>(includeSelf: true);

    /// <summary>What the element with the keys says as text, by where it is: the terminal, a diff, the Tests window,
    /// Problems, the status bar, the files' editor; else the status bar's last message; null with none.</summary>
    private Readable? ReadableAt(ActionContext context)
    {
        Visual? focused = context.Focused as Visual;
        if (focused?.FindAncestorOfType<Terminal.TerminalView>(includeSelf: true) is { Session: { } session })
        {
            return new(WindowWords.ReadTerminal, _ => Task.FromResult(session.LastCommandText()), Refusals.NothingToRead);
        }
        if (focused?.FindAncestorOfType<DiffView>(includeSelf: true) is { } diff)
        {
            return new(WindowWords.ReadChanges(diff.Subject), _ => Task.FromResult(diff.ChangesAsText()), Refusals.NothingToRead);
        }
        if (context.ToolWindow?.Id == ToolWindowIds.Tests || (focused is not null && Bottom.Tests.IsVisualAncestorOf(focused)))
        {
            return Bottom.Tests.ChosenAsText() is { } chosen ? new(chosen.Title, _ => Task.FromResult(chosen.Text), Refusals.NothingToRead) : null;
        }
        if (context.ToolWindow?.Id == ToolWindowIds.Problems)
        {
            return Bottom.Problems.ChosenRow?.Problem is { } problem ? new(WindowWords.ReadProblem(problem.Where), _ => Task.FromResult(ProblemText(problem)), Refusals.NothingToRead) : null;
        }
        Border statusBar = StatusBarFrame;
        if (focused is not null && (focused == statusBar || statusBar.IsVisualAncestorOf(focused)))
        {
            return LastMessage();
        }
        if (Editors.Active is { } file && (focused is null || focused == Editors.CodeEditor))
        {
            Passenger.Text.TextPosition caret = Editors.CodeEditor.CaretPosition;
            return new(WindowWords.ReadAtCaret(file.Title, Invariant(caret.Line + 1), Invariant(caret.Column + 1)),
                async cancel => string.Join('\n', new[] { await assist.WordsAtCaretAsync(cancel), DrawnOn(file, caret.Line) }.Where(said => said.Length > 0)),
                Refusals.NothingAtCaret);
        }
        return LastMessage();
    }

    /// <summary>What the editor draws on a line beside its text, a line of text each: its signpost's words, and why it counts
    /// none where it says so; the words after it (a stop's values and run time, pinned values, a run's marks); then whether a
    /// stop's code ahead won't run it.</summary>
    private static string DrawnOn(Workspace.OpenDocument file, int line)
    {
        Passenger.Text.LineSpan span = file.Text.Snapshot.GetLine(line);
        List<string> said = [];
        RowAboveList rows = file.Decorations.RowsAbove;
        if (rows.CountBefore(span.Start) is var at && at < rows.Count && rows[at] is var above && above.Offset <= span.End)
        {
            said.Add(string.Join(", ", above.Words.Select(word => word.Text)));
            said.AddRange(above.Words.Select(word => word.Data is CSharp.SignpostWord count ? CSharp.Signposts.UncountedWhy(count)?.Shown : null).OfType<string>().Distinct());
        }
        said.AddRange(file.ShownAnnotations.Where(a => a.Line == line).Select(a => a.Text.Shown));
        if (file.Faded.Any(range => range.Start < span.End && range.End > span.Start))
        {
            said.Add(WindowWords.ReadNotRun.Shown);
        }
        return string.Join('\n', said);
    }

    /// <summary>A problem as text: its kind, code and message, then where it is, by line and column, and its project.</summary>
    private static string ProblemText(Problem problem)
    {
        string kind = problem.Severity switch
        {
            ProblemSeverity.Error => "error",
            ProblemSeverity.Warning => "warning",
            _ => "note",
        };
        Words first = problem.Code is { Length: > 0 } code ? WindowWords.ReadProblemCoded(kind, code, problem.Message) : WindowWords.ReadProblemKind(kind, problem.Message);
        Words? where = problem.Path is { } path ? WindowWords.ReadProblemAt(Invariant(problem.Position.Line + 1), Invariant(problem.Position.Column + 1), path) : null;
        Words? project = problem.Project is { } named ? WindowWords.ReadProblemIn(named) : null;
        return string.Join('\n', new[] { first, where, project }.OfType<Words>().Select(l => l.Shown));
    }

    /// <summary>A line's or column's number as the editor shows it, counted from one.</summary>
    private static string Invariant(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The status bar's last message, with its kind where it is an error or a warning; null while it says nothing.</summary>
    private Readable? LastMessage()
    {
        (Words? text, ProblemSeverity? severity, _) = status.Said;
        if (text is null || text.Shown.Length == 0)
        {
            return null;
        }
        string said = (severity switch
        {
            ProblemSeverity.Error => WindowWords.ReadError(text),
            ProblemSeverity.Warning => WindowWords.ReadWarning(text),
            _ => text,
        }).Shown;
        return new(WindowWords.ReadLastMessage, _ => Task.FromResult(said), Refusals.NothingToRead);
    }
}
