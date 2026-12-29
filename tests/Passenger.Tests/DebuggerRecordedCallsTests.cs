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

/// <summary>What a recording keeps of the calls of the program debugged: past its limits, at exceptions caught while
/// threads throw, in lambdas, and of a web API's under thousands of requests. Debugged, and the console's answers
/// timed, so run alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerRecordedCallsTests : DebuggerRig, IClassFixture<DebuggerRecordedCallsTests.ShopFixtures>, IClassFixture<RestoredFolders>
{
    private readonly ShopFixtures shop;

    public DebuggerRecordedCallsTests(ShopFixtures shop, RestoredFolders restored)
        : base(shop, restored) => this.shop = shop;

    /// <summary>A fresh instance of the class on the same fixtures, for a step of its own.</summary>
    private DebuggerRecordedCallsTests Again() => new(shop, Restored);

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
        Write("Properties/launchSettings.json", CallsAlone);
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
        string folder = shop.EfShopFolder;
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

    /// <summary>The shared projects, and an EF Core web API.</summary>
    public sealed class ShopFixtures : Fixtures
    {
        private string? efShop;

        public string EfShopFolder => efShop ?? throw new InvalidOperationException("The EFShop fixture was not initialized");

        private protected override IEnumerable<Func<Task>> Further()
        {
            ShopApp.Feed();
            return [PrepareEfShopAsync];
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
    }
}
