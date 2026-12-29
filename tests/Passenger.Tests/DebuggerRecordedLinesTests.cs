using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.Tests;

/// <summary>Step Back and Step Forward go line by line through what a recorded call did, its locals as they were at each, into the
/// calls its lines made and out of them, and When Did This Change? goes to the line that set a local. Debugged, so run alone in
/// its process.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS(DebuggerRig.OnMacOS)]
public sealed class DebuggerRecordedLinesTests : DebuggerRig, IClassFixture<DebuggerRig.Fixtures>, IClassFixture<RestoredFolders>
{
    public DebuggerRecordedLinesTests(Fixtures shared, RestoredFolders restored)
        : base(shared, restored)
    {
    }

    [AvaloniaFact]
    public void Steps_back_and_forward_go_line_by_line_with_each_lines_locals_and_a_locals_change_is_the_line_that_made_it()
    {
        Write("Program.cs", "int total = 0;\nfor (int i = 1; i <= 3; i++)\n{\n    int price = Price(i);\n    total += price;\n}\nConsole.WriteLine(total);\n"
            + "int Price(int quantity)\n{\n    int whole = quantity * 10;\n    return whole + 1;\n}\n");
        MainWindow window = Open();
        window.Debugger.Breakpoints.Toggle(Program, 6);
        StartDebugging(window);
        DebugModel debug = window.BottomPanel.Debug;
        WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.FirstOrDefault()?.Line == 7, "the stop after the loop");

        // The loop's last test and its step, then its last turn, line by line.
        Went(AppActions.StepBack, 2);
        Went(AppActions.StepBack, 2);
        Went(AppActions.StepBack, 6, ("total", "63"), ("i", "3"));
        Went(AppActions.StepBack, 5, ("total", "32"), ("price", "31"), ("i", "3"));
        Went(AppActions.StepBack, 4, ("total", "32"), ("i", "3"));
        Went(AppActions.StepInto, 9, ("quantity", "3"));
        Went(AppActions.StepOver, 10, ("quantity", "3"));
        Went(AppActions.StepOver, 11, ("whole", "30"));
        Went(AppActions.StepOut, 4, ("Price() returned", "31"));
        Went(AppActions.StepOver, 5, ("total", "32"), ("price", "31"));
        Went(AppActions.StepOver, 6, ("total", "63"));

        // From the live stop, a local goes to the line that last set it, and from there to the one before.
        Ui.Await(window.Debugger.BackToLiveAsync(), "the live stop to be shown again");
        Ui.Settle();
        Assert.Null(window.Debugger.MomentShown);
        Changed("total", 5, "32", nameof(DebuggerWords.ChangedAtLine));
        Changed("total", 5, "11", nameof(DebuggerWords.ChangedAtLine));
        window.Close();

        void Went(string action, int line, params (string Name, string Value)[] values)
        {
            Assert.True(window.Perform(action), $"{action} did not run: {Ui.Said(window)}");
            Ui.Settle();
            Assert.True(debug.SelectedFrame?.Line == line && values.All(each => Value(window, each.Name) == each.Value),
                $"{action} went to line {debug.SelectedFrame?.Line} with {string.Join(", ", values.Select(each => $"{each.Name} = {Value(window, each.Name)}"))}, "
                + $"where it goes to line {line} with {string.Join(", ", values.Select(each => $"{each.Name} = {each.Value}"))}. {window.Debugger.ShownPast?.Said.English}");
        }

        void Changed(string name, int line, string was, string said)
        {
            Ui.Await(window.Debugger.SaidWhenChangedAsync(name), $"the line that last changed {name} to be shown");
            Ui.Settle();
            Assert.True(debug.SelectedFrame?.Line == line && Value(window, name) == was && window.Debugger.ShownPast?.Note?.Key == said,
                $"{name} is said to have changed at line {debug.SelectedFrame?.Line}, where it was {Value(window, name)}, saying {window.Debugger.ShownPast?.Note?.English ?? Ui.Said(window)}: "
                + $"line {line} changed it, from {was}");
        }
    }
}
