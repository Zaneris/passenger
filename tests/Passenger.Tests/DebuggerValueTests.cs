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

/// <summary>The values at a stop: read, evaluated, watched, marked, pinned and set, each the one the program goes on
/// with, and an evaluation that waits or can't be stopped holding neither the window nor the program. Debugged, and the
/// console's answers timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerValueTests : DebuggerRig, IClassFixture<DebuggerRig.Fixtures>, IClassFixture<RestoredFolders>
{
    public DebuggerValueTests(Fixtures shared, RestoredFolders restored)
        : base(shared, restored)
    {
    }

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerValueTests Again() => new(Shared, Restored);

    /// <summary>An expression evaluated at a stop runs once; a value set in Variables, under a range, on a hidden base
    /// field, a struct held through an interface, a nullable struct's member or what a pointer points at is the one the
    /// program goes on with; a hash set's element greyed; watches evaluate; a string of megabytes never holds the
    /// window; a value from the stop before a step opens to an error, never another value's members.</summary>
    [AvaloniaFact]
    public async Task A_value_set_or_evaluated_at_a_stop_is_the_one_the_program_goes_on_with()
    {
        await Flow.StepApartLivedAsync<DebuggerValueTests>("an expression evaluated at a stop runs once with the stop and a value set in variables is the one the program goes on with", Again, t =>
        {
            t.An_expression_evaluated_at_a_stop_runs_once_with_the_stop_and_a_value_set_in_variables_is_the_one_the_program_goes_on_with();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("a value set on an element listed under a range is the one the program goes on with", () => A_value_set_on_an_element_listed_under_a_range_is_the_one_the_program_goes_on_with(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a value set on a hidden base field changes that field and not the one hiding it", () => A_value_set_on_a_hidden_base_field_changes_that_field_and_not_the_one_hiding_it(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a value set on an interface property of a struct held through the interface changes the held struct", () => A_value_set_on_an_interface_property_of_a_struct_held_through_the_interface_changes_the_held_struct(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a hashset element a dictionary entry's value and an explicit interface member added to watches evaluate", () => A_hashset_element_a_dictionary_entrys_value_and_an_explicit_interface_member_added_to_watches_evaluate(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a hashset element's set value is greyed saying why and a nullable struct's member is watched and set", () => A_hashset_elements_set_value_is_greyed_saying_why_and_a_nullable_structs_member_is_watched_and_set(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a pointer's memory is readable by pointer or address and a value set through it is the one the program goes on with", () => A_value_set_on_what_a_pointer_points_at_is_the_one_the_program_goes_on_with(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a string of megabytes shows its start in variables and a hover without holding the window", () => A_string_of_megabytes_shows_its_start_in_variables_and_a_hover_without_holding_the_window(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a value from the stop before a step opens to an error never to another value's members", () => A_value_from_the_stop_before_a_step_opens_to_an_error_never_to_another_values_members(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("an object marked at one stop is known by its label at the next and in any expression until unmarked", () => An_object_marked_at_one_stop_is_known_by_its_label_at_the_next_and_in_any_expression_until_unmarked(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
        await Flow.StepApartLivedAsync<DebuggerValueTests>("a value pinned to a line reads again at each stop goes with its line and the folder keeps it", Again, t =>
        {
            t.A_value_pinned_to_a_line_reads_again_at_each_stop_goes_with_its_line_and_the_folder_keeps_it();
            OpenWindows.CloseAll();
            return Task.CompletedTask;
        });
    }

    /// <summary>Mark Object on a parameter's row marks the list it holds as $1, which Variables lists above the frame's values
    /// and the row shows beside its value; at the next stop, the parameter another list, its row shows no mark while $1 still
    /// reads the first list, and an expression of $1 reads it; Unmark Object, on Toggle Bookmark's keys there, takes it away.</summary>
    private void An_object_marked_at_one_stop_is_known_by_its_label_at_the_next_and_in_any_expression_until_unmarked(MainWindow window)
    {
        string file = SelectCase(window, "marked-object", "MarkedObject.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "return items.Count;"), 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "items") is not null, "the first call's stop");
        VariablesList variables = window.DebugWindow.VariablesList;
        variables.SelectedItem = Row(window, "items");
        Ui.ChooseFromMenu(variables, ActionTitles.MarkObject.English);
        Ui.WaitFor(() => Row(window, "$1") is { Value: "Count = 2" } && Row(window, "items")?.Mark == "$1",
            () => $"$1 listed with the first list and the parameter's row marked, not {string.Join(" | ", window.BottomPanel.Debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value} {r.Mark}"))} ({Ui.Said(window)})");

        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Value(window, "items") == "Count = 1", "the second call's stop");
        Assert.True(Row(window, "items")?.Mark is null && Row(window, "$1") is { Value: "Count = 2", Mark: "$1" },
            $"At the second call the rows were {string.Join(" | ", window.BottomPanel.Debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value} {r.Mark}"))}, where items, the second list, is unmarked and $1 the first");
        DebugSession session = window.Debugger.Session!;
        EvaluateResponse counted = Ui.Await(session.EvaluateAsync("$1.Count + items.Count", (LiveFrame)window.BottomPanel.Debug.SelectedFrame!, EvaluateContexts.Watch), "$1 in an expression");
        Assert.Equal("3", counted.Result);

        // Toggle Bookmark's keys in Variables, as its menu's item shows them, unmark the row chosen.
        Ui.Click(Ui.Row(variables, Row(window, "$1")!));
        Assert.Equal(ActionTitles.UnmarkObject("$1").English, window.Actions[AppActions.MarkObject]!.TitleWhere(window.Actions.Context()).English);
        Ui.Press(window, AppActions.Keymap().ShortcutsFor(AppActions.KeysIn(AppActions.MarkObject)).First().Notation());
        Ui.WaitFor(() => Row(window, "$1") is null, "$1 gone once unmarked");
        Assert.Empty(session.Marks);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Pin to Line keeps the expression at the caret after its line, alone while nothing is debugged; at each stop
    /// it is read again, its card saying it whole, and once the program has gone it shows the expression alone, never the
    /// value read before; Variables' row of it unpins and pins it again; it goes with its line as one is added above, the
    /// folder keeps it, and the action, then titled Unpin from Line, takes it away.</summary>
    private void A_value_pinned_to_a_line_reads_again_at_each_stop_goes_with_its_line_and_the_folder_keeps_it()
    {
        string settings = TestFolders.Create("settings-");
        try
        {
            MainWindow first = Keeping(settings);
            CodeEditor editor = first.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(3, 6));
            Assert.Equal(ActionTitles.PinToLine.English, first.Actions[AppActions.PinToLine]!.TitleWhere(first.Actions.Context()).English);
            Assert.True(first.Perform(AppActions.PinToLine), $"Pin to Line did not run: {Ui.Said(first)}");
            Assert.Equal([(3, "total")], Pinned(first));
            Ui.Run(first, AppActions.ToggleBreakpoint);

            StartDebugging(first);
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 0")], "the pin read at the first stop");
            // A read that fails says what went wrong where its value goes, as every value beside the code is said, its chip in the error colour.
            string program = first.EditorArea.Active!.Path;
            first.Debugger.Breakpoints.Pins.Pin(program, 2, "missing");
            WaitDebugging(first, () => first.EditorArea.Active!.PinnedValues.Any(p => p.Line == 2 && p.Text.English.StartsWith("missing: ", StringComparison.Ordinal)),
                "the pin of a name the stop has not to be read, and fail");
            LineAnnotation failed = first.EditorArea.Active!.PinnedValues.Single(p => p.Line == 2);
            Assert.True(failed.Look == LineAnnotationLook.ErrorChip && first.EditorArea.Active!.PinnedValues.Single(p => p.Line == 3).Look == LineAnnotationLook.Chip,
                $"The failed pin reads \"{failed.Text.English}\" on a {failed.Look}, where its chip is told apart from a value read by the error colour alone");
            first.Debugger.Breakpoints.Pins.Toggle(program, 2, "missing");
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 0")], "the failed pin taken away");
            Rect chip = editor.AnnotationBox(3, "total: 0") ?? throw new Xunit.Sdk.XunitException("The pin's chip was not drawn after line 4");
            Ui.Hover(editor, chip.Center);
            Ui.WaitFor(() => first.Assist.HoverText?.Contains("Pinned to this line", StringComparison.Ordinal) == true, () => $"the pin's card, not \"{first.Assist.HoverText}\"");
            Assert.StartsWith("total: 0", first.Assist.HoverText, StringComparison.Ordinal);
            // Variables' row of the expression pinned to the stop's line unpins it, then pins it again.
            first.DebugWindow.VariablesList.SelectedItem = first.BottomPanel.Debug.Tree.Rows.First(r => r.Name == "total");
            Ui.ChooseFromMenu(first.DebugWindow.VariablesList, ActionTitles.UnpinFromLine.English);
            Assert.Empty(first.Debugger.Breakpoints.Pins.All);
            Ui.ChooseFromMenu(first.DebugWindow.VariablesList, ActionTitles.PinToLine.English);
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 0")], "the pin Variables put back");
            Ui.Run(first, AppActions.Resume);
            WaitDebugging(first, () => Pinned(first) is [(3, "total: 1")], "the pin read again at the second stop");
            Ui.Run(first, AppActions.Stop);
            Ui.WaitFor(() => !first.Debugger.IsDebugging, "the session to end");
            Ui.WaitFor(() => Pinned(first) is [(3, "total")], () => $"the pin without the value read before, not {string.Join(" | ", Pinned(first))}");

            editor.GoTo(new TextPosition(0, 0));
            editor.Focus();
            Ui.Press(first, "Enter");
            Assert.Equal([(4, "total")], Pinned(first));
            Assert.Equal(4, Assert.Single(first.Debugger.Breakpoints.Pins.All).Line);
            Ui.Run(first, EditorActions.Undo);
            Assert.Equal([(3, "total")], Pinned(first));
            first.Close();

            MainWindow second = Keeping(settings);
            Ui.WaitFor(() => Pinned(second) is [(3, "total")], () => $"the pin the folder kept, not {string.Join(" | ", Pinned(second))}");
            // A pin whose expression its line doesn't spell is listed, gone to and taken away by its line's menu.
            PinnedValues pins = second.Debugger.Breakpoints.Pins;
            pins.Pin(program, 3, "total + 1");
            Assert.True(second.Perform(AppActions.GoToPin), $"Go to Pinned Value did not run: {Ui.Said(second)}");
            Passenger.App.Vcs.ChoicePopup listed = Assert.IsType<Passenger.App.Vcs.ChoicePopup>(second.Popup);
            Assert.Equal(["total", "total + 1"], listed.Rows.Select(c => c.Label.English));
            Ui.Press(second, "DOWN");
            Ui.Press(second, "ENTER");
            Ui.WaitFor(() => second.EditorArea.CodeEditor.CaretPosition.Line == 3, () => $"the pin's line gone to, not {second.EditorArea.CodeEditor.CaretPosition}");
            Ui.ChooseFromEditorMenu(second, DebuggingWords.UnpinNamed("total + 1").English);
            Assert.Equal([(3, "total")], Pinned(second));
            pins.Pin(program, 0, "missing");
            Assert.True(second.Perform(AppActions.UnpinAll), $"Unpin All Values did not run: {Ui.Said(second)}");
            Assert.Empty(pins.All);
            Assert.Equal(nameof(Refusals.NothingPinned), second.Actions.WhyNot(AppActions.GoToPin, second.Actions.Context())?.Key);
            CommandHistory.Command unpinned = second.EditorArea.Commands.ToUndo(null) ?? throw new Xunit.Sdk.XunitException("Unpin All Values left Undo no command");
            foreach ((bool redo, int left) in ((bool, int)[])[(false, 2), (true, 0), (false, 2)])
            {
                Assert.Null(Ui.Await(second.EditorArea.Commands.PutAsync(unpinned, redo, put => put()), redo ? "Redo" : "Undo").Why?.English);
                Assert.Equal(left, pins.All.Count);
            }
            pins.Toggle(program, 0, "missing");
            second.EditorArea.CodeEditor.GoTo(new TextPosition(3, 6));
            Assert.Equal(ActionTitles.UnpinFromLine.English, second.Actions[AppActions.PinToLine]!.TitleWhere(second.Actions.Context()).English);
            Assert.True(second.Perform(AppActions.PinToLine), $"Unpin from Line did not run: {Ui.Said(second)}");
            Assert.Empty(second.Debugger.Breakpoints.Pins.All);
            Assert.Empty(Pinned(second));
            second.Close();
        }
        finally
        {
            TestFolders.Delete(settings);
        }

        static List<(int Line, string Text)> Pinned(MainWindow window) => [.. window.EditorArea.Active!.PinnedValues.Select(p => (p.Line, p.Text.English))];
    }

    /// <summary>A watch waiting on a lock another thread holds runs again with every thread let go; an evaluation that
    /// could not be stopped leaves the program paused and a step goes on once it returns; Continue pressed while a
    /// stop's values are read shows the program running at once; a program stopped at once finds the hook's thread
    /// waiting in its read.</summary>
    [AvaloniaFact]
    public void An_evaluation_that_waits_or_cannot_be_stopped_never_holds_the_window_or_loses_the_program()
    {
        MainWindow casesWindow = OpenCases();
        try
        {
            Flow.Step("a watch waiting on a lock another thread holds runs again with every thread let go from its link", () => A_watch_waiting_on_a_lock_another_thread_holds_runs_again_with_every_thread_let_go_from_its_link(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("an evaluation that could not be stopped leaves the program paused and a step goes on once it returns", () => An_evaluation_that_could_not_be_stopped_leaves_the_program_paused_and_a_step_goes_on_once_it_returns(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("continue pressed while a stop's values are read shows the program running at once and sets it going", () => Continue_pressed_while_a_stops_values_are_read_shows_the_program_running_at_once_and_sets_it_going(casesWindow));
            ResetWindow(casesWindow);
            Flow.Step("a program stopped at once finds the hook's thread waiting in its read with no thread of its beside it", () => A_program_stopped_at_once_finds_the_hooks_thread_waiting_in_its_read_with_no_thread_of_its_beside_it(casesWindow));
        }
        finally
        {
            casesWindow.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>A watch of a property read under a lock another thread holds never ends while that thread is held, and says
    /// it probably needs another thread to run, as it does again when the values are shown again, nothing having run that
    /// thread; its link runs it again with every thread let go, giving its value, after which a watch on that thread works.</summary>
    private void A_watch_waiting_on_a_lock_another_thread_holds_runs_again_with_every_thread_let_go_from_its_link(MainWindow window)
    {
        string file = SelectCase(window, "locked-watch", "LockedWatch.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine(\"locked\");"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && Row(window, "locked") is not null, "the stop while the other thread holds the lock");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        try
        {
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("locked.Value");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
            Ui.WaitFor(() => Watch(view) is { NeedsThreads: true }, () => $"the watch to say it needs another thread to run: {Watch(view)?.Value}", TimeSpan.FromSeconds(30));
            Assert.Contains("needs another thread", Watch(view)!.Value, StringComparison.Ordinal);
            // Shown again, the watch is evaluated as before, with the other threads held: still waiting, nothing ran the holder.
            VariableNode first = Watch(view)!;
            Ui.Await(window.Debugger.RefreshAsync(), "the values shown again");
            Ui.WaitFor(() => Watch(view) is { } again && again != first, "the watch evaluated again");
            Assert.True(Watch(view) is { NeedsThreads: true }, $"Shown again, the watch read {Watch(view)?.Value}, where nothing was to let the thread holding the lock run");

            Control row = Ui.Row(window.DebugWindow.VariablesList, Watch(view)!);
            Button link = row.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, VariablesList.RunWithThreads.English));
            Ui.Click(link);
            Ui.WaitFor(() => Watch(view)?.Value == "\"read under the lock\"", () => $"the watch run with every thread let go to give its value: {Watch(view)?.Value}", TimeSpan.FromSeconds(30));
            Assert.False(Watch(view)!.NeedsThreads, "The value read with every thread let go still offered to run again");

            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("Locked.LetGo");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
            Watched(view, "Locked.LetGo", "true", "a later watch on the thread, once the other has let go of the lock");
            RemoveWatches(window, "locked.Value", "Locked.LetGo");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            RemoveWatches(window, "locked.Value", "Locked.LetGo");
        }

        static VariableNode? Watch(Passenger.App.ToolWindows.DebugModel view) => view.Tree.Rows.FirstOrDefault(r => r.Role == VariableRole.Watch && r.Name == "locked.Value");
    }

    /// <summary>A stop where a local holds a string of megabytes shows the start of it in its row and in a hover, and
    /// Copy Value still has all of it.</summary>
    private void A_string_of_megabytes_shows_its_start_in_variables_and_a_hover_without_holding_the_window(MainWindow window)
    {
        string file = SelectCase(window, "big-string", "BigString.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine(n);"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused, "the stop");
        long before = GC.GetAllocatedBytesForCurrentThread();
        WaitDebugging(window, () => Row(window, "big") is not null, "the string's row");
        Ui.Settle();
        long shown = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(shown < 16 << 20, $"Showing the stop's values allocated {shown >> 20} MB on the UI thread: the 8 MB string was laid out whole");
        Assert.Equal(4_000_002, Row(window, "big")!.Value.Length);

        // The rest begins the hover, whose card comes after its pause, counted from here.
        Ui.RestOn(editor, editor.Document.Snapshot.ToString().IndexOf("big.Length", StringComparison.Ordinal) + 1);
        before = GC.GetAllocatedBytesForCurrentThread();
        Ui.WaitFor(() => window.Assist.HoverText is not null, "the hover card on big");
        Ui.Settle();
        long hovered = GC.GetAllocatedBytesForCurrentThread() - before;
        string card = window.Assist.HoverText!;
        Assert.True(card.StartsWith("big: {string} \"xxx", StringComparison.Ordinal) && card.Length < 2000,
            $"The hover card says {card.Length} characters, beginning \"{card[..Math.Min(40, card.Length)]}\"");
        Assert.True(hovered < 16 << 20, $"Showing the hover card allocated {hovered >> 20} MB on the UI thread: the string was laid out whole");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>An expression evaluated at a stop runs once, when it is asked: its result is that stop's, gone once the
    /// program goes on, never evaluated again at a later stop. At the next stop, a value set in Variables is the one
    /// the program goes on with.</summary>
    private void An_expression_evaluated_at_a_stop_runs_once_with_the_stop_and_a_value_set_in_variables_is_the_one_the_program_goes_on_with()
    {
        MainWindow window = Open();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "total") == "0", "the first stop");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        Ui.Run(window, AppActions.Evaluate);
        window.KeyTextInput("total += 100");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Result && r.Name == "total += 100" && r.Value == "100"), "the expression's result");
        Ui.WaitFor(() => Value(window, "total") == "100", "the value the expression set");

        // Two steps: the loop's own add once (101), and then nothing, the expression never run again.
        StepOver();
        Assert.True(Value(window, "total") == "101", $"After a step total was {Value(window, "total")}: the expression evaluated at the stop before ran again");
        Assert.DoesNotContain(view.Tree.Rows, r => r.Role == VariableRole.Result);
        // The value the step changed is marked so, in Variables and after its line; the one it left is not.
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.True(Row(window, "total") is { Changed: true } && Row(window, "i") is { Changed: false }
            && editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.Changed && a.Text.English == "total: 101")
            && !editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.Changed && a.Text.English.StartsWith("i: ", StringComparison.Ordinal)),
            $"After the step that added to total, the rows marked changed were [{string.Join(", ", view.Tree.Rows.Where(r => r.Changed).Select(r => r.Name))}] and the lines' "
            + $"[{string.Join(", ", editor.LineAnnotations.Where(a => a.Look == LineAnnotationLook.Changed).Select(a => a.Text.English))}], where total alone changed");
        // Its hover card's row shows it changed as Variables' row does; the keys back in the editor from the evaluate box.
        editor.Focus();
        Ui.Settle();
        VariablesList card = DebuggerHoverTests.Hover(window, "total += i");
        VariableNode hovered = Assert.Single(card.Tree.Rows);
        Ui.Settle();
        Assert.True(hovered is { Name: "total", Value: "101", Changed: true } && DrawnChanged(card, hovered, "101"),
            $"total's hover card showed {hovered.Name} = {hovered.Value}{(hovered.Changed ? ", marked changed but drawn otherwise, its reader's words " + ReadersWords(card, hovered) : ", unmarked")}, "
            + "where its row shows the step changed it as Variables' row does");
        StepOver();
        Assert.True(Value(window, "total") == "101", $"After a second step total was {Value(window, "total")}: the expression ran again");
        Assert.True(Row(window, "total") is { Changed: false }, "total was marked changed by a step that left it as it was");
        // Its row, drawn changed at the stop before, is drawn plain again, its container taken for the row anew.
        Ui.Settle();
        TextBlock keptValue = window.DebugWindow.VariablesList.ContainerFromItem(Row(window, "total")!)!.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "101");
        Assert.True(window.DebugWindow.VariablesList.TryFindResource(TokenKeys.Debug_Changed, window.DebugWindow.VariablesList.ActualThemeVariant, out object? changedToken)
            && (keptValue.Foreground as Avalonia.Media.ISolidColorBrush)?.Color != ((Avalonia.Media.ISolidColorBrush)changedToken!).Color,
            "total's row kept the changed colour of the stop before, where the step left it as it was");

        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Value(window, "i") == "2" && Value(window, "total") == "101", "the loop's next turn");
        ListBox list = window.DebugWindow.VariablesList;
        // The loop's count changed since the stop before, in the value's own colour and in what a reader hears of its row.
        VariableNode turn = view.Tree.Rows.First(r => r.Name == "i");
        Assert.True(turn.Changed && DrawnChanged(list, turn, "2"),
            $"The loop's count was not shown changed: {(turn.Changed ? "its row drew it otherwise, its reader's words " + ReadersWords(list, turn) : "not marked")}");
        VariableNode total = view.Tree.Rows.First(r => r.Name == "total");
        Control row = list.ContainerFromItem(total)!;
        Ui.Click(row, settle: false);
        Ui.Press(window, "F2");
        Assert.True(total.IsEditing);
        window.KeyTextInput("100");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => Value(window, "total") == "100", "the value set");
        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => Value(window, "total") == "102", "the program to add to the value set, not the old one");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();

        void StepOver()
        {
            StopTimes? before = window.Debugger.LastStopTimes;
            Ui.Run(window, AppActions.StepOver);
            WaitDebugging(window, () => !ReferenceEquals(window.Debugger.LastStopTimes, before), "the step's stop and its locals");
        }

        // A row of values drawn changed: its value in the changed colour, and its reader's words saying so.
        static bool DrawnChanged(ListBox values, VariableNode row, string value) =>
            values.ContainerFromItem(row)?.GetVisualDescendants().OfType<ShrinkingRow>().FirstOrDefault() is { } drawn
            && values.TryFindResource(TokenKeys.Debug_Changed, values.ActualThemeVariant, out object? changed)
            && drawn.Children.OfType<TextBlock>().SingleOrDefault(t => t.Text == value)?.Foreground is Avalonia.Media.ISolidColorBrush shown
            && shown.Color == ((Avalonia.Media.ISolidColorBrush)changed!).Color
            && Avalonia.Automation.AutomationProperties.GetName(drawn) == $"{row.Name}, changed";

        static string? ReadersWords(ListBox values, VariableNode row) =>
            values.ContainerFromItem(row)?.GetVisualDescendants().OfType<ShrinkingRow>().FirstOrDefault() is { } drawn
                ? Avalonia.Automation.AutomationProperties.GetName(drawn) : "none, the row not drawn";
    }

    /// <summary>An element listed under a range (an array longer than a hundred, a row of a two-dimensional one) takes a
    /// value set in its row as any element does: the range's row is no step of the expression that reaches it. An array of
    /// ten million opens to ranges nested by powers of a hundred, no level over a hundred rows (#1431), and an element three
    /// ranges down takes a value set there too.</summary>
    private void A_value_set_on_an_element_listed_under_a_range_is_the_one_the_program_goes_on_with(MainWindow window)
    {
        string file = SelectCase(window, "range-set", "RangeSet.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "huge") is not null, "the stop before the line that writes them");

        TreeKeysCheck.Press(window, window.BottomPanel.Debug.Tree.Rows, Row(window, "numbers")!, "Variables");
        Assert.Equal(["[0..99]", "[100..199]", "[200..249]"], Opened(window, Row(window, "numbers")!).Select(r => r.Name));
        SetElement(window, "numbers", ["[100..199]"], "[150]", "7");
        SetElement(window, "grid", ["[1, ...]"], "[1, 0]", "5");

        VariableNode[] millions = Opened(window, Row(window, "huge")!);
        Assert.True(millions.Length == 10 && millions[0].Name == "[0..999999]" && millions[^1].Name == "[9000000..9999999]",
            $"huge opened to {millions.Length} rows, [{string.Join(", ", millions.Select(r => r.Name).Take(3))}, …], not ten ranges of a million");
        VariableNode[] tenThousands = Opened(window, millions[1]);
        Assert.True(tenThousands.Length == 100 && tenThousands[0].Name == "[1000000..1009999]" && tenThousands[^1].Name == "[1990000..1999999]",
            $"[1000000..1999999] opened to {tenThousands.Length} rows, from {tenThousands[0].Name} to {tenThousands[^1].Name}");
        VariableNode[] hundreds = Opened(window, tenThousands[23]);
        Assert.True(hundreds.Length == 100 && hundreds[45].Name == "[1234500..1234599]", $"[1230000..1239999] opened to {hundreds.Length} rows, its 46th {hundreds[45].Name}");
        SetElement(window, "huge", ["[1000000..1999999]", "[1230000..1239999]", "[1234500..1234599]"], "[1234567]", "9");

        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("set ", StringComparison.Ordinal),
            "the program to write the values");
        Assert.Contains("set 7 5 9", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        static VariableNode[] Opened(MainWindow window, VariableNode parent)
        {
            Task opened = window.BottomPanel.Debug.Tree.Expand(parent);
            Ui.WaitFor(() => opened.IsCompleted, $"{parent.Name}'s rows");
            return [.. parent.Children ?? []];
        }

        static void SetElement(MainWindow window, string local, string[] ranges, string element, string value)
        {
            VariableNode Child(VariableNode parent, string name) =>
                Opened(window, parent).FirstOrDefault(c => c.Name == name)
                    ?? throw new InvalidOperationException($"{parent.Name} has no row {name}: {string.Join(", ", (parent.Children ?? []).Select(c => c.Name))}");
            VariableNode top = Row(window, local)!;
            VariableNode row = Child(ranges.Aggregate(top, Child), element);
            ListBox list = window.DebugWindow.VariablesList;
            Ui.Click(Ui.Row(list, row), settle: false);
            Ui.Press(window, "F2");
            Assert.True(row.IsEditing, $"F2 on {local}'s {element} did not open its value for editing");
            window.KeyTextInput(value);
            Ui.Press(window, "Enter");
            Ui.WaitFor(() => Row(window, local) is { } again && again != top, "the variables shown again once the value was set");
        }
    }

    /// <summary>A base class's field that a derived class hides by its name takes a value set in its own row: the base's
    /// field changes, the derived one's stays as it was.</summary>
    private void A_value_set_on_a_hidden_base_field_changes_that_field_and_not_the_one_hiding_it(MainWindow window)
    {
        string file = SelectCase(window, "hidden-base", "HiddenBase.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "item") is not null, "the stop before the line that writes the counts");

        VariableNode item = Row(window, "item")!;
        // An object with nothing of its own to show names its type once.
        Assert.True((item.TypeLabel, item.Value) == ("", "{Derived}"), $"item shows as {item.TypeLabel}{item.Value}, where it names its type once");
        Task opened = window.BottomPanel.Debug.Tree.Expand(item);
        Ui.WaitFor(() => opened.IsCompleted, "item's rows");
        VariableNode[] counts = [.. (item.Children ?? []).Where(c => c.Name == "count")];
        Assert.True(counts.Select(c => c.Value).SequenceEqual(["2", "1"]), $"item lists its counts as {string.Join(", ", counts.Select(c => c.Value))}, not the derived 2 and the base's 1");
        // A field reads apart from the property beside it, by the badge a member's kind takes everywhere, and a private one stands back.
        VariableNode field = item.Children!.Single(c => c.Name == "total");
        VariableNode property = item.Children!.Single(c => c.Name == "Total");
        Assert.True((counts[0].MemberKind, counts[0].NotPublic, field.MemberKind, field.NotPublic, property.MemberKind, property.NotPublic)
            == (BadgeKind.Field, false, BadgeKind.Field, true, BadgeKind.Property, false),
            $"count read {counts[0].MemberKind} public {!counts[0].NotPublic}, total {field.MemberKind} public {!field.NotPublic}, Total {property.MemberKind} public {!property.NotPublic}");
        Ui.Settle();
        TextBlock[] fieldRow = [.. window.DebugWindow.VariablesList.ContainerFromItem(field)!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)];
        TextBlock[] propertyRow = [.. window.DebugWindow.VariablesList.ContainerFromItem(property)!.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible)];
        Assert.True(fieldRow[0].Text == "f" && fieldRow[1] is { Text: "total" } fieldName && fieldName.Classes.Contains(StyleClasses.Muted)
            && propertyRow[0].Text == "p" && propertyRow[1] is { Text: "Total" } propertyName && !propertyName.Classes.Contains(StyleClasses.Muted),
            $"The rows read [{string.Join(" ", fieldRow.Select(t => t.Text))}] and [{string.Join(" ", propertyRow.Select(t => t.Text))}], where the private field's badge is f "
            + "and its name muted and the property's badge is p");
        SetInRow(window, counts[1], "5");
        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("counts ", StringComparison.Ordinal),
            "the program to write the counts");
        Assert.True(window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("counts 5 2", StringComparison.Ordinal),
            $"The program wrote {window.BottomPanel.Debug.Console.Document.Snapshot}, where the base's count set to 5 leaves the derived one 2");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>Under an interface local holding a struct, the property the interface declares takes a value set in its row,
    /// which reaches it through the interface, with no cast: the struct the local holds boxed is the one changed.</summary>
    private void A_value_set_on_an_interface_property_of_a_struct_held_through_the_interface_changes_the_held_struct(MainWindow window)
    {
        string file = SelectCase(window, "interface-struct", "InterfaceStruct.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "item") is not null, "the stop before the line that writes the side");

        VariableNode side = Member(window, "Side", 0);
        Assert.True(side.Expression == "item.Side", $"Side's row reaches it as {side.Expression}, where an IShape variable reaches it as item.Side");
        SetInRow(window, side, "7");
        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value on {side.Expression} was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("side ", StringComparison.Ordinal),
            "the program to write the side");
        Assert.True(window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("side 7", StringComparison.Ordinal),
            $"The program wrote {window.BottomPanel.Debug.Console.Document.Snapshot}, where Side set to 7 through the interface writes side 7");
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    /// <summary>A HashSet's element, a dictionary entry's Value and a list's explicit interface implementation, each added to
    /// Watches from its row, evaluate there to the row's value; Raw View, a row the debugger adds and names in its own words,
    /// has Set Value, Add to Watches and Inspect greyed, each saying why.</summary>
    private void A_hashset_element_a_dictionary_entrys_value_and_an_explicit_interface_member_added_to_watches_evaluate(MainWindow window)
    {
        string file = SelectCase(window, "watch-members", "WatchMembers.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "names") is not null, "the stop before the line that writes the counts");
        List<string> added = [];
        try
        {
            string[][] paths = [["set", "[0]"], ["ages", "[\"Ada\"]", "Value"], ["names", "Raw View", "System.Collections.Generic.ICollection<T>.IsReadOnly"]];
            string[] values = ["7", "36", "false"];
            foreach ((string[] path, string value) in paths.Zip(values))
            {
                VariableNode row = Opened(window, path);
                Assert.True(row.Value == value, $"{string.Join(" > ", path)} reads {row.Value}, not {value}");
                string expression = row.Expression ?? throw new InvalidOperationException($"{string.Join(" > ", path)} has no expression: {row.NoExpression}");
                added.Add(expression);
                window.DebugWindow.VariablesList.SelectedItem = row;
                Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Add to Watches");
                Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == expression), $"the watch of {expression}");
                VariableNode watch = window.BottomPanel.Debug.Tree.Rows.First(r => r.Role == VariableRole.Watch && r.Name == expression);
                Assert.True(watch.Value == value, $"{string.Join(" > ", path)} added to Watches as {expression}, which evaluates to {watch.Value}, not {value}");
            }

            VariableNode raw = Opened(window, "names", "Raw View");
            // The debugger's own row is named in its words, said in the person's language; Raw View is their English, an agent's.
            UiLanguage pseudo = UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!;
            Assert.True(raw.NameWords?.In(pseudo) is { } pseudoName && pseudoName != raw.Name,
                $"Raw View's row reads {raw.NameWords?.In(pseudo) ?? "no words of the debugger's"} in the pseudo-locale, where the debugger's words name it there");
            window.DebugWindow.VariablesList.SelectedItem = raw;
            ContextMenu menu = window.DebugWindow.VariablesList.ContextMenu ?? throw new InvalidOperationException("Raw View's row has no menu");
            window.DebugWindow.VariablesList.RaiseEvent(new ContextRequestedEventArgs());
            Ui.Settle();
            MenuItem[] greyed = [.. menu.Items.OfType<MenuItem>().Where(item => item.Header is "Set Value…" or "Add to Watches" or "Inspect")];
            menu.Close();
            Ui.Settle();
            Assert.True(greyed.Length == 3 && greyed.All(item => !item.IsEnabled && ToolTip.GetTip(item) is string why && why == raw.NoExpression?.Shown && why.Length > 0),
                $"Raw View's Set Value, Add to Watches and Inspect are {string.Join(", ", greyed.Select(item => $"{item.Header} {(item.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(item) ?? "nothing"}"))}, where each is to be greyed saying why");
            RemoveWatches(window, [.. added]);
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            RemoveWatches(window, [.. added]);
        }
    }

    /// <summary>A HashSet's element, shown through the debugger's copy, has Set Value greyed saying why, F2 opening nothing,
    /// while Add to Watches and Inspect stay offered; a nullable struct's member under its Value, added to Watches from its
    /// row, evaluates there and takes a value set in its row, which the program goes on with.</summary>
    private void A_hashset_elements_set_value_is_greyed_saying_why_and_a_nullable_structs_member_is_watched_and_set(MainWindow window)
    {
        string file = SelectCase(window, "nullable-watch", "NullableWatch.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Console.WriteLine"), 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "place") is not null, "the stop before the line that writes the place");
        string? watched = null;
        try
        {
            VariableNode element = Opened(window, "set", "[0]");
            window.DebugWindow.VariablesList.SelectedItem = element;
            ContextMenu menu = window.DebugWindow.VariablesList.ContextMenu ?? throw new InvalidOperationException("The set's element has no menu");
            window.DebugWindow.VariablesList.RaiseEvent(new ContextRequestedEventArgs());
            Ui.Settle();
            MenuItem[] items = [.. menu.Items.OfType<MenuItem>().Where(item => item.Header is "Set Value…" or "Add to Watches" or "Inspect")];
            menu.Close();
            Ui.Settle();
            Assert.True(items is [{ IsEnabled: false } setValue, { IsEnabled: true }, { IsEnabled: true }] && ToolTip.GetTip(setValue) is string why && why == element.NoSetting && why.Length > 0,
                $"The set's element has {string.Join(", ", items.Select(item => $"{item.Header} {(item.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(item) ?? "nothing"}"))}, where Set Value is to be greyed saying why and the others offered");
            Ui.Click(Ui.Row(window.DebugWindow.VariablesList, element), settle: false);
            Ui.Press(window, "F2");
            Assert.False(element.IsEditing, "F2 on the set's element opened its value for editing, where a value set there changes only the debugger's copy");
            Assert.Equal(element.NoSetting, window.Status);

            VariableNode member = Opened(window, "place", "Value", "X");
            string expression = member.Expression ?? throw new InvalidOperationException($"place > Value > X has no expression: {member.NoExpression}");
            watched = expression;
            window.DebugWindow.VariablesList.SelectedItem = member;
            Ui.ChooseFromMenu(window.DebugWindow.VariablesList, "Add to Watches");
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Role == VariableRole.Watch && r.Name == expression), $"the watch of {expression}");
            VariableNode watch = window.BottomPanel.Debug.Tree.Rows.First(r => r.Role == VariableRole.Watch && r.Name == expression);
            Assert.True(watch.Value == "3", $"place > Value > X added to Watches as {expression}, which evaluates to {watch.Value}, not 3");
            SetInRow(window, Opened(window, "place", "Value", "X"), "10");
            Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value on {expression} was refused: {window.Status}");
            RemoveWatches(window, expression);
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("place ", StringComparison.Ordinal), "the program to write the place");
            Assert.True(window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("place 2 10", StringComparison.Ordinal),
                $"The program wrote {window.BottomPanel.Debug.Console.Document.Snapshot}, where place's X set to 10 writes place 2 10");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            if (watched is not null)
            {
                RemoveWatches(window, watched);
            }
        }
    }

    /// <summary>The <paramref name="index"/>th row named <paramref name="name"/> under item, its rows read afresh.</summary>
    private static VariableNode Member(MainWindow window, string name, int index)
    {
        VariableNode item = Row(window, "item")!;
        Task opened = window.BottomPanel.Debug.Tree.Expand(item);
        Ui.WaitFor(() => opened.IsCompleted, "item's rows");
        VariableNode[] named = [.. (item.Children ?? []).Where(c => c.Name == name)];
        Assert.True(named.Length > index, $"item lists {string.Join(", ", (item.Children ?? []).Select(c => c.Name))}, without a {name} at {index}");
        return named[index];
    }

    /// <summary>A pointer opens its memory as bytes, chosen by a click and by keys (paging past the page's edges, each choice
    /// heard, Copy taking it), and its target takes a value set in the expanded row; Memory says why it reads nothing in
    /// Refusals' words: an address unread or none, the program running, nothing debugged.</summary>
    private void A_value_set_on_what_a_pointer_points_at_is_the_one_the_program_goes_on_with(MainWindow window)
    {
        string file = SelectCase(window, "pointer-memory", "PointerMemory.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "*pointer = 17;"), 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "pointer") is not null, "the stop before changing the number");

        // From the value's card in the code first, then from its row in Variables.
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "*pointer = 17;"), window.EditorArea.CodeEditor.Document.Snapshot.GetLineText(LineIn(file, "*pointer = 17;")).IndexOf("pointer", StringComparison.Ordinal) + 1));
        Ui.Run(window, AppActions.QuickEvaluate);
        Ui.WaitFor(() => window.Assist.HoverValues?.Tree.Rows is [{ MemoryReference: not null }, ..], () => $"the pointer's card, not {DebuggerHoverTests.Shown(window.Assist.HoverValues)}");
        VariablesList card = window.Assist.HoverValues!;
        card.SelectedItem = card.Tree.Rows[0];
        Ui.ChooseFromMenu(card, VariablesList.ViewMemory.English);
        Ui.WaitFor(() => window.BottomPanel.Debug.IsMemoryShown, () => $"the memory of the card's value ({Ui.Said(window)})");
        Assert.Equal(card.Tree.Rows[0].Expression, window.DebugWindow.GetVisualDescendants().OfType<TextBox>().Single(text => text.Name == "memoryAddress").Text);
        window.BottomPanel.Debug.ShowTab(console: false);

        VariablesList variables = window.DebugWindow.VariablesList;
        VariableNode original = Row(window, "pointer")!;
        variables.SelectedItem = original;
        Ui.ChooseFromMenu(variables, VariablesList.ViewMemory.English);
        Assert.True(window.DockHost[ToolWindowIds.Debug].IsShown);
        Assert.True(window.BottomPanel.Debug.IsMemoryShown);
        DebugMemoryView memory = window.DebugWindow.GetVisualDescendants().OfType<DebugMemoryView>().Single();
        TextBox address = memory.GetVisualDescendants().OfType<TextBox>().Single(text => text.Name == "memoryAddress");
        Button read = memory.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, "Go"));
        Assert.True(MemoryAddresses.TryParse(original.Value, out ulong pointerAddress), $"Invalid pointer address {original.Value}");
        string memoryAddress = MemoryAddresses.Show(pointerAddress);
        string beginning = $"{memoryAddress}  +00000";
        TextBlock? LineAt(string start) => memory.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text.IsEffectivelyVisible
            && text.Inlines?.OfType<Avalonia.Controls.Documents.Run>().FirstOrDefault()?.Text?.StartsWith(start, StringComparison.Ordinal) == true);
        string TextAt(string start) => string.Concat(LineAt(start)?.Inlines?.OfType<Avalonia.Controls.Documents.Run>().Select(run => run.Text) ?? []);
        bool Shows(string text) => memory.GetVisualDescendants().OfType<TextBlock>().Any(label => label.IsEffectivelyVisible && label.Text == text);
        EmptyState said = memory.GetVisualDescendants().OfType<EmptyState>().Single();
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the pointer's bytes at its address");
        Assert.Contains("*...ABCD", TextAt(beginning), StringComparison.Ordinal);
        TextBlock first = LineAt(beginning)!;
        // What the page shows is said over it, the bytes in the code class.
        TextBlock resolved = memory.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text?.StartsWith("Resolved ", StringComparison.Ordinal) == true);
        Assert.True(resolved.TranslatePoint(default, first)!.Value.Y < 0 && first.Classes.Contains(StyleClasses.Code),
            $"Memory says '{resolved.Text}' {(resolved.TranslatePoint(default, first)!.Value.Y < 0 ? "over" : "under")} its bytes, drawn {(first.Classes.Contains(StyleClasses.Code) ? "in" : "out of")} the code class, "
            + "where a page's summary stands over it and code takes the code class");
        Rect ascii = first.TextLayout.HitTestTextPosition(81);
        Rect nextAscii = first.TextLayout.HitTestTextPosition(82);
        Ui.Click(first, new Point((ascii.X + nextAscii.X) / 2, ascii.Center.Y));
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress + 4)), "the byte selected from the ASCII column");
        Ui.Press(window, "right");
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress + 5)), "the next byte selected from the keyboard");
        Ui.Click(memory.GetVisualDescendants().OfType<Button>().Single(b => Equals(ToolTip.GetTip(b), "Next 256 bytes")));
        string following = MemoryAddresses.Show(pointerAddress + 256);
        Ui.WaitFor(() => TextAt(following).StartsWith($"{following}  +00000  88 77 66 55", StringComparison.Ordinal), "the next page of the buffer");
        Ui.Click(memory.GetVisualDescendants().OfType<Button>().Single(b => Equals(ToolTip.GetTip(b), "Previous 256 bytes")));
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the first page again");
        // Home, End, Copy and the pages by key, each choice heard; Left past the first byte reads the row before.
        List<(string Words, Avalonia.Automation.AutomationLiveSetting Live)> heard = AccessibilityTests.Listen(window);
        Rect firstByte = first.TextLayout.HitTestTextPosition(29);
        Ui.Click(first, firstByte.Center);
        Ui.WaitFor(() => Shows(memoryAddress), "the page's first byte clicked");
        Ui.Press(window, "end");
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress + 15)), "the row's last byte chosen by End");
        Ui.Press(window, "home");
        Ui.WaitFor(() => Shows(memoryAddress) && heard.Any(h => h.Words == $"{memoryAddress}: 2A, *"),
            () => $"the row's first byte chosen by Home and heard, where a screen reader heard {AccessibilityTests.Said(heard)}");
        Ui.Press(window, Ui.Command("C"));
        Assert.Equal("2A", Ui.Clipboard(window));
        Ui.Press(window, "page_down");
        Ui.WaitFor(() => TextAt(following).StartsWith($"{following}  +00000  88 77 66 55", StringComparison.Ordinal) && Shows(following), "the next page by Page Down");
        Ui.Press(window, "page_up");
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal) && Shows(memoryAddress), "the first page by Page Up");
        Ui.Press(window, "left");
        Ui.WaitFor(() => Shows(MemoryAddresses.Show(pointerAddress - 1)), "the byte before the page's first by Left");

        address.Text = "0x0";
        Ui.Click(read);
        Ui.WaitFor(() => said.IsVisible && said.Text == Refusals.MemoryUnread(MemoryAddresses.Show(0)).Shown, () => $"an unreadable address to be reported, where Memory says {said.Text}");
        address.Text = "0xZZ";
        Ui.Click(read);
        Ui.WaitFor(() => said.IsVisible && said.Text == Refusals.NotAnAddress("0xZZ").Shown, () => $"what is no address to be refused, where Memory says {said.Text}");
        address.Text = "pointer + 1";
        Ui.Click(read);
        string offset = MemoryAddresses.Show(pointerAddress + 4);
        Ui.WaitFor(() => TextAt(offset).StartsWith($"{offset}  +00000  41 42 43 44", StringComparison.Ordinal), "the pointer expression's address");
        ListBox types = memory.GetVisualDescendants().OfType<ListBox>().Single();
        ToolDropDown endian = memory.GetVisualDescendants().OfType<ToolDropDown>().Single();
        CheckNumber("1145258561");
        endian.SelectedIndex = 1;
        CheckNumber("1094861636");
        endian.SelectedIndex = 0;

        void CheckNumber(string value)
        {
            types.ScrollIntoView(types.Items[4]!);
            Ui.WaitFor(() => Shows(value), () => $"Int32 to read {value}, with {string.Join(", ", types.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text))} shown",
                TimeSpan.FromSeconds(6));
        }
        address.Text = memoryAddress;
        Ui.Click(read);
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the same bytes by typed address");
        address.Text = "pointer";
        Ui.Click(read);
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  2A 00 00 00", StringComparison.Ordinal), "the address followed by expression");

        Ui.Run(window, AppActions.StepOver);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 2 }, "the next stop");
        Ui.WaitFor(() => TextAt(beginning).StartsWith($"{beginning}  11 00 00 00", StringComparison.Ordinal), "the changed bytes after the stop");
        Assert.True(window.BottomPanel.Debug.IsMemoryShown);
        Avalonia.Controls.Documents.Run changed = LineAt(beginning)!.Inlines!.OfType<Avalonia.Controls.Documents.Run>().First(run => run.Text == "11");
        Assert.True(memory.TryFindResource(TokenKeys.Debug_Changed, memory.ActualThemeVariant, out object? changeColour));
        Assert.Equal(Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(changeColour).Color,
            Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(changed.Foreground).Color);
        Assert.Contains(memory.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("1 changed since the previous stop", StringComparison.Ordinal) == true);

        Ui.Run(window, AppActions.StepOver);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 3 }, "the pointer move");
        Ui.WaitFor(() => TextAt(following).StartsWith($"{following}  +00000  88 77 66 55", StringComparison.Ordinal), "the followed pointer to move to the new address");
        Assert.DoesNotContain(memory.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible
            && t.Text?.Contains("changed since the previous stop", StringComparison.Ordinal) == true);
        Control debuggerTab = window.DebugWindow.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .Single(tab => Equals(tab.Content, "Debugger"));
        Ui.Click(debuggerTab);
        Assert.False(window.BottomPanel.Debug.IsMemoryShown);
        Assert.True(window.Perform(AppActions.ShowDebugMemory), $"Memory did not show: {Ui.Said(window)}");
        Assert.True(window.BottomPanel.Debug.IsMemoryShown);
        Assert.StartsWith(following, TextAt(following), StringComparison.Ordinal);
        Ui.Click(debuggerTab);
        WaitDebugging(window, () => Row(window, "managed")?.MemoryReference is not null, "the managed array's address");
        VariableNode managed = Row(window, "managed")!;
        Assert.True(MemoryAddresses.TryParse(managed.MemoryReference, out ulong managedAddress));
        variables.SelectedItem = managed;
        Ui.ChooseFromMenu(variables, VariablesList.ViewMemory.English);
        Assert.Equal("managed", address.Text);
        Ui.WaitFor(() => TextAt(MemoryAddresses.Show(managedAddress)).Contains("D1 E2 F3 A4", StringComparison.Ordinal)
            || TextAt(MemoryAddresses.Show(managedAddress + 16)).Contains("D1 E2 F3 A4", StringComparison.Ordinal), "the managed array's bytes");
        Ui.Run(window, AppActions.StepOver);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, Stops: 4 }, "the array reference to become null");
        Ui.WaitFor(() => said.IsEffectivelyVisible && said.Text?.Contains("resolved to null", StringComparison.Ordinal) == true, "the previous array's bytes to give way to the null message");
        Assert.Null(LineAt(MemoryAddresses.Show(managedAddress)));
        Ui.Click(debuggerTab);
        WaitDebugging(window, () => Row(window, "pointer")?.MemoryReference?.Equals(following, StringComparison.OrdinalIgnoreCase) == true, "the pointer at the new stop");

        VariableNode pointer = Row(window, "pointer")!;
        Task opened = window.BottomPanel.Debug.Tree.Expand(pointer);
        Ui.WaitFor(() => opened.IsCompleted, "pointer's row");
        VariableNode pointedAt = Assert.Single(pointer.Children ?? []);
        Assert.Equal(("*pointer", "1432778632"), (pointedAt.Name, pointedAt.Value));
        SetInRow(window, pointedAt, "7");
        Assert.True(window.Status?.StartsWith("Could not set", StringComparison.Ordinal) != true, $"Set Value was refused: {window.Status}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains("pointed ", StringComparison.Ordinal),
            "the program to write the number");
        Assert.Contains("pointed 7 7", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

        // Waiting for input, the program runs, and Memory says so as a step does; once it ends, that nothing is debugged.
        Assert.True(window.Perform(AppActions.ShowDebugMemory), $"Memory did not show: {Ui.Said(window)}");
        Ui.WaitFor(() => said.IsEffectivelyVisible && said.Text == Refusals.NotPaused.Shown && said.Offered is null,
            () => $"Memory to say the running program is not paused, where it says {said.Text}, offering {said.Offered ?? "nothing"}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        Ui.WaitFor(() => said.IsEffectivelyVisible && said.Text == Refusals.NothingDebugged.Shown && said.Offered?.StartsWith("Debug", StringComparison.Ordinal) == true,
            () => $"Memory to say nothing is debugged and offer Debug, as the Debugger tab does, where it says {said.Text}, offering {said.Offered ?? "nothing"}");
    }

    /// <summary>Set Value as a person gives it: the row clicked, F2, the value typed and Enter, the variables shown again after.</summary>
    private static void SetInRow(MainWindow window, VariableNode row, string value)
    {
        VariableNode top = window.BottomPanel.Debug.Tree.Rows.First(r => r.Depth == 0);
        Ui.Click(Ui.Row(window.DebugWindow.VariablesList, row), settle: false);
        Ui.Press(window, "F2");
        Assert.True(row.IsEditing, $"F2 on {row.Name} did not open its value for editing");
        window.KeyTextInput(value);
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0) is { } again && again != top, "the variables shown again once the value was set");
    }

    private void An_evaluation_that_could_not_be_stopped_leaves_the_program_paused_and_a_step_goes_on_once_it_returns(MainWindow window)
    {
        // A getter that reads input the program has not been given: an evaluation of it cannot be stopped, and runs on.
        string file = SelectCase(window, "unstoppable-eval", "UnstoppableEval.cs");
        int bodyLine = LineIn(file, "total += i;");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(bodyLine, 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the stop in the loop");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;

        Evaluate(window, "Waits.Input");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Name == "Waits.Input" && r.Value.Contains("could not be stopped", StringComparison.Ordinal)),
            "the debugger to give up on the evaluation");
        Assert.True(window.Debugger.Session?.State == DebugState.Paused, "The program was left running while the IDE showed it paused");
        Assert.Contains(new LineMark(bodyLine, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.NotEmpty(view.Frames);
        // The locals read after it are the stop's: the evaluation's frames, left on its thread above them, are not.
        Assert.True(Value(window, "i") == "1", $"After the evaluation Variables showed {string.Join(", ", view.Tree.Rows.Select(r => $"{r.Name} = {r.Value}"))}: the evaluation's frames were taken for the stop's");
        // No getter runs while it does, though what needs no code run in the program evaluates.
        Assert.True(Member(window, "counted", "Count").StartsWith("Implicit evaluation is disabled", StringComparison.Ordinal),
            "A getter ran while an evaluation that could not be stopped was held unfinished");
        Evaluate(window, "i + 1");
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Name == "i + 1"), "the sum evaluated");
        Assert.Equal("2", view.Tree.Rows.First(r => r.Name == "i + 1").Value);

        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Running || window.Status?.StartsWith("Could not", StringComparison.Ordinal) == true,
            "the step to be taken");
        Assert.True(window.Debugger.Session?.State == DebugState.Running, $"The step was refused: {window.Status}");
        _ = window.Debugger.Session!.InputAsync("typed\n");
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Contains(new LineMark(bodyLine + 1, LineMarkKind.ExecutionPoint)),
            "the step to end at the next line");
        Ui.WaitFor(() => Value(window, "total") == "1", "the stop's locals");
        // The program has gone on since, so getters run again.
        Assert.Equal("1", Member(window, "counted", "Count"));
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        static void Evaluate(MainWindow window, string expression)
        {
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput(expression);
            Ui.Press(window, "Enter");
        }

        static string Member(MainWindow window, string local, string member)
        {
            VariableNode row = Row(window, local) ?? throw new InvalidOperationException($"Variables shows no {local}");
            Task opened = window.BottomPanel.Debug.Tree.Expand(row);
            Ui.WaitFor(() => opened.IsCompleted, $"{local}'s members");
            return row.Children?.FirstOrDefault(c => c.Name == member)?.Value
                ?? throw new InvalidOperationException($"{local} has no member {member}: {string.Join(", ", (row.Children ?? []).Select(c => c.Name))}");
        }
    }

    /// <summary>Continue pressed while a stop's values are still being read (a watch, a result and a ToString that each
    /// run 1.5 s in the program) shows the program running at once and sets it going before the evaluation under way
    /// ends: its other thread, which an evaluation at a stop holds, ticks while that evaluation still spins, and the
    /// evaluation ends in the program, which goes on from it to the next stop.</summary>
    private void Continue_pressed_while_a_stops_values_are_read_shows_the_program_running_at_once_and_sets_it_going(MainWindow window)
    {
        string temp = TestFolders.Create("continue-");
        string engineLog = Path.Combine(temp, "engine.log");
        string? kept = Environment.GetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable);
        Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable, engineLog);
        // An evaluation here spins until the program is let go, however long the machine takes to press Continue.
        string? limit = Environment.GetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable);
        Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable, "120000");
        bool held = false;
        try
        {
            ContinuePressedWhileValuesAreRead(window, temp);
            held = true;
        }
        catch (Exception stuck) when (stuck is TimeoutException or Xunit.Sdk.XunitException)
        {
            // Two counts of its other thread's, apart, say whether the program runs, is held or has ended.
            string ticks = Path.Combine(temp, "ticks.txt");
            string counted = Ui.Shared(ticks);
            Ui.Hold(TimeSpan.FromSeconds(1), "whether the program's other thread still counts");
            string log = Ui.Shared(engineLog);
            int from = Math.Max(log.IndexOf("is past its time", StringComparison.Ordinal), 0);
            throw new Xunit.Sdk.XunitException($"{stuck.Message}. {Debugged(window)}. The program counted {counted} ticks, {Ui.Shared(ticks)} a second on, and wrote the spins "
                + $"\"{Ui.Shared(Path.Combine(temp, "spins.txt")).ReplaceLineEndings("; ")}\". The engine's log{(from > 0 ? ", from an evaluation's first going past its time" : string.Empty)}:\n"
                + (from > 0 ? log[from..Math.Min(log.Length, from + 12_000)] : log[Math.Max(0, log.Length - 12_000)..]), stuck);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EngineLogVariable, kept);
            Environment.SetEnvironmentVariable(Passenger.Dap.AdapterEnvironment.EvaluationTimeoutVariable, limit);
            // A program still debugged holds the log on Windows: a delete refused there would stand in the failure's place.
            if (held)
            {
                TestFolders.Delete(temp);
            }
        }
    }

    private void ContinuePressedWhileValuesAreRead(MainWindow window, string temp)
    {
        string ticks = Path.Combine(temp, "ticks.txt");
        // Each spin's begin, and its end with the other thread's count of ticks as it began and as it ended.
        string spins = Path.Combine(temp, "spins.txt");
        string file = SelectCase(window, "continue-reading", "ContinueWhileReading.cs", $"\"{ticks}\" \"{spins}\"");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(LineIn(file, "total += i;"), 4));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Value(window, "i") == "1", "the first stop's locals");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        try
        {
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("slow.Getter");
            Ui.Press(window, OperatingSystem.IsMacOS() ? "meta shift Enter" : "control shift Enter");
            Watched(view, "slow.Getter", "1500", "the slow watch");
            Ui.Run(window, AppActions.Evaluate);
            window.KeyTextInput("slow.Getter + 1");
            Ui.Press(window, "Enter");
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Role == VariableRole.Result && r.Value == "1501"), "the slow result");

            File.WriteAllText(spins + ".hold", string.Empty);
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => window.Debugger.Stop is not null, "the second stop's frames");
            // Continue pressed while an evaluation spins, its thread alone running.
            WaitDebugging(window, () => Said("began") > Said("ended"), "an evaluation of the second stop's values under way");
            DebugSession session = window.Debugger.Session!;
            long before = Ticks();
            Assert.True(window.Perform(AppActions.Resume), $"Resume was refused at the stop: {window.Status}");
            Assert.True(session.State == DebugState.Running && !editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint)
                && window.Status?.Contains(": running", StringComparison.Ordinal) == true,
                $"Continue left the window showing the stop: the session was {session.State} and the status bar said \"{window.Status}\"");
            Ui.PumpUntil(() => Ticks() > before, "the program to run on", TimeSpan.FromSeconds(30));
            WaitDebugging(window, () => Value(window, "i") == "3", "the third stop's locals, once the evaluation left running had ended");
            Assert.Equal("3", Value(window, "total"));
            // The other thread ticks during a spin only once the program runs: at a stop the evaluation's thread runs alone.
            string[] ended = [.. Ui.Shared(spins).Split('\n').Where(l => l.StartsWith("ended ", StringComparison.Ordinal))];
            Assert.True(ended.Any(l => l.Split(' ') is [_, string from, string to] && long.Parse(to, System.Globalization.CultureInfo.InvariantCulture) > long.Parse(from, System.Globalization.CultureInfo.InvariantCulture)),
                $"No evaluation spun while the program ran on, each spin's ticks the same at its start and end: the debugger waited for the stop's evaluations before it let the program go ({string.Join("; ", ended)})");
            RemoveWatches(window, "slow.Getter");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            RemoveWatches(window, "slow.Getter");
        }

        long Ticks() => long.TryParse(Ui.Shared(ticks), out long n) ? n : 0;
        int Said(string word) => Ui.Shared(spins).Split('\n').Count(l => l.StartsWith(word, StringComparison.Ordinal));
    }

    /// <summary>A program debugged with Hot Reload and stopped at once finds the thread of Passenger's hook in it in its call
    /// of the system's receive, partway through nothing an evaluation there could need, and on macOS and Linux, where .NET's
    /// sockets have a thread of their own, no such thread in a program that made no socket.</summary>
    private void A_program_stopped_at_once_finds_the_hooks_thread_waiting_in_its_read_with_no_thread_of_its_beside_it(MainWindow window)
    {
        string hook = Passenger.UpdateHandlers.Wire.ThreadName;
        string file = SelectCase(window, "hook-thread", "HookThread.cs");
        int probeLine = LineIn(file, "Console.WriteLine(probe);");
        int sleptLine = LineIn(file, "Console.WriteLine(\"slept\");");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(probeLine, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(sleptLine, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        WaitDebugging(window, () => Value(window, "probe") == "probe 1", "the first stop's probe, its ToString evaluated there");
        DebugSession session = window.Debugger.Session!;
        IReadOnlyList<DapThread> all = Ui.Await(session.ThreadsAsync(), "the program's threads");
        DapThread hooked = all.FirstOrDefault(t => t.Name == hook)
            ?? throw new Xunit.Sdk.XunitException($"The hook's thread is not among the program's: {string.Join(", ", all.Select(t => t.Name))}");
        // The Debug window lists the program's threads but Passenger's own, the one stopped on marked and named alone, its id unsaid.
        ComboBox threads = window.DebugWindow.GetVisualDescendants().OfType<ComboBox>().First(c => ReferenceEquals(c.ItemsSource, view.Threads));
        Ui.WaitFor(() => view.Threads.Count > 0 && view.StoppedThread == session.StoppedThread && threads.SelectedItem is DapThread, "the threads listed at the stop");
        string[] shown = [.. threads.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        Assert.True(view.Threads.All(t => t.Name != hook) && shown.Contains(ThreadWords.Main.Shown)
            && threads.GetVisualDescendants().OfType<RowIcon>().Any(i => i.DataKey == IconKeys.Pause && i.IsEffectivelyVisible),
            $"The threads list holds {string.Join(", ", view.Threads.Select(t => t.Name))} and shows [{string.Join(", ", shown)}] at the stop, where it leaves out {hook}, "
            + "names the main thread alone and marks it as the thread stopped on");
        IReadOnlyList<DapStackFrame> frames = Ui.Await(session.StackTraceAsync(hooked.Id), "the hook's thread's frames");
        // The topmost managed frame is the call into the system: what is above it, if shown, is the system's own.
        string called = frames.First(f => f.Name.Contains('!', StringComparison.Ordinal)).Name;
        string method = called[called.IndexOf('!', StringComparison.Ordinal)..];
        Assert.True(method.Contains("Receive", StringComparison.Ordinal) || method.Contains("recv", StringComparison.Ordinal),
            $"At a stop as Main began the hook's thread was not in its call of the system's receive, so a stop there catches it partway through what an evaluation may need: {Frames()}");

        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => editor.LineMarks.Contains(new LineMark(sleptLine, LineMarkKind.ExecutionPoint)), "the stop after the program slept");
        all = Ui.Await(session.ThreadsAsync(), "the threads at the second stop");
        Assert.False(!OperatingSystem.IsWindows() && all.Any(t => t.Name == ".NET Sockets"),
            $".NET's socket thread runs in a program that made no socket, started by the hook, where a stop can catch it starting: {string.Join(", ", all.Select(t => t.Name))}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

        string Frames() => string.Join("; ", frames.Select(f => f.Name));
    }

    private void A_value_from_the_stop_before_a_step_opens_to_an_error_never_to_another_values_members(MainWindow window)
    {
        string file = SelectCase(window, "stale-value", "StaleValue.cs");
        window.EditorArea.CodeEditor.GoTo(new TextPosition(LineIn(file, "Visit(visited);"), 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        WaitDebugging(window, () => Row(window, "inner") is not null, "the stop before the call");
        Passenger.App.ToolWindows.DebugModel view = window.BottomPanel.Debug;
        VariableNode stale = Row(window, "inner")!;
        Assert.True(stale.HasChildren);

        Ui.Run(window, AppActions.StepInto);
        Ui.WaitFor(() => Row(window, "inner") is null && Row(window, "visited") is not null, "the stop in the method called");
        // The row the last stop showed, opened as a click on it would: what it named is gone with that stop.
        Task opened = view.Tree.Expand(stale);
        Ui.WaitFor(() => opened.IsCompleted, "the row's members to be asked for");
        Assert.DoesNotContain(stale.Children ?? [], c => c.Name == "VisitedField");
        VariableNode refused = Assert.Single(stale.Children ?? []);
        Assert.Equal(VariableRole.Error, refused.Role);
        Assert.Contains("earlier stop", refused.Value, StringComparison.Ordinal);
        Assert.DoesNotContain(view.Tree.Rows, r => r.Parent == stale);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Running && view.Tree.Rows.Count == 0 && view.Frames.Count == 0,
            "the last stop's frames and values to be cleared while the program runs");
        Assert.Null(view.SelectedFrame);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }
}
