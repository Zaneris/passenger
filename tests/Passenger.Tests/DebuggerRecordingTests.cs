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

/// <summary>What a recording of the program debugged keeps: calls past its limits, caught exceptions under threads that
/// throw, lambdas, a web API's requests, loops' turns, unloaded libraries and values across .NET's versions. Debugged,
/// and the console's answers timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerRecordingTests : DebuggerRig, IClassFixture<DebuggerRecordingTests.RecordedFixtures>, IClassFixture<RestoredFolders>
{
    private readonly RecordedFixtures recorded;

    public DebuggerRecordingTests(RecordedFixtures recorded, RestoredFolders restored)
        : base(recorded, restored) => this.recorded = recorded;

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerRecordingTests Again() => new(recorded, Restored);

    /// <summary>Recorded method limits, caught exceptions while threads throw beside them, top-level and query lambdas, and
    /// an EF Core API recorded through thousands of requests.</summary>
    [AvaloniaFact]
    public async Task Recorded_calls_follow_limits_catches_lambdas_and_an_ef_core_api_under_load()
    {
        await StepApartAsync("a program compiling more methods than a recording follows records those it follows and says how many it left out", Again,
            t => t.A_program_compiling_more_methods_than_a_recording_follows_records_those_it_follows_and_says_how_many_it_left_out());
        await StepApartAsync("a stop asked where an exception is caught comes at its catch while threads throw beside it recorded and not", Again,
            t => t.A_stop_asked_where_an_exception_is_caught_comes_at_its_catch_while_threads_throw_beside_it_recorded_and_not());
        await StepApartAsync("this method at a lambda in top-level statements lists the lambda's own calls", Again,
            t => t.This_method_at_a_lambda_in_top_level_statements_lists_the_lambdas_own_calls());
        await StepApartAsync("a query's lambdas run thousands of times past what a recording keeps leave the calls made before them within reach", Again,
            t => t.A_querys_lambdas_run_thousands_of_times_past_what_a_recording_keeps_leave_the_calls_made_before_them_within_reach());
        await StepApartAsync("an EF Core API recorded through thousands of requests answers each and keeps its calls", Again,
            t => t.An_ef_core_api_recorded_through_thousands_of_requests_answers_each_and_keeps_its_calls());
    }

    /// <summary>A thread .NET's trace reads first, a ref past a buffer's end, unloaded libraries, loops' turns, false type
    /// tables and boxed generic structs across .NET versions, and values read alike in Variables and the Timeline.</summary>
    [AvaloniaFact]
    public async Task Recorded_runs_handle_threads_unloaded_libraries_loops_and_values_across_runtimes()
    {
        await StepApartAsync("a thread started where dotnet's trace of its start reads before its entry runs recorded and unrecorded", Again,
            t => t.A_thread_started_where_dotnets_trace_of_its_start_reads_before_its_entry_runs_recorded_and_unrecorded());
        await StepApartAsync("a ref past a buffer's end and a library loaded where an unloaded one lay record as they run alone", Again,
            t => t.A_ref_past_a_buffers_end_and_a_library_loaded_where_an_unloaded_one_lay_record_as_they_run_alone());
        await StepApartAsync("each turn of loops calling none of the program's own code is a moment and a stop in such a loop says where step back goes", Again,
            t => t.Each_turn_of_loops_calling_none_of_the_programs_own_code_is_a_moment_and_a_stop_in_such_a_loop_says_where_step_back_goes());
        await StepApartAsync("recorded values whose type pointers are no type of the runtime's are not read and a boxed generic struct is on each .NET", Again,
            t => t.Recorded_values_whose_type_pointers_are_no_type_of_the_runtimes_are_not_read_and_a_boxed_generic_struct_is_on_each_net());
        await StepApartAsync("a value reads the same in Variables and the Timeline", Again,
            t => t.A_value_reads_the_same_in_variables_and_the_timeline());
    }

    /// <summary>Stopped in a lambda written in top-level statements at its third call: This Method at the lambda lists its own
    /// three calls, named as its frames name it, never Main's, a record argument as it prints; at a lambda never called it
    /// says so, and All Moments, chosen then, says nothing of it; at the program's statements around them, Main's one call.
    /// Stopped again after them, a getter the serializer read and a lambda LINQ ran stand where Main called the library.</summary>
    private void This_method_at_a_lambda_in_top_level_statements_lists_the_lambdas_own_calls()
    {
        Write("Program.cs", "int total = 0;\nFunc<Plant, int> water = plant =>\n{\n    int minutes = (int)(plant.Litres * 4);\n    if (plant.Name == \"Fern\")\n"
            + "    {\n        Console.WriteLine(minutes);\n    }\n    return minutes;\n};\nFunc<int, int> never = n => n + 1;\n"
            + "foreach (Plant plant in new Plant[] { new(\"Fig\", 1.5), new(\"Ivy\", 3), new(\"Fern\", 6) })\n{\n    total += water(plant);\n}\n"
            + "Plant rose = new(\"Rose\", 2);\nint[] doubled = [.. new[] { 1, 2 }.Select(n => n * 2)];\nstring text = System.Text.Json.JsonSerializer.Serialize(rose);\n"
            + "Console.WriteLine($\"{total} {never} {doubled.Length} {text}\");\nrecord Plant(string Name, double Litres)\n{\n    public int Days => (int)Litres;\n}\n");
        MainWindow window = Open();
        window.Debugger.Breakpoints.Toggle(Program, 6);
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == 7, "the stop in the lambda's third call");
        DebugView view = window.DebugWindow;
        CodeEditor code = window.EditorArea.CodeEditor;
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        code.GoTo(new TextPosition(3, 8));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls().Count == 3 && view.TimelineWords == "3 calls of lambda in top-level statements",
            () => $"This Method at the lambda to list its three calls under its frames' name for it, where it lists "
                + $"{string.Join(", ", Calls().Select(c => c.Moment.Said.Format))} under {view.TimelineWords}");
        Assert.True((string.Join(" ", Calls().Select(c => c.Result)), string.Join(" ", Calls().Select(c => c.Ended)))
            == ("6 12 ", $"{DapCallEnds.Returned} {DapCallEnds.Returned} {DapCallEnds.Running}"),
            $"The lambda's calls returned {string.Join(" ", Calls().Select(c => c.Result))} and ended {string.Join(" ", Calls().Select(c => c.Ended))}, "
            + "where Fig's returned 6, Ivy's 12, and Fern's runs still at the stop");
        // A record argument reads as it prints, a member only its code gives (Days, its getter's) written as not read.
        Assert.Equal(["Plant { Name = Fig, Litres = 1.5, Days = … }", "Plant { Name = Ivy, Litres = 3, Days = … }", "Plant { Name = Fern, Litres = 6, Days = … }"],
            Calls().Select(c => c.Values.Single()));
        // At a lambda never called This Method says so, All Moments listing them says nothing of it, and This Method says it again.
        EmptyState noMoments = ((Panel)view.MomentsList.Parent!).Children.OfType<EmptyState>().Single();
        string none = ToolWindowWords.NoCallsOf(RecordedCalls.Said(RecordedCalls.Lambda)).Shown;
        code.GoTo(new TextPosition(10, 28));
        Ui.WaitFor(() => noMoments.IsEffectivelyVisible && noMoments.Text == none, () => $"This Method at a lambda never called to say {none}, where it says {noMoments.Text}");
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => view.MomentsList.IsEffectivelyVisible && view.MomentsList.ItemCount > 0 && !noMoments.IsVisible,
            () => $"All Moments to list the moments and say nothing of This Method's, where it says {(noMoments.IsVisible ? noMoments.Text : "nothing")} over {view.MomentsList.ItemCount} rows");
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => noMoments.IsEffectivelyVisible && noMoments.Text == none, () => $"This Method chosen again to say {none}, where it says {noMoments.Text}");
        // The program's own statements around the lambda are Main's: its one call, none of the lambda's.
        code.GoTo(new TextPosition(13, 4));
        Ui.WaitFor(() => Calls().Count == 1 && view.TimelineWords == "1 call of Main",
            () => $"This Method at the program's statements to list Main's one call, where it lists {string.Join(", ", Calls().Select(c => c.Moment.Said.Format))} under {view.TimelineWords}");
        // Stopped again once the serializer read the record.
        window.Debugger.Breakpoints.Toggle(Program, 18);
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 19, "the stop after the serializer read the record");
        // Cubicle's short Debug window at 960 by 880, narrow beside Problems, shows a frame and two values, its steps on the tabs' line (#2686).
        Passenger.App.Docking.DockLayout own = window.DockHost.Capture();
        AppSettings before = window.Settings;
        (double, double) size = (window.Width, window.Height);
        try
        {
            window.ApplySettings(window.Settings with { Look = SourcedTheme.BuiltIn("Cubicle") });
            (window.Width, window.Height) = (MainWindow.SmallestWidth, 880);
            Assert.True(window.Perform(AppActions.RestoreDefaultLayout), $"Restore Default Layout did not run: {Ui.Said(window)}");
            window.DockHost.Show(ToolWindowIds.Debug);
            window.DockHost.Move(window.DockHost[ToolWindowIds.Problems], Passenger.App.Docking.ToolAnchor.BottomRight);
            window.DockHost.Show(ToolWindowIds.Problems);
            Ui.Settle();
            Panel tools = (Panel)view.Steps.Parent!;
            ListBox frameList = view.GetVisualDescendants().OfType<TreeList>().Single(list => list.ItemsSource == debug.FrameRows);
            Assert.True(tools.Children.All(c => c.Bounds.Y == 0) && !ShrinkingRow.HasGone(view.Steps.Children[1]) && view.Steps.GoneWhole.Count > 0
                && view.Steps.Lister is { IsEffectivelyVisible: true, Bounds.Width: > 0 }
                && frameList.Bounds.Height >= ListRow.Height && view.VariablesList.Bounds.Height >= DebugView.ValuesLeast * ListRow.Height,
                $"In Cubicle's layout at {window.Bounds.Width} by {window.Bounds.Height} the Debug window's tools stand {(tools.Children.All(c => c.Bounds.Y == 0) ? "on one line" : "on two lines")}, "
                + $"{view.Steps.GoneWhole.Count} of its steps behind More {(view.Steps.Lister?.IsEffectivelyVisible == true ? "shown" : "hidden")}, its frames {frameList.Bounds.Height} high "
                + $"and its values {view.VariablesList.Bounds.Height} high, where the tools keep one line, Step Over shown and the rest behind More, and a frame and "
                + $"{DebugView.ValuesLeast} values stand in sight");
        }
        finally
        {
            window.ApplySettings(before);
            window.DockHost.Apply(own);
            (window.Width, window.Height) = size;
            Ui.Settle();
        }
        // The Evaluate field's words never end before a key: wide, all of them with no tip; narrowest, it names Enter alone, the watch's keys in its tip (#2954).
        TextBox evaluate = view.GetVisualDescendants().OfType<TextBox>().Single(b => ShownWords.Of(b, Avalonia.Automation.AutomationProperties.NameProperty) == ToolWindowWords.EvaluateField);
        Words enter = KeyWords.Of(Key.Enter);
        Words whole = ToolWindowWords.EvaluateOrWatch(enter, ActionTips.Keys(AppActions.AddToWatches)!);
        try
        {
            // As wide as a full HD screen, room for the keys written as words too (Ctrl+Shift+Enter), as Windows and Linux write them.
            window.Width = 1920;
            Ui.Settle();
            Assert.True(evaluate.PlaceholderText == whole.Shown && ToolTip.GetTip(evaluate) is null,
                $"At {window.Bounds.Width} wide the Evaluate field {evaluate.Bounds.Width:0} wide says \"{evaluate.PlaceholderText}\" with the tip \"{ToolTip.GetTip(evaluate)}\", where it says {whole.Shown} and has no tip");
            (window.Width, window.Height) = (MainWindow.SmallestWidth, 700);
            Ui.Settle();
            TextBlock said = evaluate.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Name == "PART_Placeholder");
            Assert.True(!TrimmedTip.IsCutShort(said) && evaluate.PlaceholderText == ToolWindowWords.EvaluateWithKey(enter).Shown
                && ToolTip.GetTip(evaluate) as string == whole.Shown,
                $"At {window.Bounds.Width} by {window.Bounds.Height} the Evaluate field {evaluate.Bounds.Width:0} wide says \"{evaluate.PlaceholderText}\"{(TrimmedTip.IsCutShort(said) ? ", cut short," : string.Empty)} "
                + $"with the tip \"{ToolTip.GetTip(evaluate)}\", where it says {ToolWindowWords.EvaluateWithKey(enter).Shown} whole, the watch's keys in its tip");
        }
        finally
        {
            (window.Width, window.Height) = size;
            Ui.Settle();
        }
        // A getter the serializer read and a lambda LINQ ran stand where Main called the library, or say its line is unknown (#2683).
        bool framesRead = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64;
        foreach ((string returned, int line) in new[] { ("Days returned 2", 18), ("returned 4", 17) })
        {
            Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
            Ui.Settle();
            DapStackFrame? stood = debug.SelectedFrame;
            Assert.True(window.Debugger.MomentShown?.Said.Format.Contains(returned, StringComparison.Ordinal) == true
                && (stood?.Line == line || !framesRead && stood is { Source: null } && stood.Name.EndsWith(DebuggerWords.FrameLineUnrecorded(string.Empty).English, StringComparison.Ordinal)),
                $"Step Back showed {window.Debugger.MomentShown?.Said.Format} in {stood?.Name} at line {stood?.Line}, where {returned} stands at line {line}, the line of the "
                + "program's own code that called the library");
        }
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
    }

    /// <summary>Stopped after a query whose two lambdas ran 15,000 times, three times the moments a recording keeps: Load's one
    /// call, made before it, is still within reach, This Method at Load listing it returned, as the recording shares its room
    /// among the methods it records; and the query's lambda keeps its newest calls, thousands of them.</summary>
    private void A_querys_lambdas_run_thousands_of_times_past_what_a_recording_keeps_leave_the_calls_made_before_them_within_reach()
    {
        Write("Program.cs", "List<int> orders = Load(3000);\nint total = 0;\nfor (int round = 0; round < 3; round++)\n{\n"
            + "    total += orders.Where(order => order % 3 != 0).Select(order => order * 2).Sum();\n}\nConsole.WriteLine(total);\n"
            + "List<int> Load(int count)\n{\n    List<int> loaded = [];\n    for (int i = 0; i < count; i++)\n    {\n        loaded.Add(i);\n    }\n    return loaded;\n}\n");
        MainWindow window = Open();
        window.Debugger.Breakpoints.Toggle(Program, 6);
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 7, "the stop after the query");
        DebugView view = window.DebugWindow;
        CodeEditor code = window.EditorArea.CodeEditor;
        Ui.Click(view.TimelineViews[TimelineShows.Moments]);
        Ui.WaitFor(() => debug.TimelineRead is { Dropped: > 0 },
            () => $"the Timeline to say moments were let go, where it read {debug.TimelineRead?.Dropped} let go of {debug.TimelineRead?.Recorded}: the query's 15,000 calls hold more than the 10,000 kept");
        // Those recorded in all count those let go and those kept, however a batch let them go.
        Assert.True(debug.TimelineRead!.Recorded >= debug.TimelineRead.Dropped + debug.TimelineRead.Total,
            $"The Timeline read {debug.TimelineRead.Recorded} recorded in all, {debug.TimelineRead.Dropped} let go and {debug.TimelineRead.Total} kept, where every moment let go or kept was recorded");
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        code.GoTo(new TextPosition(9, 8));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls() is [{ Ended: DapCallEnds.Returned }] && view.TimelineWords == "1 call of Load",
            () => $"This Method at Load to list its one call, returned, made before the query, where it lists "
                + $"{string.Join(", ", Calls().Select(c => $"{c.Moment.Said.Format} {c.Ended}"))} under {view.TimelineWords}: the query's calls crowded it out");
        code.GoTo(new TextPosition(4, 36));
        Ui.WaitFor(() => debug.CallsRead is { Total: > 1000 } && view.TimelineWords?.EndsWith(" calls of lambda in top-level statements", StringComparison.Ordinal) == true,
            () => $"This Method at the query's first lambda to list its newest thousands of calls, where it read {debug.CallsRead?.Total} under {view.TimelineWords}");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
    }

    /// <summary>A minimal API over EF Core and SQLite asking itself 2,000 times, recorded: a customer's orders through a public
    /// async method awaiting a private one written as an expression, and every 50th a report grouping every paid order loaded
    /// with Include, collections moving its state machine during its run. Every request answers, and in a last asking both
    /// the program stops; This Method there lists the private method's calls, each returned to the public one's await, and the
    /// report's, each returned with its regions.</summary>
    private void An_ef_core_api_recorded_through_thousands_of_requests_answers_each_and_keeps_its_calls()
    {
        string folder = recorded.EfShopFolder;
        string program = Path.Combine(folder, "Program.cs");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(program);
        Ui.Settle();
        window.Debugger.Breakpoints.Toggle(program, 19);
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 20 || window.Debugger.Session?.State == DebugState.Ended,
            "the stop in the request after the program's 2,000", TimeSpan.FromMinutes(4));
        Assert.True(window.Debugger.Session?.State == DebugState.Paused && debug.Console.Document.Snapshot.ToString().Contains("2000 of 2000 answered", StringComparison.Ordinal),
            $"The recorded API did not answer its 2,000 requests and stop in the one after them, so recording ended it or failed its requests. {Debugged(window)}");
        DebugView view = window.DebugWindow;
        CodeEditor code = window.EditorArea.CodeEditor;
        List<DapCall> Calls() => [.. view.CallsList.Items.OfType<CallRow>().Select(r => r.Call).OfType<DapCall>()];
        code.GoTo(new TextPosition(74, 40));
        Ui.Click(view.TimelineViews[TimelineShows.Calls]);
        Ui.WaitFor(() => Calls().Count > 0 && view.TimelineWords?.EndsWith(" of FindCustomerAsync", StringComparison.Ordinal) == true,
            () => $"This Method at FindCustomerAsync, awaited by ForCustomerAsync, to list its calls, where it lists {Calls().Count} under {view.TimelineWords}");
        Assert.True(Calls().All(c => c.Ended == DapCallEnds.Returned && c.Caller?.Name.Contains("ForCustomerAsync", StringComparison.Ordinal) == true && c.Caller.Line == 71),
            $"FindCustomerAsync's calls read {string.Join(", ", Calls().Take(5).Select(c => $"{c.Ended} from {c.Caller?.Name} at {c.Caller?.Line}"))}, where each returned, "
            + "made at ForCustomerAsync's await on line 71");
        code.GoTo(new TextPosition(78, 30));
        Ui.WaitFor(() => Calls().Count > 0 && view.TimelineWords?.EndsWith(" of RegionsAsync", StringComparison.Ordinal) == true,
            () => $"This Method at RegionsAsync to list its calls, where it lists {Calls().Count} under {view.TimelineWords}");
        Assert.True(Calls().All(c => c.Ended == DapCallEnds.Returned && !string.IsNullOrEmpty(c.Result)),
            $"RegionsAsync's calls read {string.Join(", ", Calls().Take(5).Select(c => $"{c.Ended} {c.Result}"))}, where each returned its regions, its state machine read "
            + "where the collections during its run moved it");
        Ui.Run(window, AppActions.Resume);
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Ended, "the program to run to its end");
        window.Close();
    }

    /// <summary>A program compiling more of its methods than a recording follows, as a solution of hundreds of thousands
    /// would (the test's hold has it follow two): the Timeline keeps the calls of those it follows and says how many methods'
    /// calls it left out, where it once left them out unsaid.</summary>
    private void A_program_compiling_more_methods_than_a_recording_follows_records_those_it_follows_and_says_how_many_it_left_out()
    {
        Write("Program.cs", "int total = First() + Second() + Third();\nConsole.WriteLine(total);\nint First() => 1;\nint Second() => 2;\nint Third() => 3;\n");
        string? was = Environment.GetEnvironmentVariable(AdapterEnvironment.RecordedMethodsVariable);
        Environment.SetEnvironmentVariable(AdapterEnvironment.RecordedMethodsVariable, "2");
        MainWindow window = Open();
        try
        {
            window.Debugger.Breakpoints.Toggle(Program, 1);
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 2, "the stop after the three calls");
            DebugView view = window.DebugWindow;
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            Ui.WaitFor(() => view.TimelineWords is { } said && System.Text.RegularExpressions.Regex.IsMatch(said, @" Calls of [1-9]\d* methods? weren't recorded: a recording follows at most 2 methods\.$")
                && debug.Moments.Any(m => m.Kind == DapMomentKinds.Call),
                () => $"the Timeline to say how many methods' calls went unrecorded past the two it follows, where it says {view.TimelineWords}");
            string[] calls = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call).Select(m => m.Said.Format)];
            Assert.True(calls.Length > 0 && !calls.Any(call => call.StartsWith("Third(", StringComparison.Ordinal)),
                $"The Timeline lists the calls {string.Join(", ", calls)}, where it keeps those of the methods compiled first and none of Third, compiled past the two it follows");
            Ui.Run(window, AppActions.Resume);
            WaitDebugging(window, () => !window.Debugger.IsDebugging, "the program to run to its end");
        }
        finally
        {
            Environment.SetEnvironmentVariable(AdapterEnvironment.RecordedMethodsVariable, was);
            window.Close();
        }
    }

    /// <summary>An exception breakpoint asked to stop where the user's code catches its type stops once at each it catches,
    /// where it was thrown, while the program's threads throw and catch beside it: one on a thread-pool thread, one past an
    /// await, not where the await throws it again. Debugged unrecorded, then recorded under the test's hold, which gives every
    /// catch as the runtime gives some under load (in no frame, the thread's exception held by no object), each stop still
    /// says where it is caught, and the exception and $exception give its type and say why they show no more.</summary>
    private void A_stop_asked_where_an_exception_is_caught_comes_at_its_catch_while_threads_throw_beside_it_recorded_and_not()
    {
        Write("Program.cs", "Task load = Task.Run(() => Parallel.For(0, 32, i =>\n{\n    for (int round = 0; round < 25; round++)\n    {\n"
            + "        try { Work.Busy(i + round); } catch (ArgumentException) { Interlocked.Increment(ref Work.Caught); }\n    }\n}));\n"
            + "Task asked = Task.Run(() => { try { Work.Asked(\"on a pool thread\"); } catch (InvalidOperationException) { Interlocked.Increment(ref Work.Caught); } });\n"
            + "await Task.WhenAll(load, asked);\ntry { await Later(); } catch (InvalidOperationException) { Work.Caught++; }\n"
            + "Console.WriteLine($\"caught {Work.Caught}\");\nasync Task Later() { await Task.Yield(); Work.Asked(\"past an await\"); }\n"
            + "static class Work\n{\n    public static int Caught;\n    public static void Busy(int i) { if (i % 2 == 0) throw new ArgumentException($\"busy {i}\"); }\n"
            + "    public static void Asked(string why) => throw new InvalidOperationException(why);\n}\n");
        string? was = Environment.GetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable);
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        ExceptionBreakpoint asked = window.Debugger.Breakpoints.AddException("System.InvalidOperationException");
        window.Debugger.Breakpoints.SetScenarios(asked, ExceptionScenarios.Thrown | ExceptionScenarios.HandledInUserCode);
        string unread = DebuggerWords.ExceptionUnreadable.English;
        try
        {
            foreach (bool recorded in (bool[])[false, true])
            {
                Environment.SetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable, recorded ? "1" : was);
                window.ApplySettings(window.Settings with { RecordCalls = recorded });
                string run = recorded ? "recorded, every catch given in no frame" : "unrecorded";
                StartDebugging(window);
                WaitDebugging(window, () => Thrown(editor) is not null || window.Debugger.Session?.State == DebugState.Ended, $"the stop where the pool thread catches, {run}");
                Assert.True(Thrown(editor) is (16, "InvalidOperationException (thrown, caught in lambda in top-level statements)")
                    && window.Debugger.Stop?.Exception == $"InvalidOperationException: {(recorded ? unread : "on a pool thread")}",
                    $"The first stop, {run}, was {Thrown(editor)?.ToString() ?? "none"} saying {window.Debugger.Stop?.Exception}, {Debugged(window)}, where the pool thread's catch takes what Asked threw at line 17");
                // Started with recording off in Settings, Step Back greys saying so (#2687).
                Assert.True(recorded || window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown == Refusals.StartedUnrecorded.Shown,
                    $"Step Back, {run} with recording off in Settings, greys saying {window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown ?? "nothing"}, where it says Settings had recording off");
                if (recorded)
                {
                    Ui.WaitFor(() => Row(window, DapRows.Exception) is not null, "$exception's row at the stop");
                    Assert.True(Row(window, DapRows.Exception) is { Value: var said, Type: "System.InvalidOperationException" } && said == unread,
                        $"$exception showed {Row(window, DapRows.Exception)?.Value} of {Row(window, DapRows.Exception)?.Type}, where it gives the type its event read and says why it shows no value");
                }
                Ui.Run(window, AppActions.Resume);
                WaitDebugging(window, () => Caught(window, recorded ? unread : "past an await") || window.Debugger.Session?.State == DebugState.Ended,
                    $"the stop where Asked threw what the program catches past Later's await, {run}");
                Assert.True(Thrown(editor) is (16, _) && Caught(window, recorded ? unread : "past an await"),
                    $"The second stop, {run}, was {Thrown(editor)?.ToString() ?? "none"} saying {window.Debugger.Stop?.Exception}, where Asked threw at line 17 what the program's catch "
                    + "takes past Later's await at line 10, not where the await throws it again");
                Ui.Run(window, AppActions.Resume);
                WaitDebugging(window, () => !window.Debugger.IsDebugging, $"the program to run to its end, {run}");
                string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
                Assert.True(console.Contains("caught 402", StringComparison.Ordinal) && !console.Contains("could not handle", StringComparison.Ordinal),
                    $"The program, {run}, did not run to its end catching every exception, its console says:\n{console}");
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(AdapterEnvironment.UnplaceCatchesVariable, was);
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
            window.Close();
        }
    }

    /// <summary>EdgeThread on .NET 10 makes the entry each thread starts through first in a fresh page of its precodes, the
    /// page before it uncommitted, then starts a thread, the bytes before whose entry .NET's trace of its start reads under a
    /// debugger. Run alone it says Passenger's startup hook made the entry before Main; debugged recording with Hot Reload off
    /// (the hook recording alone gives) and unrecorded with Hot Reload on (Hot Reload's own), it finds the entry made before,
    /// its thread runs and the program ends as it would run alone.</summary>
    private void A_thread_started_where_dotnets_trace_of_its_start_reads_before_its_entry_runs_recorded_and_unrecorded()
    {
        MainWindow window = Ui.OpenFolder(recorded.EdgeThreadFolder, languageServer: false);
        try
        {
            Ui.Launched(window, window.Builds.RunAsync(hotReload: false), "the program's run, with no hook", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the program run alone to end");
            string alone = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(alone.Contains("entry 0x", StringComparison.Ordinal) && alone.Contains(", first in a fresh reservation", StringComparison.Ordinal)
                && System.Text.RegularExpressions.Regex.IsMatch(alone, @"the new thread ran\r?\ndone"),
                $"Run alone, the program did not make the entry each thread starts through first in a fresh reservation, so debugged without Passenger's hook it would not end at its thread's start and the runs below hold nothing; it says:\n{alone}");
            foreach ((bool recorded, bool hotReload) in new[] { (true, false), (false, true) })
            {
                window.ApplySettings(window.Settings with { RecordCalls = recorded, HotReloadWhileDebugging = hotReload });
                StartDebugging(window);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, $"the program debugged {(recorded ? "recording" : "unrecorded")} to end");
                string said = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
                string debugged = recorded ? "recording with Hot Reload off" : "unrecorded with Hot Reload on";
                Assert.True(System.Text.RegularExpressions.Regex.IsMatch(said, @"the new thread ran\r?\ndone"),
                    $"Debugged {debugged}, the program did not run its thread to its end, so .NET's trace of the thread's start ended it; its console says:\n{said}");
                Assert.True(said.Contains(", made before", StringComparison.Ordinal),
                    $"Debugged {debugged}, the program made the entry each thread starts through itself, so Passenger's hook did not make it before Main; its console says:\n{said}");
            }
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls, HotReloadWhileDebugging = new AppSettings().HotReloadWhileDebugging });
            window.Close();
        }
    }

    /// <summary>RecordedEdges catches what recursions throw, one deeper than a thread's calls are followed, gives a method a
    /// ref past a buffer's end, another a struct as an object, calls Go of two libraries in turn, each in a collectible load
    /// context unloaded before the next, given its argument as an object, then a method an object of a type unloaded after.
    /// Debugged recording it runs as it does alone: each catch and the calls after it stand inside the catcher, the deep
    /// calls none shown but counted, the ref unread, each Go's calls their own values, boxes and the object as given.</summary>
    private void A_ref_past_a_buffers_end_and_a_library_loaded_where_an_unloaded_one_lay_record_as_they_run_alone()
    {
        string folder = recorded.RecordedEdgesFolder;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.Launched(window, window.Builds.RunAsync(hotReload: false), "the program's run alone", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.Runner.Ended.IsCompleted, "the program run alone to end");
            string alone = window.BottomPanel.Run.Document.Snapshot.ToString();
            Assert.True(alone.Contains("round 3 unloaded", StringComparison.Ordinal) && alone.Contains("done", StringComparison.Ordinal)
                && (!OperatingSystem.IsMacOS() || alone.Contains("a library loaded where another lay", StringComparison.Ordinal)),
                $"Run alone, the program did not unload each library and end, or on macOS never loaded one where another lay, so the run below holds nothing; it says:\n{alone}");
            string program = Path.Combine(PathNames.Canonical(folder), "Program.cs");
            int last = Debugging.Helpers.Debuggees.Line("RecordedEdges", "Console.WriteLine(\"done\");");
            window.OpenFile(program);
            window.Debugger.Breakpoints.Toggle(program, last - 1);
            window.ApplySettings(window.Settings with { RecordCalls = true });
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebugView view = window.DebugWindow;
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == last,
                "the stop at the program's last line, recording");
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            Ui.WaitFor(() => debug.Moments.Count(m => m.Said.Format.Contains("Go(", StringComparison.Ordinal)) >= 4,
                () => $"the Timeline to list each library's calls of Go, where it lists {string.Join(", ", debug.Moments.Select(m => m.Said.Format))}");
            string[] gone = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call && m.Said.Format.Contains("Go(", StringComparison.Ordinal)).Select(m => m.Said.Format)];
            Assert.True(gone is ["Go(\"text\")", "Go(123456789)", "Go(\"text\")", "Go(123456789)"],
                $"Each library's Go was recorded as {string.Join(", ", gone)}, where Words' took \"text\" and Numbers' 123456789 in turn: a library read by the plan of one unloaded where it lay");
            int peeked = debug.Moments.First(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("Peek(", StringComparison.Ordinal)).Depth;
            int[] after = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("After(", StringComparison.Ordinal)).Select(m => m.Depth)];
            Assert.True(after.Length == 4 && after.All(depth => depth == peeked + 1),
                $"After's calls stand {string.Join(", ", after)} deep, where Thrown, called beside Peek, called them {peeked + 1} deep once it caught what a recursion "
                + "520 and then 3 calls deep threw: the catcher's call closed as if unwound, or a thread's depth left where an unwind past the calls it follows found it");
            int[] caught = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Caught).Select(m => m.Depth)];
            Assert.True(caught.Length == 2 && caught.All(depth => depth == peeked + 1),
                $"The catches stand {string.Join(", ", caught)} deep, where Thrown's catch took each, inside Thrown's call {peeked + 1} deep as After's calls are: "
                + "a catch kept under the calls its exception passed through, which the unwind had yet to close");
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith("Peek(", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Peek(", StringComparison.Ordinal) == true && Row(window, "at") is not null, "Peek's call shown as a past stop");
            Assert.True(Value(window, "at") == DebuggerWords.RecordedUnreadable.Shown,
                $"Peek's ref reads {Value(window, "at")}, where it referred to memory just past a buffer's end that could not be read");
            // A value given as an object reads as Variables reads it: a boxed long its number, a boxed struct its members.
            string[] loaded = [.. debug.Moments.Where(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("Loaded(", StringComparison.Ordinal)).Select(m => m.Said.Format)];
            Assert.True(loaded.Count(said => said.Contains(", 123456789, ", StringComparison.Ordinal)) == 2,
                $"Loaded's calls read {string.Join(" | ", loaded)}, where Numbers' two were given the long 123456789 boxed: a box's value read from its type's pointer");
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.Contains(", 123456789, ", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Loaded(", StringComparison.Ordinal) == true && Row(window, "argument") is not null, "Loaded's call given a long shown as a past stop");
            Assert.True((Value(window, "argument"), Row(window, "argument")!.Type, Row(window, "argument")!.Reference) == ("123456789", "long", 0),
                $"Loaded's boxed argument reads {Value(window, "argument")} as {Row(window, "argument")!.Type}, where Variables reads a boxed long as its number, a long with no members");
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith("Told(", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Told(", StringComparison.Ordinal) == true && Row(window, "value") is not null, "Told's call shown as a past stop");
            VariableNode spot = Row(window, "value")!;
            Ui.Await(debug.Tree.Expand(spot), "the boxed struct's members to open");
            string members = string.Join(", ", debug.Tree.Rows.Where(r => r.Parent == spot).Select(r => $"{r.Name} = {r.Value}"));
            Assert.True((spot.Value, spot.Type, members) == ("{Spot}", "Spot", "X = 3, Y = -4"),
                $"Told's boxed struct reads {spot.Value} as {spot.Type} with {members}, where it was given a Spot of X 3 and Y -4");
            // An object of a type its collectible assembly took with it as it unloaded reads as it was given, read as it unloaded.
            Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith("Took(", StringComparison.Ordinal) == true)));
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith("Took(", StringComparison.Ordinal) == true && Row(window, "shape") is not null, "Took's call shown as a past stop");
            VariableNode shape = Row(window, "shape")!;
            Ui.Await(debug.Tree.Expand(shape), "the unloaded type's object's members to open");
            string sides = string.Join(", ", debug.Tree.Rows.Where(r => r.Parent == shape).Select(r => $"{r.Name} = {r.Value}"));
            Assert.True((shape.Value, shape.Type, sides) == ("{Shape}", "Shape", "Sides = 4"),
                $"Took's object, whose type unloaded with its assembly before the stop, reads {shape.Value} as {shape.Type} with {sides}, where it was given a Shape of 4 sides");
            // Of Down's 525 calls, those past how deep a thread's are followed are none listed, all counted: together, all 525.
            int down = Debugging.Helpers.Debuggees.Line("RecordedEdges", "static int Down(int n)");
            window.EditorArea.CodeEditor.GoTo(new TextPosition(down - 1, 14));
            Ui.Click(view.TimelineViews[TimelineShows.Calls]);
            view.MomentsFilter = "Down";
            Ui.WaitFor(() => debug.CallsRead is { Method.Name: "Down", First: 0 } read && read.Calls.Count == read.Total && read.Total > 0,
                () => $"This Method at Down to read all its calls for the filter, where it read {debug.CallsRead?.Calls.Count} of {debug.CallsRead?.Total} of {debug.CallsRead?.Method?.Name}");
            DapCall[] downs = [.. debug.CallsRead!.Calls];
            TimelineResponse timeline = debug.TimelineRead!;
            bool nested = downs.Zip(downs.Skip(1)).All(pair => pair.Second.Moment.Depth == pair.First.Moment.Depth + 1 || pair.Second.Moment.Depth == downs[0].Moment.Depth);
            Assert.True(downs.Length + timeline.LeftOutDeep == 525 && timeline.LeftOutDeep > 0 && nested && downs.All(call => call.Ended == DapCallEnds.Threw),
                $"The Timeline lists {downs.Length} calls of Down, at depths {string.Join(" ", downs.Select(call => call.Moment.Depth))}, ended "
                + $"{string.Join(" ", downs.Select(call => call.Ended).Distinct())}, and says {timeline.LeftOutDeep} left out deeper than {timeline.DeepestFollowed}, where "
                + "the program made 525, each inside the one before in its recursion and thrown out of: a call past those a thread's are followed to shown at a depth it "
                + "never had, with no end, and counted as left out too");
            string leftOut = $" {timeline.LeftOutDeep} calls weren't recorded: a recording follows a thread's calls {timeline.DeepestFollowed} deep.";
            Assert.True(debug.TimelineSaid?.English.EndsWith(leftOut, StringComparison.Ordinal) == true,
                $"The Timeline says \"{debug.TimelineSaid?.English}\", where it ends saying how many calls weren't recorded and how deep a recording follows a thread's calls");
            view.MomentsFilter = string.Empty;
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program debugged recording to end");
            string said = debug.Console.Document.Snapshot.ToString();
            Assert.True(said.Contains("round 3 unloaded", StringComparison.Ordinal) && said.Contains("made True", StringComparison.Ordinal) && said.Contains("done", StringComparison.Ordinal),
                $"Debugged recording, the program did not run to its end as it does alone; its console says:\n{said}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
            window.Close();
        }
    }

    /// <summary>Loops calling none of the program's own code: one reading lines typed into the Debug console, one sleeping, one
    /// at a game's pace (240 turns of 4 ms) beside one spinning, then one calling nothing for long, stopped in: a line over the
    /// values says where Step Back goes, which goes turn by turn through each sleep and line read, Step Into a turn going on to
    /// the next. In a method as long under way, nothing over the values while its start is in sight, a line once it is not;
    /// Step Back's tip says where it goes at each.</summary>
    private void Each_turn_of_loops_calling_none_of_the_programs_own_code_is_a_moment_and_a_stop_in_such_a_loop_says_where_step_back_goes()
    {
        Write("Program.cs", "SetUp();\nint total = 0;\nwhile (Console.ReadLine() is { } line && line != \"quit\")\n{\n    total += line.Length;\n}\n"
            + "for (int turn = 1; turn <= 3; turn++)\n{\n    Thread.Sleep(turn);\n}\nlong paced = Paced(true), spun = Paced(false);\n"
            + "for (long until = Environment.TickCount64 + 1500, spin = 0; spin < 3; )\n{\n    while (Environment.TickCount64 < until) { }\n    total += (int)spin++;\n}\n"
            + "Console.WriteLine($\"total {Waits(total)} {paced} {spun}\");\n"
            + "static void SetUp() => Console.WriteLine(\"set up\");\n"
            + "static long Paced(bool sleeps)\n{\n    long before = GC.GetAllocatedBytesForCurrentThread();\n    for (int frame = 0; frame < 240; frame++)\n    {\n"
            + "        if (sleeps) { Thread.Sleep(4); } else { Thread.SpinWait(400); }\n    }\n    return GC.GetAllocatedBytesForCurrentThread() - before;\n}\n"
            + "static int Waits(int held)\n{\n    long until = Environment.TickCount64 + 1500;\n    while (Environment.TickCount64 < until) { }\n    held++;\n"
            + string.Concat(Enumerable.Repeat("    // far below\n", 120)) + "    return held;\n}\n");
        int near = LineIn(Program, "    held++;"), far = LineIn(Program, "    return held;");
        MainWindow window = Open();
        try
        {
            window.Debugger.Breakpoints.Toggle(Program, 14);
            Assert.True(window.Settings.RecordCalls, "This window's settings record no calls, so the program debugged records nothing");
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            Passenger.App.ToolWindows.OutputView console = debug.Console;
            Ui.WaitFor(() => console.Document.Snapshot.ToString().Contains("set up", StringComparison.Ordinal), "the program to set up and wait for a line");
            foreach (string typed in new[] { "add 5", "sub 2", "quit" })
            {
                Ui.TypeToDebugged(window, typed);
            }
            WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 15, "the stop in the loop calling nothing",
                TimeSpan.FromMinutes(2));
            DebugView view = window.DebugWindow;
            DebugSession session = window.Debugger.Session!;
            // Over the values, before a step: nothing of the person's recorded in this loop since it began, and where Step Back goes.
            Ui.WaitFor(() => view.QuietWords is not null, () => $"the banner over the stop's values to say where Step Back goes, where it says nothing and the Timeline {view.TimelineWords}");
            TimelineResponse whole = Ui.Await(window.Debugger.TimelineAsync(session), "the stop's whole timeline");
            DapMoment spun = whole.Moments.Last(m => m.Kind == DapMomentKinds.Call && m.Said.Format == "Paced(false)");
            Words before = Durations.Words(whole.Moments.Last(m => m.Said.Format.StartsWith("Paced() returned", StringComparison.Ordinal)).Before(whole.Stopped!.Value));
            Assert.Equal(DebuggingWords.QuietLoop(action: ActionTitles.StepBack, before: before, moment: spun.Said.Said).Shown, view.QuietWords);
            OneLineWholeInItsTip();
            StepBackSays(DebuggingWords.StepBackToMoment(moment: spun.Said.Said, before: before));
            string[] said = [.. whole.Moments.Select(m => m.Said.Format)];
            Assert.True(said.Count(s => s == "Thread.Sleep(4)") == 240 && whole.Moments.Where(m => m.Said.Format == "Thread.Sleep(4)").All(m => m.Depth == 2)
                && !said.Any(s => s.Contains("TextReader.ReadLine", StringComparison.Ordinal) || s.StartsWith("Thread.Sleep(0", StringComparison.Ordinal)),
                $"The timeline holds {said.Count(s => s == "Thread.Sleep(4)")} of the paced loop's 240 sleeps among {string.Join(" | ", said.Distinct())}, where each is a "
                + "moment inside Paced's call and Console's own reading of the lines no moment of its own");
            Assert.True(Value(window, "paced") is { } paced && paced == Value(window, "spun"),
                $"The paced loop allocated {Value(window, "paced")} bytes on its thread and the spinning one {Value(window, "spun")}, where the recorder allocates nothing in a loop's turns");

            // Step Back goes turn by turn, each at the line calling it, a line read beside the call that returned it.
            Stepped("Paced() returned", 11, "the spinning loop's call, its line before this loop");
            Stepped("Paced() returned", 11, "the paced loop's call");
            Assert.Null(view.QuietWords);
            foreach (int turn in new[] { 3, 2, 1 })
            {
                Stepped($"Thread.Sleep({turn})", 9, $"the sleeping loop's turn {turn}");
            }
            foreach (string read in new[] { "quit", "sub 2", "add 5" })
            {
                Stepped($"Console.ReadLine() returned \"{read}\"", 3, $"the line \"{read}\" read");
            }
            Stepped("SetUp()", 1, "Main's line calling SetUp");
            // Into a turn goes on to the next turn at its line, never into the library's own code.
            Assert.True(window.Perform(AppActions.StepForward), $"Step Forward did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.EndsWith("\"add 5\"", StringComparison.Ordinal) == true, "Step Forward back to the first line read");
            Stepped("Console.ReadLine() returned \"sub 2\"", 3, "the next line read, Step Into a turn going on", AppActions.StepInto);
            window.Debugger.Breakpoints.Toggle(Program, 14);

            // As long under way as the loop was, a method whose start stands above the stop says it in the tip alone.
            Words started = StoppedInWaits(near);
            StepBackSays(DebuggingWords.StepBackToStart(started));
            Assert.True(view.QuietWords is null, $"Stopped three lines under its method's start the banner over the values says {view.QuietWords}, where the start is in sight");
            started = StoppedInWaits(far);
            StepBackSays(DebuggingWords.StepBackToStart(started));
            Ui.WaitFor(() => view.QuietWords == DebuggingWords.QuietCall(action: ActionTitles.StepBack, before: started).Shown,
                () => $"the banner to say Step Back goes to the method's start, far above the stop and long before it, where it says {view.QuietWords ?? "nothing"}");
            OneLineWholeInItsTip();
            // The caller's frame chosen has a last step of its own; back at the stop's, its start, then the line that called it.
            Ui.Click(FrameOf(1));
            Ui.WaitFor(() => view.QuietWords is null && debug.SelectedFrame?.Id == debug.Frames[1].Id, "the caller's frame chosen, its values under no words of the stop's own");
            Assert.Contains(spun.Said.Said.Shown, Tip(), StringComparison.Ordinal);
            Ui.Click(FrameOf(0));
            Ui.WaitFor(() => view.QuietWords is not null, "the stop's own frame chosen again, the banner back over its values");
            Stepped("Waits(13)", LineIn(Program, "static int Waits(int held)") + 2, "the method's start");
            StepBackSays(DebuggingWords.StepBackToCaller);
            window.Debugger.Breakpoints.Toggle(Program, far);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to end");
            Assert.Contains("total 14 ", console.Document.Snapshot.ToString(), StringComparison.Ordinal);

            // Runs on to the line (from zero) of Waits, its breakpoint alone, and how long before that stop Waits began.
            Words StoppedInWaits(int line)
            {
                window.Debugger.Breakpoints.Toggle(Program, line);
                Ui.Run(window, AppActions.Resume);
                WaitDebugging(window, () => session.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == line + 1 && debug.StepBackGoes is not null,
                    $"the stop at line {line + 1}", TimeSpan.FromMinutes(2));
                TimelineResponse read = Ui.Await(window.Debugger.TimelineAsync(session), "the stop's whole timeline");
                if (line == near)
                {
                    window.Debugger.Breakpoints.Toggle(Program, line);
                }
                return Durations.Words(read.Moments.Last(m => m.Said.Format == "Waits(13)").Before(read.Stopped!.Value));
            }

            Control FrameOf(int at) => view.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext is FrameRow { Frame: { } of } && of.Id == debug.Frames[at].Id);

            string Tip() => ToolTip.GetTip(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.StepBack)) as string ?? string.Empty;

            void StepBackSays(Words goes) => Ui.WaitFor(() => Tip().Contains(goes.Shown, StringComparison.Ordinal), () => $"Step Back's tip to say \"{goes.Shown}\", where it says {Tip()}");

            void OneLineWholeInItsTip()
            {
                TextBlock words = view.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsEffectivelyVisible && t.Text == view.QuietWords);
                Assert.True(words.TextLayout.TextLines.Count == 1 && Equals(ToolTip.GetTip(words), view.QuietWords),
                    $"The banner over the values takes {words.TextLayout.TextLines.Count} lines with the tip {ToolTip.GetTip(words)}, where it takes one, whole in its tip");
            }
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
            window.Close();
        }

        void Stepped(string said, int line, string what, string action = AppActions.StepBack)
        {
            (int?, int?) before = (window.Debugger.MomentShown?.Index, window.BottomPanel.Debug.SelectedFrame?.Line);
            Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown is { } now && (now.Index, window.BottomPanel.Debug.SelectedFrame?.Line) != before,
                () => $"{action} to show {what}, where it {Ui.Said(window)}");
            Assert.True(window.Debugger.MomentShown!.Said.Format.StartsWith(said, StringComparison.Ordinal) && window.BottomPanel.Debug.SelectedFrame?.Line == line,
                $"{action} showed {window.Debugger.MomentShown.Said.Format} at line {window.BottomPanel.Debug.SelectedFrame?.Line}, where it shows {what}, {said} at line {line}");
        }
    }

    /// <summary>On each .NET this machine builds for of 9, 10 and 11, whose method tables lie apart, a recorded program gives
    /// a type parameter a pointer to memory whose first word points at zeros, as a native pointer may, and a method an
    /// "object" whose type pointer names 24 bytes of no type, which the debugger once handed the runtime as tables and died
    /// there: the session goes on, the pointer read as its number, the object said not read; a struct of a generic instantiation
    /// given as an object, whose table names its canonical one, and a dictionary keyed by strings read by their members.</summary>
    private void Recorded_values_whose_type_pointers_are_no_type_of_the_runtimes_are_not_read_and_a_boxed_generic_struct_is_on_each_net()
    {
        string[] frameworks = [.. new[] { "net9.0", TestProjects.Framework, "net11.0" }.Where(RecordedFixtures.IsFrameworkBuilt)];
        Assert.True(frameworks.Contains(TestProjects.Framework), $"This machine builds none of {TestProjects.Framework}'s programs, which every run has");
        foreach (string framework in frameworks)
        {
            string folder = recorded.TablesFolders[framework];
            string program = Path.Combine(PathNames.Canonical(folder), "Program.cs");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                window.OpenFile(program);
                window.Debugger.Breakpoints.Toggle(program, 13);
                window.ApplySettings(window.Settings with { RecordCalls = true });
                StartDebugging(window);
                DebugModel debug = window.BottomPanel.Debug;
                DebugView view = window.DebugWindow;
                WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 14,
                    $"the stop before done on {framework}, recording");
                Ui.Click(view.TimelineViews[TimelineShows.Moments]);
                Ui.WaitFor(() => debug.Moments.Any(m => m.Said.Format.StartsWith("Told(", StringComparison.Ordinal)),
                    () => $"the Timeline on {framework} to list Told's call, where it lists {string.Join(", ", debug.Moments.Select(m => m.Said.Format))}");
                string[] echoed = [.. debug.Moments.Where(m => m.Said.Format.StartsWith("Echo", StringComparison.Ordinal)).Select(m => m.Said.Format)];
                Assert.True(echoed.Length == 2 && System.Text.RegularExpressions.Regex.IsMatch(echoed[0], @"^Echo\(\d+\)$") && echoed[1].StartsWith("Echo() returned ", StringComparison.Ordinal),
                    $"Echo's call and return on {framework} read {string.Join(" | ", echoed)}, where a pointer given as T reads as its number");
                ShownCall(window, view, "Held(", framework);
                Assert.True(Value(window, "value") == DebuggerWords.RecordedTypeUnknown.Shown,
                    $"Held's object on {framework} reads {Value(window, "value")}, where its type pointer names no type of the runtime's");
                ShownCall(window, view, "Told(", framework);
                VariableNode box = Row(window, "value")!;
                Ui.Await(debug.Tree.Expand(box), "the boxed generic struct's members to open");
                string members = string.Join(", ", debug.Tree.Rows.Where(r => r.Parent == box).Select(r => $"{r.Name} = {r.Value}"));
                Assert.True((box.Value, box.Type, members.EndsWith("Count = 2", StringComparison.Ordinal)) == ("{Box<string>}", "Box<string>", true),
                    $"Told's boxed Box<string> on {framework} reads {box.Value} as {box.Type} with {members}, where it was given Count 2");
                ShownCall(window, view, "Stocked(", framework);
                VariableNode stock = Row(window, "value")!;
                Ui.Await(debug.Tree.Expand(stock), "the recorded dictionary's members to open");
                Assert.True(stock.Value != DebuggerWords.RecordedTypeUnknown.Shown && debug.Tree.Rows.Any(r => r.Parent == stock),
                    $"Stocked's dictionary on {framework} reads {stock.Value} with no members, where a dictionary keyed by strings once ended the debugger on .NET 9");
                Ui.Run(window, AppActions.Resume);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, $"the program on {framework} to run to its end");
                Assert.Contains("done", debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
            }
            finally
            {
                window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
                window.Close();
            }
        }
    }

    /// <summary>Shows the recorded call whose words begin <paramref name="said"/> as a past stop, as the Timeline's row chosen does.</summary>
    private static void ShownCall(MainWindow window, DebugView view, string said, string framework)
    {
        Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith(said, StringComparison.Ordinal) == true)));
        Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith(said, StringComparison.Ordinal) == true && Row(window, "value") is not null,
            $"{said}…)'s call on {framework} shown as a past stop");
    }

    /// <summary>A recorded program in a comma culture calls Show, Also and Wide with values of every kind (records, enums and
    /// their flags, structs, tuples, boxed values, arrays, an object with nothing else to show, twenty of them): stopped in
    /// each, each argument, its type, whether it opens, and its members or elements (an enum's opening to nothing) read in
    /// Variables as in the Timeline's call, Wide's last four said not kept, its words as Variables shows them; numbers in the
    /// program's culture, a tuple's type, {Catalog} (Shop.Catalog its tip) and a frame's parameters as C# writes them.</summary>
    private void A_value_reads_the_same_in_variables_and_the_timeline()
    {
        Write("Program.cs", "System.Globalization.CultureInfo.CurrentCulture = new(\"de-DE\");\n"
            + "Show(11, new Order(7, Hue.Red | Hue.Blue, 2.5m, 'A', null, true, 3, 0.25), true, 'A', Hue.Red | Hue.Blue, DayOfWeek.Friday, 1.50m, \"a\\tb\\\"c\");\n"
            + "Also(new Outer(new Inner(3, -4), 5), (Hue)9, null, new Point(1, 2), (2, \"x\"), new Box<int>(4), 1.5, Hue.Green, [Hue.Blue, (Hue)3], new[,] { { 1, 2 }, { 3, 4 } }, new Shop.Catalog());\n"
            + "Wide(1, \"two\", [new Point(3, -4), new Point(5, 6)], [new Inner(7, 8)], (9, \"ten\"), 11.5m, 12.25, Hue.Green, true, 'N', 15L, 16, 17, 18, 19, 20, 21, 22, 23, 24);\n"
            + "Console.WriteLine(\"done\");\n"
            + "static void Show(int? count, Order order, object flag, object letter, Hue hue, DayOfWeek day, decimal price, string text)\n{\n    Console.WriteLine(count);\n}\n"
            + "static void Also(Outer outer, Hue odd, int? none, Point point, (int, string) pair, Box<int> box, object half, object boxedHue, Hue[] hues, int[,] grid, Shop.Catalog catalog)\n{\n    Console.WriteLine(odd);\n}\n"
            + "static void Wide(int one, string two, Point[] points, Inner[] inners, (int, string) pair, decimal price, double weight, Hue hue, bool flag, char letter, long big, "
            + "int? maybe, int m13, int m14, int m15, int m16, int m17, int m18, int m19, int m20)\n{\n    Console.WriteLine(one);\n}\n"
            + "[Flags] enum Hue { Red = 1, Green = 2, Blue = 4 }\nrecord Order(int Id, Hue Hue, decimal Price, char Grade, int? Rank, bool Paid, object Tag, double Weight);\n"
            + "record struct Point(int X, int Y);\nstruct Inner(int x, int y) { public int X = x; public int Y = y; }\n"
            + "struct Outer(Inner inner, int z) { public Inner In = inner; public int Z = z; }\nstruct Box<T>(T item) { public T Item = item; }\n"
            + "namespace Shop { class Catalog { public int Count = 2; } }\n");
        // The most values a recorded call keeps, its first.
        const int Kept = 16;
        string[] wide = ["one", "two", "points", "inners", "pair", "price", "weight", "hue", "flag", "letter", "big", "maybe", "m13", "m14", "m15", "m16", "m17", "m18", "m19", "m20"];
        (string Method, int Line, string[] Names)[] calls =
        [
            ("Show", 8, ["count", "order", "flag", "letter", "hue", "day", "price", "text"]),
            ("Also", 12, ["outer", "odd", "none", "point", "pair", "box", "half", "boxedHue", "hues", "grid", "catalog"]),
            ("Wide", 16, wide),
        ];
        MainWindow window = Open();
        try
        {
            foreach ((string _, int line, string[] _) in calls)
            {
                window.Debugger.Breakpoints.Toggle(Program, line - 1);
            }
            window.ApplySettings(window.Settings with { RecordCalls = true });
            StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebugView view = window.DebugWindow;
            List<(List<string> Read, string Words)> live = [];
            foreach ((string method, int line, string[] names) in calls)
            {
                if (live.Count > 0)
                {
                    Ui.Run(window, AppActions.Resume);
                }
                WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == line && names.All(name => Row(window, name) is not null),
                    $"the stop in {method} with its arguments, recording");
                // A call past the values a recording keeps reads its first, then says it has more.
                string[] said = [.. names.Take(Kept).Select(name => TextCuts.To(Value(window, name)!, 40)), .. names.Length > Kept ? ["…"] : (string[])[]];
                live.Add((Read(names, "live"), $"{method}({string.Join(", ", said)})"));
            }
            Assert.True(debug.Frames[0].Name.EndsWith("!Wide(int one, string two, Point[] points, Inner[] inners, (int, string) pair, decimal price, double weight, Hue hue, bool flag, "
                + "char letter, long big, int? maybe, int m13, int m14, int m15, int m16, int m17, int m18, int m19, int m20) in top-level statements", StringComparison.Ordinal),
                $"Wide's frame reads {debug.Frames[0].Name}, where its parameters' types read as C# writes them");
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            foreach (((string method, int _, string[] names), (List<string> shown, string words)) in calls.Zip(live))
            {
                Ui.WaitFor(() => debug.Moments.Any(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith($"{method}(", StringComparison.Ordinal)),
                    () => $"the Timeline to list {method}'s call, where it lists {string.Join(", ", debug.Moments.Select(m => m.Said.Format))}");
                Ui.Click(Ui.Row(view.MomentsList, view.MomentsList.Items.OfType<TimelineRow>().First(row => row.Moment?.Said.Format.StartsWith($"{method}(", StringComparison.Ordinal) == true)));
                Ui.WaitFor(() => window.Debugger.MomentShown?.Said.Format.StartsWith($"{method}(", StringComparison.Ordinal) == true && names.All(name => Row(window, name) is not null),
                    () => $"{method}'s call shown as a past stop with its arguments, where it shows {window.Debugger.MomentShown?.Said.Format ?? "no moment"} with "
                        + string.Join(", ", debug.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value}")));
                List<string> recorded = Read(names, "recorded");
                // A value past those a call keeps is said not kept, as its parameter's type.
                List<string> expected = [.. shown.Select(line => wide[Kept..].FirstOrDefault(name => method == "Wide" && line.StartsWith($"{name} = ", StringComparison.Ordinal)) is { } left
                    ? $"{left} = {DebuggerWords.RecordedNotCopied.English} as int" : line)];
                string[] differing = [.. expected.Zip(recorded).Where(pair => pair.First != pair.Second).Select(pair => $"{pair.First}, where the Timeline reads {pair.Second}")];
                Assert.True(differing.Length == 0 && shown.Count == recorded.Count,
                    $"{method}'s arguments read otherwise in Variables and in the Timeline's call: {string.Join("; ", differing)}"
                    + (shown.Count == recorded.Count ? string.Empty : $"; Variables lists {string.Join(", ", shown)} where the Timeline lists {string.Join(", ", recorded)}"));
                string said = window.Debugger.MomentShown!.Said.Format;
                Assert.True(said == words, $"{method}'s call reads {said} in the Timeline, where its values read {words} in Variables");
            }
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program debugged recording to end");
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
            window.Close();
        }

        // Each argument as its row reads, a struct's members below it, a struct among them opened too.
        List<string> Read(string[] names, string where)
        {
            List<string> read = [];
            foreach (string name in names)
            {
                VariableNode row = Row(window, name)!;
                read.Add($"{name} = {row.Value} as {row.Type}{Opens(row)}");
                if (name is "outer" or "point" or "box" or "hues" or "points" or "inners" or "grid")
                {
                    Opened(row, name, where, read);
                }
                // A tuple's type, a record's numbers in the program's culture, an object's type alone, as a person reads them.
                Assert.True(name != "pair" || row.TypeLabel == "{(int, string)} ", $"A tuple's type reads {row.TypeLabel} where it reads {where}, where C# writes (int, string)");
                Assert.True(name != "catalog" || (row.TypeLabel, row.Shown, row.Lines) == ("", "{Catalog}", "Shop.Catalog"),
                    $"An object with nothing else to show reads {row.TypeLabel}{row.Shown} (its tip {row.Lines}) where it reads {where}, where C# writes {{Catalog}}, its full name Shop.Catalog its tip's");
                Assert.True(name != "order" || row.Value.Contains("Price = 2,5, ", StringComparison.Ordinal) && row.Value.Contains("Weight = 0,25 }", StringComparison.Ordinal),
                    $"The record reads {row.Value} where it reads {where}, where the program writes its numbers in its comma culture, Price = 2,5 and Weight = 0,25");
            }
            return read;
        }

        void Opened(VariableNode row, string path, string where, List<string> read)
        {
            Ui.Await(window.BottomPanel.Debug.Tree.Expand(row), $"{path}'s members to open where it reads {where}");
            foreach (VariableNode member in window.BottomPanel.Debug.Tree.Rows.Where(r => r.Parent == row).ToList())
            {
                read.Add($"{path}.{member.Name} = {member.Value} as {member.Type}{Opens(member)}");
                // A struct held in a struct, a struct array's first element, and each row of a two-dimensional array.
                if (member.Reference != 0 && (member.Name == "In" || member.Name == "[0]" && path is "points" or "inners" || path == "grid"))
                {
                    Opened(member, $"{path}.{member.Name}", where, read);
                }
            }
        }

        // Whether a row opens, as a person sees by its chevron.
        static string Opens(VariableNode row) => row.Reference != 0 ? ", opening" : string.Empty;
    }

    /// <summary>The shared projects, and those only a recording is tried on: an EF Core web API, a thread's start, refs and
    /// libraries at their edges, and false type tables on each .NET here.</summary>
    public sealed class RecordedFixtures : Fixtures
    {
        private readonly Dictionary<string, string> tables = new(StringComparer.Ordinal);
        private string? efShop;
        private string? edgeThread;
        private string? recordedEdges;

        public string EfShopFolder => efShop ?? throw new InvalidOperationException("The EFShop fixture was not initialized");

        public string EdgeThreadFolder => edgeThread ?? throw new InvalidOperationException("The EdgeThread fixture was not initialized");

        public string RecordedEdgesFolder => recordedEdges ?? throw new InvalidOperationException("The RecordedEdges fixture was not initialized");

        public IReadOnlyDictionary<string, string> TablesFolders => tables;

        private protected override IEnumerable<Func<Task>> Further()
        {
            ShopApp.Feed();
            string[] frameworks = [.. new[] { "net9.0", TestProjects.Framework, "net11.0" }.Where(IsFrameworkBuilt)];
            return [PrepareEfShopAsync, PrepareEdgeThreadAsync, PrepareRecordedEdgesAsync, .. frameworks.Select(framework => (Func<Task>)(() => PrepareTablesAsync(framework)))];
        }

        private async Task PrepareEfShopAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("efshop-"));
            await TestFolders.PrepareAsync(() =>
            {
                AvaloniaApp.UseFeed(folder);
                TestFolders.Write(folder, "Shop.csproj", TestProjects.Web("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>")
                    .With($"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"{ShopApp.Version}\" />\n  </ItemGroup>\n"));
                TestFolders.Write(folder, "Program.cs", EfShopProgram);
                return Restore.RunAsync(Path.Combine(folder, "Shop.csproj"));
            }, folder);
            efShop = Track(folder);
        }

        private async Task PrepareEdgeThreadAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("edge-"));
            await TestFolders.PrepareAsync(() =>
            {
                Debugging.Helpers.Debuggees.CopyTo("EdgeThread", folder);
                return Restore.RunAsync(folder);
            }, folder);
            edgeThread = Track(folder);
        }

        private async Task PrepareRecordedEdgesAsync()
        {
            string folder = PathNames.Canonical(TestFolders.Unowned("edges-"));
            await TestFolders.PrepareAsync(() =>
            {
                Debugging.Helpers.Debuggees.CopyTo("RecordedEdges", folder, "Words/RecordedWords.csproj", "Words/Words.cs", "Numbers/RecordedNumbers.csproj", "Numbers/Numbers.cs");
                return Restore.RunAsync(folder);
            }, folder);
            recordedEdges = Track(folder);
        }

        private async Task PrepareTablesAsync(string framework)
        {
            string folder = PathNames.Canonical(TestFolders.Unowned($"tables-{framework}-"));
            await TestFolders.PrepareAsync(() =>
            {
                TestFolders.Write(folder, "Tables.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>", "<AllowUnsafeBlocks>true</AllowUnsafeBlocks>").Replace(TestProjects.Framework, framework, StringComparison.Ordinal));
                TestFolders.Write(folder, "Program.cs", TablesProgram);
                return Restore.RunAsync(folder);
            }, folder);
            Track(folder);
            lock (tables)
            {
                tables[framework] = folder;
            }
        }

        internal static bool IsFrameworkBuilt(string framework) => new[] { Path.Combine("shared", "Microsoft.NETCore.App"), Path.Combine("packs", "Microsoft.NETCore.App.Ref") }
            .All(folder => Directory.Exists(Path.Combine(Dotnet.Root(), folder))
                && Directory.EnumerateDirectories(Path.Combine(Dotnet.Root(), folder)).Any(version => Path.GetFileName(version).StartsWith(framework[3..^1], StringComparison.Ordinal)));

        private const string EfShopProgram = """
            using Microsoft.EntityFrameworkCore;

            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            string database = Path.Combine(AppContext.BaseDirectory, "shop.db");
            builder.Services.AddDbContext<ShopContext>(options => options.UseSqlite($"Data Source={database}"));
            builder.Services.AddScoped<OrderService>();
            WebApplication app = builder.Build();
            using (IServiceScope scope = app.Services.CreateScope())
            {
                Seed.Fill(scope.ServiceProvider.GetRequiredService<ShopContext>());
            }
            app.MapGet("/customers/{id:int}/orders", async (int id, OrderService orders) => await orders.ForCustomerAsync(id));
            app.MapGet("/reports/regions", async (OrderService orders) => await orders.RegionsAsync());
            app.MapGet("/last", async (OrderService orders) =>
            {
                List<OrderDto> found = await orders.ForCustomerAsync(7);
                List<RegionTotal> regions = await orders.RegionsAsync();
                return $"{found.Count} orders and {regions.Count} regions";
            });
            await app.StartAsync();
            using HttpClient client = new() { BaseAddress = new Uri(app.Urls.First()) };
            int answered = 0;
            for (int i = 0; i < 2000; i++)
            {
                using HttpResponseMessage response = await client.GetAsync(i % 50 == 49 ? "/reports/regions" : $"/customers/{i % 200 + 1}/orders");
                answered += response.IsSuccessStatusCode ? 1 : 0;
            }
            Console.WriteLine($"{answered} of 2000 answered");
            Console.WriteLine(await client.GetStringAsync("/last"));
            await app.StopAsync();

            sealed class Customer
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
                public string Region { get; set; } = "";
            }

            sealed class Order
            {
                public int Id { get; set; }
                public int CustomerId { get; set; }
                public Customer Customer { get; set; } = null!;
                public bool Paid { get; set; }
                public List<OrderLine> Lines { get; set; } = [];
            }

            sealed class OrderLine
            {
                public int Id { get; set; }
                public int Quantity { get; set; }
                public double Price { get; set; }
            }

            sealed record OrderDto(int Id, double Total);

            sealed record RegionTotal(string Region, double Total, int Orders);

            sealed class ShopContext(DbContextOptions<ShopContext> options) : DbContext(options)
            {
                public DbSet<Customer> Customers => Set<Customer>();
                public DbSet<Order> Orders => Set<Order>();
            }

            sealed class OrderService(ShopContext db)
            {
                public async Task<List<OrderDto>> ForCustomerAsync(int id)
                {
                    Customer customer = await FindCustomerAsync(id);
                    return await db.Orders.Where(order => order.CustomerId == customer.Id).Select(order => new OrderDto(order.Id, order.Lines.Sum(line => line.Quantity * line.Price))).ToListAsync();
                }

                private async Task<Customer> FindCustomerAsync(int id) => await db.Customers.SingleAsync(customer => customer.Id == id);

                public async Task<List<RegionTotal>> RegionsAsync()
                {
                    List<Order> paid = await db.Orders.AsNoTracking().Include(order => order.Customer).Include(order => order.Lines).Where(order => order.Paid).ToListAsync();
                    return [.. paid.GroupBy(order => order.Customer.Region).Select(region => new RegionTotal(region.Key, region.Sum(order => order.Lines.Sum(line => line.Quantity * line.Price)), region.Count()))];
                }
            }

            static class Seed
            {
                public static void Fill(ShopContext db)
                {
                    db.Database.EnsureDeleted();
                    db.Database.EnsureCreated();
                    string[] regions = ["North", "South", "East", "West", "Central"];
                    List<Customer> customers = [.. Enumerable.Range(1, 200).Select(i => new Customer { Name = $"Customer {i}", Region = regions[i % regions.Length] })];
                    db.Customers.AddRange(customers);
                    for (int i = 0; i < 3000; i++)
                    {
                        Order order = new() { Customer = customers[i * 37 % customers.Count], Paid = i % 2 == 0 };
                        for (int line = 0; line < 1 + i % 5; line++)
                        {
                            order.Lines.Add(new OrderLine { Quantity = 1 + (i + line) % 4, Price = 2.5 + (i * 7 + line) % 40 });
                        }
                        db.Orders.Add(order);
                    }
                    db.SaveChanges();
                }
            }

            """;

        private const string TablesProgram = "using System.Runtime.CompilerServices;\nusing System.Runtime.InteropServices;\n\nunsafe\n{\n"
            + "    nint* block = (nint*)NativeMemory.AllocZeroed(128);\n    block[0] = (nint)(block + 2);\n    block[8] = (nint)(block + 10);\n"
            + "    ((uint*)(block + 10))[1] = 24;\n    nint fake = (nint)(block + 8);\n"
            + "    Console.WriteLine($\"echoed {Echo((nint)block) == (nint)block} held {Held(Unsafe.As<nint, object>(ref fake))}\");\n}\n"
            + "Console.WriteLine($\"told {Told(new Box<string> { Item = \"x\", Count = 2 })} {Stocked(new Dictionary<string, int> { [\"tea\"] = 2 })}\");\nConsole.WriteLine(\"done\");\n\n"
            + "static T Echo<T>(T value) => value;\nstatic int Held(object value) => 1;\nstatic string Told(object value) => value.GetType().Name;\nstatic int Stocked(Dictionary<string, int> value) => value.Count;\n\n"
            + "struct Box<T>\n{\n    public T Item;\n    public int Count;\n}\n";
    }
}
