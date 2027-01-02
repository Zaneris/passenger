using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Settings;
using Passenger.App.Testing;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Test projects on Microsoft.Testing.Platform with no VSTest adapter, run through the platform's own protocol:
/// an xUnit v3 project and an MSTest project on MSTest's runner show their tests from code, Run All runs them in their own
/// programs and marks each, a theory's rows land under it, Stop ends a run and its test host, and a solution with a
/// VSTest project too shows and runs both.</summary>
public sealed class TestingPlatformTests : TestingPlatformFolders, IClassFixture<RestoredFolders>
{
    /// <summary>Where each step of a flow takes its own projects from.</summary>
    private readonly RestoredFolders restored;

    public TestingPlatformTests(RestoredFolders restored)
        : base(restored) => this.restored = restored;

    /// <summary>Restores <c>Suite.slnx</c> in <paramref name="folder"/> off the UI thread while pumping window messages.</summary>
    private static void RestoreSuite(string folder, string what) =>
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            await Restore.RunAsync(Path.Combine(folder, "Suite.slnx"));
            return true;
        }, TestContext.Current.CancellationToken), what, Restore.Limit + TestFolders.Spare);

    /// <summary>The gate's Testing Platform runs: a theory's rows found and made by a run landing under their method,
    /// and Stop ending a run and its test host keeping what ran.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_testing_platform_runs_hold_as_one_flow()
    {
        restored.Expect(2);
        string first = string.Empty;
        string second = string.Empty;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            Task<string> takeFirst = TakeDefaultAsync(restored);
            Task<string> takeSecond = TakeDefaultAsync(restored);
            await Task.WhenAll(takeFirst, takeSecond);
            first = PathNames.Canonical(await takeFirst);
            second = PathNames.Canonical(await takeSecond);
            return true;
        }, TestContext.Current.CancellationToken), "the gate Testing Platform projects to restore", Restore.Limit + TestFolders.Spare);
        try
        {
            Flow.StepApart("a theorys rows found by the platform and made by its run land under their method", () => new TestingPlatformTests(restored),
                t => t.A_theorys_rows_found_by_the_platform_and_made_by_its_run_land_under_their_method(first));
            Flow.StepApart("Stop ends a run on the platform and its test host keeping what ran", () => new TestingPlatformTests(restored),
                t => t.Stop_ends_a_run_on_the_platform_and_its_test_host_keeping_what_ran(second));
        }
        finally
        {
            TestFolders.Delete(first);
            TestFolders.Delete(second);
        }
    }

    /// <summary>The gate's mixed solution: a VSTest project and an MSTest project on the Testing Platform shown in one
    /// tree and run together by Run All.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_mixed_vstest_and_testing_platform_solution_runs_both()
    {
        string mixed = PathNames.Canonical(TestFolders.Create("mtp-"));
        WriteMixedSuite(mixed);
        RestoreSuite(mixed, "the gate mixed Testing Platform solution to restore");
        try
        {
            Flow.StepApart("a solution of a vstest project and an mstest project on the platform shows both in one tree and run all runs both", () => new TestingPlatformTests(restored),
                t => t.A_solution_of_a_vstest_project_and_an_mstest_project_on_the_platform_shows_both_in_one_tree_and_run_all_runs_both(mixed));
        }
        finally
        {
            TestFolders.Delete(mixed);
        }
    }

    /// <summary>A project on the platform alone shows its tests from code and Run All reports each outcome; a project's run
    /// settings reach its tests on MSTest's runner and on one that reads none; and a run says why of each test asked that
    /// gave no result.</summary>
    [AvaloniaFact]
    public void A_project_on_the_platform_is_shown_from_code_run_whole_and_given_its_run_settings()
    {
        string settings = PathNames.Canonical(TestFolders.Create("mtp-"));
        TestingPlatformSettingsTests.WriteSettingsSuite(settings);
        string unanswered = PathNames.Canonical(TestFolders.Create("mtp-"));
        WriteUnanswered(unanswered);
        restored.Expect(1);
        string xunit = string.Empty;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            Task<string> takeXunit = TakeDefaultAsync(restored);
            await Task.WhenAll(
                Restore.RunAsync(Path.Combine(settings, "Suite.slnx")),
                Restore.RunAsync(Path.Combine(unanswered, "Suite.slnx")),
                takeXunit);
            xunit = PathNames.Canonical(await takeXunit);
            return true;
        }, TestContext.Current.CancellationToken), "the report Testing Platform projects to restore", Restore.Limit + TestFolders.Spare);
        try
        {
            Flow.StepApart("an xUnit v3 project on the platform alone shows its tests from code and Run All reports pass, fail and skip with output and times",
                () => new TestingPlatformTests(restored), t => t.An_xunit_v3_project_on_the_platform_alone_shows_its_tests_from_code_and_run_all_reports_pass_fail_and_skip_with_output_and_times(xunit));
            Flow.StepApart("a project's run settings reach its tests on MSTest's runner and their variables those of a runner that reads none",
                () => new TestingPlatformSettingsTests(restored), t => t.A_projects_run_settings_reach_its_tests_on_mstests_runner_and_their_variables_those_of_a_runner_that_reads_none(settings));
            Flow.StepApart("a run says not run and why of an explicit test a group's run left out and of the tests of a project that gave no result, and the explicit test chosen beside another runs with it",
                () => new TestingPlatformTests(restored), t => t.A_run_says_not_run_and_why_of_an_explicit_test_a_groups_run_left_out_and_of_a_project_that_gave_no_result(unanswered));
        }
        finally
        {
            TestFolders.Delete(settings);
            TestFolders.Delete(unanswered);
            TestFolders.Delete(xunit);
        }
    }

    /// <summary>A run with coverage measures a VSTest project's and two platform projects' tests over one library as one,
    /// marks the lines they ran in the gutter, counts them in the Coverage window and exports them.</summary>
    [AvaloniaFact]
    public void A_run_with_coverage_over_vstest_and_platform_projects_marks_counts_and_exports_as_one()
    {
        string coverage = PathNames.Canonical(TestFolders.Create("mtp-"));
        string shapes = TestingPlatformCoverageTests.WriteSuite(coverage, xunitV3: true);
        RestoreSuite(coverage, "the coverage Testing Platform suite to restore");
        try
        {
            Flow.StepApart("a run with coverage of a vstest project and an mstest and an xunit v3 project on the platform runs their tests marks the lines they ran in the gutter counts them in the coverage window and exports them",
                () => new TestingPlatformCoverageTests(restored), t => t.A_run_with_coverage_of_a_vstest_and_two_platform_projects_runs_their_tests_marks_the_lines_they_ran_counts_them_and_exports_them(coverage, shapes));
        }
        finally
        {
            TestFolders.Delete(coverage);
        }
    }

    /// <summary>Continuous testing asked once at the first run reruns only the tests that ran a line saved, marks each
    /// line with how they ended, waits for manual runs and builds, and runs nothing once turned off.</summary>
    [AvaloniaFact]
    public void Continuous_testing_reruns_only_tests_covering_a_saved_line_and_stops_when_turned_off()
    {
        string continuous = PathNames.Canonical(TestFolders.Create("mtp-"));
        // The VSTest project's run settings don't read, which VSTest's runner says as it reads them on a worker of its own.
        string shapes = TestingPlatformCoverageTests.WriteSuite(continuous, xunitV3: false, unreadSettings: true);
        RestoreSuite(continuous, "the continuous testing suite to restore");
        try
        {
            Flow.StepApart("continuous testing asked once at the first run reruns only the tests that ran a line saved and marks each line with how they ended, and nothing once off",
                () => new TestingPlatformCoverageTests(restored), t => t.Continuous_testing_asked_once_reruns_only_the_tests_that_ran_a_line_saved_and_nothing_once_off(continuous, shapes));
        }
        finally
        {
            TestFolders.Delete(continuous);
        }
    }

    /// <summary>Run All over an xUnit v3 project holding an explicit test and one whose theory's rows are of the process that
    /// looks for them, so its run finds none of those found: the tally counts and says why of each test asked that gave no
    /// result, each such row says why; the explicit test chosen by name beside another runs with it, and its project's run
    /// leaves it out again, saying why, until the project's testconfig.json turns xUnit's explicit option on.</summary>
    private void A_run_says_not_run_and_why_of_an_explicit_test_a_groups_run_left_out_and_of_a_project_that_gave_no_result(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Tree(window);
        Ui.WaitFor(() => Method(window, "Adds") is not null && Method(window, "Rolls") is not null, "both projects' tests read from the code");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Adds")?.State is TestState.Passed or TestState.Failed, "the run of every test", TimeSpan.FromSeconds(240));
        string tally = System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern};", ";");
        Assert.True(tally == $"Tests passed: 1, failed: 0, not run: 3 of 4; Rolls.Tests ({TestProjects.Framework}) gave no result for any of the 2 tests asked of it; " +
            "Only_when_asked is explicit: it runs only when chosen by name",
            $"The run did not account for the explicit test and the project that gave no result: '{window.BottomPanel.Tests.Status}'");
        Assert.Equal(window.Tests.Summary.English, window.BottomPanel.Tests.Status);
        TestNode explicitly = Method(window, "Only_when_asked")!;
        Assert.True(explicitly.State == TestState.NotRun && explicitly.Details == "Not run\nThe test is explicit: it runs only when chosen by name",
            $"The explicit test Run All left out did not say why it was not run ({explicitly.State}):\n{explicitly.Details}");
        TestNode rolls = Method(window, "Rolls")!;
        Assert.Equal(2, rolls.Children.Count);
        Assert.All(rolls.Children, row => Assert.True(row.State == TestState.NotRun
            && row.Details == $"Not run\nRolls.Tests ({TestProjects.Framework}) gave no result for any of the 2 tests asked of it",
            $"{row.Name}, a row its run never found, did not say why it was not run ({row.State}):\n{row.Details}"));

        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [Method(window, "Adds")!, explicitly]), "the run of the explicit test chosen beside another",
            TimeSpan.FromSeconds(180));
        string picked = System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty);
        Assert.True(picked == "Tests passed: 2, failed: 0 of 2" && Method(window, "Only_when_asked")!.State == TestState.Passed,
            $"The explicit test chosen by name beside another did not run with it: {window.BottomPanel.Tests.Status}\n{Method(window, "Only_when_asked")!.Details}");

        TestNode sums = window.Tests.Tree.Rows.Single(r => r.Kind == TestNodeKind.Project && r.Name == "Sums.Tests");
        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [sums]), "the run of the explicit test's project", TimeSpan.FromSeconds(180));
        string project = System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern};", ";");
        Assert.True(project == "Tests passed: 1, failed: 0, not run: 1 of 2; Only_when_asked is explicit: it runs only when chosen by name"
            && Method(window, "Only_when_asked")!.State == TestState.NotRun,
            $"Its project's run did not leave the explicit test out, saying why: {window.BottomPanel.Tests.Status}\n{Method(window, "Only_when_asked")!.Details}");

        // The project's own testconfig.json, which its build puts beside its program, turns xUnit's explicit option on (#2582).
        Write(solution, "Sums.Tests/testconfig.json", "{\n  // the person's own\n  \"xUnit\": { \"explicit\": \"on\" }\n}\n");
        Ui.Launched(window, window.Tests.RunAsync(window.Folder!), "Run All with xUnit's explicit option on", TimeSpan.FromSeconds(240));
        string on = System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern};", ";");
        Assert.True(on == $"Tests passed: 2, failed: 0, not run: 2 of 4; Rolls.Tests ({TestProjects.Framework}) gave no result for any of the 2 tests asked of it"
            && Method(window, "Only_when_asked")!.State == TestState.Passed,
            $"Run All with the project's explicit option on did not run its explicit test: {window.BottomPanel.Tests.Status}\n{Method(window, "Only_when_asked")!.Details}");
        window.Close();
    }

    private void An_xunit_v3_project_on_the_platform_alone_shows_its_tests_from_code_and_run_all_reports_pass_fail_and_skip_with_output_and_times(string folder)
    {
        MainWindow window = Open(folder);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    SumTests", "      Doubles", "      Not_yet", "      Takes_a_while", "      Two_and_two_make_five", "      Two_and_two_make_four"],
            Shown(window));
        Assert.Contains(new TestMark(4, TestMarkKind.NotRun), editor.TestMarks);
        Assert.Contains(new TestMark(7, TestMarkKind.NotRun), editor.TestMarks);
        IdeErrors.Flush();
        string runnerLog = Path.Combine(IdeErrors.LogFolder, "vstest.log");
        int logged = File.Exists(runnerLog) ? Ui.Shared(runnerLog).Length : 0;

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Two_and_two_make_four")?.State is TestState.Passed or TestState.Failed, "the run of every test", TimeSpan.FromSeconds(180));
        TestNode four = Method(window, "Two_and_two_make_four")!;
        Assert.True(four.State == TestState.Passed, $"An xUnit v3 test on the Testing Platform alone did not pass, so the project was not run through the platform's protocol:\n{four.Details}\n{window.BottomPanel.Tests.Status}");
        Assert.Equal("Tests passed: 4, failed: 1, skipped: 1 of 6", System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty));
        Assert.Contains("adding two and two", four.Details, StringComparison.Ordinal);
        TestNode five = Method(window, "Two_and_two_make_five")!;
        Assert.Equal(TestState.Failed, five.State);
        Assert.Contains("SumTests.cs:line 18", five.Details, StringComparison.Ordinal);
        TestNode skipped = Method(window, "Not_yet")!;
        Assert.Equal(TestState.Skipped, skipped.State);
        Assert.Contains("later", skipped.Details, StringComparison.Ordinal);
        Assert.True(Method(window, "Takes_a_while")!.Duration >= TimeSpan.FromMilliseconds(60),
            $"A test that sleeps 80 ms took {Method(window, "Takes_a_while")!.Duration.TotalMilliseconds} ms by the tree, which has not the platform's time for it");
        Assert.Equal(TestState.Failed, window.Tests.Tree.Roots[0].State);
        Assert.Contains(new TestMark(7, TestMarkKind.Passed), editor.TestMarks);
        Assert.Contains(new TestMark(15, TestMarkKind.Failed), editor.TestMarks);
        // The test host said what it found, in the runner's log.
        IdeErrors.Flush();
        Assert.Matches(@"Discovery complete in Sums\.Tests\.dll \(net10\.0\): 6 tests found", Ui.Shared(runnerLog)[Math.Min(logged, Ui.Shared(runnerLog).Length)..]);
        window.Close();
    }

    private void A_theorys_rows_found_by_the_platform_and_made_by_its_run_land_under_their_method(string folder)
    {
        // xUnit cannot list a theory's rows of a record before it runs them: the run makes them.
        Write(folder, "ShapeTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic sealed record Shape(int Sides);\n\npublic class ShapeTests\n{\n" +
            "    public static IEnumerable<object[]> Shapes => [[new Shape(3)], [new Shape(4)]];\n\n" +
            "    [Theory]\n    [MemberData(nameof(Shapes))]\n    public void Has_sides(Shape shape) => Assert.True(shape.Sides > 2);\n}\n");
        MainWindow window = Open(folder);
        Tree(window);
        TestNode doubles = Method(window, "Doubles")!;
        TestNode sides = Method(window, "Has_sides")!;

        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [doubles, sides]), "the theories' run", TimeSpan.FromSeconds(180));
        Assert.Same(doubles, Method(window, "Doubles"));
        Assert.Equal(["Doubles(value: 1, twice: 2)", "Doubles(value: 2, twice: 4)"], doubles.Children.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.All(doubles.Children, r => Assert.Equal(TestState.Passed, r.State));
        Assert.Equal(["Has_sides(shape: Shape { Sides = 3 })", "Has_sides(shape: Shape { Sides = 4 })"], sides.Children.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.All(sides.Children, r => Assert.Equal(TestState.Passed, r.State));
        Assert.Equal(TestState.NotRun, Method(window, "Two_and_two_make_four")!.State);

        window.Tests.Tree.Toggle(doubles);
        TestNode row = doubles.Children[0];
        Assert.Equal(window.Tests.Tree.Rows.IndexOf(doubles) + 1, window.Tests.Tree.Rows.IndexOf(row));
        Tree(window).SelectedItem = row;
        Ui.Settle();
        Assert.Equal("Passed", Details(window).Document.Snapshot.ToString());
        window.Close();
    }

    private void Stop_ends_a_run_on_the_platform_and_its_test_host_keeping_what_ran(string folder)
    {
        string host = Path.Combine(folder, "running.txt");
        Write(folder, "SlowTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SlowTests\n{\n    [Fact]\n    public void Waits()\n    {\n" +
            $"        File.WriteAllText(@\"{host}\", Environment.ProcessId.ToString());\n" +
            "        Thread.Sleep(TimeSpan.FromMinutes(5));\n    }\n}\n");
        MainWindow window = Open(folder);

        Assert.True(window.Perform(AppActions.RunAllTests));
        int testHost = Processes.WrittenId(host, "the test host running the tests");
        Assert.True(window.Perform(AppActions.StopTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run to stop", TimeSpan.FromSeconds(60));
        Assert.True(Processes.Gone(testHost, TimeSpan.FromSeconds(30)), $"The test host ({Processes.Describe(testHost)}) still ran after Stop");
        Assert.EndsWith(", stopped", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        Assert.Equal(TestState.NotRun, Method(window, "Waits")!.State);
        window.Close();
    }

    private static void WriteMixedSuite(string solution)
    {
        Write(solution, "Vs.Tests/Vs.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n" +
            $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n" +
            $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n</Project>\n");
        Write(solution, "Vs.Tests/AddTests.cs", "using Xunit;\n\nnamespace Vs.Tests;\n\npublic class AddTests\n{\n    [Fact]\n    public void Adds() => Assert.Equal(3, 1 + 2);\n}\n");
        // MSTest on its own runner: an executable with no test SDK, which vstest.console could not run.
        Write(solution, "Store.Tests/Store.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <OutputType>Exe</OutputType>\n" +
            "    <EnableMSTestRunner>true</EnableMSTestRunner>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"MSTest.TestFramework\" Version=\"{TestPackages.MSTestRunner}\" />\n    <PackageReference Include=\"MSTest.TestAdapter\" Version=\"{TestPackages.MSTestRunner}\" />\n  </ItemGroup>\n</Project>\n");
        Write(solution, "Store.Tests/StoreTests.cs",
            "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Store.Tests;\n\n[TestClass]\npublic class StoreTests\n{\n" +
            "    [TestMethod]\n    public void Keeps() => Assert.AreEqual(2, 1 + 1);\n\n" +
            "    [TestMethod]\n    [DataRow(1)]\n    [DataRow(2)]\n    public void Counts(int items) => Assert.IsTrue(items > 0);\n\n" +
            "    [TestMethod]\n    [DataRow(1, DisplayName = \"Repeats (same)\")]\n    [DataRow(2, DisplayName = \"Repeats (same)\")]\n" +
            "    [DataRow(3, DisplayName = \"Repeats (same)\")]\n    public void Repeats(int items) => Assert.IsTrue(items > 0);\n}\n");
        Write(solution, "Suite.slnx", "<Solution>\n  <Project Path=\"Vs.Tests/Vs.Tests.csproj\" />\n  <Project Path=\"Store.Tests/Store.Tests.csproj\" />\n</Solution>\n");
    }

    private void A_solution_of_a_vstest_project_and_an_mstest_project_on_the_platform_shows_both_in_one_tree_and_run_all_runs_both(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Tree(window);
        Ui.WaitFor(() => Method(window, "Keeps") is not null && Method(window, "Adds") is not null, "both projects' tests read from the code");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Keeps")?.State is not (null or TestState.NotRun or TestState.Running), "the run of every test", TimeSpan.FromSeconds(240));
        Assert.True(Method(window, "Adds")!.State == TestState.Passed, $"The VSTest project's test did not pass:\n{Method(window, "Adds")!.Details}\n{window.BottomPanel.Tests.Status}");
        Assert.True(Method(window, "Keeps")!.State == TestState.Passed, $"The MSTest project on the platform's runner did not pass:\n{Method(window, "Keeps")!.Details}\n{window.BottomPanel.Tests.Status}");
        Assert.Equal("Tests passed: 7, failed: 0 of 7", System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty));
        window.Tests.Tree.Toggle(Method(window, "Counts")!);
        window.Tests.Tree.Toggle(Method(window, "Repeats")!);
        // Rows of one name are told apart by the order they came in.
        Assert.Equal(
            [
                "Vs.Tests", "  Vs.Tests", "    AddTests", "      Adds",
                "Store.Tests", "  Store.Tests", "    StoreTests", "      Counts", "        Counts (1)", "        Counts (2)", "      Keeps",
                "      Repeats", "        Repeats (same)", "        Repeats (same) (2)", "        Repeats (same) (3)",
            ],
            Shown(window));
        window.Close();
    }
}

/// <summary>What a project's run settings file says reaches its tests on the platform: MSTest's runner reads a parameter
/// from them as VSTest's adapter does, and a variable reaches xUnit v3's tests too, whose runner reads no run settings. A
/// step of <see cref="TestingPlatformTests"/>' flow.</summary>
public sealed class TestingPlatformSettingsTests : TestingPlatformFolders
{
    public TestingPlatformSettingsTests(RestoredFolders restored)
        : base(restored)
    {
    }

    internal static void WriteSettingsSuite(string solution)
    {
        const string Named = "    <RunSettingsFilePath>$(MSBuildProjectDirectory)/../settled.runsettings</RunSettingsFilePath>\n  </PropertyGroup>";
        Write(solution, "settled.runsettings", NUnitFolders.RunSettings);
        Write(solution, "Store.Tests/Store.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <OutputType>Exe</OutputType>\n" +
            $"    <EnableMSTestRunner>true</EnableMSTestRunner>\n{Named}\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"MSTest.TestFramework\" Version=\"{TestPackages.MSTestRunner}\" />\n    <PackageReference Include=\"MSTest.TestAdapter\" Version=\"{TestPackages.MSTestRunner}\" />\n  </ItemGroup>\n</Project>\n");
        Write(solution, "Store.Tests/StoreTests.cs",
            "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Store.Tests;\n\n[TestClass]\npublic class StoreTests\n{\n    public TestContext TestContext { get; set; } = null!;\n\n" +
            "    [TestMethod]\n    public void Reads_the_parameter() => Assert.AreEqual(\"the parameter\", TestContext.Properties[\"who\"]);\n\n" +
            "    [TestMethod]\n    public void Reads_the_variable() => Assert.AreEqual(\"the run settings\", System.Environment.GetEnvironmentVariable(\"SETTLED_BY\"));\n}\n");
        Write(solution, "Sums.Tests/Sums.Tests.csproj", XunitProject.Replace("  </PropertyGroup>", Named, StringComparison.Ordinal));
        Write(solution, "Sums.Tests/SumTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SumTests\n{\n    [Fact]\n    public void Reads_it_too() => Assert.Equal(\"the run settings\", Environment.GetEnvironmentVariable(\"SETTLED_BY\"));\n}\n");
        Write(solution, "Suite.slnx", "<Solution>\n  <Project Path=\"Store.Tests/Store.Tests.csproj\" />\n  <Project Path=\"Sums.Tests/Sums.Tests.csproj\" />\n</Solution>\n");
    }

    internal void A_projects_run_settings_reach_its_tests_on_mstests_runner_and_their_variables_those_of_a_runner_that_reads_none(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Tree(window);
        Ui.WaitFor(() => Method(window, "Reads_the_parameter") is not null && Method(window, "Reads_it_too") is not null, "both projects' tests read from the code");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Reads_it_too")?.State is not (null or TestState.NotRun or TestState.Running), "the run of every test", TimeSpan.FromSeconds(240));
        foreach (string test in new[] { "Reads_the_parameter", "Reads_the_variable", "Reads_it_too" })
        {
            Assert.True(Method(window, test)!.State == TestState.Passed, $"{test} ran without what its project's run settings say:\n{Method(window, test)!.Details}");
        }
        window.Close();
    }
}

/// <summary>Coverage measured as a run of tests runs, a step of <see cref="TestingPlatformTests"/>' flow: a VSTest project's
/// tests through Coverlet's collector and platform projects' under Coverlet's console over a copy of their output (an xUnit
/// v3 project as its template makes it among them, which ids its tests by where its assembly lies), all over one library,
/// whose branches the runs take together.</summary>
public sealed class TestingPlatformCoverageTests : TestingPlatformFolders
{
    /// <summary>The library the projects test: a method the VSTest and MSTest projects each run, one whose two branches each
    /// runs one of and whose last line one leaves a branch of untaken, one none runs, and one the xUnit v3 project's alone run.
    /// Its first line holds a U+2028, which ends a line for the compiler and not for the editor, so every line the PDB names
    /// is one past the editor's.</summary>
    private const string Measured =
        "namespace Shapes; /* measured\u2028by the suites */\n\npublic static class Measure\n{\n    public static int Twice(int value) => value * 2;\n\n" +
        "    public static int Sign(int value)\n    {\n        if (value > 0)\n        {\n            return 1;\n        }\n        return value < 0 ? -1 : 0;\n    }\n\n" +
        "    public static int Never(int value)\n    {\n        return value - 1;\n    }\n\n    public static int Thrice(int value) => value * 3;\n}\n";

    public TestingPlatformCoverageTests(RestoredFolders restored)
        : base(restored)
    {
    }

    /// <summary>Writes the coverage solution (VSTest + MSTest over Shapes, plus xUnit v3 when <paramref name="xunitV3"/>,
    /// and malformed run settings on the VSTest project when <paramref name="unreadSettings"/>) into <paramref name="solution"/>,
    /// returning the library's file path.</summary>
    internal static string WriteSuite(string solution, bool xunitV3 = false, bool unreadSettings = false)
    {
        string shapes = Write(solution, "Shapes/Measure.cs", Measured);
        Write(solution, "Shapes/Shapes.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        const string Library = "  <ItemGroup>\n    <ProjectReference Include=\"../Shapes/Shapes.csproj\" />\n  </ItemGroup>\n</Project>";
        if (unreadSettings)
        {
            Write(solution, "Vs.Tests/Unread.runsettings", "<RunSettings>\n  <RunConfiguration>\n");
        }
        Write(solution, "Vs.Tests/Vs.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n" +
            (unreadSettings ? "    <RunSettingsFilePath>Unread.runsettings</RunSettingsFilePath>\n" : string.Empty) + "  </PropertyGroup>\n" +
            $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n" +
            $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n{Library}\n");
        Write(solution, "Vs.Tests/MeasureTests.cs",
            "using Xunit;\n\nnamespace Vs.Tests;\n\npublic class MeasureTests\n{\n    [Fact]\n    public void Doubles() => Assert.Equal(4, Shapes.Measure.Twice(2));\n\n" +
            "    [Fact]\n    public void Signs_a_positive() => Assert.Equal(1, Shapes.Measure.Sign(5));\n}\n");
        Write(solution, "Store.Tests/Store.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <OutputType>Exe</OutputType>\n" +
            "    <EnableMSTestRunner>true</EnableMSTestRunner>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"MSTest.TestFramework\" Version=\"{TestPackages.MSTestRunner}\" />\n    <PackageReference Include=\"MSTest.TestAdapter\" Version=\"{TestPackages.MSTestRunner}\" />\n  </ItemGroup>\n{Library}\n");
        Write(solution, "Store.Tests/SignTests.cs",
            "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Store.Tests;\n\n[TestClass]\npublic class SignTests\n{\n" +
            "    [TestMethod]\n    public void Signs_a_negative() => Assert.AreEqual(-1, Shapes.Measure.Sign(-5));\n\n" +
            "    [TestMethod]\n    public void Doubles_too() => Assert.AreEqual(6, Shapes.Measure.Twice(3));\n}\n");
        if (xunitV3)
        {
            // As xUnit v3's template writes it: its own program, with the test SDK and VSTest adapter beside it.
            Write(solution, "Sizes.Tests/Sizes.Tests.csproj",
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <OutputType>Exe</OutputType>\n  </PropertyGroup>\n" +
                $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n" +
                $"    <PackageReference Include=\"xunit.v3\" Version=\"{AvaloniaApp.Metadata("XunitVersion")}\" />\n" +
                $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{AvaloniaApp.Metadata("XunitRunnerVersion")}\" />\n  </ItemGroup>\n{Library}\n");
            Write(solution, "Sizes.Tests/ThriceTests.cs",
                "using Xunit;\n\nnamespace Sizes.Tests;\n\npublic class ThriceTests\n{\n    [Fact]\n    public void Triples() => Assert.Equal(9, Shapes.Measure.Thrice(3));\n\n" +
                "    [Theory]\n    [InlineData(1, 3)]\n    [InlineData(2, 6)]\n    public void Triples_each(int value, int thrice) => Assert.Equal(thrice, Shapes.Measure.Thrice(value));\n}\n");
        }
        Write(solution, "Suite.slnx", "<Solution>\n  <Project Path=\"Shapes/Shapes.csproj\" />\n  <Project Path=\"Vs.Tests/Vs.Tests.csproj\" />\n  <Project Path=\"Store.Tests/Store.Tests.csproj\" />\n" +
            (xunitV3 ? "  <Project Path=\"Sizes.Tests/Sizes.Tests.csproj\" />\n" : string.Empty) + "</Solution>\n");
        return shapes;
    }

    internal void Continuous_testing_asked_once_reruns_only_the_tests_that_ran_a_line_saved_and_nothing_once_off(string solution, string shapes)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.OpenFolder(solution);
        Ui.Settle();
        Tree(window);
        Ui.WaitFor(() => Method(window, "Signs_a_negative") is not null, "the platform project's tests read from the code");

        // The person's first run of tests in the folder's repository asks, over its results once it has ended, whether to test continuously.
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.PumpUntil(() => window.Tests.IsBusy, "the person's first run begun");
        Assert.Null(window.Questions.Showing(Declared.ContinuousTesting));
        Ui.WaitFor(() => window.Questions.Showing(Declared.ContinuousTesting) is not null, "the question whether to test continuously, after the first run of tests", TimeSpan.FromSeconds(300));
        Assert.False(window.Tests.IsBusy, "The question came before the run had ended");
        Ui.Click(window.Questions.Showing(Declared.ContinuousTesting)!.Yes);
        Assert.True(window.Questions.Answered(Declared.ContinuousTesting), "Yes was not kept as the repository's answer");
        Ui.WaitFor(() => !window.Tests.IsBusy && window.Continuous is { Rounds: > 0, IsRunning: false }
            && (window.Continuous.Map.Tests.Count > 0 || window.Continuous.Said.Key == nameof(TestingWords.ContinuousCouldNotRun)),
            () => $"continuous testing's first round, after the person's run: {window.Continuous.Said}", TimeSpan.FromSeconds(300));
        // What its runners say on threads of their own reaches the Build window's console on the window's, the round going on.
        Assert.True(window.Continuous.Map.Tests.Count > 0, $"Continuous testing's round, its runner saying the run settings were left out, ended: {window.Continuous.Said}");
        Assert.Equal(["Doubles", "Doubles_too", "Signs_a_negative", "Signs_a_positive"], window.Continuous.LastRan.Select(t => t.Method[(t.Method.LastIndexOf('.') + 1)..]).Order());
        // The Unit Tests window's toggle stands pressed while it is on, its tip what the round came to.
        Avalonia.Controls.Primitives.ToggleButton toggle = window.BottomPanel.Tests.ContinuousToggle;
        // What the round came to is a run's tally, as a run of the person's says it.
        Assert.True(toggle.IsChecked == true && ActionTips.Of(toggle) is { } after && after.StartsWith("Testing continuously: Tests passed: 4, failed: 0 of 4 in ", StringComparison.Ordinal),
            $"Continuous Testing's toggle stood {(toggle.IsChecked == true ? "pressed" : "unpressed")}, its tip {ActionTips.Of(toggle)}, after its first round");

        // Each line of the library shows how the tests that run it ended; a press on one lists them.
        window.OpenFile(shapes);
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.Reach is { Count: > 0 }, () => $"the library's lines marked from the map: {window.Continuous.Said}");
        Assert.True(document.Reach!.At(12) is { State: ReachState.Passed, Tests: [{ } negative] } && negative.EndsWith("Signs_a_negative", StringComparison.Ordinal),
            $"Sign's last line, which Signs_a_negative alone runs, was marked {document.Reach.At(12)}");
        Assert.True(document.Reach.At(8) is { State: ReachState.Passed, Tests.Length: 2 }, $"Sign's if, which both projects' tests of Sign run, was marked {document.Reach.At(8)}");
        Assert.Equal(ReachState.Unreached, document.Reach.At(17)?.State);
        CodeEditor editor = window.EditorArea.CodeEditor;
        double x = Enumerable.Range(0, 400).First(x => editor.IsOnGutterColumn(editor.Gutter!.Coverage, new Avalonia.Point(x, 0))) + 3;
        Ui.Click(editor, new Avalonia.Point(x, editor.PointOf(document.Text.Snapshot.GetLineStart(12)).Y + (editor.LineHeight / 2)));
        ContextMenu pressed = window.ReachMenu ?? throw new Xunit.Sdk.XunitException("A press on line 13's mark opened no menu of its tests");
        string[] Said(ContextMenu menu) => [.. menu.Items.OfType<MenuItem>().Select(i => $"{i.Header}{(ToolTip.GetTip(i) is string why ? $" (greyed: {why})" : string.Empty)}")];
        Assert.Equal(["Line 13, run by 1 test", "Signs_a_negative (passed)", "Run This Test"], Said(pressed));
        Assert.True(pressed.IsOpen && pressed.Placement == PlacementMode.Pointer, $"The mark's menu opened {(pressed.IsOpen ? $"at {pressed.Placement}" : "shut")}, not at the pointer");
        pressed.Close();
        // Tests Running This Line opens the same menu under the caret's line, greyed with why on a line no test runs.
        editor.GoTo(new TextPosition(17, 8));
        Assert.Equal("Continuous testing has mapped no test to line 18", window.Actions.WhyNot(AppActions.TestsAtLine, window.Actions.Context())?.Shown);
        editor.GoTo(new TextPosition(12, 8));
        Assert.True(window.Perform(AppActions.TestsAtLine));
        Ui.Settle();
        Assert.True(window.ReachMenu is { IsOpen: true, Placement: PlacementMode.BottomEdgeAlignedLeft } atCaret && !ReferenceEquals(atCaret, pressed) && Said(atCaret).SequenceEqual(Said(pressed)),
            $"Tests Running This Line opened [{string.Join(", ", window.ReachMenu is { } shown ? Said(shown) : [])}], not the mark's menu under the caret's line");
        window.ReachMenu.Close();
        // An agent's test_list of the line answers from the same map.
        string reaching = ((ModelContextProtocol.Protocol.TextContentBlock)Ui.Await(new Passenger.App.Mcp.PassengerTools(window).TestsList(path: shapes, line: 13),
            "the tests an agent asks run line 13").Content[0]).Text;
        Assert.True(reaching.Contains("Signs_a_negative", StringComparison.Ordinal) && !reaching.Contains("Doubles", StringComparison.Ordinal),
            $"test_list of line 13, which Signs_a_negative alone runs, answered {reaching}");

        // A line saved changed reruns the one test that ran it of either project's, which now fails, and the lines it runs say so.
        int rounds = window.Continuous.Rounds;
        Typing.Replace(window, "value < 0 ? -1", "value < 0 ? -2");
        Assert.True(window.Perform(AppActions.Save));
        // While the round runs, a ring turns round the toggle, its tip the round's stage.
        Ui.PumpUntil(() => window.Continuous.ShowsRound, "the round the save brought begun");
        Assert.True(toggle.Content is Panel { Children: [_, WorkingRing] } && ActionTips.Of(toggle) is { } stage && stage.StartsWith("Testing continuously:", StringComparison.Ordinal),
            $"Continuous Testing's toggle showed no round under way, its tip {ActionTips.Of(toggle)}");
        Ui.WaitFor(() => window.Continuous is { IsRunning: false } && window.Continuous.Rounds > rounds && window.Continuous.LastRan.Count > 0,
            () => $"the round the save brought: {window.Continuous.Said}", TimeSpan.FromSeconds(300));
        Assert.Equal(["Signs_a_negative"], window.Continuous.LastRan.Select(t => t.Method[(t.Method.LastIndexOf('.') + 1)..]));
        Ui.WaitFor(() => document.Reach?.At(12)?.State == ReachState.Failed, () => $"Sign's last line marked failed: {document.Reach?.At(12)}");
        Assert.Equal(ReachState.Passed, document.Reach!.At(4)?.State);

        // A save that breaks the build is built once, and its change waits for the next save, which builds it.
        rounds = window.Continuous.Rounds;
        Typing.Replace(window, "value < 0 ? -2", "value < 0 ? -2 +");
        Assert.True(window.Perform(AppActions.Save));
        Ui.WaitFor(() => window.Continuous is { IsRunning: false } && window.Continuous.Rounds > rounds,
            () => $"the round the broken save brought: {window.Continuous.Said}", TimeSpan.FromSeconds(300));
        Assert.Contains("could not build", window.Continuous.Said.English, StringComparison.Ordinal);
        int failed = window.Continuous.Rounds;
        Ui.Hold(TimeSpan.FromSeconds(3), "the second a round given back its changes would wait before it began again");
        Ui.Settle();
        Assert.True(window.Continuous.Rounds == failed && !window.Continuous.IsRunning,
            $"A build that failed was built again {window.Continuous.Rounds - failed} times with no save, saying {window.Continuous.Said}");
        Typing.Replace(window, "value < 0 ? -2 +", "value < 0 ? -2");
        Assert.True(window.Perform(AppActions.Save));
        Ui.WaitFor(() => window.Continuous is { IsRunning: false } && window.Continuous.Rounds > failed,
            () => $"the round the mended save brought: {window.Continuous.Said}", TimeSpan.FromSeconds(300));
        Assert.DoesNotContain("could not build", window.Continuous.Said.English, StringComparison.Ordinal);

        // The person's next run asks nothing, and the toggle says continuous testing waits for it.
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.PumpUntil(() => window.Tests.IsBusy, "the person's second run begun");
        Assert.True(ActionTips.Of(toggle)?.StartsWith("Continuous testing waits: ", StringComparison.Ordinal) == true,
            $"Continuous Testing's toggle said {ActionTips.Of(toggle)} as the person's run began, not that it waits for it");
        Ui.WaitFor(() => !window.Tests.IsBusy, () => $"the person's second run: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(300));
        Assert.Null(window.Questions.Showing(Declared.ContinuousTesting));

        // The person's build is waited for too, said as the clause the toggle's sentence goes on with, as the run's is.
        Task<Passenger.App.Run.BuildOutcome> building = window.BuildAsync();
        Ui.PumpUntil(() => window.IsBuilding, "the person's build begun");
        Assert.Equal("Continuous testing waits: a build is running", ActionTips.Of(toggle));
        Assert.True(Ui.Await(building, "the person's build", TimeSpan.FromSeconds(300)).Succeeded, "The person's build of the suite failed");
        window.ShowToolWindow(ToolWindowIds.Tests);
        Ui.Settle();

        // Turned off by its toggle, a save runs nothing, and what it built for the folder is gone.
        Ui.Click(toggle);
        Assert.True(!window.Continuous.IsOn && toggle.IsChecked == false && ActionTips.Of(toggle) == "Continuous Testing",
            $"Continuous Testing's toggle left it {(window.Continuous.IsOn ? "on" : "off")}, the toggle {(toggle.IsChecked == true ? "pressed" : "unpressed")}, its tip {ActionTips.Of(toggle)}");
        Ui.WaitFor(() => !Directory.Exists(window.Continuous.Root!), () => $"the folder's cache, {window.Continuous.Root}, removed as continuous testing was turned off");
        rounds = window.Continuous.Rounds;
        Typing.Replace(window, "value < 0 ? -2", "value < 0 ? -1");
        Assert.True(window.Perform(AppActions.Save));
        Ui.Hold(TimeSpan.FromSeconds(3), "the folder's watcher hearing the save");
        Ui.Settle();
        Assert.Equal(rounds, window.Continuous.Rounds);
        Assert.Null(document.Reach);
        window.Close();
    }

    internal void A_run_with_coverage_of_a_vstest_and_two_platform_projects_runs_their_tests_marks_the_lines_they_ran_counts_them_and_exports_them(string solution, string shapes)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        window.OpenFile(shapes);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Tree(window);
        Ui.WaitFor(() => Method(window, "Doubles") is not null && Method(window, "Signs_a_negative") is not null && Method(window, "Triples") is not null,
            "the three projects' tests read from the code");

        Assert.True(window.Perform(AppActions.CoverAllTests));
        // A line typed above the code as the tests built of it run (#4249).
        Ui.PumpUntil(() => window.Tests.RunMethods.Count > 0, "the tests to be built and to run", TimeSpan.FromSeconds(300));
        Assert.True(window.Tests.IsBusy, $"The run ended before anything could be typed: {window.BottomPanel.Tests.Status}");
        editor.Focus();
        editor.GoTo(new TextPosition(0, 0));
        Ui.Press(window, "ENTER", settle: false);
        Ui.WaitFor(() => !window.Tests.IsBusy && window.Tests.Coverage is not null, () => $"the run with coverage: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(300));
        // The xUnit v3 project's fact and theory rows ran under Coverlet too, where its copy ids them otherwise than the build.
        Assert.True(System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern};", ";") == "Tests passed: 7, failed: 0 of 7; 72% of lines (8 of 11), 75% of branches (3 of 4) run",
            $"The run with coverage did not say it ran the three projects' seven tests and what they ran of the library's eleven lines of code: {window.BottomPanel.Tests.Status}\n{string.Join("\n", window.Tests.Unmeasured)}");
        Assert.True(Method(window, "Triples")!.State == TestState.Passed && Method(window, "Triples_each")!.Children is { Count: 2 } rows && rows.All(r => r.State == TestState.Passed),
            $"The xUnit v3 project's tests did not run under Coverlet: Triples {Method(window, "Triples")!.State}, Triples_each's rows [{string.Join(", ", Method(window, "Triples_each")!.Children.Select(r => $"{r.Name} {r.State}"))}]");
        EditorGutter gutter = editor.Gutter!;
        CoveredLines lines = gutter.Coverage.Lines!;
        Assert.True(lines.At(5) is { State: CoverageState.Covered } && lines.At(4) is null, $"The marks don't stand a line further down, as the code does since the run built it: {lines.At(4)}, {lines.At(5)}");
        Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Undo));
        // Lines from zero: Twice's, Sign's if (one branch each project's), Sign's last (its zero never), Never's and Thrice's.
        Assert.Equal(CoverageState.Covered, lines.At(20)?.State);
        Assert.Equal(CoverageState.Covered, lines.At(4)?.State);
        Assert.True(lines.At(8) is { State: CoverageState.Covered, Branches: 2, BranchesTaken: 2 },
            $"Sign's if, each of whose branches one project's test took, was not marked whole: {lines.At(8)}, so the two runs' branches were not taken together");
        Assert.True(lines.At(12) is { State: CoverageState.Partial, Branches: 2, BranchesTaken: 1 }, $"Sign's last line, whose zero no test takes, was marked {lines.At(12)}");
        Assert.Equal(CoverageState.Missed, lines.At(17)?.State);
        Assert.Null(lines.At(5));
        Assert.True(gutter.Coverage.Width(new Passenger.Editor.GutterFont(8, 16)) > 0, "The gutter took no room for the file's coverage");

        // The Coverage window came forward with the run's figures, the library alone measured.
        Ui.WaitFor(() => window.DockHost.IsShown(ToolWindowIds.Coverage), "the Coverage window brought forward by the run");
        CoverageView view = window.CoverageWindow;
        // The window says what the run measured as the run's tally said it.
        Assert.True(view.Summary == "72% of lines (8 of 11), 75% of branches (3 of 4) run" && window.BottomPanel.Tests.Status.EndsWith($"; {view.Summary}", StringComparison.Ordinal),
            $"The Coverage window said \"{view.Summary}\" of the run whose tally said \"{window.BottomPanel.Tests.Status}\"");
        // A person reading French reads each share as French writes a percentage.
        UiLanguage.Put(UiLanguage.Of("fr", LanguageSetting.Carried)!);
        try
        {
            Ui.Settle();
            string french = 0.72.ToString("P0", System.Globalization.CultureInfo.GetCultureInfo("fr"));
            Assert.True(view.Summary.Contains($"{french} des lignes", StringComparison.Ordinal), $"The Coverage window's summary in French does not say {french} of lines, as French writes 72%: \"{view.Summary}\"");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        Ui.Settle();
        view.ExpandAll();
        Ui.Settle();
        Assert.Equal(["Shapes 72% 8 of 11 75%", "  Shapes 72% 8 of 11 75%", "    Measure 72% 8 of 11 75%", "      Never 0% 0 of 3 —", "      Sign 100% 6 of 6 75%",
                "      Thrice 100% 1 of 1 —", "      Twice 100% 1 of 1 —"],
            view.Rows.Select(r => $"{new string(' ', r.Depth * 2)}{r.Node.Name} {CoverageCounts.Shown(r.Node.Counts.LineRate).English} {r.Node.Counts.LinesRun} of {r.Node.Counts.Lines} {CoverageCounts.Shown(r.Node.Counts.BranchRate).English}"));
        // A share's title sorts the most covered first, again the least.
        view.Sort(1);
        Assert.Equal("Never", view.Rows[6].Node.Name);
        view.Sort(1);
        Assert.Equal("Never", view.Rows[3].Node.Name);
        view.Filter = "Twice";
        Ui.Settle();
        Assert.Equal(["Shapes", "Shapes", "Measure", "Twice"], view.Rows.Select(r => r.Node.Name));
        view.Filter = string.Empty;
        Ui.Settle();
        // Copy writes a row's cells between tabs; a member's row goes to its first line as the editor counts it.
        MeasuredRow<CoverageNode> never = view.Rows.Single(r => r.Node.Name == "Never");
        Ui.Click(Ui.Row(view.GetVisualDescendants().OfType<TreeList>().Single(), never));
        Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Copy));
        Assert.Equal($"Never\t{CoverageCounts.Shown(0).Shown}\t{CoverageCounts.Shown(null).Shown}", Ui.Clipboard(window));
        Ui.DoubleClick(Ui.Row(view.GetVisualDescendants().OfType<TreeList>().Single(), never));
        Ui.WaitFor(() => editor.CaretPosition.Line == 16, () => $"Never's first line, its brace on line 17, gone to from its row: the caret stood on line {editor.CaretPosition.Line + 1}");

        // The marks keep to their code as lines are typed above it.
        editor.Focus();
        Ui.PlaceAfter(editor, "public static class Measure\n{");
        Ui.Press(window, "ENTER");
        Assert.Null(lines.At(4));
        Assert.Equal(CoverageState.Covered, lines.At(5)?.State);
        Assert.Equal(CoverageState.Missed, lines.At(18)?.State);
        // Saved so, closed and opened again, and with one line changed, which then has none.
        Assert.True(window.Perform(AppActions.Save), $"Save could not run: {window.Status}");
        Ui.Settle();
        Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Find(shapes)!), "The file's tab did not close");
        string[] written = File.ReadAllLines(shapes);
        written[18] += " // Changed";
        File.WriteAllLines(shapes, written);
        window.OpenFile(shapes);
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        gutter = editor.Gutter!;
        lines = gutter.Coverage.Lines!;
        Assert.True(lines.At(5) is { State: CoverageState.Covered } && lines.At(4) is null && lines.At(18) is null,
            $"Opened again, the file's marks don't stand on the lines measured: {lines.At(4)}, {lines.At(5)}, and {lines.At(18)} on the one changed");

        // Exported as one Cobertura report, where the person names.
        string exported = Path.Combine(solution, "coverage.cobertura.xml");
        window.PickCoverageExport = () => Task.FromResult<string?>(exported);
        Assert.True(window.Perform(AppActions.ExportCoverage));
        Ui.WaitFor(() => File.Exists(exported), () => $"the coverage exported: the window said {window.Status}");
        System.Xml.Linq.XElement report = System.Xml.Linq.XDocument.Load(exported).Root!;
        Assert.Equal(("0.7273", "0.75"), ((string?)report.Attribute("line-rate"), (string?)report.Attribute("branch-rate")));
        Assert.Equal(shapes, (string?)report.Descendants("class").Single(c => (string?)c.Attribute("name") == "Shapes.Measure").Attribute("filename"));

        Assert.True(window.Perform(AppActions.ClearCoverage));
        Assert.Null(gutter.Coverage.Lines);
        Assert.Empty(view.Rows);

        // Coverlet measures a copy of each platform project's output, so a run stopped partway leaves none of the build's instrumented.
        List<string> started = [];
        EventHandler<ChildStart> heard = (_, child) =>
        {
            lock (started)
            {
                started.Add(child.Command);
            }
        };
        ChildProcesses.Started += heard;
        window.ApplySettings(window.Settings with { LogEveryProgram = true });
        try
        {
            Assert.True(window.Perform(AppActions.CoverAllTests));
            Ui.WaitFor(() => !window.Tests.IsBusy && window.Tests.Coverage is not null, () => $"the second run with coverage: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(300));
        }
        finally
        {
            ChildProcesses.Started -= heard;
            window.ApplySettings(window.Settings with { LogEveryProgram = false });
        }
        string[] measured;
        lock (started)
        {
            measured = [.. started.Where(c => c.Contains("coverlet.console", StringComparison.Ordinal))];
        }
        string[] outputs = [$"Store.Tests{Path.DirectorySeparatorChar}bin", $"Sizes.Tests{Path.DirectorySeparatorChar}bin"];
        Assert.True(measured.Length == 2 && !measured.Any(m => outputs.Any(o => m.Contains(o, StringComparison.Ordinal))),
            $"Coverlet measured a platform project's build output in place, where it measures a copy: {string.Join(" | ", measured)}");
        window.Close();
    }
}

/// <summary>Debug Tests on Microsoft.Testing.Platform: a breakpoint inside a test stops it, and Stop as the test host
/// starts under the debugger ends the run saying why; and xUnit v3's newest line run and debugged on either runner.
/// Debugged through the window, so the class runs alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class TestingPlatformDebuggingTests(TestingPlatformDebugFixture fixture) : IClassFixture<TestingPlatformDebugFixture>
{
    /// <summary>Debug Tests at the caret stops at a breakpoint inside a test on the Testing Platform, a debugged run stops at a
    /// test's breakpoint and its own exception but never at a skip, Stop as a debugged run's test host starts leaves no test
    /// running and says why, and xUnit v3 4's projects are run, rerun and debugged on the platform and on VSTest.</summary>
    [AvaloniaFact]
    public void Debug_Tests_on_the_Testing_Platform_stops_inside_a_test_and_Stop_as_its_host_starts_leaves_none_running()
    {
        Flow.StepApart("debug tests at the caret stops at a breakpoint inside a test on the platform", () => new TestingPlatformDebuggingTests(fixture), t =>
        {
            t.Debug_tests_at_the_caret_stops_at_a_breakpoint_inside_a_test_on_the_platform();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("a debugged run stops at a test's breakpoint and its own exception but never at a skip", () => new TestingPlatformDebuggingTests(fixture), t =>
        {
            t.A_debugged_run_stops_at_a_tests_breakpoint_and_its_own_exception_but_never_at_a_skip();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("stop as a debugged run's test host starts leaves no test running and says why", () => new TestingPlatformDebuggingTests(fixture), t =>
        {
            t.Stop_as_a_debugged_runs_test_host_starts_leaves_no_test_running_and_says_why();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("xunit v3 4 projects as its template writes them on the platform and on vstest run rerun their failures run an explicit test chosen and stop at a breakpoint", () => new TestingPlatformDebuggingTests(fixture), t =>
        {
            t.Xunit_v3_four_projects_on_the_platform_and_on_vstest_run_rerun_their_failures_run_an_explicit_test_chosen_and_stop_at_a_breakpoint();
            OpenWindows.CloseAll();
        });
    }

    /// <summary>xUnit v3's newest line as its template writes a project today, on the platform (xunit.v3.mtp-v2) and on VSTest
    /// (xunit.v3.mtp-off, VSTest's SDK and xUnit's adapter), in one solution: Run All runs each project's tests and leaves its
    /// explicit test out, saying why; Rerun Failed runs the failures alone; the explicit tests chosen by name run; and Debug
    /// Tests at a test's line stops at its breakpoint on either runner.</summary>
    private void Xunit_v3_four_projects_on_the_platform_and_on_vstest_run_rerun_their_failures_run_an_explicit_test_chosen_and_stop_at_a_breakpoint()
    {
        string solution = fixture.SuiteFolder;
        string[] projects = ["Platform", "Vstest"];
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        TestingPlatformFolders.Tree(window);
        Ui.WaitFor(() => projects.All(name => TestingPlatformFolders.Method(window, $"{name}_only_when_asked") is not null), "both projects' tests read from the code");
        string States() => string.Join(", ", projects.SelectMany(name => (string[])[$"{name}_adds", $"{name}_fails", $"{name}_only_when_asked"])
            .Select(test => $"{test} {TestingPlatformFolders.Method(window, test)?.State}"));

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && projects.All(name => TestingPlatformFolders.Method(window, $"{name}_fails")?.State is TestState.Passed or TestState.Failed), "the run of every test", TimeSpan.FromSeconds(240));
        foreach (string name in projects)
        {
            Assert.True(TestingPlatformFolders.Method(window, $"{name}_adds")!.State == TestState.Passed && TestingPlatformFolders.Method(window, $"{name}_fails")!.State == TestState.Failed,
                $"Run All did not run {name}.Tests' tests on xUnit v3 4 ({States()}): {window.BottomPanel.Tests.Status}\n{TestingPlatformFolders.Method(window, $"{name}_adds")!.Details}");
            TestNode explicitly = TestingPlatformFolders.Method(window, $"{name}_only_when_asked")!;
            Assert.True(explicitly.State == TestState.NotRun && explicitly.Details == "Not run\nThe test is explicit: it runs only when chosen by name",
                $"Run All did not leave {name}.Tests' explicit test out saying why ({explicitly.State}):\n{explicitly.Details}");
        }

        Assert.True(window.Perform(AppActions.RerunFailedTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the rerun of the failures", TimeSpan.FromSeconds(240));
        string rerun = System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty);
        Assert.True(rerun == "Tests passed: 0, failed: 2 of 2", $"Rerun Failed did not run the two failures alone ({States()}): {window.BottomPanel.Tests.Status}");

        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [.. projects.Select(name => TestingPlatformFolders.Method(window, $"{name}_only_when_asked")!)]),
            "the run of the explicit tests chosen by name", TimeSpan.FromSeconds(240));
        Assert.True(projects.All(name => TestingPlatformFolders.Method(window, $"{name}_only_when_asked")!.State == TestState.Passed),
            $"The explicit tests chosen by name did not run ({States()}): {window.BottomPanel.Tests.Status}");

        foreach (string name in projects)
        {
            window.OpenFile(Path.Combine(solution, $"{name}.Tests", $"{name}Tests.cs"));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(9, 8));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.DebugTests);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, $"the stop in {name}_adds", TimeSpan.FromSeconds(180));
            Assert.Contains(new LineMark(9, LineMarkKind.ExecutionPoint), editor.LineMarks);
            Assert.Contains($"{name}_adds", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Tests.IsBusy, $"the debugged run of {name}_adds to end", TimeSpan.FromSeconds(60));
            Assert.Equal(TestState.Passed, TestingPlatformFolders.Method(window, $"{name}_adds")!.State);
            Ui.WaitFor(() => window.Debugger.Session is null || window.Debugger.Session.State == DebugState.Ended, $"{name}.Tests' test host to end once its run was done");
        }
        window.Close();
    }

    private void Debug_tests_at_the_caret_stops_at_a_breakpoint_inside_a_test_on_the_platform()
    {
        fixture.Reset();
        MainWindow window = TestingPlatformFolders.Open(fixture.Folder);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(10, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);

        Ui.Run(window, AppActions.DebugTests);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, "the stop in the test", TimeSpan.FromSeconds(180));
        Assert.Contains(new LineMark(10, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains("Two_and_two_make_four", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => !window.Tests.IsBusy, "the debugged run to end", TimeSpan.FromSeconds(60));
        Assert.Equal(TestState.Passed, TestingPlatformFolders.Method(window, "Two_and_two_make_four")!.State);
        Assert.Equal(TestState.NotRun, TestingPlatformFolders.Method(window, "Two_and_two_make_five")!.State);
        Ui.WaitFor(() => window.Debugger.Session is null || window.Debugger.Session.State == DebugState.Ended, "the test host to end once its run was done");
        window.Close();
    }

    /// <summary>A class's tests debugged with Any exception on, as every folder has it, in whatever order xUnit runs them: the
    /// run stops at one's breakpoint and at the exception another's own code leaves to xUnit, each once, and never at a third's
    /// Assert.Skip, which xUnit catches to tell the test skipped (TestFrameworks.SkipExceptions); then the run ends, each test told.</summary>
    private void A_debugged_run_stops_at_a_tests_breakpoint_and_its_own_exception_but_never_at_a_skip()
    {
        fixture.Reset();
        MainWindow window = TestingPlatformFolders.Open(fixture.Folder);
        window.OpenFile(fixture.OutcomeTests);
        Ui.Settle();
        Ui.WaitFor(() => TestingPlatformFolders.Method(window, "Skips_as_it_runs") is not null, "the outcome tests read from the code");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(15, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        editor.GoTo(new TextPosition(4, 13));
        Ui.Run(window, AppActions.DebugTests);
        List<string> stops = [];
        // The stops taken so far, counted as each is taken: the next may come while Resume settles.
        int taken = 0;
        while (true)
        {
            Ui.WaitFor(() => !window.Tests.IsBusy || (window.Debugger.Session is { State: DebugState.Paused, Stops: int now } && now > taken && window.Debugger.Stop is not null),
                () => $"the debugged run to stop or end after {(stops.Count == 0 ? "no stop" : Plural.Listed(stops))}: {window.BottomPanel.Tests.Status}\n{Ui.Said(window)}", TimeSpan.FromSeconds(180));
            if (!window.Tests.IsBusy)
            {
                break;
            }
            taken = window.Debugger.Session!.Stops;
            string top = window.Debugger.Stop!.Top?.Name ?? "no frame";
            stops.Add(window.Debugger.Session!.StopReason == "exception" ? $"{window.Debugger.Stop.Exception} in {top}" : $"{window.Debugger.Session.StopReason} in {top}");
            Assert.True(stops.Count <= 2 && !top.Contains("Skips_as_it_runs", StringComparison.Ordinal),
                $"The debugged run stopped at {Plural.Listed(stops)}, where it stops at the breakpoint and the test's own exception alone, never at a skip xUnit tells");
            Ui.Run(window, AppActions.Resume);
        }
        Assert.True(stops.Count == 2 && stops.Any(s => s.StartsWith("breakpoint in ", StringComparison.Ordinal) && s.Contains("Stops_at_its_breakpoint", StringComparison.Ordinal))
                && stops.Any(s => s.Contains("InvalidOperationException", StringComparison.Ordinal) && s.Contains("Throws_its_own", StringComparison.Ordinal)),
            $"The debugged run stopped at {Plural.Listed(stops)}, not once at the breakpoint and once at the test's own exception");
        Assert.True(TestingPlatformFolders.Method(window, "Skips_as_it_runs")!.State == TestState.Skipped, $"The test that skips as it runs is {TestingPlatformFolders.Method(window, "Skips_as_it_runs")!.State}, not skipped");
        Assert.Equal(TestState.Failed, TestingPlatformFolders.Method(window, "Throws_its_own")!.State);
        Assert.Equal(TestState.Passed, TestingPlatformFolders.Method(window, "Stops_at_its_breakpoint")!.State);
        window.Close();
    }

    /// <summary>A debugged run ends when Stop ends its test host's start under the debugger (held at its start here, by a
    /// diagnostic port of the test's own that the project's launch profile names): no test, group or run icon is left
    /// running, and the Unit Tests window and the status bar say why the run ended.</summary>
    private void Stop_as_a_debugged_runs_test_host_starts_leaves_no_test_running_and_says_why()
    {
        fixture.Reset();
        using Debugging.Helpers.StartHold hold = new();
        TestFolders.Write(fixture.Folder, "Properties/launchSettings.json",
            $"{{ \"profiles\": {{ \"Sums\": {{ \"commandName\": \"Project\", \"environmentVariables\": {System.Text.Json.JsonSerializer.Serialize(hold.Environment)} }} }} }}");
        MainWindow window = TestingPlatformFolders.Open(fixture.Folder);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(10, 8));
        Task<int> held = hold.Held(TimeSpan.FromMinutes(3));
        OwnProcess host = default;
        try
        {
            // Not settled: the start holds the window's background work while the debugger waits for the test host.
            Assert.True(window.Perform(AppActions.DebugTests), $"Debug Tests did not start: {Ui.Said(window)}");
            host = OwnProcess.Of(Ui.AwaitPumped(held, "the build, then the test host's runtime to come to the hold", TimeSpan.FromMinutes(3)));
            TestNode four = TestingPlatformFolders.Method(window, "Two_and_two_make_four")!;
            Assert.Equal(TestState.Running, four.State);

            Assert.True(window.Perform(AppActions.Stop), $"Stop did not run while the debugger started the test host: {Ui.Said(window)}");
            Ui.PumpUntil(() => !window.Tests.IsBusy, "the debugged run to end once Stop ended its test host's start", TimeSpan.FromSeconds(30));
            Ui.Settle();
            List<string> running = [.. Every(window.Tests.Tree.Roots).Where(n => n.State == TestState.Running).Select(n => n.Name)];
            Assert.True(running.Count == 0, $"A run stopped as its test host started left these shown as running: {string.Join(", ", running)}");
            Assert.Equal(TestState.NotRun, four.State);
            Assert.DoesNotContain(editor.TestMarks, m => m.Kind == TestMarkKind.Running);
            string? why = window.BottomPanel.Tests.Status;
            Assert.True(why is not null && System.Text.RegularExpressions.Regex.IsMatch(why, $@"^Tests passed: 0, failed: 0, not run: 1 of 1 in {SaidWhile.Pattern}, stopped$"),
                $"A debugged run Stop ended as its test host started did not say it was stopped, but '{why}' (the status bar '{window.Status}')");
            Assert.True(window.Status == why, $"The status bar's last word on the stopped run is '{window.Status}', where the Unit Tests window says '{why}'");
            string debugged = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
            Assert.True(debugged.Contains("Debugging Tests was stopped as it started", StringComparison.Ordinal),
                $"The Debug window does not say its test host was stopped as it started: '{debugged}'");
            Assert.Null(window.Debugger.Session);
        }
        finally
        {
            host.Kill();
            window.Close();
        }

        static IEnumerable<TestNode> Every(IEnumerable<TestNode> nodes) => nodes.SelectMany(n => Every(n.Children).Prepend(n));
    }
}

/// <summary>The shared Testing Platform <c>Sums.Tests</c> project (combining <c>SumTests.cs</c> and <c>OutcomeTests.cs</c>
/// so <see cref="Passenger.App.Run.UpToDate"/> hits across debugging steps) restored in parallel with the xUnit v3 4
/// <c>Suite.slnx</c> solution for <see cref="TestingPlatformDebuggingTests"/>.</summary>
public sealed class TestingPlatformDebugFixture : SharedProject
{
    public string SuiteFolder { get; }

    public string OutcomeTests => Path.Combine(PathNames.Canonical(Folder), "OutcomeTests.cs");

    public TestingPlatformDebugFixture() : base("mtp-debug-")
    {
        TestingPlatformFolders.WriteDefaultProject(Folder);
        TestFolders.Write(Folder, "OutcomeTests.cs", "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class OutcomeTests\n{\n" +
            "    [Fact]\n    public void Skips_as_it_runs() => Assert.Skip(\"not on this machine\");\n\n" +
            "    [Fact]\n    public void Throws_its_own() => throw new InvalidOperationException(\"its own\");\n\n" +
            "    [Fact]\n    public void Stops_at_its_breakpoint()\n    {\n        int reached = 1;\n        Assert.Equal(1, reached);\n    }\n}\n");

        SuiteFolder = PathNames.Canonical(TestFolders.Unowned("mtp-v4-"));
        (string Name, string Packages)[] projects =
        [
            ("Platform", $"    <PackageReference Include=\"xunit.v3.mtp-v2\" Version=\"{TestPackages.XunitApp}\" />\n"),
            ("Vstest", $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n"
                + $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitRunner}\" />\n"
                + $"    <PackageReference Include=\"xunit.v3.mtp-off\" Version=\"{TestPackages.XunitApp}\" />\n"),
        ];
        foreach ((string name, string packages) in projects)
        {
            TestFolders.Write(SuiteFolder, $"{name}.Tests/{name}.Tests.csproj",
                $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <OutputType>Exe</OutputType>\n"
                + $"    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n  <ItemGroup>\n{packages}  </ItemGroup>\n</Project>\n");
            TestFolders.Write(SuiteFolder, $"{name}.Tests/{name}Tests.cs",
                $"using Xunit;\n\nnamespace {name}.Tests;\n\npublic class {name}Tests\n{{\n    [Fact]\n    public void {name}_adds()\n    {{\n        int sum = 2 + 2;\n        Assert.Equal(4, sum);\n    }}\n\n"
                + $"    [Fact]\n    public void {name}_fails() => Assert.Equal(5, 2 + 2);\n\n    [Fact(Explicit = true)]\n    public void {name}_only_when_asked() => Assert.Equal(1, 1);\n}}\n");
        }
        TestFolders.Write(SuiteFolder, "Suite.slnx", "<Solution>\n  <Project Path=\"Platform.Tests/Platform.Tests.csproj\" />\n  <Project Path=\"Vstest.Tests/Vstest.Tests.csproj\" />\n</Solution>\n");
    }

    public override ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(
        () => Task.WhenAll(PrepareAsync(byRealPath: true), Restore.RunAsync(Path.Combine(SuiteFolder, "Suite.slnx"))),
        Folder, SuiteFolder));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        TestFolders.Delete(SuiteFolder);
    }
}

/// <summary>The xUnit v3 project on the platform alone each test takes, restored, the folders it writes, and the helpers
/// that open the window on them and read the Unit Tests window.</summary>
public abstract class TestingPlatformFolders : IDisposable
{
    /// <summary>xUnit v3 on the platform alone: its own program, with no test SDK or VSTest adapter.</summary>
    internal static readonly string XunitProject =
        $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <OutputType>Exe</OutputType>\n" +
        $"    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"xunit.v3\" Version=\"{TestPackages.XunitApp}\" />\n  </ItemGroup>\n</Project>\n";

    private readonly RestoredFolders restored;
    private string? created;
    private readonly List<string> folders = [];

    protected TestingPlatformFolders(RestoredFolders restored) => this.restored = restored;

    protected string Folder => created ??= PathNames.Canonical(restored.Take("mtp-", WriteDefaultProject));

    internal static Task<string> TakeDefaultAsync(RestoredFolders restored) => restored.TakeAsync("mtp-", WriteDefaultProject);

    internal static string WriteDefaultProject(string made)
    {
        string project = PathNames.Canonical(made);
        Write(project, "Sums.Tests.csproj", XunitProject);
        Write(project, "SumTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SumTests(ITestOutputHelper output)\n{\n" +
            "    [Fact]\n    public void Two_and_two_make_four()\n    {\n        output.WriteLine(\"adding two and two\");\n        int sum = 2 + 2;\n        Assert.Equal(4, sum);\n    }\n\n" +
            "    [Fact]\n    public void Two_and_two_make_five()\n    {\n        Assert.Equal(5, 2 + 2);\n    }\n\n" +
            "    [Theory]\n    [InlineData(1, 2)]\n    [InlineData(2, 4)]\n    public void Doubles(int value, int twice) => Assert.Equal(twice, value * 2);\n\n" +
            "    [Fact(Skip = \"later\")]\n    public void Not_yet() { }\n\n" +
            "    [Fact]\n    public void Takes_a_while() => Thread.Sleep(80);\n}\n");
        return project;
    }

    protected string Source => Path.Combine(Folder, "SumTests.cs");

    public void Dispose()
    {
        if (created is not null)
        {
            TestFolders.Delete(created);
        }
        foreach (string made in folders)
        {
            TestFolders.Delete(made);
        }
    }

    /// <summary>A window on the test's project with its tests' file open and shown in the Unit Tests window, with no C#
    /// language server, which finding, running and debugging tests ask nothing of.</summary>
    protected MainWindow Open() => Open(Folder);

    internal static MainWindow Open(string folder)
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Path.Combine(PathNames.Canonical(folder), "SumTests.cs"));
        Ui.Settle();
        Tree(window);
        Ui.WaitFor(() => Method(window, "Two_and_two_make_four") is not null, "the tests read from the code");
        return window;
    }

    /// <summary>A solution of two xUnit v3 projects on the platform alone: Sums.Tests, a fact and an explicit one beside it, and
    /// Rolls.Tests, a theory whose rows are of the process that looks for them, so a run in another finds none of them.</summary>
    internal static void WriteUnanswered(string solution)
    {
        Write(solution, "Sums.Tests/Sums.Tests.csproj", XunitProject);
        Write(solution, "Sums.Tests/SumTests.cs", "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SumTests\n{\n    [Fact]\n    public void Adds() => Assert.Equal(4, 2 + 2);\n\n" +
            "    [Fact(Explicit = true)]\n    public void Only_when_asked() => Assert.Equal(1, 1);\n}\n");
        Write(solution, "Rolls.Tests/Rolls.Tests.csproj", XunitProject);
        Write(solution, "Rolls.Tests/RollTests.cs", "using Xunit;\n\nnamespace Rolls.Tests;\n\npublic class RollTests\n{\n" +
            "    public static TheoryData<int> Seeds => [Environment.ProcessId, Environment.ProcessId + 1];\n\n" +
            "    [Theory]\n    [MemberData(nameof(Seeds))]\n    public void Rolls(int seed) => Assert.True(seed > 0);\n}\n");
        Write(solution, "Suite.slnx", "<Solution>\n  <Project Path=\"Sums.Tests/Sums.Tests.csproj\" />\n  <Project Path=\"Rolls.Tests/Rolls.Tests.csproj\" />\n</Solution>\n");
    }

    protected string NewFolder()
    {
        string made = PathNames.Canonical(TestFolders.Create("mtp-"));
        folders.Add(made);
        return made;
    }

    protected static string Write(string root, string relative, string text) => TestFolders.Write(root, relative, text);

    /// <summary>The Unit Tests window's rows as a person reads them, indented by depth.</summary>
    protected static List<string> Shown(MainWindow window) => [.. window.Tests.Tree.Rows.Select(r => new string(' ', r.Depth * 2) + r.Name)];

    protected internal static ListBox Tree(MainWindow window)
    {
        window.Perform(AppActions.ShowTests);
        Ui.Settle();
        return window.BottomPanel.Tests.GetVisualDescendants().OfType<ListBox>().First(l => ReferenceEquals(l.ItemsSource, window.Tests.Tree.Rows));
    }

    /// <summary>The Unit Tests window's details of the chosen row, beside the tree.</summary>
    protected static CodeEditor Details(MainWindow window) =>
        window.BottomPanel.Tests.GetVisualDescendants().OfType<CodeEditor>().First(e => e.IsReadOnly);

    protected internal static TestNode? Method(MainWindow window, string name) =>
        window.Tests.Tree.Roots.SelectMany(r => r.Methods).FirstOrDefault(m => m.Name == name);
}

/// <summary>What a Testing Platform test host wrote last, quoted in the failure the runner says once the host ends.</summary>
[Collection(Beside.Name)]
public sealed class TestHostLastWordsTests
{
    private const string LastWords = "the test host's last words";

    /// <summary>A test host that writes a last line and exits at once has that line in its failure every time, and one
    /// whose connection comes after its end is heard is said to have connected.</summary>
    [Fact]
    public async Task A_test_hosts_last_line_and_late_connection_are_heard_however_it_ends()
    {
        await Flow.StepApartAsync<TestHostLastWordsTests>("a test host that writes a last line and exits at once has that line in its failure every time", () => new TestHostLastWordsTests(), t => t.A_test_host_that_writes_a_last_line_and_exits_at_once_has_that_line_in_its_failure_every_time());
        await Flow.StepApartAsync<TestHostLastWordsTests>("a test host whose connection comes after its end is heard is said to have connected", () => new TestHostLastWordsTests(), t => t.A_test_host_whose_connection_comes_after_its_end_is_heard_is_said_to_have_connected());
    }

    /// <summary>A test host that connects, writes more than a pipe holds and then one last line, and exits at once, before
    /// it answers the runner, has that last line in the failure the runner says, every one of twenty times beside two busy
    /// processes: what it wrote is read to its end before it is quoted, never stopping at an earlier line.</summary>
    private async Task A_test_host_that_writes_a_last_line_and_exits_at_once_has_that_line_in_its_failure_every_time()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string program = Passenger.Tests.Debugging.Helpers.Debuggees.Program("PassengerCases");
        TestAssembly assembly = new(new ProjectModel(Path.ChangeExtension(program, ".csproj"), "PassengerCases", "Exe", ["net10.0"], [], [], true), "net10.0", program);
        using TestingPlatformRunner runner = new();
        List<System.Diagnostics.Process> busy = ChildOutputTests.Busy();
        try
        {
            for (int round = 1; round <= 20; round++)
            {
                List<string> said = [];
                FoundTests found = await runner.DiscoverAsync([assembly], line =>
                {
                    lock (said)
                    {
                        said.Add(line.English);
                    }
                }, cancel);
                string failure;
                lock (said)
                {
                    failure = string.Join("\n", said);
                }
                Assert.True(found.Tests.Count == 0 && failure.Contains("(exit code 3)", StringComparison.Ordinal) && failure.EndsWith($"\n{LastWords}", StringComparison.Ordinal),
                    $"Round {round}: the test host that wrote '{LastWords}' as it exited was said to fail with '{failure}'");
            }
        }
        finally
        {
            ChildOutputTests.End(busy);
        }
    }

    /// <summary>A test host that connects, writes and ends at once, whose connection the runner is handed only after it has
    /// heard the host end, as a loaded machine may hand the two over, is said to have ended after it connected, with its
    /// last line: whether it connected is its connection's to say, never the order the runner heard the two in.</summary>
    private async Task A_test_host_whose_connection_comes_after_its_end_is_heard_is_said_to_have_connected()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        string program = Passenger.Tests.Debugging.Helpers.Debuggees.Program("PassengerCases");
        TestAssembly assembly = new(new ProjectModel(Path.ChangeExtension(program, ".csproj"), "PassengerCases", "Exe", ["net10.0"], [], [], true), "net10.0", program);
        using TestingPlatformRunner runner = new() { HoldsConnectionsUntilEnded = true };
        List<string> said = [];
        FoundTests found = await runner.DiscoverAsync([assembly], line =>
        {
            lock (said)
            {
                said.Add(line.English);
            }
        }, cancel);
        string failure;
        lock (said)
        {
            failure = string.Join("\n", said);
        }
        Assert.True(found.Tests.Count == 0 && failure.StartsWith("PassengerCases (net10.0) ended before it answered initialize (exit code 3):\n", StringComparison.Ordinal)
            && failure.EndsWith($"\n{LastWords}", StringComparison.Ordinal),
            $"The test host that connected before it ended, its connection heard after its end, was said to fail with '{failure}'");
    }
}
