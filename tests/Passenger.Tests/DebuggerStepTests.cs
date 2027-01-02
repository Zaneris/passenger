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

/// <summary>Stepping from the window: over a call with what it returned, into the call chosen of a line, past a loop by
/// the execution arrow, in a floated Debug window, and what the view does at each step. Debugged, and the console's
/// answers timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerStepTests : DebuggerRig, IClassFixture<DebuggerRig.Fixtures>, IClassFixture<RestoredFolders>
{
    public DebuggerStepTests(Fixtures shared, RestoredFolders restored)
        : base(shared, restored)
    {
    }

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerStepTests Again() => new(Shared, Restored);

    /// <summary>Step Over from a floated Debug window, dragging the execution arrow past a loop, Smart Step Into
    /// offering a line's calls (under its framework's symbols, and in a file nested past what the parser reads), a
    /// step over a call listing what it returned and an exception stop naming the exception at its line, and a step's
    /// stop leaving the view still while its line is in view.</summary>
    [AvaloniaFact]
    public async Task Stepping_goes_where_it_is_asked_over_a_call_into_the_call_chosen_and_past_a_loop()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("dragging the execution arrow past the loop goes on from there and skips it", () => Dragging_the_execution_arrow_past_the_loop_goes_on_from_there_and_skips_it(window));
            ResetWindow(window);
            Flow.Step("step Over pressed in the Debug window floated off steps the program and its evaluate box keeps its keys", () => Step_Over_pressed_in_the_Debug_window_floated_off_steps_the_program_and_its_evaluate_box_keeps_its_keys(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("smart step into offers the calls of a line under its framework's symbols", () => Smart_step_into_offers_the_calls_of_a_line_under_its_frameworks_symbols(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("an exception card's message of hundreds of lines shows its first lines within the editor and the card goes with its tab and closes", () => An_exception_cards_message_of_hundreds_of_lines_shows_its_first_lines_within_the_editor_and_the_card_goes_with_its_tab_and_closes(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a step to a line in view leaves the view still and a step off it brings its line into view", () => A_step_to_a_line_in_view_leaves_the_view_still_and_a_step_off_it_brings_its_line_into_view(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
        await Flow.StepApartLivedAsync<DebuggerStepTests>("smart step into in a file nested past what the parser reads steps into the first call and a watch as deep is refused", Again, t =>
        {
            t.Smart_step_into_in_a_file_nested_past_what_the_parser_reads_steps_into_the_first_call_and_a_watch_as_deep_is_refused();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        await Flow.StepApartLivedAsync<DebuggerStepTests>("a step over a call lists what it returned smart step into steps into the call chosen and an exception stop names the exception at its line", Again, t =>
        {
            t.A_step_over_a_call_lists_what_it_returned_smart_step_into_steps_into_the_call_chosen_and_an_exception_stop_names_the_exception_at_its_line();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

    /// <summary>The Debug window floated off into a window of its own still answers the IDE's keys pressed there: Step
    /// Over with its Variables clicked steps the program, Find Action opens over it, its evaluate box keeps what is
    /// typed and deleted there, Enter evaluating it, and Stop ends the session.</summary>
    private static void Step_Over_pressed_in_the_Debug_window_floated_off_steps_the_program_and_its_evaluate_box_keeps_its_keys(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the program to stop at the breakpoint");
        Ui.WaitFor(() => Value(window, "i") == "1", "the locals at the first stop");

        Passenger.App.Docking.DockHost dock = window.DockHost;
        dock.SetMode(dock[ToolWindowIds.Debug], Passenger.App.Docking.ToolMode.Floating);
        Ui.Settle();
        Window floating = Assert.Single(window.OwnedWindows);
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Assert.Contains(window.DebugWindow, floating.GetVisualDescendants());
        ListBox variables = window.DebugWindow.VariablesList;
        Point row = variables.TranslatePoint(new Point(variables.Bounds.Width / 2, 12), floating)!.Value;
        floating.MouseDown(row, MouseButton.Left);
        floating.MouseUp(row, MouseButton.Left);
        Ui.Settle();
        Assert.True(variables.IsKeyboardFocusWithin, "A click on the floating Debug window's Variables left the keys elsewhere");

        ActionContext stopped = window.Actions.Context();
        Ui.Run(floating, AppActions.FindAction);
        Passenger.App.Navigation.ActionPopup popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
        Assert.True(floating.GetVisualDescendants().Contains(popup), "Find Action, pressed in the floating Debug window, opened over the main window");
        // Typed, what can run at the stop is listed before what is greyed.
        popup.Query = "step";
        Ui.Settle();
        bool[] runs = [.. popup.Rows.Select(action => action.CanRun(stopped))];
        Assert.True(runs.Contains(true) && runs.Contains(false) && runs.SkipWhile(can => can).All(can => !can),
            $"Find Action lists for \"step\" {string.Join(", ", popup.Rows.Select(a => $"{a.Title}{(a.CanRun(stopped) ? "" : " (greyed)")}"))}, where what can run comes before what is greyed");
        popup.Query = string.Empty;
        Ui.Settle();
        Ui.Press(floating, "ESCAPE");
        Assert.False(window.IsPopupOpen);
        Assert.True(variables.IsKeyboardFocusWithin, "Find Action, closed, left the floating Debug window's keys away from its Variables");

        Ui.Run(floating, AppActions.StepOver);
        WaitDebugging(window, () => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint && m.Line != 3),
            "Step Over, pressed in the floating Debug window, to step the program");
        Ui.WaitFor(() => Value(window, "total") == "1", "the values after the step");

        Ui.Run(floating, AppActions.Evaluate);
        TextBox evaluate = window.DebugWindow.GetVisualDescendants().OfType<TextBox>().Single(b => b.IsKeyboardFocusWithin);
        floating.KeyTextInput("total + 100");
        Ui.Press(floating, "BACK_SPACE");
        Assert.Equal("total + 10", evaluate.Text);
        Ui.Press(floating, "ENTER");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Name == "total + 10" && r.Value == "11"), "the expression typed in the floating Debug window evaluated");

        Ui.Run(floating, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "Stop, pressed in the floating Debug window, to end the session");
    }

    /// <summary>A stop shows its line without moving the view while the line stands in it, clear of its edges; a stop
    /// on a line out of view scrolls it in.</summary>
    private void A_step_to_a_line_in_view_leaves_the_view_still_and_a_step_off_it_brings_its_line_into_view(MainWindow window)
    {
        const int First = 50;
        const int Far = 200;
        SelectCase(window, "scroll-view", "ScrollView.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(First, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        StoppedAt(First);

        // The stop's line put lower than a stop off screen puts it, in view.
        editor.ScrollTo(new Vector(0, (First - 3) * editor.LineHeight));
        Ui.Settle();
        Vector still = editor.ScrollOffset;
        foreach (int line in (int[])[First + 1, First + 2, First + 3])
        {
            Ui.Run(window, AppActions.StepOver);
            StoppedAt(line);
            Assert.True(editor.ScrollOffset == still, $"A step to line {line + 1}, in view, scrolled the view from {still} to {editor.ScrollOffset}");
        }
        Ui.Run(window, AppActions.StepOver);
        StoppedAt(Far);
        double at = editor.PointOf(editor.Document.Snapshot.GetLineStart(Far)).Y;
        Assert.True(at >= 0 && at + editor.LineHeight <= editor.Bounds.Height, $"A step to line {Far + 1}, out of view, left it at {at} in a view {editor.Bounds.Height} high");

        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        void StoppedAt(int line)
        {
            WaitDebugging(window, () => editor.LineMarks.Contains(new LineMark(line, LineMarkKind.ExecutionPoint)) && editor.CaretPosition.Line == line, $"the stop at line {line + 1}");
            Ui.Settle();
        }
    }

    private static void Dragging_the_execution_arrow_past_the_loop_goes_on_from_there_and_skips_it(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the stop in the loop");

        // From the arrow beside line 4 to line 6, the Console.WriteLine after the loop.
        Point from = Arrow(window, editor, 3);
        Point to = Arrow(window, editor, 5);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(5, LineMarkKind.ExecutionPoint)), "the arrow to stand at the line after the loop");
        Assert.Contains(new LineMark(3, LineMarkKind.BreakpointBound), editor.LineMarks);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("total 0", StringComparison.Ordinal), "the loop skipped");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program's end");
    }

    /// <summary>Smart Step Into reads the line it stopped at as the project compiles it: a line of calls under
    /// #if NET8_0_OR_GREATER offers its calls in the order they run, and Enter steps into the one chosen.</summary>
    private void Smart_step_into_offers_the_calls_of_a_line_under_its_frameworks_symbols(MainWindow window)
    {
        string file = SelectCase(window, "smart-if", "SmartIf.cs");
        int callLine = LineIn(file, "nested = Outer(Inner());");
        int outerOpen = LineIn(file, "static int Outer(int value)") + 1;
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(callLine, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(callLine, LineMarkKind.ExecutionPoint)),
            "the stop at the line of calls under #if NET8_0_OR_GREATER");

        editor.Focus();
        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => editor.IsChoosing, () => $"the calls of the line under #if NET8_0_OR_GREATER to be offered: {window.Status}");
        Assert.Equal(["Inner", "Outer"], editor.Choices.Select(r => editor.Document.Snapshot.GetText(r.Start, r.Length)));
        Ui.Press(window, "Right");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => Value(window, "value") == "20", "the stop in Outer, given what Inner returned");
        Assert.Contains(new LineMark(outerOpen, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Smart Step Into in a file whose text, written since its build, nests past what the parser reads (interpolations
    /// within interpolations, where reading it ended the adapter) has no calls placed to choose between, so it steps into the
    /// first, Inner, as Step Into does; a watch nested as deep is refused saying so, and the program stays paused.</summary>
    private void Smart_step_into_in_a_file_nested_past_what_the_parser_reads_steps_into_the_first_call_and_a_watch_as_deep_is_refused()
    {
        const string Calls = "int nested = Outer(Inner());\nConsole.WriteLine(nested);\n\nstatic int Inner() => 20;\nstatic int Outer(int value)\n{\n    return value + 1;\n}\n";
        string deep = string.Concat(Enumerable.Repeat("$\"{", 5_000)) + "0" + string.Concat(Enumerable.Repeat("}\"", 5_000));
        Write("Program.cs", Calls);
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(0, LineMarkKind.ExecutionPoint)),
            "the stop at the line of calls");

        Write("Program.cs", Calls + $"\nstatic class Deep\n{{\n    public static string Text = {deep};\n}}\n");
        Ui.WaitFor(() => editor.Document.Snapshot.Length > Calls.Length, "the file's deep text in its editor");
        editor.Focus();
        Ui.Run(window, AppActions.SmartStepInto);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(3, LineMarkKind.ExecutionPoint)),
            "the step into Inner, the line's first call");
        Assert.False(editor.IsChoosing, "Smart Step Into offered calls placed in a file too deep to read");

        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput(deep);
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Value?.Contains("The expression nests deeper than the debugger reads", StringComparison.Ordinal) == true),
            () => $"the watch too deep to read refused saying so: {string.Join("; ", view.Tree.Rows.Where(r => r.Role == VariableRole.Watch).Select(r => r.Value))}");
        Assert.Equal(DebugState.Paused, window.Debugger.Session?.State);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    /// <summary>A step over a call lists what it returned atop Variables, which a watch names and the next step's calls replace;
    /// Smart Step Into marks the next line's calls in the order they run, and Enter steps into the one chosen. Resumed, the
    /// program stops on an exception the runtime throws, at its line, named there and in the status bar, as $exception in
    /// Variables, opening to its members, read by a watch; its card offers no step back to the throw the stop stands at.
    /// Stopped while a moment before the stop is shown, the moment goes with the session.</summary>
    private void A_step_over_a_call_lists_what_it_returned_smart_step_into_steps_into_the_call_chosen_and_an_exception_stop_names_the_exception_at_its_line()
    {
        Write("Program.cs", "int total = Add(2, 3);\nConsole.WriteLine(Describe(total));\nint nested = Outer(Inner());\nConsole.WriteLine(nested);\nConsole.WriteLine(\"done\");\n"
            + "int[] values = [1, 2];\nint index = 5;\nConsole.WriteLine(values[index]);\n\n"
            + "static int Add(int a, int b) => a + b;\nstatic string Describe(int value) => $\"total {value}\";\n"
            + "static int Inner() => 20;\nstatic int Outer(int value)\n{\n    return value + 1;\n}\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Row(window, "total") is not null, "the stop before the call");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Assert.DoesNotContain(view.Tree.Rows, r => r.IsReturnValue);

        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => Value(window, "Add() returned") == "5", "what the call returned, in Variables");
        VariableNode returned = view.Tree.Rows[0];
        Assert.Equal(("Add() returned", "int", "$ReturnValue"), (returned.Name, returned.Type, returned.Expression));
        Assert.True(returned.IsReturnValue, "The call's value was not shown as one");

        window.DebugWindow.VariablesList.SelectedItem = returned;
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Add to Watches");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == "$ReturnValue" && r.Value == "5"), "the watch of the value returned");
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput("$returnvalue * 2");
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
        Watched(view, "$returnvalue * 2", "10", "a watch computed from the value returned");

        Ui.Run(window, AppActions.StepOver);
        Shows(view, "Describe() returned", "\"total 5\"", "the next step's value");
        Assert.DoesNotContain(view.Tree.Rows, r => r.Name == "Add() returned");
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(2, LineMarkKind.ExecutionPoint)), "the step to the line of calls");

        // The keys go to the editor, back from the evaluate box.
        editor.Focus();
        Ui.Settle();
        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => editor.IsChoosing, "the line's calls to be offered");
        Assert.Equal(["Inner", "Outer"], editor.Choices.Select(r => editor.Document.Snapshot.GetText(r.Start, r.Length)));
        Assert.Equal(0, editor.Chosen);
        Ui.Press(window, "Escape");
        Assert.False(editor.IsChoosing, "Escape did not leave Smart Step Into");
        Assert.Equal(DebugState.Paused, window.Debugger.Session?.State);
        Assert.Contains(new LineMark(2, LineMarkKind.ExecutionPoint), editor.LineMarks);

        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => editor.IsChoosing, "the line's calls offered again");
        Ui.Press(window, "Right");
        Assert.Equal(1, editor.Chosen);
        Ui.Press(window, "Tab");
        Assert.Equal(0, editor.Chosen);
        Ui.Press(window, "shift Tab");
        Assert.Equal(1, editor.Chosen);
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => Value(window, "value") == "20", "the stop in Outer, given what Inner returned");
        Assert.False(editor.IsChoosing);
        Assert.Contains(new LineMark(13, LineMarkKind.ExecutionPoint), editor.LineMarks);

        // The window at its lowest, the throwing line near the editor's foot, where the card fits under it only once it rises.
        double height = window.Height;
        window.Height = MainWindow.SmallestHeight;
        Ui.Settle();
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround), "the exception at its line");
        LineAnnotation thrown = Assert.Single(editor.LineAnnotations, a => a.Look == LineAnnotationLook.ErrorOnGround);
        Assert.Equal(7, thrown.Line);
        // Nothing catches it, which the line says, and the status bar before its message.
        Assert.Equal("IndexOutOfRangeException (unhandled)", thrown.Text.English);
        Assert.Contains(new LineAnnotation(7, "index: 5", LineAnnotationLook.Muted), editor.LineAnnotations);
        Assert.Contains("paused on IndexOutOfRangeException (unhandled): Index was outside", window.Status, StringComparison.Ordinal);
        // Its message whole in a card under the line, the call that threw it first, never the throw the stop stands at, its stack linked.
        Ui.WaitFor(() => window.ExceptionCardLinks.Count > 0, () => $"the exception's card under its line, its frame a link: {window.ExceptionCardText ?? "no card"}");
        Border card = window.ExceptionCardShown!;
        Assert.StartsWith("Index was outside the bounds of the array.\nIndexOutOfRangeException (unhandled)\nStack trace\n   at Program.", window.ExceptionCardText, StringComparison.Ordinal);
        string?[] Offered() => [.. card.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible).Select(ActionButtons.GetAction).OfType<string>()];
        Ui.WaitFor(() => view.ThrowShown is { AtStop: true } && Offered() is [AppActions.StepBackToThrowingCall, ..] && !Offered().Contains(AppActions.StepBackToThrow),
            () => $"the card's first action to step back to the call that threw, recorded with nothing turned on, and none to the throw the stop stands at, where it offers {string.Join(", ", Offered())}");
        Assert.Equal(Refusals.ThrownAtStop.Shown, window.Actions.WhyNot(AppActions.StepBackToThrow, window.Actions.Context())?.Shown);
        Point placed = card.TranslatePoint(default, editor) ?? default;
        double lineTop = editor.PointOf(editor.Document.Snapshot.GetLineStart(7)).Y;
        Assert.True(placed.Y >= lineTop + editor.LineHeight && lineTop >= 0 && editor.ScrollOffset.Y > 0 && placed.X + card.Bounds.Width <= editor.Bounds.Width,
            $"The card stood at {placed}, {card.Bounds.Size}, line 8 at {lineTop} scrolled {editor.ScrollOffset.Y}, where line 8 rises into the editor's "
            + $"{editor.Bounds.Size} with the card under it, covering none of the code above it");
        Assert.EndsWith("Program.cs:line 8", ((TextBlock)Assert.Single(window.ExceptionCardLinks).Content!).Text, StringComparison.Ordinal);
        editor.Focus();
        Ui.Press(window, "Escape");
        Assert.True(window.ExceptionCardShown is null && !card.IsAttachedToVisualTree(), "Escape left the card in the window");
        window.Height = height;
        Ui.Settle();

        WaitDebugging(window, () => Row(window, "$exception") is not null, "the exception in Variables");
        VariableNode exception = Row(window, "$exception")!;
        Assert.True(exception.IsException);
        Assert.Equal("System.IndexOutOfRangeException", exception.Type);
        // Its row begins with its type as C# writes it, its tip with .NET's own text of it.
        Assert.True(exception.Shown.StartsWith("IndexOutOfRangeException: Index was outside the bounds of the array.", StringComparison.Ordinal)
            && exception.Lines.StartsWith("System.IndexOutOfRangeException: ", StringComparison.Ordinal) && exception.TypeLabel.Length == 0,
            $"$exception's row reads {exception.TypeLabel}{exception.Shown}, its tip {exception.Lines}, where it begins IndexOutOfRangeException: and its tip as .NET writes it");
        Assert.True(exception.HasChildren, "The exception does not open to its members");
        // It opens to what it is read for, its fields under Raw View last.
        Task opened = view.Tree.Expand(exception);
        Ui.WaitFor(() => opened.IsCompleted, "the exception's rows");
        Assert.True(exception.Children?.Select(c => c.Name).SequenceEqual(["Message", "InnerException", "StackTrace", "Data", "HResult", "Raw View"]) == true,
            $"The exception opened to {string.Join(", ", (exception.Children ?? []).Select(c => c.Name))}, where its message, inner exception, stack trace, data and HResult come first and its fields under Raw View");
        Assert.Equal("\"Index was outside the bounds of the array.\"", exception.Children![0].Value);
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput("$exception.Message");
        Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
        Watched(view, "$exception.Message", "\"Index was outside the bounds of the array.\"", "the watch of the exception's message");
        // Stopped while a moment before the stop is shown, the moment goes with the session: its mark, frames and values.
        Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is not null && editor.LineMarks.Any(m => m.Kind == LineMarkKind.PastPoint), "a moment before the stop shown");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        Ui.WaitFor(() => window.Debugger.ShownPast is null && window.Debugger.MomentShown is null && view.Frames.Count == 0 && view.Tree.Rows.Count == 0
            && !editor.LineMarks.Any(m => m.Kind is LineMarkKind.PastPoint or LineMarkKind.ExecutionPoint) && editor.LineAnnotations.Count == 0,
            () => $"the moment shown to go with the session, where {window.Debugger.ShownPast?.Said.English ?? "no past stop"} is shown, its frames "
                + $"{string.Join(", ", view.Frames.Select(f => f.Name))}, values {string.Join(", ", view.Tree.Rows.Select(r => r.Name))}, marks "
                + $"{string.Join(", ", editor.LineMarks.Select(m => $"{m.Kind} at {m.Line + 1}"))} and line words {string.Join(", ", editor.LineAnnotations.Select(a => a.Text.English))}");
        window.Close();
    }

    /// <summary>An exception whose message runs to hundreds of lines (as dependency injection's validation says its errors)
    /// shows its message's first lines in its card, the rest a click away, the card within the editor whether its message is
    /// whole or not, its actions in sight, and as its stack trace's places land as links, the card growing as wide as the
    /// narrowest window's editor; another tab chosen, the card goes with its tab, and comes back with it as it was left; Close
    /// and Escape each take it from the window for good, a tab chosen and chosen again bringing back none.</summary>
    private void An_exception_cards_message_of_hundreds_of_lines_shows_its_first_lines_within_the_editor_and_the_card_goes_with_its_tab_and_closes(MainWindow window)
    {
        SelectCase(window, "long-ex-card", "LongExceptionCard.cs");
        string other = Shared.Cases.FilePath("LongExceptionCardOther.cs");
        double width = window.Width;
        try
        {
            // The narrowest window, so the stack trace's lines, once their places are links, run wider than its editor.
            window.Width = MainWindow.SmallestWidth;
            CodeEditor editor = window.EditorArea.CodeEditor;
            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;
            Border? card = null;
            void Within(string shown)
            {
                Ui.Settle();
                Point placed = card!.TranslatePoint(default, editor) ?? new Point(double.NaN, double.NaN);
                Point close = window.ExceptionCardClose?.TranslatePoint(default, editor) ?? new Point(double.NaN, double.NaN);
                Assert.True(placed.X >= 0 && placed.Y >= 0 && placed.Y + card.Bounds.Height <= editor.Bounds.Height && placed.X + card.Bounds.Width <= editor.Bounds.Width
                    && close.Y >= placed.Y && close.Y <= editor.Bounds.Height,
                    $"With {shown}, the card stood at {placed}, {card.Bounds.Size}, its Close at {close}, where it stands whole within the editor's {editor.Bounds.Size}, its Close in sight");
            }
            // The disk's answers held, the card shows its stack trace before its frames' places are links, then grows as they land.
            TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
            window.BottomPanel.Debug.Console.Links.HoldAnswers(answered.Task);
            try
            {
                StartDebugging(window);
                WaitDebugging(window, () => window.ExceptionCardShown is not null, "the exception's card under its line");
                card = window.ExceptionCardShown!;
                Assert.True(window.ExceptionCardLinks.Count == 0, "The card's frames were links while the disk's answers were held");
                Within("its frames' places not yet known");
            }
            finally
            {
                answered.TrySetResult();
            }
            WaitDebugging(window, () => window.ExceptionCardLinks.Count > 0, "the card's frames to be links");
            Assert.True(window.ExceptionCardShown == card, "The card was made again as its frames became links");
            Within("its frames' places links, the card wider");
            Assert.True(window.ExceptionCardMessageLines is > 0 and < 10 && window.ExceptionCardWholeMessage is { IsEffectivelyVisible: true },
                $"The card showed {window.ExceptionCardMessageLines} lines of the message of 400, its link to the whole message {(window.ExceptionCardWholeMessage?.IsEffectivelyVisible == true ? "shown" : "not shown")}, "
                + "where it shows its first lines and the link to the rest");
            Within("the message's first lines");
            Ui.Click(window.ExceptionCardWholeMessage!);
            Ui.WaitFor(() => window.ExceptionCardMessageLines >= 400, () => $"the whole message, where the card shows {window.ExceptionCardMessageLines} of its 400 lines");
            Within("the whole message");

            // Another tab chosen, the card goes with its tab; that tab chosen again, it comes back as it was left.
            window.OpenFile(other);
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument otherTab = window.EditorArea.Active!;
            Assert.True(otherTab != program && window.ExceptionCardShown is null && !card.IsAttachedToVisualTree(),
                $"With {otherTab.Name} shown, the card {(card.IsAttachedToVisualTree() ? "still shows" : "is gone")}, where it goes with {program.Name}'s tab");
            window.EditorArea.Activate(program);
            Ui.WaitFor(() => window.ExceptionCardShown == card, "the card back with the throwing tab");
            Assert.True(window.ExceptionCardMessageLines >= 400, $"The card came back showing {window.ExceptionCardMessageLines} lines of the message, where it shows the whole as it was left");
            Within("the whole message, back with its tab");

            // Close takes it away for good: the tab chosen again brings back none.
            Ui.Click(window.ExceptionCardClose!);
            Assert.True(window.ExceptionCardShown is null && !card.IsAttachedToVisualTree(), "Close left the card in the window");
            window.EditorArea.Activate(otherTab);
            window.EditorArea.Activate(program);
            Ui.Settle();
            Assert.Null(window.ExceptionCardShown);

            // Another frame and the throwing one chosen again show it anew, and Escape takes it away, wherever the keys are.
            window.ShowToolWindow(ToolWindowIds.Debug);
            DebugModel debug = window.BottomPanel.Debug;
            TreeList frames = window.DebugWindow.GetVisualDescendants().OfType<TreeList>().First(l => ReferenceEquals(l.ItemsSource, debug.FrameRows));
            FrameRow[] own = [.. debug.FrameRows.Where(r => r.Frame?.Source is not null)];
            Ui.Click(frames.ContainerFromItem(own[1])!);
            Ui.WaitFor(() => debug.SelectedFrame?.Id == own[1].Frame!.Id && window.Debugger.ExceptionAt is null,
                () => $"caller's frame shown, the exception's line no longer, where {debug.SelectedFrame?.Name} of {string.Join(", ", own.Select(r => r.Frame!.Name))} is chosen");
            Ui.Click(frames.ContainerFromItem(own[0])!);
            Ui.WaitFor(() => window.ExceptionCardShown is not null, "the card again with the throwing frame chosen");
            Border again = window.ExceptionCardShown!;
            Ui.Press(window, "Escape");
            Assert.True(window.ExceptionCardShown is null && !again.IsAttachedToVisualTree(), "Escape left the card in the window");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Width = width;
            Ui.Settle();
        }
    }

    /// <summary>Where a line's execution arrow is drawn, right of its number, in the window's coordinates.</summary>
    private static Point Arrow(MainWindow window, CodeEditor editor, int line) =>
        editor.TranslatePoint(editor.GutterColumnPoint(editor.Gutter!.Marks, line), window)!.Value;
}
