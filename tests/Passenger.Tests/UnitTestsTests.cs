using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Unit testing from the window: the Unit Tests window shows a solution's tests from their code as it opens and
/// follows them as they are typed, Run All finds and runs a project's tests and marks each where the code put it, and Run
/// Tests at the caret runs that test alone. The project is xUnit's, run through the SDK's own VSTest. The windows start no
/// C# language server, which finding, running and showing tests ask nothing of.</summary>
public sealed class UnitTestsTests : UnitTestsFolders, IClassFixture<RestoredFolders>
{
    /// <summary>The Sums.Tests each step of a flow takes its own of.</summary>
    private readonly RestoredFolders restored;

    public UnitTestsTests(RestoredFolders restored)
        : base(restored) => this.restored = restored;

    /// <summary>Runs a step on a fresh <see cref="UnitTestsTests"/> instance sharing restored folders, closing windows after.</summary>
    private void StepApart(string name, Action<UnitTestsTests> step) =>
        Flow.StepApart<UnitTestsTests>(name, () => new UnitTestsTests(restored), t =>
        {
            step(t);
            OpenWindows.CloseAll();
        });

    /// <summary>Deletes each temporary test folder created for a split flow.</summary>
    private static void DeleteFolders(params string[] made)
    {
        foreach (string folder in made)
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>The gate's Unit Tests window: Run All marking each test with a failure linked to its line, a test run at
    /// the caret alone, a build's failure brought forward, tests shown from code before any build and as they are typed,
    /// renamed and run, kept on their lines below line breaks only Roslyn counts, and the tree's grouping, filters and
    /// find, kept with the folder.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_unit_tests_window_holds_as_one_flow()
    {
        restored.Expect(1);
        MainWindow window = Open();
        try
        {
            Flow.Step("Run all marks each test a failure links to its line run at the caret runs that test alone and a failed build brings the build window forward", () => Run_all_marks_each_test_a_failure_links_to_its_line_run_at_the_caret_runs_that_test_alone_and_a_failed_build_brings_the_build_window_forward(window));
            Flow.Step("after a run the failed filter shows the failures alone as many as it counts and a modifier adds the ignored", () => After_a_run_the_failed_filter_shows_the_failures_alone_as_many_as_it_counts_and_a_modifier_adds_the_ignored(window));
            Flow.Step("typing a test adds it to the tree renaming or removing one follows and a test that ran keeps its result", () => Typing_a_test_adds_it_to_the_tree_renaming_or_removing_one_follows_and_a_test_that_ran_keeps_its_result(window));
        }
        finally
        {
            window.Close();
        }
        RunCodeDiscoveryFlow();
        StepApart("typing in one file among many open reads and marks that files tests and no others", t => t.Typing_in_one_file_among_many_open_reads_and_marks_that_files_tests_and_no_others());
        StepApart("the grouping and outcomes chosen come back when the folder opens again and another folder has its own", t => t.The_grouping_and_outcomes_chosen_come_back_when_the_folder_opens_again_and_another_folder_has_its_own());
    }

    /// <summary>The gate's Unit Tests window running a flaky test until failure and running a multi-targeted project under
    /// each of its frameworks.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_unit_tests_window_runs_until_failure_and_under_each_framework()
    {
        restored.Expect(1);
        string frameworks = PathNames.Canonical(TestFolders.Create("tests-"));
        WriteFrameworksGate(frameworks);
        RestoreParallel(Path.Combine(frameworks, "Frameworks.Tests"));
        try
        {
            StepApart("Run until failure repeats a test until it fails and shows that run", t => t.Run_until_failure_repeats_a_test_until_it_fails_and_shows_that_run());
            StepApart("a project built for two frameworks runs under each and shows each ones results under it", t => t.A_project_built_for_two_frameworks_runs_under_each_and_shows_each_ones_results_under_it(frameworks));
        }
        finally
        {
            DeleteFolders(frameworks);
        }
    }

    /// <summary>The gate's Unit Tests window stopping a run while building or discovering, running a solution folder's
    /// projects alone, and landing Run All results on tests shown from code with theory rows.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_unit_tests_window_stops_runs_and_runs_a_solution_folder()
    {
        restored.Expect(2);
        string folderSuite = PathNames.Canonical(TestFolders.Create("tests-"));
        WriteSolutionFolderSuite(folderSuite);
        RestoreParallel(Path.Combine(folderSuite, "Suite.slnx"));
        try
        {
            StepApart("Stop in the unit tests window ends a run while it builds and while it finds the tests", t => t.Stop_in_the_unit_tests_window_ends_a_run_while_it_builds_and_while_it_finds_the_tests());
            StepApart("Run unit tests on a solution folder chosen in the explorer runs the tests of its projects alone", t => t.Run_unit_tests_on_a_solution_folder_chosen_in_the_explorer_runs_the_tests_of_its_projects_alone(folderSuite));
            StepApart("Run all lands on the tests shown from code with a theorys rows under it and a test it never ran stays", t => t.Run_all_lands_on_the_tests_shown_from_code_with_a_theorys_rows_under_it_and_a_test_it_never_ran_stays());
        }
        finally
        {
            DeleteFolders(folderSuite);
        }
    }

    /// <summary>Shares one window across the four non-VSTest code-discovery, grouping and search steps.</summary>
    private void RunCodeDiscoveryFlow()
    {
        string breaks = WriteSums(PathNames.Canonical(TestFolders.Create("tests-")));
        string breaksSource = Path.Combine(breaks, "SumTests.cs");
        File.WriteAllText(breaksSource, File.ReadAllText(breaksSource).Replace("public class SumTests",
            "/* Pasted:\u2028a line separator,\u2029a paragraph separator,\u0085a next line,\ra carriage return. */\npublic class SumTests", StringComparison.Ordinal));
        string multi = PathNames.Canonical(TestFolders.Create("tests-"));
        string plain = PathNames.Canonical(TestFolders.Create("tests-"));
        string categories = PathNames.Canonical(TestFolders.Create("tests-"));
        string find = WriteSums(PathNames.Canonical(TestFolders.Create("tests-")));
        MainWindow window = Ui.OpenFolder(breaks, languageServer: false);
        try
        {
            Flow.Step("below a comment holding line breaks only roslyn counts each tests icon and menu stay on its line",
                () => Below_a_comment_holding_line_breaks_only_roslyn_counts_each_tests_icon_and_menu_stay_on_its_line(window, breaksSource));
            Flow.Step("a solution never built shows its xunit nunit and mstest tests from their code as it opens",
                () => A_solution_never_built_shows_its_xunit_nunit_and_mstest_tests_from_their_code_as_it_opens(window, multi, plain));
            Flow.Step("Group by categories shows each test under its xunit traits nunit categories and mstest test categories",
                () => Group_by_categories_shows_each_test_under_its_xunit_traits_nunit_categories_and_mstest_test_categories(window, categories));
            Flow.Step("Find in the unit tests window narrows the tree to the tests named and the rows above them",
                () => Find_in_the_unit_tests_window_narrows_the_tree_to_the_tests_named_and_the_rows_above_them(window, find));
        }
        finally
        {
            window.Close();
            OpenWindows.CloseAll();
            TestFolders.Delete(breaks);
            TestFolders.Delete(multi);
            TestFolders.Delete(plain);
            TestFolders.Delete(categories);
            TestFolders.Delete(find);
        }
    }

    private static void SwitchFolder(MainWindow window, string folder) =>
        Ui.SwitchFolder(window, folder);

    private static void RestoreParallel(params string[] targets)
    {
        if (targets.Length == 0)
        {
            return;
        }
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            using SemaphoreSlim slots = new(4, 4);
            await Task.WhenAll(targets.Select(async target =>
            {
                await slots.WaitAsync(cancel);
                try
                {
                    await Restore.RunAsync(target);
                }
                finally
                {
                    slots.Release();
                }
            }));
            return true;
        }, cancel), "the test solutions to restore in parallel", Restore.Limit * Math.Max(1, (targets.Length + 3) / 4) + TestFolders.Spare);
    }

    /// <summary>Run All, stopped during its build and pressed again, marks each test, the Unit Tests window kept in front
    /// through its build, the status bar's tally a link back to it; a failed test's stack trace in its details links to the
    /// line that failed; Run Tests at the caret runs that test alone; and a build that fails brings the Build window forward
    /// with its error.</summary>
    private void Run_all_marks_each_test_a_failure_links_to_its_line_run_at_the_caret_runs_that_test_alone_and_a_failed_build_brings_the_build_window_forward(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Contains(new TestMark(4, TestMarkKind.NotRun), editor.TestMarks);
        Assert.Contains(new TestMark(7, TestMarkKind.NotRun), editor.TestMarks);

        Assert.True(window.Perform(AppActions.RunAllTests));
        Assert.True(window.IsBuilding, "Run All did not build first");
        window.Perform(AppActions.Stop);
        Ui.WaitFor(() => !window.Tests.IsBusy, "the runner to hear the build was stopped");
        Assert.False(window.IsBuilding);
        Assert.Equal("Build stopped", window.Status);

        string runnerLog = Path.Combine(IdeErrors.LogFolder, "vstest.log");
        IdeErrors.Flush();
        int logged = Ui.Shared(runnerLog).Length;
        // Run All has no key of Rider's: the Unit Tests window's button runs it.
        Assert.True(window.Perform(AppActions.RunAllTests));
        Assert.Equal("Building Sums.Tests.csproj…", window.Status);
        Assert.True(window.IsBuilding && window.DockHost.IsShown(ToolWindowIds.Tests), "Run All's build took the Unit Tests window's place as it started");
        Assert.False(window.Perform(AppActions.RunTests) || window.Perform(AppActions.RunAllTests), "A second test run started while the first one worked");
        Assert.StartsWith("Already under way: ", window.Actions.WhyNot(AppActions.RunAllTests, window.Actions.Context())?.Shown, StringComparison.Ordinal);
        Avalonia.Controls.Button runAll = Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window.BottomPanel.Tests).OfType<Avalonia.Controls.Button>()
            .Single(b => ActionButtons.GetAction(b) == AppActions.RunAllTests);
        Assert.True(ActionButtons.IsWorking(runAll), "The Unit Tests window's Run All should show the run working, as the toolbar's buttons show theirs");
        Button[] ofChosen = [.. Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window.BottomPanel.Tests).OfType<Button>()
            .Where(b => ActionButtons.GetAction(b) is AppActions.RunTests or AppActions.DebugTests)];
        Assert.True(ofChosen.Length == 2 && ofChosen.All(b => !b.IsEnabled && ToolButtons.WhyGreyed(b) == Refusals.NoTestChosen),
            $"With no test chosen the Unit Tests window's Run and Debug are not greyed saying so: {string.Join("; ", ofChosen.Select(b => $"{b.IsEnabled}, {ToolButtons.WhyGreyed(b)?.English}"))}");
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Two_and_two_make_four")?.State == TestState.Passed, "the run of every test", TimeSpan.FromSeconds(120));
        Assert.Null(window.Actions.Work.Of(AppActions.RunTests));
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Tests), "After Run All the Unit Tests window was no longer in front, so its results had to be shown again");
        // vstest.console ran under the SDK's dotnet, which a VSTest package without the constructor for it fails here.
        Assert.Equal("Tests passed: 3, failed: 1, skipped: 1 of 5", System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty));
        // The runner's log in the logs folder has what it found and how the run went.
        IdeErrors.Flush();
        string run = Ui.Shared(runnerLog)[Math.Min(logged, Ui.Shared(runnerLog).Length)..];
        Assert.Matches(@"Discovery complete: \d+ tests? found", run);
        Assert.Matches($@"Run complete: \d+ results? in {SaidWhile.Pattern}", run);
        Assert.Equal(TestState.Failed, Method(window, "Two_and_two_make_five")!.State);
        Assert.Equal(TestState.Passed, Method(window, "Doubles")!.State);
        Assert.Equal(2, Method(window, "Doubles")!.Results.Count);
        Assert.Equal(TestState.Skipped, Method(window, "Not_yet")!.State);
        Assert.Contains("SumTests.cs:line 17", Method(window, "Two_and_two_make_five")!.Details, StringComparison.Ordinal);
        Assert.Equal(TestState.Failed, window.Tests.Tree.Roots[0].State);
        Assert.Contains(new TestMark(7, TestMarkKind.Passed), editor.TestMarks);
        Assert.Contains(new TestMark(14, TestMarkKind.Failed), editor.TestMarks);
        Assert.Contains(new TestMark(4, TestMarkKind.Failed), editor.TestMarks);
        window.ShowToolWindow(ToolWindowIds.Problems);
        Ui.Click(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "StatusMessage"));
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Tests), $"A click on \"{window.Status}\" in the status bar did not bring the Unit Tests window back");

        ListBox tree = Tree(window);
        tree.SelectedItem = Method(window, "Two_and_two_make_five");
        Ui.Settle();
        Assert.True(ofChosen.All(b => b.IsEnabled), "With a test chosen the Unit Tests window's Run and Debug stay greyed");
        CodeEditor details = Details(window);
        string shown = Text(details);
        Assert.True(shown.Contains("SumTests.cs:line 17", StringComparison.Ordinal), $"The failed test's details have no frame at its line:\n{shown}");
        // Its stack shown as the exception card's: its file named from the open folder, the trace's other lines dimmed.
        Assert.True(shown.Contains("Two_and_two_make_five() in SumTests.cs:line 17", StringComparison.Ordinal) && !shown.Contains(PathNames.Canonical(Folder), StringComparison.Ordinal),
            $"The failed test's frame names its file otherwise than from the open folder:\n{shown}");
        string[] runners = [.. shown.Split('\n').Select(l => l.Trim()).Where(l => (l.StartsWith("at ", StringComparison.Ordinal) && !l.Contains("SumTests.cs", StringComparison.Ordinal))
            || (l.StartsWith("---", StringComparison.Ordinal) && l.EndsWith("---", StringComparison.Ordinal)))];
        string[] Dimmed() => [.. details.Faded.Select(r => details.Document.Snapshot.GetText(r).Trim())];
        Ui.WaitFor(() => Dimmed().SequenceEqual(runners), () => $"the trace's lines but the test's frame dimmed, where [{string.Join(" | ", Dimmed())}] are, of:\n{shown}");
        // The runners' frames folded into one row, as the debugger's Frames folds them, saying how many and whose, opening in place.
        TextSnapshot said = details.Document.Snapshot;
        int runFrames = runners.Count(l => l.StartsWith("at ", StringComparison.Ordinal));
        string Folds() => string.Join(" | ", details.FoldRegions.Select(f => $"line {said.GetLineFromOffset(f.Start)} {(f.Folded ? "folded" : "open")}"))
            + $"; {string.Join(" | ", details.Decorations.LineAnnotations.Select(a => $"line {a.Line}: {a.Text.English}"))}";
        Ui.WaitFor(() => details.FoldRegions is [{ Folded: true } folded] && said.GetText(new TextRange(folded.Start, folded.End - folded.Start)).Trim().StartsWith(runners[0], StringComparison.Ordinal)
            && details.Decorations.LineAnnotations is [{ } note] && note.Text.English.StartsWith($"{runFrames} frames of .NET", StringComparison.Ordinal),
            () => $"the runners' {runFrames} frames folded into one row saying so, where the details hold {Folds()}");
        // Its placeholder stands after the line above the run, the test's own frame.
        Point chip = details.TranslatePoint(details.PointOf(details.FoldRegions[0].Start) + new Vector(details.LineHeight * 0.75, details.LineHeight / 2), window)!.Value;
        window.MouseDown(chip, Avalonia.Input.MouseButton.Left);
        window.MouseUp(chip, Avalonia.Input.MouseButton.Left);
        Ui.Settle();
        Assert.True(details.FoldRegions is [{ Folded: false }], $"A click on the run's placeholder left it folded: {Folds()}");
        // The path's start, which the pane shows however long the path is.
        int frame = shown.IndexOf("Two_and_two_make_five() in ", StringComparison.Ordinal) + "Two_and_two_make_five() in ".Length + 1;
        // Away from the file's line first, so the click is what brings it back there.
        editor.GoTo(new TextPosition(0, 0));
        Avalonia.Point at = Ui.RestOn(details, frame);
        Ui.Settle();
        Assert.True(details.HoveredLink is not null, $"The pointer rests on the frame's file in the details, but it is no link:\n{shown}");
        window.MouseDown(at, Avalonia.Input.MouseButton.Left);
        window.MouseUp(at, Avalonia.Input.MouseButton.Left);
        Ui.Settle();
        Assert.Equal(PathNames.Canonical(Source), window.EditorArea.Active?.Path);
        Assert.Equal(new TextPosition(16, 0), window.EditorArea.CodeEditor.CaretPosition);

        TestOutcome four = Method(window, "Two_and_two_make_four")!.Results[0];
        TestOutcome five = Method(window, "Two_and_two_make_five")!.Results[0];
        window.EditorArea.CodeEditor.GoTo(new TextPosition(9, 8));
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Two_and_two_make_four")!.Results.FirstOrDefault() is { } fresh && fresh != four, "the run of one test", TimeSpan.FromSeconds(60));
        Assert.Equal(TestState.Passed, Method(window, "Two_and_two_make_four")!.State);
        Ui.WaitFor(() => window.BottomPanel.Tests.Selected is [{ } alone] && alone == Method(window, "Two_and_two_make_four"),
            () => $"the test run alone chosen, its result beside it, where [{string.Join(", ", window.BottomPanel.Tests.Selected.Select(n => n.Name))}] is");
        Assert.Same(five, Method(window, "Two_and_two_make_five")!.Results[0]);
        Assert.Equal(TestState.Failed, Method(window, "Two_and_two_make_five")!.State);

        string broken = Write("Broken.cs", "namespace Sums.Tests;\n\npublic static class Broken\n{\n    public static int Count => \"none\";\n}\n");
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run to end at its build", TimeSpan.FromSeconds(120));
        Assert.StartsWith("Build failed", window.Status, StringComparison.Ordinal);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Build), "The tests' build failed, but the Build window did not come forward with its error as Rider's does");
        Assert.True(window.StatusPlace?.Name.English == "see it in Problems, Build", $"\"{window.Status}\" in the status bar goes to '{window.StatusPlace?.Name.English}', not to the build's errors in Problems");
        Assert.Contains("Broken.cs(5,32): error CS0029", window.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);
        File.Delete(broken);
    }

    private static void Below_a_comment_holding_line_breaks_only_roslyn_counts_each_tests_icon_and_menu_stay_on_its_line(MainWindow window, string source)
    {
        // Roslyn counts four more lines in the comment than the editor does.
        window.OpenFile(source);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Contains(new TestMark(5, TestMarkKind.NotRun), editor.TestMarks);
        Assert.Contains(new TestMark(8, TestMarkKind.NotRun), editor.TestMarks);
        Assert.Contains(new TestMark(15, TestMarkKind.NotRun), editor.TestMarks);

        int name = editor.Document.Snapshot.ToString().IndexOf("Two_and_two_make_five", StringComparison.Ordinal) + 2;
        Ui.RightClick(editor, editor.PointOf(name) + new Vector(1, editor.LineHeight / 2));
        Avalonia.Controls.ContextMenu menu = window.OpenContextMenu ?? throw new InvalidOperationException("No context menu opened");
        string?[] offered = [.. menu.Items.OfType<Avalonia.Controls.MenuItem>().Select(i => i.Header as string)];
        Assert.All((Words[])[TestingWords.RunNamed("Two_and_two_make_five"), TestingWords.DebugNamed("Two_and_two_make_five"), TestingWords.RunNamedUntilFailure("Two_and_two_make_five"),
            TestingWords.RunNamedWithCoverage("Two_and_two_make_five")], act => Assert.Contains(act.Shown, offered));
        menu.Close();
    }

    private void Run_until_failure_repeats_a_test_until_it_fails_and_shows_that_run()
    {
        // Passes twice, then fails: it counts its runs in a file of its own.
        string count = Path.Combine(Folder, "runs.txt");
        Write("FlakyTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class FlakyTests\n{\n    [Fact]\n    public void Flaky()\n    {\n" +
            $"        string path = @\"{count}\";\n" +
            "        int run = (File.Exists(path) ? int.Parse(File.ReadAllText(path)) : 0) + 1;\n        File.WriteAllText(path, run.ToString());\n" +
            "        Assert.True(run < 3, $\"failed on its run {run}\");\n    }\n}\n");
        MainWindow window = Open();
        Task<Words?> found = window.Tests.DiscoverAsync(window.Folder!);
        Assert.Null(Ui.Await(found, "the tests to be found", TimeSpan.FromSeconds(120)));

        window.Perform(AppActions.ShowTests);
        Avalonia.Controls.ListBox tree = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.BottomPanel.Tests)
            .OfType<Avalonia.Controls.ListBox>().First(l => ReferenceEquals(l.ItemsSource, window.Tests.Tree.Rows));
        Ui.WaitFor(() => window.Tests.Tree.Rows.Any(r => r.Name == "FlakyTests"), "the flaky test's class in the tree");
        if (window.Tests.Tree.Rows.First(r => r.Name == "FlakyTests") is { IsExpanded: false } flaky)
        {
            window.Tests.Tree.Toggle(flaky);
        }
        tree.SelectedItem = window.Tests.Tree.Rows.First(r => r.Name == "Flaky");
        // The rows' menu names each of the window's actions as every other menu does, by its title in the window's registry.
        string[] titled = [.. new[] { AppActions.RunTests, AppActions.DebugTests, AppActions.RunTestsUntilFailure, AppActions.CoverTests, AppActions.NewTestSession, AppActions.AppendToTestSession }
            .Select(id => Titled(window, id))];
        string[] listed = [.. Ui.MenuOf(tree).Select(i => i.Header as string ?? string.Empty).Take(titled.Length)];
        Assert.True(listed.SequenceEqual(titled), $"The Unit Tests rows' menu named its actions [{string.Join(", ", listed)}], not as the window titles them [{string.Join(", ", titled)}]");
        string[] untitled = [.. Avalonia.LogicalTree.LogicalExtensions.GetLogicalDescendants(window.BottomPanel.Tests).OfType<Button>()
            .Where(b => b is not ToggleButton && ActionButtons.GetAction(b) is { } id && ActionTips.Of(b)?.StartsWith(Titled(window, id), StringComparison.Ordinal) != true)
            .Select(b => $"{ActionButtons.GetAction(b)}: {ActionTips.Of(b)}")];
        Assert.True(untitled.Length == 0, $"The Unit Tests window's toolbar names actions otherwise than the window titles them: {string.Join("; ", untitled)}");
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTestsUntilFailure));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Flaky")?.State == TestState.Failed, "the run that fails", TimeSpan.FromSeconds(180));
        Assert.Equal(3, window.Tests.Runs);
        Assert.Equal("Flaky failed on run 3", window.Status);
        Assert.Contains("failed on its run 3", Method(window, "Flaky")!.Details, StringComparison.Ordinal);
        Assert.Same(Method(window, "Flaky"), tree.SelectedItem);
        window.Close();
    }

    private static void WriteFrameworksGate(string solution)
    {
        // The frameworks come from a property, as MSBuild evaluates them, not as the project file writes them.
        Write(solution, "Frameworks.Tests/Frameworks.Tests.csproj", TestProject($"{TestProjects.Framework};net11.0"));
        Write(solution, "Frameworks.Tests/RuntimeTests.cs",
            "using Xunit;\n\nnamespace Frameworks.Tests;\n\npublic class RuntimeTests\n{\n    [Fact]\n    public void Runs_on_eleven() => Assert.Equal(11, Environment.Version.Major);\n\n" +
            "    [Fact]\n    public void Runs_anywhere() { }\n}\n");
    }

    private void A_project_built_for_two_frameworks_runs_under_each_and_shows_each_ones_results_under_it(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run of every test", TimeSpan.FromSeconds(180));
        TestNode project = Assert.Single(window.Tests.Tree.Roots);
        Assert.Equal([TestProjects.Framework, "net11.0"], project.Children.Select(c => c.Name));
        Assert.All(project.Children, c => Assert.Equal(TestNodeKind.Framework, c.Kind));
        Assert.Equal(TestState.Failed, Under(TestProjects.Framework, "Runs_on_eleven").State);
        Assert.Equal(TestState.Passed, Under("net11.0", "Runs_on_eleven").State);
        Assert.Equal(TestState.Passed, Under(TestProjects.Framework, "Runs_anywhere").State);
        Assert.Equal(TestState.Passed, Under("net11.0", "Runs_anywhere").State);
        Assert.Equal(TestState.Failed, project.State);
        Assert.Equal(TestState.Passed, project.Children[1].State);
        Assert.Equal(["Frameworks.Tests", TestProjects.Framework, "Frameworks.Tests", "RuntimeTests", "Runs_anywhere", "Runs_on_eleven", "net11.0"],
            window.Tests.Tree.Rows.Take(7).Select(r => r.Name));
        window.Close();

        TestNode Under(string framework, string method) => project.Children.Single(c => c.Name == framework).Methods.Single(m => m.Name == method);
    }

    /// <summary>What runs where: each framework of a multi-targeted project, a project's own test attribute, a base
    /// class's test as each derived one, STA and derived-attribute run icons, and NUnit's and MSTest's named rows.</summary>
    [AvaloniaFact]
    public void A_test_run_from_its_icon_or_the_caret_runs_as_its_framework_and_project_take_it_and_each_case_is_a_row_that_counts()
    {
        restored.Expect(2);
        string frameworks = PathNames.Canonical(TestFolders.Create("tests-"));
        string frameworksFile = WriteFrameworksIcon(frameworks);
        string ownAndSta = PathNames.Canonical(TestFolders.Create("tests-"));
        (string ownFile, string staFile) = WriteOwnAndSta(ownAndSta);
        string named = PathNames.Canonical(TestFolders.Create("tests-"));
        WriteNamedCases(named);
        RestoreParallel(
            Path.Combine(frameworks, "Frameworks.Tests"),
            Path.Combine(ownAndSta, "Tests.slnx"),
            Path.Combine(named, "Named.slnx"));
        try
        {
            StepApart("the first run of a multi targeted project's test from its run icon runs it under each framework",
                t => t.The_first_run_of_a_multi_targeted_projects_test_from_its_run_icon_runs_it_under_each_framework(frameworks, frameworksFile));
            StepApart("a class run at the caret runs its test marked by an attribute of the project's own",
                t => t.A_class_run_at_the_caret_runs_its_test_marked_by_an_attribute_of_the_projects_own());
            StepApart("a base class's test run at the caret runs as each derived class and its icon takes their result",
                t => t.A_base_classs_test_run_at_the_caret_runs_as_each_derived_class_and_its_icon_takes_their_result());
            StepApart("tests of an attribute the project derives and of STA test method have run icons before and after a run",
                t => t.Tests_of_an_attribute_the_project_derives_and_of_sta_test_method_have_run_icons_before_and_after_a_run(ownAndSta, ownFile, staFile));
            StepApart("NUnit cases named by test name and MSTest rows named by display name are rows of their methods that run and count",
                t => t.Nunit_cases_named_by_test_name_and_mstest_rows_named_by_display_name_are_rows_of_their_methods_that_run_and_count(named));
        }
        finally
        {
            DeleteFolders(frameworks, ownAndSta, named);
        }
    }

    /// <summary>A test written in a Razor component's <c>@code</c>, as bUnit's are (#3422): before any build it is listed under
    /// its component's class from the C# Razor's generator makes of it, at its name's line in the component, which marks it
    /// there; run from its mark, it fails naming the component's line. The component lies in a folder, as most do.</summary>
    [AvaloniaFact]
    public void A_test_in_a_razor_components_code_is_listed_before_a_build_marked_in_the_component_and_its_failure_placed_there()
    {
        string folder = NewFolder();
        Write(folder, "Components.Tests.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk.Razor\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n" +
            $"  <ItemGroup>\n    <FrameworkReference Include=\"Microsoft.AspNetCore.App\" />\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n" +
            $"    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n" +
            "  </ItemGroup>\n</Project>\n");
        Write(folder, "_Imports.razor", "@using Xunit\n");
        string component = PathNames.Canonical(Write(folder, "Counting/CounterTests.razor", "<p>Counts.</p>\n\n@code {\n    [Fact]\n    public void Two_and_two_make_four() => Assert.Equal(4, 2 + 2);\n\n" +
            "    [Fact]\n    public void Two_and_two_make_five()\n    {\n        Assert.Equal(5, 2 + 2);\n    }\n}\n"));
        RestoreParallel(Path.Combine(folder, "Components.Tests.csproj"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: true);
        try
        {
            Ui.WaitFor(() => Method(window, "Two_and_two_make_five") is { Written: { } at } && PathNames.Same(at.Path, component),
                () => $"the component's tests listed where it writes them, where the tree shows [{string.Join(", ", Shown(window))}]", TimeSpan.FromMinutes(2));
            TestNode five = Method(window, "Two_and_two_make_five")!;
            Assert.True(five.Parent?.Name == "CounterTests" && five.FullName == "Components.Tests.Counting.CounterTests.Two_and_two_make_five" && five.Line == 8,
                $"A component's test was listed as {five.FullName} under {five.Parent?.Name} at line {five.Line}, where the runner names it after the component's class and the component writes it on line 8");
            string bin = Path.Combine(folder, "bin");
            Assert.False(Directory.Exists(bin) && Directory.EnumerateFiles(bin, "*.dll", SearchOption.AllDirectories).Any(), "The component's tests were listed only once the project was built");
            Assert.Equal(TestState.NotRun, Method(window, "Two_and_two_make_four")!.State);

            TestMarkMenu(window, component, "    public void Two_and_two_make_five()");
            Ui.Choose(window.TestMarkMenu, TestingWords.RunNamed("Two_and_two_make_five").Shown);
            Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Two_and_two_make_five")?.State == TestState.Failed,
                () => $"the run of the component's test from its mark, which is {Method(window, "Two_and_two_make_five")?.State}", TimeSpan.FromMinutes(2));
            Assert.Equal(TestState.NotRun, Method(window, "Two_and_two_make_four")!.State);
            Assert.Contains("CounterTests.razor:line 10", Method(window, "Two_and_two_make_five")!.Details, StringComparison.Ordinal);
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => editor.TestMarks.Contains(new TestMark(7, TestMarkKind.Failed)) && editor.TestMarks.Contains(new TestMark(4, TestMarkKind.NotRun)),
                () => $"the component's marks coloured by the run, where they are [{string.Join(", ", editor.TestMarks)}]");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Parameterized NUnit fixtures, platform-mapped .slnx and .sln builds, a test run among two solutions, and
    /// a single data row run with Rerun Failed.</summary>
    [AvaloniaFact]
    public void A_test_project_mapped_by_platform_or_among_solutions_builds_and_runs_its_cases()
    {
        restored.Expect(1);
        string fixtures = PathNames.Canonical(TestFolders.Create("tests-"));
        WriteNUnitFixtures(fixtures);
        string mappedSlnx = PathNames.Canonical(TestFolders.Create("tests-"));
        (string slnxFile, string slnxPlatform) = WriteMappedPlatform(mappedSlnx, "slnx");
        string mappedSln = PathNames.Canonical(TestFolders.Create("tests-"));
        (string slnFile, string slnPlatform) = WriteMappedPlatform(mappedSln, "sln");
        string twoSolutions = PathNames.Canonical(TestFolders.Create("tests-"));
        string[] twoTargets = WriteTwoSolutions(twoSolutions);
        RestoreParallel(
            Path.Combine(fixtures, "Fixtures.Tests"),
            Path.Combine(mappedSlnx, "Mapped.slnx"),
            Path.Combine(mappedSln, "Mapped.sln"),
            twoTargets[0],
            twoTargets[1]);
        try
        {
            StepApart("each instance of an NUnit fixture made with arguments is a row of its method that runs and counts",
                t => t.Each_instance_of_an_nunit_fixture_made_with_arguments_is_a_row_of_its_method_that_runs_and_counts(fixtures));
            StepApart("a test project its .slnx maps to a platform is found where the solution's build put it and runs from the caret",
                t => t.A_test_project_its_solution_maps_to_a_platform_is_found_where_the_solutions_build_put_it_and_runs_from_the_caret(mappedSlnx, slnxFile, slnxPlatform));
            StepApart("a test project its .sln maps to a platform is found where the solution's build put it and runs from the caret",
                t => t.A_test_project_its_solution_maps_to_a_platform_is_found_where_the_solutions_build_put_it_and_runs_from_the_caret(mappedSln, slnFile, slnPlatform));
            StepApart("a test run at the caret in a folder of two solutions builds its project and what it references alone",
                t => t.A_test_run_at_the_caret_in_a_folder_of_two_solutions_builds_its_project_and_what_it_references_alone(twoSolutions));
            StepApart("a passing data row run alone leaves its method failed by another row and rerun failed runs that row",
                t => t.A_passing_data_row_run_alone_leaves_its_method_failed_by_another_row_and_rerun_failed_runs_that_row());
        }
        finally
        {
            DeleteFolders(fixtures, mappedSlnx, mappedSln, twoSolutions);
        }
    }

    /// <summary>A file's own project run from its icon, conditional framework symbols, test actions offered only where
    /// tests live, convention-based frameworks, and unit test sessions kept with the folder.</summary>
    [AvaloniaFact]
    public void A_test_run_by_icon_symbols_or_solution_row_runs_its_own_projects_and_sessions()
    {
        restored.Expect(1);
        string parsers = PathNames.Canonical(TestFolders.Create("tests-"));
        string parserFile = WriteParsers(parsers);
        string gated = PathNames.Canonical(TestFolders.Create("tests-"));
        WriteGated(gated);
        string actionsSolution = PathNames.Canonical(TestFolders.Create("tests-"));
        WriteTestActionsSolution(actionsSolution);
        string fixie = PathNames.Canonical(TestFolders.Create("tests-"));
        (string fixieProject, string fixieTests) = WriteFixie(fixie);
        RestoreParallel(
            Path.Combine(parsers, "Parsers.slnx"),
            Path.Combine(gated, "Gated.Tests"),
            Path.Combine(actionsSolution, "Both.slnx"),
            fixieProject);
        try
        {
            StepApart("a test run from its run icon runs in its file's project alone where another declares the same name",
                t => t.A_test_run_from_its_run_icon_runs_in_its_files_project_alone_where_another_declares_the_same_name(parsers, parserFile));
            StepApart("a test under its framework's symbols is listed from its code and runs at the caret and one under a symbol it lacks is none",
                t => t.A_test_under_its_frameworks_symbols_is_listed_from_its_code_and_runs_at_the_caret_and_one_under_a_symbol_it_lacks_is_none(gated));
            StepApart("test actions are offered only where tests are and the solution row runs its tests",
                t => t.Test_actions_are_offered_only_where_tests_are_and_the_solution_row_runs_its_tests(actionsSolution));
            StepApart("a test project whose framework finds its tests by convention says why none is listed until built, then lists them as its runner finds them, for an agent too",
                t => t.A_test_project_whose_framework_finds_its_tests_by_convention_says_why_none_is_listed_until_built_then_lists_them_as_its_runner_finds_them_for_an_agent_too(fixie, fixieTests));
            StepApart("test sessions made appended to and run from the keys run their tests alone and come back with the folder",
                t => t.Test_sessions_made_appended_to_and_run_from_the_keys_run_their_tests_alone_and_come_back_with_the_folder());
        }
        finally
        {
            DeleteFolders(parsers, gated, actionsSolution, fixie);
        }
    }

    /// <summary>A fake created from context actions running green, each group's count across filters and search, and a
    /// failed test's folded frames shown beside their chip.</summary>
    [AvaloniaFact]
    public void A_fake_from_context_actions_runs_green_and_group_counts_and_folded_frames_show_whole()
    {
        restored.Expect(1);
        string fakeShop = PathNames.Canonical(TestFolders.Create("tests-"));
        string substituted = WriteFakeShop(fakeShop);
        RestoreParallel(Path.Combine(fakeShop, "Shop.slnx"));
        string countsSums = restored.Take("tests-", WriteSums);
        try
        {
            StepApart("a fake made of a dependency from show fixes and refactorings stands in for it in a test that runs green",
                t => t.A_fake_made_of_a_dependency_from_show_context_actions_stands_in_for_it_in_a_test_that_runs_green(fakeShop, substituted));
            StepApart("each group says how many tests under it the filters and search let through a test under two categories once",
                t => t.Each_group_says_how_many_tests_under_it_the_filters_and_search_let_through_a_test_under_two_categories_once(countsSums));
            StepApart("a failed test's folded frames are said right beside their chip and whole in its details",
                _ => A_failed_tests_folded_frames_are_said_right_beside_their_chip_and_whole_in_its_details(countsSums));
        }
        finally
        {
            DeleteFolders(fakeShop, countsSums);
        }
    }

    /// <summary>A failed test's details wrap its frame short of the chip its runners' folded frames stand behind, so what
    /// they are ("3 frames of .NET and Xunit") is said a space on from the chip and whole inside the details, where at a
    /// laptop's width it ran past their edge (#2642).</summary>
    private static void A_failed_tests_folded_frames_are_said_right_beside_their_chip_and_whole_in_its_details(string sumsFolder)
    {
        MainWindow window = Open(sumsFolder);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public void Two_and_two_make_fi");
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Two_and_two_make_five")?.State == TestState.Failed, () => $"the failing test's run: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        Tree(window).SelectedItem = Method(window, "Two_and_two_make_five");
        Ui.Settle();
        CodeEditor details = Details(window);
        Ui.WaitFor(() => details.FoldRegions is [{ Folded: true }] && details.Decorations.LineAnnotations is [_], "the runners' frames folded, saying what they are");
        LineAnnotation said = details.Decorations.LineAnnotations[0];
        Rect? box = null;
        Ui.WaitFor(() => (box = details.AnnotationBox(said.Line, said.Text.Shown)) is not null, () => $"'{said.Text.English}' drawn beside the fold's chip");
        double end = details.PointOf(details.FoldRegions[0].Start).X;
        Assert.True(box!.Value.Left - end < 2 * details.LineHeight && box.Value.Right <= details.Bounds.Width,
            $"'{said.Text.English}' stood from {box.Value.Left:0} to {box.Value.Right:0} in details {details.Bounds.Width:0} wide, its frame's code ending at {end:0}: "
            + "far from its chip, or past the details' edge");
        window.Close();
    }

    /// <summary>Test sessions from the keys (#2311): New Session at the caret makes one of the test there, alone in its tab;
    /// New Session in the window makes a second of the class chosen, renamed from its tab's menu, Append to Session adds the
    /// theory at the caret, and Run Current Session runs those tests alone; Delete takes a test out; the sessions come back
    /// with the folder, a tab shows another, and sessions restored anew have tabs of their own; Go to Test goes from a type to
    /// its test class and back; and a method appended inside a class left out is in.</summary>
    private void Test_sessions_made_appended_to_and_run_from_the_keys_run_their_tests_alone_and_come_back_with_the_folder()
    {
        string doubler = Write("Doubler.cs", "namespace Sums.Tests;\n\npublic static class Doubler\n{\n    public static int Twice(int value) => value * 2;\n}\n");
        string doublerTests = Write("DoublerTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class DoublerTests\n{\n    [Fact]\n    public void Twice_two() => Assert.Equal(4, Doubler.Twice(2));\n}\n");
        string settings = NewFolder();
        MainWindow window = Keeping(settings, Folder);
        Ui.WaitFor(() => Method(window, "Twice_two") is not null && Method(window, "Doubles") is not null, "the tests read from the code");
        window.OpenFile(Source);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.PlaceAfter(editor, "public void Two_and_two_make_four");
        string unmade = window.Actions.WhyNot(AppActions.AppendToTestSession, window.Actions.Context())?.Shown ?? string.Empty;
        Assert.True(unmade.Contains(Titled(window, AppActions.NewTestSession), StringComparison.Ordinal),
            $"Append to Unit Test Session before any session greys naming no action that makes one as the menus title it: {unmade}");
        Ui.Run(window, AppActions.NewTestSession);
        TestSession first = Assert.Single(window.Tests.Tree.Sessions);
        Assert.Equal("Two_and_two_make_four", first.Name);
        Assert.Same(first, window.Tests.Tree.Shown);
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    SumTests", "      Two_and_two_make_four"], Shown(window));

        ListBox tree = Tree(window);
        Ui.Run(window, AppActions.ShowAllTests);
        Assert.True(window.Tests.Tree.Shown is null && tree.IsKeyboardFocusWithin, "Show All Unit Tests left a session shown or the keys elsewhere");
        Ui.Click(tree.ContainerFromItem(window.Tests.Tree.Rows.Single(r => r.Name == "DoublerTests"))!);
        Ui.Run(window, AppActions.NewTestSession);
        Assert.Equal(["Two_and_two_make_four", "DoublerTests"], window.Tests.Tree.Sessions.Select(s => s.Name));
        Assert.Equal("DoublerTests", window.Tests.Tree.Shown?.Name);
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    DoublerTests", "      Twice_two"], Shown(window));
        // Renamed from its tab's menu in the naming popup, the session's tab takes the name.
        Passenger.App.ToolWindows.ToolTabs.Strip<object> sessionTabs = window.BottomPanel.Tests.Sessions.GetVisualDescendants().OfType<Passenger.App.ToolWindows.ToolTabs.Strip<object>>().Single();
        Ui.ChooseFromMenu(sessionTabs.Toggles[2], Titled(window, AppActions.RenameTestSession));
        Assert.IsType<Passenger.App.Vcs.NamePopup>(window.Popup).Text = string.Empty;
        window.KeyTextInput("Doubling");
        Ui.Press(window, "ENTER");
        Assert.True(window.Tests.Tree.Sessions.Select(s => s.Name).SequenceEqual(["Two_and_two_make_four", "Doubling"])
            && window.BottomPanel.Tests.Sessions.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Doubling" && t.IsEffectivelyVisible),
            $"Rename Unit Test Session left the sessions [{string.Join(", ", window.Tests.Tree.Sessions.Select(s => s.Name))}], where the shown one is Doubling on its tab too");
        // Rename's own keys on a row of a session's tests name the session, never what is at the caret behind.
        Ui.Click(tree.ContainerFromItem(window.Tests.Tree.Rows[0])!);
        Ui.Run(window, AppActions.Rename);
        Assert.True(window.Popup is Passenger.App.Vcs.NamePopup { Text: "Doubling" }, $"Rename on a row of the session Doubling opened {window.Popup?.ToString() ?? "nothing"}, saying {window.Status}");
        Ui.Press(window, "ESCAPE");

        editor.Focus();
        Ui.PlaceAfter(editor, "public void Doubles");
        Ui.Run(window, AppActions.AppendToTestSession);
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    DoublerTests", "      Twice_two", "    SumTests", "      Doubles"], Shown(window));
        editor.Focus();
        Ui.Run(window, AppActions.TestsQuickList);
        Passenger.App.Vcs.ChoicePopup operations = Assert.IsType<Passenger.App.Vcs.ChoicePopup>(window.Popup);
        Assert.True(operations.Rows.Any(r => r.Label.English == "Run Current Unit Test Session" && r.Detail.English.Length > 0),
            $"Unit Test Operations listed [{string.Join("; ", operations.Rows.Select(r => $"{r.Label} {r.Detail}"))}], not Run Current Session with its keys");
        window.KeyTextInput("Run Current");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Twice_two")?.State == TestState.Passed, "the session's run", TimeSpan.FromSeconds(120));
        Assert.Equal(TestState.Passed, Method(window, "Doubles")!.State);
        Assert.True(Method(window, "Two_and_two_make_four")!.State == TestState.NotRun && Method(window, "Two_and_two_make_five")!.State == TestState.NotRun,
            "Run Current Session ran tests of no session shown, not the session's alone");
        Assert.Equal("3", Count(window, "All Tests"));

        Ui.Click(tree.ContainerFromItem(window.Tests.Tree.Rows.Single(r => r.Name == "Twice_two"))!);
        Ui.Press(window, new Keystroke(ListKeys.RemoveKey, Avalonia.Input.KeyModifiers.None).Notation());
        Assert.DoesNotContain(Shown(window), r => r.Trim() is "Twice_two" or "DoublerTests");
        window.Close();

        MainWindow again = Keeping(settings, Folder);
        Ui.WaitFor(() => Method(again, "Doubles") is not null, "the tests read from the code");
        Assert.Equal(["Two_and_two_make_four", "Doubling"], again.Tests.Tree.Sessions.Select(s => s.Name));
        Assert.Equal("Doubling", again.Tests.Tree.Shown?.Name);
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    SumTests", "      Doubles"], Shown(again).Take(4));
        Passenger.App.ToolWindows.ToolTabs.Strip<object> tabs = again.BottomPanel.Tests.Sessions.GetVisualDescendants().OfType<Passenger.App.ToolWindows.ToolTabs.Strip<object>>().Single();
        Assert.Equal(3, tabs.Toggles.Count);
        Ui.Click(tabs.Toggles[1]);
        Assert.Equal("Two_and_two_make_four", again.Tests.Tree.Shown?.Name);

        again.OpenFile(doubler);
        Ui.Settle();
        CodeEditor shown = again.EditorArea.CodeEditor;
        shown.Focus();
        Ui.PlaceAfter(shown, "class Doub");
        Ui.Run(again, AppActions.GoToTest);
        Ui.WaitFor(() => PathNames.Same(again.EditorArea.Active?.Path ?? string.Empty, doublerTests), () => $"Go to Test to DoublerTests.cs, at {again.EditorArea.Active?.Path}");
        Assert.Equal(4, again.EditorArea.CodeEditor.CaretPosition.Line);
        Ui.Run(again, AppActions.GoToTest);
        Ui.WaitFor(() => PathNames.Same(again.EditorArea.Active?.Path ?? string.Empty, doubler), () => $"Go to Test back to Doubler.cs, at {again.EditorArea.Active?.Path}");
        Assert.Equal(2, again.EditorArea.CodeEditor.CaretPosition.Line);

        // A session of the whole project with a class taken out takes a method of that class in again when it is appended.
        ListBox rows = Tree(again);
        Ui.Run(again, AppActions.ShowAllTests);
        Ui.Click(rows.ContainerFromItem(again.Tests.Tree.Rows.Single(r => r.Kind == TestNodeKind.Project))!);
        Ui.Run(again, AppActions.NewTestSession);
        Ui.Click(rows.ContainerFromItem(again.Tests.Tree.Rows.Single(r => r.Name == "SumTests"))!);
        Ui.Press(again, new Keystroke(ListKeys.RemoveKey, Avalonia.Input.KeyModifiers.None).Notation());
        Assert.DoesNotContain(Shown(again), r => r.Trim() == "SumTests");
        again.OpenFile(Source);
        Ui.Settle();
        again.EditorArea.CodeEditor.Focus();
        Ui.PlaceAfter(again.EditorArea.CodeEditor, "public void Doubles");
        Ui.Run(again, AppActions.AppendToTestSession);
        Assert.True(Shown(again).Select(r => r.Trim()).Where(r => r is "SumTests" or "Doubles" or "Two_and_two_make_four").SequenceEqual(["SumTests", "Doubles"]),
            $"Doubles appended to a session of its project that left SumTests out shows as [{string.Join(", ", Shown(again))}], not taken in again alone");

        // A folder's opening restores sessions of the names shown before, each a session of its own, whose tab is its.
        again.Tests.Tree.Restore([.. again.Tests.Tree.Sessions.Select(s => new TestSession(s.Name, s.Tests, s.Left))], null);
        Ui.Settle();
        Ui.Click(tabs.Toggles[1]);
        Assert.True(ReferenceEquals(again.Tests.Tree.Shown, again.Tests.Tree.Sessions[0]),
            $"The first session's tab showed {again.Tests.Tree.Shown?.Name ?? "All Tests"}, a session no longer the folder's");
        again.Close();
    }

    /// <summary>Show Fixes and Refactorings offers Create Fake at an interface's name into the test project that sees it, first, and
    /// at a sealed class the seam it needs; the fake is made as one command of Undo; Fill Arguments with Doubles from the Code
    /// menu writes a call's missing clock as a double of the mocking library the project references, one step of Undo; and
    /// tests standing them in run green (#2087). Create Fake while the server loads says it waits for the server, never that there is nothing to
    /// fake. A signpost counts the usages of its own project's type where another project's has the same name.</summary>
    private static string WriteFakeShop(string solution)
    {
        Write(solution, "Shop/Shop.csproj", TestProjects.Library("<Nullable>enable</Nullable>", "<ImplicitUsings>enable</ImplicitUsings>"));
        Write(solution, "Shop/Greeter.cs", McpTests.ClockedGreeter);
        Write(solution, "Shop.Tests/Shop.Tests.csproj", TestProject(TestProjects.Framework).With(
            "  <ItemGroup>\n    <ProjectReference Include=\"../Shop/Shop.csproj\" />\n    <ProjectReference Include=\"../NSubstitute/NSubstitute.csproj\" />\n  </ItemGroup>\n"));
        Write(solution, "Shop.Tests/Diary.cs", "namespace Shop;\n\npublic sealed class Calendar\n{\n}\n\npublic static class Diary\n{\n    public static Calendar Make() => new Calendar();\n}\n");
        string substituted = Write(solution, "Shop.Tests/SubstitutedTests.cs",
            "using Xunit;\n\nnamespace Shop.Tests;\n\npublic class SubstitutedTests\n{\n    [Fact]\n    public void Greets_at_midnight()\n    {\n" +
            "        Assert.Equal(\"Good morning, Ada\", new Greeter().Greet(\"Ada\"));\n    }\n}\n");
        Write(solution, "NSubstitute/NSubstitute.csproj", TestProjects.Library("<Nullable>enable</Nullable>"));
        Write(solution, "NSubstitute/Substitute.cs", McpTests.SubstituteStandIn);
        Write(solution, "Shop.slnx", "<Solution>\n  <Project Path=\"Shop/Shop.csproj\" />\n  <Project Path=\"Shop.Tests/Shop.Tests.csproj\" />\n" +
            "  <Project Path=\"NSubstitute/NSubstitute.csproj\" />\n</Solution>\n");
        return substituted;
    }

    private void A_fake_made_of_a_dependency_from_show_context_actions_stands_in_for_it_in_a_test_that_runs_green(string solution, string substituted)
    {
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        TaskCompletionSource loading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // Pumped, not settled: the server's load held waits on the window.
            Task opening = window.OpenFolder(solution);
            Ui.PumpUntil(() => opening.IsCompleted && window.CSharpService is not null, "the folder to open with a language server", TimeSpan.FromMinutes(1));
            Task held = window.Session.DesignTimeBuilds.HoldNextAsked(Path.Combine(solution, "Shop", "Shop.csproj"), loading.Task);
            window.OpenFile(Path.Combine(solution, "Shop", "Greeter.cs"));
            Ui.PumpUntil(() => held.IsCompleted && window.EditorArea.Active?.Name == "Greeter.cs", "the server's load of Shop to be held with Greeter.cs open", TimeSpan.FromMinutes(2));
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "interface ICl");
            window.Perform(AppActions.CreateFake);
            Assert.True(window.Status!.StartsWith("Create Fake needs the C# language server: ", StringComparison.Ordinal),
                $"Create Fake while the server loaded Shop said \"{window.Status}\", where it waits for the server");
        }
        finally
        {
            loading.TrySetResult();
        }
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, () => $"the language server to load the projects ({window.CSharpService?.State})", TimeSpan.FromMinutes(3));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;

        // The test project's own Calendar has the id of Shop's, and each signpost counts its own project's.
        string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
        Ui.WaitFor(() => Said(9) == "no usages", () => $"Shop's Calendar's signpost says '{Said(9)}', where nothing uses it");
        window.OpenFile(Path.Combine(solution, "Shop.Tests", "Diary.cs"));
        Ui.Settle();
        Ui.WaitFor(() => Said(2) == "2 usages", () => $"Shop.Tests' own Calendar's signpost says '{Said(2)}', where its Diary uses it twice and Shop's Calendar of the same id is unused");
        window.OpenFile(Path.Combine(solution, "Shop", "Greeter.cs"));
        Ui.Settle();

        Ui.PlaceAfter(editor, "class Calen");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains("Create Fake of Calendar"), () => $"the sealed class's fake among [{string.Join(", ", window.Assist.Offered)}]");
        Assert.Equal("is sealed: Extract Interface, then Introduce Parameter", window.Assist.OfferedDetails[window.Assist.Offered.ToList().IndexOf("Create Fake of Calendar")]);
        Ui.Press(window, "ESCAPE");
        // An offer to make something fixes nothing: on a clean class's name the bulb stays unlit (#3114).
        Ui.WaitFor(() => window.Assist.FixMark is not null, "the bulb beside the clean class whose fake is offered");
        Assert.True(window.Assist.FixMark is { Lit: false } && editor.Markers.Count == 0, $"The bulb is lit on the name of a class with nothing to fix, where Create Fake is offered (the file's marks: [{string.Join(", ", editor.Markers.Select(m => m.Message))}])");

        Ui.PlaceAfter(editor, "interface ICl");
        Ui.Run(window, AppActions.QuickFix);
        const string Fix = "Create Fake of IClock in Shop.Tests";
        Ui.WaitFor(() => window.Assist.Offered.Contains(Fix), () => $"the clock's fake among [{string.Join(", ", window.Assist.Offered)}]");
        Assert.Equal(Fix, window.Assist.Offered[0]);
        Ui.Press(window, "ENTER");
        string fake = Path.Combine(solution, "Shop.Tests", "Fakes", "FakeClock.cs");
        Ui.WaitFor(() => File.Exists(fake) && window.EditorArea.Commands.ToUndo(null)?.Name.English == "Create Fake", () => $"the fake made as one command, the last {window.EditorArea.Commands.ToUndo(null)?.Name}");
        Assert.StartsWith("#nullable enable\n\nnamespace Shop.Tests.Fakes;", File.ReadAllText(fake).ReplaceLineEndings("\n"), StringComparison.Ordinal);

        // Fill Arguments with Doubles from the Code menu, in the call missing the clock, takes the library the project references.
        window.OpenFile(substituted);
        Ui.Settle();
        string unfilled = editor.Document.Snapshot.ToString();
        Ui.PlaceAfter(editor, "new Greeter(");
        Assert.True(window.Perform(AppActions.FillArgumentsWithDoubles));
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("new Greeter(Substitute.For<IClock>())", StringComparison.Ordinal),
            () => $"the call filled, the file reading\n{editor.Document.Snapshot}");
        string filled = editor.Document.Snapshot.ToString();
        Assert.StartsWith("using NSubstitute;", filled, StringComparison.Ordinal);
        // The double and its using are one step of Undo.
        Ui.Run(window, Passenger.Editor.EditorActions.Undo);
        Assert.Equal(unfilled, editor.Document.Snapshot.ToString());
        Ui.Run(window, Passenger.Editor.EditorActions.Redo);
        Assert.Equal(filled, editor.Document.Snapshot.ToString());

        Write(solution, "Shop.Tests/GreeterTests.cs", McpTests.GreeterTests);
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run of the tests standing the fake and the double in for the clock", TimeSpan.FromSeconds(180));
        Assert.True(Method(window, "Greets_in_the_morning")?.State == TestState.Passed && Method(window, "Says_the_zone_later_on")?.State == TestState.Passed
            && Method(window, "Greets_at_midnight")?.State == TestState.Passed, $"the tests using the fake and the double ran as {string.Join(", ", Shown(window))}");
        window.Close();
    }

    /// <summary>Stop ends a run whose test never ends with its test host, and the next run runs; a test host's crash
    /// is said with the test running then, is no pass in Local History and ends Run Until Failure; an assembly VSTest
    /// cannot look through hides no other project's tests.</summary>
    [AvaloniaFact]
    public void A_run_that_crashes_hangs_or_is_stopped_says_so_and_ends_whole_and_a_runs_settings_and_results_are_kept()
    {
        restored.Expect(2);
        string unsearchable = PathNames.Canonical(TestFolders.Create("tests-"));
        (string helpersFile, string realFile) = WriteUnsearchable(unsearchable);
        RestoreParallel(Path.Combine(unsearchable, "Shared.slnx"));
        try
        {
            Write("ExitingTests.cs",
                "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class ExitingTests\n{\n    [Fact]\n    public void Exits() => Environment.Exit(3);\n}\n");
            MainWindow crashing = Open();
            try
            {
                ListBox tree = Tree(crashing);
                Flow.Step("a run whose test host crashes says the crash and the test running then", () => A_run_whose_test_host_crashes_says_the_crash_and_the_test_running_then(crashing));
                Flow.Step("a run whose test host crashes is no pass in local history and ends run until failure", () => A_run_whose_test_host_crashes_is_no_pass_in_local_history_and_ends_run_until_failure(crashing, tree));
            }
            finally
            {
                crashing.Close();
                OpenWindows.CloseAll();
            }
            StepApart("stop ends a run whose test never ends and its test host and the next run runs",
                t => t.Stop_ends_a_run_whose_test_never_ends_and_its_test_host_and_the_next_run_runs());
            StepApart("an assembly VSTest cannot look through hides no other project's tests and a run of its own says why",
                t => t.An_assembly_vstest_cannot_look_through_hides_no_other_projects_tests_and_a_run_of_its_own_says_why(unsearchable, helpersFile, realFile));
        }
        finally
        {
            DeleteFolders(unsearchable);
        }
    }

    /// <summary>A test renamed as it runs is counted and a deleted file's tests leave the window; a project's run settings
    /// give their variables to its tests; a run's results come back when the folder opens again, which parses only the
    /// test files changed since.</summary>
    [AvaloniaFact]
    public void A_renamed_or_deleted_test_a_projects_run_settings_and_a_runs_kept_results_hold_across_openings()
    {
        restored.Expect(2);
        string settled = PathNames.Canonical(TestFolders.Create("tests-"));
        WriteSettled(settled);
        RestoreParallel(Path.Combine(settled, "Settled.Tests"));
        try
        {
            StepApart("a test renamed as it runs is counted in the tally and a deleted file's tests leave the window",
                t => t.A_test_renamed_as_it_runs_is_counted_in_the_tally_and_a_deleted_files_tests_leave_the_window());
            StepApart("a project's run settings file gives its variables to its tests beside its launch profiles",
                t => t.A_projects_run_settings_file_gives_its_variables_to_its_tests_beside_its_launch_profiles(settled));
            StepApart("a run's results come back as an earlier run's when the folder opens again until the tests run again",
                t => t.A_runs_results_come_back_as_an_earlier_runs_when_the_folder_opens_again_until_the_tests_run_again());
            Flow.StepApart<TestsCacheTests>("a second opening parses only the test files changed since and finds every test the first did", t =>
            {
                t.A_second_opening_parses_only_the_test_files_changed_since_and_finds_every_test_the_first_did();
                OpenWindows.CloseAll();
            });
        }
        finally
        {
            DeleteFolders(settled);
        }
    }

    private static string WriteFrameworksIcon(string solution)
    {
        Write(solution, "Frameworks.Tests/Frameworks.Tests.csproj", TestProject($"{TestProjects.Framework};net11.0"));
        return Write(solution, "Frameworks.Tests/RuntimeTests.cs",
            "using Xunit;\n\nnamespace Frameworks.Tests;\n\npublic class RuntimeTests\n{\n    [Fact]\n    public void Runs_anywhere() { }\n\n    [Fact]\n    public void Runs_too() { }\n\n    [Fact]\n    public void Falls() => Assert.Fail(\"as written\");\n}\n");
    }

    /// <summary>The first run of a multi-targeted project's test, from its run icon before any build, runs it under each
    /// framework, where the tree's row the menu chose, from the code, is gone once the build's tests come; and the method's
    /// row chosen in the window before a build runs it under each too, as its class's and its namespace's run all of theirs, and Run Until
    /// Failure of such a row ends at its first failure (#4200).</summary>
    private void The_first_run_of_a_multi_targeted_projects_test_from_its_run_icon_runs_it_under_each_framework(string solution, string file)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Ui.WaitFor(() => Method(window, "Runs_too") is not null, "the tests from their code");
        TestNode chosenBefore = Method(window, "Runs_too")!, falls = Method(window, "Falls")!;
        TestNode type = chosenBefore.Parent!, space = type.Parent!;
        Assert.Equal((TestNodeKind.Class, TestNodeKind.Namespace), (type.Kind, space.Kind));

        string runAnywhere = TestingWords.RunNamed("Runs_anywhere").Shown;
        Assert.Contains(runAnywhere, TestMarkMenu(window, file, "    public void Runs_anywhere() { }").Select(i => i.Header as string));
        Ui.Choose(window.TestMarkMenu, runAnywhere);
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run from the run icon", TimeSpan.FromSeconds(180));
        List<TestNode> anywhere = [.. window.Tests.Tree.Methods.Where(m => m.Name == "Runs_anywhere")];
        Assert.True(anywhere.Count == 2 && anywhere.All(m => m.State == TestState.Passed),
            $"The first run of Runs_anywhere from its run icon said '{window.BottomPanel.Tests.Status}' and left it [{string.Join(", ", anywhere.Select(m => $"{m.Framework}: {m.State}"))}], not passed under both frameworks");
        Assert.StartsWith("Tests passed: 2, failed: 0 of 2", window.BottomPanel.Tests.Status, StringComparison.Ordinal);

        Assert.True(chosenBefore.Gone, "The row of Runs_too from the code stayed in the tree once the build found it under each framework");
        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [chosenBefore]), "the run of the row chosen before the build", TimeSpan.FromSeconds(180));
        Assert.All(window.Tests.Tree.Methods.Where(m => m.Name == "Runs_too"), m => Assert.Equal(TestState.Passed, m.State));
        Assert.StartsWith("Tests passed: 2, failed: 0 of 2", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        foreach (TestNode group in (TestNode[])[type, space])
        {
            Assert.True(group.Gone, $"The {group.Kind} row from the code stayed in the tree once the build found its tests under each framework");
            Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [group]), $"the run of the {group.Kind} row chosen before the build", TimeSpan.FromSeconds(180));
            Assert.Equal((4, 2), (window.Tests.RunOutcomes.Count(o => o.State == TestState.Passed), window.Tests.RunOutcomes.Count(o => o.State == TestState.Failed)));
        }
        Ui.Launched(window, window.Tests.RunUntilFailureAsync(window.Folder!, [falls]), "the runs until a failure of the row chosen before the build", TimeSpan.FromSeconds(180));
        Assert.Equal(1, window.Tests.Runs);
        window.Close();
    }

    private void Stop_in_the_unit_tests_window_ends_a_run_while_it_builds_and_while_it_finds_the_tests()
    {
        // Finding this theory's rows waits until it is stopped, once it has said which test host looks for them.
        string host = Path.Combine(Folder, "discovering.txt");
        Write("SlowDiscoveryTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SlowDiscoveryTests\n{\n    public static IEnumerable<object[]> Rows\n    {\n        get\n        {\n" +
            $"            File.WriteAllText(@\"{host}\", Environment.ProcessId.ToString());\n" +
            "            Thread.Sleep(TimeSpan.FromMinutes(5));\n            yield return new object[] { 1 };\n        }\n    }\n\n" +
            "    [Theory]\n    [MemberData(nameof(Rows))]\n    public void Slow(int value) => Assert.Equal(1, value);\n}\n");
        MainWindow window = Open();
        Assert.True(window.Perform(AppActions.ShowTests));
        Ui.Settle();
        Button stop = StopButton(window);
        Assert.False(stop.IsEffectivelyEnabled, "The Unit Tests window's Stop could be pressed with no run going on");
        Assert.True(stop.GetVisualDescendants().OfType<PathIcon>().Single().Opacity < 1, "The Unit Tests window's Stop looked ready to press with no run going on");
        Assert.False(window.Perform(AppActions.StopTests), "Stop Unit Tests ran with no run going on");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Assert.True(window.IsBuilding, "Run All did not build first");
        Assert.True(stop.IsEffectivelyEnabled, "The Unit Tests window's Stop was disabled while Run All built");
        // The build's dotnet command starts once the project host has held its design-time builds off.
        Ui.PumpUntil(() => window.Builder.ProcessId is not null, "the build's dotnet command to start");
        int? build = window.Builder.ProcessId;
        Assert.True(window.Perform(AppActions.StopTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run to stop while it builds");
        Assert.False(stop.IsEffectivelyEnabled, "The Unit Tests window's Stop could still be pressed once the run it stopped had ended");
        Assert.False(window.IsBuilding);
        Assert.True(build is not { } building || Processes.Gone(building), "The build went on after Stop");
        Assert.Equal("Build stopped", window.BottomPanel.Tests.Status);

        Assert.True(window.Perform(AppActions.RunAllTests));
        int testHost = Processes.WrittenId(host, "the test host finding the tests");
        Assert.True(window.Perform(AppActions.StopTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run to stop while it finds the tests", TimeSpan.FromSeconds(60));
        Assert.True(Processes.Gone(testHost, TimeSpan.FromSeconds(30)), $"The test host finding the tests ({Processes.Describe(testHost)}) still ran after Stop");
        Assert.Equal(TestingWords.Stopped.English, window.BottomPanel.Tests.Status);
        List<TestNode> shown = [.. window.Tests.Tree.Roots.SelectMany(r => r.Methods)];
        Assert.Contains(shown, m => m.Name == "Slow");
        Assert.All(shown, m => Assert.Equal(TestState.NotRun, m.State));
        window.Close();
    }

    /// <summary>Stop ends a run whose test never ends within seconds, saying it stopped, its test host gone and the test
    /// not run; and the next run starts and runs.</summary>
    private void Stop_ends_a_run_whose_test_never_ends_and_its_test_host_and_the_next_run_runs()
    {
        string host = Path.Combine(Folder, "hanging.txt");
        Write("HangingTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class HangingTests\n{\n    [Fact]\n    public void Never_ends()\n    {\n" +
            $"        File.WriteAllText(@\"{host}\", Environment.ProcessId.ToString());\n" +
            "        Thread.Sleep(Timeout.Infinite);\n    }\n}\n");
        MainWindow window = Open();
        Tree(window);
        Ui.WaitFor(() => Method(window, "Never_ends") is not null && Method(window, "Two_and_two_make_four") is not null, "the tests in the Unit Tests window");

        Task<Words?> hanging = window.Tests.RunAsync(window.Folder!, [Method(window, "Never_ends")!]);
        int testHost = Processes.WrittenId(host, "the test host running the test that never ends");
        Assert.True(window.Perform(AppActions.StopTests));
        Assert.True(Ui.Await(hanging, "the run of the test that never ends to stop", TimeSpan.FromSeconds(20)) is null,
            $"The run of the test that never ends was refused: {window.BottomPanel.Tests.Status}");
        Assert.True(Processes.Gone(testHost, TimeSpan.FromSeconds(15)), $"The test host ({Processes.Describe(testHost)}) still ran after Stop");
        Assert.EndsWith(", stopped", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        Assert.Equal(TestState.NotRun, Method(window, "Never_ends")!.State);

        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [Method(window, "Two_and_two_make_four")!]), "the run after the stopped one", TimeSpan.FromSeconds(120));
        Assert.Equal(TestState.Passed, Method(window, "Two_and_two_make_four")!.State);
        window.Close();
    }

    /// <summary>Run Unit Tests at the caret on a class runs its every test as its build has them, one marked by an attribute
    /// of the project's own (a subclass of xUnit's Fact) with the rest, the tests found after the build.</summary>
    private void A_class_run_at_the_caret_runs_its_test_marked_by_an_attribute_of_the_projects_own()
    {
        string file = Write("CustomTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic sealed class MyFactAttribute : FactAttribute\n{\n}\n\npublic class CustomTests\n{\n" +
            "    [MyFact]\n    public void Via_its_own_attribute() => Assert.Equal(5, 2 + 2);\n\n    [Fact]\n    public void Plain() { }\n}\n");
        MainWindow window = Open();
        window.OpenFile(file);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public class Cust");
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Plain")?.State == TestState.Passed, () => $"the class's run: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        Assert.True(Method(window, "Via_its_own_attribute")?.State == TestState.Failed,
            $"The class's run left out its test marked by the project's own attribute: it said '{window.BottomPanel.Tests.Status}'");
        Assert.StartsWith("Tests passed: 1, failed: 1 of 2", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Run Unit Tests at the caret on an abstract base class's test runs it as each class deriving from it, found by
    /// the file and line the runner gives them, and the base's run icon takes their result; Go to Source takes a derived
    /// class's test to the line its runner names, though a break above it ends a line for the compiler alone.</summary>
    private void A_base_classs_test_run_at_the_caret_runs_as_each_derived_class_and_its_icon_takes_their_result()
    {
        string file = Write("InheritedTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\n/* Pasted:\u2028a line separator. */\npublic abstract class BaseChecks\n{\n    [Fact]\n    public void Shared()\n    {\n        Assert.True(GetType().Name.StartsWith(\"Concrete\"));\n    }\n}\n\n" +
            "public class ConcreteA : BaseChecks\n{\n}\n\npublic class ConcreteB : BaseChecks\n{\n}\n");
        MainWindow window = Open();
        window.OpenFile(file);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        int shared = Text(editor).Split('\n').ToList().IndexOf("    public void Shared()");
        Ui.WaitFor(() => document.TestMarks.Any(m => m.Line == shared), "the base class's test's run icon");
        Ui.PlaceAfter(editor, "void Sha");
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy, () => $"the base class's test's run: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        List<TestNode> derived = [.. window.Tests.Tree.Methods.Where(m => m.Name == "Shared")];
        Assert.True(derived.Select(m => m.FullName).Order(StringComparer.Ordinal).SequenceEqual(["Sums.Tests.ConcreteA.Shared", "Sums.Tests.ConcreteB.Shared"])
            && derived.All(m => m.State == TestState.Passed),
            $"Run at the base class's test said '{window.BottomPanel.Tests.Status}', leaving [{string.Join(", ", derived.Select(m => $"{m.FullName}: {m.State}"))}]");
        Assert.StartsWith("Tests passed: 2, failed: 0 of 2", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        Ui.WaitFor(() => document.TestMarks.Contains(new TestMark(shared, TestMarkKind.Passed)),
            () => $"the base class's test's run icon to take its derived tests' result; the file's icons are [{string.Join(", ", document.TestMarks)}]");
        // The runner names the method's first line of code, its opening brace, a line further on as the compiler counts.
        int brace = Text(editor).Split('\n').ToList().IndexOf("    {", shared);
        ListBox tree = Tree(window);
        tree.SelectedItem = derived[0];
        editor.Selections = SelectionSet.Single(0);
        Ui.ChooseFromMenu(tree, Passenger.App.ToolWindows.ListMenus.GoToSource.Shown);
        int went = editor.Document.Snapshot.GetLineFromOffset(editor.Selections.Primary.Caret);
        Assert.True(went == brace, $"Go to Source took {derived[0].FullName}, found by its runner alone, to line {went + 1}, not the line {brace + 1} its runner names: "
            + "its runner's line was read as the editor's past a break only the compiler counts");
        window.Close();
    }

    private static (string Own, string Sta) WriteOwnAndSta(string solution)
    {
        Write(solution, "Own.Tests/Own.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "Own.Tests/MyFactAttribute.cs", "using Xunit;\n\nnamespace Own.Tests;\n\npublic sealed class MyFactAttribute : FactAttribute\n{\n}\n");
        string own = Write(solution, "Own.Tests/OwnTests.cs",
            "using Xunit;\n\nnamespace Own.Tests;\n\npublic class OwnTests\n{\n    [MyFact]\n    public void Via_its_own_attribute() { }\n}\n");
        Write(solution, "Sta.Tests/Sta.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"MSTest.TestAdapter\" Version=\"{TestPackages.MSTestOnVSTest}\" />\n" +
            $"    <PackageReference Include=\"MSTest.TestFramework\" Version=\"{TestPackages.MSTestOnVSTest}\" />\n  </ItemGroup>\n</Project>\n");
        string sta = Write(solution, "Sta.Tests/StaTests.cs",
            "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Sta.Tests;\n\n[TestClass]\npublic class StaTests\n{\n    [STATestMethod]\n    public void On_its_own_thread() { }\n}\n");
        Write(solution, "Tests.slnx", "<Solution>\n  <Project Path=\"Own.Tests/Own.Tests.csproj\" />\n  <Project Path=\"Sta.Tests/Sta.Tests.csproj\" />\n</Solution>\n");
        return (own, sta);
    }

    /// <summary>A test marked by a subclass of xUnit's Fact the project declares in another file, and an MSTest test marked
    /// [STATestMethod], each have a run icon from their code before any build, and after a run the icon takes its result.</summary>
    private void Tests_of_an_attribute_the_project_derives_and_of_sta_test_method_have_run_icons_before_and_after_a_run(string solution, string own, string sta)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Assert.Equal(TestMarkKind.NotRun, MarkAt(own, "    public void Via_its_own_attribute() { }"));
        Assert.Equal(TestMarkKind.NotRun, MarkAt(sta, "    public void On_its_own_thread() { }"));
        Assert.False(window.IsBuilding, "Showing the run icons started a build");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run of every test", TimeSpan.FromSeconds(180));
        Assert.True(MarkAt(sta, "    public void On_its_own_thread() { }") is TestMarkKind.Passed or TestMarkKind.Failed,
            $"The [STATestMethod] test's run icon took no result of the run, which said '{window.BottomPanel.Tests.Status}'");
        Assert.Equal(TestMarkKind.Passed, MarkAt(own, "    public void Via_its_own_attribute() { }"));
        window.Close();

        // The kind of the run icon beside a line of a file, once it has one.
        TestMarkKind MarkAt(string path, string line)
        {
            window.OpenFile(path);
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
            int at = Array.IndexOf(document.Text.Snapshot.ToString().Split('\n'), line);
            Ui.WaitFor(() => document.TestMarks.Any(m => m.Line == at),
                () => $"the run icon beside '{line.Trim()}' in {Path.GetFileName(path)}; it has icons on lines [{string.Join(", ", document.TestMarks.Select(m => m.Line))}]");
            return document.TestMarks.First(m => m.Line == at).Kind;
        }
    }

    private static void WriteNamedCases(string solution)
    {
        Write(solution, "Named.NUnit/Named.NUnit.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnit}\" />\n" +
            $"    <PackageReference Include=\"NUnit3TestAdapter\" Version=\"{TestPackages.NUnitAdapter}\" />\n  </ItemGroup>\n</Project>\n");
        Write(solution, "Named.NUnit/NamedCases.cs",
            "using NUnit.Framework;\n\nnamespace Named.NUnit;\n\npublic class NamedCases\n{\n    [TestCase(1, 1, 2, TestName = \"OnePlusOne\")]\n" +
            "    [TestCase(2, 2, 5, TestName = \"TwoPlusTwoIsFive\")]\n    public void Sums(int a, int b, int sum) => Assert.That(a + b, Is.EqualTo(sum));\n}\n");
        Write(solution, "Named.MSTest/Named.MSTest.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"MSTest.TestAdapter\" Version=\"{TestPackages.MSTestOnVSTest}\" />\n" +
            $"    <PackageReference Include=\"MSTest.TestFramework\" Version=\"{TestPackages.MSTestOnVSTest}\" />\n  </ItemGroup>\n</Project>\n");
        Write(solution, "Named.MSTest/NamedRows.cs",
            "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Named.MSTest;\n\n[TestClass]\npublic class NamedRows\n{\n    [TestMethod]\n" +
            "    [DataRow(1, 1, 2, DisplayName = \"small\")]\n    [DataRow(2, 2, 5, DisplayName = \"wrong\")]\n    [DataRow(3, 3, 6)]\n" +
            "    public void Sums(int a, int b, int sum) => Assert.AreEqual(sum, a + b);\n}\n\n" +
            // With no [TestClass], which its runner passes over.
            "public class Unmarked\n{\n    [TestMethod]\n    public void Goes_unfound() { }\n\n    [TestMethod]\n    public void Goes_unfound_too() { }\n}\n");
        Write(solution, "Named.slnx", "<Solution>\n  <Project Path=\"Named.NUnit/Named.NUnit.csproj\" />\n  <Project Path=\"Named.MSTest/Named.MSTest.csproj\" />\n</Solution>\n");
    }

    /// <summary>NUnit's cases named by TestName and MSTest's data rows named by DisplayName are rows of their methods, by
    /// the names given: each runs, a failing one's failure is told, and the tally and the outcome filters count each.</summary>
    private void Nunit_cases_named_by_test_name_and_mstest_rows_named_by_display_name_are_rows_of_their_methods_that_run_and_count(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Tree(window);
        Ui.WaitFor(() => window.Tests.Tree.Methods.Count(m => m.Name == "Sums") == 2, "both Sums from their code");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run of every test", TimeSpan.FromSeconds(180));
        TestNode cases = window.Tests.Tree.Methods.Single(m => m.FullName == "Named.NUnit.NamedCases.Sums");
        TestNode rows = window.Tests.Tree.Methods.Single(m => m.FullName == "Named.MSTest.NamedRows.Sums");
        Assert.Equal([("OnePlusOne", TestState.Passed), ("TwoPlusTwoIsFive", TestState.Failed)], cases.Children.Select(r => (r.Name, r.State)));
        Assert.Equal([("Sums (3,3,6)", TestState.Passed), ("small", TestState.Passed), ("wrong", TestState.Failed)],
            rows.Children.Select(r => (r.Name, r.State)).OrderBy(r => r.Name, StringComparer.Ordinal));
        Assert.Contains("TwoPlusTwoIsFive: Failed", cases.Details, StringComparison.Ordinal);
        Assert.Contains("wrong: Failed", rows.Details, StringComparison.Ordinal);
        Assert.StartsWith("Tests passed: 3, failed: 2 of 5", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        Assert.Equal(["7", "3", "2"], new[] { "All Tests", "Passed Tests", "Failed Tests" }.Select(f => Count(window, f)));
        Assert.True(window.Tests.Tree.Methods.Count == 4, $"The tree shows methods besides the two Sums and the two of no test class: [{string.Join(", ", window.Tests.Tree.Methods.Select(m => m.FullName))}]");
        // Tests the code declares and the runner passed over are said, where the run asked for them alone.
        string missed = TestingWords.RunnerMissed(tests: 2, project: "Named.MSTest").English;
        Assert.Contains(missed, window.Tests.Summary.English, StringComparison.Ordinal);
        Ui.Await(window.Tests.RunMatchingAsync(solution, m => m.FullName!.StartsWith("Named.NUnit.", StringComparison.Ordinal), _ => TestingWords.NoneOfTheseFound), "the run of NUnit's tests alone", TimeSpan.FromMinutes(3));
        Assert.DoesNotContain(missed, window.Tests.Summary.English, StringComparison.Ordinal);
        Words? none = Ui.Await(window.Tests.RunMatchingAsync(solution, m => m.FullName!.Contains(".Unmarked.", StringComparison.Ordinal), why => TestingWords.NoneOfTheseFoundWhy(why!)), "the run of what no runner finds", TimeSpan.FromMinutes(3));
        Assert.Contains(missed, none?.English, StringComparison.Ordinal);

        // A test written while the tests run isn't in what was built, so no runner is said to have missed it (#4040).
        window.OpenFile(Path.Combine(solution, "Named.NUnit", "NamedCases.cs"));
        Ui.Settle();
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.PumpUntil(() => window.Tests.Tree.Methods.Any(m => m.State == TestState.Running), "the tests to run", TimeSpan.FromMinutes(3));
        CodeEditor editor = window.EditorArea.CodeEditor;
        string written = editor.Document.Snapshot.ToString();
        editor.Document.Edit([new TextEdit(written.LastIndexOf('}'), 0, "    [Test]\n    public void Written_since() { }\n")], editor.Selections, editor.Selections);
        Ui.PumpUntil(() => window.Tests.Tree.Methods.Any(m => m.Name == "Written_since"), "the test written to be listed");
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run of every test", TimeSpan.FromMinutes(3));
        Assert.Contains(missed, window.Tests.Summary.English, StringComparison.Ordinal);
        Assert.DoesNotContain(TestingWords.RunnerMissed(tests: 1, project: "Named.NUnit").English, window.Tests.Summary.English, StringComparison.Ordinal);
        window.Close();
    }

    private static (string File, string Platform) WriteMappedPlatform(string solution, string kind)
    {
        string platform = System.Runtime.InteropServices.RuntimeInformation.OSArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "ARM64" : "x64";
        Write(solution, "Mapped.Tests/Mapped.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnit}\" />\n" +
            $"    <PackageReference Include=\"NUnit3TestAdapter\" Version=\"{TestPackages.NUnitAdapter}\" />\n  </ItemGroup>\n</Project>\n");
        string file = Write(solution, "Mapped.Tests/ExampleTests.cs",
            "using NUnit.Framework;\n\nnamespace Mapped.Tests;\n\npublic class ExampleTests\n{\n    [Test]\n    public void Should_Do_Something()\n    {\n        Assert.That(2 + 2, Is.EqualTo(4));\n    }\n}\n");
        string id = "{6F1C2B9E-2D4A-4C1B-9E1D-2B6A6E2C1A11}";
        Write(solution, $"Mapped.{kind}", kind == "slnx"
            ? $"<Solution>\n  <Configurations>\n    <Platform Name=\"{platform}\" />\n  </Configurations>\n  <Project Path=\"Mapped.Tests/Mapped.Tests.csproj\">\n" +
              $"    <Platform Solution=\"*|{platform}\" Project=\"{platform}\" />\n  </Project>\n</Solution>\n"
            : "Microsoft Visual Studio Solution File, Format Version 12.00\n# Visual Studio Version 17\n" +
              $"Project(\"{{9A19103F-16F7-4668-BE54-9A1E7A4F7556}}\") = \"Mapped.Tests\", \"Mapped.Tests\\Mapped.Tests.csproj\", \"{id}\"\nEndProject\nGlobal\n" +
              $"\tGlobalSection(SolutionConfigurationPlatforms) = preSolution\n\t\tDebug|{platform} = Debug|{platform}\n\t\tRelease|{platform} = Release|{platform}\n\tEndGlobalSection\n" +
              $"\tGlobalSection(ProjectConfigurationPlatforms) = postSolution\n\t\t{id}.Debug|{platform}.ActiveCfg = Debug|{platform}\n\t\t{id}.Debug|{platform}.Build.0 = Debug|{platform}\n" +
              $"\t\t{id}.Release|{platform}.ActiveCfg = Release|{platform}\n\t\t{id}.Release|{platform}.Build.0 = Release|{platform}\n\tEndGlobalSection\nEndGlobal\n");
        return (file, platform);
    }

    /// <summary>A test project its solution maps to a platform (this machine's own: x64, or ARM64 on Arm), as a .slnx or a
    /// .sln writes it, has its tests found where the solution's build put them, bin/&lt;platform&gt;/…, and runs them from
    /// the caret.</summary>
    private void A_test_project_its_solution_maps_to_a_platform_is_found_where_the_solutions_build_put_it_and_runs_from_the_caret(string solution, string file, string platform)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        window.OpenFile(file);
        Ui.Settle();
        Tree(window);
        Ui.WaitFor(() => Method(window, "Should_Do_Something") is not null, "the test from its code");

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public void Should_");
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy, () => $"the run of the test at the caret: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        string built = Path.Combine(solution, "Mapped.Tests", "bin", platform, "Debug", TestProjects.Framework, "Mapped.Tests.dll");
        Assert.True(File.Exists(built), $"The solution's build did not put the tests in {built}, so this test proves nothing of where they are looked for");
        Assert.True(Method(window, "Should_Do_Something")?.State == TestState.Passed,
            $"The test its solution builds for {platform} did not run from the caret: the Unit Tests window said '{window.BottomPanel.Tests.Status}'");
        Assert.StartsWith("Tests passed: 1, failed: 0 of 1", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A test run at the caret in a folder of two solutions, each a library and its tests, builds that test's project
    /// and the library it references alone, the other solution's left unbuilt; Run All then builds both test projects and
    /// runs both solutions' tests.</summary>
    private void A_test_run_at_the_caret_in_a_folder_of_two_solutions_builds_its_project_and_what_it_references_alone(string folder)
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Path.Combine(folder, "One", "Lib.Tests", "DoublerTests.cs"));
        Ui.Settle();
        Tree(window);
        Ui.WaitFor(() => Method(window, "Doubles_two") is not null && Method(window, "Halves_two") is not null, "both solutions' tests from their code");

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public void Doubles_");
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy, () => $"the run of the test at the caret: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        Assert.True(Method(window, "Doubles_two")?.State == TestState.Passed, $"The test at the caret did not run: the Unit Tests window said '{window.BottomPanel.Tests.Status}'");
        BuiltOneAlone(folder, "The run of a test at the caret");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, () => $"the run of every test: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        Assert.StartsWith("Tests passed: 2, failed: 0 of 2", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        window.Close();
    }

    private static (string Helpers, string Real) WriteUnsearchable(string solution)
    {
        Write(solution, "Helpers.Testing/Helpers.Testing.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <IsTestProject>true</IsTestProject>\n  </PropertyGroup>\n" +
            $"  <ItemGroup>\n    <PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnit}\" />\n  </ItemGroup>\n</Project>\n");
        string helpers = Write(solution, "Helpers.Testing/Checks.cs",
            "using NUnit.Framework;\n\nnamespace Helpers.Testing;\n\npublic static class Checks\n{\n    public static void Four(int value) => Assert.That(value, Is.EqualTo(4));\n}\n\n" +
            "public class CheckTests\n{\n    [Test]\n    public void Checks_four() => Checks.Four(4);\n}\n");
        Write(solution, "Real.Tests/Real.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnit}\" />\n" +
            $"    <PackageReference Include=\"NUnit3TestAdapter\" Version=\"{TestPackages.NUnitAdapter}\" />\n" +
            "    <ProjectReference Include=\"../Helpers.Testing/Helpers.Testing.csproj\" />\n  </ItemGroup>\n</Project>\n");
        string file = Write(solution, "Real.Tests/ExampleTests.cs",
            "using NUnit.Framework;\n\nnamespace Real.Tests;\n\npublic class ExampleTests\n{\n    [Test]\n    public void Should_Do_Something() => Helpers.Testing.Checks.Four(2 + 2);\n}\n");
        Write(solution, "Shared.slnx", "<Solution>\n  <Project Path=\"Helpers.Testing/Helpers.Testing.csproj\" />\n  <Project Path=\"Real.Tests/Real.Tests.csproj\" />\n</Solution>\n");
        return (helpers, file);
    }

    /// <summary>A library of shared test helpers its project marks as a test project, with no test SDK for VSTest to start a
    /// test host from, found before a test project referencing it, hides none of that project's tests: its test runs from
    /// the caret. The library's own test run from the caret, and Run All's tally, say which assembly's tests could not be
    /// found and what VSTest said of it.</summary>
    private void An_assembly_vstest_cannot_look_through_hides_no_other_projects_tests_and_a_run_of_its_own_says_why(string solution, string helpers, string file)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        window.OpenFile(file);
        Ui.Settle();
        Tree(window);
        Ui.WaitFor(() => Method(window, "Should_Do_Something") is not null && Method(window, "Checks_four") is not null, "both tests from their code");

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public void Should_");
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy, () => $"the run of the test at the caret: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        Assert.True(Method(window, "Should_Do_Something")?.State == TestState.Passed,
            $"The test project's test did not run from the caret beside a library VSTest cannot look through: the Unit Tests window said '{window.BottomPanel.Tests.Status}'");

        window.OpenFile(helpers);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public void Checks_");
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && window.BottomPanel.Tests.Status.StartsWith("No test of Checks_four", StringComparison.Ordinal),
            () => $"the run of the library's test at the caret to find none: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        string said = window.BottomPanel.Tests.Status;
        Assert.True(said.StartsWith("No test of Checks_four was found: the tests in Helpers.Testing.dll (net10.0) could not be found: ", StringComparison.Ordinal)
            && said.Contains("Microsoft.NET.Test.Sdk", StringComparison.Ordinal),
            $"A run of a test in an assembly VSTest could not look through did not say which and why, so nothing tells the person to give it a test SDK: '{said}'");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && window.BottomPanel.Tests.Status.StartsWith("Tests passed", StringComparison.Ordinal),
            () => $"the run of every test: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        said = window.BottomPanel.Tests.Status;
        Assert.True(said.StartsWith("Tests passed: 1, failed: 0 of 1", StringComparison.Ordinal)
            && said.Contains("; the tests in Helpers.Testing.dll (net10.0) could not be found: ", StringComparison.Ordinal),
            $"Run All's tally did not say which assembly's tests could not be found, so its tests' absence goes unseen: '{said}'");
        window.Close();
    }

    /// <summary>A test renamed on disk while its run is under way has its failure counted in the run's tally, though its
    /// row left the tree with its old name; and a test file deleted after a run takes the tests a runner found in it out of
    /// the Unit Tests window.</summary>
    private void A_test_renamed_as_it_runs_is_counted_in_the_tally_and_a_deleted_files_tests_leave_the_window()
    {
        string started = Path.Combine(Folder, "started.txt");
        string go = Path.Combine(Folder, "go.txt");
        string renamed = Write("RenamedTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class RenamedTests\n{\n    [Fact]\n    public void Before_its_rename()\n    {\n" +
            $"        File.WriteAllText(@\"{started}\", Environment.ProcessId.ToString());\n" +
            $"        for (int i = 0; i < 1200 && !File.Exists(@\"{go}\"); i++)\n        {{\n            Thread.Sleep(100);\n        }}\n" +
            "        Assert.Fail(\"failed after its rename\");\n    }\n}\n");
        string doomed = Write("DoomedTests.cs", "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class DoomedTests\n{\n    [Fact]\n    public void Deleted_soon() { }\n}\n");
        MainWindow window = Open();
        Tree(window);
        Ui.WaitFor(() => Method(window, "Before_its_rename") is not null, "the test from its code");
        Task<Words?> run = window.Tests.RunAsync(window.Folder!, [Method(window, "Before_its_rename")!]);
        Processes.WrittenId(started, "the test host running the test to be renamed");
        File.WriteAllText(renamed, File.ReadAllText(renamed).Replace("Before_its_rename", "After_its_rename", StringComparison.Ordinal));
        // The run holds the window busy until the test ends, which waits for the rename to be seen.
        Ui.PumpUntil(() => Method(window, "After_its_rename") is not null && Method(window, "Before_its_rename") is null, "the renamed test in the tree by its new name");
        File.WriteAllText(go, "go");
        Ui.Launched(window, run, "the run of the renamed test", TimeSpan.FromSeconds(120));
        Assert.True(window.Tests.Summary.English.StartsWith("Tests passed: 0, failed: 1 of 1", StringComparison.Ordinal),
            $"The run of a test renamed as it ran did not count its failure: '{window.Tests.Summary.English}'");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Deleted_soon")?.State == TestState.Passed, "the run of every test", TimeSpan.FromSeconds(120));
        File.Delete(doomed);
        Ui.WaitFor(() => Method(window, "Deleted_soon") is null && !Shown(window).Any(r => r.Contains("DoomedTests", StringComparison.Ordinal)),
            () => $"the deleted file's test to leave the Unit Tests window, which shows [{string.Join(", ", Shown(window))}]");
        window.Close();
    }

    private static void WriteSettled(string solution)
    {
        Write(solution, "Settled.Tests/Settled.Tests.csproj", TestProject(TestProjects.Framework)
            .Replace("</PropertyGroup>", "    <RunSettingsFilePath>$(MSBuildProjectDirectory)/settled.runsettings</RunSettingsFilePath>\n  </PropertyGroup>", StringComparison.Ordinal));
        Write(solution, "Settled.Tests/settled.runsettings",
            "<RunSettings>\n  <RunConfiguration>\n    <EnvironmentVariables>\n      <SETTLED_BY>the run settings</SETTLED_BY>\n    </EnvironmentVariables>\n  </RunConfiguration>\n</RunSettings>\n");
        Write(solution, "Settled.Tests/Properties/launchSettings.json",
            "{ \"profiles\": { \"Settled\": { \"commandName\": \"Project\", \"environmentVariables\": { \"PROFILED_BY\": \"the profile\" } } } }");
        Write(solution, "Settled.Tests/SettledTests.cs",
            "using Xunit;\n\nnamespace Settled.Tests;\n\npublic class SettledTests\n{\n    [Fact]\n    public void Reads_both() =>\n" +
            "        Assert.Equal(\"the run settings, the profile\", $\"{Environment.GetEnvironmentVariable(\"SETTLED_BY\")}, {Environment.GetEnvironmentVariable(\"PROFILED_BY\")}\");\n}\n");
    }

    /// <summary>A project's run settings file (RunSettingsFilePath) is the run's, as `dotnet test` takes it: a variable it
    /// sets reaches the test, beside its launch profile's.</summary>
    private void A_projects_run_settings_file_gives_its_variables_to_its_tests_beside_its_launch_profiles(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Reads_both")?.State is TestState.Passed or TestState.Failed, "the run of the test", TimeSpan.FromSeconds(180));
        TestNode test = Method(window, "Reads_both")!;
        Assert.True(test.State == TestState.Passed, $"The test ran without its project's run settings' variable beside its profile's:\n{test.Details}");
        window.Close();
    }

    /// <summary>A run broken off by its test host's crash, a test calling Environment.Exit(3), says why in its tally, which
    /// an agent's test_run answers with, in the Unit Tests window and on the status bar: the crash as VSTest tells it, and
    /// the test running then.</summary>
    private void A_run_whose_test_host_crashes_says_the_crash_and_the_test_running_then(MainWindow window)
    {
        Ui.WaitFor(() => Method(window, "Exits") is not null, "the exiting test in the Unit Tests window");
        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [Method(window, "Exits")!]), "the run of the test that exits", TimeSpan.FromSeconds(120));
        string said = window.Tests.Summary.English;
        Assert.True(said.Contains(", broken off: ", StringComparison.Ordinal) && said.Contains("Test host process crashed", StringComparison.Ordinal)
            && said.EndsWith("while Sums.Tests.ExitingTests.Exits ran", StringComparison.Ordinal),
            $"A run whose test host crashed as Sums.Tests.ExitingTests.Exits ran did not say so: '{said}'");
        Assert.Equal(said, window.BottomPanel.Tests.Status);
        Assert.Equal(said, window.Status);
        TestNode exits = Method(window, "Exits")!;
        Assert.True(exits.State == TestState.NotRun && exits.Details.StartsWith("Not run\nThe run broke off before this test gave a result: ", StringComparison.Ordinal)
            && exits.Details.Contains("Test host process crashed", StringComparison.Ordinal),
            $"The test running as its host crashed did not say why it gave no result ({exits.State}):\n{exits.Details}");
    }

    /// <summary>A run broken off by its test host's crash, no test having failed, is labelled Tests Broken Off in Local
    /// History, never Tests Passed; and Run Until Failure of its test stops after that run, saying it broke off.</summary>
    private void A_run_whose_test_host_crashes_is_no_pass_in_local_history_and_ends_run_until_failure(MainWindow window, ListBox tree)
    {
        Assert.Contains(", broken off: ", window.Tests.Summary.English, StringComparison.Ordinal);
        Ui.WaitFor(() => Labels().Count > 0, "Local History's label of the run");
        Assert.True(Labels() is ["Tests Broken Off"], $"Local History labelled a run its test host's crash broke off [{string.Join(", ", Labels())}]");

        if (window.Tests.Tree.Rows.First(r => r.Name == "ExitingTests") is { IsExpanded: false } exiting)
        {
            window.Tests.Tree.Toggle(exiting);
        }
        tree.SelectedItem = Method(window, "Exits");
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTestsUntilFailure));
        Ui.WaitFor(() => window.Status?.StartsWith("Run 1 broke off: ", StringComparison.Ordinal) == true || window.Tests.Runs > 1,
            () => $"Run Until Failure to stop after its run broken off; it says '{window.Status}'", TimeSpan.FromSeconds(120));
        Assert.True(window.Tests.Runs == 1, $"Run Until Failure went on to run {window.Tests.Runs} after its first run broke off");
        Ui.WaitFor(() => !window.Tests.IsBusy, "Run Until Failure to end");
        Assert.Contains("while Sums.Tests.ExitingTests.Exits ran", window.Status ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("Tests Passed", Labels());

        List<string> Labels() => [.. window.LocalHistory!.Snapshot().Events
            .Where(e => e is { Kind: Passenger.App.History.HistoryKind.Label, System: true }).Select(e => e.Name ?? string.Empty)];
    }

    /// <summary>A theory's passing data row run alone leaves its method failed by the row that failed before, whose result
    /// the method keeps; and Rerun Failed then runs that row. The run that failed chooses its failed test, its details shown;
    /// details with nothing to show say why: no test chosen, or one that has not run yet.</summary>
    private void A_passing_data_row_run_alone_leaves_its_method_failed_by_another_row_and_rerun_failed_runs_that_row()
    {
        Write("EvenTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class EvenTests\n{\n    [Theory]\n    [InlineData(1)]\n    [InlineData(2)]\n" +
            "    public void Even(int value) => Assert.Equal(0, value % 2);\n}\n");
        MainWindow window = Open();
        ListBox tree = Tree(window);
        Ui.WaitFor(() => Method(window, "Even") is not null, "the theory in the Unit Tests window");
        string Said() => string.Join(" | ", window.BottomPanel.Tests.GetVisualDescendants().OfType<Passenger.App.ToolWindows.EmptyState>().Where(e => e.IsEffectivelyVisible).Select(e => e.Text));
        Ui.Landed(() => Said() == Passenger.App.ToolWindows.ToolWindowWords.ChooseTestToSee.Shown, $"the details saying a test is to be chosen, where they say [{Said()}]");
        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [Method(window, "Even")!]), "the run of the theory", TimeSpan.FromSeconds(120));
        Assert.Equal([("Even(value: 1)", TestState.Failed), ("Even(value: 2)", TestState.Passed)], Method(window, "Even")!.Children.Select(r => (r.Name, r.State)));
        Ui.Settle();
        Assert.True(tree.SelectedItem == Method(window, "Even") && Text(Details(window)).Contains("Even(value: 1): Failed", StringComparison.Ordinal) && Said().Length == 0,
            $"The run that failed left {(tree.SelectedItem as TestNode)?.Name ?? "nothing"} chosen, its details saying [{Said()}]:\n{Text(Details(window))}\nnot its failed test's");
        TestOutcome odd = Row("Even(value: 1)").Results.Single();
        TestOutcome even = Row("Even(value: 2)").Results.Single();

        window.Tests.Tree.Reveal(Row("Even(value: 2)"));
        tree.SelectedItem = Row("Even(value: 2)");
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Row("Even(value: 2)").Results.SingleOrDefault() is { } fresh && fresh != even,
            () => $"the run of the passing row alone: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(120));
        Assert.StartsWith("Tests passed: 1, failed: 0 of 1", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        TestNode method = Method(window, "Even")!;
        Assert.True(method.State == TestState.Failed, $"Running its passing row alone left the theory {method.State}, though its other row failed:\n{method.Details}");
        Assert.Same(odd, Row("Even(value: 1)").Results.Single());
        Assert.Contains("Even(value: 1): Failed", method.Details, StringComparison.Ordinal);

        Assert.True(window.Perform(AppActions.RerunFailedTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Row("Even(value: 1)").Results.SingleOrDefault() is { } fresh && fresh != odd,
            () => $"Rerun Failed to run the row that failed: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(120));
        Assert.Equal(TestState.Failed, Method(window, "Even")!.State);

        TestNode never = Method(window, "Two_and_two_make_four")!;
        window.Tests.Tree.Reveal(never);
        tree.SelectedItem = never;
        Ui.Settle();
        Assert.True(Said() == Passenger.App.ToolWindows.ToolWindowWords.TestNotRunYet(never.Said).Shown,
            $"A test that has not run, chosen, has its details say [{Said()}]:\n{Text(Details(window))}");
        window.Close();

        TestNode Row(string name) => Method(window, "Even")!.Children.Single(r => r.Name == name);
    }

    private static string WriteParsers(string solution)
    {
        Write(solution, "Parser.Tests/Parser.Tests.csproj", TestProject(TestProjects.Framework));
        string file = Write(solution, "Parser.Tests/ParserTests.cs",
            "using Xunit;\n\nnamespace Tests;\n\npublic class ParserTests\n{\n    [Fact]\n    public void Parses() { }\n}\n");
        Write(solution, "Parser.Tests.Copy/Parser.Tests.Copy.csproj", TestProject(TestProjects.Framework));
        Write(solution, "Parser.Tests.Copy/ParserTests.cs",
            "using Xunit;\n\nnamespace Tests;\n\npublic class ParserTests\n{\n    [Fact]\n    public void Parses() => Assert.Fail(\"the copy's Parses ran\");\n}\n");
        Write(solution, "Parsers.slnx", "<Solution>\n  <Project Path=\"Parser.Tests/Parser.Tests.csproj\" />\n  <Project Path=\"Parser.Tests.Copy/Parser.Tests.Copy.csproj\" />\n</Solution>\n");
        return file;
    }

    /// <summary>A test run from its run icon in one project's file runs in that project alone where another project declares
    /// a test of the same name, and the icon takes that project's result alone.</summary>
    private void A_test_run_from_its_run_icon_runs_in_its_files_project_alone_where_another_declares_the_same_name(string solution, string file)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Tree(window);
        Ui.WaitFor(() => window.Tests.Tree.Methods.Count(m => m.Name == "Parses") == 2, "both projects' Parses from their code");

        const string Line = "    public void Parses() { }";
        string runParses = TestingWords.RunNamed("Parses").Shown;
        Assert.Contains(runParses, TestMarkMenu(window, file, Line).Select(i => i.Header as string));
        Ui.Choose(window.TestMarkMenu, runParses);
        Ui.WaitFor(() => !window.Tests.IsBusy, () => $"the run from the run icon: {window.BottomPanel.Tests.Status}", TimeSpan.FromSeconds(180));
        Assert.True(Of("Parser.Tests.Copy").State == TestState.NotRun,
            $"Run 'Parses' from Parser.Tests' file ran the copy's test of the same name too, saying '{window.BottomPanel.Tests.Status}'");
        Assert.Equal(TestState.Passed, Of("Parser.Tests").State);
        Assert.StartsWith("Tests passed: 1, failed: 0 of 1", window.BottomPanel.Tests.Status, StringComparison.Ordinal);
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        int at = Array.IndexOf(document.Text.Snapshot.ToString().Split('\n'), Line);
        Ui.WaitFor(() => document.TestMarks.Contains(new TestMark(at, TestMarkKind.Passed)),
            () => $"the run icon to take Parser.Tests' result alone; the file's icons are [{string.Join(", ", document.TestMarks)}]");
        window.Close();

        TestNode Of(string project) => window.Tests.Tree.Methods.Single(m => m.Name == "Parses" && Path.GetFileNameWithoutExtension(m.ProjectPath) == project);
    }

    private void Typing_in_one_file_among_many_open_reads_and_marks_that_files_tests_and_no_others()
    {
        string solution = NewFolder();
        List<string> paths = [];
        for (int i = 0; i < 12; i++)
        {
            StringBuilder file = new("using Xunit;\n\nnamespace Many.Tests;\n\n");
            file.Append(System.Globalization.CultureInfo.InvariantCulture, $"public class File{i}Tests\n{{\n");
            for (int test = 0; test < 3; test++)
            {
                file.Append(System.Globalization.CultureInfo.InvariantCulture, $"    [Fact]\n    public void Case_{test}() {{ }}\n\n");
            }
            paths.Add(Write(solution, $"File{i}Tests.cs", file.Append("}\n").ToString()));
        }
        MainWindow window = Ui.OpenFolder(solution, autosaves: false, languageServer: false);
        foreach (string path in paths)
        {
            window.OpenFile(path);
        }
        Ui.Settle();
        List<Passenger.App.Workspace.OpenDocument> open = [.. window.EditorArea.Documents];
        Assert.Equal(12, open.Count);
        Ui.WaitFor(() => open.All(d => d.TestMarks.Count == 4), "every file's run icons");
        Passenger.App.Workspace.OpenDocument typed = window.EditorArea.Active!;
        List<Passenger.App.Workspace.OpenDocument> others = [.. open.Where(d => d != typed)];
        Dictionary<Passenger.App.Workspace.OpenDocument, int> marked = others.ToDictionary(d => d, _ => 0);
        foreach (Passenger.App.Workspace.OpenDocument other in others)
        {
            other.PropertyChanged += (_, e) => marked[other] += e.PropertyName == nameof(other.TestMarks) ? 1 : 0;
        }
        Dictionary<Passenger.App.Workspace.OpenDocument, int> reads = others.ToDictionary(d => d, window.TestGutter.Reads);

        // A test typed into the file shown, a key at a time with pauses, then left long enough for anything waiting on one.
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.ToString().LastIndexOf('}'));
        editor.Focus();
        foreach (string key in new[] { "[", "Fact", "]", "\n", "public void Added(", ") ", "{", " }", "\n" })
        {
            window.KeyTextInput(key);
            Ui.Hold(TimeSpan.FromMilliseconds(40), "a pause between keys, as a person types");
        }
        Ui.WaitFor(() => typed.TestMarks.Count == 5, "the new test's run icon");
        Ui.Hold(TimeSpan.FromMilliseconds(400), "long enough for anything waiting on a pause in typing to run");
        Ui.Settle();
        Assert.Contains(new TestMark(editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf("Added", StringComparison.Ordinal)), TestMarkKind.NotRun), typed.TestMarks);
        Assert.True(others.All(d => marked[d] == 0), $"Typing in {typed.Name} gave other files their run icons again: {string.Join(", ", others.Where(d => marked[d] > 0).Select(d => $"{d.Name} {marked[d]} times"))}");
        Assert.True(others.All(d => window.TestGutter.Reads(d) == reads[d]), $"Typing in {typed.Name} read other files' tests again: {string.Join(", ", others.Where(d => window.TestGutter.Reads(d) != reads[d]).Select(d => d.Name))}");
        Assert.True(window.TestGutter.Reads(typed) > 0, "The file typed in was never read for its tests");
        window.Close();
    }

    private static void WriteSolutionFolderSuite(string solution)
    {
        Write(solution, "tests/Fast.Tests/Fast.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "tests/Fast.Tests/FastTests.cs", "using Xunit;\n\nnamespace Fast.Tests;\n\npublic class FastTests\n{\n    [Fact]\n    public void Quick() { }\n}\n");
        Write(solution, "slow/Slow.Tests/Slow.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "slow/Slow.Tests/SlowTests.cs", "using Xunit;\n\nnamespace Slow.Tests;\n\npublic class SlowTests\n{\n    [Fact]\n    public void Patient() { }\n}\n");
        Write(solution, "Suite.slnx", "<Solution>\n  <Folder Name=\"/tests/\">\n    <Project Path=\"tests/Fast.Tests/Fast.Tests.csproj\" />\n  </Folder>\n  <Project Path=\"slow/Slow.Tests/Slow.Tests.csproj\" />\n</Solution>\n");
    }

    private void Run_unit_tests_on_a_solution_folder_chosen_in_the_explorer_runs_the_tests_of_its_projects_alone(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);

        Passenger.App.Explorer.ExplorerNode folder = window.ExplorerView.Tree.Rows.First(r => r.Kind == Passenger.App.Explorer.NodeKind.SolutionFolder && r.Name == "tests");
        Ui.ClickRow(window, folder);
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Quick")?.State == TestState.Passed, "the solution folder's tests to run", TimeSpan.FromSeconds(180));
        Assert.True(Method(window, "Patient")?.State == TestState.NotRun, "Run Unit Tests on the tests folder ran the tests of a project outside it too");
        window.Close();
    }

    private static (string Project, string Tests) WriteFixie(string folder)
    {
        string project = Write(folder, "Shop.Tests/Shop.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n" +
            $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"Fixie\" Version=\"{TestPackages.Fixie}\" />\n" +
            $"    <PackageReference Include=\"Fixie.TestAdapter\" Version=\"{TestPackages.Fixie}\" />\n  </ItemGroup>\n</Project>\n");
        string tests = Write(folder, "Shop.Tests/CalculatorTests.cs",
            "namespace Shop.Tests;\n\npublic class CalculatorTests\n{\n    public void ShouldAdd()\n    {\n        if (1 + 1 != 2)\n        {\n            throw new InvalidOperationException();\n        }\n    }\n}\n");
        return (project, tests);
    }

    /// <summary>A Fixie test project, whose framework finds its tests by convention and whose code names none: not built, the
    /// Unit Tests window says why none is listed and offers Run All Tests; built, its tests are listed as its runner finds
    /// them with none run, a test added listed after the next build, and again as the folder opens, kept with the build they
    /// came from so its runner is not asked again, for an agent too (#3190).</summary>
    private void A_test_project_whose_framework_finds_its_tests_by_convention_says_why_none_is_listed_until_built_then_lists_them_as_its_runner_finds_them_for_an_agent_too(string folder, string tests)
    {
        string state = NewFolder();
        MainWindow window = Keeping(state, folder);
        Ui.WaitFor(() => !window.Tests.IsLooking && window.Tests.ListedOnceRun() is { } why && window.Tests.Tree.EmptyText.English == why.English,
            () => $"the Unit Tests window over the project not built to say why it lists no test, not \"{window.Tests.Tree.EmptyText.English}\"");
        window.ShowToolWindow(ToolWindowIds.Tests);
        Ui.Settle();
        // The link names the action with its keys after its title.
        Assert.True(window.BottomPanel.Tests.Offered?.StartsWith(window.Actions[AppActions.RunAllTests]!.Title.Shown, StringComparison.Ordinal) == true,
            $"The Unit Tests window over a project whose tests only its runner finds offers {window.BottomPanel.Tests.Offered ?? "nothing"}, not Run All Tests, which lists them");

        Built(window);
        Ui.WaitFor(() => Method(window, "ShouldAdd") is not null, () => $"ShouldAdd listed once its project was built: {string.Join(", ", Shown(window))}", TimeSpan.FromSeconds(180));
        Assert.True(Method(window, "ShouldAdd") is { State: TestState.NotRun, FullName: "Shop.Tests.CalculatorTests.ShouldAdd" } && window.Tests.RunMethods.Count == 0,
            $"Fixie's test listed once built is {Method(window, "ShouldAdd")?.FullName} {Method(window, "ShouldAdd")?.State}, after {window.Tests.RunMethods.Count} tests run, where it was found with none run");
        string listed = ((ModelContextProtocol.Protocol.TextContentBlock)Ui.Await(new Passenger.App.Mcp.PassengerTools(window).TestsList(), "an agent's test_list").Content[0]).Text;
        Assert.True(listed.Contains("Shop.Tests.CalculatorTests.ShouldAdd", StringComparison.Ordinal), $"An agent's test_list over the built project answered {listed}");

        File.WriteAllText(tests, File.ReadAllText(tests).Replace("    }\n}\n", "    }\n\n    public void ShouldSubtract()\n    {\n    }\n}\n", StringComparison.Ordinal));
        Built(window);
        Ui.WaitFor(() => Method(window, "ShouldSubtract") is not null, () => $"ShouldSubtract listed once added and built: {string.Join(", ", Shown(window))}", TimeSpan.FromSeconds(180));
        Ui.Await(new Passenger.App.Mcp.PassengerTools(window).TestsRun(filter: "ShouldSubtract"), "an agent's test_run of ShouldSubtract by name", TimeSpan.FromSeconds(180));
        Assert.True(Method(window, "ShouldSubtract")?.State == TestState.Passed && Method(window, "ShouldAdd")?.State == TestState.NotRun,
            $"An agent's test_run by name left ShouldSubtract {Method(window, "ShouldSubtract")?.State} and ShouldAdd {Method(window, "ShouldAdd")?.State}");
        window.Close();

        MainWindow again = Keeping(state, folder);
        Ui.WaitFor(() => Method(again, "ShouldAdd") is not null && Method(again, "ShouldSubtract") is not null && !again.Tests.IsLooking,
            () => $"the built project's tests listed as the folder opened again: {string.Join(", ", Shown(again))}", TimeSpan.FromSeconds(180));
        Assert.True(again.Tests.RunnerLooks == 0,
            $"The folder opened again asked the runner {again.Tests.RunnerLooks} times for tests kept with the build they came from, which has not changed");
        // Listed from the session before, they run as any (#4201).
        Ui.Launched(again, again.Tests.RunAsync(again.Folder!, [Method(again, "ShouldAdd")!]), "the run of a test listed as the folder opened", TimeSpan.FromSeconds(180));
        Assert.True(Method(again, "ShouldAdd")?.State == TestState.Passed && Method(again, "ShouldSubtract")?.State != TestState.Running,
            $"A test listed as the folder opened again, run, is {Method(again, "ShouldAdd")?.State}, the run saying {again.Tests.Summary.English}");
        again.Close();

        static void Built(MainWindow window)
        {
            Assert.True(window.Perform(AppActions.Build));
            Ui.WaitFor(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(2));
        }
    }

    private static void WriteTestActionsSolution(string solution)
    {
        Write(solution, "App/App.csproj", TestProjects.Console());
        Write(solution, "App/Program.cs", "namespace App;\n\npublic static class Program\n{\n    public static void Main()\n    {\n    }\n}\n");
        Write(solution, "App.Tests/App.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "App.Tests/SumTests.cs",
            "using Xunit;\n\nnamespace App.Tests;\n\npublic class SumTests\n{\n    [Fact]\n    public void Adds() => Assert.Equal(4, Two() + Two());\n\n    private static int Two() => 2;\n}\n");
        Write(solution, "Both.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"App.Tests/App.Tests.csproj\" />\n</Solution>\n");
    }

    /// <summary>Run Unit Tests is offered only where there is a test: never on a console's Main, on a test method and on a
    /// test class's other members (its class's tests), never on a project without tests, on a test project and on the
    /// solution, whose row runs its tests.</summary>
    private void Test_actions_are_offered_only_where_tests_are_and_the_solution_row_runs_its_tests(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Ui.WaitFor(() => Method(window, "Adds") is not null, "the test from its code in the Unit Tests window");

        window.OpenFile(Path.Combine(solution, "App", "Program.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Ma");
        Assert.True(TestItems(window) is [], $"The editor's menu on Main offers {string.Join(", ", TestItems(window))}, where Main is no test");
        Assert.Equal("No test is at the caret", window.Actions[AppActions.RunTests]!.WhyNot(window.Actions.Context())?.Shown);
        window.OpenFile(Path.Combine(solution, "App.Tests", "SumTests.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Ad");
        Assert.Equal(["Run 'Adds'", "Debug 'Adds'", "Run 'Adds' Until Failure", TestingWords.RunNamedWithCoverage("Adds").Shown], TestItems(window));
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "int Tw");
        Assert.Equal(["Run 'SumTests'", "Debug 'SumTests'", "Run 'SumTests' Until Failure", TestingWords.RunNamedWithCoverage("SumTests").Shown], TestItems(window));

        Passenger.App.Explorer.ExplorerNode Row(Passenger.App.Explorer.NodeKind kind, string name) =>
            window.ExplorerView.Tree.Rows.First(r => r.Kind == kind && r.Name == name);
        string runTests = Titled(window, AppActions.RunTests);
        Assert.DoesNotContain(runTests, RowMenu(window, Row(Passenger.App.Explorer.NodeKind.Project, "App")));
        Assert.Contains(runTests, RowMenu(window, Row(Passenger.App.Explorer.NodeKind.Project, "App.Tests")));
        Ui.ChooseFromRowMenu(window, Row(Passenger.App.Explorer.NodeKind.Solution, "Both"), runTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Adds")?.State == TestState.Passed, "the solution's tests to run", TimeSpan.FromSeconds(180));
        window.Close();

        // A row's menu as its right-click opens it, by its items' titles.
        static List<string> RowMenu(MainWindow window, Passenger.App.Explorer.ExplorerNode row)
        {
            Ui.RightClick(Ui.Row(window.ExplorerView, row));
            Avalonia.Controls.ContextMenu menu = window.ExplorerView.OpenMenu ?? throw new InvalidOperationException($"A right-click on {row.Name} opened no menu");
            List<string> items = [.. menu.Items.OfType<Avalonia.Controls.MenuItem>().Select(i => i.Header as string ?? string.Empty)];
            menu.Close();
            Ui.Settle();
            return items;
        }
    }

    private static void WriteGated(string solution)
    {
        Write(solution, "Gated.Tests/Gated.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "Gated.Tests/GatedTests.cs",
            "using Xunit;\n\nnamespace Gated.Tests;\n\npublic class GatedTests\n{\n#if NET8_0_OR_GREATER\n    [Fact]\n    public void Modern() => Assert.Equal(4, 2 + 2);\n#endif\n\n" +
            "#if !NET8_0_OR_GREATER\n    [Fact]\n    public void Legacy() => Assert.Equal(5, 2 + 2);\n#endif\n}\n");
    }

    /// <summary>A test under a symbol its framework defines (#if NET8_0_OR_GREATER) is one as its project compiles it:
    /// the Unit Tests window lists it from its code, the editor offers it at the caret, and Run Tests runs it there; one
    /// under a symbol the framework lacks is no test.</summary>
    private void A_test_under_its_frameworks_symbols_is_listed_from_its_code_and_runs_at_the_caret_and_one_under_a_symbol_it_lacks_is_none(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Ui.WaitFor(() => Method(window, "Modern") is not null,
            () => $"the test under #if NET8_0_OR_GREATER in the Unit Tests window from its code, which lists [{string.Join(", ", Shown(window))}]");
        Assert.True(Method(window, "Legacy") is null, $"The Unit Tests window lists Legacy, under #if !NET8_0_OR_GREATER, which its {TestProjects.Framework} project never compiles");

        window.OpenFile(Path.Combine(solution, "Gated.Tests", "GatedTests.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "void Mod");
        Assert.Equal(["Run 'Modern'", "Debug 'Modern'", "Run 'Modern' Until Failure", TestingWords.RunNamedWithCoverage("Modern").Shown], TestItems(window));
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Modern")?.State == TestState.Passed, () => $"the test at the caret to run: {window.Status}", TimeSpan.FromSeconds(180));
        window.Close();
    }

    /// <summary>A button in the Unit Tests window's header.</summary>
    private static Button HeaderButton(MainWindow window, string action) =>
        window.BottomPanel.Tests.GetVisualAncestors().OfType<DockPanel>().First(p => p.Classes.Contains(StyleClasses.ToolPane))
            .GetVisualDescendants().OfType<Button>().First(b => b.Name == action);

    private static void A_solution_never_built_shows_its_xunit_nunit_and_mstest_tests_from_their_code_as_it_opens(MainWindow window, string solution, string plain)
    {
        Write(solution, "Library/Library.csproj", TestProjects.Library());
        Write(solution, "Library/Sum.cs", "namespace Library;\n\npublic static class Sum\n{\n    public static int Of(int a, int b) => a + b;\n}\n");
        Write(solution, "Xunit.Tests/Xunit.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "Xunit.Tests/SumTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SumTests\n{\n    [Fact]\n    public void Adds() { }\n\n    [Theory]\n    [InlineData(1)]\n    [InlineData(2)]\n" +
            "    public void Doubles(int value) { }\n\n    public void Helper() { }\n}\n\npublic abstract class BaseTests\n{\n    [Fact]\n    public void Inherited() { }\n}\n");
        Write(solution, "NUnit.Tests/NUnit.Tests.csproj", PackagesProject("NUnit", "NUnit3TestAdapter"));
        Write(solution, "NUnit.Tests/ParserTests.cs",
            "using NUnit.Framework;\n\nnamespace Parsing.Tests;\n\n[TestFixture]\npublic class ParserTests\n{\n    [Test]\n    public void Reads() { }\n\n" +
            "    [TestCase(1)]\n    [TestCase(2)]\n    public void Counts(int lines) { }\n}\n");
        Write(solution, "MSTest.Tests/MSTest.Tests.csproj", PackagesProject("MSTest"));
        Write(solution, "MSTest.Tests/StoreTests.cs",
            "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Store.Tests;\n\n[TestClass]\npublic class StoreTests\n{\n    [TestMethod]\n    public void Keeps() { }\n}\n");
        Write(solution, "Tests.slnx", "<Solution>\n  <Project Path=\"Library/Library.csproj\" />\n  <Project Path=\"Xunit.Tests/Xunit.Tests.csproj\" />\n" +
            "  <Project Path=\"NUnit.Tests/NUnit.Tests.csproj\" />\n  <Project Path=\"MSTest.Tests/MSTest.Tests.csproj\" />\n</Solution>\n");

        // No C# language server, whose restore would ask nuget.org for the floating NUnit and MSTest versions every run.
        SwitchFolder(window, solution);
        Tree(window);
        Ui.WaitFor(() => Method(window, "Keeps") is not null, "the tests read from the code");
        // A theory is one test, and an abstract class's tests show only under the classes deriving from it.
        Assert.Equal(
            [
                "Xunit.Tests", "  Sums.Tests", "    SumTests", "      Adds", "      Doubles",
                "NUnit.Tests", "  Parsing.Tests", "    ParserTests", "      Counts", "      Reads",
                "MSTest.Tests", "  Store.Tests", "    StoreTests", "      Keeps",
            ],
            Shown(window));
        Assert.False(window.IsBuilding, "Showing the tests started a build");
        TestNode doubles = Method(window, "Doubles")!;
        Assert.Empty(doubles.Children);
        Assert.Equal((Path.Combine(solution, "Xunit.Tests", "SumTests.cs"), 13), (doubles.Path, doubles.Line));

        Write(solution, "Xunit.Tests/MoreTests.cs", "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class MoreTests\n{\n    [Fact]\n    public void Written_elsewhere() { }\n}\n");
        File.Delete(Path.Combine(solution, "MSTest.Tests", "StoreTests.cs"));
        Ui.WaitFor(() => Method(window, "Written_elsewhere") is not null && Method(window, "Keeps") is null, "the tree to follow a file written and one deleted by another program");
        Assert.DoesNotContain("MSTest.Tests", Shown(window));
        TreeKeysCheck.Press(window, window.Tests.Tree.Rows, window.Tests.Tree.Rows.First(r => r.Name == "Sums.Tests"), "the Unit Tests window");

        Write(plain, "Library/Library.csproj", TestProjects.Library());
        SwitchFolder(window, plain);
        Assert.Empty(window.Tests.Tree.Rows);
        Assert.Contains("No test projects: none references xUnit, NUnit or MSTest", ShownTexts(window));
        // The details beside the tree say nothing then: no empty editor drawing its caret's line or a bar with nothing to scroll.
        Ui.Settle();
        Assert.True(window.BottomPanel.Tests.HasDetails && !window.BottomPanel.Tests.Details.IsEffectivelyVisible,
            "With no test projects the details pane shows an empty editor beside the tree's words, its caret's line drawn across it and a scroll bar with nothing to scroll");
    }

    private void Run_all_lands_on_the_tests_shown_from_code_with_a_theorys_rows_under_it_and_a_test_it_never_ran_stays()
    {
        // xUnit cannot list a theory's rows of a record before it runs them: they come from the run.
        Write("ShapeTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic sealed record Shape(int Sides);\n\npublic class ShapeTests\n{\n" +
            "    public static IEnumerable<object[]> Shapes => [[new Shape(3)], [new Shape(4)]];\n\n" +
            "    [Theory]\n    [MemberData(nameof(Shapes))]\n    public void Has_sides(Shape shape) => Assert.True(shape.Sides > 2);\n}\n");
        MainWindow window = Open();
        window.Autosaves = false;
        Tree(window);
        TestNode four = Method(window, "Two_and_two_make_four")!;
        TestNode five = Method(window, "Two_and_two_make_five")!;
        TestNode doubles = Method(window, "Doubles")!;
        TestNode sides = Method(window, "Has_sides")!;
        Assert.All([four, five, doubles, sides], m => Assert.Equal(TestState.NotRun, m.State));
        Assert.Empty(doubles.Children);

        Assert.True(window.Perform(AppActions.RunAllTests));
        Assert.True(window.IsBuilding, "Run All did not build first");
        // Typed while the run builds what was saved, so the run never hears of it.
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Selections = SelectionSet.Single(Text(editor).LastIndexOf('}'));
        editor.Focus();
        foreach (string key in new[] { "[", "Fact", "]", "\n", "public void Typed_during_the_run(", ") ", "{", " }", "\n" })
        {
            window.KeyTextInput(key);
            Ui.Hold(TimeSpan.FromMilliseconds(40), "a pause between keys, as a person types");
        }
        Ui.WaitFor(() => !window.Tests.IsBusy && four.State == TestState.Passed, "the run of every test", TimeSpan.FromSeconds(120));

        Assert.Same(four, Method(window, "Two_and_two_make_four"));
        Assert.Same(doubles, Method(window, "Doubles"));
        Assert.Same(sides, Method(window, "Has_sides"));
        Assert.Equal(TestState.Failed, five.State);
        Assert.Equal(TestState.Skipped, Method(window, "Not_yet")!.State);
        Assert.Equal(["Doubles(value: 1, twice: 2)", "Doubles(value: 2, twice: 4)"], doubles.Children.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.All(doubles.Children, r => Assert.Equal(TestState.Passed, r.State));
        Assert.Equal(TestState.Passed, doubles.State);
        Assert.Equal(["Has_sides(shape: Shape { Sides = 3 })", "Has_sides(shape: Shape { Sides = 4 })"], sides.Children.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.All(sides.Children, r => Assert.Equal(TestState.Passed, r.State));
        TestNode typed = Method(window, "Typed_during_the_run") ?? throw new InvalidOperationException("The test typed during the run left the tree when the run ended");
        Assert.Equal(TestState.NotRun, typed.State);
        Assert.Empty(typed.Results);

        window.Tests.Tree.Toggle(doubles);
        ListBox tree = Tree(window);
        TestNode row = doubles.Children[0];
        Assert.Equal(window.Tests.Tree.Rows.IndexOf(doubles) + 1, window.Tests.Tree.Rows.IndexOf(row));
        tree.SelectedItem = row;
        Ui.Settle();
        Assert.Equal("Passed", Text(Details(window)));
        window.Close();
    }

    private static void WriteNUnitFixtures(string solution)
    {
        Write(solution, "Fixtures.Tests/Fixtures.Tests.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n" +
            $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"NUnit\" Version=\"{TestPackages.NUnit}\" />\n" +
            $"    <PackageReference Include=\"NUnit3TestAdapter\" Version=\"{TestPackages.NUnitAdapter}\" />\n  </ItemGroup>\n</Project>\n");
        Write(solution, "Fixtures.Tests/FixtureTests.cs",
            "using NUnit.Framework;\n\nnamespace Fixtures.Tests;\n\n[TestFixture(1)]\n[TestFixture(-1)]\npublic class Parameterised(int value)\n{\n" +
            "    [Test]\n    public void Positive() => Assert.That(value, Is.GreaterThan(0));\n}\n\n" +
            "[TestFixture(typeof(int))]\n[TestFixture(typeof(string))]\npublic class Typed<T>\n{\n    [Test]\n    public void Named() => Assert.That(typeof(T).Name, Is.Not.Empty);\n}\n\n" +
            "[TestFixture(\"a.b\")]\n[TestFixture(\"x(y\")]\npublic class Worded(string word)\n{\n    [TestCase(1)]\n    [TestCase(2)]\n" +
            "    public void Long(int at) => Assert.That(word.Length, Is.GreaterThan(at));\n}\n");
    }

    /// <summary>NUnit's fixtures made with arguments or type arguments: each instance's test is a row under the method its
    /// code declares, with its own result, counted by Run All's tally and the outcome filters and marked in the gutter; the
    /// test at the caret and the method's row run every instance, and an instance's row, found by Find, runs alone.</summary>
    private void Each_instance_of_an_nunit_fixture_made_with_arguments_is_a_row_of_its_method_that_runs_and_counts(string solution)
    {
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        ListBox tree = Tree(window);
        Ui.WaitFor(() => Method(window, "Positive") is not null, "the fixture's test read from its code");

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Named") is not null, "the run of every test", TimeSpan.FromSeconds(180));
        Assert.Equal("Tests passed: 7, failed: 1 of 8", System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty));
        Assert.Equal("8", Count(window, "All Tests"));
        Assert.Equal(["Fixtures.Tests", "  Fixtures.Tests", "    Parameterised", "      Positive", "    Typed", "      Named", "    Worded", "      Long"], Shown(window));
        TestNode positive = Method(window, "Positive")!;
        Assert.Equal(["Parameterised(-1).Positive", "Parameterised(1).Positive"], positive.Children.Select(r => r.Name));
        Assert.Equal([TestState.Failed, TestState.Passed], positive.Children.Select(r => r.State));
        Assert.Contains("Parameterised(-1).Positive: Failed", positive.Details, StringComparison.Ordinal);
        Assert.Equal(["Typed<Int32>.Named", "Typed<String>.Named"], Method(window, "Named")!.Children.Select(r => r.Name));
        Assert.Equal(["Worded(\"a.b\").Long(1)", "Worded(\"a.b\").Long(2)", "Worded(\"x(y\").Long(1)", "Worded(\"x(y\").Long(2)"],
            Method(window, "Long")!.Children.Select(r => r.Name));
        Assert.All(Method(window, "Long")!.Children, r => Assert.Equal(TestState.Passed, r.State));

        window.OpenFile(Path.Combine(solution, "Fixtures.Tests", "FixtureTests.cs"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Contains(new TestMark(9, TestMarkKind.Failed), editor.TestMarks);
        Assert.Contains(new TestMark(14, TestMarkKind.Passed), editor.TestMarks);
        Assert.Contains(new TestMark(17, TestMarkKind.Passed), editor.TestMarks);
        TestNode typed = Method(window, "Named")!.Children[1];
        TestOutcome before = typed.Results[0];
        editor.GoTo(new TextPosition(17, 8));
        Ui.Run(window, AppActions.RunTests);
        Ui.WaitFor(() => !window.Tests.IsBusy && typed.Results.FirstOrDefault() is { } fresh && fresh != before, "the run of the generic fixture's test at the caret", TimeSpan.FromSeconds(120));
        Assert.Equal("Tests passed: 2, failed: 0 of 2", System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty));

        TestNode failing = positive.Children[0];
        TestNode passing = positive.Children[1];
        TestOutcome failed = failing.Results[0];
        tree.SelectedItem = positive;
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && failing.Results.FirstOrDefault() is { } fresh && fresh != failed, "the run of the fixture's method", TimeSpan.FromSeconds(120));
        Assert.Equal("Tests passed: 1, failed: 1 of 2", System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty));

        failed = failing.Results[0];
        TestOutcome passed = passing.Results[0];
        Ui.Click(tree.ContainerFromItem(window.Tests.Tree.Rows.Single(r => r.Name == "Parameterised"))!);
        Ui.Run(window, AppActions.Find);
        window.KeyTextInput("Parameterised(1)");
        Ui.Settle();
        Assert.Equal(["Fixtures.Tests", "  Fixtures.Tests", "    Parameterised", "      Positive", "        Parameterised(1).Positive"], Shown(window));
        tree.SelectedItem = passing;
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && passing.Results.FirstOrDefault() is { } fresh && fresh != passed, "the run of the instance found", TimeSpan.FromSeconds(120));
        Assert.Equal("Tests passed: 1, failed: 0 of 1", System.Text.RegularExpressions.Regex.Replace(window.BottomPanel.Tests.Status, $" in {SaidWhile.Pattern}$", string.Empty));
        Assert.Same(failed, failing.Results[0]);
        Assert.Equal(TestState.Failed, failing.State);
        window.Close();
    }

    private void Typing_a_test_adds_it_to_the_tree_renaming_or_removing_one_follows_and_a_test_that_ran_keeps_its_result(MainWindow window)
    {
        TestNode four = Method(window, "Two_and_two_make_four")!;
        TestOutcome ran = four.Results[0];
        CodeEditor editor = window.EditorArea.CodeEditor;

        editor.Selections = SelectionSet.Single(Text(editor).LastIndexOf('}'));
        editor.Focus();
        foreach (string key in new[] { "[", "Fact", "]", "\n", "public void Added(", ") ", "{", " }", "\n" })
        {
            window.KeyTextInput(key);
            Ui.Hold(TimeSpan.FromMilliseconds(40), "a pause between keys, as a person types");
        }
        Ui.WaitFor(() => Method(window, "Added") is not null, "the typed test in the tree");
        Assert.Equal(TestState.NotRun, Method(window, "Added")!.State);

        int five = Text(editor).IndexOf("make_five", StringComparison.Ordinal) + "make_".Length;
        editor.Selections = SelectionSet.Single(new Selection(five, five + "five".Length));
        window.KeyTextInput("six");
        Ui.WaitFor(() => Method(window, "Two_and_two_make_six") is not null && Method(window, "Two_and_two_make_five") is null, "the renamed test in the tree by its new name alone");

        int from = Text(editor).IndexOf("    [Fact(Skip", StringComparison.Ordinal);
        int to = Text(editor).IndexOf("Not_yet() { }\n", StringComparison.Ordinal) + "Not_yet() { }\n".Length;
        editor.Selections = SelectionSet.Single(new Selection(from, to));
        Ui.Press(window, "Back");
        Ui.WaitFor(() => Method(window, "Not_yet") is null, "the removed test gone from the tree");

        Assert.Same(four, Method(window, "Two_and_two_make_four"));
        Assert.Equal(TestState.Passed, four.State);
        Assert.Same(ran, four.Results[0]);
        Assert.Equal(TestState.Passed, Method(window, "Doubles")!.State);
        Assert.Equal(2, Method(window, "Doubles")!.Children.Count);
    }

    private static void Group_by_categories_shows_each_test_under_its_xunit_traits_nunit_categories_and_mstest_test_categories(MainWindow window, string solution)
    {
        Write(solution, "Xunit.Tests/Xunit.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "Xunit.Tests/SumTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\n[Trait(\"Category\", \"Slow\")]\npublic class SumTests\n{\n    [Fact]\n    [Trait(\"Owner\", \"Ann\")]\n    public void Adds() { }\n\n" +
            "    [Fact]\n    public void Subtracts() { }\n}\n\npublic class PlainTests\n{\n    [Fact]\n    public void Plain() { }\n}\n");
        Write(solution, "NUnit.Tests/NUnit.Tests.csproj", PackagesProject("NUnit", "NUnit3TestAdapter"));
        Write(solution, "NUnit.Tests/ParserTests.cs",
            "using NUnit.Framework;\n\nnamespace Parsing.Tests;\n\n[TestFixture]\npublic class ParserTests\n{\n    [Test]\n    [Category(\"Fast\")]\n    public void Reads() { }\n}\n");
        Write(solution, "MSTest.Tests/MSTest.Tests.csproj", PackagesProject("MSTest"));
        Write(solution, "MSTest.Tests/StoreTests.cs",
            "using Microsoft.VisualStudio.TestTools.UnitTesting;\n\nnamespace Store.Tests;\n\n[TestClass]\npublic class StoreTests\n{\n    [TestMethod]\n" +
            "    [TestCategory(\"Fast\")]\n    [TestCategory(\"Slow\")]\n    public void Keeps() { }\n}\n");
        Write(solution, "Tests.slnx", "<Solution>\n  <Project Path=\"Xunit.Tests/Xunit.Tests.csproj\" />\n  <Project Path=\"NUnit.Tests/NUnit.Tests.csproj\" />\n" +
            "  <Project Path=\"MSTest.Tests/MSTest.Tests.csproj\" />\n</Solution>\n");
        // No C# language server, nor its restore of the floating versions from nuget.org: the categories are read from code.
        SwitchFolder(window, solution);
        Tree(window);
        Ui.WaitFor(() => Method(window, "Keeps") is not null, "the tests read from the code");

        // Each test under every category it has (its class's too), a trait not named Category by name and value.
        GroupBy(window, TestingWords.GroupingCategories.Shown);
        Assert.Equal(
            [
                "Fast", "  Parsing.Tests.ParserTests", "    Reads", "  Store.Tests.StoreTests", "    Keeps",
                "Owner [Ann]", "  Sums.Tests.SumTests", "    Adds",
                "Slow", "  Store.Tests.StoreTests", "    Keeps", "  Sums.Tests.SumTests", "    Adds", "    Subtracts",
                "<Uncategorized>", "  Sums.Tests.PlainTests", "    Plain",
            ],
            Shown(window));
        Assert.True(Count(window, "All Tests") == "5", $"A test under two categories was counted twice: All says {Count(window, "All Tests")} of 5 tests");

        GroupBy(window, TestingWords.LevelProject.Shown);
        Assert.Equal(
            [
                "Xunit.Tests", "  Owner [Ann]", "    Sums.Tests.SumTests", "      Adds", "  Slow", "    Sums.Tests.SumTests", "      Adds", "      Subtracts",
                "  <Uncategorized>", "    Sums.Tests.PlainTests", "      Plain",
                "NUnit.Tests", "  Fast", "    Parsing.Tests.ParserTests", "      Reads",
                "MSTest.Tests", "  Fast", "    Store.Tests.StoreTests", "      Keeps", "  Slow", "    Store.Tests.StoreTests", "      Keeps",
            ],
            Shown(window));
        Ui.Click(ToolbarControl<Button>(window, Passenger.App.ToolWindows.ToolWindowWords.GroupBy.Shown));
        MenuItem ticked = Assert.Single(window.BottomPanel.Tests.OpenMenu!.Items.OfType<MenuItem>(), i => i is { ToggleType: MenuItemToggleType.Radio, IsChecked: true });
        Assert.Equal(TestingWords.GroupingProjectCategories.Shown, Ui.WordsOf(ticked));
        window.BottomPanel.Tests.OpenMenu!.Close();

        GroupBy(window, TestingWords.GroupingProjectsNamespaces.Shown);
        Assert.Equal(
            [
                "Xunit.Tests", "  Sums.Tests", "    PlainTests", "      Plain", "    SumTests", "      Adds", "      Subtracts",
                "NUnit.Tests", "  Parsing.Tests", "    ParserTests", "      Reads",
                "MSTest.Tests", "  Store.Tests", "    StoreTests", "      Keeps",
            ],
            Shown(window));
    }

    /// <summary>Each group and class says how many tests under it the tree shows (#2416): as many as the outcomes' filters
    /// count, a theory's rows each once its run made them under it, closed; a test under two categories once in the groups
    /// above them; and only those the outcome chosen and the search let through.</summary>
    private void Each_group_says_how_many_tests_under_it_the_filters_and_search_let_through_a_test_under_two_categories_once(string sumsFolder)
    {
        string solution = NewFolder();
        Write(solution, "Cats.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "SumTests.cs",
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SumTests\n{\n    [Fact]\n    [Trait(\"Category\", \"Fast\")]\n    [Trait(\"Category\", \"Slow\")]\n    public void Adds() { }\n\n" +
            "    [Fact]\n    [Trait(\"Category\", \"Slow\")]\n    public void Subtracts() { }\n\n    [Fact]\n    public void Plain() { }\n}\n");
        MainWindow categorized = Ui.OpenFolder(solution, languageServer: false);
        ListBox tree = Tree(categorized);
        Ui.WaitFor(() => Method(categorized, "Plain") is not null, "the tests read from the code");
        GroupBy(categorized, "Categories");
        GroupBy(categorized, "Project");
        Assert.Equal(
            [
                "Cats.Tests: 3 tests", "  Fast: 1 test", "    Sums.Tests.SumTests: 1 test", "      Adds",
                "  Slow: 2 tests", "    Sums.Tests.SumTests: 2 tests", "      Adds", "      Subtracts",
                "  <Uncategorized>: 1 test", "    Sums.Tests.SumTests: 1 test", "      Plain",
            ],
            Counted(categorized));
        ChooseFirst(categorized, tree);
        Ui.Run(categorized, AppActions.Find);
        categorized.KeyTextInput("adds");
        Ui.Settle();
        Assert.Equal(
            ["Cats.Tests: 1 test", "  Fast: 1 test", "    Sums.Tests.SumTests: 1 test", "      Adds", "  Slow: 1 test", "    Sums.Tests.SumTests: 1 test", "      Adds"],
            Counted(categorized));
        categorized.Close();

        MainWindow window = Open(sumsFolder);
        tree = Tree(window);
        Ui.WaitFor(() => Method(window, "Doubles") is not null, "the tests read from the code");
        Assert.Equal(["Sums.Tests: 4 tests", "  Sums.Tests: 4 tests", "    SumTests: 4 tests"], Counted(window).GetRange(0, 3));
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Two_and_two_make_four")?.State == TestState.Passed, "the run of every test", TimeSpan.FromSeconds(120));
        Assert.False(Method(window, "Doubles")!.IsExpanded, "The theory opened as its run made its rows");
        Assert.Equal(["Sums.Tests: 5 tests", "  Sums.Tests: 5 tests", "    SumTests: 5 tests"], Counted(window).GetRange(0, 3));
        Assert.Equal("5", Count(window, "All Tests"));

        Ui.Click(Filter(window, "Failed Tests"));
        Assert.Equal(["Sums.Tests: 1 test", "  Sums.Tests: 1 test", "    SumTests: 1 test", "      Two_and_two_make_five"], Counted(window));
        Ui.Click(Filter(window, "All Tests"));
        ChooseFirst(window, tree);
        Ui.Run(window, AppActions.Find);
        window.KeyTextInput("doubles");
        Ui.Settle();
        Assert.Equal(
            ["Sums.Tests: 2 tests", "  Sums.Tests: 2 tests", "    SumTests: 2 tests", "      Doubles", "        Doubles(value: 1, twice: 2)", "        Doubles(value: 2, twice: 4)"],
            Counted(window));
        window.Close();
    }

    /// <summary>Clicks the tree's first row, scrolled to, so the Unit Tests window has the keys.</summary>
    private static void ChooseFirst(MainWindow window, ListBox tree)
    {
        tree.ScrollIntoView(window.Tests.Tree.Rows[0]);
        Ui.Settle();
        Ui.Click(tree.ContainerFromItem(window.Tests.Tree.Rows[0])!);
    }

    private void After_a_run_the_failed_filter_shows_the_failures_alone_as_many_as_it_counts_and_a_modifier_adds_the_ignored(MainWindow window)
    {
        Tree(window);
        // Each outcome's filter counts a theory's rows each, as the run's tally does; one no test has is hidden.
        Assert.Equal(["5", "3", "1", "1"], new[] { "All Tests", "Passed Tests", "Failed Tests", "Ignored Tests" }.Select(f => Count(window, f)));
        Assert.False(Filter(window, "Tests Not Run").IsVisible, "The filter for tests not run shows though every test ran");

        window.Tests.Tree.Toggle(window.Tests.Tree.Rows.Single(r => r.Name == "SumTests"));
        Ui.Click(Filter(window, "Failed Tests"));
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    SumTests", "      Two_and_two_make_five"], Shown(window));
        Assert.Equal(int.Parse(Count(window, "Failed Tests"), System.Globalization.CultureInfo.CurrentCulture), ShownTests(window));
        Assert.Equal([true, false], new[] { "Failed Tests", "All Tests" }.Select(f => Filter(window, f).IsChecked == true));

        Ui.Click(Filter(window, "Ignored Tests"), modifiers: (Avalonia.Input.RawInputModifiers)Keystroke.Command);
        Assert.Equal(["Sums.Tests", "  Sums.Tests", "    SumTests", "      Not_yet", "      Two_and_two_make_five"], Shown(window));
        Assert.Equal(2, ShownTests(window));

        Ui.Click(Filter(window, "Passed Tests"));
        Assert.Equal(
            ["Sums.Tests", "  Sums.Tests", "    SumTests", "      Doubles", "        Doubles(value: 1, twice: 2)", "        Doubles(value: 2, twice: 4)", "      Two_and_two_make_four"],
            Shown(window));
        Assert.Equal(int.Parse(Count(window, "Passed Tests"), System.Globalization.CultureInfo.CurrentCulture), ShownTests(window));

        Ui.Click(Filter(window, "All Tests"));
        Assert.Equal(5, ShownTests(window));
        Assert.Empty(window.Tests.Tree.Outcomes);
    }

    private static void Find_in_the_unit_tests_window_narrows_the_tree_to_the_tests_named_and_the_rows_above_them(MainWindow window, string root)
    {
        Write(root, "ParseTests.cs", "using Xunit;\n\nnamespace Sums.Parsing;\n\npublic class ParseTests\n{\n    [Fact]\n    public void Reads_two() { }\n\n    [Fact]\n    public void Reads_four() { }\n}\n");
        SwitchFolder(window, root);
        ListBox tree = Tree(window);
        Ui.WaitFor(() => Method(window, "Reads_four") is not null, "the tests read from the code");

        Ui.Click(tree.ContainerFromItem(window.Tests.Tree.Rows.Single(r => r.Name == "SumTests"))!);
        Ui.Run(window, AppActions.Find);
        window.KeyTextInput("FOUR");
        Ui.Settle();
        Assert.Equal(["Sums.Tests", "  Sums.Parsing", "    ParseTests", "      Reads_four", "  Sums.Tests", "    SumTests", "      Two_and_two_make_four"], Shown(window));

        Ui.Run(window, AppActions.Find);
        window.KeyTextInput("parsetests");
        Ui.Settle();
        Assert.Equal(["Sums.Tests", "  Sums.Parsing", "    ParseTests", "      Reads_four", "      Reads_two"], Shown(window));

        window.KeyTextInput("x");
        Ui.Settle();
        Assert.Empty(window.Tests.Tree.Rows);
        Assert.Contains("No matching tests", ShownTexts(window));
        Ui.Press(window, "Escape");
        Assert.Equal(6, ShownTests(window));
    }

    private void The_grouping_and_outcomes_chosen_come_back_when_the_folder_opens_again_and_another_folder_has_its_own()
    {
        string settings = NewFolder();
        string sums = UnrestoredSums();
        string other = NewFolder();
        Write(other, "Other.Tests/Other.Tests.csproj", TestProject(TestProjects.Framework));
        Write(other, "Other.Tests/OtherTests.cs", "using Xunit;\n\nnamespace Other.Tests;\n\npublic class OtherTests\n{\n    [Fact]\n    public void Elsewhere() { }\n}\n");
        MainWindow first = Keeping(settings, sums);
        Ui.WaitFor(() => Method(first, "Doubles") is not null, "the tests read from the code");
        GroupBy(first, "Categories");
        Ui.Click(Filter(first, "Tests Not Run"));
        first.Close();

        MainWindow second = Keeping(settings, sums);
        Ui.WaitFor(() => Method(second, "Doubles") is not null, "the tests read from the code");
        Assert.Equal([TestGroupLevel.Category], second.Tests.Tree.Grouping);
        Assert.True(Filter(second, "Tests Not Run").IsChecked, "The filter chosen for tests not run was not chosen when the folder opened again");
        Assert.Equal(
            ["<Uncategorized>", "  Sums.Tests.SumTests", "    Doubles", "    Not_yet", "    Two_and_two_make_five", "    Two_and_two_make_four"],
            Shown(second));

        second.OpenFolder(other);
        Ui.WaitFor(() => Method(second, "Elsewhere") is not null, "the other folder's tests");
        Assert.Equal(TestGroupings.Default, second.Tests.Tree.Grouping);
        Assert.True(Filter(second, "All Tests").IsChecked, "Another folder opened with the first folder's filter");
        Assert.Equal(["Other.Tests", "  Other.Tests", "    OtherTests", "      Elsewhere"], Shown(second));
        Task reopened = second.OpenFolder(sums);
        Ui.WaitFor(() => reopened.IsCompleted, "the first folder to open again");
        Assert.Equal([TestGroupLevel.Category], second.Tests.Tree.Grouping);
        Assert.Equal([TestState.NotRun], second.Tests.Tree.Outcomes);
        second.Close();
    }

    /// <summary>A run's results come back when the folder opens again, before any build: each test's outcome, time, data rows
    /// and failure as they were, marked in its row and its details as an earlier run's with when; a test whose code changed
    /// while the folder was closed says so, one whose code did not says nothing; a run makes them this session's; and a test
    /// whose code changes after this session's run says so too.</summary>
    private void A_runs_results_come_back_as_an_earlier_runs_when_the_folder_opens_again_until_the_tests_run_again()
    {
        string settings = NewFolder();
        MainWindow first = Keeping(settings, Folder);
        Assert.True(first.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !first.Tests.IsBusy && Method(first, "Two_and_two_make_four")?.State == TestState.Passed, "the run of every test", TimeSpan.FromSeconds(120));
        TimeSpan took = Method(first, "Two_and_two_make_five")!.Duration;
        Assert.Null(Method(first, "Two_and_two_make_five")!.EarlierRun);
        Assert.DoesNotContain(ShownTexts(first), t => t?.StartsWith("earlier run", StringComparison.Ordinal) == true);
        first.Close();
        Write("SumTests.cs", File.ReadAllText(Source).Replace("Assert.Equal(5, 2 + 2);", "Assert.Equal(5, 2 + 3);", StringComparison.Ordinal));

        MainWindow second = Keeping(settings, Folder);
        Ui.WaitFor(() => Method(second, "Two_and_two_make_five")?.State == TestState.Failed, "the failed test's result from the earlier run, before any build");
        TestNode five = Method(second, "Two_and_two_make_five")!;
        Assert.Equal(TestState.Passed, Method(second, "Two_and_two_make_four")!.State);
        Assert.Equal(TestState.Skipped, Method(second, "Not_yet")!.State);
        Assert.Equal(["Doubles(value: 1, twice: 2)", "Doubles(value: 2, twice: 4)"], Method(second, "Doubles")!.Children.Select(r => r.Name));
        Assert.Equal(TestState.Failed, second.Tests.Tree.Roots[0].State);
        Assert.True(five.Duration == took, $"The failed test took {took} in the earlier run, and is said to have taken {five.Duration}");
        Assert.NotNull(five.EarlierRun);
        Assert.StartsWith("From an earlier run, at ", five.Details, StringComparison.Ordinal);
        Assert.Contains("SumTests.cs:line 17", five.Details, StringComparison.Ordinal);
        Ui.WaitFor(() => five.CodeChanged, "the failed test, whose code changed while the folder was closed, to say so");
        Assert.False(Method(second, "Two_and_two_make_four")!.CodeChanged, "A test whose code did not change says it did");
        Assert.Contains("; the test's code has changed since", five.Details, StringComparison.Ordinal);
        Ui.Settle();
        List<string?> said = ShownTexts(second);
        Assert.True(said.Any(t => t?.StartsWith("earlier run, ", StringComparison.Ordinal) == true && t.EndsWith("; code changed", StringComparison.Ordinal)),
            $"No row says its result is from an earlier run and its code changed since: the window says {string.Join(" | ", said)}");

        Assert.True(second.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !second.Tests.IsBusy && Method(second, "Two_and_two_make_five")?.State == TestState.Passed, "the second run, in which the changed test passes", TimeSpan.FromSeconds(120));
        Assert.All(second.Tests.Tree.Methods, m => Assert.True(m.EarlierRun is null && !m.CodeChanged, $"{m.Name} still shows an earlier run's results after this run"));
        Ui.Settle();
        Assert.DoesNotContain(ShownTexts(second), t => t?.StartsWith("earlier run", StringComparison.Ordinal) == true);

        Write("SumTests.cs", File.ReadAllText(Source).Replace("Assert.Equal(5, 2 + 3);", "Assert.Equal(5, 3 + 2);", StringComparison.Ordinal));
        Ui.WaitFor(() => Method(second, "Two_and_two_make_five")?.CodeChanged == true, "the test this session ran, whose code changed since, to say so");
        Assert.False(Method(second, "Two_and_two_make_four")!.CodeChanged, "A test whose code did not change since this session's run says it did");
        Assert.StartsWith(TestingWords.ChangedSince.Shown, Method(second, "Two_and_two_make_five")!.Details, StringComparison.Ordinal);
        Ui.Settle();
        Assert.True(ShownTexts(second).Contains("code changed"), $"No row says its code changed since this session's run: the window says {string.Join(" | ", ShownTexts(second))}");
        second.Close();
    }
}

/// <summary>Debug Tests from the window, on a shared <see cref="UnitTestsDebugProject"/> Sums.Tests so
/// <see cref="Passenger.App.Run.UpToDate"/> hits across steps. Debugged through the window, so the class runs alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class UnitTestsDebuggingTests(UnitTestsDebugProject project) : IClassFixture<UnitTestsDebugProject>
{
    /// <summary>Debug Tests stops at a breakpoint and at a failed assertion in the test with the launch profile's
    /// variables, a debugged test host runs Hot Reload's update handlers after an edit applied at a breakpoint, and
    /// Stop ends a debugged run paused at a breakpoint and the next run runs.</summary>
    [AvaloniaFact]
    public void Debug_Tests_stops_in_a_test_with_its_launch_profile_takes_Hot_Reload_and_ends_with_Stop()
    {
        Flow.StepApart("debug tests stops at a breakpoint in a test and at a failed assertion in the test and the launch profile gives its variables run and debugged", () => new UnitTestsDebuggingTests(project), t =>
        {
            t.Debug_tests_stops_at_a_breakpoint_in_a_test_and_at_a_failed_assertion_in_the_test_and_the_launch_profile_gives_its_variables_run_and_debugged();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("stop unit tests ends a debugged run paused at a breakpoint and the next run runs", () => new UnitTestsDebuggingTests(project), t =>
        {
            t.Stop_unit_tests_ends_a_debugged_run_paused_at_a_breakpoint_and_the_next_run_runs();
            OpenWindows.CloseAll();
        });
        Flow.StepApart("a test host debugged with hot reload runs its update handlers after an edit applied at a breakpoint", () => new UnitTestsDebuggingTests(project), t =>
        {
            t.A_test_host_debugged_with_hot_reload_runs_its_update_handlers_after_an_edit_applied_at_a_breakpoint();
            OpenWindows.CloseAll();
        });
    }

    /// <summary>Debug Tests at the caret stops at a breakpoint inside the test; a failing test debugged stops at its
    /// assertion in the test, not inside the assertion library; and the project's launch profile gives its variables to its
    /// tests, run and debugged.</summary>
    private void Debug_tests_stops_at_a_breakpoint_in_a_test_and_at_a_failed_assertion_in_the_test_and_the_launch_profile_gives_its_variables_run_and_debugged()
    {
        project.Reset();
        MainWindow window = UnitTestsFolders.Open(project.Folder);
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(10, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);

        Ui.Run(window, AppActions.DebugTests);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, "the stop in the test", TimeSpan.FromSeconds(120));
        Assert.Contains(new LineMark(10, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Assert.Contains("Two_and_two_make_four", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run to end", TimeSpan.FromSeconds(60));
        Assert.Equal(TestState.Passed, UnitTestsFolders.Method(window, "Two_and_two_make_four")!.State);

        // xunit.assert's PDB names its sources under /_/src, so under Just My Code the stop is shown at the test's line.
        editor.GoTo(new TextPosition(15, 8));
        Ui.Run(window, AppActions.DebugTests);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.Debugger.Stop is not null, "the stop on the failed assertion", TimeSpan.FromSeconds(120));
        Assert.Equal("exception", window.Debugger.Session!.StopReason);
        Assert.True(window.Debugger.Stop!.Top?.Name.Contains("Two_and_two_make_five", StringComparison.Ordinal) == true,
            $"The stop showed {window.Debugger.Stop.Top?.Name} at {window.Debugger.Stop.Top?.Source?.Path}, not the test whose assertion failed");
        Assert.Contains(new LineMark(16, LineMarkKind.ExecutionPoint), editor.LineMarks);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Tests.IsBusy, "the run to end", TimeSpan.FromSeconds(60));

        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && UnitTestsFolders.Method(window, "The_profile_greets")?.State is TestState.Passed or TestState.Failed, "the run of every test", TimeSpan.FromSeconds(120));
        TestNode greets = UnitTestsFolders.Method(window, "The_profile_greets")!;
        Assert.True(greets.State == TestState.Passed, $"A test ran without its project's launch profile's variables, which Rider gives it:\n{greets.Details}");
        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [greets], debug: true), "the test debugged", TimeSpan.FromSeconds(120));
        Assert.True(greets.State == TestState.Passed, $"A test debugged ran without its project's launch profile's variables:\n{greets.Details}");
        window.Close();
    }

    /// <summary>A test debugged with Hot Reload on: an edit applied while it is paused at a breakpoint reaches the test host
    /// VSTest started and the debugger attached to, whose update handlers run as it goes on, through Passenger's hook.</summary>
    private void A_test_host_debugged_with_hot_reload_runs_its_update_handlers_after_an_edit_applied_at_a_breakpoint()
    {
        project.Reset();
        if (File.Exists(project.HandlersFile))
        {
            File.Delete(project.HandlersFile);
        }
        File.WriteAllText(project.ReloadArmedFile, "armed");
        MainWindow window = project.Open(project.ReloadTests, languageServer: true);
        try
        {
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.GoTo(new TextPosition(9, 8));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.DebugTests);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, "the stop in the test", TimeSpan.FromSeconds(120));

            TextSnapshot text = editor.Document.Snapshot;
            int one = text.ToString().IndexOf("Value() => 1", StringComparison.Ordinal) + "Value() => ".Length;
            editor.ApplyEdits([new TextEdit(one, 1, "2")]);
            Ui.Settle();
            Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run on the debugged test host: {window.Status}");
            Ui.WaitFor(() => window.Debugger.LastApplied is { Result: HotReloadResult.Applied } && window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null,
                () => $"the edit applied to the test host; Hot Reload said: {window.Debugger.LastApplied?.Said} ({window.Status})", TimeSpan.FromSeconds(60));
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => !window.Tests.IsBusy, "the run to end", TimeSpan.FromSeconds(60));
            TestNode reloads = UnitTestsFolders.Method(window, "Reloads")!;
            Assert.True(File.Exists(project.HandlersFile), $"The debugged test host's update handlers never ran after the edit was applied:\n{reloads.Details}");
            Assert.Equal(TestState.Passed, reloads.State);
        }
        finally
        {
            if (File.Exists(project.ReloadArmedFile))
            {
                File.Delete(project.ReloadArmedFile);
            }
            window.Close();
        }
    }

    /// <summary>Stop Unit Tests ends a debugged run paused at a breakpoint inside its test within seconds, saying it
    /// stopped, its test host ended; and the next run runs.</summary>
    private void Stop_unit_tests_ends_a_debugged_run_paused_at_a_breakpoint_and_the_next_run_runs()
    {
        project.Reset();
        if (File.Exists(project.PausedHostFile))
        {
            File.Delete(project.PausedHostFile);
        }
        MainWindow window = UnitTestsFolders.Open(project.Folder);
        window.OpenFile(project.PausedTests);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(11, 9));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.Run(window, AppActions.DebugTests);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.BottomPanel.Debug.Frames.Count > 0, "the stop in the test", TimeSpan.FromSeconds(120));
        int testHost = Processes.WrittenId(project.PausedHostFile, "the test host paused in the test");

        Assert.True(window.Perform(AppActions.StopTests));
        Ui.WaitFor(() => !window.Tests.IsBusy, "the debugged run to stop", TimeSpan.FromSeconds(20));
        Assert.True(Processes.Gone(testHost, TimeSpan.FromSeconds(15)), $"The test host ({Processes.Describe(testHost)}) still ran after Stop");
        Assert.EndsWith(", stopped", window.BottomPanel.Tests.Status, StringComparison.Ordinal);

        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.Launched(window, window.Tests.RunAsync(window.Folder!, [UnitTestsFolders.Method(window, "Two_and_two_make_four")!]), "the run after the stopped one", TimeSpan.FromSeconds(120));
        Assert.Equal(TestState.Passed, UnitTestsFolders.Method(window, "Two_and_two_make_four")!.State);
        window.Close();
    }
}

/// <summary>Shared <c>Sums.Tests</c> project combining the greeting, hot-reload and pause test classes so
/// <see cref="UnitTestsDebuggingTests"/> restores and builds once and hits <see cref="Passenger.App.Run.UpToDate"/>
/// across its steps.</summary>
public sealed class UnitTestsDebugProject : SharedProject
{
    private readonly string stateFolder;

    public string HandlersFile => Path.Combine(stateFolder, "handlers.txt");

    public string ReloadArmedFile => Path.Combine(stateFolder, "reload.armed");

    public string PausedHostFile => Path.Combine(stateFolder, "paused.txt");

    public string ReloadTests => Path.Combine(PathNames.Canonical(Folder), "ReloadTests.cs");

    public string PausedTests => Path.Combine(PathNames.Canonical(Folder), "PausedTests.cs");

    public UnitTestsDebugProject() : base("tests-debug-")
    {
        stateFolder = PathNames.Canonical(TestFolders.Unowned("tests-debug-state-"));
        UnitTestsFolders.WriteSums(Folder);
        TestFolders.Write(Folder, "Properties/launchSettings.json",
            "{ \"profiles\": { \"Sums\": { \"commandName\": \"Project\", \"environmentVariables\": { \"PASSENGER_GREETING\": \"from the profile\" } } } }");
        TestFolders.Write(Folder, "GreetingTests.cs", "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class GreetingTests\n{\n    [Fact]\n" +
            "    public void The_profile_greets() => Assert.Equal(\"from the profile\", Environment.GetEnvironmentVariable(\"PASSENGER_GREETING\"));\n}\n");
        TestFolders.Write(Folder, "UpdateProbe.cs", "[assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(Sums.Tests.UpdateProbe))]\n\nnamespace Sums.Tests;\n\n"
            + "internal static class UpdateProbe\n{\n" + $"    public static void UpdateApplication(Type[]? types) => File.WriteAllText(@\"{HandlersFile}\", \"ran\");\n}}\n");
        TestFolders.Write(Folder, "ReloadTests.cs", "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class ReloadTests\n{\n    [Fact]\n    public void Reloads()\n    {\n"
            + $"        int value = Value();\n        if (!File.Exists(@\"{ReloadArmedFile}\")) {{ return; }}\n"
            + $"        for (int i = 0; i < 300 && !File.Exists(@\"{HandlersFile}\"); i++)\n        {{\n            Thread.Sleep(100);\n        }}\n"
            + $"        Assert.True(File.Exists(@\"{HandlersFile}\"), \"the update handlers never ran\");\n    }}\n\n    private static int Value() => 1;\n}}\n");
        TestFolders.Write(Folder, "PausedTests.cs", "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class PausedTests\n{\n    [Fact]\n    public void Pauses()\n    {\n" +
            $"        File.WriteAllText(@\"{PausedHostFile}\", Environment.ProcessId.ToString());\n" +
            "        int sum = 2 + 2;\n        Assert.Equal(4, sum);\n    }\n}\n");
    }

    public override ValueTask InitializeAsync() => new(TestFolders.PrepareAsync(() => PrepareAsync(byRealPath: true), Folder, stateFolder));

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        TestFolders.Delete(stateFolder);
    }
}

/// <summary>The Unit Tests window as thousands of results come in: taken in batches, and what the person closed or chose
/// kept so.</summary>
public sealed class UnitTestsResponsivenessTests : UnitTestsFolders
{
    public UnitTestsResponsivenessTests()
        : base(null)
    {
    }

    /// <summary>Thousands of results come in without holding the window, what was closed or chosen staying so, and an
    /// Enter above a file's tests in a solution of thousands costs what it does among a few.</summary>
    [AvaloniaFact]
    public void The_tests_tree_keeps_up_with_thousands_of_results_and_typing_without_holding_the_window()
    {
        Flow.StepApart<UnitTestsResponsivenessTests>("thousands of results come in without holding up the window and what was closed or chosen stays so", t =>
        {
            t.Thousands_of_results_come_in_without_holding_up_the_window_and_what_was_closed_or_chosen_stays_so();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<UnitTestsResponsivenessTests>("an enter above the tests of a file in a solution of thousands moves their rows and costs what it does among a few", t =>
        {
            t.An_enter_above_the_tests_of_a_file_in_a_solution_of_thousands_moves_their_rows_and_costs_what_it_does_among_a_few();
            OpenWindows.CloseAll();
        });
    }

    private void Thousands_of_results_come_in_without_holding_up_the_window_and_what_was_closed_or_chosen_stays_so()
    {
        // Many.Tests: 3,000 tests in 30 classes, one in ten failing; Few.Tests: two that pass.
        string solution = NewFolder();
        StringBuilder many = new("using Xunit;\n\nnamespace Many.Tests;\n");
        for (int batch = 0; batch < 30; batch++)
        {
            many.Append(System.Globalization.CultureInfo.InvariantCulture, $"\npublic class Batch{batch:00}\n{{\n");
            for (int test = 0; test < 100; test++)
            {
                int n = batch * 100 + test;
                string body = n % 10 == 7 ? $"Assert.True(false, \"case {n} failed\")" : "Assert.True(true)";
                many.Append(System.Globalization.CultureInfo.InvariantCulture, $"    [Fact]\n    public void Case_{n:0000}() => {body};\n");
            }
            many.Append("}\n");
        }
        Write(solution, "Many.Tests/Many.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "Many.Tests/ManyTests.cs", many.ToString());
        Write(solution, "Few.Tests/Few.Tests.csproj", TestProject(TestProjects.Framework));
        Write(solution, "Few.Tests/FewTests.cs", "using Xunit;\n\nnamespace Few.Tests;\n\npublic class FewTests\n{\n    [Fact]\n    public void One() { }\n\n    [Fact]\n    public void Two() { }\n}\n");
        Write(solution, "Tests.slnx", "<Solution>\n  <Project Path=\"Many.Tests/Many.Tests.csproj\" />\n  <Project Path=\"Few.Tests/Few.Tests.csproj\" />\n</Solution>\n");
        Restore.Run(Path.Combine(solution, "Tests.slnx"));

        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Case_2999")?.State == TestState.Passed, "the first run of every test", TimeSpan.FromSeconds(180));
        Assert.Equal(3002, window.Tests.Tree.Roots.SelectMany(r => r.Methods).Count(m => m.State is TestState.Passed or TestState.Failed));
        ListBox tree = Tree(window);
        CodeEditor details = Details(window);

        window.Tests.Tree.Toggle(window.Tests.Tree.Roots.Single(r => r.Name == "Few.Tests"));
        Assert.DoesNotContain(window.Tests.Tree.Rows, r => r.Name == "FewTests");
        TestNode project = window.Tests.Tree.Roots.Single(r => r.Name == "Many.Tests");
        tree.SelectedItem = project;
        Ui.Settle();
        Assert.Contains("case 7 failed", Text(details), StringComparison.Ordinal);
        int rewrites = 0;
        details.Document.Changed += (_, _) => rewrites++;
        // The results taken in batches: the chosen project's details are written again once a batch, not once a result.
        Ui.ChooseFromMenu(tree, Titled(window, AppActions.RunTests));
        Ui.PumpUntil(() => !window.Tests.IsBusy, "the run of 3,000 tests to end", TimeSpan.FromMinutes(3));
        Ui.Settle();
        Assert.Equal(3000, project.Methods.Count(m => m.Results.Count > 0));
        TestContext.Current.TestOutputHelper?.WriteLine($"While 3,000 results came in the chosen project's details were written {rewrites} times");
        Assert.True(rewrites is > 0 and <= 300, $"The chosen project's details were written {rewrites} times while 3,000 results came in");

        TestNode failing = Method(window, "Case_0107")!;
        tree.SelectedItem = failing;
        Ui.Settle();
        Assert.Contains("case 107 failed", Text(details), StringComparison.Ordinal);
        TestNode above = window.Tests.Tree.Rows.Single(r => r.Name == "Batch00");
        foreach (bool open in new[] { false, true })
        {
            window.Tests.Tree.Toggle(above);
            Ui.Settle();
            Assert.Equal(open, window.Tests.Tree.Rows.Any(r => r.Name == "Case_0000"));
            Assert.Same(failing, tree.SelectedItem);
            Assert.Contains("case 107 failed", Text(details), StringComparison.Ordinal);
        }

        TestItem found = failing.Items[0];
        TestOutcome last = failing.Results[0];
        Assert.True(window.Perform(AppActions.RunAllTests));
        Ui.WaitFor(() => !window.Tests.IsBusy && Method(window, "Case_0107")?.Results.FirstOrDefault() is { } fresh && fresh != last, "Run All again", TimeSpan.FromSeconds(180));
        Assert.False(window.Tests.Tree.Roots.Single(r => r.Name == "Few.Tests").IsExpanded, "Run All opened the project that was closed");
        Assert.DoesNotContain(window.Tests.Tree.Rows, r => r.Name == "FewTests");
        Assert.Equal("Case_0107", (tree.SelectedItem as TestNode)?.Name);
        Assert.Contains("case 107 failed", Text(details), StringComparison.Ordinal);
        Assert.Same(found, Method(window, "Case_0107")!.Items[0]);
        window.Close();
    }

    /// <summary>An Enter typed above the tests of an open test file moves their rows to their new lines, nothing made again:
    /// in a solution of 3,000 tests it allocates on the UI thread about what it does in one of three. The rows, and Go to
    /// Source from them, are then at the tests' new lines.</summary>
    private void An_enter_above_the_tests_of_a_file_in_a_solution_of_thousands_moves_their_rows_and_costs_what_it_does_among_a_few()
    {
        const string Few = "using Xunit;\n\nnamespace Few.Tests;\n\npublic class FewTests\n{\n    [Fact]\n    public void One() { }\n\n    [Fact]\n    public void Two() { }\n\n    [Fact]\n    public void Three() { }\n}\n";
        StringBuilder many = new("using Xunit;\n\nnamespace Few.Tests;\n");
        for (int batch = 0; batch < 30; batch++)
        {
            many.Append(System.Globalization.CultureInfo.InvariantCulture, $"\npublic class Batch{batch:00}\n{{\n");
            for (int test = 0; test < 100; test++)
            {
                many.Append(System.Globalization.CultureInfo.InvariantCulture, $"    [Fact]\n    public void Case_{(batch * 100) + test:0000}() {{ }}\n");
            }
            many.Append("}\n");
        }
        string small = NewFolder();
        Write(small, "Few.Tests/Few.Tests.csproj", TestProject(TestProjects.Framework));
        Write(small, "Few.Tests/FewTests.cs", Few);
        string large = NewFolder();
        Write(large, "Few.Tests/Few.Tests.csproj", TestProject(TestProjects.Framework));
        Write(large, "Few.Tests/FewTests.cs", Few);
        Write(large, "Few.Tests/ManyTests.cs", many.ToString());

        (long among, bool keptAmong) = Enters(small, 3);
        (long amid, bool keptAmid) = Enters(large, 3003);
        TestContext.Current.TestOutputHelper?.WriteLine($"An Enter above the tests allocated {among / 1024} KB on the UI thread among 3 tests, {amid / 1024} KB among 3,003");
        Assert.True(amid <= among + (64 * 1024),
            $"An Enter above the tests of a file allocated {amid / 1024} KB on the UI thread in a solution of 3,003 tests, against {among / 1024} KB in one of 3: the tree was made again");
        Assert.True(keptAmong && keptAmid, "Lines put in above a file's tests made the Unit Tests window's tree again");

        // The least an Enter above the tests allocated on the UI thread, and whether the tree's methods stayed.
        (long Least, bool Kept) Enters(string solution, int tests)
        {
            MainWindow window = Ui.OpenFolder(solution, languageServer: false);
            Tree(window);
            Ui.WaitFor(() => window.Tests.Tree.Roots.Sum(r => r.Methods.Count()) == tests, $"the tree's {tests} tests");
            window.OpenFile(Path.Combine(solution, "Few.Tests", "FewTests.cs"));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Passenger.App.Workspace.OpenDocument file = window.EditorArea.Active!;
            Ui.WaitFor(() => file.TestMarks.Count == 4, "the file's run icons");
            IReadOnlyList<TestNode> methods = window.Tests.Tree.Methods;
            editor.Selections = SelectionSet.Single(Few.IndexOf("public class", StringComparison.Ordinal));
            editor.Focus();
            Ui.Settle();
            long least = long.MaxValue;
            const int Keys = 5;
            for (int i = 0; i < Keys; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                window.KeyPress(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
                window.KeyRelease(Avalonia.Input.Key.Enter, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.Enter, null);
                Ui.Settle();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            TextSnapshot text = editor.Document.Snapshot;
            int two = text.GetLineFromOffset(text.ToString().IndexOf("void Two", StringComparison.Ordinal));
            Ui.WaitFor(() => file.TestMarks.Contains(new TestMark(two, TestMarkKind.NotRun)), "Two's run icon at its new line");
            bool kept = ReferenceEquals(methods, window.Tests.Tree.Methods);
            TestNode moved = Method(window, "Two")!;
            Assert.Equal(two + 1, moved.Line);
            ListBox tree = Tree(window);
            tree.SelectedItem = moved;
            editor.Selections = SelectionSet.Single(0);
            Ui.ChooseFromMenu(tree, Passenger.App.ToolWindows.ListMenus.GoToSource.Shown);
            Assert.Equal(two, editor.Document.Snapshot.GetLineFromOffset(editor.Selections.Primary.Caret));
            window.Close();
            return (least, kept);
        }
    }
}

/// <summary>The Sums.Tests project a unit testing test takes, restored, the folders it writes for solutions of its own, and
/// the helpers that open the window on them and read the Unit Tests window.</summary>
public abstract class UnitTestsFolders : IDisposable
{
    /// <summary>Where a class takes Sums.Tests from: none for a class whose tests write solutions of their own.</summary>
    private readonly RestoredFolders? restored;

    /// <summary>The test's own Sums.Tests project, once it has taken one.</summary>
    private string? taken;

    protected UnitTestsFolders(RestoredFolders? restored) => this.restored = restored;

    /// <summary>The test's own Sums.Tests, restored: taken the first time it is asked for, so a test with a solution of its
    /// own restores none.</summary>
    protected string Folder => taken ??= (restored ?? throw new InvalidOperationException("This class takes no Sums.Tests")).Take("tests-", WriteSums);

    /// <summary>Sums.Tests written into a fresh folder with no restore, for tests that read tests from code and never build.</summary>
    protected string UnrestoredSums() => WriteSums(NewFolder());

    protected internal static string WriteSums(string made)
    {
        File.WriteAllText(Path.Combine(made, "Sums.Tests.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n" +
            $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n" +
            $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n</Project>\n");
        File.WriteAllText(Path.Combine(made, "SumTests.cs"),
            "using Xunit;\n\nnamespace Sums.Tests;\n\npublic class SumTests\n{\n    [Fact]\n    public void Two_and_two_make_four()\n    {\n        int sum = 2 + 2;\n        Assert.Equal(4, sum);\n    }\n\n" +
            "    [Fact]\n    public void Two_and_two_make_five()\n    {\n        Assert.Equal(5, 2 + 2);\n    }\n\n    [Theory]\n    [InlineData(1, 2)]\n    [InlineData(2, 4)]\n    public void Doubles(int value, int twice) => Assert.Equal(twice, value * 2);\n\n" +
            "    [Fact(Skip = \"later\")]\n    public void Not_yet() { }\n}\n");
        return made;
    }

    protected string Source => Path.Combine(PathNames.Canonical(Folder), "SumTests.cs");

    private readonly List<string> folders = [];

    public void Dispose()
    {
        if (taken is not null)
        {
            TestFolders.Delete(taken);
        }
        foreach (string made in folders)
        {
            TestFolders.Delete(made);
        }
    }

    /// <summary>The window a person uses, as the app makes it: one that keeps its state, here in the test's own folder; with
    /// no C# language server, as <see cref="Open"/>.</summary>
    protected static MainWindow Keeping(string settings, string open)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(open);
        Ui.Settle();
        Tree(window);
        return window;
    }

    /// <summary>A control of the Unit Tests window's toolbar, by the tip it shows.</summary>
    protected static T ToolbarControl<T>(MainWindow window, string tip) where T : Control =>
        window.BottomPanel.Tests.GetVisualDescendants().OfType<T>().FirstOrDefault(c => ToolTip.GetTip(c) is string text && text.StartsWith(tip, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"The Unit Tests window's toolbar has no {tip}");

    protected static ToggleButton Filter(MainWindow window, string tests) => ToolbarControl<ToggleButton>(window, $"Filter {tests}");

    /// <summary>How many tests an outcome's filter says have it.</summary>
    protected static string Count(MainWindow window, string tests) => Filter(window, tests).GetVisualDescendants().OfType<TextBlock>().Single().Text!;

    /// <summary>The tests the tree shows: data rows, and methods without them.</summary>
    protected static int ShownTests(MainWindow window) =>
        window.Tests.Tree.Rows.Count(r => r.Kind == TestNodeKind.Row || r is { Kind: TestNodeKind.Method, HasChildren: false });

    /// <summary>An action's title as the window's menus and buttons name it.</summary>
    protected static string Titled(MainWindow window, string action) => window.Actions[action]!.Title.Shown;

    /// <summary>Chooses an item of the toolbar's Group By menu.</summary>
    protected static void GroupBy(MainWindow window, string item)
    {
        Ui.Click(ToolbarControl<Button>(window, Passenger.App.ToolWindows.ToolWindowWords.GroupBy.Shown));
        Ui.Choose(window.BottomPanel.Tests.OpenMenu, item);
    }

    protected string NewFolder()
    {
        string made = PathNames.Canonical(TestFolders.Create("tests-"));
        folders.Add(made);
        return made;
    }

    protected static string TestProject(string frameworks) =>
        "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n" +
        (frameworks.Contains(';', StringComparison.Ordinal)
            ? $"    <TestFrameworks>{frameworks}</TestFrameworks>\n    <TargetFrameworks>$(TestFrameworks)</TargetFrameworks>\n"
            : $"    <TargetFramework>{frameworks}</TargetFramework>\n") +
        "    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n" +
        $"  <ItemGroup>\n    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n    <PackageReference Include=\"xunit\" Version=\"{TestPackages.XunitTwo}\" />\n" +
        $"    <PackageReference Include=\"xunit.runner.visualstudio\" Version=\"{TestPackages.XunitTwoRunner}\" />\n  </ItemGroup>\n</Project>\n";

    /// <summary>Writes a folder of two solutions apart, One and Two, each a library and a test project referencing it: One's
    /// Lib.Tests has DoublerTests.Doubles_two, Two's Other.Tests has HalverTests.Halves_two. The test projects, to restore.</summary>
    public static string[] WriteTwoSolutions(string folder) =>
        [WriteSolution(folder, "One", "Lib", "Doubler", "Twice(int value) => value * 2", "Doubles_two", "Assert.Equal(4, Doubler.Twice(2))"),
            WriteSolution(folder, "Two", "Other", "Halver", "Half(int value) => value / 2", "Halves_two", "Assert.Equal(1, Halver.Half(2))")];

    private static string WriteSolution(string folder, string solution, string library, string type, string member, string test, string check)
    {
        Write(folder, $"{solution}/{library}/{library}.csproj", TestProjects.Library());
        Write(folder, $"{solution}/{library}/{type}.cs", $"namespace {library};\n\npublic static class {type}\n{{\n    public static int {member};\n}}\n");
        Write(folder, $"{solution}/{library}.Tests/{type}Tests.cs",
            $"using Xunit;\n\nnamespace {library}.Tests;\n\npublic class {type}Tests\n{{\n    [Fact]\n    public void {test}() => {check};\n}}\n");
        Write(folder, $"{solution}/{solution}.slnx", $"<Solution>\n  <Project Path=\"{library}/{library}.csproj\" />\n  <Project Path=\"{library}.Tests/{library}.Tests.csproj\" />\n</Solution>\n");
        return Write(folder, $"{solution}/{library}.Tests/{library}.Tests.csproj",
            TestProject(TestProjects.Framework).With($"  <ItemGroup>\n    <ProjectReference Include=\"../{library}/{library}.csproj\" />\n  </ItemGroup>\n"));
    }

    /// <summary>Holds a run of One's test in <see cref="WriteTwoSolutions"/>'s folder to have built One's projects and none of Two's.</summary>
    public static void BuiltOneAlone(string folder, string run)
    {
        string[] unbuilt = [.. new[] { "One/Lib", "One/Lib.Tests" }.Where(p => !Directory.Exists(Path.Combine(folder, p, "bin")))];
        Assert.True(unbuilt.Length == 0, $"{run} did not build {string.Join(", ", unbuilt)}, which its test needs");
        string[] built = [.. new[] { "Two/Other", "Two/Other.Tests" }.Where(p => Directory.Exists(Path.Combine(folder, p, "bin")))];
        Assert.True(built.Length == 0,
            $"{run} built {string.Join(", ", built)} of the other solution, which its test does not reference: in a folder of many solutions a run of one test waits for every project's build");
    }

    /// <summary>A test project of another framework's packages, never restored here.</summary>
    protected static string PackagesProject(params string[] packages) =>
        $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n  <ItemGroup>\n" +
        $"    <PackageReference Include=\"Microsoft.NET.Test.Sdk\" Version=\"{TestPackages.TestSdk}\" />\n" +
        string.Concat(packages.Select(p => $"    <PackageReference Include=\"{p}\" Version=\"*\" />\n")) + "  </ItemGroup>\n</Project>\n";

    /// <summary>The Unit Tests window's rows as a person reads them, indented by depth.</summary>
    protected static List<string> Shown(MainWindow window) => [.. window.Tests.Tree.Rows.Select(r => new string(' ', r.Depth * 2) + r.Name)];

    /// <summary>The Unit Tests window's rows as <see cref="Shown"/>, each group's and class's with the count its row draws
    /// beside its name, each scrolled to.</summary>
    protected static List<string> Counted(MainWindow window)
    {
        ListBox tree = Tree(window);
        List<string> rows = [];
        foreach (TestNode row in window.Tests.Tree.Rows.ToList())
        {
            string name = new string(' ', row.Depth * 2) + row.Name;
            if (row.Kind is TestNodeKind.Method or TestNodeKind.Row)
            {
                rows.Add(name);
                continue;
            }
            tree.ScrollIntoView(row);
            Ui.Settle();
            string? count = tree.ContainerFromItem(row)?.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)
                .FirstOrDefault(t => t is not null && (t.EndsWith(" test", StringComparison.Ordinal) || t.EndsWith(" tests", StringComparison.Ordinal)));
            rows.Add($"{name}: {count ?? "no count"}");
        }
        return rows;
    }

    /// <summary>The words the Unit Tests window shows.</summary>
    protected static List<string?> ShownTexts(MainWindow window) =>
        [.. window.BottomPanel.Tests.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)];

    protected static string Text(CodeEditor editor) => editor.Document.Snapshot.ToString();

    protected static string Write(string root, string relative, string text) => TestFolders.Write(root, relative, text);

    protected static ListBox Tree(MainWindow window)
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

    /// <summary>The editor's menu at the caret: its items that run a test.</summary>
    protected static List<string> TestItems(MainWindow window)
    {
        window.EditorArea.CodeEditor.RequestContextMenu();
        Ui.Settle();
        Avalonia.Controls.ContextMenu menu = window.OpenContextMenu ?? throw new InvalidOperationException("The editor's menu did not open");
        List<string> items = [.. menu.Items.OfType<Avalonia.Controls.MenuItem>().Select(i => i.Header as string ?? string.Empty)
            .Where(h => h.StartsWith("Run '", StringComparison.Ordinal) || h.StartsWith("Debug '", StringComparison.Ordinal))];
        menu.Close();
        Ui.Settle();
        return items;
    }

    /// <summary>The menu a click on the run icon beside a line of a file opens, the file opened first.</summary>
    protected static MenuItem[] TestMarkMenu(MainWindow window, string path, string line)
    {
        window.OpenFile(path);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        int at = Array.IndexOf(document.Text.Snapshot.ToString().Split('\n'), line);
        Assert.True(at >= 0, $"{Path.GetFileName(path)} has no line '{line}'");
        Ui.WaitFor(() => document.TestMarks.Any(m => m.Line == at),
            () => $"the run icon beside {line.Trim()} in {Path.GetFileName(path)}; it has icons on lines [{string.Join(", ", document.TestMarks.Select(m => m.Line))}]");
        CodeEditor shown = window.EditorArea.CodeEditor;
        double x = Enumerable.Range(0, 400).First(x => shown.IsOnGutterColumn(shown.Gutter!.Marks, new Point(x, 0))) + 3;
        Ui.Click(shown, new Point(x, shown.PointOf(document.Text.Snapshot.GetLineStart(at)).Y + (shown.LineHeight / 2)));
        return [.. Assert.IsType<MenuFlyout>(window.TestMarkMenu).Items.OfType<MenuItem>()];
    }

    /// <summary>The Unit Tests window's Stop, on its toolbar.</summary>
    protected static Button StopButton(MainWindow window) =>
        window.BottomPanel.Tests.GetVisualDescendants().OfType<Button>().Single(b => ActionButtons.GetAction(b) == AppActions.StopTests);

    /// <summary>A window on the test's Sums.Tests with its tests' file open, the C# language server started only where a test
    /// asks it something (Hot Reload): finding, running and debugging tests ask nothing of it.</summary>
    protected MainWindow Open(bool languageServer = false) => Open(Folder, languageServer);

    protected internal static MainWindow Open(string folder, bool languageServer = false)
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: languageServer);
        window.OpenFile(Path.Combine(PathNames.Canonical(folder), "SumTests.cs"));
        Ui.Settle();
        return window;
    }

    protected string Write(string relative, string text) => TestFolders.Write(PathNames.Canonical(Folder), relative, text);
}
