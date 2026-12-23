using Xunit.Sdk;

namespace Passenger.UnitTests;

/// <summary>The two ways one test holds many checks (tests/Shared): a table runs every row and names each that failed, and
/// a flow names the step that failed after those that passed.</summary>
public sealed class TablesAndFlowsTests
{
    [Fact]
    public async Task A_table_runs_every_row_naming_each_that_failed_and_a_flow_names_its_failed_step_after_those_passed()
    {
        List<int> ran = [];
        Exception several = Assert.ThrowsAny<Exception>(() => Cases.Each([(1, "one"), (2, "two"), (3, "three")], row =>
        {
            ran.Add(row.Item1);
            Assert.True(row.Item1 == 1, $"{row.Item2} is no one");
        }));
        Assert.True(ran.SequenceEqual([1, 2, 3]), $"The table ran rows {string.Join(", ", ran)}, so a failed row hid those after it");
        string said = Said(several);
        Assert.True(said.Contains("(2, \"two\") failed\ntwo is no one", StringComparison.Ordinal)
            && said.Contains("(3, \"three\")", StringComparison.Ordinal) && !said.Contains("(1, \"one\")", StringComparison.Ordinal),
            $"A table's failure did not name each row that failed, and only those, with what it found: {said}");

        Exception one = Assert.ThrowsAny<Exception>(() => Cases.Each(["kept", "lost"], row => Assert.Equal("kept", row), row => $"the {row} row"));
        Assert.True(Said(one).Contains("the lost row", StringComparison.Ordinal), $"A table's one failed row went unnamed: {Said(one)}");
        Assert.ThrowsAny<Exception>(() => Cases.Each(Array.Empty<int>(), _ => { }));
        Exception waited = await Assert.ThrowsAnyAsync<Exception>(() => Cases.EachAsync([1, 2], async row =>
        {
            await Task.Yield();
            Assert.Equal(1, row);
        }));
        Assert.True(Said(waited).Contains("The row 2 failed", StringComparison.Ordinal), $"A waiting table's failed row went unnamed: {Said(waited)}");
        List<string> joined = [];
        Exception all = Assert.ThrowsAny<Exception>(() => Cases.All(
            ("a sum holds", () => joined.Add("sum")),
            ("a difference holds", () =>
            {
                joined.Add("difference");
                Assert.Equal(1, 2);
            }),
            ("a product holds", () => joined.Add("product"))));
        Assert.True(joined.SequenceEqual(["sum", "difference", "product"]) && Said(all).Contains("The row a difference holds failed", StringComparison.Ordinal)
            && !Said(all).Contains("a sum holds", StringComparison.Ordinal),
            $"Checks joined into one test did not all run, or the failed one went unnamed by what it holds: {Said(all)}");
        Exception allWaited = await Assert.ThrowsAnyAsync<Exception>(() => Cases.AllAsync(("a waiting check holds", async () =>
        {
            await Task.Yield();
            Assert.Equal(1, 2);
        })));
        Assert.True(Said(allWaited).Contains("The row a waiting check holds failed", StringComparison.Ordinal), $"A waiting joined check's failure went unnamed: {Said(allWaited)}");
        List<string> checkedRows = [];
        Exception skipAndFail = Assert.ThrowsAny<Exception>(() => Cases.All(
            ("a check that holds", () => checkedRows.Add("held")),
            ("a check that skips here", () => Assert.Skip("not on this system")),
            ("a check that fails", () =>
            {
                checkedRows.Add("failed");
                Assert.Equal(1, 2);
            })));
        Assert.True(skipAndFail is not SkipException && checkedRows.SequenceEqual(["held", "failed"])
            && Said(skipAndFail).Contains("The row a check that fails failed", StringComparison.Ordinal) && !Said(skipAndFail).Contains("skips here", StringComparison.Ordinal),
            $"A table with a row that skipped did not run the others and fail naming only the row that failed: {Said(skipAndFail)}");
        Cases.All(("a check that holds", () => { }), ("a check that skips here", () => Assert.Skip("not on this system")));
        // Caught by hand, as a skip Assert.Throws meets skips this test.
        string? everySkipped = SkipOf(() => Cases.Each(["Linux", "Windows"], system => Assert.Skip($"not on {system}")));
        Assert.True(everySkipped?.Contains("\"Linux\": not on Linux; \"Windows\": not on Windows", StringComparison.Ordinal) == true,
            $"A table whose every row skipped did not skip naming each row's reason: {everySkipped}");
        string? waitedSkip = null;
        try
        {
            await Cases.AllAsync(("a waiting check that skips", async () =>
            {
                await Task.Yield();
                Assert.Skip("not on this system");
            }));
        }
        catch (SkipException skip)
        {
            waitedSkip = skip.Message;
        }
        Assert.True(waitedSkip?.Contains("a waiting check that skips: not on this system", StringComparison.Ordinal) == true, $"A waiting table whose every row skipped did not skip: {waitedSkip}");

        Flow.Step("the first step holds", () => { });
        Assert.Equal(4, Flow.Step("a step hands on what it made", () => 4));
        await Flow.StepAsync("a step that waits holds", async () => await Task.Yield());
        Exception step = Assert.ThrowsAny<Exception>(() => Flow.Step("the fourth step holds", () => Assert.Equal(1, 2)));
        Assert.True(Said(step).Contains("step 4 failed, so this no longer holds: the fourth step holds", StringComparison.Ordinal)
            && Said(step).Contains("(the step before it: a step that waits holds)", StringComparison.Ordinal),
            $"A flow's failure did not name its step and the steps before it: {Said(step)}");

        List<int> apart = [];
        Flow.StepApart<Apart>("a step apart has an instance of its own", made => apart.Add(made.Number));
        Flow.StepApart("the next another, made by its constructor, the one before disposed", () => new Apart(), made => apart.Add(made.Number + (made.Disposed ? 100 : 0)));
        Assert.True(apart.Count == 2 && apart[1] == apart[0] + 1 && Apart.Disposals >= 2,
            $"Steps apart did not each have an instance of their own disposed after it: {string.Join(", ", apart)}, {Apart.Disposals} disposed");
        List<Apart> rows = [];
        Cases.AllApart<Apart>(("a check apart has an instance of its own", rows.Add), ("so has the next", rows.Add));
        Cases.EachApart<Apart, int>([1, 2], (made, _) => rows.Add(made));
        Assert.True(rows.Count == 4 && rows.Distinct().Count() == 4 && rows.All(made => made.Disposed),
            $"Checks and rows apart did not each have an instance of their own disposed after it: {string.Join(", ", rows.Select(made => $"{made.Number} {made.Disposed}"))}");

        // An instance disposed asynchronously has its disposal awaited after its step, check or row, as xunit awaits a test's.
        List<ApartAsync> awaited = [];
        await Flow.StepApartAsync<ApartAsync>("a waiting step apart has an instance of its own", made =>
        {
            awaited.Add(made);
            return Task.CompletedTask;
        });
        await Cases.AllApartAsync<ApartAsync>(("a waiting check apart has one", made => Added(awaited, made)), ("so has the next", made => Added(awaited, made)));
        await Cases.EachApartAsync<ApartAsync, int>([1, 2], (made, _) => Added(awaited, made));
        Assert.True(awaited.Count == 5 && awaited.Distinct().Count() == 5 && awaited.All(made => made.Disposed),
            $"Steps, checks and rows apart of a class disposed asynchronously did not each have its own instance's disposal awaited: {string.Join(", ", awaited.Select(made => made.Disposed))}");
        Exception unawaited = Assert.ThrowsAny<Exception>(() => Flow.StepApart<ApartAsync>("a step that cannot await its instance's disposal", _ => { }));
        Assert.True(Said(unawaited).Contains("disposed asynchronously", StringComparison.Ordinal),
            $"A step apart that cannot await a class's disposal went on without it, leaving what it set up for the next: {Said(unawaited)}");

        // Each step and row in a context of its own: what one sets of an AsyncLocal, as an agent's call marks its flow, the next never sees.
        List<string?> seen = [];
        Flow.Step("a step sets an ambient value", () => Ambient.Value = "set by a step");
        Flow.Step("the next step does not see it", () => seen.Add(Ambient.Value));
        await Flow.StepAsync("a waiting step sets one before it waits", () =>
        {
            Ambient.Value = "set by a waiting step";
            return Task.CompletedTask;
        });
        seen.Add(Ambient.Value);
        Cases.All(("a row sets an ambient value", () => Ambient.Value = "set by a row"), ("the next row does not see it", () => seen.Add(Ambient.Value)));
        seen.Add(Ambient.Value);
        Assert.True(seen.All(value => value is null),
            $"A value one step or row set of an AsyncLocal reached the next, so a step runs as what the one before it began (an agent's call): {string.Join(", ", seen)}");

        // A parallel flow reports every failed step even when an earlier step skipped, and skips only when every step skipped.
        Exception parallelSkipAndFail = await Assert.ThrowsAnyAsync<Exception>(() => Flow.ApartAllAsync<ApartAsync>(3,
            ("an earlier step that skips", _ =>
            {
                Assert.Skip("not on this system");
                return Task.CompletedTask;
            }),
            ("a step that fails first", async _ =>
            {
                await Task.Yield();
                Assert.Equal(1, 2);
            }),
            ("a step that fails second", async _ =>
            {
                await Task.Yield();
                Assert.Equal(3, 4);
            })));
        string parallelSaid = Said(parallelSkipAndFail);
        Assert.True(parallelSkipAndFail is not SkipException
            && parallelSaid.Contains("a step that fails first", StringComparison.Ordinal)
            && parallelSaid.Contains("a step that fails second", StringComparison.Ordinal)
            && !parallelSaid.Contains("an earlier step that skips", StringComparison.Ordinal),
            $"A parallel flow let a skip hide failures or dropped a second failure: {parallelSaid}");
        await Flow.ApartAllAsync<ApartAsync>(2,
            ("a step that skips beside a passing one", _ =>
            {
                Assert.Skip("not on this system");
                return Task.CompletedTask;
            }),
            ("a step that passes", _ => Task.CompletedTask));
        string? parallelAllSkipped = null;
        try
        {
            await Flow.ApartAllAsync<ApartAsync>(2,
                ("first skipped step", _ =>
                {
                    Assert.Skip("missing tool A");
                    return Task.CompletedTask;
                }),
                ("second skipped step", _ =>
                {
                    Assert.Skip("missing tool B");
                    return Task.CompletedTask;
                }));
        }
        catch (SkipException skip)
        {
            parallelAllSkipped = skip.Message;
        }
        Assert.True(parallelAllSkipped?.Contains("first skipped step: missing tool A", StringComparison.Ordinal) == true
            && parallelAllSkipped.Contains("second skipped step: missing tool B", StringComparison.Ordinal),
            $"A parallel flow whose every step skipped did not skip naming each step's reason: {parallelAllSkipped}");
    }

    /// <summary>A value carried by the flow of the code that sets it, as an agent's call is.</summary>
    private static readonly AsyncLocal<string?> Ambient = new();

    private static async Task Added(List<ApartAsync> made, ApartAsync one)
    {
        await Task.Yield();
        made.Add(one);
    }

    /// <summary>A test class's instance disposed asynchronously, as a step apart makes one: marked once its disposal,
    /// which waits, has ended.</summary>
    private sealed class ApartAsync : IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public async ValueTask DisposeAsync()
        {
            await Task.Yield();
            Disposed = true;
        }
    }

    /// <summary>A test class's instance as a step apart makes one: numbered as made, and counted as disposed.</summary>
    private sealed class Apart : IDisposable
    {
        private static int made;

        public static int Disposals { get; private set; }

        public int Number { get; } = Interlocked.Increment(ref made);

        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
            Disposals++;
        }
    }

    /// <summary>What a skip said, or null where the check did not skip.</summary>
    private static string? SkipOf(Action check)
    {
        try
        {
            check();
            return null;
        }
        catch (SkipException skip)
        {
            return skip.Message;
        }
    }

    /// <summary>An exception's words with those of each it carries, as a runner writes them.</summary>
    private static string Said(Exception failure) => failure switch
    {
        MultipleException several => string.Join("\n", [several.Message, .. several.InnerExceptions.Select(Said)]),
        { InnerException: { } inner } => $"{failure.Message}\n{Said(inner)}",
        _ => failure.Message,
    };
}
