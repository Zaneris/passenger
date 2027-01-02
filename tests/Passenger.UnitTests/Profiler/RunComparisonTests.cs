using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>Two recordings are compared method by method, the biggest change first and what rests on few samples after it, a
/// method the same through a build that moved it, a library's time its caller's where the person's own code alone is
/// listed; and by times only where both programs ran to their own end.</summary>
public sealed class RunComparisonTests
{
    private const string App = "/shop/bin/Shop.dll";
    private const string Library = "/shop/bin/Library.dll";

    [Fact]
    public void Two_recordings_are_compared_by_method_the_biggest_change_first() => Cases.All(
        ("a method moved by a build between is one, one caught in either alone is new or gone, and those of few samples come last", () =>
        {
            RunComparison compared = Compared(
                [("Shop.Total()", App, 2, 100), ("Shop.Read()", App, 3, 20), ("Shop.Sort()", App, 4, 9), ("Shop.Old()", App, 5, 30), ("Shop.Grew()", App, 6, 3), ("Shop.Once()", App, 11, 2)],
                [("Shop.Total()", App, 7, 40), ("Shop.Grew()", App, 12, 24), ("Shop.Read()", App, 8, 25), ("Shop.Sort()", App, 9, 1), ("Shop.New()", App, 10, 12)]);
            IReadOnlyList<MethodChange> changes = compared.Changes(ownAlone: false, byShare: false);
            Assert.Equal([("Shop.Total()", 100, 40), ("Shop.Old()", 30, null), ("Shop.Grew()", 3, 24), ("Shop.New()", null, 12), ("Shop.Read()", 20, 25), ("Shop.Sort()", 9, 1), ("Shop.Once()", 2, null)],
                changes.Select(c => (c.Method.Name, c.Before?.Self, c.After?.Self)));
            Assert.Equal(["Shop.Sort()", "Shop.Once()"], changes.Where(c => c.Noise).Select(c => c.Method.Name));
            Assert.Equal(["Shop.Grew()", "Shop.Sort()", "Shop.Once()"], changes.Where(c => c.RestsOnFew).Select(c => c.Method.Name));
        }),
        ("by share a recording three times as long changed nothing", () =>
        {
            RunComparison compared = Compared([("Shop.Total()", App, 2, 50), ("Shop.Read()", App, 3, 50)], [("Shop.Total()", App, 2, 150), ("Shop.Read()", App, 3, 150)]);
            Assert.All(compared.Changes(ownAlone: false, byShare: true), change =>
                Assert.Equal(RunComparison.Of(compared.Before, change.Before?.Self, true), RunComparison.Of(compared.After, change.After?.Self, true)));
        }),
        ("a library's time is its caller's among the person's own code", () =>
        {
            Snapshot run = Snapshot.Of([([("Library.Parse()", "Library", new MethodCode(Library, 0x06000001)), ("Shop.Total()", "Shop", new MethodCode(App, 0x06000002))], 30)]);
            RunComparison compared = new(run, run, new HashSet<string>([App], StringComparer.OrdinalIgnoreCase));
            Assert.Equal([("Shop.Total()", 30)], compared.Changes(ownAlone: true, byShare: false).Select(c => (c.Method.Name, c.After!.Self)));
            Assert.Equal([("Library.Parse()", 30)], compared.Changes(ownAlone: false, byShare: false).Select(c => (c.Method.Name, c.After!.Self)));
        }),
        ("times are compared only where both programs ran to their own end, as was kept of each", () => Cases.Each<(bool? Before, bool? After, bool ByTime)>(
        [
            (true, true, true),
            (true, false, false),
            (null, true, false),
        ], row =>
        {
            RunComparison compared = Compared([("Shop.Total()", App, 2, 50)], [("Shop.Total()", App, 2, 20)]);
            compared.Before.Recall(new SnapshotFacts { Whole = row.Before, Configuration = "Debug", Optimized = false });
            compared.After.Recall(new SnapshotFacts { Whole = row.After, Configuration = "Release", Optimized = true });
            Assert.Equal(row.ByTime, compared.ByTime);
            Assert.True(compared.BuiltApart, "A Debug build and a Release build are taken for one");
        }, row => $"{row.Before} and {row.After}")));

    private static RunComparison Compared(IReadOnlyList<(string Method, string Module, int Token, int Samples)> before, IReadOnlyList<(string Method, string Module, int Token, int Samples)> after) =>
        new(Run(before), Run(after), new HashSet<string>([App], StringComparer.OrdinalIgnoreCase));

    private static Snapshot Run(IReadOnlyList<(string Method, string Module, int Token, int Samples)> caught) =>
        Snapshot.Of([.. caught.Select(c => (new (string, string, MethodCode?)[] { (c.Method, "Shop", new MethodCode(c.Module, 0x06000000 | c.Token)) }, c.Samples))]);
}
