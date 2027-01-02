using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Where a breakpoint, its stop, Run to Cursor and Set Next Statement stand as the code around them is edited,
/// below line breaks only the compiler counts, and on a line holding a lambda. Debugged, and the console's answers
/// timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerBreakpointPlacesTests : DebuggerRig, IClassFixture<DebuggerRig.Fixtures>, IClassFixture<RestoredFolders>
{
    public DebuggerBreakpointPlacesTests(Fixtures shared, RestoredFolders restored)
        : base(shared, restored)
    {
    }

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerBreakpointPlacesTests Again() => new(Shared, Restored);

    /// <summary>A breakpoint keeps to its code while paused, near the top of a long file, and below line breaks only the
    /// compiler counts, and on a line holding a lambda acts on the statement or inside the lambda as it is set.</summary>
    [AvaloniaFact]
    public async Task A_breakpoint_tracks_edits_line_breaks_and_lambdas_at_each_stop()
    {
        await StepApartAsync("a line typed above a bound breakpoint while paused leaves it stopping at its statement", Again,
            t => t.A_line_typed_above_a_bound_breakpoint_while_paused_leaves_it_stopping_at_its_statement());
        await StepApartAsync("a key near the top of a long debugged file costs what it does in a short one and its breakpoint and stop go with their code", Again,
            t => t.A_key_near_the_top_of_a_long_debugged_file_costs_what_it_does_in_a_short_one_and_its_breakpoint_and_stop_go_with_their_code());
        await StepApartAsync("below line breaks only the compiler counts a breakpoint its stop run to cursor and set next statement keep to the editor's lines", Again,
            t => t.Below_line_breaks_only_the_compiler_counts_a_breakpoint_its_stop_run_to_cursor_and_set_next_statement_keep_to_the_editors_lines());
        await StepApartAsync("a breakpoint run to cursor and set next statement on a line holding a lambda act on its statement", Again,
            t => t.A_breakpoint_run_to_cursor_and_set_next_statement_on_a_line_holding_a_lambda_act_on_its_statement());
        await StepApartAsync("a breakpoint set in a lambda on its statement's line stops inside it and the gutter's mark on that line at the statement", Again,
            t => t.A_breakpoint_set_in_a_lambda_on_its_statements_line_stops_inside_it_and_the_gutters_on_that_line_at_the_statement());
        await StepApartAsync("a stop in a lambda or a query clause shows values within its own body and lists what it captured never its closure as this", Again,
            t => t.A_stop_in_a_lambda_or_a_query_clause_shows_values_within_its_own_body_and_lists_what_it_captured_never_its_closure_as_this());
        await StepApartAsync("edit breakpoint in a lambda sets its own and the lambda edited away leaves the line's, which stops at the statement", Again,
            t => t.Edit_breakpoint_in_a_lambda_sets_its_own_and_the_lambda_edited_away_leaves_the_lines_which_stops_at_the_statement());
    }

    private void A_line_typed_above_a_bound_breakpoint_while_paused_leaves_it_stopping_at_its_statement()
    {
        MainWindow window = Open(hotReload: true);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the first stop");
        DebugModel debug = window.BottomPanel.Debug;
        DebugView view = window.DebugWindow;
        ListBox frames = view.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, debug.FrameRows));
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => view.MomentsList.Items.OfType<TimelineRow>().LastOrDefault() is { Place: TimelinePlace.Live } live && Drawn(view.MomentsList, live).Contains("Program.cs:4", StringComparison.Ordinal),
            "the Timeline's live stop at the breakpoint's line");

        editor.GoTo(new TextPosition(0, 0));
        editor.Focus();
        Ui.Press(window, "Enter");
        Assert.Contains(new LineMark(4, LineMarkKind.BreakpointBound), editor.LineMarks);
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains(new LineAnnotation(2, "i: 1", LineAnnotationLook.Muted), editor.LineAnnotations);
        // Every row naming the stop and the stack copied name the line its code is on now, a line below its build's.
        Ui.WaitFor(() => Drawn(frames, debug.FrameRows[0]).Contains("Program.cs:5", StringComparison.Ordinal)
            && Drawn(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().Last()).Contains("Program.cs:5", StringComparison.Ordinal),
            () => $"the stop's frame and the Timeline's live stop to name line 5, where they read {Drawn(frames, debug.FrameRows[0])} and {Drawn(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().Last())}");
        Ui.ChooseFromMenu(frames, "Copy Stack");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Split('\n')[0] is { } top && top.StartsWith($"{debug.Frames[0].Name} in ", StringComparison.Ordinal) && top.EndsWith("Program.cs:5", StringComparison.Ordinal),
            () => $"the stack copied to name the stop's frame in Program.cs at line 5, where it reads {Ui.Clipboard(window)}");

        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(0, LineMarkKind.BreakpointInvalid)), "the new line's breakpoint refused");
        Assert.Contains("written after the program being debugged was built", window.Debugger.Breakpoints.In(Program)[0].Message?.English, StringComparison.Ordinal);

        // Hot Reload applied the moved lines as it went on, so the debugger names the line as it now is.
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint), "the next stop");
        Ui.WaitFor(() => Value(window, "i") == "2", "the loop's next turn at the breakpoint's statement, not the line after it");
        Assert.Equal(5, window.BottomPanel.Debug.Frames[0].Line);
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains(new LineMark(4, LineMarkKind.BreakpointBound), editor.LineMarks);
        // i changed since the stop before, so its value after its line is drawn as changed.
        Assert.Contains(new LineAnnotation(2, "i: 2", LineAnnotationLook.Changed), editor.LineAnnotations);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    /// <summary>A key in a file of the program being debugged carries the build's lines through it by what it changed:
    /// an Enter near the top of a file of 20,000 lines allocates on the UI thread about what one in a short file does,
    /// each with a breakpoint below; the breakpoint goes down with its code, and the program, let go, stops there,
    /// shown at its line now.</summary>
    private void A_key_near_the_top_of_a_long_debugged_file_costs_what_it_does_in_a_short_one_and_its_breakpoint_and_stop_go_with_their_code()
    {
        Write("Program.cs", "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += i;\n}\nConsole.WriteLine($\"total {total} {Long.Last()} {Short.Last()}\");\n");
        Write("Long.cs", "static class Long\n{\n" + string.Concat(Enumerable.Range(0, 20_000).Select(i => $"    public const int Value{i} = {i};\n"))
            + "\n    public static int Last()\n    {\n        return Value0;\n    }\n}\n");
        Write("Short.cs", "static class Short\n{\n    public const int One = 1;\n\n    public static int Last()\n    {\n        return One;\n    }\n}\n");
        string longFile = Path.Combine(PathNames.Canonical(Folder), "Long.cs");
        string shortFile = Path.Combine(PathNames.Canonical(Folder), "Short.cs");
        MainWindow window = Open();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the stop in the loop");
        int longReturn = Breakpoint(longFile, "return Value0;");
        int shortReturn = Breakpoint(shortFile, "return One;");
        Ui.Settle();

        const int Keys = 5;
        long inShort = Enters(shortFile);
        long inLong = Enters(longFile);
        TestContext.Current.TestOutputHelper?.WriteLine($"An Enter in the short file allocated {inShort / 1024} KB on the UI thread, near the top of 20,000 lines {inLong / 1024} KB");
        Assert.True(inLong <= inShort + (32 * 1024),
            $"An Enter near the top of a debugged file of 20,000 lines allocated {inLong / 1024} KB on the UI thread, against {inShort / 1024} KB in a short one: the build's lines were carried through it one by one");
        Assert.Equal(longReturn + Keys, Assert.Single(window.Debugger.Breakpoints.In(longFile)).Line);
        Assert.Equal(shortReturn + Keys, Assert.Single(window.Debugger.Breakpoints.In(shortFile)).Line);

        window.OpenFile(Program);
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.EditorArea.Active?.Path == longFile
            && window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(longReturn + Keys, LineMarkKind.ExecutionPoint)), "the stop at Long's return, where its line is now");
        Assert.Contains(new LineMark(longReturn + Keys, LineMarkKind.BreakpointBound), window.EditorArea.CodeEditor.LineMarks);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();

        // A breakpoint on a statement of a file, bound: its line.
        int Breakpoint(string file, string statement)
        {
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            int line = editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf(statement, StringComparison.Ordinal));
            editor.GoTo(new TextPosition(line, 8));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(line, LineMarkKind.BreakpointBound)), $"the breakpoint at {Path.GetFileName(file)}'s {statement} bound");
            return line;
        }

        // The least an Enter at the top of a file allocated on the UI thread, of a few.
        long Enters(string file)
        {
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor shown = window.EditorArea.CodeEditor;
            shown.GoTo(new TextPosition(0, 0));
            shown.Focus();
            Ui.Settle();
            long least = long.MaxValue;
            for (int i = 0; i < Keys; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                Ui.Settle();
            }
            return least;
        }
    }

    /// <summary>Roslyn's compiler ends a line at each break in the comment that the editor does not, so the PDB's lines run four
    /// ahead of the editor's below it: a breakpoint stops at its own line, the arrow, the frame's row and an agent's place say
    /// it, a line typed above while paused moves them with their code, and Run to Cursor and Set Next Statement go to the
    /// lines asked.</summary>
    private void Below_line_breaks_only_the_compiler_counts_a_breakpoint_its_stop_run_to_cursor_and_set_next_statement_keep_to_the_editors_lines()
    {
        Write("Program.cs", $"int total = 0;\n/* Pasted:{(char)0x2028}a{(char)0x2029}b{(char)0x85}c\rd */\nfor (int i = 1; i <= 3; i++)\n{{\n    total += i;\n}}\n"
            + "total *= 2;\nConsole.WriteLine($\"total {total}\");\n");
        MainWindow window = Open(hotReload: true);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(4, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the stop at the breakpoint on total += i");
        Assert.Equal("0", Value(window, "total"));
        Assert.Contains(new LineMark(4, LineMarkKind.BreakpointBound), editor.LineMarks);
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.WaitFor(() => editor.LineAnnotations.Contains(new LineAnnotation(4, "total: 0 → 1", LineAnnotationLook.Muted)),
            () => $"total now and the value its line gives it after the stop's line, where it shows {string.Join(", ", editor.LineAnnotations.Where(a => a.Line == 4).Select(a => a.Text.English))}");
        // The debugger names the compiler's line 9; the frame's row, and the stack copied from it, the editor's 5.
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Assert.Equal(9, view.Frames[0].Line);
        ListBox frames = window.DebugWindow.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, view.FrameRows));
        Ui.ChooseFromMenu(frames, "Copy Stack");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Contains("Program (top-level statements)", StringComparison.Ordinal) == true, "the stack on the clipboard");
        Assert.Contains("Program.cs:5", Ui.Clipboard(window), StringComparison.Ordinal);
        Passenger.App.Mcp.DebugSnapshot told = (Passenger.App.Mcp.DebugSnapshot)Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(), "the stop as an agent is told it");
        Assert.StartsWith("Program.cs:5:", told.Location, StringComparison.Ordinal);
        Assert.EndsWith("at Program.cs:5", told.Frames[0], StringComparison.Ordinal);

        editor.GoTo(new TextPosition(0, 0));
        editor.Focus();
        Ui.Press(window, "Enter");
        Assert.Contains(new LineMark(5, LineMarkKind.BreakpointBound), editor.LineMarks);
        Assert.Contains(new LineMark(5, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Value(window, "i") == "2", "the loop's next turn at the breakpoint's statement");
        Assert.Equal(10, view.Frames[0].Line);
        Assert.Contains(new LineMark(5, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains(new LineMark(5, LineMarkKind.BreakpointBound), editor.LineMarks);

        editor.GoTo(new TextPosition(5, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(7, 0));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => Value(window, "total") == "6" && editor.LineMarks.Contains(new LineMark(7, LineMarkKind.ExecutionPoint)), "Run to Cursor's stop at total *= 2");

        editor.GoTo(new TextPosition(8, 0));
        Ui.Run(window, AppActions.SetNextStatement);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(8, LineMarkKind.ExecutionPoint)), "the arrow at the WriteLine Set Next Statement chose");
        // The status bar says what moved the stop in the window's words, never the protocol's "goto".
        Ui.WaitFor(() => window.Status?.Contains($"paused ({DebuggingWords.StopReason(StopReasons.Goto).Shown})", StringComparison.Ordinal) == true,
            () => $"the status bar to say Set Next Statement moved the stop, where it says {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => view.Console.Document.Snapshot.ToString().Contains("total 6", StringComparison.Ordinal), "the program to print the total it had, not doubled");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program's end");
        window.Close();
    }

    /// <summary>A line holding a lambda after its statement begins is the statement's: a breakpoint on a query never read
    /// stops there, Run to Cursor onto a count with a lambda stops at the count rather than in the lambda, and Set Next
    /// Statement goes back to one, the program then counting again and stopping at the breakpoint again.</summary>
    private void A_breakpoint_run_to_cursor_and_set_next_statement_on_a_line_holding_a_lambda_act_on_its_statement()
    {
        Write("Program.cs", "int[] items = [1, 2, 3, 4, 5];\nint count = items.Count(i => i > 2);\nIEnumerable<int> big = items.Where(i => i > 3);\n"
            + "Console.WriteLine($\"count {count}\");\ncount = items.Count(i => i > 4);\nConsole.WriteLine($\"then {count}\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(2, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "count") == "3", "the stop at the query never read");
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);

        editor.GoTo(new TextPosition(4, 0));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 2 }, "Run to Cursor's stop at the second count");
        Assert.Contains(new LineMark(4, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Null(Value(window, "i"));
        Assert.Contains("Program (top-level statements)", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);

        editor.GoTo(new TextPosition(1, 0));
        Ui.Run(window, AppActions.SetNextStatement);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(1, LineMarkKind.ExecutionPoint)), "the arrow at the first count, where Set Next Statement went back");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 4 }, "the breakpoint's stop at the query again");
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end without stopping in a lambda");
        Assert.Contains("count 3\nthen 1\n", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>F9 with the caret in a lambda written on its statement's line sets the lambda's own breakpoint beside the
    /// gutter's for the line, the lambda tinted, both carried down by a line typed above and named in the Breakpoints window,
    /// the lambda's by its column; the gutter's menu offers the line and the lambda and takes either away or sets it again.
    /// The gutter's stops once at the statement, and the lambda's inside the lambda each time it runs; Toggle Snapshot Point
    /// there sets the lambda's own too, which captures each run.</summary>
    private void A_breakpoint_set_in_a_lambda_on_its_statements_line_stops_inside_it_and_the_gutters_on_that_line_at_the_statement()
    {
        const string Counting = "int count = items.Count(i => i > 1);";
        int body = Counting.IndexOf("i > 1", StringComparison.Ordinal);
        Write("Program.cs", $"int[] items = [1, 2, 3];\n{Counting}\nConsole.WriteLine($\"count {{count}}\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Point gutter = Gutter(window, editor, 1);
        window.MouseDown(gutter, MouseButton.Left);
        window.MouseUp(gutter, MouseButton.Left);
        editor.GoTo(new TextPosition(1, body + 2));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("Console.WriteLine(\"counting\");");
        Ui.Press(window, "Enter");
        Ui.Settle();
        string[] listed = ["Program.cs:3", $"Program.cs:3:{body + 1}"];
        Assert.Equal(listed, window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        Assert.Contains(new LineMark(2, LineMarkKind.Breakpoint), editor.LineMarks);
        Assert.Equal("i => i > 1", Tinted(editor, 2));

        RightClick(window, Gutter(window, editor, 2));
        ContextMenu menu = window.OpenContextMenu ?? throw new Xunit.Sdk.XunitException("A right-click on the gutter of a line holding a lambda opened no menu");
        Assert.Equal([("Line", true), ("i => i > 1", true)], menu.Items.OfType<MenuItem>().Take(2).Select(m => ((string?)m.Header, m.IsChecked)));
        Ui.Choose(menu, "i => i > 1");
        Assert.Equal(["Program.cs:3"], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        Assert.Null(Tinted(editor, 2));
        RightClick(window, Gutter(window, editor, 2));
        Ui.Choose(window.OpenContextMenu, "i => i > 1");
        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.Equal([.. listed, ExceptionBreakpoint.AnyException], breakpoints.Listed.Select(b => b.Location));
        Ui.Press(window, "Escape");

        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 } && window.BottomPanel.Debug.Frames.Count > 0, "the gutter's stop at the count");
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains("Program (top-level statements)", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
        Assert.Equal(1, window.BottomPanel.Debug.Frames[0].Column);
        foreach (string i in new[] { "1", "2", "3" })
        {
            int stops = session.Stops;
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => session.State == DebugState.Paused && session.Stops > stops && Value(window, "i") == i, $"the stop inside the lambda with i at {i}");
            DapStackFrame top = window.BottomPanel.Debug.Frames[0];
            Assert.True(top.Name.EndsWith("!lambda(int i) in top-level statements", StringComparison.Ordinal) && top.Column == body + 1,
                $"The lambda's breakpoint stopped in {top.Name} at column {top.Column}, not inside the lambda at column {body + 1}");
        }
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end, the lambda run three times");
        Assert.Contains("count 2", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // Toggle Snapshot Point in the lambda sets the lambda's own, as Toggle Breakpoint there does, the line's breakpoint kept.
        editor.GoTo(new TextPosition(2, body + 2));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.True(window.Perform(AppActions.ToggleSnapshotPoint), $"Toggle Snapshot Point did not run in the lambda: {Ui.Said(window)}");
        Ui.Settle();
        string[] set = [.. window.Debugger.Breakpoints.In(Program).Select(b => $"{b.Location}{(b.Snapshot is null ? string.Empty : " snapshot")}")];
        Assert.True(set.SequenceEqual(["Program.cs:3", $"Program.cs:3:{body + 1} snapshot"]),
            $"Toggle Snapshot Point in the lambda left [{string.Join(", ", set)}], where it sets the lambda's own snapshot point beside the line's breakpoint");
        StartDebugging(window);
        DebugSession captured = window.Debugger.Session!;
        WaitDebugging(window, () => captured is { State: DebugState.Paused, Stops: 1 }, "the line's stop at the count again");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => captured.State == DebugState.Ended, "the program to run to its end, the lambda's snapshot point capturing each run");
        Assert.True(window.BottomPanel.Debug.Snapshots.Count == 3,
            $"The lambda's snapshot point took {window.BottomPanel.Debug.Snapshots.Count} snapshots, where the lambda ran three times");
        window.Close();
    }

    /// <summary>Async lambdas written a line each in top-level statements, each taking an n of its own, and a query's where
    /// clauses on lines of their own, stopped in: the values are shown within the stopped lambda's or clause's own body alone,
    /// never after the other lambda's n, the query's from or the statements around them, Variables lists what a lambda
    /// captured, never the closure the compiler keeps it in as this, which one capturing nothing has none of, and a clause
    /// after a let and a second from lists its range variables by their names, never the object the compiler carries them in.</summary>
    private void A_stop_in_a_lambda_or_a_query_clause_shows_values_within_its_own_body_and_lists_what_it_captured_never_its_closure_as_this()
    {
        const string First = "Func<int, Task<int>> first = async (int n) => { await Task.Yield(); return n + 1; };";
        const string Second = "Func<int, Task<int>> second = async (int n) => n > limit ? await first(n) : n;";
        Write("Program.cs", $"int limit = 2;\n{First}\n{Second}\nint[] big = (from x in new[] {{ 3 }}\n    where x > limit\n    let y = x + limit\n"
            + "    from z in new[] { y }\n    where z > x\n    select x * 2).ToArray();\nConsole.WriteLine(await first(1));\nConsole.WriteLine(await second(5) + big[0]);\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(1, First.IndexOf("return", StringComparison.Ordinal)));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(2, Second.IndexOf("n > limit", StringComparison.Ordinal) + 1));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(4, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(7, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "x") == "3", "the stop in the query's where clause, a breakpoint on its line");
        Ui.WaitFor(() => editor.LineAnnotations.Any(a => a.Line == 4 && a.Text.English.Contains("x: 3", StringComparison.Ordinal)),
            () => $"x's value after the where clause's line, where it shows {Shown()}");
        Assert.True(editor.LineAnnotations.Where(a => a.Look != LineAnnotationLook.Chip).All(a => a.Line == 4),
            $"Stopped in the query's where clause, the lines show {Shown()}, where its values are shown on its own line alone, none after the query's from or the statements above it");
        int stops = session.Stops;
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Paused && session.Stops > stops && window.BottomPanel.Debug.Frames.FirstOrDefault()?.Line == 8,
            "the stop in the query's second where clause, after its let and its second from");
        Ui.WaitFor(() => Value(window, "x") == "3" && Value(window, "y") == "5" && Value(window, "z") == "5",
            () => $"x, y and z listed in Variables at the second where clause, where it lists {Listed()}: a range variable after a let or a second from is shown by its name");
        Assert.True(!window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name.StartsWith('<')),
            $"Stopped after a let and a second from, Variables lists {Listed()}, where it lists the range variables by their names, none the compiler's");
        string clause = window.BottomPanel.Debug.Frames[0].Name;
        Assert.True(clause.EndsWith("!lambda(int x, int y, int z) in top-level statements", StringComparison.Ordinal),
            $"The second where clause's frame reads {clause}, where it names the range variables x, y and z its lambda takes, none the compiler's");
        EvaluateResponse sum = Ui.Await(session.EvaluateAsync("y + z", (LiveFrame)window.BottomPanel.Debug.SelectedFrame!, EvaluateContexts.Watch), "y + z in the second where clause");
        Assert.True(sum.Result == "10", $"y + z evaluated in the second where clause reads {sum.Result}, where y and z are 5");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "n") == "1", "the stop in the first lambda, which captures nothing");
        Assert.True(Row(window, "this") is null, $"Stopped in a lambda capturing nothing, Variables lists {Listed()}, where it lists no closure as this");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Paused && Value(window, "n") == "5", "the stop in the second lambda, which captures limit and first");
        Ui.WaitFor(() => editor.LineAnnotations.Any(a => a.Line == 2 && a.Text.English == "n: 5"), () => $"n's value after the second lambda's line, where it shows {Shown()}");
        Assert.True(Value(window, "limit") == "2" && Row(window, "first") is not null && Row(window, "this") is null,
            $"Stopped in a lambda capturing limit and first, Variables lists {Listed()}, where it lists what it captured and no closure as this");
        Assert.True(editor.LineAnnotations.Where(a => a.Look != LineAnnotationLook.Chip).All(a => a.Line == 2),
            $"Stopped in the second lambda, the lines show {Shown()}, where its values are shown on its own line alone, none after the first lambda's n or the statements around them");
        Ui.Run(window, AppActions.Stop);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program's end");
        window.Close();

        string Listed() => string.Join(", ", window.BottomPanel.Debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value}"));
        string Shown() => string.Join(", ", editor.LineAnnotations.Select(a => $"{a.Text.English} at line {a.Line + 1}"));
    }

    /// <summary>Edit Breakpoint with the caret in a lambda without a breakpoint of its own sets the lambda's to edit, beside
    /// the line's. A comment left open above as it is typed leaves it the lambda's, and the lambda edited away makes it the
    /// line's, listed by its line, which stops once at the statement.</summary>
    private void Edit_breakpoint_in_a_lambda_sets_its_own_and_the_lambda_edited_away_leaves_the_lines_which_stops_at_the_statement()
    {
        const string Counting = "int count = items.Count(i => i > 1);";
        int body = Counting.IndexOf("i > 1", StringComparison.Ordinal);
        string inside = $"Program.cs:2:{body + 1}";
        Write("Program.cs", $"int[] items = [1, 2, 3];\n{Counting}\nConsole.WriteLine($\"count {{count}}\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Point gutter = Gutter(window, editor, 1);
        window.MouseDown(gutter, MouseButton.Left);
        window.MouseUp(gutter, MouseButton.Left);
        editor.GoTo(new TextPosition(1, body + 2));
        Ui.Run(window, AppActions.EditBreakpoint);
        BreakpointPopup popup = Assert.IsType<BreakpointPopup>(window.Popup);
        Ui.Settle();
        Assert.Equal(inside, popup.GetVisualDescendants().OfType<TextBlock>().First(t => t.Classes.Contains(StyleClasses.PaneTitle)).Text);
        Ui.Press(window, "Enter");
        Assert.Equal(["Program.cs:2", inside], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        RightClick(window, gutter);
        Ui.Choose(window.OpenContextMenu, "Line");
        Assert.Equal([inside], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));

        editor.GoTo(new TextPosition(0, 0));
        window.KeyTextInput("/*");
        Ui.Settle();
        Assert.True(window.Debugger.Breakpoints.In(Program).Select(b => b.Location).SequenceEqual([inside]),
            $"A comment left open above the lambda made its breakpoint {string.Join(", ", window.Debugger.Breakpoints.In(Program).Select(b => b.Location))}");
        Ui.Press(window, "Back");
        Ui.Press(window, "Back");
        Ui.Settle();
        Assert.Equal("i => i > 1", Tinted(editor, 1));
        Typing.Replace(window, "Count(i => i > 1)", "Length");
        Assert.Equal(["Program.cs:2"], window.Debugger.Breakpoints.In(Program).Select(b => b.Location));
        Assert.Contains(new LineMark(1, LineMarkKind.Breakpoint), editor.LineMarks);
        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.Equal(["Program.cs:2", ExceptionBreakpoint.AnyException], breakpoints.Listed.Select(b => b.Location));
        Ui.Press(window, "Escape");

        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 } && window.BottomPanel.Debug.Frames.Count > 0, "the stop at the statement");
        Assert.Contains(new LineMark(1, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains("Program (top-level statements)", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
        Assert.Equal(1, window.BottomPanel.Debug.Frames[0].Column);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end, stopping nowhere else");
        Assert.Equal(1, session.Stops);
        Assert.Contains("count 3", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>What a line's breakpoint on part of it tints there, as the editor shows it; null where none does.</summary>
    private static string? Tinted(CodeEditor editor, int line) =>
        editor.LineMarks.FirstOrDefault(m => m.Line == line && m.Range is { Length: > 0 }) is { Range: { } range }
            ? editor.Document.Snapshot.GetText(range.Start, range.Length)
            : null;
}
