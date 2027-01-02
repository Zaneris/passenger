using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>Smart Step Into: the calls of the line a thread stopped at, in the order they run, each placed where it is
/// written, and a step straight into the one chosen, lambdas, awaited async methods and iterators included.</summary>
[Collection(DebugSession.Collection)]
public class SmartStepIntoTests(ITestOutputHelper testOutputHelper)
{
    private const string Stepping = "SteppingConsoleApp";

    private static int Line(string code) => Debuggees.Line(Stepping, code);

    /// <summary>The calls of a line are listed in the order they run and the one chosen is stepped into, the second of
    /// two calls of one method too; a lambda on the line is stepped into when what it is handed to runs it; an awaited
    /// async method is stepped into at its first line; an iterator, by Step Into too, where what the line hands it to reads it.</summary>
    [Fact]
    public Task Smart_Step_Into_lists_a_lines_calls_in_the_order_they_run_and_steps_into_the_one_chosen() => Flow.ApartAllAsync(4, () => new SmartStepIntoTests(testOutputHelper),
        ("the calls of a line are listed in the order they run and the one chosen is stepped into", t => t.The_calls_of_a_line_are_listed_in_the_order_they_run_and_the_one_chosen_is_stepped_into()),
        ("of two calls of the same method the second chosen is the one stepped into", t => t.Of_two_calls_of_the_same_method_the_second_chosen_is_the_one_stepped_into()),
        ("a lambda on the line is stepped into when what it is handed to runs it", t => t.A_lambda_on_the_line_is_stepped_into_when_what_it_is_handed_to_runs_it()),
        ("an awaited async method is stepped into at its first line", t => t.An_awaited_async_method_is_stepped_into_at_its_first_line()),
        ("an iterator is stepped into at its first line by Step Into and by Smart Step Into", t => t.An_iterator_is_stepped_into_at_its_first_line_by_Step_Into_and_by_Smart_Step_Into()));

    private async Task The_calls_of_a_line_are_listed_in_the_order_they_run_and_the_one_chosen_is_stepped_into()
    {
        const string code = "int nested = Outer(Inner());";
        int line = Line(code);
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, Stepping, line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        int thread = stop.ThreadId!.Value;

        IReadOnlyList<StepInTarget> targets = await host.StepInTargetsAsync(thread);
        Assert.Equal(["Inner()", "Outer(int)"], targets.Select(t => t.Label));
        string text = File.ReadAllLines(Debuggees.Source(Stepping, "Program.cs"))[line - 1];
        Assert.Equal((line, text.IndexOf("Inner", StringComparison.Ordinal) + 1, line, text.IndexOf("Inner", StringComparison.Ordinal) + 6),
            (targets[0].Line, targets[0].Column, targets[0].EndLine, targets[0].EndColumn));
        Assert.Equal(text.IndexOf("Outer", StringComparison.Ordinal) + 1, targets[1].Column);

        // Inner has run by then, so Outer is given what it returned.
        stop = await host.Step(thread, targets[1]);
        Assert.Equal((StopReasons.Step, Line("static int Outer(int value)") + 1), (stop.Reason, stop.ReadStopInfo().line));
        Assert.Contains("Outer", (await host.TopFrameAsync(thread)).Name, StringComparison.Ordinal);
        Assert.Equal("20", Assert.Single(await host.LocalsAsync(stop), v => v.Name == "value").Value);
    }

    private async Task Of_two_calls_of_the_same_method_the_second_chosen_is_the_one_stepped_into()
    {
        int line = Line("int sum = Add(Add(1, 2), 3);");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, Stepping, line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        int thread = stop.ThreadId!.Value;

        IReadOnlyList<StepInTarget> targets = await host.StepInTargetsAsync(thread);
        Assert.Equal(["Add(int, int)", "Add(int, int)"], targets.Select(t => t.Label));
        Assert.True(targets[0].Column > targets[1].Column, "The inner call, which runs first, was not listed first");
        stop = await host.Step(thread, targets[1]);
        List<DapVariable> locals = await host.LocalsAsync(stop);
        Assert.Equal(("3", "3"), (Assert.Single(locals, v => v.Name == "a").Value, Assert.Single(locals, v => v.Name == "b").Value));
    }

    private async Task A_lambda_on_the_line_is_stepped_into_when_what_it_is_handed_to_runs_it()
    {
        const string code = "int[] doubled = [.. Numbers().Select(n => Twice(n))];";
        int line = Line(code);
        int column = File.ReadAllLines(Debuggees.Source(Stepping, "Program.cs"))[line - 1].IndexOf(code, StringComparison.Ordinal) + 1;
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, Stepping, line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        Assert.Equal((line, column), (stop.ReadStopInfo().line, stop.ReadStopInfo().column));
        int thread = stop.ThreadId!.Value;

        // Select is the framework's, so only the lambda's body is offered.
        IReadOnlyList<StepInTarget> targets = await host.StepInTargetsAsync(thread);
        Assert.Equal(["Numbers()", "n => Twice(n)"], targets.Select(t => t.Label));
        stop = await host.Step(thread, targets[1]);
        Assert.Equal((StopReasons.Step, line), (stop.Reason, stop.ReadStopInfo().line));
        Assert.EndsWith("!Lambdas.Run.lambda(int n)", (await host.TopFrameAsync(thread)).Name, StringComparison.Ordinal);
        Assert.Equal("1", Assert.Single(await host.LocalsAsync(stop), v => v.Name == "n").Value);
    }

    private async Task An_awaited_async_method_is_stepped_into_at_its_first_line()
    {
        int line = Line("int computed = await ComputeAsync(Seed());");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, Stepping, line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        int thread = stop.ThreadId!.Value;

        IReadOnlyList<StepInTarget> targets = await host.StepInTargetsAsync(thread);
        Assert.Equal(["Seed()", "ComputeAsync(int)"], targets.Select(t => t.Label));
        stop = await host.Step(thread, targets[1]);
        Assert.Equal((StopReasons.Step, Line("static async Task<int> ComputeAsync(int value)") + 1), (stop.Reason, stop.ReadStopInfo().line));
        Assert.Equal("4", Assert.Single(await host.LocalsAsync(stop), v => v.Name == "value").Value);
    }

    /// <summary>A line handing an iterator to LINQ, whose call of it returns before its body runs, the body run by ToList:
    /// Step Into, and Smart Step Into with the iterator chosen, each stop at its first line, never back on the line after
    /// the call returns, nor past the line (#2670).</summary>
    private async Task An_iterator_is_stepped_into_at_its_first_line_by_Step_Into_and_by_Smart_Step_Into()
    {
        int line = Line("List<int> squared = Counted(3).Select(n => n * n).ToList();");
        int body = Line("private static IEnumerable<int> Counted(int count)") + 1;
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, Stepping, line, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        int thread = stop.ThreadId!.Value;

        stop = await host.StepInAsync(thread).WaitForStoppedEvent();
        Assert.True((stop.Reason, stop.ReadStopInfo().line) == (StopReasons.Step, body),
            $"Step Into stopped for {stop.Reason} at line {stop.ReadStopInfo().line}, not in the iterator at line {body}: a person presses it again to go in");
        Assert.Equal("3", Assert.Single(await host.LocalsAsync(stop), v => v.Name == "count").Value);

        // The line's second round, its breakpoint hit again.
        stop = await host.ContinueAsync().WaitForStoppedEvent();
        Assert.Equal((StopReasons.Breakpoint, line), (stop.Reason, stop.ReadStopInfo().line));
        IReadOnlyList<StepInTarget> targets = await host.StepInTargetsAsync(thread);
        Assert.Equal(["Counted(int)", "n => n * n"], targets.Select(t => t.Label));
        stop = await host.Step(thread, targets[0]);
        Assert.True((stop.Reason, stop.ReadStopInfo().line) == (StopReasons.Step, body),
            $"Smart Step Into of the iterator stopped for {stop.Reason} at line {stop.ReadStopInfo().line}, not at its first line {body}: the call chosen was stepped over");
    }
}

internal static class SmartStepIntoRequests
{
    /// <summary>The calls of the line a thread stands on that it can step into, in the order they run.</summary>
    public static async Task<IReadOnlyList<StepInTarget>> StepInTargetsAsync(this DebugSession host, int thread) =>
        (await host.RequestAsync<StepInTargetsResponse>(DapCommands.StepInTargets, new StepInTargetsArguments((await host.TopFrameAsync(thread)).Id))).Targets;

    /// <summary>Smart Step Into's step: straight into a target, and the stop it comes to.</summary>
    public static async Task<StoppedEvent> Step(this DebugSession host, int thread, StepInTarget target)
    {
        await host.RequestAsync(DapCommands.StepIn, new StepInArguments(thread, target.Id));
        return await host.WaitForStoppedEvent();
    }
}
