using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using ModelContextProtocol.Client;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Mcp;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>NUnit as people install it: every way of installing it makes the same rows of its cases, its named cases and
/// its fixtures' instances and shows what a passing test said, an AI coding agent's variable in Passenger's environment
/// too, and on its own runner it shows from code, tells each result and runs what the caret and a row choose.</summary>
public sealed class NUnitTests : NUnitFolders
{
    /// <summary>Every kind of case NUnit makes, each failing or passing as <see cref="Rows"/> below says.</summary>
    private const string Cases = $$"""
        using NUnit.Framework;

        namespace Cases.Tests;

        public class Arithmetic
        {
            public static readonly object[] Pairs = [new object[] { "ab", 2 }, new object[] { "abc", 3 }];

            public static readonly TestCaseData[] Titled =
            [
                new TestCaseData(1, 1).SetName("OneIsOne"),
                new TestCaseData(1, 2).SetName("OneIsTwo"),
                new TestCaseData(2, 2).SetName("Two.Is.Two"),
                new TestCaseData(3, 3).SetName("{m}_{0}"),
            ];

            private const string Spelled = "Spelled";

            [Test]
            public void Plain() => Assert.Pass("{{PassedSaying}}");

            [Test]
            [Ignore("later")]
            public void Later() { }

            [TestCase(1, 2)]
            [TestCase(2, 3)]
            public void Each(int a, int b) => Assert.That(a + 1, Is.EqualTo(b));

            [TestCase("a.b(c")]
            [TestCase("d")]
            public void Words(string word) => Assert.That(word, Is.Not.Empty);

            [TestCaseSource(nameof(Pairs))]
            public void Sourced(string word, int letters) => Assert.That(word, Has.Length.EqualTo(letters));

            [TestCase(1, 1, 2, TestName = "OnePlusOne")]
            [TestCase(2, 2, 5, TestName = "TwoPlusTwoIsFive")]
            public void Sums(int a, int b, int sum) => Assert.That(a + b, Is.EqualTo(sum));

            [TestCaseSource(nameof(Titled))]
            public void Compared(int a, int b)
            {
                Assert.That(a, Is.EqualTo(b));
            }

            [TestCase(1, TestName = Spelled)]
            public void Lone(int a) => Assert.That(a, Is.EqualTo(1));
        }

        public class Inherited
        {
            public static readonly TestCaseData[] Titled = [new TestCaseData(1).SetName("Passed_on")];

            [TestCaseSource(nameof(Titled))]
            public void Held(int value) => Assert.That(value, Is.EqualTo(1));
        }

        public class Inheriting : Inherited;

        [TestFixture(1)]
        [TestFixture(-1)]
        public class Parameterised(int value)
        {
            public static readonly TestCaseData[] Titled = [new TestCaseData(2).SetName("Times_two")];

            [Test]
            public void Positive() => Assert.That(value, Is.GreaterThan(0));

            [TestCaseSource(nameof(Titled))]
            public void Doubled(int by) => Assert.That(value * by, Is.GreaterThan(0));
        }

        [TestFixture(typeof(int))]
        [TestFixture(typeof(string))]
        public class Typed<T>
        {
            [Test]
            public void Named() => Assert.That(typeof(T).Name, Is.Not.Empty);
        }

        [TestFixture("a.b")]
        [TestFixture("x(y")]
        public class Worded(string word)
        {
            [TestCase(1)]
            [TestCase(2)]
            public void Long(int at) => Assert.That(word.Length, Is.GreaterThan(at));
        }

        """;

    /// <summary>What Plain of <see cref="Cases"/> says as it passes.</summary>
    private const string PassedSaying = "said as it passed";

    /// <summary>A variable NUnit's adapter takes, from 6.4, for an AI coding agent's: a Passenger started from an agent's
    /// terminal, or by an agent, has it in its environment, which its test hosts inherit.</summary>
    private const string AgentsVariable = "CLAUDECODE";

    /// <summary>What every test of <see cref="Cases"/> comes to, as <see cref="Ended"/> says it.</summary>
    private static readonly string[] Rows =
    [
        "Compared_3: Passed", "OneIsOne: Passed", "OneIsTwo: Failed", "Two.Is.Two: Passed", "Each(1,2): Passed", "Each(2,3): Passed", "Later: Skipped", "Spelled: Passed", "Plain: Passed",
        "Sourced(\"ab\",2): Passed", "Sourced(\"abc\",3): Passed", "OnePlusOne: Passed", "TwoPlusTwoIsFive: Failed", "Words(\"a.b(c\"): Passed", "Words(\"d\"): Passed",
        "Passed_on: Passed", "Passed_on: Passed", "Parameterised(-1).Times_two: Failed", "Parameterised(1).Times_two: Passed", "Parameterised(-1).Positive: Failed",
        "Parameterised(1).Positive: Passed", "Typed<Int32>.Named: Passed", "Typed<String>.Named: Passed",
        "Worded(\"a.b\").Long(1): Passed", "Worded(\"a.b\").Long(2): Passed", "Worded(\"x(y\").Long(1): Passed", "Worded(\"x(y\").Long(2): Passed",
    ];

    /// <summary>Every way of installing NUnit (on VSTest, on its own runner, NUnit 4 on VSTest) makes the same rows of
    /// its cases, named cases and fixtures' instances; a case named by its data is a row of its method that runs
    /// alone; a project on NUnit's runner shows its tests from code, tells each result and runs the caret and a row
    /// alone; a generic fixture says where it is; a failure's stack shows once.</summary>
    [AvaloniaFact]
    public void NUnits_cases_fixtures_and_results_are_rows_of_their_methods_however_NUnit_is_installed()
    {
        Flow.StepApart<NUnitTests>("NUnit on VSTest makes the rows of its cases, named cases and fixtures' instances and shows what a passing test said in an agent's environment", t =>
        {
            t.Every_way_of_installing_nunit_makes_the_same_rows_of_its_cases_named_cases_and_fixtures_instances(NUnitInstall.OnVSTest);
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitTests>("NUnit on its own runner makes the same rows and shows what a passing test said in an agent's environment", t =>
        {
            t.Every_way_of_installing_nunit_makes_the_same_rows_of_its_cases_named_cases_and_fixtures_instances(NUnitInstall.OnItsRunner);
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitTests>("NUnit 4 on VSTest makes the same rows and shows what a passing test said in an agent's environment", t =>
        {
            t.Every_way_of_installing_nunit_makes_the_same_rows_of_its_cases_named_cases_and_fixtures_instances(NUnitInstall.FourOnVSTest);
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitTests>("a case named by its data is a row of its method that runs alone", t =>
        {
            t.A_case_named_by_its_data_is_a_row_of_its_method_that_runs_alone(NUnitInstall.OnItsRunner);
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitTests>("an NUnit project on its own runner shows its tests from code and tells each result and runs the caret and a row alone", t =>
        {
            t.An_nunit_project_on_its_own_runner_shows_its_tests_from_code_and_tells_each_result_and_runs_the_caret_and_a_row_alone();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitTests>("a generic fixture found by its runner says where it is and is marked beside its code", t =>
        {
            t.A_generic_fixture_found_by_its_runner_says_where_it_is_and_is_marked_beside_its_code(NUnitInstall.OnVSTest);
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitTests>("a failure's stack shows once", t =>
        {
            t.A_failures_stack_shows_once_however_nunit_is_installed(NUnitInstall.OnVSTest);
            OpenWindows.CloseAll();
        });
    }

    /// <summary>Every way of installing NUnit makes the same rows and results in a Passenger whose environment has an AI
    /// coding agent's variable, which turns NUnit's agent mode on where the run settings choose none: it would leave what a
    /// passing test said out of its result.</summary>
    private void Every_way_of_installing_nunit_makes_the_same_rows_of_its_cases_named_cases_and_fixtures_instances(NUnitInstall install)
    {
        string folder = Restored(install, "Cases.cs", Cases);
        string? was = Environment.GetEnvironmentVariable(AgentsVariable);
        Environment.SetEnvironmentVariable(AgentsVariable, "1");
        try
        {
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            Tree(window);
            Ui.WaitFor(() => Method(window, "Plain") is not null, "the tests read from their code");

            Assert.True(window.Perform(AppActions.RunAllTests));
            Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Named") is not null, "the run of every test", TimeSpan.FromSeconds(180));
            string plain = Method(window, "Plain")!.Details;
            Assert.True(plain.Contains(PassedSaying, StringComparison.Ordinal),
                $"A passing test's words are missing from its details in a Passenger whose environment has {AgentsVariable}, as NUnit's agent mode leaves them out:\n{plain}");
            Assert.Equal("Tests passed: 22, failed: 4, skipped: 1 of 27", Tally(window));
            Assert.Equal(Rows, Ended(window));
            Assert.Equal(["27", "22", "4", "1"], new[] { "All Tests", "Passed Tests", "Failed Tests", "Ignored Tests" }.Select(f => Count(window, f)));
            Assert.Contains("TwoPlusTwoIsFive: Failed", Method(window, "Sums")!.Details, StringComparison.Ordinal);
            Assert.Contains("OneIsTwo: Failed", Method(window, "Compared")!.Details, StringComparison.Ordinal);
            Assert.Contains("Parameterised(-1).Positive: Failed", Method(window, "Positive")!.Details, StringComparison.Ordinal);
            window.Close();
        }
        finally
        {
            Environment.SetEnvironmentVariable(AgentsVariable, was);
        }
    }

    /// <summary>A case named by its data shows under its method and runs alone from its row, the class that inherits a named
    /// case holding one of its own, whichever way NUnit is installed.</summary>
    private void A_case_named_by_its_data_is_a_row_of_its_method_that_runs_alone(NUnitInstall install)
    {
        MainWindow window = Ui.OpenFolder(Restored(install, "Cases.cs", Cases), languageServer: false);
        ListBox tree = Tree(window);
        Ui.WaitFor(() => Method(window, "Compared") is not null, "the tests read from their code");
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Named") is not null, "the run of every test", TimeSpan.FromSeconds(180));

        TestNode compared = Method(window, "Compared")!;
        Assert.Equal(["Compared_3", "OneIsOne", "OneIsTwo", "Two.Is.Two"], compared.Children.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["Cases.Tests.Inherited.Held", "Cases.Tests.Inheriting.Held"],
            window.Tests.Tree.Methods.Where(m => m.Name == "Held").Select(m => m.FullName).Order(StringComparer.Ordinal));
        if (!compared.IsExpanded)
        {
            window.Tests.Tree.Toggle(compared);
        }
        TestNode failing = compared.Children.Single(r => r.Name == "OneIsTwo");
        TestOutcome before = failing.Results[0];
        tree.SelectedItem = failing;
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && !ReferenceEquals(failing.Results.FirstOrDefault(), before), "the run of the row chosen", TimeSpan.FromSeconds(120));
        Assert.Equal("Tests passed: 0, failed: 1 of 1", Tally(window));
        Assert.Equal(TestState.Failed, failing.State);
        window.Close();
    }

    /// <summary>On NUnit's own runner the tests are read from their code before a build and marked beside it; a run gives each
    /// its result, a failure's message and place, a skip's reason, what a test wrote and a mark; the test at the caret runs
    /// its every row, and a row chosen runs alone.</summary>
    private void An_nunit_project_on_its_own_runner_shows_its_tests_from_code_and_tells_each_result_and_runs_the_caret_and_a_row_alone()
    {
        MainWindow window = Opened(Restored(NUnitInstall.OnItsRunner, SumTestsFile, SumTests));
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    SumTests", "      Adds", "      Doubles", "      Fails", "      Not_yet"], Shown(window));
        Assert.Contains(new TestMark(7, TestMarkKind.NotRun), editor.TestMarks);
        Assert.Contains(new TestMark(15, TestMarkKind.NotRun), editor.TestMarks);
        Assert.False(window.IsBuilding, "Showing the tests started a build");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Adds")?.State is TestState.Passed or TestState.Failed, "the run of every test", TimeSpan.FromSeconds(180));
        TestNode adds = Method(window, "Adds")!;
        Assert.True(adds.State == TestState.Passed, $"An NUnit test on its own runner did not pass, so the project was not run through the platform's protocol:\n{adds.Details}\n{window.BottomPanel.Tests.Status}");
        Assert.Equal("Tests passed: 3, failed: 1, skipped: 1 of 5", Tally(window));
        Assert.Contains("adding two and two", adds.Details, StringComparison.Ordinal);
        TestNode fails = Method(window, "Fails")!;
        Assert.Equal(TestState.Failed, fails.State);
        Assert.Contains("Expected: 5", fails.Details, StringComparison.Ordinal);
        Assert.Contains("SumTests.cs:line 18", fails.Details, StringComparison.Ordinal);
        TestNode skipped = Method(window, "Not_yet")!;
        Assert.Equal(TestState.Skipped, skipped.State);
        Assert.Contains("later", skipped.Details, StringComparison.Ordinal);
        Assert.Contains(new TestMark(7, TestMarkKind.Passed), editor.TestMarks);
        Assert.Contains(new TestMark(15, TestMarkKind.Failed), editor.TestMarks);

        TestNode doubles = Method(window, "Doubles")!;
        Assert.Equal(["Doubles(1,2)", "Doubles(2,4)"], doubles.Children.Select(r => r.Name));
        TestNode first = doubles.Children[0];
        TestNode second = doubles.Children[1];
        TestOutcome before = first.Results[0];
        // The caret put in the editor as a click puts it, the keys with it: the Unit Tests window holding them would run its chosen row.
        editor.GoTo(new TextPosition(26, 8));
        editor.Focus();
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && !ReferenceEquals(first.Results.FirstOrDefault(), before), () => $"the run of the test at the caret, where the window says {Tally(window)}",
            TimeSpan.FromSeconds(120));
        Assert.Equal("Tests passed: 2, failed: 0 of 2", Tally(window));

        if (!doubles.IsExpanded)
        {
            window.Tests.Tree.Toggle(doubles);
        }
        before = second.Results[0];
        TestOutcome other = first.Results[0];
        ListBox tree = Tree(window);
        tree.SelectedItem = second;
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && !ReferenceEquals(second.Results.FirstOrDefault(), before), "the run of the row chosen", TimeSpan.FromSeconds(120));
        Assert.Equal("Tests passed: 1, failed: 0 of 1", Tally(window));
        Assert.Same(other, first.Results[0]);
        window.Close();
    }

    /// <summary>A generic fixture, which its code alone never shows, is told where it is and marked beside its code once a
    /// run has found it, whichever way NUnit is installed.</summary>
    private void A_generic_fixture_found_by_its_runner_says_where_it_is_and_is_marked_beside_its_code(NUnitInstall install)
    {
        string folder = Restored(install, "Cases.cs", Cases);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Path.Combine(folder, "Cases.cs"));
        Tree(window);
        Ui.WaitFor(() => Method(window, "Plain") is not null, "the tests read from their code");
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Named") is { Path: not null }, "the run of every test", TimeSpan.FromSeconds(180));

        int line = Array.FindIndex(Cases.Split('\n'), l => l.Contains("public void Named()", StringComparison.Ordinal));
        TestNode named = Method(window, "Named")!;
        Assert.Equal("Cases.cs", Path.GetFileName(named.Path));
        Assert.Equal(line + 1, named.Line);
        Assert.Contains(new TestMark(line, TestMarkKind.Passed), window.EditorArea.CodeEditor.TestMarks);
        window.Close();
    }

    /// <summary>A failure's stack shows once, though NUnit's adapter tells it again after its assertion's number, and of
    /// several failures in one test each assertion's stack shows once, with its failure; whichever way NUnit is installed.</summary>
    private void A_failures_stack_shows_once_however_nunit_is_installed(NUnitInstall install)
    {
        const string Failing = """
            using NUnit.Framework;

            namespace Sums.Tests;

            public class Failing
            {
                [Test]
                public void Once() => Assert.That(2 + 2, Is.EqualTo(5));

                [Test]
                public void Twice()
                {
                    Assert.Multiple(() =>
                    {
                        Assert.That(3 + 3, Is.EqualTo(7));
                        Assert.That(4 + 4, Is.EqualTo(9));
                    });
                }
            }

            """;
        int LineOf(string code) => Array.FindIndex(Failing.Split('\n'), l => l.Contains(code, StringComparison.Ordinal)) + 1;
        int Times(string details, int line) => System.Text.RegularExpressions.Regex.Count(details, $@"Failing\.cs:line {line}\b");
        MainWindow window = Ui.OpenFolder(Restored(install, "Failing.cs", Failing), languageServer: false);
        Tree(window);
        Ui.WaitFor(() => Method(window, "Once") is not null, "the tests read from their code");
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Once")?.State == TestState.Failed && Method(window, "Twice")?.State == TestState.Failed,
            "the run of both tests", TimeSpan.FromSeconds(180));

        string once = Method(window, "Once")!.Details;
        Assert.True(Times(once, LineOf("2 + 2")) == 1 && once.Contains("Expected: 5", StringComparison.Ordinal),
            $"A failing assertion's place shows {Times(once, LineOf("2 + 2"))} times in its details:\n{once}");
        string twice = Method(window, "Twice")!.Details;
        foreach ((string code, string expected) in new[] { ("3 + 3", "Expected: 7"), ("4 + 4", "Expected: 9") })
        {
            Assert.True(Times(twice, LineOf(code)) == 1 && twice.Contains(expected, StringComparison.Ordinal),
                $"Of two failures in one test, the one at line {LineOf(code)} shows its place {Times(twice, LineOf(code))} times:\n{twice}");
        }
        window.Close();
    }

    /// <summary>The tests' tally, less the time they took.</summary>
    private static string Tally(MainWindow window) =>
        System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty);

    /// <summary>What each test came to, a method's rows in place of the method, by method and then row.</summary>
    private static List<string> Ended(MainWindow window) =>
        [.. window.Tests.Tree.Methods.OrderBy(m => m.FullName, StringComparer.Ordinal)
            .SelectMany(m => m.Children.Count == 0 ? new[] { m } : [.. m.Children.OrderBy(r => r.Name, StringComparer.Ordinal)])
            .Select(test => $"{test.Name}: {test.State}")];
}

/// <summary>Debug Tests on NUnit, beside VSTest's SDK and on its own runner: a breakpoint inside a test stops it, and only
/// that test runs. Debugged through the window, so the class runs alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class NUnitDebuggingTests : NUnitFolders
{
    /// <summary>Debug Tests at the caret stops at a breakpoint inside an NUnit test on VSTest and on NUnit's own
    /// runner, whose run settings set a variable the test reads.</summary>
    [AvaloniaFact]
    public void Debug_Tests_stops_inside_an_NUnit_test_however_NUnit_is_installed()
    {
        Flow.StepApart<NUnitDebuggingTests>("Debug Tests at the caret stops at a breakpoint inside an NUnit test on VSTest", t =>
        {
            t.Debug_tests_at_the_caret_stops_at_a_breakpoint_inside_an_nunit_test(NUnitInstall.OnVSTest);
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitDebuggingTests>("Debug Tests at the caret stops at a breakpoint inside an NUnit test on its own runner", t =>
        {
            t.Debug_tests_at_the_caret_stops_at_a_breakpoint_inside_an_nunit_test(NUnitInstall.OnItsRunner);
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NUnitDebuggingTests>("debug tests stops at a breakpoint in a test on NUnit's runner whose run settings set a variable", t =>
        {
            t.Debug_tests_stops_at_a_breakpoint_in_a_test_on_nunits_runner_whose_run_settings_set_a_variable();
            OpenWindows.CloseAll();
        });
    }

    private void Debug_tests_at_the_caret_stops_at_a_breakpoint_inside_an_nunit_test(NUnitInstall install)
    {
        MainWindow window = Opened(Restored(install, SumTestsFile, SumTests));
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(10, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);

        Ui.Run(window, AppActions.DebugTests);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, "the stop in the test", TimeSpan.FromSeconds(180));
        Assert.Contains(new LineMark(10, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains("Adds", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => !window.Tests.IsBusy, "the debugged run to end", TimeSpan.FromSeconds(60));
        Assert.Equal(TestState.Passed, Method(window, "Adds")!.State);
        Assert.Equal(TestState.NotRun, Method(window, "Fails")!.State);
        Ui.WaitFor(() => window.Debugger.Session is null || window.Debugger.Session.State == DebugState.Ended, "the test host to end once its run was done");
        window.Close();
    }

    /// <summary>Run settings with a variable, which a test host on NUnit's own runner would start a process of its own to set,
    /// leave the test in the process the debugger holds, reading the variable at a breakpoint.</summary>
    private void Debug_tests_stops_at_a_breakpoint_in_a_test_on_nunits_runner_whose_run_settings_set_a_variable()
    {
        string folder = Restored(NUnitInstall.OnItsRunner, SumTestsFile, SumTests.Replace("int sum = 2 + 2;", "int sum = System.Environment.GetEnvironmentVariable(\"SETTLED_BY\")!.Length / 4;", StringComparison.Ordinal));
        string project = Path.Combine(folder, "Sums.Tests.csproj");
        File.WriteAllText(project, File.ReadAllText(project).Replace("</PropertyGroup>", "  <RunSettingsFilePath>$(MSBuildProjectDirectory)/settled.runsettings</RunSettingsFilePath>\n  </PropertyGroup>", StringComparison.Ordinal));
        Write(folder, "settled.runsettings", RunSettings);
        MainWindow window = Opened(folder);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(10, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);

        Ui.Run(window, AppActions.DebugTests);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, "the stop in the test", TimeSpan.FromSeconds(180));
        Assert.Contains("Adds", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => !window.Tests.IsBusy, "the debugged run to end", TimeSpan.FromSeconds(60));
        Assert.True(Method(window, "Adds")!.State == TestState.Passed, $"The test read no variable of its project's run settings under the debugger:\n{Method(window, "Adds")!.Details}");
        Ui.WaitFor(() => window.Debugger.Session is null || window.Debugger.Session.State == DebugState.Ended, "the test host to end once its run was done");
        window.Close();
    }
}
