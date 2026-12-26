using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>A trace's async operations are read within a room, as a heap's are: past it the record keeps the longest runs
/// and awaits, every one kept at least as long as every one left out, counts what it left out and why, and never holds
/// more than its room however long the trace; an await whose run it left out keeps the run's method.
/// A run still going as the trace ends awaits what it told it did, and a delay, which awaits nothing, nothing.</summary>
public sealed class AsyncRoomTests
{
    private const int Loop = 1;
    private const int Children = 2_000;

    [Fact]
    public void A_record_past_its_room_keeps_the_longest_runs_and_awaits_within_it_and_counts_the_rest() => Cases.All(
        ("a loop awaiting two thousand runs of every length keeps the longest within 64 KB, the rest counted", () =>
        {
            (List<Action<AsyncRecord.Building>> events, double[] lengths, double endMs) = LoopAwaitingChildren(new Random(2977));
            AsyncRecord whole = Read(events, long.MaxValue, endMs, out _);
            AsyncRecord cut = Read(events, 64 * 1024, endMs, out long most);

            Assert.True(whole.Cut is null && whole.Runs.Count == Children + 1, $"Within its room the record left out {whole.Cut} of {Children + 1} runs");
            Assert.True(most <= 64 * 1024, $"The record held {most:N0} bytes at its most, past its room of 64 KB: a long recording's read grows without bound");
            AsyncCut said = cut.Cut ?? throw new Xunit.Sdk.XunitException("A record past its room says nothing of what it left out");
            int longer = lengths.Count(l => l >= said.ShorterThanMs);
            AsyncNode children = cut.Within(0, endMs).Single(n => n.Method?.Name == "Child");
            Assert.True(longer > 0 && children.Count == longer && said.Runs == Children - longer && said.Late == 0,
                $"Of {Children} runs it kept {children.Count} and left out {said.Runs} (and {said.Late} late), where {longer} are no shorter than {said.ShorterThanMs:F3} ms: it kept other than the longest");
            Assert.True(Math.Abs(children.RunningMs - (longer * 0.01)) < 1e-6, $"The kept runs ran {children.RunningMs:F3} ms, not 0.01 ms each: a cut moved their work onto other runs");

            // The loop's awaits kept are its long ones, in turn; one of a run left out keeps the run's method.
            AsyncNode loop = cut.Within(0, endMs).Single(n => n.Method?.Name == "Loop");
            AsyncNode awaitedRuns = loop.Awaited.Single(a => a.Kind == AwaitedKind.Operation);
            AsyncNode awaitedLeftOut = loop.Awaited.Single(a => a.Kind == AwaitedKind.LeftOut);
            Assert.True(awaitedRuns.Count == longer && awaitedLeftOut.Method?.Name == "Child" && awaitedLeftOut.Count > 0
                && awaitedLeftOut.Stretches.All(s => s.ToMs - s.FromMs >= said.ShorterThanMs),
                $"The loop's kept awaits name {awaitedRuns.Count} kept runs and {awaitedLeftOut.Count} of {awaitedLeftOut.Method?.Name} left out: what it awaited is lost or misnamed");
            Assert.True(loop.Unended == 1 && said.Awaits > 0, $"The loop still going reads {loop.Unended} unended; {said.Awaits} awaits left out");
        }),
        ("runs going that fill half its room leave what comes later out, counted", () =>
        {
            List<Action<AsyncRecord.Building>> events = [];
            for (int task = 1; task <= 20; task++)
            {
                int each = task;
                events.Add(record => record.Begin(each, 0, each));
            }
            AsyncRecord full = Read(events, 300, 30, out long most);

            // 300 bytes hold eight runs of 36, all going, so no cut makes room: the twelve after and the eight's last awaits are left out.
            Assert.True(most <= 300 && full.Runs.Count == 8 && full.Cut is { Late: 20, Runs: 0, Awaits: 0 },
                $"A record of 20 runs going in 300 bytes kept {full.Runs.Count} and said {full.Cut}, holding {most} bytes at its most");
        }),
        ("a method and the delay it awaits, both going as the trace ends, read down to the delay and no further", () =>
        {
            AsyncRecord.Building record = new(long.MaxValue);
            record.Begin(1, 0, 0);
            record.Begin(2, 1, 0);
            record.Waits(1, 2);
            AsyncRecord read = record.Finish([new AsyncMethod("Load", null, null, null), new AsyncMethod("Task.Delay", null, null, null) { Awaits = false }], 40)!;

            AsyncNode delay = read.Within(0, 40).Single(n => n.Method?.Name == "Load").Awaited.Single();
            Assert.True(delay.Method?.Name == "Task.Delay" && delay is { LongestMs: 40, Unended: 1 }, $"What the method awaits reads {delay.Method?.Name}, {delay.LongestMs} ms, {delay.Unended} going");
            Assert.True(delay.Awaited.Count == 0 && !delay.AwaitsAny, "A delay still going is listed as awaiting something, which a delay never does");
        }));

    /// <summary>The record <paramref name="events"/> build within <paramref name="room"/>, and the most it needed after any
    /// one of them.</summary>
    private static AsyncRecord Read(List<Action<AsyncRecord.Building>> events, long room, double endMs, out long most)
    {
        AsyncRecord.Building record = new(room);
        most = 0;
        foreach (Action<AsyncRecord.Building> happened in events)
        {
            happened(record);
            most = Math.Max(most, AsyncRecord.Building.Needed(record.Runs, record.Awaits));
        }
        return record.Finish([new AsyncMethod("Loop", null, null, null), new AsyncMethod("Child", null, null, null)], endMs)!;
    }

    /// <summary>A loop on one thread awaiting, in turn, runs of a child method of every length from a microsecond to 50 ms,
    /// each running 0.01 ms on another thread; the loop resumes once each ends, its await as long as the run, now and then
    /// 20 ms later, so its await outlasts the run. The events, each child's length and the trace's end, the loop still going.</summary>
    private static (List<Action<AsyncRecord.Building>> Events, double[] Lengths, double EndMs) LoopAwaitingChildren(Random random)
    {
        List<Action<AsyncRecord.Building>> events = [record => record.Begin(Loop, 0, 0)];
        double[] lengths = new double[Children];
        double at = 0;
        for (int i = 0; i < Children; i++)
        {
            int child = 100 + i;
            double now = at;
            double waits = Math.Exp(random.NextDouble() * Math.Log(50_000)) / 1000;
            double resumes = random.Next(10) == 0 ? 20 : 0.01;
            lengths[i] = waits + 0.02;
            events.Add(record =>
            {
                record.WorkBegins(1, Loop, true, now);
                record.Begin(child, 1, now + 0.01);
                record.Waits(Loop, child);
                record.WorkEnds(1, now + 0.02);
                record.WorkBegins(2, child, true, now + 0.02 + waits);
                record.End(child, now + 0.03 + waits);
                record.WorkEnds(2, now + 0.03 + waits);
            });
            at = now + 0.03 + waits + resumes;
        }
        return (events, lengths, at);
    }
}
