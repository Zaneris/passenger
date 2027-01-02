using Passenger.Core;
using Passenger.Dap;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Debugging;

/// <summary>Set Next Statement through the adapter's gotoTargets and goto: a paused thread goes on from another line of
/// its method, skipping what lies between or doing it again.</summary>
[Collection(DebugSession.Collection)]
public class SetNextStatementTests(ITestOutputHelper testOutputHelper)
{
    /// <summary>The next statement skips ahead and goes back within the method, and goes to a line holding a lambda at
    /// its statement.</summary>
    [Fact]
    public async Task Set_Next_Statement_moves_within_the_method_to_a_statements_start()
    {
        await Flow.StepApartAsync<SetNextStatementTests>("the next statement skips ahead and goes back within the method", () => new SetNextStatementTests(testOutputHelper), t => t.The_next_statement_skips_ahead_and_goes_back_within_the_method());
        await Flow.StepApartAsync<SetNextStatementTests>("the next statement goes to a line holding a lambda at its statement in the method", () => new SetNextStatementTests(testOutputHelper), t => t.The_next_statement_goes_to_a_line_holding_a_lambda_at_its_statement_in_the_method());
    }

    private async Task The_next_statement_skips_ahead_and_goes_back_within_the_method()
    {
        int first = Debuggees.Line("PassengerCases", "jumps += 1;");
        int second = Debuggees.Line("PassengerCases", "jumps += 10;");
        int third = Debuggees.Line("PassengerCases", "jumps += 100;");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, "PassengerCases", first, []);
        StoppedEvent stop = await host.WaitForStoppedEvent();
        int thread = stop.ThreadId!.Value;
        Assert.Equal(first, stop.ReadStopInfo().line);

        // Past the first two additions, so only the hundred is added.
        await GoTo(host, thread, third);
        await host.StepOverAsync(thread);
        await host.WaitForStoppedEvent();
        Assert.Equal("100", await Evaluate(host, thread, "jumps"));

        // Back to the second, which then adds the ten and the hundred again.
        await GoTo(host, thread, second);
        await host.StepOverAsync(thread);
        await host.WaitForStoppedEvent();
        await host.StepOverAsync(thread);
        await host.WaitForStoppedEvent();
        Assert.Equal("210", await Evaluate(host, thread, "jumps"));

        GotoTargetsResponse elsewhere = await host.RequestAsync<GotoTargetsResponse>(DapCommands.GotoTargets,
            new GotoTargetsArguments(new DapSource { Path = Debuggees.Source("PassengerCases", "Program.cs") }, Debuggees.Line("PassengerCases", "Console.WriteLine(\"interpreter\");"), null));
        Assert.Empty(elsewhere.Targets);
    }

    /// <summary>A line holding a lambda after its statement begins is a target in the method paused in, at the statement:
    /// the thread goes back to it and on to the next line from it, never into the lambda.</summary>
    private async Task The_next_statement_goes_to_a_line_holding_a_lambda_at_its_statement_in_the_method()
    {
        const string Stepping = "SteppingConsoleApp";
        int counted = Debuggees.Line(Stepping, "int counted = numbers.Count(n => n > 2);");
        int unread = Debuggees.Line(Stepping, "IEnumerable<int> unread = numbers.Where(n => n > 3);");
        int said = Debuggees.Line(Stepping, "Console.WriteLine($\"counted {counted}\");");
        await using DebugSession host = await DebugSession.LaunchToBreakpoint(testOutputHelper, Stepping, said, []);
        int thread = (await host.WaitForStoppedEvent()).ThreadId!.Value;

        foreach ((int line, int next) in new[] { (unread, said), (counted, unread) })
        {
            StoppedEvent moved = await GoTo(host, thread, line, Stepping);
            Assert.Equal(9, moved.ReadStopInfo().column);
            Assert.EndsWith("!Queries.Run()", (await host.TopFrameAsync(thread)).Name, StringComparison.Ordinal);
            StoppedEvent stepped = await host.StepOverAsync(thread).WaitForStoppedEvent();
            Assert.Equal((StopReasons.Step, next), (stepped.Reason, stepped.ReadStopInfo().line));
        }
        Assert.Equal("3", await Evaluate(host, thread, "counted"));
    }

    /// <summary>Two threads always in the same few lines, and some that run out of sleep while the program is held, each then ending in the first
    /// moments of the next step.</summary>
    private const string Spinners = """
        using System;
        using System.Threading;

        static class Spinners
        {
            static int begun;

            static void Main()
            {
                for (int i = 0; i < 2; i++)
                {
                    new Thread(Spin) { Name = "Spinner", IsBackground = true }.Start();
                }
                while (Volatile.Read(ref begun) < 2)
                {
                    Thread.Sleep(1);
                }
                for (int round = 0; ; round++)
                {
                    for (int i = 0; i < 20; i++)
                    {
                        int ends = i;
                        new Thread(() => { Thread.Sleep(100); Thread.Sleep(ends); }) { IsBackground = true }.Start();
                    }
                    Thread.Sleep(20);
                    Console.WriteLine(round);
                }
            }

            static void Spin()
            {
                long spins = Interlocked.Increment(ref begun);
                while (true)
                {
                    spins++;
                    spins += 2;
                    if (spins % 1_000_000_007 == 0)
                        spins = Next(spins);
                }
            }

            static long Next(long from) => from + 1;
        }

        """;

    /// <summary>A thread another's stop merely caught, moved and stepped, steps from where it was put, on each .NET installed, round after round
    /// (#3833): the step is that thread's, though another runs over the same line first and threads end as it begins, which the runtime
    /// lost it over at times, the program then neither stopping nor to be paused. So it is moved twice, with another thread moved after it, and
    /// into a call chosen on the line (#4295).</summary>
    [Fact]
    public async Task A_thread_caught_by_anothers_stop_steps_from_where_it_was_moved()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Where Windows guards its threads' stacks none merely caught is moved; DebuggedChoiceTests holds both there");
        string folder = PathNames.Canonical(TestFolders.Create("moved-thread-"));
        try
        {
            string source = TestFolders.Write(folder, "Spinners.cs", Spinners);
            string[] lines = Spinners.Split('\n');
            int LineOf(string code) => Array.FindIndex(lines, line => line.Trim() == code) + 1;
            foreach (string runtime in RuntimePrograms.Installed)
            {
                RuntimePrograms.Make(runtime, "Spinners", source);
                await using DebugSession host = DebugSession.ForLaunch(testOutputHelper);
                await host.InitializeAsync().LaunchAsync(Path.Combine(folder, "Spinners.dll"), stopAtEntry: false, justMyCode: true).WaitForInitializedEvent();
                await host.BreakpointsAsync(LineOf("Console.WriteLine(round);"), source);
                await host.ConfigurationDoneAsync();
                await host.WaitForStoppedEvent();
                int[] spinners = [.. (await host.RequestAsync<ThreadsResponse>(DapCommands.Threads)).Threads.Where(t => t.Name.Contains("Spinner", StringComparison.Ordinal)).Select(t => t.Id)];
                Assert.Equal(2, spinners.Length);
                for (int round = 0; round < 8; round++)
                {
                    string told = $".NET {Path.GetFileName(runtime)}, round {round + 1}";
                    int thread = spinners[round % 2];
                    int line = LineOf(round % 4 < 2 ? "spins++;" : "spins += 2;");
                    DapStackFrame caught = await host.TopFrameAsync(thread);
                    Assert.True(caught.Name.EndsWith("!Spinners.Spin()", StringComparison.Ordinal), $"{told}: thread {thread} was caught in {caught.Name}, not in its own few lines");
                    bool intoCall = round % 4 == 3;
                    if (round % 4 == 1)
                    {
                        await GoTo(host, thread, line + 1, source: source);
                    }
                    line = intoCall ? LineOf("spins = Next(spins);") : line;
                    await GoTo(host, thread, line, source: source);
                    if (round % 4 == 2)
                    {
                        await GoTo(host, spinners[1 - (round % 2)], line, source: source);
                    }
                    Waiting.For(TimeSpan.FromMilliseconds(150), "the sleeping threads to run out of sleep while the program is held");
                    StoppedEvent stepped;
                    if (intoCall)
                    {
                        stepped = await host.Step(thread, Assert.Single(await host.StepInTargetsAsync(thread)));
                    }
                    else
                    {
                        await (round % 3 == 0 ? host.StepInAsync(thread) : host.StepOverAsync(thread));
                        stepped = await host.WaitForStoppedEvent();
                    }
                    int next = intoCall ? LineOf("static long Next(long from) => from + 1;") : line + 1;
                    Assert.True(host.EngineLog().Split("meets a breakpoint at").Length - 1 == round + 1,
                        $"{told}: the step began on a thread the runtime had merely caught, which it loses at times, the program then hanging for good");
                    Assert.True((stepped.Reason, stepped.ThreadId, stepped.ReadStopInfo().line) == (StopReasons.Step, thread, next),
                        $"{told}: the step of thread {thread} from line {line} stopped thread {stepped.ThreadId} at line {stepped.ReadStopInfo().line} for {stepped.Reason}");
                    await host.ContinueAsync();
                    Assert.Equal(StopReasons.Breakpoint, (await host.WaitForStoppedEvent()).Reason);
                }
            }
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private static async Task<StoppedEvent> GoTo(DebugSession host, int thread, int line, string debuggee = "PassengerCases", string? source = null)
    {
        GotoTargetsResponse targets = await host.RequestAsync<GotoTargetsResponse>(DapCommands.GotoTargets,
            new GotoTargetsArguments(new DapSource { Path = source ?? Debuggees.Source(debuggee, "Program.cs") }, line, null, thread));
        GotoTarget target = Assert.Single(targets.Targets);
        Assert.Equal(line, target.Line);
        await host.RequestAsync(DapCommands.Goto, new GotoArguments(thread, target.Id));
        StoppedEvent moved = await host.WaitForStoppedEvent();
        Assert.Equal(StopReasons.Goto, moved.Reason);
        Assert.Equal(line, moved.ReadStopInfo().line);
        return moved;
    }

    private static async Task<string> Evaluate(DebugSession host, int thread, string expression)
    {
        EvaluateResponse response = await host.EvaluateAsync((await host.TopFrameAsync(thread)).Id, expression);
        return response.Result;
    }
}
