using Passenger.App.Testing;
using Passenger.Core;

namespace Passenger.UnitTests.Testing;

/// <summary>What a run of tests says it came to (<see cref="RunSummary.Tally"/>): one that ended with no result for any test
/// asked never says "0 of 0" alone but that no test ran, naming each test project that gave none; one with results, or
/// stopped or broken off, says its tally.</summary>
public class RunTalliesTests
{
    private static readonly TestItem[] Asked =
    [
        new("/src/Calc.Tests/Calc.Tests.csproj", "Calc.Tests.InterestTests.Compounds", "Compounds") { Framework = "net11.0" },
        new("/src/Calc.Tests/Calc.Tests.csproj", "Calc.Tests.InterestTests.Grades", "Grades") { Framework = "net11.0" },
        new("/src/Shapes.Tests/Shapes.Tests.csproj", "Shapes.Tests.MeasureTests.Doubles", "Doubles") { Framework = "net10.0" },
        new("/src/Calc.Tests/Calc.Tests.csproj", "Calc.Tests.InterestTests.Rounds", "Rounds") { Framework = "net11.0" },
    ];

    private static readonly TimeSpan Took = TimeSpan.FromMilliseconds(450);

    [Fact]
    public void A_run_with_no_result_says_no_test_ran_and_which_projects_gave_none() => Cases.All(
        ("a run that ended with no result for any test asked says no test ran naming each project as built that gave none", () =>
            Assert.Equal("No test ran: Calc.Tests (net11.0) gave no result for any of the 3 tests asked of it; Shapes.Tests (net10.0) gave no result for the test asked of it",
                new RunSummary(Took, false, false, null).Tally(Asked).English)),
        ("a run with a result says its tally though other tests asked gave none", () =>
            Assert.Equal($"Tests passed: 1, failed: 0 of 1 in {Durations.Words(Took).English}",
                new RunSummary(Took, false, false, null) { Outcomes = [new TestOutcome(Asked[2], TestState.Passed, Took)] }.Tally(Asked).English)),
        ("a run stopped or broken off with no result says so in its tally", () =>
        {
            string none = $"Tests passed: 0, failed: 0 of 0 in {Durations.Words(Took).English}";
            Assert.Equal($"{none}, stopped", new RunSummary(Took, true, false, null).Tally(Asked).English);
            Assert.Equal($"{none}, broken off: the host ended", new RunSummary(Took, false, true, "the host ended").Tally(Asked).English);
        }));
}
