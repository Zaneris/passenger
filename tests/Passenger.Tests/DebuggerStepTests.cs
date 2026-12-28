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

/// <summary>Stepping from the window: over, into the call chosen, by force, into a library's code and past a loop by
/// the execution arrow; and what a step may stop at, exception breakpoints and a recorded call stepped back into.
/// Debugged, and the console's answers timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerStepTests : DebuggerRig, IClassFixture<DebuggerStepTests.EmbeddedFixtures>, IClassFixture<RestoredFolders>
{
    private readonly EmbeddedFixtures embedded;

    public DebuggerStepTests(EmbeddedFixtures embedded, RestoredFolders restored)
        : base(embedded, restored) => this.embedded = embedded;

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerStepTests Again() => new(embedded, Restored);

    /// <summary>Forced steps, steps into a library's embedded code, exception breakpoints by type, handler and persistence,
    /// and a recording stepped back and forward through.</summary>
    [AvaloniaFact]
    public async Task Forced_steps_exception_breakpoints_and_recorded_calls_stop_and_step_back_as_asked()
    {
        await StepApartAsync("forced steps and run to cursor pass breakpoints by and step into what just my code passes and just my code off steps into a library and stops at a breakpoint set there", Again,
            t => t.Forced_steps_and_run_to_cursor_pass_breakpoints_by_and_step_into_what_just_my_code_passes_and_just_my_code_off_steps_into_a_library_and_stops_at_a_breakpoint_set_there());
        await StepApartAsync("a library's embedded code a step stops in is read for the project referencing its assembly", Again,
            t => t.A_librarys_embedded_code_a_step_stops_in_is_read_for_the_project_referencing_its_assembly());
        await StepApartAsync("a breakpoint set in a library's file Go to Declaration opened stops the program there", Again,
            t => t.A_breakpoint_set_in_a_librarys_file_Go_to_Declaration_opened_stops_the_program_there());
        await StepApartAsync("an exception breakpoint added by its type stops where that type is thrown as its condition allows and at no other type", Again,
            t => t.An_exception_breakpoint_added_by_its_type_stops_where_that_type_is_thrown_as_its_condition_allows_and_at_no_other_type());
        await StepApartAsync("an exception breakpoint's handler options stop it where the user's code leaves the exception or where it handles it", Again,
            t => t.An_exception_breakpoints_handler_options_stop_it_where_the_users_code_leaves_the_exception_or_where_it_handles_it());
        await StepApartAsync("the Breakpoints window adds and removes exception breakpoints and the folder keeps them", Again,
            t => t.The_breakpoints_window_adds_and_removes_exception_breakpoints_and_the_folder_keeps_them());
        await StepApartAsync("record calls keeps a call's arguments and its return and step back shows each as it was", Again,
            t => t.Record_calls_keeps_a_calls_arguments_and_its_return_and_step_back_shows_each_as_it_was());
    }

    /// <summary>An async Main past a caught exception and Add(2, 3): Step Back shows Main's line calling Add with its return,
    /// Step Into Add's start, Step Forward its return; back to Main's start, into Fail's throw, forward to the live stop. In Add's
    /// second call, back to its start and its caller's line. After a loop, back a pass at a time; Smart Step Into, Run to
    /// Cursor, Into, Over and Out through the recording running nothing, Set Next Statement greyed, each tip saying so; at the
    /// stop on an exception a catch threw again, its first throw and the call that threw it, a record's own members.</summary>
    private void Record_calls_keeps_a_calls_arguments_and_its_return_and_step_back_shows_each_as_it_was()
    {
        Write("Program.cs", "Thread.CurrentThread.Name = \"Shop\"; try { Fail(); } catch (InvalidOperationException) { } int sum = Add(2, 3);\n"
            + "await Console.Out.WriteLineAsync($\"sum {sum}\");\nConsole.WriteLine(Add(sum, 1)); Show(new Pair(sum, 1));\nint Add(int a, int b)\n{\n"
            + "    return a + b;\n}\nvoid Fail() => throw new InvalidOperationException(\"no\");\nvoid Show(Pair pair) => Console.WriteLine(pair);\nint total = 0;\n"
            + "for (int i = 1; i <= 4; i++) { total += Price(i); }\nConsole.WriteLine($\"total {total}\"); for (int n = 1; n <= 2; n++) { await CostAsync(new Pair(n, 2)); } try { Fail(); } catch (InvalidOperationException) { throw; }\n"
            + "int Price(int quantity) => quantity * 10 - Discount(quantity);\nint Discount(int quantity) => quantity >= 3 ? quantity : 0;\n"
            + "async Task<decimal> CostAsync(Pair pair) { long began = System.Diagnostics.Stopwatch.GetTimestamp(); await Task.Delay(5); "
            + "Console.WriteLine($\"waited {System.Diagnostics.Stopwatch.GetElapsedTime(began).Ticks}\"); return pair.A * 1.5m; }\nrecord Pair(int A, int B);\n");
        MainWindow window = Open();
        window.Debugger.Breakpoints.Toggle(Program, 1);
        // Nothing turned on: a fresh state's settings record every program debugged.
        Assert.True(new AppSettings().RecordCalls && window.Settings.RecordCalls && window.Debugger.RecordsCalls,
            "A fresh state's settings, or this window's, record no calls, so a first debug session has nothing to step back to");
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 2, "the stop after Add's call");
        Words? liveMain = debug.Frames[0].NameWords?.Said;
        // The stop says it holds a recording, its Timeline listing the calls of the caret's method, Main's one, still running.
        DebugView view = window.DebugWindow;
        Ui.WaitFor(() => window.Debugger.Summary?.English.EndsWith(" moments recorded", StringComparison.Ordinal) == true && view.ShowsTimeline
            && view.TimelineViews.Choice == TimelineShows.Calls && view.CallsList.Items.OfType<CallRow>().SingleOrDefault()?.Call?.Ended == DapCallEnds.Running,
            () => $"the stop to say how many moments it recorded and the Timeline to list Main's one call running still, where it says {window.Debugger.Summary} "
                + $"and the Timeline {(view.ShowsTimeline ? "shows" : "is hidden")} listing {string.Join(", ", view.CallsList.Items.OfType<CallRow>().Select(r => r.Call?.Moment.Said.Format))}");
        Assert.Equal("1 call of Main", view.TimelineWords);
        // All Moments lists every moment, its live stop's row chosen.
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => view.MomentsList.IsEffectivelyVisible && view.MomentsList.SelectedItem is TimelineRow { Place: TimelinePlace.Live } live
                && Drawn(view.MomentsList, live).Contains("Program.cs:2", StringComparison.Ordinal),
            () => $"All Moments to list every moment with its live stop's row chosen, where {(view.MomentsList.SelectedItem as TimelineRow)?.Place} is chosen");
        Assert.Matches(@"^\d+ moments led to this stop \(\d+ recorded in all\)\.$", view.TimelineWords ?? string.Empty);

        // Step Back goes one step on Main's own lines: its line calling Add, what Add returned beside it as a step over shows it.
        Stepped(AppActions.StepBack, "Add() returned 5", 1, "Add's call at Main's line, its return beside it");
        Assert.True((Value(window, "Add() returned"), debug.SelectedFrame?.Name == debug.Frames.ElementAtOrDefault(1)?.Name, debug.Frames[0].Line) == ("5", true, 7),
            $"Main's line calling Add shows Add() returned {Value(window, "Add() returned")} in the frame {debug.SelectedFrame?.Name} at line {debug.SelectedFrame?.Line}, above it "
            + $"{debug.Frames[0].Name} at line {debug.Frames[0].Line}, where Main's frame at line 1 is chosen with Add's 5 beside it and Add's frame at its end, line 7, above");
        // The row's name is the debugger's words, said in the person's language; its English is an agent's.
        VariableNode returnedRow = Row(window, "Add() returned")!;
        UiLanguage pseudo = UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!;
        Assert.True(returnedRow.NameWords?.In(pseudo) is { } pseudoName && pseudoName != returnedRow.Name && pseudoName.Contains("Add()", StringComparison.Ordinal),
            $"Add's returned row reads {returnedRow.NameWords?.In(pseudo) ?? "no words of the debugger's"} in the pseudo-locale, where the debugger's words name it there");
        // Main's frame there, the program's top-level statements, is drawn as the live stop named it, in the person's language (#2698).
        TreeList frameRows = view.GetVisualDescendants().OfType<TreeList>().Single(list => list.ItemsSource == debug.FrameRows);
        UiLanguage.Put(pseudo);
        try
        {
            Ui.Settle();
            FrameRow pastMain = debug.FrameRows.Single(r => r.Frame?.Id == debug.Frames[1].Id);
            string drawn = Drawn(frameRows, pastMain);
            Assert.True(liveMain?.In(pseudo) is { } livePseudo && livePseudo != liveMain.English && drawn.Contains(livePseudo, StringComparison.Ordinal),
                $"In the pseudo-locale a past moment's frame of the top-level statements reads {drawn}, where the live stop named it {liveMain?.In(pseudo) ?? "in no words of the debugger's"}");
        }
        finally
        {
            UiLanguage.Put(Passenger.App.Settings.LanguageSetting.InForce(null));
            Ui.Settle();
        }
        // The step's line is marked apart from the live stop's, which keeps its arrow, and says what the call there returned.
        CodeEditor shownIn = window.EditorArea.CodeEditor;
        Assert.True(shownIn.LineMarks.Contains(new LineMark(0, LineMarkKind.PastPoint)) && shownIn.LineMarks.Contains(new LineMark(1, LineMarkKind.ExecutionPoint)),
            $"The editor marks {string.Join(", ", shownIn.LineMarks.Select(m => $"{m.Kind} at {m.Line + 1}"))}, where Main's line calling Add is marked at line 1 beside the live stop's arrow at line 2");
        Assert.Contains(new LineAnnotation(0, DebuggingWords.ReturnedChip("5"), LineAnnotationLook.Chip), shownIn.LineAnnotations);
        // Over the values, which moment of how many, what it was and when, on the past's ground; the status bar keeps the stop's.
        Banner past = view.GetVisualDescendants().OfType<Banner>().Single(b => b.Said?.StartsWith("Moment ", StringComparison.Ordinal) == true);
        Assert.Matches(@"^Moment \d+ of \d+ · Add\(2, 3\) returned 5 · [\d.]+ (ms|s) before the stop$", past.Said!);
        Assert.True(past.Background is Avalonia.Media.ISolidColorBrush ground && Application.Current!.TryFindResource(TokenKeys.Banner_Past, window.ActualThemeVariant, out object? token)
            && token is Avalonia.Media.ISolidColorBrush pastGround && ground.Color == pastGround.Color && Ui.Said(window) != past.Said
            && (view.MomentsList.SelectedItem as TimelineRow)?.Moment?.Said.Format == "Add() returned 5",
            $"The past banner stands on {past.Background}, the status bar says {Ui.Said(window)} and the Timeline chooses {(view.MomentsList.SelectedItem as TimelineRow)?.Moment?.Said.Format}, "
            + "where the banner has the past's ground, the status bar not its words, and the Timeline Add's return");
        // Its thread, the stop's (which the banner leaves unsaid), is named as the live stop names it, though no stop had yet.
        Assert.Contains(debug.Threads, t => t.Name == "Shop");
        Assert.Equal(Refusals.SnapshotValue.Shown, returnedRow.NoSetting);
        // Memory reads the program at its live stop: a recorded moment kept none of its bytes, as View Memory greyed says.
        VariablesList rows = view.VariablesList;
        rows.SelectedItem = returnedRow;
        rows.RaiseEvent(new ContextRequestedEventArgs());
        Ui.Settle();
        MenuItem viewMemory = rows.ContextMenu!.Items.OfType<MenuItem>().Single(item => Equals(item.Header, VariablesList.ViewMemory.Shown));
        rows.ContextMenu.Close();
        Ui.Settle();
        Assert.True(!viewMemory.IsEnabled && Equals(ToolTip.GetTip(viewMemory), Refusals.PastMemory.Shown),
            $"View Memory on a recorded value is {(viewMemory.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(viewMemory) ?? "nothing"}, where it greys saying the moment kept no memory");
        Assert.True(window.Perform(AppActions.ShowDebugMemory), $"Memory did not show: {Ui.Said(window)}");
        EmptyState memorySaid = view.GetVisualDescendants().OfType<DebugMemoryView>().Single().GetVisualDescendants().OfType<EmptyState>().Single();
        Ui.WaitFor(() => memorySaid.IsEffectivelyVisible && memorySaid.Text == Refusals.PastMemory.Shown,
            () => $"Memory to say a past moment's memory was not kept, where it says {memorySaid.Text}");
        Ui.Click(view.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(tab => Equals(tab.Content, "Debugger")));

        // Step Into there enters the call: Add's start, its arguments as it was called.
        Stepped(AppActions.StepInto, "Add(2, 3)", 5, "Add's start, entered from the line calling it");
        Assert.True((Value(window, "a"), Value(window, "b"), debug.Frames[0].Line, debug.Frames.ElementAtOrDefault(1)?.Line) == ("2", "3", 5, 1),
            $"Add's call shows a {Value(window, "a")} and b {Value(window, "b")} at line {debug.Frames[0].Line} above line {debug.Frames.ElementAtOrDefault(1)?.Line}, "
            + "where it was called with 2 and 3 at its first line, line 5, from line 1");
        Assert.True(window.EditorArea.CodeEditor.LineAnnotations.Any(a => a.Text.English == "a: 2"),
            $"The editor's lines show {string.Join(", ", window.EditorArea.CodeEditor.LineAnnotations.Select(a => a.Text))}, where Add's call shows a: 2 beside its line");
        // Read as Text on that line reads what the editor draws after it.
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(editor.LineAnnotations.First(a => a.Text.English == "a: 2").Line, 0));
        editor.Focus();
        PlainTextView read = ReadAsTextTests.Opened(window, window, "a recorded call's line");
        Assert.Contains("a: 2", read.Text, StringComparison.Ordinal);
        ReadAsTextTests.Escaped(window, window, () => editor.IsFocused, "the editor");
        Assert.Equal(["Add(2, 3)", "Add() returned 5"], debug.Moments.TakeLast(2).Select(m => m.Said.Format));
        Assert.Equal("Add(2, 3)", (view.MomentsList.SelectedItem as TimelineRow)?.Moment?.Said.Format);
        // A row chosen shows its moment beside the list; Left and Right close and open a call; Down walks on, keeping the keys.
        List<TimelineRow> Shown() => [.. view.MomentsList.Items.OfType<TimelineRow>()];
        TimelineRow thrown = Shown().Single(r => r.Moment?.Kind == DapMomentKinds.Thrown);
        TimelineRow fail = Shown().Take(Shown().IndexOf(thrown)).Last(r => r.Depth < thrown.Depth);
        Assert.True(fail.Moment?.Kind == DapMomentKinds.Call && fail.Moment.Said.Format.StartsWith("Fail(", StringComparison.Ordinal),
            $"The exception thrown is listed under {fail.Moment?.Said.Format}, where it ran in Fail's call");
        Ui.Click(Ui.Row(view.MomentsList, fail));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Index == fail.Moment!.Index && debug.Frames.FirstOrDefault()?.Line == 8 && view.ShowsTimeline,
            () => $"Fail's call chosen in the Timeline to show it beside the list, where it shows {window.Debugger.MomentShown?.Said.Format}");
        Ui.Press(window, "left");
        Assert.DoesNotContain(thrown, Shown());
        Ui.Press(window, "right");
        Assert.Contains(thrown, Shown());
        Ui.Press(window, "down");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Kind == DapMomentKinds.Thrown && Row(window, DapRows.Exception) is not null && view.MomentsList.IsKeyboardFocusWithin,
            () => $"Down to show the exception thrown with the keys still in the Timeline, where it shows {window.Debugger.MomentShown?.Said.Format}");
        view.MomentsFilter = "Add";
        Ui.Settle();
        Assert.Equal(["Add(2, 3)", "Add() returned 5"], Shown().Where(r => r.Moment?.Said.Format.Contains("Add", StringComparison.Ordinal) == true).Select(r => r.Moment!.Said.Format));
        Assert.DoesNotContain(Shown(), r => r.Moment?.Kind is DapMomentKinds.Thrown or DapMomentKinds.Caught);
        // The header counts the moments the filter shows of them all, and only while it has words.
        Assert.EndsWith($" The filter shows {Shown().Count(r => r.Moment is not null)} of {debug.Moments.Count}.", view.TimelineWords, StringComparison.Ordinal);
        view.MomentsFilter = string.Empty;
        Ui.Settle();
        Assert.Contains(thrown, Shown());
        Assert.DoesNotContain("The filter shows", view.TimelineWords, StringComparison.Ordinal);
        // Each moment's row says where it ran and how long before the stop.
        Assert.Matches(@"^Program\.cs:8 · −[\d.]+ (ms|s)$", Ui.Row(view.MomentsList, thrown).GetVisualDescendants().OfType<TextBlock>().Last().Text ?? string.Empty);
        // A return chosen there stands where the steps stand at it: Main's line calling Add, as Step Back showed it, shown once the click has settled.
        Ui.Click(Ui.Row(view.MomentsList, Shown().Single(r => r.Moment?.Said.Format == "Add() returned 5")));
        Assert.True(window.Debugger.MomentShown?.Said.Format == "Add() returned 5" && debug.SelectedFrame?.Line == 1,
            $"Once the window settled after Add's return was chosen in the Timeline it showed {window.Debugger.MomentShown?.Said.Format} at line {debug.SelectedFrame?.Line}, "
            + "where the choice was the window's work until it stood at Main's line 1 calling Add");
        Ui.Click(Ui.Row(view.MomentsList, Shown().Single(r => r.Moment?.Said.Format == "Add(2, 3)")));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Add(2, 3)" && debug.SelectedFrame?.Line == 5, "Add's call chosen again in the Timeline, at its start");

        // Step Forward goes on through Add to its return at its last line, what it returned beside its arguments.
        Stepped(AppActions.StepForward, "Add() returned 5", 7, "Add's return at its end");
        Assert.True((Value(window, "Add() returned"), Value(window, "a"), Value(window, "b")) == ("5", "2", "3")
            && shownIn.LineMarks.Contains(new LineMark(6, LineMarkKind.PastPoint)) && shownIn.LineAnnotations.Contains(new LineAnnotation(6, DebuggingWords.ReturnedChip("5"), LineAnnotationLook.Chip)),
            $"Add's return shows it returned {Value(window, "Add() returned")} with a {Value(window, "a")} and b {Value(window, "b")}, the editor marking "
            + $"{string.Join(", ", shownIn.LineMarks.Select(m => $"{m.Kind} at {m.Line + 1}"))}, where it returned 5 from 2 and 3 at its end, line 7, marked there with its chip");
        // Back past Add's start to the line that called it, then on Main's own lines: the exception it caught, its line calling Fail, its start.
        Stepped(AppActions.StepBack, "Add(2, 3)", 5, "Add's start again");
        Stepped(AppActions.StepBack, "Add() returned 5", 1, "Main's line calling Add, past Add's start");
        Stepped(AppActions.StepBack, "InvalidOperationException caught", 1, "the exception Main caught at line 1");
        Stepped(AppActions.StepBack, "Fail()", 1, "Main's line calling Fail, which threw");
        Stepped(AppActions.StepBack, "Main(", 1, "Main's start");
        Assert.Equal(Refusals.EarliestMoment.Shown, window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown);
        // Forward to the line calling Fail, Step Into it to its start, then on to the throw at its line.
        Stepped(AppActions.StepForward, "Fail()", 1, "Main's line calling Fail again");
        Stepped(AppActions.StepInto, "Fail()", 8, "Fail's start, entered from the line calling it");
        Stepped(AppActions.StepForward, "InvalidOperationException thrown: no", 8, "the throw in Fail");
        Assert.True(Row(window, DapRows.Exception)?.Value?.Contains("InvalidOperationException", StringComparison.Ordinal) == true,
            $"The throw shows $exception {Row(window, DapRows.Exception)?.Value}, where Fail threw an InvalidOperationException");
        // Past Fail's last step, back to the line that called it, then on through Main's to the live stop.
        foreach (string said in new[] { "Fail()", "InvalidOperationException caught", "Add() returned 5" })
        {
            Stepped(AppActions.StepForward, said, 1, $"{said} at Main's line again");
        }
        Assert.True(window.Perform(AppActions.StepForward), $"Step Forward did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.ShownSnapshot is null && debug.Frames.Count > 0 && debug.Frames[0].Line == 2, "the live stop shown again");
        Assert.Equal("5", Value(window, "sum"));
        Assert.Equal(TimelinePlace.Live, (view.MomentsList.SelectedItem as TimelineRow)?.Place);
        // Step Forward greys there, its tip saying why, beside Step Back, and no line is marked as a past stop's.
        Assert.Equal(Refusals.LiveStop.Shown, window.Actions.WhyNot(AppActions.StepForward, window.Actions.Context())?.Shown);
        Button forward = view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.StepForward);
        Assert.True(!forward.IsEnabled && ToolTip.GetTip(forward) is string why && why.EndsWith(Refusals.LiveStop.Shown, StringComparison.Ordinal),
            $"Step Forward at the live stop is {(forward.IsEnabled ? "enabled" : "greyed")} saying {ToolTip.GetTip(forward) ?? "nothing"}, where it greys saying it is the live stop");
        Assert.DoesNotContain(window.EditorArea.CodeEditor.LineMarks, m => m.Kind == LineMarkKind.PastPoint);

        // The Timeline shown by its action follows the stops: read anew at the next one, and listing nothing once the program has ended.
        Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
        Assert.True(view.MomentsList.IsKeyboardFocusWithin, "Show Timeline left the keys outside the Timeline's list");
        Ui.WaitFor(() => debug.Moments.Count >= 4, "the live stop's timeline read");
        window.Debugger.Breakpoints.Toggle(Program, 5);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 6, "the stop in Add's second call");
        Ui.WaitFor(() => debug.Moments.Count > 0 && debug.Moments[^1].Said.Format == "Add(5, 1)",
            () => $"the second stop's timeline to end with Add's second call, where it ends {string.Join(", ", debug.Moments.TakeLast(2).Select(m => m.Said.Format))}");
        // Stopped in a call, back to its start, which says nothing was called before the stop, then its caller's line, and forward again.
        Stepped(AppActions.StepBack, "Add(5, 1)", 5, "the start of the call stopped in");
        Banner start = view.GetVisualDescendants().OfType<Banner>().Single(b => b.Said?.StartsWith("Moment ", StringComparison.Ordinal) == true);
        Assert.EndsWith($" · {DebuggingWords.NothingCalledBeforeStop("Program.cs:6").Shown}", start.Said, StringComparison.Ordinal);
        Stepped(AppActions.StepBack, "Add(5, 1)", 3, "Main's line calling Add, which runs still");
        Stepped(AppActions.StepForward, "Add(5, 1)", 5, "Add's start again, on the way to the stop");
        Assert.True(window.Perform(AppActions.StepForward), $"Step Forward did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.Frames.FirstOrDefault()?.Line == 6, "Step Forward from Add's start to show the live stop in it");
        // After the loop, Step Back goes one pass of it at a time, each a line of Main's calling Price, its return beside it.
        window.Debugger.Breakpoints.Toggle(Program, 11);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 12, "the stop after the loop");
        DebugSession session = window.Debugger.Session!;
        int stops = session.Stops;
        // The key's step is the window's work until it has shown where it went, so the window settled after it shows that (#2689).
        foreach (string said in new[] { "Price() returned 36", "Price() returned 27" })
        {
            DapMoment? before = window.Debugger.MomentShown;
            Ui.Press(window, OperatingSystem.IsMacOS() ? "control meta OPEN_BRACKET" : "alt OPEN_BRACKET");
            Assert.True(window.Debugger.MomentShown is { } now && now.Index != before?.Index && now.Said.Format == said && debug.SelectedFrame?.Line == 11,
                $"Once the window settled after Step Back's key it showed {window.Debugger.MomentShown?.Said.Format ?? "the live stop"} at line {debug.SelectedFrame?.Line}, where the "
                + $"step was the window's work until it went back one pass to Main's line 11 calling Price, {said} beside it");
        }
        // Smart Step Into at a past moment offers the calls recorded at its line: at Main's line 3, Add's to Show's, the one taken shown.
        Stepped(AppActions.StepBack, "Price() returned 20", 11, "the second pass");
        Stepped(AppActions.StepBack, "Price() returned 10", 11, "the first pass");
        Stepped(AppActions.StepBack, "Show(", 3, "Main's line calling Show");
        CodeEditor shown = window.EditorArea.CodeEditor;
        shown.Focus();
        Ui.Run(window, AppActions.SmartStepInto);
        Ui.WaitFor(() => shown.IsChoosing, () => $"the calls recorded at line 3 to be offered, where it {Ui.Said(window)}");
        string[] offered = [.. shown.Choices.Select(r => shown.Document.Snapshot.GetText(r.Start, r.Length))];
        Assert.True(offered is ["Add", .., "Show"], $"Smart Step Into at line 3 offered {string.Join(", ", offered)}, where Add's call comes first and Show's last");
        Ui.Press(window, "Enter");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Add(5, 1)" && debug.SelectedFrame?.Line == 5,
            () => $"Add's second call taken to show its start, where it shows {window.Debugger.MomentShown?.Said.Format} at line {debug.SelectedFrame?.Line}");
        // Run to Cursor goes ahead through the recording to the caret's line, in the order the program ran: each pass's line in turn.
        foreach (string said in new[] { "Price() returned 10", "Price() returned 20", "Price() returned 27" })
        {
            shown.GoTo(new TextPosition(10, 0));
            Stepped(AppActions.RunToCursor, said, 11, $"the next pass's line calling Price, {said} beside it");
        }
        // The program's own steps go through the recording meanwhile, running nothing: into the pass's call, over, out, over.
        Stepped(AppActions.StepInto, "Price(3)", 13, "the third pass's call of Price, entered");
        Ui.WaitFor(() => Value(window, "quantity") == "3", () => $"the third pass's call to show its quantity 3, where it shows {Value(window, "quantity")}");
        Stepped(AppActions.StepOver, "Discount() returned 3", 13, "Price's line calling Discount, its return beside it");
        Stepped(AppActions.StepOut, "Price() returned 27", 11, "Main's line calling Price, its return beside it");
        // There Set Next Statement greys; each tip says what its button does there, Variables what a moment keeps, Detach why it greys.
        shown.GoTo(new TextPosition(10, 0));
        Assert.Equal(Refusals.NextStatementAtLiveStop.Shown, window.Actions.WhyNot(AppActions.SetNextStatement, window.Actions.Context())?.Shown);
        string Tip(string action) => ToolTip.GetTip(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == action)) as string ?? string.Empty;
        Button liveLink = view.GetVisualDescendants().OfType<Button>().Single(b => ActionTips.ActionOf(b) == AppActions.ShowLiveStop);
        TextBlock unrecorded = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == DebuggingWords.LocalsNotRecorded.Shown);
        Assert.True(Tip(AppActions.StepOver).Contains(DebuggingWords.PastStepOver.Shown, StringComparison.Ordinal)
            && Tip(AppActions.RunToCursor).Contains(DebuggingWords.PastRunToCursor.Shown, StringComparison.Ordinal)
            && Tip(AppActions.Resume).Contains(DebuggingWords.ResumesFromLiveStop("Program.cs:12").Shown, StringComparison.Ordinal)
            && Tip(AppActions.StepBack).Contains(DebuggingWords.RecordingKeepsCalls.Shown, StringComparison.Ordinal)
            && Tip(AppActions.Detach).EndsWith(DebuggingWords.DebuggerStartedIt.Shown, StringComparison.Ordinal)
            && liveLink.Content is string linkWords && ActionTips.Keys(AppActions.ShowExecutionPoint) is { } liveKeys
            && linkWords == ActionTips.Named(DebugView.BackToLive, liveKeys).Shown && Equals(ToolTip.GetTip(liveLink), DebuggingWords.LiveStopAbout.Shown)
            && unrecorded.IsEffectivelyVisible,
            $"At a past moment Step Over's tip reads {Tip(AppActions.StepOver)}, Run to Cursor's {Tip(AppActions.RunToCursor)}, Resume's {Tip(AppActions.Resume)}, Step Back's "
            + $"{Tip(AppActions.StepBack)}, Detach's {Tip(AppActions.Detach)}, the live stop's link {liveLink.Content} ({ToolTip.GetTip(liveLink)}), and Variables' note is "
            + $"{(unrecorded.IsEffectivelyVisible ? "shown" : "hidden")}, where each says what it does there");
        // Run to Cursor where no moment ahead stands at the caret's line greys saying so.
        shown.GoTo(new TextPosition(1, 0));
        Assert.Equal(Refusals.NoMomentAhead("2").Shown, window.Actions.WhyNot(AppActions.RunToCursor, window.Actions.Context())?.Shown);
        Stepped(AppActions.StepOver, "Price() returned 36", 11, "the next pass, at Main's line");
        Assert.True(window.Perform(AppActions.StepOut), $"Step Out did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.ShownSnapshot is null && debug.Frames.Count > 0 && debug.Frames[0].Line == 12,
            () => $"Step Out from Price's return to show the live stop after the loop, where it {Ui.Said(window)}");
        Assert.True((session.Stops, session.State, Value(window, "total")) == (stops, DebugState.Paused, "93"),
            $"Steps through the recording ran the program ({session.Stops - stops} stops, {session.State}, total {Value(window, "total")}), where they ran nothing");
        // This Method lists the caret's method's calls, Price's four, each argument in a column, what it returned after them.
        CodeEditor code = window.EditorArea.CodeEditor;
        code.GoTo(new TextPosition(12, 6));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        Ui.WaitFor(() => Calls().Count == 4 && view.Overview.IsEffectivelyVisible,
            () => $"This Method to list Price's four calls under the overview, where it lists {string.Join(", ", Calls().Select(c => c.Moment.Said.Format))}");
        Assert.True((string.Join(" ", Calls().Select(c => c.Values.Single())), string.Join(" ", Calls().Select(c => c.Result)), view.TimelineWords)
            == ("1 2 3 4", "10 20 27 36", "4 calls of Price"),
            $"Price's calls read {string.Join(" ", Calls().Select(c => c.Values.Single()))} returning {string.Join(" ", Calls().Select(c => c.Result))} under {view.TimelineWords}, "
            + "where it was called with 1 to 4, returned 10, 20, 27 and 36, and the Timeline says so");
        // The overview's lanes for breakpoints passed and exceptions take the colours their rows mark those moments in.
        Avalonia.Media.Color Token(string key) => view.TryFindResource(key, view.ActualThemeVariant, out object? found) && found is Avalonia.Media.ISolidColorBrush brush ? brush.Color : default;
        Avalonia.Media.Color[] lanes = [.. view.Overview.GetVisualDescendants().OfType<Border>().Where(b => b.Width == b.Height * 2).Select(b => (b.Background as Avalonia.Media.ISolidColorBrush)?.Color ?? default)];
        Assert.True(lanes.Length == 3 && lanes[1] == Token(DebugView.KindMark(DapMomentKinds.Passed).Colour) && lanes[2] == Token(DebugView.KindMark(DapMomentKinds.Thrown).Colour)
            && lanes[1] == Token(TokenKeys.Icon),
            $"The overview's lanes are {string.Join(", ", lanes)}, where breakpoints passed take the icons' colour their rows mark them in, {Token(TokenKeys.Icon)}, and exceptions the error's");
        // At the docked window's own height the rows come first: room for five under their titles, the overview over them.
        Assert.True(view.CallsList.Bounds.Height >= DebugView.RowsKept * ListRow.Height && view.Overview.IsEffectivelyVisible,
            $"The calls list is {view.CallsList.Bounds.Height} high with the overview {(view.Overview.IsEffectivelyVisible ? "shown" : "hidden")}, "
            + $"where it keeps room for {DebugView.RowsKept} rows of {ListRow.Height} under the overview");
        // A row chosen shows its call; the overview's keys walk on, a numeric column's title plots it, the plot's keys walk too.
        Ui.Click(Ui.Row(view.CallsList, view.CallsList.Items.OfType<CallRow>().Single(r => r.Call?.Values.Single() == "3")));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Price(3)" && Value(window, "quantity") == "3" && view.Overview.IsEffectivelyVisible,
            () => $"the third call chosen to show it, where it shows {window.Debugger.MomentShown?.Said.Format}");
        view.Overview.Focus();
        Ui.Press(window, "right");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format == "Price(4)" && (view.CallsList.SelectedItem as CallRow)?.Call?.Values.Single() == "4",
            () => $"Right on the overview to walk on to the fourth call, where it shows {window.Debugger.MomentShown?.Said.Format}");
        Ui.Click(view.GetVisualDescendants().OfType<Button>().Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "quantity")));
        Ui.WaitFor(() => view.Trend.IsEffectivelyVisible && debug.TrendRead is { Bins.Count: 4 } plotted && (plotted.Least, plotted.Greatest) == (1, 4),
            () => $"quantity plotted across Price's calls, where it plots {debug.TrendRead?.Bins.Count} points from {debug.TrendRead?.Least} to {debug.TrendRead?.Greatest}");
        Assert.EndsWith(" · plotting quantity", view.TimelineWords, StringComparison.Ordinal);
        Assert.True(view.CallsList.Bounds.Height >= DebugView.RowsKept * ListRow.Height,
            $"The calls list is {view.CallsList.Bounds.Height} high with quantity plotted, where the plot leaves room for {DebugView.RowsKept} rows");
        // Beside the list at the docked window's height or over it maximized, the plot stands on the overview's axis (#2493).
        SharesAxis(beside: true, "at the docked window's height");
        view.Trend.Focus();
        Assert.True(window.Perform(AppActions.MaximizeToolWindow), $"Maximize Tool Window did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => !Beside(), "the plot over the list in the Debug window maximized");
        SharesAxis(beside: false, "in the Debug window maximized");
        Assert.True(window.Perform(AppActions.MaximizeToolWindow), $"Maximize Tool Window did not restore the Debug window: {Ui.Said(window)}");
        Ui.WaitFor(Beside, "the plot beside the list again at the docked window's height");
        LanesWhole("beside the calls with quantity plotted");
        // The plot's keys walk the calls as the overview's do: Home to the first, its quantity the least.
        view.Trend.Focus();
        Ui.Press(window, "home");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Index == debug.TrendRead!.Bins[0].LowMoment && Value(window, "quantity") == "1",
            () => $"Home on the plot to show the first call, where it shows {window.Debugger.MomentShown?.Said.Format}");
        Ui.Click(view.GetVisualDescendants().OfType<Button>().Single(b => b.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "quantity · plotted")));
        Ui.WaitFor(() => !view.Trend.IsVisible && debug.Plotted is null && view.Overview.IsEffectivelyVisible, "the plotted title pressed again to stop plotting");
        LanesWhole("over the calls");
        Ui.Click(view.Overview, new Point(view.Overview.Bounds.Width - 2, view.Overview.Bounds.Height / 2));
        Ui.WaitFor(() => window.Debugger.MomentShown is null && debug.Frames.FirstOrDefault()?.Line == 12, "the overview's right edge to show the live stop again");
        // The steps, Step Back and Forward, Evaluate, then Just My Code; the stop's thread, frames and values left, the Timeline right, the smaller (#2635, #3589).
        Control[] tools = [.. view.Steps.Children];
        string[] steps = [.. tools.OfType<Button>().Select(b => b.Name).OfType<string>().Where(name => name.StartsWith("app.", StringComparison.Ordinal))];
        Avalonia.Controls.Primitives.ToggleButton justMyCode = tools.OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .Single(t => ToolTip.GetTip(t) is string tip && tip.StartsWith(ActionTitles.JustMyCode.Shown, StringComparison.Ordinal));
        PaneSplit halves = view.TimelineSplit;
        Assert.True(steps.SequenceEqual([AppActions.StepOver, AppActions.StepInto, AppActions.SmartStepInto, AppActions.StepOut, AppActions.RunToCursor, AppActions.StepBack,
                AppActions.StepForward, AppActions.Evaluate]) && Array.IndexOf(tools, justMyCode) > Array.IndexOf(tools, tools.OfType<Button>().Single(b => b.Name == AppActions.Evaluate)) + 1
            && !halves.IsStacked && view.VariablesList.TranslatePoint(default, view)!.Value.X < view.MomentsList.TranslatePoint(default, view)!.Value.X
            && halves.ColumnDefinitions[0].ActualWidth / halves.Bounds.Width is > 0.5 and < 0.6,
            $"The Debug window's toolbar reads {string.Join(", ", steps)} with Just My Code at {Array.IndexOf(tools, justMyCode)} of {tools.Length}, its panes "
            + $"{halves.ColumnDefinitions[0].ActualWidth} and {halves.ColumnDefinitions[2].ActualWidth} wide, {(halves.IsStacked ? "one over the other" : "side by side")}, "
            + "where the steps through code come first, then Step Back and Step Forward and Evaluate, Just My Code apart after them, and the stop's panes take the left, somewhat over half");
        // At the smallest width the tools stand on one line beside the tabs; in the pseudo-locale each fixed column's title is whole (#2493).
        window.Width = MainWindow.SmallestWidth;
        Passenger.App.Docking.DockLayout laid = window.DockHost.Capture();
        try
        {
            Ui.Settle();
            Panel bar = (Panel)view.Steps.Parent!;
            Assert.True(bar.Children.All(c => c.Bounds.Y == 0) && view.Steps.Bounds.X > 0 && bar.Bounds.Height <= bar.Children.Max(c => c.Bounds.Height) + 0.5
                && view.Steps.Children.Skip(1).Take(2).All(c => !ShrinkingRow.HasGone(c)),
                $"At {window.Bounds.Width} wide the Debug window's tools stand at {view.Steps.Bounds} in a bar {bar.Bounds.Height} high, "
                + "where they stand on one line beside its tabs, Step Over and Step Into kept");
            // Variables keeps a stop's values in sight, the Timeline under it where the tab is tall enough, until the person moves the divider (#2508).
            window.DockHost.Apply(laid with { BottomHeight = 420 });
            Ui.Settle();
            PaneSplit split = view.TimelineSplit;
            double least = DebugView.ValuesKept * ListRow.Height;
            double timeline = split.RowDefinitions[2].ActualHeight;
            Assert.True(split.IsStacked && view.ShowsTimeline && view.VariablesList.Bounds.Height >= least && timeline >= ToolBars.Height - 0.5
                && (timeline <= ToolBars.Height + 1.5 || timeline >= ToolBars.Height + 2 * ListRow.Height - 1.5),
                $"At {window.Bounds.Width} wide Variables is {view.VariablesList.Bounds.Height} high over a Timeline {timeline} high, where it keeps "
                + $"{DebugView.ValuesKept} rows of the stop's values in sight, the Timeline giving way to its bar alone or its bar, titles and a row, never part of one");
            Point divider = split.Divider.TranslatePoint(new Point(split.Divider.Bounds.Width / 2, split.Divider.Bounds.Height / 2), window)!.Value;
            Ui.Drag(window, divider, divider - new Vector(0, 3 * ListRow.Height));
            Ui.Settle();
            double set = view.VariablesList.Bounds.Height;
            window.Width = 1200;
            Ui.Settle();
            window.Width = MainWindow.SmallestWidth;
            Ui.Settle();
            Assert.True(set < least && Math.Abs(view.VariablesList.Bounds.Height - set) < 1,
                $"Variables stood {set} high once the person moved the divider and {view.VariablesList.Bounds.Height} once the window was laid out again, where their split stands as they set it");
            UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, Passenger.App.Settings.LanguageSetting.Carried)!);
            Ui.Settle();
            ColumnTitles titles = view.CallTitles!;
            TextBlock[] cut = [.. new[] { titles.Titles[0], titles.Titles[^1] }.Where(TrimmedTip.IsCutShort)];
            Grid row = view.CallsList.GetVisualDescendants().OfType<Grid>().First(g => g.ColumnDefinitions.Count == titles.Titles.Count && g.Height == ListRow.Height);
            Control took = row.Children.First(c => Grid.GetColumn(c) == titles.Titles.Count - 1);
            double tookEnd = took.TranslatePoint(new Point(took.Bounds.Width, 0), view)!.Value.X + took.Margin.Right;
            double titleEnd = titles.Titles[^1].TranslatePoint(new Point(titles.Titles[^1].Bounds.Width, 0), view)!.Value.X + titles.Titles[^1].Margin.Right;
            Assert.True(cut.Length == 0 && Math.Abs(tookEnd - titleEnd) < 1,
                $"In the pseudo-locale {string.Join(" and ", cut.Select(t => t.Text))} end in an ellipsis, and the time a call took ends at {tookEnd:0.#} "
                + $"under its title ending at {titleEnd:0.#}, where each fixed column is as wide as its title and its cells under it");
            // The moment's number and the time stand as every table's numbers do: in the code's face, at their columns' right.
            TextBlock[] numbers = [row.Children.OfType<TextBlock>().First(t => Grid.GetColumn(t) == 0), took.GetVisualDescendants().OfType<TextBlock>().Single()];
            Assert.True(numbers.All(n => n.Classes.Contains(StyleClasses.Code) && n.TextAlignment == Avalonia.Media.TextAlignment.Right)
                && new[] { titles.Titles[0], titles.Titles[^1] }.All(t => t.TextAlignment == Avalonia.Media.TextAlignment.Right),
                $"A call's moment and time read {string.Join(" and ", numbers.Select(n => $"'{n.Text}' {(n.Classes.Contains(StyleClasses.Code) ? "in code" : "in words")} at its {n.TextAlignment}"))}, "
                + "where every table writes a number in the code's face at its column's right, as ColumnTitles.Number does");
        }
        finally
        {
            UiLanguage.Put(Passenger.App.Settings.LanguageSetting.InForce(null));
            window.DockHost.Apply(laid);
            window.Width = 1200;
            Ui.Settle();
        }
        // In a 1000 by 700 window, the tab too short for the Timeline's rows under the values, it shows them (#2659).
        double high = window.Height;
        (window.Width, window.Height) = (1000, 700);
        Ui.Settle();
        Assert.True(view.ShowsTimeline && view.CallsList.IsEffectivelyVisible && view.CallsList.Bounds.Height >= ListRow.Height,
            $"At 1000 by 700 the Timeline is {(view.ShowsTimeline ? "shown" : "hidden")} {(view.TimelineSplit.IsStacked ? "under" : "beside")} the values, its calls "
            + $"{view.CallsList.Bounds.Height} high, where it has room for its rows");
        (window.Width, window.Height) = (1200, high);
        Ui.Settle();
        ShownAfter(AppActions.StepBack, "Price() returned 36", "the last call Main made before the stop");
        // Resume, its title saying so, goes on from the live stop, which it says as it goes.
        Assert.Equal(ActionTitles.ResumeFromLiveStop.English, window.Actions[AppActions.Resume]!.TitleWhere(window.Actions.Context()).English);
        List<string> told = [];
        EventHandler<Words> heard = (_, words) => told.Add(words.English);
        window.Debugger.Message += heard;
        Ui.Run(window, AppActions.Resume);
        window.Debugger.Message -= heard;
        Assert.Contains(DebuggingWords.GoingOnFromLiveStop("Program.cs:12").English, told);
        // At the unhandled throw's stop: the throw, the call that threw it, a record's own members, Add's return no word of it.
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused, StopReason: StopReasons.Exception }, "the stop on the exception Main's catch throws again at the end");
        void StepBackOnce()
        {
            (int?, int?) before = (window.Debugger.MomentShown?.Index, debug.SelectedFrame?.Line);
            Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown is { } now && (now.Index, debug.SelectedFrame?.Line) != before, "the step before shown");
        }
        // Main's catch threw again what Fail threw: the card offers Fail's throw and its call, where the exception began, never the catch's throw the stop stands at (#2728).
        string[] Offered() => window.ExceptionCardShown is { } card ? [.. card.GetVisualDescendants().OfType<Button>().Where(b => b.IsVisible).Select(ActionButtons.GetAction).OfType<string>()] : [];
        Ui.WaitFor(() => Offered() is [AppActions.StepBackToThrow, AppActions.StepBackToThrowingCall],
            () => $"the exception's card to offer the throw Main's catch threw again and the call that threw it, where it offers {string.Join(", ", Offered())}");
        Stepped(AppActions.StepBackToThrow, "InvalidOperationException thrown: no", 8, "Fail's throw, where the exception Main's catch threw again began");
        Stepped(AppActions.StepBackToThrowingCall, "Fail()", 8, "Fail's call, which first threw it");
        Assert.True(window.Perform(AppActions.ShowLiveStop), $"Show Live Stop did not run: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null, "the live stop shown again");
        StepBackOnce();
        Assert.True((window.Debugger.MomentShown!.Said.Format, debug.Frames[0].Line) == ("InvalidOperationException thrown: no", 12),
            $"The moment before the unhandled exception's stop is {window.Debugger.MomentShown!.Said.Format} at line {debug.Frames[0].Line}, where "
            + "Main's catch threw again at line 12 what Fail threw");
        ShownAfter(AppActions.StepBackToThrowingCall, "Fail()", "the call that threw");
        ShownAfter(AppActions.StepBackToThrow, "InvalidOperationException thrown", "the throw again");
        while (window.Debugger.MomentShown?.Said.Format.StartsWith("Show(", StringComparison.Ordinal) != true)
        {
            StepBackOnce();
        }
        Stepped(AppActions.StepInto, "Show(", 9, "Show's start, its record as it was given");
        VariableNode pair = Row(window, "pair")!;
        Ui.Await(debug.Tree.Expand(pair), "the recorded record's members to open");
        Assert.Equal(["A", "B"], debug.Tree.Rows.Where(r => r.Parent == pair).Select(r => r.Name));
        while (window.Debugger.MomentShown?.Kind != DapMomentKinds.Return)
        {
            StepBackOnce();
        }
        string returned = window.Debugger.MomentShown!.Said.Format;
        Assert.True(returned == "Add() returned 6" && !window.EditorArea.CodeEditor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround),
            $"Add's second return ({returned}) shows {string.Join(", ", window.EditorArea.CodeEditor.LineAnnotations.Select(a => $"{a.Text} at {a.Line + 1}"))}, "
            + "where the exception thrown after it is no word of its lines");
        // An awaited async method's calls, the second completing still at this stop: a record as it prints, what each returned.
        code.GoTo(new TextPosition(14, 60));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls().Count == 2 && Calls()[0].Moment.Said.Format.StartsWith("CostAsync(", StringComparison.Ordinal),
            () => $"This Method to list CostAsync's two calls, where it lists {string.Join(", ", Calls().Select(c => c.Moment.Said.Format))}");
        // Each call's time, what it ran and what the debugger held, spans the await it measured itself, however long the system's timer let it wait.
        double[] Waited() => [.. System.Text.RegularExpressions.Regex.Matches(window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), @"waited (\d+)")
            .Select(m => TimeSpan.FromTicks(long.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).TotalMilliseconds)];
        Ui.WaitFor(() => Waited().Length == 2, () => $"CostAsync's two calls to print how long each waited, where the console says {window.BottomPanel.Debug.Console.Document.Snapshot}");
        double[] waited = Waited();
        Assert.True((string.Join(" | ", Calls().Select(c => c.Values.Single())), string.Join(" ", Calls().Select(c => c.Result)), string.Join(" ", Calls().Select(c => c.Ended)))
            == ("Pair { A = 1, B = 2 } | Pair { A = 2, B = 2 }", "1.5 3.0", "returned returned") && waited.Length == 2
            && Calls().Zip(waited).All(c => c.First.Milliseconds + c.First.Held >= c.Second - 0.001 && c.Second > 0),
            $"CostAsync's calls read {string.Join(" | ", Calls().Select(c => $"{c.Values.Single()} returned {c.Result} ({c.Ended} after {c.Milliseconds} ms, {c.Held} ms held)"))}, "
            + $"where each was given a Pair, returned A times 1.5 and ran past its await, which took {string.Join(" and ", waited)} ms by the program's own clock");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        // Once the program has ended, its Timeline lists nothing, and Show Timeline brings the Debugger tab saying once that nothing is debugged.
        Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
        Ui.WaitFor(() => debug.Moments.Count == 0, () => $"the ended program's Timeline to list nothing, where it lists {debug.Moments.Count}");
        SaysNothingDebuggedOnce(window, "brought by Show Timeline once the program ended");
        // A run whose start asked for no recording, as an agent's may: Step Back and the Timeline say so, never Settings (#2687).
        window.DebugSelected(record: false);
        WaitDebugging(window, () => window.Debugger.Session is { State: DebugState.Paused } && debug.Frames.Count > 0, "the stop of a run started asking for no recording");
        Assert.True(window.Perform(AppActions.ShowDebugTimeline), $"Timeline did not show: {Ui.Said(window)}");
        EmptyState? unrecordedSaid = null;
        Ui.WaitFor(() => (unrecordedSaid = view.GetVisualDescendants().OfType<EmptyState>().FirstOrDefault(e => e.IsEffectivelyVisible && e.Offered is not null)) is not null,
            () => $"the Timeline to say why the run records nothing, where the run {(window.Debugger.Session?.RecordsFromStart == true ? "records" : "records nothing")} "
                + $"stopped at line {debug.Frames.FirstOrDefault()?.Line}");
        Assert.True(window.Settings.RecordCalls && window.Debugger.Session is { RecordsFromStart: false }
            && window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown == Refusals.StartedUnrecordedAsked.Shown
            && unrecordedSaid!.Text == Refusals.StartedUnrecordedAsked.Shown && unrecordedSaid.Offered?.StartsWith(ActionTitles.RestartToRecord.Shown, StringComparison.Ordinal) == true,
            $"A run started asking for no recording, {(window.Debugger.Session?.RecordsFromStart == true ? "recording all the same" : "recording nothing")}, Settings "
            + $"{(window.Settings.RecordCalls ? "recording" : "not recording")}, greys Step Back saying "
            + $"{window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown ?? "nothing"} and its Timeline says {unrecordedSaid.Text} offering {unrecordedSaid.Offered}, "
            + "where both say its start asked for no recording and the Timeline offers Restart to Record");
        Ui.Run(window, AppActions.Stop);
        WaitDebugging(window, () => !window.Debugger.IsDebugging, "the run started asking for no recording to stop");
        window.Close();

        // An action's step through the recording, read once the window settled after it: its moment's words and line (#2689).
        void Stepped(string action, string said, int line, string what)
        {
            (int?, int?) before = (window.Debugger.MomentShown?.Index, debug.SelectedFrame?.Line);
            Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
            Ui.Settle();
            Assert.True(window.Debugger.MomentShown is { } now && (now.Index, debug.SelectedFrame?.Line) != before
                && now.Said.Format.StartsWith(said, StringComparison.Ordinal) && debug.SelectedFrame?.Line == line,
                $"Once the window settled after {action} it showed {window.Debugger.MomentShown?.Said.Format ?? "the live stop"} at line {debug.SelectedFrame?.Line}, "
                + $"where it shows {what}, {said} at line {line}; {Ui.Said(window)}");
        }

        void ShownAfter(string action, string said, string what)
        {
            DapMoment? before = window.Debugger.MomentShown;
            Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown is { } now && now.Index != before?.Index, () => $"{action} to show {what}, where it {Ui.Said(window)}");
            Assert.True(window.Debugger.MomentShown!.Said.Format.StartsWith(said, StringComparison.Ordinal),
                $"{action} showed {window.Debugger.MomentShown.Said.Format}, where it shows {what}, {said}");
        }

        // The plot standing beside the calls' list, right of it, rather than over it.
        bool Beside() => view.Trend.TranslatePoint(default, view)!.Value.X >= view.CallsList.TranslatePoint(default, view)!.Value.X + view.CallsList.Bounds.Width - 1;

        // The overview stands whole under its bar's line, a gap between, or not at all, at every height of the Debug window (#3720).
        void LanesWhole(string where)
        {
            double wide = window.Width;
            Passenger.App.Docking.DockLayout stood = window.DockHost.Capture();
            Border bar = view.TimelineViews.GetVisualAncestors().OfType<Border>().First(b => b.Parent is DockPanel);
            Control pane = (Control)bar.Parent!;
            HashSet<bool> seen = [];
            foreach (double width in new[] { wide, MainWindow.SmallestWidth })
            {
                window.Width = width;
                for (double height = 100; height <= 440; height += 20)
                {
                    window.DockHost.Apply(stood with { BottomHeight = height, Wide = null });
                    Ui.Settle();
                    seen.Add(view.Overview.IsEffectivelyVisible);
                    if (!view.Overview.IsEffectivelyVisible)
                    {
                        continue;
                    }
                    double top = view.Overview.TranslatePoint(default, pane)!.Value.Y;
                    Assert.True(top >= bar.Bounds.Bottom + 2 && top + view.Overview.Lanes.Bottom <= pane.Bounds.Height + 0.5 && view.Overview.Bounds.Height >= view.Overview.Lanes.Bottom - 0.5,
                        $"{where}, {width} wide and the Debug window {height} high, the overview's lanes stand from {top:0.#} to {top + view.Overview.Lanes.Bottom:0.#} "
                        + $"in {view.Overview.Bounds.Height:0.#}, where the bar ends at {bar.Bounds.Bottom:0.#} and the pane at {pane.Bounds.Height:0.#}");
                }
            }
            Assert.True(seen.Count == 2, $"{where} the overview was {(seen.Contains(true) ? "never hidden" : "never shown")} at any height, so its giving way was not checked");
            window.Width = wide;
            window.DockHost.Apply(stood);
            Ui.Settle();
        }

        // The plot's chart and the overview's begin and end at one place across, so a moment stands at one place on both.
        void SharesAxis(bool beside, string where)
        {
            Ui.Settle();
            Rect plot = new(view.Trend.Axis.TranslatePoint(default, view)!.Value, view.Trend.Axis.Bounds.Size);
            Rect strip = new(view.Overview.Axis.TranslatePoint(default, view)!.Value, view.Overview.Axis.Bounds.Size);
            Assert.True(Beside() == beside && view.Overview.IsEffectivelyVisible && Math.Abs(plot.X - strip.X) < 0.5 && Math.Abs(plot.Width - strip.Width) < 0.5,
                $"{where} the plot stands {(Beside() ? "beside" : "over")} the list across {plot.X:0.#} to {plot.Right:0.#}, the overview "
                + $"{(view.Overview.IsEffectivelyVisible ? "shown" : "hidden")} across {strip.X:0.#} to {strip.Right:0.#}, where the plot stands "
                + $"{(beside ? "beside" : "over")} the list on the overview's axis");
        }
    }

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

    /// <summary>Force Step Over passes a call's breakpoint by, Force Run to Cursor runs past it to the caret's line, Force Step
    /// Into steps into what Just My Code passes by; Just My Code turned off as the program runs, Step Into a library's call
    /// stops in its decompiled code, read-only, the decompile said while it lasts, a breakpoint set there binds and stops the
    /// program, and Go to Declaration and Find Usages go on from there as from the program's own code; Remove All Breakpoints
    /// takes them all away; Exception Settings opens the exceptions' breakpoints.</summary>
    private void Forced_steps_and_run_to_cursor_pass_breakpoints_by_and_step_into_what_just_my_code_passes_and_just_my_code_off_steps_into_a_library_and_stops_at_a_breakpoint_set_there()
    {
        Write("Program.cs", "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    total += Calc.Twice(i);\n}\ntotal = Calc.Hidden(total);\n"
            + "Console.Write(\"total \"); Console.WriteLine(total);\n\nstatic class Calc\n{\n    public static int Twice(int value)\n    {\n        return value * 2;\n    }\n\n"
            + "    [System.Diagnostics.DebuggerNonUserCode]\n    public static int Hidden(int value)\n    {\n        return value + 1;\n    }\n}\n");
        MainWindow window = Open(languageServer: true);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(0, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(12, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        StartDebugging(window);
        DebugSession session = window.Debugger.Session!;
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 }, "the stop at the first line");
        editor.GoTo(new TextPosition(3, 4));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 2 }, "Run to Cursor's stop at the loop's call");

        Ui.Run(window, AppActions.ForceStepOver);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 3 }, "Force Step Over's stop");
        Assert.True(Shown(window) is not 12 && Value(window, "total") == "2",
            $"Force Step Over over Twice stopped at line {Shown(window) + 1} with total {Value(window, "total") ?? "not listed"}, where it passes Twice's breakpoint by");

        editor.GoTo(new TextPosition(5, 0));
        Ui.Run(window, AppActions.ForceRunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 4 }, "Force Run to Cursor's stop");
        Assert.True(Shown(window) == 5 && Value(window, "total") == "12",
            $"Force Run to Cursor stopped at line {Shown(window) + 1} with total {Value(window, "total") ?? "not listed"}, where it runs past Twice's breakpoint to line 6");

        Ui.Run(window, AppActions.ForceStepInto);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 5 }, "Force Step Into's stop");
        Assert.True(Shown(window) is >= 16 and <= 18, $"Force Step Into stopped at line {Shown(window) + 1}, where it steps into Hidden, which Just My Code passes by");

        editor.GoTo(new TextPosition(6, 0));
        Ui.Run(window, AppActions.RunToCursor);
        WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 6 }, "Run to Cursor's stop at Console.Write");
        // Decompiled afresh, so the step waits for it, whatever an earlier run of the suite left.
        string decompiled = Path.Combine(DebugSession.SymbolCache, "System.Console");
        if (Directory.Exists(decompiled))
        {
            Directory.Delete(decompiled, recursive: true);
        }
        List<string> said = [];
        EventHandler<WorkChange> heard = (_, change) =>
        {
            if (!change.Ended)
            {
                said.Add(change.Work.Stage.English);
            }
        };
        window.Actions.Work.Changed += heard;
        try
        {
            Ui.Click(JustMyCodeToggle(window));
            Assert.False(window.Debugger.JustMyCode || JustMyCodeToggle(window).IsChecked == true, "Just My Code pressed in the Debug window left it on");
            Ui.Run(window, AppActions.StepInto);
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 7 }, "Step Into's stop in Console.Write once System.Console is decompiled");
            Passenger.App.Workspace.OpenDocument? library = window.EditorArea.Active;
            Assert.True(library is { Name: "Console.cs", IsDecompiled: true, Text.IsReadOnly: true }
                && window.EditorArea.CodeEditor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint),
                $"Step Into Console.Write with Just My Code off showed {library?.Path ?? "no file"}{(library?.Text.IsReadOnly == true ? ", read-only" : "")}, "
                + "where it stops in System.Console's code, decompiled and read-only, at its execution point");
            Assert.True(said.Contains($"{DebuggerWords.Decompiling("System.Console").Shown}…"), $"The status bar said {string.Join(", ", said)} while the step waited for System.Console's decompile");

            // A breakpoint in the decompiled file binds where System.Console's code is, and the program stops at it.
            string[] lines = library!.Text.Snapshot.ToString().Split('\n');
            int signature = Array.FindIndex(lines, l => l.Contains("public static void WriteLine(int value)", StringComparison.Ordinal));
            int call = signature < 0 ? -1 : Array.FindIndex(lines, signature, l => l.Contains("WriteLine(value);", StringComparison.Ordinal));
            Assert.True(call > signature, $"The decompiled {library.Path} has no Console.WriteLine(int) to set a breakpoint in");
            window.Debugger.Breakpoints.Toggle(library.Path, call);
            LineBreakpoint inLibrary = Assert.Single(window.Debugger.Breakpoints.In(library.Path));
            Ui.WaitFor(() => inLibrary.Status == BreakpointStatus.Bound, () => $"the breakpoint in decompiled Console.WriteLine(int) to bind, not to say {inLibrary.Message?.English}");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 8 }, "the stop at the breakpoint in decompiled Console.WriteLine(int)");
            Assert.True(window.EditorArea.Active?.Path == library.Path && Shown(window) == call,
                $"The breakpoint in decompiled Console.WriteLine(int) at line {call + 1} stopped at line {Shown(window) + 1} of {window.EditorArea.Active?.Path ?? "no file"}");

            // On from the library's code as from the program's own: to Console.Out's declaration there, and WriteLine(int)'s use in the program.
            editor.GoTo(new TextPosition(call, lines[call].IndexOf("Out.", StringComparison.Ordinal) + 1));
            Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
            Ui.WaitFor(() => window.EditorArea.Active?.Path == library.Path && editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Contains("TextWriter Out", StringComparison.Ordinal),
                () => $"Go to Declaration on Console.Out in the decompiled {library.Name} to land on its declaration there, where the window shows "
                    + $"{window.EditorArea.Active?.Path}:{editor.CaretPosition.Line + 1}, saying {window.Status}");
            editor.GoTo(new TextPosition(signature, lines[signature].IndexOf("WriteLine", StringComparison.Ordinal) + 1));
            Ui.FindUsagesAtCaret(window);
            Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage?.Path == Program),
                () => $"Find Usages of Console.WriteLine(int) in the decompiled {library.Name} to list the program's call, where it lists "
                    + $"{string.Join(", ", window.Find.Rows.Select(r => r.Usage?.Path).OfType<string>().Distinct().Select(Path.GetFileName))}, saying {window.Status}");
            window.ShowToolWindow(ToolWindowIds.Debug);
        }
        finally
        {
            window.Actions.Work.Changed -= heard;
            if (!window.Debugger.JustMyCode)
            {
                Ui.Click(JustMyCodeToggle(window));
            }
        }
        Assert.True(window.Debugger.JustMyCode && JustMyCodeToggle(window).IsChecked == true, "Just My Code pressed again was left off");

        Ui.Run(window, AppActions.RemoveAllBreakpoints);
        Assert.DoesNotContain(editor.LineMarks, mark => mark.Kind == LineMarkKind.Breakpoint);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => session.State == DebugState.Ended, "the program to run to its end");
        Assert.Contains("total 13", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

        Ui.Run(window, AppActions.ExceptionSettings);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.IsType<ExceptionBreakpoint>(breakpoints.Chosen);
        Ui.Press(window, "ESCAPE");
        window.Close();

        static int? Shown(MainWindow window) => window.EditorArea.CodeEditor.LineMarks.Where(m => m.Kind == LineMarkKind.ExecutionPoint).Select(m => (int?)m.Line).FirstOrDefault();

        static Avalonia.Controls.Primitives.ToggleButton JustMyCodeToggle(MainWindow window) => window.DebugWindow.GetVisualDescendants()
            .OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(t => Avalonia.Automation.AutomationProperties.GetName(t) == "Just My Code");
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

    private void An_exception_breakpoint_added_by_its_type_stops_where_that_type_is_thrown_as_its_condition_allows_and_at_no_other_type()
    {
        Write("Program.cs", "for (int turn = 1; turn <= 3; turn++)\n{\n    try\n    {\n        throw new ArgumentException($\"argument {turn}\");\n    }\n"
            + "    catch (ArgumentException)\n    {\n    }\n    try\n    {\n        throw new InvalidOperationException($\"operation {turn}\", new FormatException(\"inner\"));\n    }\n"
            + "    catch (InvalidOperationException)\n    {\n    }\n}\nConsole.WriteLine(\"done\");\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        BreakpointsWindow breakpoints = OpenBreakpoints(window);
        ExceptionBreakpoint operation = AddException(window, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
        // Its row names the type as C# writes it, its full name in its tip.
        TextBlock named = ((ShrinkingRow)Row(breakpoints, operation.Location).Content!).Children.OfType<TextBlock>().First();
        Assert.True(named.Text == "InvalidOperationException" && Equals(ToolTip.GetTip(named), "System.InvalidOperationException"),
            $"The exception breakpoint's row reads {named.Text} with the tip {ToolTip.GetTip(named) ?? "none"}, where it names InvalidOperationException, its full name in its tip");
        // A new breakpoint on a type stops wherever it is thrown, however it is handled.
        Assert.Equal(ExceptionScenarios.All, operation.Scenarios);
        Ui.Click(breakpoints.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText?.StartsWith("A C# condition", StringComparison.Ordinal) == true));
        window.KeyTextInput("turn == 2");
        Ui.Click(Button(breakpoints, "Done"));
        Assert.Null(window.Popup);
        Assert.Equal("turn == 2", operation.Condition);

        // The argument exceptions and the first turn's pass: the stop is the second turn's, at the line that threw it.
        StartDebugging(window);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround), "the stop at the exception breakpoint");
        LineAnnotation thrown = Assert.Single(editor.LineAnnotations, a => a.Look == LineAnnotationLook.ErrorOnGround);
        Assert.Equal(11, thrown.Line);
        Assert.True(Caught(window, "operation 2"), $"The line said {thrown.Text.English} of {window.Debugger.Stop?.Exception}, where the program's own catch takes the exception");
        Assert.Equal("2", Value(window, "turn"));
        // The card names the method whose catch takes it as a link, which goes to that catch.
        Ui.WaitFor(() => window.ExceptionCardCatchLink is not null, () => $"the card's link to the catch: {window.ExceptionCardText ?? "no card"}");
        Assert.Equal("Program (top-level statements)", ((TextBlock)window.ExceptionCardCatchLink!.Content!).Text);
        // Its type and its inner exception's as C# writes them, each full name in a tip.
        object?[] tips = [.. window.ExceptionCardShown!.GetVisualDescendants().OfType<Control>().Select(c => ToolTip.GetTip(c)).Where(tip => tip is not null)];
        Assert.True(window.ExceptionCardText!.Contains("\nInvalidOperationException (thrown, caught in ", StringComparison.Ordinal)
            && window.ExceptionCardText.Contains("\nInner exception\nFormatException: inner", StringComparison.Ordinal) && !window.ExceptionCardText.Contains("System.FormatException", StringComparison.Ordinal)
            && tips.Contains("System.InvalidOperationException") && tips.Contains("System.FormatException"),
            $"The card reads {window.ExceptionCardText} with the tips {string.Join(", ", tips)}, where it names the exception and its inner one as C# writes them, their full names in tips");
        Ui.Click(window.ExceptionCardCatchLink);
        Ui.WaitFor(() => editor.CaretPosition.Line is 13 or 14, () => $"the caret at the catch, line 14 or 15: it is on line {editor.CaretPosition.Line + 1}");

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        Assert.Contains("done", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    private void An_exception_breakpoints_handler_options_stop_it_where_the_users_code_leaves_the_exception_or_where_it_handles_it()
    {
        // Handled where thrown; List.Sort's own, from the comparer's; then where awaited, thrown inside an await using.
        Write("Program.cs", "try\n{\n    throw new InvalidOperationException(\"caught by the program\");\n}\ncatch (InvalidOperationException)\n{\n}\n"
            + "List<int> numbers = [3, 1, 2];\ntry\n{\n    numbers.Sort((_, _) => throw new InvalidOperationException(\"left to List.Sort\"));\n}\n"
            + "catch (InvalidOperationException)\n{\n}\ntry\n{\n    await Use();\n}\ncatch (InvalidOperationException)\n{\n}\nConsole.WriteLine(\"done\");\n"
            + "async Task Use()\n{\n    await using (Res res = new())\n    {\n        throw new InvalidOperationException(\"through await using\");\n    }\n}\n"
            + "class Res : IAsyncDisposable\n{\n    public async ValueTask DisposeAsync() => await Task.Yield();\n}\n");
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        BreakpointsWindow breakpoints = OpenBreakpoints(window);
        // "Any exception" off, so only the breakpoint on the type stops the program.
        Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException).GetVisualDescendants().OfType<CheckBox>().First());
        Assert.False(window.Debugger.Breakpoints.Exceptions[0].Enabled);
        ExceptionBreakpoint operation = AddException(window, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
        // User-unhandled: handled outside the user's code, or not at all, which the note under the rows says with where it is thrown.
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        Assert.Contains(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible
            && t.Text == "Stops where an exception is thrown in any code and handled in external code or left unhandled: both must hold.");
        Ui.Click(Button(breakpoints, "Done"));
        Assert.Equal(ExceptionScenarios.Thrown | ExceptionScenarios.HandledInExternalCode | ExceptionScenarios.Unhandled, operation.Scenarios);

        StartDebugging(window);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround) || window.Debugger.Session?.State == DebugState.Ended,
            "the stop where List.Sort catches the comparer's exception");
        // Caught outside the program's code, in List.Sort's own, which the line names.
        Assert.True(Thrown(editor) is (10, string left) && left.StartsWith("InvalidOperationException (thrown, caught in ", StringComparison.Ordinal)
            && !left.StartsWith("InvalidOperationException (thrown, caught in Program", StringComparison.Ordinal) && window.Debugger.Stop?.Exception == "InvalidOperationException: left to List.Sort",
            $"The stop's line said {Thrown(editor)} of {window.Debugger.Stop?.Exception}, where List.Sort's own catch takes the comparer's exception at line 10");
        // The card's stack trace folds List.Sort's frames into one row as Frames does, a press opening it in place.
        Ui.WaitFor(() => window.ExceptionCardRuns.Count > 0, () => $"the card's stack trace to fold List.Sort's frames into one row: {window.ExceptionCardText ?? "no card"}");
        static string Trace(string card) => card[card.IndexOf("\nStack trace\n", StringComparison.Ordinal)..];
        string folded = Trace(window.ExceptionCardText!);
        Assert.True(System.Text.RegularExpressions.Regex.IsMatch(folded, @"\n\d+ frames of \.NET(\n|$)") && !folded.Contains("ArraySortHelper", StringComparison.Ordinal),
            $"The card's stack trace reads {folded}, where List.Sort's frames are one row saying how many frames of .NET it holds");
        string run = folded.Split('\n').First(l => l.EndsWith("frames of .NET", StringComparison.Ordinal));
        Ui.Click(window.ExceptionCardRuns[0]);
        Ui.WaitFor(() => Trace(window.ExceptionCardText!) is var open && open.Contains("ArraySortHelper", StringComparison.Ordinal) && open.Contains(run, StringComparison.Ordinal),
            () => $"the press to open List.Sort's frames under their row, where the card reads {window.ExceptionCardText}");
        FramesFolded(window);
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end past the exceptions it handles");

        breakpoints = OpenBreakpoints(window);
        Ui.Click(Row(breakpoints, "System.InvalidOperationException"));
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        Ui.Click(Scenario(breakpoints, "Exception handler", "External code"));
        Ui.Click(Scenario(breakpoints, "Exception handler", "Unhandled"));
        // With no handler box checked it never stops, said in the words an agent's answer takes too.
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        string inactive = ExceptionBreakpoint.InactiveIn(ExceptionScenarios.Thrown)!.Shown;
        Assert.Contains(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == inactive && t.IsEffectivelyVisible);
        Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
        Assert.DoesNotContain(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == inactive && t.IsEffectivelyVisible);
        Ui.Click(Button(breakpoints, "Done"));
        Assert.Equal(ExceptionScenarios.Thrown | ExceptionScenarios.HandledInUserCode, operation.Scenarios);
        StartDebugging(window);
        WaitDebugging(window, () => editor.LineAnnotations.Any(a => a.Look == LineAnnotationLook.ErrorOnGround) || window.Debugger.Session?.State == DebugState.Ended,
            "the stop at the exception the program catches");
        Assert.True(Thrown(editor) is (2, _) && Caught(window, "caught by the program"), $"The stop was {Thrown(editor)}, where the program's own catch takes it at line 2");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => Thrown(editor) is (10, _) && window.Debugger.Stop?.Exception?.Contains("Failed to compare", StringComparison.Ordinal) == true || window.Debugger.Session?.State == DebugState.Ended,
            "the stop at List.Sort's exception the program catches");
        Assert.True(Thrown(editor) is (10, _) && Caught(window, "Failed to compare two elements in the array."),
            $"The second stop was not at List.Sort's own exception but {Thrown(editor)}, the session {window.Debugger.Session?.State}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => Thrown(editor) is (int line, _) && line != 10 || window.Debugger.Session?.State == DebugState.Ended, "the stop where Use threw what the program catches");
        Assert.True(Thrown(editor) is (27, _) && Caught(window, "through await using"),
            $"The third stop was at {Thrown(editor)?.ToString() ?? "none"}, the session {window.Debugger.Session?.State}, where it is once, where Use threw what the program's own "
            + "catch takes past its await, the catch the compiler wrote for Use's await using no handler of the program's");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
    }

    /// <summary>At a stop in a comparer List.Sort calls, under an async Main: the frames between the comparer and Main, and
    /// those below Main, each one muted row of .NET's, closed; a click opens a run in place, Show All Frames lists every
    /// frame a row, and Copy Stack copies every frame whatever is folded. An agent's answer at the stop folds them as the
    /// rows do, a run one line of its indexes and the row's words.</summary>
    private static void FramesFolded(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Debug);
        DebugModel debug = window.BottomPanel.Debug;
        string Rows() => string.Join(" | ", debug.FrameRows.Select(r => r.Frame?.Name ?? $"[{r.Said(debug.Frames)}]"));
        Ui.WaitFor(() => debug.FrameRows.Count(r => r.Frame is null) == 2, () => $"the runs of .NET's frames folded, where the frames list shows {Rows()}");
        FrameRow sorting = debug.FrameRows[1];
        Assert.True(debug.FrameRows[0].Frame?.Name.Contains("lambda(", StringComparison.Ordinal) == true && sorting is { Frame: null, IsExpanded: false }
            && sorting.Folded.Count >= 2 && sorting.Said(debug.Frames).English == $"{sorting.Folded.Count} frames of .NET"
            && debug.FrameRows[2].Frame?.Source?.Name == "Program.cs" && debug.FrameRows[^1] is { Frame: null, IsExpanded: false },
            $"The frames list shows {Rows()}, where it shows the comparer, List.Sort's frames as one closed row of .NET's, Main, and the frames below Main as one");
        TreeList frames = window.DebugWindow.GetVisualDescendants().OfType<TreeList>().First(l => ReferenceEquals(l.ItemsSource, debug.FrameRows));
        // Main's row begins with its type and name, its namespace, parameters and place in its tip; short of room its place goes, never its name.
        DapStackFrame main = debug.FrameRows[2].Frame!;
        string place = $"Program.cs:{main.Line}";
        frames.Width = Shown().Wants + 250;
        Ui.WaitFor(() => Shown().HasPlace, () => $"Main's row with room for its place to name it, where it reads {Shown()}");
        Assert.True(FrameRow.NameOf(main).English is "Program.Main" or "Program (top-level statements)" && Shown() is { Method: var named, HasPlace: true, Tip: var tip }
            && named == FrameRow.NameOf(main).Shown && tip == $"{FrameRow.WholeNameOf(main).Shown}\n{place}", $"Main's row reads {Shown()}, where the debugger names it {main.Name} at {place}");
        frames.Width = Shown().Wants + 60;
        Ui.WaitFor(() => !Shown().HasPlace, () => $"Main's row to give up its place in a list {frames.Bounds.Width} wide, where it reads {Shown()}");
        Assert.True(Shown().Whole && Shown().Tip?.EndsWith(place, StringComparison.Ordinal) == true, $"Short of room Main's row reads {Shown()}, where its name stands whole and its tip holds its place");
        frames.Width = double.NaN;
        Ui.Settle();

        (string? Method, bool Whole, double Wants, bool HasPlace, string? Tip) Shown()
        {
            ShrinkingRow row = Ui.Row(frames, debug.FrameRows[2]).GetVisualDescendants().OfType<ShrinkingRow>().First();
            TextBlock[] words = [.. row.Children.OfType<TextBlock>()];
            return (words[0].Text, !words[0].TextLayout.TextLines.Any(line => line.HasCollapsed), words[0].TextLayout.WidthIncludingTrailingWhitespace, !ShrinkingRow.HasGone(words[^1]),
                ToolTip.GetTip(row) as string);
        }
        Ui.Click(frames.ContainerFromItem(sorting)!);
        Ui.WaitFor(() => sorting.IsExpanded && debug.FrameRows.Count == 4 + sorting.Folded.Count, () => $"the click to open List.Sort's frames in place, where the list shows {Rows()}");
        Assert.True(debug.FrameRows.Skip(2).Take(sorting.Folded.Count).Select(r => r.Frame).SequenceEqual(sorting.Folded),
            $"Opened, the run shows {Rows()}, where its frames stand under it in the stack's order");
        Ui.ChooseFromMenu(frames, "Show All Frames");
        Ui.WaitFor(() => debug.ShowsAllFrames && debug.FrameRows.Select(r => r.Frame).SequenceEqual(debug.Frames), () => $"Show All Frames to list every frame, where it lists {Rows()}");
        Ui.ChooseFromMenu(frames, "Show All Frames");
        Ui.WaitFor(() => !debug.ShowsAllFrames && debug.FrameRows.Count(r => r.Frame is null) == 2, () => $"the runs folded again, where the list shows {Rows()}");
        Ui.ChooseFromMenu(frames, "Copy Stack");
        Ui.WaitFor(() => Ui.Clipboard(window)?.Split('\n').Length == debug.Frames.Count, () => $"every frame on the clipboard, where it holds {Ui.Clipboard(window)}");
        List<string> rows = [];
        int at = 0;
        foreach (FrameRow row in FrameRow.Of(debug.Frames, null, all: false))
        {
            rows.Add(row.Frame is { } own ? $"{at}: {own.Name}" : $"{at}-{at + row.Folded.Count - 1}: {row.Said(debug.Frames).English}");
            at += row.Frame is null ? row.Folded.Count : 1;
        }
        Passenger.App.Mcp.DebugSnapshot answer = Assert.IsType<Passenger.App.Mcp.DebugSnapshot>(
            Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(), "an agent's answer at the stop", TimeSpan.FromMinutes(1)));
        Assert.True(answer.Frames.Count == rows.Count && answer.Frames.Zip(rows).All(pair => pair.First.StartsWith(pair.Second, StringComparison.Ordinal)),
            $"An agent's answer lists the frames as\n{string.Join('\n', answer.Frames)}\nwhere the Debug window folds them as\n{string.Join('\n', rows)}");
    }

    private void The_breakpoints_window_adds_and_removes_exception_breakpoints_and_the_folder_keeps_them()
    {
        string settings = TestFolders.Create("settings-");
        try
        {
            MainWindow first = Keeping(settings);
            BreakpointsWindow breakpoints = OpenBreakpoints(first);
            AddException(first, breakpoints, "InvalidOperationEx", "System.InvalidOperationException");
            Ui.Click(Scenario(breakpoints, "Exception handler", "User code"));
            AddException(first, breakpoints, "ArgumentNull", "System.ArgumentNullException");
            Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException).GetVisualDescendants().OfType<CheckBox>().First());
            // A folder of no XAML or GDScript files lists neither's errors.
            Assert.Equal([ExceptionBreakpoint.AnyException, "System.InvalidOperationException", "System.ArgumentNullException"], breakpoints.Listed.Select(b => b.Location));
            Assert.DoesNotContain(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text is "XAML Binding Errors" or "GDScript Errors");
            // Each exception breakpoint's row says which exceptions it stops at, as its Suspend If does.
            foreach ((string type, string taken) in new[] { (ExceptionBreakpoint.AnyException, "thrown in any code and handled in external code or left unhandled"),
                ("System.InvalidOperationException", "thrown in any code and handled in external code or left unhandled"), ("System.ArgumentNullException", "thrown in any code and handled anywhere or left unhandled") })
            {
                Assert.True(Row(breakpoints, type).GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == taken),
                    $"{type}'s row says {string.Join(" ", Row(breakpoints, type).GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))}, where it should say it stops at exceptions {taken}");
            }
            // In another language the folder's own exception breakpoint is named in it, in its row and over its properties.
            UiLanguage japanese = UiLanguage.Of("ja", LanguageSetting.Carried)!;
            UiLanguage.Put(japanese);
            try
            {
                Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException));
                string named = DebuggingWords.AnyExceptionName.In(japanese);
                string[] shown = [.. breakpoints.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is { Length: > 0 }).Select(t => t.Text!)];
                Assert.True(shown.Count(t => t == named) == 2 && !shown.Contains(ExceptionBreakpoint.AnyException),
                    $"In Japanese the Breakpoints window read {string.Join(" | ", shown)}, where Any exception's row and the title over its properties say \"{named}\"");
            }
            finally
            {
                UiLanguage.Put(UiLanguage.English);
            }
            Assert.False(first.Debugger.Breakpoints.BindingErrors.Enabled, "XAML Binding Errors was on in a folder that never turned it on");
            BindingErrorBreakpoint turnedOn = first.Debugger.Breakpoints.BindingErrors;
            first.Debugger.Breakpoints.Update(turnedOn, enabled: true, turnedOn.Suspend, "$bindingError.Path == \"Name\"", turnedOn.HitCondition, turnedOn.LogMessage);
            Ui.Click(Button(breakpoints, "Done"));
            first.Close();

            MainWindow second = Keeping(settings);
            IReadOnlyList<ExceptionBreakpoint> kept = second.Debugger.Breakpoints.Exceptions;
            Assert.Equal([null, "System.InvalidOperationException", "System.ArgumentNullException"], kept.Select(e => e.Type));
            Assert.False(kept[0].Enabled);
            Assert.Equal(ExceptionScenarios.Thrown | ExceptionScenarios.HandledInExternalCode | ExceptionScenarios.Unhandled, kept[1].Scenarios);
            Assert.Equal(ExceptionScenarios.All, kept[2].Scenarios);
            BindingErrorBreakpoint bindings = second.Debugger.Breakpoints.BindingErrors;
            Assert.Equal((true, "$bindingError.Path == \"Name\""), (bindings.Enabled, bindings.Condition));

            breakpoints = OpenBreakpoints(second);
            Ui.Click(Row(breakpoints, "System.ArgumentNullException"));
            Ui.Press(second, "Delete");
            Ui.Click(Row(breakpoints, ExceptionBreakpoint.AnyException));
            Ui.Press(second, "Delete");
            Assert.Equal([ExceptionBreakpoint.AnyException, "System.InvalidOperationException"], breakpoints.Listed.Select(b => b.Location));
            Ui.Press(second, "Escape");
            second.Close();

            MainWindow third = Keeping(settings);
            Assert.Equal([null, "System.InvalidOperationException"], third.Debugger.Breakpoints.Exceptions.Select(e => e.Type));
            Assert.True(third.Debugger.Breakpoints.BindingErrors.Enabled, "XAML Binding Errors was not kept on with the folder");
            third.Close();
        }
        finally
        {
            TestFolders.Delete(settings);
        }
    }

    /// <summary>One of the "Suspend If" boxes for the chosen exception breakpoint: its row's label and its
    /// own.</summary>
    private static CheckBox Scenario(BreakpointsWindow breakpoints, string row, string box)
    {
        TextBlock label = breakpoints.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == row && t.IsEffectivelyVisible);
        Grid grid = (Grid)label.Parent!;
        Panel boxes = grid.Children.OfType<Panel>().First(p => Grid.GetRow(p) == Grid.GetRow(label));
        return boxes.Children.OfType<CheckBox>().First(c => (string?)c.Content == box);
    }

    /// <summary>Where a line's execution arrow is drawn, right of its number, in the window's coordinates.</summary>
    private static Point Arrow(MainWindow window, CodeEditor editor, int line) =>
        editor.TranslatePoint(editor.GutterColumnPoint(editor.Gutter!.Marks, line), window)!.Value;

    /// <summary>A library built apart with its sources embedded in its PDB, on no disk, in a folder named as another project's
    /// assembly, which a third project references: Force Step Into its method from a program referencing it stops in its code
    /// as the debugger holds it, read-only, read for the program's project, never that third's, so Go to Declaration leads
    /// to what the library declares in another file and Find Usages lists the program's call.</summary>
    private void A_librarys_embedded_code_a_step_stops_in_is_read_for_the_project_referencing_its_assembly()
    {
        string folder = embedded.EmbeddedFolder;
        string program = Path.Combine(folder, "Viewer", "Program.cs");
        string decoy = Path.Combine(folder, "Viewer", "Viewer", "Program.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            window.OpenFile(program);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(1, 0));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            StartDebugging(window);
            DebugSession session = window.Debugger.Session!;
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 1 }, "the stop at the call of the library's method");
            Ui.Run(window, AppActions.ForceStepInto);
            WaitDebugging(window, () => session is { State: DebugState.Paused, Stops: 2 } && window.EditorArea.Active?.Name == "Circle.cs", "Force Step Into's stop in the library's Area");
            Passenger.App.Workspace.OpenDocument embedded = window.EditorArea.Active!;
            Assert.True(embedded is { IsDecompiled: true, Text.IsReadOnly: true }, $"Force Step Into the library's Area showed {embedded.Path}, not its embedded code, read-only");

            // Read for the program's project, which references the library, never Helpers, which references an assembly named Tools.
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the language server to load the solution");
            Ui.PlaceAfter(editor, "Units.Squ");
            Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
            Ui.WaitFor(() => window.EditorArea.Active?.Name == "Units.cs" && editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Contains("Squared", StringComparison.Ordinal),
                () => $"Go to Declaration on Units.Squared in the library's embedded {embedded.Name} to land on its declaration in Units.cs, where the window shows "
                    + $"{window.EditorArea.Active?.Path}:{editor.CaretPosition.Line + 1}, saying {window.Status}");
            window.EditorArea.Activate(embedded);
            Ui.PlaceAfter(editor, "public double Are");
            Ui.FindUsagesAtCaret(window);
            string called = PathNames.Canonical(program);
            Ui.WaitFor(() => window.Find.Rows.Any(r => r.Usage?.Path == called),
                () => $"Find Usages of Area in the library's embedded {embedded.Name} to list the program's call, where it lists "
                    + $"{string.Join(", ", window.Find.Rows.Select(r => r.Usage?.Path).OfType<string>().Distinct().Select(Path.GetFileName))}, saying {window.Status}");
            // Its exception's card names the frame's file from the open folder, a link to the file the frame names.
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.ExceptionCardLinks.Count > 0, () => $"the exception's card, its frame a link: {window.ExceptionCardText ?? "no card"}");
            string place = $"{Path.Combine("Viewer", "Program.cs")}:line 4";
            Assert.Equal(place, ((TextBlock)Assert.Single(window.ExceptionCardLinks).Content!).Text);
            Ui.Click(window.ExceptionCardLinks[0]);
            Ui.Settle();
            // The window names a file by its canonical path, which the test's own, made through TMPDIR's /var on macOS, may not be.
            Assert.True(window.EditorArea.Active?.Path is { } opened && PathNames.Same(opened, PathNames.Canonical(program)) && editor.CaretPosition.Line == 3
                && !window.EditorArea.Documents.Any(d => d.Path is { } path && PathNames.Same(path, PathNames.Canonical(decoy))),
                $"The card's link to {place} opened {window.EditorArea.Active?.Path} at line {editor.CaretPosition.Line + 1}, where the frame names {program}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A breakpoint set where Go to Declaration opened a library's method, before the program was ever debugged, binds
    /// once the library loads and stops the program in that method: in a source the library's symbols carry, and in the language
    /// server's decompile of one without symbols, each time at the line asked for.</summary>
    private void A_breakpoint_set_in_a_librarys_file_Go_to_Declaration_opened_stops_the_program_there()
    {
        MainWindow window = Ui.OpenFolder(embedded.EmbeddedFolder, languageServer: true);
        try
        {
            string program = PathNames.Canonical(Path.Combine(embedded.EmbeddedFolder, "Viewer", "Program.cs"));
            window.OpenFile(program);
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, "the language server to load the solution");
            Passenger.App.Workspace.OpenDocument opened = window.EditorArea.Active!;
            (LineBreakpoint Set, string Code)[] set = [Declared("circle.Are", "return Units.Squared"), Declared("Console.WriteL", "Out.WriteLine(value);")];
            StartDebugging(window);
            DebugSession session = window.Debugger.Session!;
            for (int i = 0; i < set.Length; i++)
            {
                int stops = i + 1;
                WaitDebugging(window, () => session.State == DebugState.Ended || session is { State: DebugState.Paused } && session.Stops == stops, $"the stop at {set[i].Code}");
                Assert.True(session.State == DebugState.Paused && set[i].Set.Status == BreakpointStatus.Bound,
                    $"The breakpoint at {set[i].Code} of {set[i].Set.Path} is {set[i].Set.Status}, saying {set[i].Set.Message?.English ?? "nothing"}, the program {session.State}");
                Ui.WaitFor(() => window.EditorArea.Active is { } shown && window.EditorArea.CodeEditor.LineMarks.FirstOrDefault(m => m.Kind == LineMarkKind.ExecutionPoint) is { Line: var at }
                    && shown.Text.Snapshot.GetLineText(at).Contains(set[i].Code, StringComparison.Ordinal),
                    () => $"the stop shown at {set[i].Code}, not in {window.EditorArea.Active?.Path}");
                Ui.Run(window, AppActions.Resume);
            }
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");

            (LineBreakpoint, string) Declared(string used, string code)
            {
                window.EditorArea.Activate(opened);
                CodeEditor editor = window.EditorArea.CodeEditor;
                Ui.PlaceAfter(editor, used);
                Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
                Ui.WaitFor(() => window.EditorArea.Active is { IsDecompiled: true }, () => $"{used}'s declaration, not {window.Status}");
                Passenger.App.Workspace.OpenDocument library = window.EditorArea.Active!;
                int line = Enumerable.Range(editor.CaretPosition.Line, library.Text.Snapshot.LineCount - editor.CaretPosition.Line)
                    .First(l => library.Text.Snapshot.GetLineText(l).Contains(code, StringComparison.Ordinal));
                window.Debugger.Breakpoints.Toggle(library.Path, line);
                return (Assert.Single(window.Debugger.Breakpoints.In(library.Path)), code);
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The shared projects, and a program on a library whose code is embedded in its symbols.</summary>
    public sealed class EmbeddedFixtures : Fixtures
    {
        private string? embedded;

        public string EmbeddedFolder => embedded ?? throw new InvalidOperationException("The Embedded fixture was not initialized");

        private protected override IEnumerable<Func<Task>> Further() => [PrepareEmbeddedAsync];

        private async Task PrepareEmbeddedAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("debug-embedded-"));
            string library = PathNames.Canonical(TestFolders.Unowned("debug-shapes-"));
            await TestFolders.PrepareAsync(async () =>
            {
                try
                {
                    const string Project = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>enable</Nullable>\n";
                    TestFolders.Write(library, "Shapes.csproj", Project + "    <EmbedAllSources>true</EmbedAllSources>\n    <PathMap>$(MSBuildProjectDirectory)=/_</PathMap>\n  </PropertyGroup>\n</Project>\n");
                    TestFolders.Write(Path.Combine(library, "Tools"), "Circle.cs",
                        "namespace Shapes;\n\npublic sealed class Circle(double radius)\n{\n    public double Area()\n    {\n        return Units.Squared(radius) * 3;\n    }\n}\n");
                    TestFolders.Write(Path.Combine(library, "Tools"), "Units.cs", "namespace Shapes;\n\npublic static class Units\n{\n    public static double Squared(double value) => value * value;\n}\n");
                    Passenger.Core.ChildResult built = await Passenger.Core.ChildProcesses.RunAsync(Passenger.Core.ChildProcesses.DotnetCommand(
                        ["build", Path.Combine(library, "Shapes.csproj"), "--output", Path.Combine(folder, "lib"), "-nologo"], library), limit: Restore.Limit.Scaled());
                    Assert.True(built.Succeeded, $"The library did not build: {built.Output}{built.Error}");
                }
                finally
                {
                    TestFolders.Delete(library);
                }
                const string ProjectEnd = "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n    <Nullable>enable</Nullable>\n";
                TestFolders.Write(Path.Combine(folder, "Tools"), "Tools.csproj", ProjectEnd + "  </PropertyGroup>\n</Project>\n");
                TestFolders.Write(Path.Combine(folder, "Tools"), "Text.cs", "namespace Tools;\n\npublic static class Text\n{\n    public static string Loud(string text) => text.ToUpperInvariant();\n}\n");
                TestFolders.Write(Path.Combine(folder, "Helpers"), "Helpers.csproj", ProjectEnd + "  </PropertyGroup>\n"
                    + "  <ItemGroup>\n    <ProjectReference Include=\"../Tools/Tools.csproj\" />\n  </ItemGroup>\n</Project>\n");
                TestFolders.Write(Path.Combine(folder, "Viewer"), "Viewer.csproj", ProjectEnd + "    <OutputType>Exe</OutputType>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n"
                    + "  <ItemGroup>\n    <Reference Include=\"Shapes\" HintPath=\"../lib/Shapes.dll\" />\n    <Compile Remove=\"Viewer/**\" />\n  </ItemGroup>\n</Project>\n");
                TestFolders.Write(Path.Combine(folder, "Viewer"), "Program.cs",
                    "Shapes.Circle circle = new(2);\ndouble area = circle.Area();\nConsole.WriteLine(area);\nthrow new InvalidOperationException($\"viewed {area}\");\n");
                TestFolders.Write(Path.Combine(folder, "Viewer", "Viewer"), "Program.cs", "Console.WriteLine(\"another program\");\n");
                TestFolders.Write(folder, "Embedded.slnx", "<Solution>\n  <Project Path=\"Tools/Tools.csproj\" />\n  <Project Path=\"Helpers/Helpers.csproj\" />\n  <Project Path=\"Viewer/Viewer.csproj\" />\n</Solution>\n");
                await Restore.RunAsync(Path.Combine(folder, "Embedded.slnx"));
            }, folder);
            embedded = Track(folder);
        }
    }
}
