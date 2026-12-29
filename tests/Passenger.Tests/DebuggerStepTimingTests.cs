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

/// <summary>The wall-clock timing checks of the classes on <see cref="DebuggerRig"/>, kept in <see cref="Alone"/> so
/// parallel test processes cannot stretch their latency or hold-duration assertions.</summary>
[Collection(Alone.Name)]
[AboutMacOS("exercises debugger step-over latency and conditional breakpoint recording bounds on macOS")]
public sealed class DebuggerStepTimingTests : IClassFixture<DebuggerRig.Sum>, IClassFixture<DebuggerRig.Cases>
{
    private readonly DebuggerRig.Sum sum;
    private readonly DebuggerRig.Cases cases;

    public DebuggerStepTimingTests(DebuggerRig.Sum sum, DebuggerRig.Cases cases)
    {
        this.sum = sum;
        this.cases = cases;
    }

    /// <summary>Stepping over a line on a quiet machine stops and lists locals within the scaled one-second bound.</summary>
    [AvaloniaFact]
    public void Step_over_stops_and_lists_locals_within_its_latency_bound()
    {
        sum.Reset();
        MainWindow window = sum.Open("Program.cs", languageServer: false);
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(4, 1));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.Debug);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, "the first stop", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "i" && r.Value == "1"), "locals at first stop");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "i" && r.Value == "2"), "the second stop");

            Ui.Run(window, AppActions.StepOver);
            Ui.WaitFor(() => editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint && m.Line != 3), "the step");
            Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "total" && r.Value == "3"), "the values after the step");
            Assert.True(window.Debugger.LastStopTimes is { Asked: "step over", ToStop: { } stepped, Frames: var framed, Locals: var listed }
                && stepped + listed < TimeSpan.FromSeconds(1).Scaled() && framed <= listed,
                $"The step's stop took too long to show, or was not timed: {window.Debugger.LastStopTimes}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Price and Cost do the same eight times, each asking Is, Price held by its breakpoint's condition, which takes
    /// 50 ms and asks Is too, until the eighth stops: Price's calls took the program less than its holds, marked held, Cost's
    /// none; Is lists the program's own fifteen calls, none of the condition's; the moments before the stop were that long before
    /// it as the program ran, as the step back's banner says; and the stop's line says how long the program ran of its own, the
    /// holds left out.</summary>
    [AvaloniaFact]
    public void A_conditional_breakpoint_in_a_recorded_method_leaves_its_calls_times_and_how_long_before_the_stop_a_moment_was_the_programs_own()
    {
        MainWindow window = Ui.OpenFolder(cases.Folder, languageServer: false, autosaves: false);
        try
        {
            string file = DebuggerRig.SelectCase(cases, window, "cond-recorded", "CondRecorded.cs", callsAlone: true);
            int priceLine = DebuggerRig.LineIn(file, "decimal Price(Order order)");
            int costLine = DebuggerRig.LineIn(file, "decimal Cost(Order order)");
            int priceIf = DebuggerRig.LineIn(file, "if (order.Quantity > 30 || order.Is(0))");
            int isLine = DebuggerRig.LineIn(file, "public bool Is(int id)");
            // A condition that takes its time, held far longer than the breakpoint's trap and continue, which no hold times, take.
            window.Debugger.Breakpoints.SetCondition(window.Debugger.Breakpoints.Set(file, priceIf), "order.After(50) && order.Is(8)", null);
            DebuggerRig.StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebuggerRig.WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == priceIf + 1
                && DebuggerRig.Value(window, "order")?.Contains("Id = 8", StringComparison.Ordinal) == true, "the stop in Price's eighth call");
            DebugView view = window.DebugWindow;
            CodeEditor code = window.EditorArea.CodeEditor;
            // The stop's line says how long the program ran of its own, the debugger's holds for the condition left out.
            Ui.WaitFor(() => code.LineAnnotations.Any(a => a.Line == priceIf && a.Look == LineAnnotationLook.Chip), "the stop's line to say how long the program ran");
            LineAnnotation chip = code.LineAnnotations.First(a => a.Line == priceIf && a.Look == LineAnnotationLook.Chip);
            Assert.True(window.Debugger.Session!.Ran is { Own: true, SinceStart: true, Held: { } condition } run && condition > TimeSpan.Zero
                && chip.Text.English == DebuggingWords.TimeToStop(Durations.Words(run.Time)).English,
                $"The stop's line says {chip.Text.English} of {window.Debugger.Session.Ran}, where it says how long the program ran of its own since debugging began, "
                + "the time the debugger held it for the condition left out");
            List<CallRow> Rows() => [.. view.CallsList.Items.OfType<CallRow>().Where(r => r.Call is not null)];
            Ui.Click(view.TimelineViews[TimelineShows.Calls]);
            // Is lists the program's own calls, Cost's eight and Price's seven, none the condition made while the debugger held it.
            code.GoTo(new TextPosition(isLine, DebuggerRig.ColumnIn(file, isLine, "Is(")));
            Ui.WaitFor(() => Rows().Count > 0 && view.TimelineWords?.EndsWith("Is", StringComparison.Ordinal) == true,
                () => $"This Method at Is to list its calls, where it lists {Rows().Count} under {view.TimelineWords}");
            Assert.True(Rows().Count == 15 && Rows().All(r => r.Call!.Held == 0),
                $"Is lists {Rows().Count} calls held {string.Join(", ", Rows().Select(r => r.Call!.Held))} ms under {view.TimelineWords}, where the program called it 15 times "
                + "itself, never held, and the condition's calls while the debugger held the program are none of the program's");
            code.GoTo(new TextPosition(costLine + 2, 8));
            Ui.WaitFor(() => Rows().Count == 8 && view.TimelineWords == "8 calls of Cost", () => $"This Method at Cost to list its eight calls, where it lists {Rows().Count} under {view.TimelineWords}");
            List<DapCall> costs = [.. Rows().Select(r => r.Call!)];
            Assert.True(costs.All(c => c.Ended == DapCallEnds.Returned && c.Milliseconds is not null && c.Held == 0),
                $"Cost's calls ended {string.Join(", ", costs.Select(c => $"{c.Ended} in {c.Milliseconds} ms held {c.Held} ms"))}, where each returned, no breakpoint of its own holding it");
            double slowest = costs.Max(c => c.Milliseconds!.Value);
            code.GoTo(new TextPosition(priceLine + 2, 8));
            Ui.WaitFor(() => Rows().Count == 8 && view.TimelineWords == "8 calls of Price", () => $"This Method at Price to list its eight calls, where it lists {Rows().Count} under {view.TimelineWords}");
            List<CallRow> prices = Rows();
            foreach (CallRow row in prices.Take(7))
            {
                DapCall call = row.Call!;
                Assert.True(call.Ended == DapCallEnds.Returned && call.Held > 0 && call.Milliseconds < call.Held,
                    $"Price's call {call.Moment.Said.Format} {call.Ended}, taking {call.Milliseconds} ms of its own with {call.Held} ms held left out, where it took less than "
                    + $"its hold, Cost's slowest taking {slowest} ms: the time the debugger held the program for its condition counts as Price's");
                RowIcon? mark = Ui.Row(view.CallsList, row).GetVisualDescendants().OfType<RowIcon>().FirstOrDefault(icon => icon.DataKey == IconKeys.Pause);
                string tip = ToolWindowWords.CallHeldTip(Durations.Words(TimeSpan.FromMilliseconds(call.Milliseconds!.Value)), Durations.Words(TimeSpan.FromMilliseconds(call.Held))).Shown;
                Assert.True(mark is { IsVisible: true, Parent.Parent: Grid marked } && Equals(ToolTip.GetTip(marked), tip),
                    $"Price's call {call.Moment.Said.Format}, held {call.Held} ms, is {(mark?.IsVisible == true ? "marked" : "unmarked")} with the tip {(mark?.Parent?.Parent is Grid at ? ToolTip.GetTip(at) : null) ?? "none"}, "
                    + $"where it is marked held with the tip {tip}");
            }
            Assert.Equal(DapCallEnds.Running, prices[^1].Call!.Ended);
            TextBlock running = Ui.Row(view.CallsList, prices[^1]).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == ToolWindowWords.CallRunning.Shown);
            Assert.False(running.Classes.Contains(StyleClasses.Code), $"The call running at the stop says '{running.Text}' in the code's face, where words are the window's face and only values are code");
            // Before the stop: Price's eighth call a moment before, Cost's first by what the program ran since, every hold left out.
            Ui.Click(view.TimelineViews[TimelineShows.Moments]);
            Ui.WaitFor(() => debug.TimelineRead is { Stopped: not null } && debug.Moments.Count > 0, "the stop's timeline read");
            double stopped = debug.TimelineRead!.Stopped!.Value;
            DapMoment newest = debug.Moments[^1];
            DapMoment first = debug.Moments.First(m => m.Kind == DapMomentKinds.Call && m.Said.Format.StartsWith("Cost(", StringComparison.Ordinal));
            double held = prices.Take(7).Sum(r => r.Call!.Held);
            double ran = costs.Sum(c => c.Milliseconds!.Value) + prices.Take(7).Sum(r => r.Call!.Milliseconds!.Value);
            Assert.True(newest.Said.Format.StartsWith("Price(Order { Id = 8", StringComparison.Ordinal)
                && newest.Before(stopped).TotalMilliseconds <= slowest + prices[^2].Call!.Held / 2,
                $"The newest moment, {newest.Said.Format}, was {newest.Before(stopped).TotalMilliseconds} ms before the stop, where Price's eighth call was within half "
                + $"its seventh's hold, {prices[^2].Call!.Held} ms, of Cost's slowest call: the condition's hold of the stop counts as the program's");
            Assert.True(first.Before(stopped).TotalMilliseconds <= ran + held / 2,
                $"Cost's first call was {first.Before(stopped).TotalMilliseconds} ms before the stop, where the calls after it ran {ran} ms of the program's own and the debugger "
                + $"held it {held} ms more, left out");
            // The step back's banner says how long before the stop Price's start was, as the Timeline does, and that nothing came between.
            Assert.True(window.Perform(AppActions.StepBack), $"Step Back did not run: {Ui.Said(window)}");
            Ui.WaitFor(() => window.Debugger.MomentShown?.Index == newest.Index, "Price's eighth call shown as a past stop");
            Banner past = view.GetVisualDescendants().OfType<Banner>().Single(b => b.Said?.StartsWith("Moment ", StringComparison.Ordinal) == true);
            Assert.EndsWith($" · {Durations.Words(newest.Before(stopped)).Shown} before the stop · {DebuggingWords.NothingCalledBeforeStop($"CondRecorded.cs:{priceIf + 1}").Shown}", past.Said,
                StringComparison.Ordinal);
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        }
        finally
        {
            window.Close();
        }
    }
}
