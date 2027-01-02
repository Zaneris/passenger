using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Languages.CSharp;
using Passenger.Workspace;

namespace Passenger.UnitTests.Testing;

/// <summary>What a run of tests says it came to (<see cref="RunSummary.Accounted"/>, <see cref="RunSummary.Tally"/>): every
/// test asked that told no result is counted not run and says why, the project that gave none named, an explicit test a
/// group's run left out said to be explicit, one not explicit that xUnit's explicit option only left out said so, and the option
/// read as xUnit reads it; a stopped or broken off run said so; one that ended with no result at all says no test
/// ran; and a runner naming its results otherwise than the tests asked has its tests left as told, never said not run.</summary>
public class RunTalliesTests
{
    private const string Calc = "/src/Calc.Tests/Calc.Tests.csproj";

    private static readonly TestItem[] Asked =
    [
        new(Calc, "Calc.Tests.InterestTests.Compounds", "Compounds") { Framework = "net11.0" },
        new(Calc, "Calc.Tests.InterestTests.Grades", "Grades") { Framework = "net11.0" },
        new("/src/Shapes.Tests/Shapes.Tests.csproj", "Shapes.Tests.MeasureTests.Doubles", "Doubles") { Framework = "net10.0" },
        new(Calc, "Calc.Tests.InterestTests.Rounds", "Rounds") { Framework = "net11.0" },
    ];

    private static readonly TimeSpan Took = TimeSpan.FromMilliseconds(450);

    private static string In => Durations.Words(Took).English;

    private static RunSummary Ran(params TestItem[] passed) => new(Took, false, false, null) { Outcomes = [.. passed.Select(t => new TestOutcome(t, TestState.Passed, Took))] };

    /// <summary>What a run said of a test it asked for that told no result: its outcome's words; null where it told it none.</summary>
    private static string? Said(RunSummary run, TestItem test) =>
        run.Outcomes.SingleOrDefault(o => o.State == TestState.NotRun && TestItem.ById.Equals(o.Test, test))?.Said?.English;

    /// <summary>The tests read as explicit from a file of xUnit's and NUnit's tests, marked on a test or its class or not.</summary>
    private static string[] Marked()
    {
        FileTests read = TestsAtCaret.Read(
            "public class Sums\n{\n    [Fact]\n    public void Adds() { }\n\n    [Fact(Explicit = true)]\n    public void Waits() { }\n\n" +
            "    [Theory(Explicit = false)]\n    public void Rounds(int n) { }\n}\n\n" +
            "public class Cases\n{\n    [Test, Explicit(\"slow\")]\n    public void Counts() { }\n}\n\n" +
            "[Explicit]\npublic class Slow\n{\n    [Test]\n    public void Sleeps() { }\n}\n", CSharpParsing.Default);
        return [.. read.Tests.Where(t => t.Explicit).Select(t => t.Method)];
    }

    [Fact]
    public void Every_test_asked_is_run_or_said_not_run_and_why() => Cases.All(
        ("a run that ended with no result for any test asked says no test ran naming each project as built that gave none", () =>
        {
            RunSummary run = new RunSummary(Took, false, false, null).Accounted(Asked, []);
            Assert.Equal("No test ran: Calc.Tests (net11.0) gave no result for any of the 3 tests asked of it; Shapes.Tests (net10.0) gave no result for the test asked of it",
                run.Tally().English);
            Assert.Equal("Shapes.Tests (net10.0) gave no result for the test asked of it", Said(run, Asked[2]));
        }),
        ("a run with results counts as not run each test of a project that gave none, and names it", () =>
        {
            RunSummary run = Ran(Asked[2]).Accounted(Asked, []);
            Assert.Equal($"Tests passed: 1, failed: 0, not run: 3 of 4 in {In}; Calc.Tests (net11.0) gave no result for any of the 3 tests asked of it", run.Tally().English);
            Assert.Equal("Calc.Tests (net11.0) gave no result for any of the 3 tests asked of it", Said(run, Asked[3]));
        }),
        ("a project that gave results for some tests asked of it and none for others names how many", () =>
        {
            RunSummary run = Ran(Asked[0], Asked[2]).Accounted(Asked, []);
            Assert.Equal($"Tests passed: 2, failed: 0, not run: 2 of 4 in {In}; Calc.Tests (net11.0) gave no result for 2 tests of the 3 asked of it", run.Tally().English);
            Assert.Equal("Calc.Tests (net11.0) gave no result for this test", Said(run, Asked[1]));
            Assert.Null(Said(run, Asked[0]));
        }),
        ("an explicit test a group's run left out is said explicit and counted apart from those asked of its project, one named and asked is not", () =>
        {
            TestItem waits = new(Calc, "Calc.Tests.InterestTests.Waits", "Waits") { Framework = "net11.0" };
            RunSummary run = Ran(Asked[0], Asked[2]).Accounted([.. Asked, waits], RunSummary.LeftOut([waits]));
            Assert.Equal($"Tests passed: 2, failed: 0, not run: 3 of 5 in {In}; Calc.Tests (net11.0) gave no result for 2 tests of the 3 asked of it; "
                + "Waits is explicit: it runs only when chosen by name", run.Tally().English);
            Assert.Equal("The test is explicit: it runs only when chosen by name", Said(run, waits));
            RunSummary none = new RunSummary(TimeSpan.Zero, false, false, null).Accounted([waits], RunSummary.LeftOut([waits]));
            Assert.Equal("No test ran: Waits is explicit: it runs only when chosen by name", none.Tally().English);
            RunSummary named = Ran(Asked[2]).Accounted([Asked[2], waits], []);
            Assert.Equal("Calc.Tests (net11.0) gave no result for the test asked of it", Said(named, waits));
        }),
        ("a test not explicit that xUnit's explicit option only left out is said so and counted beside an explicit one left out", () =>
        {
            TestItem waits = new(Calc, "Calc.Tests.InterestTests.Waits", "Waits") { Framework = "net11.0" };
            RunSummary run = Ran(Asked[2]).Accounted([Asked[0], Asked[2], waits], RunSummary.LeftOut([waits], [Asked[0]]));
            Assert.Equal($"Tests passed: 1, failed: 0, not run: 2 of 3 in {In}; Waits is explicit: it runs only when chosen by name; "
                + "Compounds is not explicit: xUnit's explicit option of its project runs explicit tests alone", run.Tally().English);
            Assert.Equal("The test is not explicit: xUnit's explicit option of its project runs explicit tests alone", Said(run, Asked[0]));
        }),
        ("xUnit's explicit option is read from a Testing Platform configuration and run settings as the runner reads it", () => Cases.Each<(string Text, ExplicitTests Option)>(
        [
            ("{\"xUnit\": {\"explicit\": \"on\"}}", ExplicitTests.On),
            ("{\"xunit\": {\"Explicit\": \"ONLY\"}}", ExplicitTests.Only),
            ("{\"xUnit:explicit\": \"only\"}", ExplicitTests.Only),
            ("// the person's own\n{\"xUnit\": {\"explicit\": \"on\",},}", ExplicitTests.On),
            ("{\"xUnit\": {\"explicit\": 1}}", ExplicitTests.On),
            ("{\"xUnit\": {\"explicit\": \"off\"}}", ExplicitTests.Off),
            ("{\"xUnit\": {\"explicit\": \"sometimes\"}}", ExplicitTests.Off),
            ("{\"xUnit\": {\"explicit\": true}}", ExplicitTests.Off),
            ("{\"explicit\": \"on\"}", ExplicitTests.Off),
            ("{\"xUnit\": ", ExplicitTests.Off),
            ("<RunSettings><xUnit><Explicit>On</Explicit></xUnit></RunSettings>", ExplicitTests.On),
            ("<RunSettings><xUnit><explicit>on</explicit></xUnit></RunSettings>", ExplicitTests.Off),
        ], row =>
        {
            ExplicitTests read = row.Text.StartsWith('<') ? ExplicitOptions.FromRunSettings(System.Xml.Linq.XElement.Parse(row.Text), TestFrameworks.XunitV3)
                : ExplicitOptions.FromConfiguration(row.Text, TestFrameworks.XunitV3);
            Assert.True(read == row.Option, $"{row.Text} was read as explicit {read}, where xUnit reads {row.Option}");
        }, row => row.Text)),
        ("a runner naming its results otherwise than the tests asked leaves that project's tests as told", () =>
        {
            TestItem besideIt = new(Calc, "Calc.Tests.InterestTests+Inner.Grades", "Grades") { Framework = "net11.0" };
            RunSummary run = Ran(Asked[0], besideIt, Asked[2]).Accounted(Asked, []);
            Assert.Equal($"Tests passed: 3, failed: 0 of 3 in {In}", run.Tally().English);
            Assert.Null(Said(run, Asked[1]));
        }),
        ("a run stopped or broken off counts the tests it gave no result for and says why of each", () =>
        {
            RunSummary stopped = new RunSummary(Took, true, false, null) { Outcomes = [new TestOutcome(Asked[0], TestState.Failed, Took)] }.Accounted(Asked, []);
            Assert.Equal($"Tests passed: 0, failed: 1, not run: 3 of 4 in {In}, stopped", stopped.Tally().English);
            Assert.Equal("The run was stopped before this test gave a result", Said(stopped, Asked[2]));
            RunSummary broken = new RunSummary(Took, false, true, "the host ended").Accounted(Asked, []);
            Assert.Equal($"Tests passed: 0, failed: 0, not run: 4 of 4 in {In}, broken off: the host ended", broken.Tally().English);
            Assert.Equal("The run broke off before this test gave a result: the host ended", Said(broken, Asked[1]));
        }),
        ("an agent's filter names a test, which then runs though explicit, only where it reaches the test's own name past its class's", () =>
        {
            const string Full = "Sums.Tests.SumTests.Only_when_asked";
            string[] naming = [.. new[] { "Only_when", "sumtests.only", "SumTests.Only", Full, "s.Only_when_asked", "Sums", "SumTests", "Tests.SumTests.", "" }
                .Where(filter => TestItem.FilterNames(filter, Full))];
            Assert.True(naming is ["Only_when", "sumtests.only", "SumTests.Only", Full, "s.Only_when_asked"], $"These filters named {Full}: {string.Join(", ", naming)}");
        }),
        ("a test the code marks explicit is read so, by xUnit's argument and NUnit's attribute on it or its class", () =>
        {
            string[] marked = Marked();
            Assert.True(marked is ["Waits", "Counts", "Sleeps"], $"The tests read as explicit were {string.Join(", ", marked)}");
        }));
}
