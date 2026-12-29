using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What is shown and what is acted on is what the person chose at a stop: with a recorded moment shown, every value
/// is that moment's or said not to be recorded, and nothing reaches the program; with another thread chosen, a step and Set
/// Next Statement move that thread. The steps share one program (<see cref="Turning"/>). Debugged, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class DebuggedChoiceTests(DebuggedChoiceTests.Turning turning) : IClassFixture<DebuggedChoiceTests.Turning>
{
    private string Program => PathNames.Canonical(turning.PathOf("Program.cs"));

    [AvaloniaFact]
    public void A_moment_or_a_thread_chosen_is_what_is_read_and_what_is_moved()
    {
        MainWindow window = turning.Open(turning.PathOf("Program.cs"), languageServer: false);
        try
        {
            Flow.Step("over a recorded moment a hover Quick Evaluate and pins read the moment and change nothing in the program",
                () => Over_a_recorded_moment_a_hover_quick_evaluate_and_pins_read_the_moment_and_change_nothing(window));
            Flow.Step("a pin is read in the frame of the method it stands in and another method's value is never shown as its own",
                () => A_pin_is_read_in_the_frame_of_the_method_it_stands_in(window));
            Flow.Step("a step and Set Next Statement move the thread chosen in the Debug window",
                () => A_step_and_set_next_statement_move_the_thread_chosen(window));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>Stopped in Twice's second call, given 7 and 1, with its first call shown, given 2 and 3: the pair is the first
    /// call's wherever it is read, the sum, which no recording keeps, has no value, and back at the live stop each is the
    /// second call's again, a row's members with it.</summary>
    private void Over_a_recorded_moment_a_hover_quick_evaluate_and_pins_read_the_moment_and_change_nothing(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        DebugModel view = window.BottomPanel.Debug;
        PinnedValues pins = window.Debugger.Breakpoints.Pins;
        pins.Pin(Program, Line(editor, "int sum = "), "pair.A");
        pins.Pin(Program, Line(editor, "if (sum > 5)"), "sum");
        DebugSession session = StopAt(window, "sum++;");
        Ui.WaitFor(() => Pinned(window) is ["pair.A: 7", "sum: 8"], () => $"the pins read at the live stop, not {string.Join(" | ", Pinned(window))}");

        DapMoment first = Ui.Await(window.Debugger.TimelineAsync(session), "the recorded moments").Moments
            .First(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("Twice(", StringComparison.Ordinal));
        Ui.Await(window.Debugger.ShowChosenMomentAsync(session, first), "the first call shown");
        Ui.WaitFor(() => window.Debugger.MomentShown?.Index == first.Index && Row(window, "pair") is not null, "the first call's values");

        Ui.WaitFor(() => Pinned(window) is ["pair.A: 2", var sum] && !sum.Contains('8', StringComparison.Ordinal),
            () => $"the pins to show the moment's pair and no sum, where they show {string.Join(" | ", Pinned(window))}");
        Assert.Equal(LineAnnotationLook.ErrorChip, window.EditorArea.Active!.PinnedValues.Single(p => p.Line == Line(editor, "if (sum > 5)")).Look);

        VariableNode hovered = Assert.Single(DebuggerHoverTests.Hover(window, "A + pair.B").Tree.Rows);
        Assert.True((hovered.Name, hovered.Value, hovered.Settable) == ("pair.A", "2", null),
            $"With the first call shown, a hover on pair.A reads {hovered.Name} = {hovered.Value}, {(hovered.Settable is null ? "not to be set" : "to be set")}, where the call was given 2 and the program is past it");
        window.MouseMove(new Avalonia.Point(0, 0), Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the card on pair.A to go");
        VariablesList pair = DebuggerHoverTests.Hover(window, "pair.B;");
        Ui.Await(pair.Tree.Expand(pair.Tree.Rows[0]), "the hovered pair's members");
        Assert.Equal("3", DebuggerHoverTests.Member(pair, pair.Tree.Rows[0], "B")?.Value);
        // The card's rows offer what Variables' do, the moment's memory greyed as there.
        pair.SelectedItem = pair.Tree.Rows[0];
        pair.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
        Ui.Settle();
        MenuItem? viewMemory = pair.ContextMenu!.Items.OfType<MenuItem>().SingleOrDefault(item => Equals(item.Header, VariablesList.ViewMemory.Shown));
        pair.ContextMenu.Close();
        Assert.True(viewMemory is { IsEnabled: false } && Equals(ToolTip.GetTip(viewMemory), Refusals.PastMemory.Shown),
            $"View Memory on a hovered recorded value is {(viewMemory is null ? "missing" : $"{(viewMemory.IsEnabled ? "to choose" : "greyed")}, saying {ToolTip.GetTip(viewMemory) ?? "nothing"}")}");

        VariableNode Quick(string text)
        {
            int at = editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal);
            editor.Selections = SelectionSet.Single(new Selection(at, at + text.Length));
            Ui.Run(window, AppActions.QuickEvaluate);
            Ui.WaitFor(() => window.Assist.HoverValues?.Tree.Rows is [{ } row, ..] && row.Name == text, () => $"Quick Evaluate's card of {text}, not {DebuggerHoverTests.Shown(window.Assist.HoverValues)}");
            VariableNode read = window.Assist.HoverValues!.Tree.Rows[0];
            Ui.Press(window, "Escape");
            return read;
        }

        Assert.Equal("2", Quick("pair.A").Value);
        foreach (string unrecorded in (string[])["sum * 2", "pair.A + pair.B"])
        {
            VariableNode read = Quick(unrecorded);
            Assert.True(read is { Role: VariableRole.Error, Failure: not null, Reference: 0 },
                $"Quick Evaluate of {unrecorded} at a moment holding no such value reads {read.Value}, where it says why it can't");
        }

        Assert.True(window.Perform(AppActions.ShowLiveStop), $"The live stop was not shown again: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && Pinned(window) is ["pair.A: 7", "sum: 8"], () => $"the pins read at the live stop again, not {string.Join(" | ", Pinned(window))}");
        // When Did This Change? of the pair: this call was given it, the one before another; asked there again, that one; then none.
        VariablesList values = window.DebugWindow.VariablesList;
        foreach ((string given, string? said) in new[] { ("7", nameof(DebuggerWords.GivenAnother)), ("2", nameof(DebuggerWords.ChangedBetween)), ("2", null) })
        {
            int shown = window.Debugger.MomentShown?.Index ?? 0;
            values.SelectedItem = Row(window, "pair");
            Ui.ChooseFromMenu(values, ActionTitles.WhenChanged.English);
            Ui.WaitFor(() => said is null ? window.Status == DebuggerWords.NoOtherValue(Words.Verbatim("pair"), Words.Verbatim(Row(window, "pair")!.Value), first.Said.Said).Shown
                    : window.Debugger.MomentShown is { } gone && gone.Index != shown && Row(window, "pair") is not null,
                () => $"the pair's change before, where moment {window.Debugger.MomentShown?.Index} is shown ({Ui.Said(window)})");
            VariableNode changed = Row(window, "pair")!;
            Ui.Await(view.Tree.Expand(changed), "the pair's members at the moment gone to");
            Assert.True(window.Debugger.MomentShown!.Said.Format.StartsWith("Twice(", StringComparison.Ordinal)
                && view.Tree.Rows.FirstOrDefault(r => r.Parent == changed && r.Name == "A")?.Value == given && (said is null || window.Debugger.ShownPast?.Note?.Key == said),
                $"When Did This Change? went to {window.Debugger.MomentShown.Said.Format}, its pair {string.Join(", ", view.Tree.Rows.Where(r => r.Parent == changed).Select(r => $"{r.Name} = {r.Value}"))}, "
                + $"said {window.Debugger.ShownPast?.Note?.Key}, where the pair's A is {given} there ({said ?? "nowhere before it"})");
        }
        // By the action, of the expression at the caret: a local alone goes to the line that set it.
        Assert.True(window.Perform(AppActions.ShowLiveStop), $"The live stop was not shown again: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && Row(window, "pair") is not null, "the live stop's values again");
        int local = editor.Document.Snapshot.ToString().IndexOf("sum > 5", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(new Selection(local, local + 3));
        editor.Focus();
        Assert.True(window.Perform(AppActions.WhenChanged), $"When Did This Change? was refused at the code's caret: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.ShownPast?.Note?.Key == nameof(DebuggerWords.SetAtLine) && view.SelectedFrame?.Line == Line(editor, "int sum = ") + 1,
            () => $"the line that set sum, where line {view.SelectedFrame?.Line} is shown, saying {window.Debugger.ShownPast?.Note?.Key} ({Ui.Said(window)})");
        Assert.True(window.Perform(AppActions.ShowLiveStop), $"The live stop was not shown again: {Ui.Said(window)}");
        Ui.WaitFor(() => window.Debugger.MomentShown is null && Pinned(window) is ["pair.A: 7", "sum: 8"], () => $"the pins read at the live stop once more, not {string.Join(" | ", Pinned(window))}");

        VariableNode live = Row(window, "pair")!;
        Ui.Await(view.Tree.Expand(live), "the live pair's members");
        Assert.True(view.Tree.Rows.FirstOrDefault(r => r.Parent == live && r.Name == "A")?.Value == "7",
            $"The live stop's pair opens into {string.Join(", ", view.Tree.Rows.Where(r => r.Parent == live).Select(r => $"{r.Name} = {r.Value}"))}, where its A is 7");
        pins.Clear();
        End(window);
    }

    /// <summary>Stopped in Twice, whose sum is 8: a pin of Thrice's own sum, which no frame of the stop runs, shows no value, and one
    /// of Main's first, whose frame is below the one chosen, Main's.</summary>
    private void A_pin_is_read_in_the_frame_of_the_method_it_stands_in(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        PinnedValues pins = window.Debugger.Breakpoints.Pins;
        pins.Pin(Program, Line(editor, "Console.WriteLine(first + second);"), "first");
        pins.Pin(Program, Line(editor, "int sum = "), "sum");
        pins.Pin(Program, Line(editor, "return sum + pair.A;"), "sum");
        StopAt(window, "sum++;");
        Ui.WaitFor(() => Pinned(window) is ["first: 10", "sum: 8", var thrice] && thrice == InlineValues.Said("sum", DebuggingWords.PinOutOfReach).English,
            () => $"first read in Main's frame, Twice's sum in its own and Thrice's in none, where the pins show {string.Join(" | ", Pinned(window))}");
        pins.Clear();
        End(window);
    }

    /// <summary>Stopped on the main thread, Set Next Statement moves the thread that spins once it is chosen, or says why it can't
    /// where Windows would end the program for it (its shadow stacks on), and moves it once it has stepped, everywhere; a step
    /// moves the worker once that is chosen, which was asleep: the stop is then that thread's, shown and marked as its own.</summary>
    private void A_step_and_set_next_statement_move_the_thread_chosen(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        DebugModel view = window.BottomPanel.Debug;
        DebugSession session = StopAt(window, "Console.WriteLine(first + second);");
        int main = session.StoppedThread!.Value;

        int spinner = Choose(window, "Spinner", "Turns.Spin");
        Button stepBack = window.DebugWindow.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.StepBack);
        Assert.True(window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Key == nameof(Refusals.StepBackOfStoppedThread) && !stepBack.IsEnabled,
            $"With the spinning thread chosen Step Back says {window.Actions.WhyNot(AppActions.StepBack, window.Actions.Context())?.Shown ?? "nothing"}, its button {(stepBack.IsEnabled ? "to press" : "greyed")}, "
            + "though the recording it goes through is the main thread's");
        Ui.WaitFor(() => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint && m.Line >= Line(editor, "long spins = 0;") && m.Line <= Line(editor, "spins++;") + 1),
            () => $"the execution point marked where the chosen thread goes on, not at {string.Join(", ", editor.LineMarks.Select(m => $"{m.Kind} {m.Line + 1}"))}");
        bool? guarded = OperatingSystem.IsWindows() ? Kernel32.HasShadowStacks(Ui.Await(session.ProcessStarted, "the program's process id")) : false;
        string last = "the program stopped";
        string Told() => $"after {last}, shadow stacks {guarded switch { true => "on", false => "off", null => "untold" }}: {Ui.Said(window)}";
        void Move()
        {
            last = "Set Next Statement on the spinning thread";
            editor.GoTo(new TextPosition(Line(editor, "long spins = 0;"), 0));
            Ui.Run(window, AppActions.SetNextStatement);
        }

        void Moved() => Ui.WaitFor(() => session.StoppedThread == spinner && view.SelectedFrame?.Line == Line(editor, "long spins = 0;") + 1,
            () => $"the spinning thread moved to its first line, where thread {session.StoppedThread} is at line {view.SelectedFrame?.Line} ({Told()})");

        void Step(string thread)
        {
            last = $"a step of the {thread} thread, begun after {last}";
            int stops = session.Stops;
            Assert.True(window.Perform(AppActions.StepOver), $"Step Over did not run ({Told()})");
            Ui.WaitFor(() => session.State == DebugState.Ended || (session.State == DebugState.Paused && session.Stops > stops && window.Debugger.HasRead(session)), () => $"the step's stop ({Told()})");
            Assert.True(session.State == DebugState.Paused && session.StopReason == StopReasons.Step, $"The {thread} thread's step ended {session.State} for {session.StopReason} ({Told()})");
        }

        // Caught by another thread's stop, or a pause, at no breakpoint or step of its own.
        void MoveCaught()
        {
            int? stopped = session.StoppedThread;
            Move();
            if (guarded == false)
            {
                Moved();
                return;
            }
            Words why = DebuggerWords.CannotGoOnThere(DebuggerWords.StackGuarded);
            Ui.WaitFor(() => window.Status?.Contains(why.Shown, StringComparison.Ordinal) == true, () => $"why the spinning thread is not moved ({Told()})");
            Assert.True(session.StoppedThread == stopped, $"Set Next Statement refused left thread {session.StoppedThread} stopped, not {stopped} ({Told()})");
        }

        MoveCaught();
        Step("spinning");
        Assert.True(session.StoppedThread == spinner, $"A step with the spinning thread {spinner} chosen stopped thread {session.StoppedThread} ({Told()})");
        Move();
        Moved();

        int worker = Choose(window, "Worker", "Turns.Work");
        Step("sleeping");
        Assert.True(session.StoppedThread == worker && view.SelectedFrame?.Name.Contains("Work", StringComparison.Ordinal) == true,
            $"A step with the worker {worker} chosen stopped thread {session.StoppedThread} in {view.SelectedFrame?.Name}, where the main thread is {main}");

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => session.State == DebugState.Running, () => $"the program to run on ({Told()})");
        Ui.Run(window, AppActions.Pause);
        last = "a pause";
        Ui.WaitFor(() => session.State == DebugState.Paused && window.Debugger.HasRead(session), () => $"the pause ({Told()})");
        Choose(window, "Spinner", "Turns.Spin");
        MoveCaught();
        Step("spinning");

        // Inside a native call it makes itself, where the runtime moves nothing and answers as though it had.
        Choose(window, "Caller", "Turns.Call");
        int waits = Line(editor, OperatingSystem.IsWindows() ? "Sleep(100_000_000);" : "Wait(100_000);");
        int? held = session.StoppedThread;
        last = "Set Next Statement on the thread inside a native call";
        editor.GoTo(new TextPosition(Line(editor, "int calls = 0;"), 0));
        Ui.Run(window, AppActions.SetNextStatement);
        Ui.WaitFor(() => window.Status?.Contains(DebuggerWords.CannotGoOnThere(string.Empty).Shown, StringComparison.Ordinal) == true, () => $"why the thread inside a native call is not moved ({Told()})");
        Assert.True(session.StoppedThread == held && view.SelectedFrame?.Line == waits + 1, $"The thread inside a native call is shown at line {view.SelectedFrame?.Line}, not its call's, {waits + 1} ({Told()})");
        End(window);
    }

    /// <summary>Chooses a thread by its name in the Debug window, its frames shown, the method it runs among them; its id.</summary>
    private static int Choose(MainWindow window, string name, string method)
    {
        window.ShowToolWindow(ToolWindowIds.Debug);
        Ui.Settle();
        DebugModel view = window.BottomPanel.Debug;
        ComboBox threads = window.DebugWindow.GetVisualDescendants().OfType<ComboBox>().First(c => ReferenceEquals(c.ItemsSource, view.Threads));
        DapThread chosen = view.Threads.Single(t => t.Name == name);
        threads.SelectedItem = chosen;
        Ui.WaitFor(() => view.Frames.Any(f => f.Name.Contains(method, StringComparison.Ordinal)), $"{name}'s frames");
        return chosen.Id;
    }

    /// <summary>The program debugged to a breakpoint on a line, its stop read.</summary>
    private DebugSession StopAt(MainWindow window, string code)
    {
        window.Debugger.Breakpoints.Toggle(Program, Line(window.EditorArea.CodeEditor, code));
        Ui.Run(window, AppActions.Debug);
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } paused && window.Debugger.HasRead(paused) && window.BottomPanel.Debug.Tree.Rows.Count > 0,
            () => $"the stop at {code} ({Ui.Said(window)})", TimeSpan.FromMinutes(2));
        return window.Debugger.Session!;
    }

    private static void End(MainWindow window)
    {
        window.Debugger.Breakpoints.Clear();
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
    }

    private static int Line(CodeEditor editor, string code)
    {
        TextSnapshot text = editor.Document.Snapshot;
        return text.GetLineFromOffset(text.ToString().IndexOf(code, StringComparison.Ordinal));
    }

    private static List<string> Pinned(MainWindow window) => [.. window.EditorArea.Active!.PinnedValues.OrderBy(p => p.Line).Select(p => p.Text.English)];

    private static VariableNode? Row(MainWindow window, string name) => window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Name == name);

    /// <summary>A program calling Twice with two pairs, whose second call alone reaches its sum++, then running three threads
    /// beside its main one: Worker, asleep most of the time, Spinner, always in its own code, and Caller, inside a native call.</summary>
    public sealed class Turning : SharedProject
    {
        public Turning()
            : base("turning-")
        {
            File.WriteAllText(PathOf("Turning.csproj"), TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
            File.WriteAllText(PathOf("Program.cs"), """
                int first = Twice(new Pair(2, 3));
                int second = Twice(new Pair(7, 1));
                Turns turns = new();
                new Thread(turns.Work) { Name = "Worker", IsBackground = true }.Start();
                new Thread(turns.Spin) { Name = "Spinner", IsBackground = true }.Start();
                new Thread(turns.Call) { Name = "Caller", IsBackground = true }.Start();
                while (turns.Count < 2 || !turns.Spins || !turns.Calls)
                {
                    Thread.Sleep(1);
                }
                Console.WriteLine(first + second);
                Thread.Sleep(Timeout.Infinite);

                static int Twice(Pair pair)
                {
                    int sum = pair.A + pair.B;
                    if (sum > 5)
                    {
                        sum++;
                    }
                    return sum * 2;
                }

                static int Thrice(Pair pair)
                {
                    int sum = pair.A * 2;
                    return sum + pair.A;
                }

                sealed record Pair(int A, int B);

                sealed class Turns
                {
                    public volatile int Count;
                    public volatile bool Spins;
                    public volatile bool Calls;

                    public void Call()
                    {
                        int calls = 0;
                        while (true)
                        {
                            calls++;
                            Calls = true;
                            if (OperatingSystem.IsWindows())
                            {
                                Sleep(100_000_000);
                            }
                            else
                            {
                                Wait(100_000);
                            }
                        }
                    }

                    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "sleep")]
                    private static extern uint Wait(uint seconds);

                    [System.Runtime.InteropServices.DllImport("kernel32")]
                    private static extern void Sleep(uint milliseconds);

                    public void Work()
                    {
                        while (true)
                        {
                            int before = Count;
                            Thread.Sleep(20);
                            Count = before + 1;
                        }
                    }

                    public void Spin()
                    {
                        long spins = 0;
                        while (true)
                        {
                            Spins = true;
                            spins++;
                        }
                    }
                }

                """);
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }
    }
}
