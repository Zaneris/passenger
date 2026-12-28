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
/// is that moment's or said not to be recorded, and nothing reaches the program. The steps share one program (<see cref="Turning"/>). Debugged, so run alone.</summary>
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
        VariableNode live = Row(window, "pair")!;
        Ui.Await(view.Tree.Expand(live), "the live pair's members");
        Assert.True(view.Tree.Rows.FirstOrDefault(r => r.Parent == live && r.Name == "A")?.Value == "7",
            $"The live stop's pair opens into {string.Join(", ", view.Tree.Rows.Where(r => r.Parent == live).Select(r => $"{r.Name} = {r.Value}"))}, where its A is 7");
        pins.Clear();
        End(window);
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

    /// <summary>A program calling Twice with two pairs, whose second call alone reaches its sum++, then running two threads
    /// beside its main one: Worker, asleep most of the time, and Spinner, always in its own code.</summary>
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
                while (turns.Count < 2 || !turns.Spins)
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

                sealed record Pair(int A, int B);

                sealed class Turns
                {
                    public volatile int Count;
                    public volatile bool Spins;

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
