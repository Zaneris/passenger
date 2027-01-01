using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Several programs debugged at once from one window, as a person does it: two programs that share a source file,
/// each debugged with Alt+F5 in a tab of its own in the Debug window, a breakpoint in the shared file stopping each, the
/// keys acting on the tab chosen while the other stays as it was, and Stop and Stop All ending one or every one. Only the
/// windows whose tests apply an edit through Hot Reload, which the server works out, take up the class's warm C# language
/// server. Debugged, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class DebugSessionsTests : IClassFixture<DebugSessionsTests.Pair>
{
    private readonly Pair pair;

    public DebugSessionsTests(Pair pair)
    {
        this.pair = pair;
        pair.Reset();
    }

    /// <summary>The shared file, as its breakpoint names it.</summary>
    private string Counter => Path.Combine(PathNames.Canonical(pair.Folder), "Shared", "Counter.cs");

    /// <summary>Two programs debugged at once each stop in the file they share and Step, Stop and Stop All act on the
    /// tab chosen; a stop the person set going brings the window forward and an agent's never does; additional
    /// launches of one name keep their own tabs and output, and cancelling one cannot stop its sibling; a session
    /// whose program is elsewhere never ends a process here; a failed start ends the output it followed.</summary>
    [AvaloniaFact]
    public void Programs_debugged_side_by_side_each_keep_their_own_tab_output_and_process()
    {
        MainWindow window = pair.Open(Counter, languageServer: false, seen: true);
        try
        {
            Flow.Step("two programs debugged at once each stop in the file they share and step stop and stop all act on the tab chosen",
                () => Two_programs_debugged_at_once_each_stop_in_the_file_they_share_and_step_stop_and_stop_all_act_on_the_tab_chosen(window));
            ResetWindow(window);
            Flow.Step("the toolbar shows what a press comes to before a program is debugged while it is and once it has ended",
                () => The_toolbar_shows_what_a_press_comes_to_before_a_program_is_debugged_while_it_is_and_once_it_has_ended(window));
            ResetWindow(window);
            window.OpenFile(Counter);
            Ui.Settle();
            Flow.Step("a stop the person set going brings the window forward and an agent's never does",
                () => A_stop_the_person_set_going_brings_the_window_forward_and_an_agents_never_does(window));
            ResetWindow(window);
            Flow.Step("the person's Continue gives the front back to the window a stop took it from, and nothing else does",
                () => The_persons_continue_gives_the_front_back_to_the_window_a_stop_took_it_from_and_nothing_else_does(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        string empty = TestFolders.Create("sessions-empty-");
        MainWindow looping = Ui.OpenFolder(empty, languageServer: false, autosaves: false);
        try
        {
            Flow.Step("additional launches with the same name keep separate native tabs and capture output from the start",
                () => Additional_launches_with_the_same_name_keep_separate_native_tabs_and_capture_output_from_the_start(looping));
            ResetWindow(looping);
            Flow.Step("cancelling an additional start during its adapter's start cannot stop its same-name sibling",
                () => Canceling_an_additional_start_before_or_during_adapter_start_cannot_stop_its_same_name_sibling(looping, true));
            ResetWindow(looping);
            Flow.Step("a session whose program is elsewhere never ends a process here by its program's id",
                () => A_session_whose_program_is_elsewhere_never_ends_a_process_here_by_its_programs_id(looping));
            ResetWindow(looping);
            Flow.Step("a failed start ends the output it followed and a place that stopped is said as the program's end",
                () => A_failed_start_ends_the_output_it_followed_and_a_place_that_stopped_is_said_as_the_programs_end(looping));
            ResetWindow(looping);
            Flow.Step("two processes of one program attached to are debugged side by side their tabs told apart",
                () => Two_processes_of_one_program_attached_to_are_debugged_side_by_side_their_tabs_told_apart(looping));
        }
        finally
        {
            looping.Close();
            OpenWindows.CloseAll();
            TestFolders.Delete(empty);
        }
    }

    /// <summary>An attach to a program started held for it has Hot Reload and runs an edit made while paused; a program
    /// resumed with an edit takes it and goes on while another program's stop takes the window; leaving a program Hot
    /// Reload changed asks first and stops it rather than leave it frozen; and a rude edit restarts its own program.</summary>
    [AvaloniaFact]
    public void Hot_Reload_reaches_each_debugged_program_and_never_leaves_one_frozen()
    {
        MainWindow window = pair.Open(Counter, seen: true);
        try
        {
            Flow.Step("an attach to a program started held for it has hot reload and runs an edit made while paused",
                () => An_attach_to_a_program_started_held_for_it_has_hot_reload_and_runs_an_edit_made_while_paused(window));
            ResetWindow(window);
            Flow.Step("a program resumed with an edit takes it and goes on while another program's stop takes the window",
                () => A_program_resumed_with_an_edit_takes_it_and_goes_on_while_another_programs_stop_takes_the_window(window));
            ResetWindow(window);
            Flow.Step("no button on the toolbar stands elsewhere from before a program is debugged until it has ended",
                () => No_button_on_the_toolbar_stands_elsewhere_from_before_a_program_is_debugged_until_it_has_ended(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
        Flow.StepApart<DebugSessionsTests>("leaving a program Hot Reload changed asks first and stops it rather than leave it frozen", () => new DebugSessionsTests(pair), t =>
        {
            t.Leaving_a_program_Hot_Reload_changed_asks_first_and_stops_it_rather_than_leave_it_frozen();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<DebugSessionsTests>("a window a failed test left asking about such a program is closed after it, the program and its debugger ended", () => new DebugSessionsTests(pair),
            t => t.A_window_a_failed_test_left_asking_about_such_a_program_is_closed_after_it_the_program_and_its_debugger_ended());
        Flow.StepApart<DebugSessionsTests>("a rude edit restarts its own program though another program's stop takes the window as it is applied", () => new DebugSessionsTests(pair), t =>
        {
            t.A_rude_edit_restarts_its_own_program_though_another_programs_stop_takes_the_window_as_it_is_applied();
            OpenWindows.CloseAll();
        });
    }

    private void Two_programs_debugged_at_once_each_stop_in_the_file_they_share_and_step_stop_and_stop_all_act_on_the_tab_chosen(MainWindow window)
    {
        AppSettings before = window.Settings;
        try
        {
            window.ApplySettings(window.Settings with { SoundCues = SoundCuesPlayed.Always });
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(Pair.Next, 8));
            Ui.Run(window, AppActions.ToggleBreakpoint);

            DebugSession first = Debug(window, "First");
            Assert.Equal(DebugState.Paused, first.State);
            Stopped(window, 1, "the first program's stop at its breakpoint");
            DebugSession second = Debug(window, "Second");
            Stopped(window, 2, "the second program's stop at its breakpoint");
            Assert.Equal(DebugState.Paused, first.State);
            Assert.Same(second, window.Debugger.Session);
            Assert.Equal(["First", "Second"], window.Debugger.Tabs.Select(t => t.Name));
            Assert.Equal(["First", "Second"], Tabs(window).Select(t => t.Name));
            Assert.True(Tabs(window).Single(t => t.Name == "Second").Chosen, "The Debug window's tab of the program that stopped last is not the one chosen");
            TabsSay(window, ["paused", "paused"]);
            Ui.WaitFor(() => window.BottomPanel.Debug.Frames.Count > 0 && window.BottomPanel.Debug.Frames[0].Line == Pair.Next + 1, "the second program's frames");
            // Said once the stop's frames and values are read, which take their own round trips.
            Ui.WaitFor(() => window.Status?.Contains("2 programs debugged, First and Second paused", StringComparison.Ordinal) == true,
                $"the status bar to say both programs are paused, not \"{window.Status}\"");
            Assert.Contains(new LineMark(Pair.Next, LineMarkKind.BreakpointBound), editor.LineMarks);
            Assert.NotSame(window.Debugger.Tabs[0].Console, window.Debugger.Tabs[1].Console);
            Assert.Same(window.Debugger.Tabs[1].Console, window.BottomPanel.Debug.Console);

            int firstThread = first.StoppedThread!.Value;
            Ui.Run(window, AppActions.StepOver);
            Ui.WaitFor(() => second.State == DebugState.Paused && window.Debugger.Stop?.Top?.Line == Pair.Next + 2, "the second program's step");
            Stopped(window, 3, "the second program's step's end");
            Assert.Equal(DebugState.Paused, first.State);
            Assert.Equal(firstThread, first.StoppedThread);
            Assert.Same(second, window.Debugger.Session);
            Assert.Equal("next: {int} 1", Hover(window, editor, "return next", 8));

            Ui.Click(Tabs(window).Single(t => t.Name == "First").Button);
            Assert.Same(first, window.Debugger.Session);
            Ui.WaitFor(() => window.BottomPanel.Debug.Frames.Count > 0 && window.BottomPanel.Debug.Frames[0].Line == Pair.Next + 1, "the first program's frames");
            Ui.WaitFor(() => Value(window, "value") == "0", "the first program's values at its stop");
            Assert.True(window.Assist.HoverText is null, $"The card read at the second program's stop stayed as the first's tab was chosen: {window.Assist.HoverText}");
            Assert.Equal("next: {int} 0", Hover(window, editor, "return next", 9));
            Assert.Same(window.Debugger.Tabs[0].Console, window.BottomPanel.Debug.Console);
            Assert.Contains(new LineMark(Pair.Next, LineMarkKind.ExecutionPoint), editor.LineMarks);

            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => first.State == DebugState.Ended, "the first program to end");
            Ui.WaitFor(() => window.Debugger.Session == second, "the window to show the program still debugged");
            Assert.Equal(DebugState.Paused, second.State);
            Assert.True(window.Debugger.IsDebugging, "Stop ended every program, where it ends the one chosen");
            Assert.True(window.Debugger.Tabs[0].HasEnded && Tabs(window).Single(t => t.Name == "First").Greyed, "The ended program's tab was not kept greyed");
            TabsSay(window, ["ended", "paused"]);

            DebugSession again = Debug(window, "First");
            Assert.Equal(["First", "Second"], window.Debugger.Tabs.Select(t => t.Name));
            Assert.Same(again, window.Debugger.Tabs[0].Session);
            Assert.False(Tabs(window).Single(t => t.Name == "First").Greyed, "The tab of the program debugged again stayed greyed");

            Stopped(window, 4, "the first program's stop at its breakpoint again");
            TabsSay(window, ["paused", "paused"]);
            Assert.True(window.Perform(AppActions.StopAll), $"Stop All could not run: {Ui.Said(window)}");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "every program to end");
            Stopped(window, 4, "every program ended");
            Assert.Equal(DebugState.Ended, again.State);
            Assert.Equal(DebugState.Ended, second.State);
            Assert.All(Tabs(window), t => Assert.True(t.Greyed, $"{t.Name}'s tab was not greyed as its program ended"));
            TabsSay(window, ["ended", "ended"]);
            Assert.DoesNotContain(editor.LineMarks, m => m.Kind == LineMarkKind.ExecutionPoint);

            Ui.Click(Tabs(window).Single(t => t.Name == "Second").Close);
            Assert.Equal(["First"], window.Debugger.Tabs.Select(t => t.Name));
            Ui.Click(Tabs(window).Single().Close);
            Assert.Empty(window.Debugger.Tabs);
            Assert.Null(window.Debugger.Session);
        }
        finally
        {
            window.ApplySettings(before);
        }
    }

    /// <summary>Holds the window to having played the debugger's stop cue <paramref name="count"/> times, once a stop.</summary>
    private static void Stopped(MainWindow window, int count, string at)
    {
        Ui.Settle();
        int played = window.CuesPlayed.Count(c => c == SoundCue.DebuggerStopped);
        Assert.True(played == count, $"At {at} the debugger's stop cue had played {played} times, not once each stop, {count}");
    }

    /// <summary>A stop the person's own resume or start comes to brings the window in front of the program they went to;
    /// one an agent's resume comes to leaves the window where it is, asking nothing; and with When the debugger stops set to
    /// Ask for attention, a stop asks for the person until the window is active, without bringing it forward.</summary>
    private static void A_stop_the_person_set_going_brings_the_window_forward_and_an_agents_never_does(MainWindow window)
    {
        AppSettings before = window.Settings;
        try
        {
            window.EditorArea.CodeEditor.GoTo(new TextPosition(Pair.Next, 8));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            DebugSession first = Debug(window, "First");

            Ui.Leave(window);
            Assert.True(window.Perform(AppActions.Resume), $"Resume could not run: {Ui.Said(window)}");
            Ui.WaitFor(() => first is { State: DebugState.Paused, Stops: 2 }, $"the person's resume to stop at the breakpoint again (it is {first.State})");
            Assert.True(window.IsActive, "The stop the person's resume came to left the window behind the program they went to");

            Ui.Leave(window);
            Assert.Null(window.Actions.RunForAgent(AppActions.Resume)?.English);
            Ui.WaitFor(() => first is { State: DebugState.Paused, Stops: 3 }, $"the agent's resume to stop at the breakpoint again (it is {first.State})");
            Assert.True(!window.IsActive && !window.AsksAttention,
                $"The stop an agent's resume came to {(window.IsActive ? "brought the window forward" : "asked for the person")}, taking them from what they were in");

            window.ApplySettings(window.Settings with { WhenDebuggerStops = DebuggerStop.AskForAttention });
            DebugSession second = Debug(window, "Second");
            Assert.True(!window.IsActive && window.AsksAttention,
                $"With Ask for attention, the stop {(window.IsActive ? "brought the window forward" : "asked nothing of the person")}");
            window.Activate();
            Ui.Settle();
            Assert.False(window.AsksAttention, "The window still asks for the person once they came to it");

            Assert.True(window.Perform(AppActions.StopAll), $"Stop All could not run: {Ui.Said(window)}");
            Ui.WaitFor(() => first.State == DebugState.Ended && second.State == DebugState.Ended, "every program to end");
        }
        finally
        {
            window.ApplySettings(before);
        }
    }

    /// <summary>A program with a window of its own, in front as it stops: a step and an agent's resume leave the front where
    /// it is, the person's resume gives it back to that window once the program has run a moment; a stop that came over a
    /// window of another program, and one after which the person went to another program, give nothing back, also where the
    /// system kept Passenger behind at the stop.</summary>
    private static void The_persons_continue_gives_the_front_back_to_the_window_a_stop_took_it_from_and_nothing_else_does(MainWindow window)
    {
        string source = PathNames.Canonical(Debugging.Helpers.Debuggees.Source("LoopingConsoleApp", "Program.cs"));
        int turning = Debugging.Helpers.Debuggees.Line("LoopingConsoleApp", "turns++;") - 1;
        FrontWindow? inFront = null;
        window.InFront = _ => inFront;
        try
        {
            DebugLaunch started = Ui.Await(window.Debugger.StartAdditionalAsync(LoopingPlan("Front")), "a program with a window of its own");
            DebugSession session = started.Tab.Session!;
            Others first = new(started.ProcessId);
            inFront = first;
            int stops = 0;
            Stop("its first stop");
            // Passenger is in front from here on, as the system says.
            inFront = null;
            Ui.Run(window, AppActions.StepOver);
            Ui.WaitFor(() => session is { State: DebugState.Paused } && session.Stops == stops + 1, "the step to stop");
            stops++;
            RunsOn(byAgent: true);
            Assert.True(first.Given == 0, "A step or an agent's resume gave the front away, which is the person's alone to give");

            Stop("the stop after the agent's resume");
            RunsOn(byAgent: false);
            Assert.True(first.Given == 1, $"The person's resume gave the front back {first.Given} times to the window the first stop took it from");

            // Another program's, the test's own here: the person read their mail as the stop came.
            Others mail = new(Environment.ProcessId);
            inFront = mail;
            Stop("the stop with a program in front that is none of the run's");
            RunsOn(byAgent: false);
            Assert.True((first.Given, mail.Given) == (1, 0), "The person's resume threw a window that is none of the program's in front of the code");

            Others second = new(started.ProcessId);
            inFront = second;
            Stop("the stop with another window in front");
            Ui.Leave(window);
            window.Activate();
            RunsOn(byAgent: false);
            Assert.True((first.Given, second.Given) == (1, 0), "Once the person had been in another program, their resume moved a window in front of Passenger");

            // A system that keeps Passenger behind at a stop: the person reads their mail, then comes to the code by themselves.
            Others behind = new(started.ProcessId);
            inFront = behind;
            Stop("the stop at which Passenger stays behind");
            inFront = mail;
            Ui.Hold(TimeSpan.FromSeconds(2), "the person's time in their mail");
            inFront = null;
            RunsOn(byAgent: false);
            Assert.True((behind.Given, mail.Given) == (0, 0), "Once the person had been in another program while Passenger stayed behind, their resume moved a window in front of it");

            Others last = new(started.ProcessId);
            inFront = behind;
            Stop("the stop at which Passenger stays behind and the person goes to the program's other window");
            inFront = last;
            Ui.Hold(TimeSpan.FromSeconds(2), "the person's time in the program's other window");
            inFront = null;
            RunsOn(byAgent: false);
            Assert.True((behind.Given, last.Given) == (0, 1), $"The front went back {behind.Given} times to the window the stop found and {last.Given} times to the one the person was in last");

            void Stop(string which)
            {
                window.Debugger.Breakpoints.Toggle(source, turning);
                Ui.WaitFor(() => session.State == DebugState.Paused && session.Stops > stops, which);
                stops = session.Stops;
            }

            void RunsOn(bool byAgent)
            {
                window.Debugger.Breakpoints.RemoveAllInCode();
                Assert.True(byAgent ? window.Actions.RunForAgent(AppActions.Resume) is null : window.Perform(AppActions.Resume), $"Resume could not run: {Ui.Said(window)}");
                Ui.WaitFor(() => session.State == DebugState.Running, "the program to run on");
                Ui.Hold(TimeSpan.FromSeconds(1), "the moment a program runs on before the front is given back, in which it may not be");
            }
        }
        finally
        {
            window.InFront = FrontWindow.Theirs;
        }
    }

    /// <summary>Another program's window, counting how often it was given the front.</summary>
    private sealed class Others(int process) : FrontWindow
    {
        public override int Process => process;

        public int Given { get; private set; }

        public override void GiveBack() => Given++;
    }

    private static void Additional_launches_with_the_same_name_keep_separate_native_tabs_and_capture_output_from_the_start(MainWindow window)
    {
        Passenger.App.Run.LaunchPlan plan = LoopingPlan("Same name");
        ConcurrentQueue<string> earlyOutput = new();
        DebugTab? configured = null;
        DebugLaunch first = Ui.Await(window.Debugger.StartAdditionalAsync(plan, configure: tab =>
        {
            configured = tab;
            Assert.Null(tab.Session);
            tab.ProgramOutput += (_, output) => earlyOutput.Enqueue(output.Output);
        }), "the first additional program");
        Assert.Same(configured, first.Tab);
        Ui.WaitFor(() => string.Concat(earlyOutput).Contains("looping", StringComparison.Ordinal), "the output subscribed before launch");

        DebugLaunch second = Ui.Await(window.Debugger.StartAdditionalAsync(plan), "another program with the same name");
        Assert.Equal(["Same name", "Same name"], window.Debugger.Tabs.Select(tab => tab.Name));
        Assert.NotSame(first.Tab, second.Tab);
        Assert.NotSame(first.Tab.Session, second.Tab.Session);
        Assert.NotSame(first.Tab.Console, second.Tab.Console);
        Assert.NotEqual(first.ProcessId, second.ProcessId);
        Assert.True(first.Tab.IsLive && second.Tab.IsLive);
        Assert.True(Processes.IsRunning(first.ProcessId) && Processes.IsRunning(second.ProcessId));
        Assert.Same(second.Tab, window.Debugger.Chosen);

        Ui.Await(window.Debugger.ChooseAsync(first.Tab), "choosing the first same-name program");
        Assert.Same(first.Tab.Console, window.BottomPanel.Debug.Console);
        Ui.Await(window.Debugger.StopAsync(second.Tab), "stopping only the second same-name program");
        Ui.WaitFor(() => !second.Tab.IsLive && !Processes.IsRunning(second.ProcessId), "the second program's exit");
        Assert.True(first.Tab.IsLive && Processes.IsRunning(first.ProcessId));
        Assert.Same(first.Tab, window.Debugger.Chosen);
    }

    private static void Canceling_an_additional_start_before_or_during_adapter_start_cannot_stop_its_same_name_sibling(MainWindow window, bool duringAdapterStart)
    {
        using CancellationTokenSource cancel = new();
        Passenger.App.Run.LaunchPlan plan = LoopingPlan("Sibling");
        DebugLaunch sibling = Ui.Await(window.Debugger.StartAdditionalAsync(plan), "the sibling to keep running");
        DebugTab? canceled = null;
        DebugSession? startingSession = null;
        Task<DebugLaunch> starting = window.Debugger.StartAdditionalAsync(plan, cancel.Token, tab =>
        {
            canceled = tab;
            if (duringAdapterStart)
            {
                tab.StateChanged += (_, _) =>
                {
                    if (tab.Session is { State: DebugState.Starting } session)
                    {
                        startingSession = session;
                        cancel.Cancel();
                    }
                };
            }
            else
            {
                cancel.Cancel();
            }
        });
        Assert.ThrowsAny<OperationCanceledException>(() => Ui.Await(starting, "the canceled additional launch's cleanup"));
        Assert.NotNull(canceled);
        Assert.False(canceled.IsLive);
        if (duringAdapterStart)
        {
            Assert.NotNull(startingSession);
            Ui.WaitFor(() => startingSession.State == DebugState.Ended && !Processes.IsRunning(startingSession.AdapterProcessId), "the canceled adapter's exit");
        }
        else
        {
            Assert.Null(canceled.Session);
        }
        Assert.Contains(sibling.Tab, window.Debugger.Tabs);
        Assert.Same(sibling.Tab, Assert.Single(window.Debugger.Tabs, tab => tab.IsLive));
        Assert.True(Processes.IsRunning(sibling.ProcessId));
        Assert.Equal(DebugState.Running, sibling.Tab.Session!.State);
    }

    private static Passenger.App.Run.LaunchPlan LoopingPlan(string name) => new()
    {
        Name = name,
        Program = Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"),
        Arguments = ["sleep"],
        WorkingDirectory = Path.GetDirectoryName(Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"))!,
    };

    /// <summary>A program elsewhere (a container's) has its machine's process id, which may be another program's here: a
    /// session told so never ends a process of this machine by it. A launched program its adapter leaves running as it goes
    /// (let go here, as a crash leaves it) is ended by the IDE when the session is here; when the session is told its
    /// program is elsewhere, the program it launched, here only for the test, runs on.</summary>
    private static void A_session_whose_program_is_elsewhere_never_ends_a_process_here_by_its_programs_id(MainWindow window)
    {
        List<OwnProcess> started = [];
        try
        {
            (OwnProcess here, OwnProcess hereAdapter) = LeftRunning(window, "Here", elsewhere: false);
            started.AddRange([here, hereAdapter]);
            // The IDE ends it on the window's thread as the adapter's end lands there: the wait runs that thread's loop.
            Ui.PumpUntil(() => !Processes.IsRunning(here.Id), "a session here to end the program its adapter let go of, left running");
            DebugSession placed = window.Debugger.SessionNamed("Here")!;
            string endedHere = DebugSession.EndedLeftRunning(Path.GetFileName(placed.Program), here.Id).Shown;
            Ui.WaitFor(() => window.Debugger.Output(placed).ToString().Contains(endedHere, StringComparison.Ordinal), $"the session here to say \"{endedHere}\"");

            (OwnProcess program, OwnProcess adapter) = LeftRunning(window, "Elsewhere", elsewhere: true);
            started.AddRange([program, adapter]);
            Assert.True(Processes.Gone(adapter.Id), "The adapter that let the program go did not end");
            DebugSession elsewhere = window.Debugger.SessionNamed("Elsewhere")!;
            Ui.WaitFor(() => elsewhere.AdapterEnded.IsCompleted, "the adapter's end to reach the session, which ends a program left running");
            Assert.True(Processes.IsRunning(program.Id), "A session whose program is elsewhere ended the process of this machine that has its program's id");
            Assert.DoesNotContain(DebugSession.EndedLeftRunning(Path.GetFileName(elsewhere.Program), program.Id).Shown, window.Debugger.Output(elsewhere).ToString(), StringComparison.Ordinal);
        }
        finally
        {
            started.ForEach(left => left.Kill());
        }
    }

    /// <summary>A program launched under the debugger, its session here or elsewhere, which its adapter then lets go of and
    /// goes, leaving it running; the program's process and the adapter's, as they ran, once the session has ended.</summary>
    private static (OwnProcess Program, OwnProcess Adapter) LeftRunning(MainWindow window, string name, bool elsewhere)
    {
        Passenger.App.Run.LaunchPlan plan = new()
        {
            Name = name,
            Program = Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"),
            Arguments = ["sleep"],
            WorkingDirectory = Path.GetDirectoryName(Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"))!,
        };
        Assert.Null(Ui.Await(window.Debugger.StartAsync(plan, elsewhere), $"{name}'s session to start"));
        DebugSession session = window.Debugger.SessionNamed(name)!;
        Assert.True(session.IsLocal != elsewhere, $"{name}'s session took its program for {(session.IsLocal ? "one of this machine's" : "another machine's")}");
        OwnProcess program = OwnProcess.Of(Ui.Await(session.ProcessStarted, $"{name}'s adapter to say which process it started"));
        OwnProcess adapter = OwnProcess.Of(session.AdapterProcessId);
        // In its loop, it writes no more: on Windows its output is a pipe of the adapter's, which a write would find broken.
        Ui.WaitFor(() => window.Debugger.Output(session).ToString().Contains("looping", StringComparison.Ordinal), $"{name}'s program to say it loops");
        Task letGo = session.DetachAsync();
        Ui.WaitFor(() => letGo.IsCompleted && session.State == DebugState.Ended, $"{name}'s session to let its program go and end");
        return (program, adapter);
    }

    /// <summary>A program started held for the debugger with DOTNET_MODIFIABLE_ASSEMBLIES=debug, as a container service's
    /// debug start will start one, attached to with Hot Reload: an edit made while it is paused shows on the flames as
    /// waiting until applied, one made after goes into it as it resumes, and it runs the edited code to its end.</summary>
    private void An_attach_to_a_program_started_held_for_it_has_hot_reload_and_runs_an_edit_made_while_paused(MainWindow window)
    {
        Process? program = null;
        try
        {
            string built = EnsureFirstBuilt(window);
            string main = Path.Combine(PathNames.Canonical(pair.Folder), "First", "Program.cs");
            window.Debugger.Breakpoints.Toggle(main, 3);

            ProcessStartInfo start = ChildProcesses.Command(built, []);
            start.Environment[RuntimeVariables.DefaultDiagnosticPortSuspend] = "1";
            start.Environment[RuntimeVariables.ModifiableAssemblies] = RuntimeVariables.ModifiableAssembliesDebug;
            start.RedirectStandardOutput = true;
            program = ChildProcesses.Start(start);
            Task<string> output = program.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
            Assert.Null(Ui.Await(window.Debugger.AttachAsync(program.Id, "First", hotReload: true), "the debugger to attach"));
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } && window.Debugger.Stop is not null, "the program to stop at the breakpoint");
            // What a program attached to writes goes where it always went, as its tab's console says.
            Assert.Contains(DebugController.AttachedConsole.English, window.Debugger.Output(window.Debugger.Session).ToString(), StringComparison.Ordinal);
            Assert.True(window.Debugger.HotReload is not null && window.Debugger.WhyNotApply() is null, $"Hot Reload was not offered for the attach: {window.Debugger.WhyNotApply()}");

            window.OpenFile(Counter);
            window.ShowToolWindow(ToolWindowIds.Debug);
            Button toolbar = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == "HotReloadButton");
            Button debugging = window.DebugWindow.GetVisualDescendants().OfType<Button>().First(b => b.Name == AppActions.ApplyHotReloadChanges);
            Assert.True(Waiting(toolbar) is null && Waiting(debugging) is null, $"Before any edit the flames say {Waiting(toolbar)} and {Waiting(debugging)}");
            // An edit waiting for Hot Reload shows on both flames as a tab's dot, their tips saying how many files wait, until applied.
            Typing.Replace(window, "value + 1", "value + 3");
            const string waits = "Edits to 1 file wait to be applied";
            Ui.WaitFor(() => Waiting(toolbar) == waits && Waiting(debugging) == waits,
                () => $"the flames to show the edit waiting, where the toolbar's says {Waiting(toolbar) ?? "nothing"} and the Debug window's {Waiting(debugging) ?? "nothing"}");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => window.Debugger.LastApplied?.Result == HotReloadResult.Applied && Waiting(toolbar) is null && Waiting(debugging) is null,
                () => $"the edit applied and the flames' dots gone, where the apply came to {window.Debugger.LastApplied?.Said.English ?? "nothing"} and the flames say "
                    + $"{Waiting(toolbar) ?? "nothing"} and {Waiting(debugging) ?? "nothing"}");
            // The apply showed the stop again: the next edit is in Counter.cs once more.
            window.OpenFile(Counter);
            Typing.Replace(window, "value + 3", "value + 2");
            Ui.WaitFor(() => Waiting(toolbar) == waits, () => $"the toolbar's flame to show the next edit waiting, where it says {Waiting(toolbar) ?? "nothing"}");
            window.Debugger.Breakpoints.Toggle(main, 3);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the program to run on to its end");
            Assert.True(window.Debugger.LastApplied?.Result == HotReloadResult.Applied, $"The edit was not applied as the program resumed: {window.Debugger.LastApplied?.Said}");
            Assert.True(program.WaitForExit(TimeSpan.FromSeconds(30).Scaled()), "The program attached to did not end");
            Assert.Equal("first 6", Debugging.Helpers.Debuggees.HeldWrote(Ui.Await(output, "the program's output to its end")));
        }
        finally
        {
            if (program is not null)
            {
                ChildProcesses.Kill(program);
                program.Dispose();
            }
        }
    }

    /// <summary>What Apply Hot Reload Changes' flame says of edits waiting for it: the line under its tip's words while its dot
    /// shows, else null.</summary>
    private static string? Waiting(Button flame) =>
        flame.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Ellipse>().Any(dot => dot.IsEffectivelyVisible) && ToolTip.GetTip(flame) is string tip
            ? tip[(tip.LastIndexOf('\n') + 1)..] : null;

    /// <summary>A program attached to whose code Hot Reload changed, which its runtime then lets no debugger go of: Close
    /// Solution and the window's close each ask first, saying leaving would stop it rather than leave it frozen, Cancel
    /// keeping it debugged and the folder open, and an agent's Close Solution is refused, the person's alone; the window's close asks
    /// that alone though Confirm before closing says Every window, the question confirming the close already, and its answer
    /// is that of a quit which came meanwhile; then Stop and Close ends the program and closes the solution.</summary>
    private void Leaving_a_program_Hot_Reload_changed_asks_first_and_stops_it_rather_than_leave_it_frozen()
    {
        MainWindow window = pair.Open(Counter, seen: true);
        Process? program = null;
        try
        {
            DebugSession first = AttachedAndChanged(window, ref program);

            CloseSolution(window);
            ChoiceDialog asked = AskedToStop(window);
            Assert.Contains("Hot Reload changed the code of First, after which its runtime lets no debugger go, so closing the solution would stop it rather than leave it frozen",
                Said(asked), StringComparison.Ordinal);
            Ui.ClickButton(asked, "Cancel");
            Assert.Equal(PathNames.Canonical(pair.Folder), window.Folder);
            Assert.Equal(DebugState.Paused, first.State);
            Assert.True(DotnetProcesses.Runs(program), "Cancel ended First");
            Assert.Equal(Refusals.CloseSolutionIsThePersons.Shown, window.Actions.RunForAgent(AppActions.CloseSolution)?.English);
            Assert.Equal(PathNames.Canonical(pair.Folder), window.Folder);
            Assert.Empty(window.OwnedWindows.OfType<ChoiceDialog>());

            window.ApplySettings(window.Settings with { ConfirmBeforeClosing = ConfirmClosing.EveryWindow });
            window.Close();
            asked = AskedToStop(window);
            Assert.Contains("closing the window would stop it rather than leave it frozen", Said(asked), StringComparison.Ordinal);
            Assert.Empty(window.OwnedWindows.OfType<ConfirmDialog>());
            // A quit meanwhile (Exit or Restart to Update in another window) waits for the same answer (#4242).
            bool givenUp = false;
            Assert.False(PassengerApp.Quit(() => givenUp = true), "Passenger quit past the window that asks whether to stop First");
            Assert.True(!givenUp && window.OwnedWindows.OfType<ChoiceDialog>().Single() == asked, "The quit was given up before the question open was answered, or asked another");
            Ui.ClickButton(asked, "Cancel");
            Ui.Settle();
            Assert.True(givenUp, "Cancel kept the window open, and the quit that waited for it was never given up");
            Assert.True(window.IsVisible && !window.OwnedWindows.OfType<ConfirmDialog>().Any(), "Cancel closed the window, letting First go, or Confirm before closing asked after it");
            Assert.Equal(DebugState.Paused, first.State);
            window.ApplySettings(window.Settings with { ConfirmBeforeClosing = ConfirmClosing.Never });

            CloseSolution(window);
            Ui.ClickButton(AskedToStop(window), "Stop and Close");
            Ui.WaitFor(() => window.Folder is null, "the solution to close once First has stopped");
            Assert.Equal(DebugState.Ended, first.State);
            Assert.True(program.WaitForExit(TimeSpan.FromSeconds(30).Scaled()), "First runs on after Stop and Close, held by a debugger that let it go");
        }
        finally
        {
            window.ApplySettings(window.Settings with { ConfirmBeforeClosing = ConfirmClosing.Never });
            window.Close();
            if (program is not null)
            {
                ChildProcesses.Kill(program);
                program.Dispose();
            }
        }
    }

    /// <summary>What a test that fails leaves when it is thrown out of a debug session: the window it closes on its way out
    /// asks about the program Hot Reload changed instead of closing. After it the window is closed all the same, the
    /// question with it, and the program and its debugger have ended, so nothing of it goes on in the next test's app.</summary>
    private void A_window_a_failed_test_left_asking_about_such_a_program_is_closed_after_it_the_program_and_its_debugger_ended()
    {
        MainWindow window = pair.Open(Counter, seen: true);
        Process? program = null;
        try
        {
            DebugSession first = AttachedAndChanged(window, ref program);
            int adapter = first.AdapterProcessId;
            window.Close();
            AskedToStop(window);

            Assert.True(OpenWindows.CloseAll(), "The work of the window left had not all landed once it was closed");
            Assert.True(OpenWindows.Unclosed() is null && !window.IsVisible && !PassengerApp.Windows.Contains(window),
                "The window a failed test left asking whether to stop its program stayed open, so it would go on in the next test's app");
            Assert.True(window.Ended is { IsCompletedSuccessfully: true }, "What the window started was not waited out");
            Assert.False(DotnetProcesses.Runs(program), "The program the window debugged ran on after it");
            Assert.False(Processes.IsRunning(adapter), "The window's debugger ran on after it");
        }
        finally
        {
            window.Close();
            if (program is not null)
            {
                ChildProcesses.Kill(program);
                program.Dispose();
            }
        }
    }

    /// <summary>First started held, there in <paramref name="program"/> at once for the test to end, attached to, stopped in Counter.Next, and its
    /// code changed there by Hot Reload: its session.</summary>
    private DebugSession AttachedAndChanged(MainWindow window, [NotNull] ref Process? program)
    {
        string built = EnsureFirstBuilt(window);
        window.Debugger.Breakpoints.Toggle(Counter, Pair.Next);
        ProcessStartInfo start = ChildProcesses.Command(built, []);
        start.Environment[RuntimeVariables.DefaultDiagnosticPortSuspend] = "1";
        start.Environment[RuntimeVariables.ModifiableAssemblies] = RuntimeVariables.ModifiableAssembliesDebug;
        start.RedirectStandardOutput = true;
        program = ChildProcesses.Start(start);
        Assert.Null(Ui.Await(window.Debugger.AttachAsync(program.Id, "First", hotReload: true), "the debugger to attach"));
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } && window.Debugger.Stop is not null, "First to stop in Counter.Next");
        DebugSession first = window.Debugger.Session!;
        window.OpenFile(Counter);
        HotReloadOutcome? before = window.Debugger.LastApplied;
        Typing.Replace(window, "value + 1", "value + 2");
        Ui.Run(window, AppActions.ApplyHotReloadChanges);
        Assert.True(window.Debugger.LastApplied != before && window.Debugger.LastApplied?.Result == HotReloadResult.Applied, $"The edit was not applied: {window.Debugger.LastApplied?.Said}");
        Assert.True(window.Debugger.HotReloadChanged(first), "The debugger did not take First for a program Hot Reload changed");
        return first;
    }

    /// <summary>File, Close Solution, as a person chooses it.</summary>
    private static void CloseSolution(MainWindow window)
    {
        NativeMenuItem close = Ui.Submenu(window.MenuBar, "File").Items.OfType<NativeMenuItem>().Single(i => i.Header == "Close Solution");
        Assert.True(close.IsEnabled, "File > Close Solution cannot run with a solution open");
        close.Command!.Execute(null);
        Ui.Settle();
    }

    /// <summary>The question leaving the folder asks of a program Hot Reload changed, held to the dialogs' rules.</summary>
    private static ChoiceDialog AskedToStop(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(), "the window to ask whether to stop the program Hot Reload changed");
        ChoiceDialog asked = DialogButtonsTests.Check(window.OwnedWindows.OfType<ChoiceDialog>().Single());
        Assert.Equal("Program Changed by Hot Reload", asked.Title);
        return asked;
    }

    /// <summary>What a question says, its paragraphs joined.</summary>
    private static string Said(Window asked) => string.Join('\n', asked.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>());

    /// <summary>Hot Reload's apply is its own program's whichever tab the window shows: one resumed with an edit made while it
    /// was paused takes the edit and goes on, its console saying what the apply came to, though another program's stop takes
    /// the window while the edit is applied; the other stays paused where it was.</summary>
    private void A_program_resumed_with_an_edit_takes_it_and_goes_on_while_another_programs_stop_takes_the_window(MainWindow window)
    {
        string folder = PathNames.Canonical(pair.Folder);
        string firstMain = Path.Combine(folder, "First", "Program.cs");
        string secondMain = Path.Combine(folder, "Second", "Program.cs");
        // Each stops at its own call of Next, so the edit to Next is no active statement's.
        window.Debugger.Breakpoints.Toggle(firstMain, 3);
        window.Debugger.Breakpoints.Toggle(secondMain, 3);
        DebugSession first = Debug(window, "First");
        DebugSession second = Debug(window, "Second");
        Ui.Click(Tabs(window).Single(t => t.Name == "First").Button);
        Assert.Same(first, window.Debugger.Session);

        window.OpenFile(Counter);
        Ui.Settle();
        HotReloadOutcome? before = window.Debugger.LastApplied;
        Typing.Replace(window, "value + 1", "value + 2");
        Assert.True(window.Debugger.HotReload is { Changed: true }, "The edit was not taken for one the first program is to take");
        // No breakpoint stops it again: it runs to its end in the edited code.
        window.Debugger.Breakpoints.Toggle(firstMain, 3);
        Assert.True(window.Perform(AppActions.Resume), $"Resume could not run: {window.Status}");
        // The second program's tab takes the window as the edit is applied, as its stop would.
        _ = window.Debugger.ChooseAsync(window.Debugger.Tabs.Single(t => t.Name == "Second"));

        Ui.WaitFor(() => first.State == DebugState.Ended,
            $"the first program to go on to its end with the edit (it is {first.State}, the status bar says \"{window.Status}\")");
        Assert.True(window.Debugger.LastApplied != before && window.Debugger.LastApplied?.Result == HotReloadResult.Applied, $"The apply was not told as the first program's: {window.Debugger.LastApplied?.Said}");
        string written = window.Debugger.Output(first).ToString();
        Assert.True(written.Contains("Hot Reload:", StringComparison.Ordinal) && written.Contains("first 6", StringComparison.Ordinal),
            $"The first program's console does not say the apply and its edited total: {written}");
        Assert.Equal(DebugState.Paused, second.State);
    }

    /// <summary>A program debugged from Debug on the toolbar and stopped from there, in Passenger's own theme and each it
    /// carries (Cubicle's toolbar in a row), in the narrowest window as in a wide one: every button there before stands where
    /// it stood while the program is built, starts, is paused and has ended, so a second press on Debug never meets Profile
    /// (#3584). What comes with the run has a place kept for it, and everything with such a place comes in this one.</summary>
    private static void No_button_on_the_toolbar_stands_elsewhere_from_before_a_program_is_debugged_until_it_has_ended(MainWindow window)
    {
        (AppSettings settings, double width) = (window.Settings, window.Width);
        window.Debugger.Breakpoints.Toggle(Path.Combine(window.Folder!, "First", "Program.cs"), 3);
        Assert.True(window.SelectConfiguration("First"), "No run configuration First");
        (string? Theme, double Width)[] drawn = [.. ThemeSource.Carried.Prepend(null).SelectMany(t => (double[])[MainWindow.SmallestWidth, 1400], (t, w) => (t, w))];
        HashSet<string> wrong = [];
        HashSet<Button> came = [];
        try
        {
            Dictionary<string, Rect>[] before = [.. drawn.Select(Drawn)];
            Assert.All(before, b => Assert.True(b.ContainsKey("RunButton") && b.ContainsKey("DebugButton") && b.ContainsKey("StopButton"), $"The toolbar shows only {string.Join(", ", b.Keys)}"));

            Ui.Click(Named("DebugButton"));
            Ui.WaitFor(() =>
            {
                Hold("as it is built and starts", drawn.Length - 1);
                return window.Debugger.Session is { State: DebugState.Paused } && window.Debugger.Stop is not null && window.Debugger.HotReload is not null;
            }, () => $"First to stop at its breakpoint with Hot Reload: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            EachDrawn("while it is paused");
            Button[] passing = [.. window.GetVisualDescendants().OfType<PassingTool>().SelectMany(p => p.Buttons)];
            Assert.True(passing.Length == 2 && passing.All(came.Contains), $"Of the {passing.Length} that come with a run, {string.Join(", ", passing.Where(p => !came.Contains(p)).Select(p => p.Name))} came with none");

            Ui.Click(Named("StopButton"));
            Ui.WaitFor(() =>
            {
                Hold("as it ends", drawn.Length - 1);
                return !window.Debugger.IsDebugging;
            }, "First to end");
            EachDrawn("once it has ended");
            Assert.True(wrong.Count == 0, $"With a program debugged from the toolbar: {string.Join("; ", wrong)}");

            void EachDrawn(string when)
            {
                for (int i = 0; i < drawn.Length; i++)
                {
                    Drawn(drawn[i]);
                    Hold(when, i);
                }
            }

            void Hold(string when, int at)
            {
                Dictionary<string, Rect> now = Places();
                wrong.UnionWith(before[at].Where(b => !now.TryGetValue(b.Key, out Rect stands) || stands != b.Value)
                    .Select(b => $"{b.Key} left {b.Value} for {(now.TryGetValue(b.Key, out Rect stands) ? stands.ToString() : "nowhere")} {when} in {drawn[at].Theme ?? ThemeSource.Own} at {drawn[at].Width} wide"));
                foreach (Button more in now.Keys.Except(before[at].Keys).Select(Named))
                {
                    came.Add(more);
                    if (more.FindAncestorOfType<PassingTool>() is null)
                    {
                        wrong.Add($"{more.Name} came {when} with no place kept for it in {drawn[at].Theme ?? ThemeSource.Own}");
                    }
                }
            }
        }
        finally
        {
            window.ApplySettings(settings);
            window.Width = width;
            Ui.Settle();
        }

        Dictionary<string, Rect> Drawn((string? Theme, double Width) how)
        {
            window.ApplySettings(window.Settings with { Look = how.Theme is { } theme ? SourcedTheme.BuiltIn(theme) : null });
            window.Width = how.Width;
            Ui.Settle();
            return Places();
        }

        Dictionary<string, Rect> Places() => window.GetVisualDescendants().OfType<Button>()
            .Where(b => b is { IsEffectivelyVisible: true, Name.Length: > 0, Opacity: > 0 } && b.GetVisualAncestors().Any(a => a.Name is "ToolbarStart" or "ToolbarEnd" or "ToolbarTools"))
            .ToDictionary(b => b.Name!, b => new Rect(b.TranslatePoint(default, window)!.Value, b.Bounds.Size));

        Button Named(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
    }

    /// <summary>An edit Hot Reload cannot apply restarts its own program, as Settings' always restart says, though another
    /// program's stop takes the window while it is applied: its tab is chosen again and its program built and debugged anew,
    /// stopping at its breakpoint, while the other stays paused where it was.</summary>
    private void A_rude_edit_restarts_its_own_program_though_another_programs_stop_takes_the_window_as_it_is_applied()
    {
        MainWindow window = pair.Open(Counter);
        try
        {
            string folder = PathNames.Canonical(pair.Folder);
            window.Debugger.Breakpoints.Toggle(Path.Combine(folder, "First", "Program.cs"), 3);
            window.Debugger.Breakpoints.Toggle(Path.Combine(folder, "Second", "Program.cs"), 3);
            DebugSession first = Debug(window, "First");
            DebugSession second = Debug(window, "Second");
            Ui.Click(Tabs(window).Single(t => t.Name == "First").Button);
            Assert.Same(first, window.Debugger.Session);

            window.OpenFile(Counter);
            Ui.Settle();
            // A parameter its callers leave out: their unchanged code would call the body the update deletes, so it restarts.
            Typing.Replace(window, "Next(int value)", "Next(int value, int step = 1)");
            Assert.True(window.Debugger.HotReload is { Changed: true }, "The edit was not taken for one the first program is to take");
            Assert.True(window.Perform(AppActions.Resume), $"Resume could not run: {window.Status}");
            // The second program's tab takes the window as the edit is applied, as its stop would.
            _ = window.Debugger.ChooseAsync(window.Debugger.Tabs.Single(t => t.Name == "Second"));

            Ui.WaitFor(() => window.LastHotReloadRestart is not null && window.Debugger.SessionNamed("First") is { State: DebugState.Paused } again && again != first,
                $"the first program to restart for the edit and stop at its breakpoint (the status bar says \"{window.Status}\")", TimeSpan.FromMinutes(2));
            Assert.True(window.Debugger.LastApplied?.Result == HotReloadResult.RestartNeeded, $"The edit was not told as needing a restart: {window.Debugger.LastApplied?.Said}");
            Assert.Equal(DebugState.Ended, first.State);
            Assert.Same(second, window.Debugger.SessionNamed("Second"));
            Assert.Equal(DebugState.Paused, second.State);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A program's output followed from outside (as a container run's log is) ends with a start that fails, rather
    /// than run for the window's life; and a session whose place stops under it (its container) ends as its program's end,
    /// said so, never as the debugger failing.</summary>
    private static void A_failed_start_ends_the_output_it_followed_and_a_place_that_stopped_is_said_as_the_programs_end(MainWindow window)
    {
        List<OwnProcess> followers = [];
        EventHandler<ChildStart> started = (_, child) =>
        {
            if (child.Command.Contains("DebuggableConsoleApp", StringComparison.Ordinal))
            {
                lock (followers)
                {
                    followers.Add(OwnProcess.Of(child.ProcessId));
                }
            }
        };
        ChildProcesses.Started += started;
        Process? looping = null;
        try
        {
            // An attach to a process that is no more (the muxer's own answer, no SDK started) fails, ending the output it followed.
            using Process gone = ChildProcesses.Start(ChildProcesses.DotnetCommand(["--list-runtimes"]));
            gone.WaitForExit();
            string? failed = Ui.Await(window.Debugger.AttachAsync(gone.Id, "Gone", place: Here(follow: true)), "the attach that cannot be done")?.English;
            Assert.NotNull(failed);
            int follower;
            lock (followers)
            {
                follower = Assert.Single(followers).Id;
            }
            Ui.PumpUntil(() => !Processes.IsRunning(follower), $"the output followed for the failed attach ({failed}) to be ended", TimeSpan.FromSeconds(30));

            // A place whose adapter ends unasked with its place stopped: the program's end, said so, and no error of the IDE's.
            ProcessStartInfo start = ChildProcesses.DotnetCommand([Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"), "sleep"]);
            start.RedirectStandardOutput = true;
            looping = ChildProcesses.Start(start);
            Assert.Null(Ui.Await(window.Debugger.AttachAsync(looping.Id, "Placed", place: Here(follow: false, running: () => Task.FromResult(false))), "the attach in its place"));
            DebugSession placed = window.Debugger.SessionNamed("Placed")!;
            Ui.WaitFor(() => placed.State == DebugState.Running, "the program attached to in its place to run");
            OwnProcess.Of(placed.AdapterProcessId).Kill();
            Ui.WaitFor(() => placed.State == DebugState.Ended, "the session to end with its adapter");
            Assert.Equal("Debugging Placed ended: here stopped", window.Debugger.SummaryOf(placed)?.English);
            Assert.Null(placed.Failure);
        }
        finally
        {
            ChildProcesses.Started -= started;
            lock (followers)
            {
                followers.ForEach(left => left.Kill());
            }
            if (looping is not null)
            {
                ChildProcesses.Kill(looping);
                looping.Dispose();
            }
        }
    }

    /// <summary>Two processes of one program attached to, one after the other: each keeps its session and a tab of its own,
    /// told apart by its process id; one attached to again keeps its one tab, the other's left as it is.</summary>
    private static void Two_processes_of_one_program_attached_to_are_debugged_side_by_side_their_tabs_told_apart(MainWindow window)
    {
        List<Process> programs = [];
        try
        {
            for (int i = 0; i < 2; i++)
            {
                ProcessStartInfo start = ChildProcesses.DotnetCommand([Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"), "sleep"]);
                start.RedirectStandardOutput = true;
                programs.Add(ChildProcesses.Start(start));
            }
            foreach (Process program in (Process[])[.. programs, programs[0]])
            {
                DotnetProcess? listed = null;
                Ui.WaitFor(() => (listed = Ui.Await(window.AttachableAsync(inContainers: false), "the programs to attach to").FirstOrDefault(p => p.Id == program.Id)) is not null,
                    $"process {program.Id} to be listed for Attach to Process");
                Assert.Null(Ui.Await(window.AttachAsync(listed!), "the debugger to attach"));
            }
            DebugSession?[] sessions = [.. programs.Select(p => window.Debugger.SessionOfProcess(p.Id))];
            Assert.True(sessions.All(s => s is { State: DebugState.Running }) && sessions[0] != sessions[1],
                $"Of two processes of one program attached to, the debugger holds {string.Join(" and ", sessions.Select(s => s?.State.ToString() ?? "none"))}, where it holds both");
            List<string> names = [.. Tabs(window).Select(t => t.Name)];
            Assert.True(names.Count == 2 && programs.All(p => names.Count(n => n.Contains(p.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)) == 1),
                $"The tabs of processes {programs[0].Id} and {programs[1].Id} are named {string.Join(" and ", names)}, where each names its own process");
            // Rerun attaches again to the one attached to last, the first; the other Passenger neither started nor can start.
            foreach (Process program in programs)
            {
                (string name, _, _, _, ToggleButton tab, _) = Tabs(window).Single(t => t.Name.Contains(program.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
                Ui.Click(tab);
                Button rerun = window.DebugWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.DebugWindowRerun);
                Words? why = program == programs[0] ? null : Refusals.NothingToRerun(name);
                Assert.True(Equals(ToolButtons.WhyGreyed(rerun), why) && Equals(window.Actions.WhyNot(AppActions.DebugWindowRerun, window.Actions.Context()), why),
                    $"With {name} shown, attached to {(why is null ? "last" : "before another")}, Rerun is {(rerun.IsEnabled ? "offered" : $"greyed saying \"{ToolButtons.WhyGreyed(rerun)}\"")}");
            }
            Ui.Click(Tabs(window)[0].Button);
            A_press_on_Pause_or_Resume_that_lands_once_the_button_shows_the_other_does_nothing(window);
        }
        finally
        {
            foreach (Process program in programs)
            {
                ChildProcesses.Kill(program);
                program.Dispose();
            }
        }
    }

    /// <summary>The program that button is for, running and shown in the Debug window: a press does what the button showed as
    /// it began, or nothing where it shows another thing by the time it lands (#3792), by the pointer or by a key held.</summary>
    private static void A_press_on_Pause_or_Resume_that_lands_once_the_button_shows_the_other_does_nothing(MainWindow window)
    {
        Button button = window.FindControl<Button>("PauseButton")!;
        Words program = Words.Verbatim(window.Debugger.Chosen!.Name);
        foreach ((DebugState before, DebugState after, string meanwhile) in (ReadOnlySpan<(DebugState, DebugState, string)>)
            [(DebugState.Running, DebugState.Paused, AppActions.Pause), (DebugState.Paused, DebugState.Running, AppActions.Resume)])
        {
            Comes(before);
            Point at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            Ui.DragHeld(window, at, at + new Point(1, 0), held: () =>
            {
                Assert.True(window.Perform(meanwhile), $"{meanwhile} did not run: {window.Status}");
                Comes(after);
            });
            Assert.True(window.Debugger.Session!.State == after, $"A press begun on {(before == DebugState.Running ? "Pause" : "Resume")} and let go of once the program was {after} left it {window.Debugger.Session.State}");
        }
        Ui.Click(button);
        Comes(DebugState.Paused);
        // Resume alone by the keys, as a stop gives them to the code.
        button.Focus(NavigationMethod.Tab);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Comes(DebugState.Running);
        Assert.True(button.IsFocused, $"Resume gave the keys to {window.FocusManager?.GetFocusedElement()} as it became Pause");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Ui.Settle();
        Assert.True(window.Debugger.Session!.State == DebugState.Running, "Enter held on Resume let the program go on and paused it again");
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Ui.Settle();

        void Comes(DebugState state)
        {
            Ui.WaitFor(() => window.Debugger.Session?.State == state, () => $"the program to be {state}: {window.Debugger.Session?.State}, {Ui.Said(window)}");
            Shows(window, "PauseButton", state == DebugState.Paused ? LaunchWords.ResumeNamed(program) : LaunchWords.PauseNamed(program), state == DebugState.Paused ? IconKeys.Resume : IconKeys.Pause);
        }
    }

    /// <summary>Debug, while the program it started is debugged, shows and says that it starts it again, and does; Run and
    /// Profile stay as they were, as all three do with another configuration chosen; Resume, or Pause, is there meanwhile, as
    /// in the Debug window, and nothing pressed at its place starts a program once that has ended (#3792).</summary>
    private static void The_toolbar_shows_what_a_press_comes_to_before_a_program_is_debugged_while_it_is_and_once_it_has_ended(MainWindow window)
    {
        window.Debugger.Breakpoints.Toggle(Path.Combine(window.Folder!, "First", "Program.cs"), 3);
        Assert.True(window.SelectConfiguration("First"), "No run configuration First");
        Button debug = window.FindControl<Button>("DebugButton")!;
        List<object?> heard = [];
        ControlAutomationPeer.CreatePeerForElement(debug).PropertyChanged += (_, e) =>
        {
            if (e.Property == AutomationElementIdentifiers.NameProperty)
            {
                heard.Add(e.NewValue);
            }
        };
        Starts(debugged: null);
        DebugSession first = Debug(window, "First");
        Starts("First");
        Assert.Equal([LaunchWords.RerunInDebugger("First").Shown], heard);
        Shows(window, "PauseButton", LaunchWords.ResumeNamed("First"), IconKeys.Resume);
        Button resume = window.DebugWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.Resume);
        Assert.Equal(LaunchWords.ResumeNamed("First").Shown, AutomationProperties.GetName(resume));

        Assert.True(window.SelectConfiguration("Second"), "No run configuration Second");
        Ui.Settle();
        Starts(debugged: null);
        Shows(window, "PauseButton", LaunchWords.ResumeNamed("First"), IconKeys.Resume);
        Assert.True(window.SelectConfiguration("First"), "No run configuration First");
        Ui.Settle();
        Starts("First");

        // Again, never shown as a first start between.
        heard.Clear();
        Ui.Click(debug, settle: false);
        Ui.PumpUntil(() => window.RunAgainQuestion is not null, "Debug to ask about the program debugged");
        Ui.ClickButton(window.RunAgainQuestion!, WindowWords.StopAndRerunAnswer.Shown);
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } again && again != first && window.Debugger.Stop is not null, () => $"First to be debugged again: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
        Assert.True(first.State == DebugState.Ended && heard.Count == 0, $"Debug pressed again left the first {first.State} and was heard meanwhile as {string.Join(", ", heard)}");

        window.Debugger.Breakpoints.RemoveAllInCode();
        Shows(window, "PauseButton", LaunchWords.ResumeNamed("First"), IconKeys.Resume);
        Ui.Click(window.FindControl<Button>("PauseButton")!);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"First to go on to its end: {Ui.Said(window)}");
        Ui.Settle();
        Starts(debugged: null);
        Assert.False(window.FindControl<Button>("PauseButton")!.IsVisible, "Pause is on the toolbar with nothing debugged");

        void Starts(string? debugged)
        {
            Shows(window, "RunButton", ActionTitles.RunProgram, IconKeys.Run);
            Shows(window, "DebugButton", debugged is null ? ActionTitles.Debug : LaunchWords.RerunInDebugger(debugged), debugged is null ? IconKeys.Debug : IconKeys.Rerun);
            Shows(window, "ProfileButton", ActionTitles.Profile, IconKeys.Profile);
        }
    }

    /// <summary>Waits for a button of the toolbar to be there drawing an icon, a screen reader's name and its tip's first words
    /// both <paramref name="says"/>: what a program comes to shows a moment after it does.</summary>
    internal static void Shows(MainWindow window, string name, Words says, string icon)
    {
        Button button = window.FindControl<Button>(name)!;
        Ui.WaitFor(() => button.IsVisible && Drawn() && AutomationProperties.GetName(button) == says.Shown && ActionTips.Of(button)?.StartsWith(Tip(), StringComparison.Ordinal) == true,
            () => $"{name} to say \"{Tip()}\" with {icon}: it is {(button.IsVisible ? "there" : "not there")}, heard as \"{AutomationProperties.GetName(button)}\", its tip \"{ActionTips.Of(button)}\", {(Drawn() ? "with" : "without")} the icon");

        bool Drawn() => button.GetVisualDescendants().OfType<PathIcon>().FirstOrDefault()?.Data is { } drawn && Equals(drawn, window.FindResource(icon));
        string Tip() => ActionTips.Named(says, ActionTips.Keys(ActionButtons.GetAction(button)!)).Shown;
    }

    /// <summary>Stops live debug sessions, closes all Debug tabs, removes breakpoints and reloads open editors from disk.</summary>
    private static void ResetWindow(MainWindow window)
    {
        if (window.Debugger.IsDebugging)
        {
            Assert.True(window.Perform(AppActions.StopAll), $"Stop All could not run: {Ui.Said(window)}");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "every program to end");
        }
        while (window.Debugger.Tabs.Count > 0)
        {
            Ui.Click(Tabs(window)[0].Close);
        }
        window.Debugger.Breakpoints.RemoveAllInCode();
        foreach (Passenger.App.Workspace.OpenDocument document in window.EditorArea.Documents)
        {
            document.Reload(overUnsaved: true);
        }
        Ui.Settle();
    }

    /// <summary>Path to First's built binary, building the solution only when First is missing or older than Counter.cs.</summary>
    private string EnsureFirstBuilt(MainWindow window)
    {
        string built = Path.Combine(pair.Folder, "First", "bin", "Debug", TestProjects.Framework, OperatingSystem.IsWindows() ? "First.exe" : "First");
        if (!File.Exists(built) || File.GetLastWriteTimeUtc(built) < File.GetLastWriteTimeUtc(Counter))
        {
            window.Build(Passenger.App.Run.BuildKind.Build);
            Ui.WaitFor(() => !window.IsBuilding, "the build");
            Assert.True(File.Exists(built), $"The build made no {built}: {Ui.Said(window)}");
        }
        return built;
    }

    /// <summary>A place whose adapter runs here, as a container's runs over docker exec: the IDE's own adapter given the flags
    /// a place's adapter is given, a program's output followed from outside when asked (DebuggableConsoleApp, which writes on
    /// for good), and whether the place still runs as given.</summary>
    private static AdapterPlace Here(bool follow, Func<Task<bool>>? running = null)
    {
        return new AdapterPlace(arguments => ChildProcesses.HelperCommand(DebugSession.AdapterPath, arguments), TestFolders.Create("place-symbols-"),
            Passenger.App.Containers.ContainerPaths.None, "here")
        {
            Output = follow ? () => ChildProcesses.DotnetCommand([Debugging.Helpers.Debuggees.Program("DebuggableConsoleApp")]) : null,
            Running = running,
        };
    }

    /// <summary>Debug with a configuration chosen, as Alt+F5 starts it; its program's session once it has stopped at the
    /// breakpoint, its tab chosen.</summary>
    internal static DebugSession Debug(MainWindow window, string configuration)
    {
        Assert.True(window.SelectConfiguration(configuration), $"No run configuration {configuration}: {string.Join(", ", window.Configurations.Select(c => c.Name))}");
        Ui.Run(window, AppActions.Debug);
        DebugSession session = window.Debugger.SessionNamed(configuration) ?? throw new InvalidOperationException($"Debug did not start {configuration}: {Ui.Said(window)}");
        Ui.WaitFor(() => session.State == DebugState.Paused && window.Debugger.Session == session && window.Debugger.Stop is not null,
            () => $"{configuration} to stop at the breakpoint (it is {session.State}, the status bar says \"{window.Status}\")");
        return session;
    }

    /// <summary>A value of the chosen frame's in Variables, as shown.</summary>
    private static string? Value(MainWindow window, string name) =>
        window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Name == name)?.Value;

    /// <summary>The Debug window's session tabs as drawn in its header: each one's name, whether it is the one chosen and
    /// greyed, its button and its ×.</summary>
    private static List<(string Name, string State, bool Chosen, bool Greyed, ToggleButton Button, Button Close)> Tabs(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Debug);
        Ui.Settle();
        return [.. window.DebugWindow.HeaderTools.GetVisualDescendants().OfType<ToggleButton>().Select(button =>
        {
            TextBlock[] words = [.. button.GetVisualDescendants().OfType<TextBlock>()];
            return (words[0].Text ?? string.Empty, words[1].Text ?? string.Empty, button.IsChecked == true, words[0].Classes.Contains(StyleClasses.Muted), button,
                button.GetVisualDescendants().OfType<Button>().First());
        })];
    }

    /// <summary>Waits for each program's tab to say where it stands after its name, in the tabs' order.</summary>
    private static void TabsSay(MainWindow window, string[] states)
    {
        window.ShowToolWindow(ToolWindowIds.Debug);
        string[] Said() => [.. window.DebugWindow.HeaderTools.GetVisualDescendants().OfType<ToggleButton>()
            .Select(button => string.Join(" ", button.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)))];
        Ui.WaitFor(() => Said().Select(said => said[(said.IndexOf(' ', StringComparison.Ordinal) + 1)..]).SequenceEqual(states),
            () => $"the Debug window's tabs to say {string.Join(", ", states)} after their names, where they say {string.Join(", ", Said())}");
    }

    /// <summary>The card shown with the pointer resting on a letter of some text of the editor's, the last card gone first: a
    /// letter other than the last one rested on, since the pointer back where it last rested is no new rest.</summary>
    private static string Hover(MainWindow window, CodeEditor editor, string text, int letter)
    {
        window.MouseMove(new Point(0, 0), Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the last card to go");
        int at = editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal) + letter;
        Ui.RestOn(editor, at);
        Ui.WaitFor(() => window.Assist.HoverText is not null, $"the card on {text}");
        return window.Assist.HoverText!;
    }

    /// <summary>Two programs, First and Second, each adding one three times with the Counter their projects share from
    /// Shared/, and a solution of both.</summary>
    public sealed class Pair : SharedProject
    {
        /// <summary>Counter.Next's first line (from zero), where the breakpoint stops each program.</summary>
        public const int Next = 4;

        public Pair()
            : base("sessions-")
        {
            WriteTo(Folder);
            // The first builds make bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf(Path.Combine("First", "bin")));
            Directory.CreateDirectory(PathOf(Path.Combine("Second", "bin")));
        }

        public static void WriteTo(string folder)
        {
            Directory.CreateDirectory(Path.Combine(folder, "Shared"));
            File.WriteAllText(Path.Combine(folder, "Shared", "Counter.cs"),
                "public static class Counter\n{\n    public static int Next(int value)\n    {\n        int next = value + 1;\n        return next;\n    }\n}\n");
            foreach (string name in (string[])["First", "Second"])
            {
                Directory.CreateDirectory(Path.Combine(folder, name));
                File.WriteAllText(Path.Combine(folder, name, $"{name}.csproj"),
                    $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
                    + "    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n  <ItemGroup>\n"
                    + "    <Compile Include=\"../Shared/Counter.cs\" Link=\"Counter.cs\" />\n  </ItemGroup>\n</Project>\n");
                File.WriteAllText(Path.Combine(folder, name, "Program.cs"),
                    $"int total = 0;\nfor (int i = 0; i < 3; i++)\n{{\n    total = Counter.Next(total);\n}}\nConsole.WriteLine($\"{name.ToLowerInvariant()} {{total}}\");\n");
            }
            File.WriteAllText(Path.Combine(folder, "Pair.slnx"),
                "<Solution>\n  <Project Path=\"First/First.csproj\" />\n  <Project Path=\"Second/Second.csproj\" />\n</Solution>\n");
        }
    }
}
