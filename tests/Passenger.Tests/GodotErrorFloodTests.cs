using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App.Godot;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A Godot game that raises an error every frame, a long session's worth of them: what a burst of them costs
/// the window's thread stays what it cost after a hundred in Problems' Godot tab, the console that folds them folds an
/// error whole wherever its reads end, and says how often a long one came again whole at its end.</summary>
public sealed class GodotErrorFloodTests
{
    /// <summary>A burst of a game's errors costs Problems no more after thousands than after a hundred, and an error
    /// cut between reads shows whole.</summary>
    [AvaloniaFact]
    public void A_flood_of_a_games_errors_costs_no_more_as_it_goes()
    {
        Flow.Step(nameof(A_burst_of_a_games_errors_costs_Problems_no_more_after_thousands_before_it_than_after_a_hundred),
            A_burst_of_a_games_errors_costs_Problems_no_more_after_thousands_before_it_than_after_a_hundred);
        OpenWindows.CloseAll();
        Flow.Step(nameof(An_error_cut_between_two_reads_shows_and_folds_whole_and_a_start_with_no_rest_shows_as_the_console_speaks),
            An_error_cut_between_two_reads_shows_and_folds_whole_and_a_start_with_no_rest_shows_as_the_console_speaks);
        OpenWindows.CloseAll();
        Flow.Step(nameof(An_error_that_came_again_says_how_often_whole_after_its_line_however_far_the_line_reaches),
            An_error_that_came_again_says_how_often_whole_after_its_line_however_far_the_line_reaches);
    }

    private void A_burst_of_a_games_errors_costs_Problems_no_more_after_thousands_before_it_than_after_a_hundred()
    {
        ProblemsModel problems = new();
        problems.BeginGodot();
        problems.Shown = ProblemsTab.Godot;
        Raise(problems, 0, 100);
        Ui.Settle();
        long small = Raise(problems, 100, 200);
        Raise(problems, 300, 5000);
        Ui.Settle();
        long large = Raise(problems, 5300, 200);
        Assert.True(large < small * 2 + 65536,
            $"200 errors raised after 5,300 allocated {large:N0} bytes on the window's thread, and after 100 {small:N0}: each error costs what every error before it does");
        Ui.Settle();
        Assert.Equal(5500, problems.GodotProblems.Count);

        // With the tab shown, a moment's errors cost what they are: listed after thousands, they cost what they did after a hundred (#4173).
        ProblemsModel few = new();
        few.BeginGodot();
        few.Shown = ProblemsTab.Godot;
        Raise(few, 0, 100);
        Ui.Settle();
        long after100 = Listed(few, 100), after5500 = Listed(problems, 5500);
        Assert.True(after5500 < after100 * 2 + 65536,
            $"Listing 100 errors after 5,500 allocated {after5500:N0} bytes on the window's thread, and after 100 {after100:N0}: each moment of a game that errs costs every error before it");
        // Under their project and file, in the order they came, each group counting its own, as the tab makes them whole.
        problems.RaiseGodot(new Problem(ProblemSeverity.Error, "of no file", null, null, default, null));
        problems.RaiseGodot(new Problem(ProblemSeverity.Error, "elsewhere", null, "/game/a.gd", new TextPosition(1, 0), null));
        problems.RaiseGodot(new Problem(ProblemSeverity.Error, "of no file too", null, null, default, null));
        Ui.Settle();
        string[] shown = [.. problems.Rows.Select(Told)];
        problems.Shown = ProblemsTab.File;
        problems.Shown = ProblemsTab.Godot;
        Assert.Equal(problems.Rows.Select(Told), shown);

        static string Told(ProblemRow row) => $"{row.Depth} {row.Label} {row.Detail}";
        Assert.Contains(problems.Rows, r => r.Problem?.Message == "frame 5499 went wrong");
    }

    /// <summary>A flood's reads end anywhere: a header cut inside its first word shows whole with the rest of it and is an entry
    /// of the console's errors, and the start of a line whose rest never comes still shows, before what the console says next
    /// on a line of its own.</summary>
    private void An_error_cut_between_two_reads_shows_and_folds_whole_and_a_start_with_no_rest_shows_as_the_console_speaks()
    {
        OutputView console = new() { Fold = new GodotConsoleFold() };
        Window window = new() { Width = 900, Height = 500, Content = console };
        window.Show();
        try
        {
            Ui.Settle();
            console.Sink.Write("ER", ConsoleStream.Error);
            console.Flush();
            console.Sink.Write("ROR: cut between reads\n   at: res://main.gd:7\n", ConsoleStream.Error);
            console.Flush();
            const string Whole = "ERROR: cut between reads\n   at: res://main.gd:7\n";
            Assert.Equal(Whole, console.Document.Snapshot.ToString());
            Assert.True(console.Fold!.Entries is [{ Header: "ERROR: cut between reads" }],
                $"The fold holds {console.Fold.Entries.Count} entries: the Errors filter and its count leave out an error cut between two reads");

            console.Sink.Write("SCRIPT E", ConsoleStream.Error);
            console.Flush();
            console.Append("Process finished\n");
            Assert.Equal(Whole + "SCRIPT E\nProcess finished\n", console.Document.Snapshot.ToString());
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An error whose first line reaches the console's edge says how often it came again and when it last came whole
    /// after that line, inside the console: the line wraps short of what is said after it, as a failed test's details wrap
    /// a frame short of its folded frames' words, where it ran to the edge and the words past it were cut off (#2648).</summary>
    private void An_error_that_came_again_says_how_often_whole_after_its_line_however_far_the_line_reaches()
    {
        OutputView console = new() { Fold = new GodotConsoleFold() };
        Window window = new() { Width = 520, Height = 400, Content = console };
        window.Show();
        try
        {
            Ui.Settle();
            CodeEditor editor = console.Editor;
            // How many characters a row holds before what is said after a line takes any room: a row of a word it breaks.
            console.Sink.Write($"{new string('x', 400)}\n", ConsoleStream.Output);
            console.Flush();
            Ui.Settle();
            int row = Enumerable.Range(1, 400).First(at => editor.PointOf(at).Y > editor.PointOf(0).Y);
            console.Clear();
            string error = $"ERROR: {new string('y', row - 8)}\n   at: res://main.gd:7\n";
            console.Sink.Write(error, ConsoleStream.Error);
            console.Flush();
            console.Sink.Write(error, ConsoleStream.Error);
            console.Flush();
            Ui.Settle();

            LineAnnotation said = Assert.Single(console.FoldNotes);
            Rect? box = null;
            Ui.WaitFor(() => (box = editor.AnnotationBox(said.Line, said.Text.Shown)) is not null, () => $"'{said.Text.English}' drawn after the error's first line");
            double end = editor.PointOf(editor.Document.Snapshot.GetLine(said.Line).End).X;
            Assert.True(box!.Value.Right <= editor.Bounds.Width && box.Value.Left > end && box.Value.Left - end < 2 * editor.LineHeight,
                $"'{said.Text.English}' stood from {box.Value.Left:0} to {box.Value.Right:0} in a console {editor.Bounds.Width:0} wide, the error's line ending at {end:0}: "
                + "past the console's edge, or far from the line");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The bytes the window's thread allocated to list 100 more errors, once they have waited for one another.</summary>
    private static long Listed(ProblemsModel problems, int first)
    {
        Raise(problems, first, 100);
        string last = $"frame {first + 99} went wrong";
        long before = GC.GetAllocatedBytesForCurrentThread();
        Ui.WaitFor(() => problems.Rows[^1].Problem?.Message == last, "the errors to be listed");
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>Errors raised one after another, as a game raises them each frame, and the bytes the window's thread
    /// allocated meanwhile.</summary>
    private static long Raise(ProblemsModel problems, int first, int count)
    {
        Problem[] raised = [.. Enumerable.Range(first, count).Select(i => new Problem(ProblemSeverity.Error, $"frame {i} went wrong", null, "/game/main.gd", new TextPosition(6, 0), null))];
        long before = GC.GetAllocatedBytesForCurrentThread();
        foreach (Problem problem in raised)
        {
            problems.RaiseGodot(problem);
        }
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }
}
