using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Building a solution from the window, with the platform's own shortcuts: its errors arrive in Problems and
/// the Build window where they point, a run whose build fails runs nothing, and the projects chosen in the Explorer
/// build, rebuild and clean on their own.</summary>
public sealed class BuildRunTests : BuildRunRig<BuildRunTests>
{
    public BuildRunTests(RestoredFolders folders)
        : base(folders)
    {
    }

    private BuildRunTests(RestoredFolders folders, string preRestored)
        : base(folders, preRestored)
    {
    }

    private protected override BuildRunTests Another(string? preRestored = null) => preRestored is null ? new(folders) : new(folders, preRestored);

    private static string WriteHelloAndToolsSolution(string made)
    {
        TestFolders.Write(made, "Sample.slnx", "<Solution>\n  <Folder Name=\"/src/\">\n    <Project Path=\"src/Hello/Hello.csproj\" />\n    <Project Path=\"src/Tools/Tools.csproj\" />\n  </Folder>\n</Solution>\n");
        TestFolders.Write(made, "src/Hello/Hello.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(made, "src/Hello/Program.cs", "Console.WriteLine(\"Hello from the run\");\n");
        TestFolders.Write(made, "src/Tools/Tools.csproj", TestProjects.Library());
        TestFolders.Write(made, "src/Tools/Tool.cs", "public static class Tool\n{\n    public static int Count => \"none\";\n}\n");
        return Path.Combine(made, "Sample.slnx");
    }

    /// <summary>The gate's checks of solutions opened by name and build errors in Problems and the Build window, as one
    /// flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_solutions_and_build_errors_hold_as_one_flow()
    {
        folders.Expect(2);
        StepApart("a solution opened by name opens that one shows its projects framework unloads it and its design time build leaves the apphost", t => t.A_solution_opened_by_name_opens_that_one_shows_its_projects_framework_unloads_it_and_its_design_time_build_leaves_the_apphost());
        StepApart("a build error is listed in problems and a link from the build window and a run whose build fails runs nothing", t => t.A_build_error_is_listed_in_problems_and_a_link_from_the_build_window_and_a_run_whose_build_fails_runs_nothing());
        StepApart("a build error whose message runs over several lines is one problem showing its first line", t => t.A_build_error_whose_message_runs_over_several_lines_is_one_problem_showing_its_first_line());
    }

    /// <summary>The gate's checks of chosen projects built alone and the Build window's opening settings, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_selected_builds_and_build_window_hold_as_one_flow()
    {
        folders.Expect(1);
        string toolsFolder = TestFolders.Create("build-tools-");
        try
        {
            RestoreParallel(WriteHelloAndToolsSolution(toolsFolder));

            StepApart("the projects chosen in the explorer build rebuild and clean on their own", toolsFolder, t => t.The_projects_chosen_in_the_explorer_build_rebuild_and_clean_on_their_own(preRestored: true));
            StepApart("Build opens the build window as it starts and its end brings it forward as settings say", t => t.Build_opens_the_build_window_as_it_starts_and_its_end_brings_it_forward_as_settings_say());
        }
        finally
        {
            TestFolders.Delete(toolsFolder);
        }
    }

    /// <summary>A solution opened by name among the folder's several, its project's framework set by the repository,
    /// built before: the window opens that solution and keeps it as it reads it again; the project shows its framework,
    /// unloaded is dimmed and leaves the run configurations until reloaded; and the project host's design-time build of
    /// it writes no apphost, which the SDK makes (and on macOS signs) in Compile's dependencies once the assembly is
    /// there, so a build begun beside it could have both make and sign that one file at once.</summary>
    private void A_solution_opened_by_name_opens_that_one_shows_its_projects_framework_unloads_it_and_its_design_time_build_leaves_the_apphost()
    {
        Write("Zebra.slnx", "<Solution>\n  <Folder Name=\"/src/\">\n    <Project Path=\"src/Hello/Hello.csproj\" />\n  </Folder>\n</Solution>\n");
        Write("Directory.Build.props", $"<Project>\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        Write("src/Hello/Hello.csproj",
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n</Project>\n");
        string project = Path.Combine(Folder, "src", "Hello");
        Passenger.Core.ChildResult built = Ui.Await(Waiting.Apart(() => Passenger.Core.ChildProcesses.RunAsync(
            Passenger.Core.ChildProcesses.DotnetCommand(["build", Path.Combine(project, "Hello.csproj"), "-nologo"]), limit: Restore.Limit)), "the program's build before the test", Restore.Limit + TestFolders.Spare);
        Assert.True(built.Succeeded, $"The program did not build before the test:\n{built.Output}{built.Error}");
        string apphost = Path.Combine(project, "obj", "Debug", TestProjects.Framework, OperatingSystem.IsWindows() ? "apphost.exe" : "apphost");
        Assert.True(File.Exists(apphost), $"The build made no apphost at {apphost}");
        File.Delete(apphost);

        MainWindow window = Ui.OpenFolder(Path.Combine(Folder, "Zebra.slnx"));
        try
        {
            Assert.Equal("Zebra", window.Solution?.Name);
            Assert.Equal(PathNames.Canonical(Path.Combine(Folder, "Zebra.slnx")), window.CSharpService?.Session?.Solution);
            Ui.WaitFor(() => window.CSharpService?.Session is { IsLoaded: true }, "the language server to load the program's design-time build", TimeSpan.FromMinutes(2));
            Assert.False(File.Exists(apphost), "The design-time build made the program's apphost, which the build makes (and on macOS signs) beside it");
            window.ReloadSolution();
            Assert.Equal("Zebra", window.Solution?.Name);

            ExplorerTree tree = window.ExplorerView.Tree;
            tree.Expand(Assert.Single(tree.Rows, r => r.Kind == NodeKind.SolutionFolder && r.Name == "src"));
            ExplorerNode loaded = Assert.Single(tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Hello");
            Assert.Equal(TestProjects.Framework, loaded.Detail?.English);
            string hello = loaded.Path!;
            Assert.Equal(["Hello"], window.Configurations.Select(c => c.Name));

            window.SetUnloaded(hello, unloaded: true);
            ExplorerNode unloaded = Assert.Single(tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Hello");
            Assert.Equal("(unloaded)", unloaded.Detail?.English);
            Assert.True(unloaded.IsDimmed);
            Assert.False(unloaded.HasChildren);
            Assert.Empty(window.Configurations);
            window.Perform(AppActions.Build);
            Assert.Equal("Nothing to build: every project is unloaded", window.Status);

            window.SetUnloaded(hello, unloaded: false);
            Assert.Equal(["Hello"], window.Configurations.Select(c => c.Name));
            Assert.Equal(TestProjects.Framework, Assert.Single(tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Hello").Detail?.English);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>One program with a compiler's error, in a folder named as Finder and Explorer name a copy, built once: its error
    /// listed in Problems at its file and line, the status bar's word a link there, the Build window's line of it a link to
    /// its file, line and column; and Run, whose build fails on it too, brings the Build window forward with it and runs
    /// nothing.</summary>
    private void A_build_error_is_listed_in_problems_and_a_link_from_the_build_window_and_a_run_whose_build_fails_runs_nothing()
    {
        string shop = Path.Combine(TestFolders.Create("build-error-"), "Shop (copy)");
        TestFolders.Write(shop, "Shop.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(shop, "Program.cs", "Console.WriteLine(\"Hello\");\nint count = \"three\";\n");
        string program = PathNames.Canonical(Path.Combine(shop, "Program.cs"));
        MainWindow window = Ui.OpenFolder(shop, languageServer: false);
        Ui.Press(window, Ui.Shortcut(AppActions.Build));
        Ui.Settle();
        Assert.False(window.IsBuilding);
        Problem? problem = window.BottomPanel.Problems.Problems.SingleOrDefault(p => p.Code == "CS0029");
        Assert.True(problem is not null, $"The build failed but Problems has nothing for its error, listing [{string.Join(", ", window.BottomPanel.Problems.Problems.Select(p => $"{p.Code} {p.Path}"))}]");
        Assert.Equal(ProblemSeverity.Error, problem.Severity);
        Assert.Equal(program, problem.Path);
        Assert.Equal(new TextPosition(1, 12), problem.Position);

        Assert.StartsWith("Build failed: 1 error", window.Status, StringComparison.Ordinal);
        ProblemsModel problems = window.BottomPanel.Problems;
        window.ShowToolWindow(ToolWindowIds.Build);
        problems.Shown = ProblemsTab.File;
        Button said = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "StatusMessage");
        Ui.Click(said);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems) && problems.Shown == ProblemsTab.Build && problems.Selected == problem,
            $"A click on \"{window.Status}\" in the status bar showed {(window.DockHost.IsShown(ToolWindowIds.Problems) ? $"Problems' {problems.Shown} tab, {problems.Selected?.Code ?? "nothing"} chosen" : "nothing")}, "
            + "not the build's error in Problems' Build");

        window.ShowToolWindow(ToolWindowIds.Build);
        Ui.Settle();
        OutputView build = window.BottomPanel.Build;
        string output = build.Document.Snapshot.ToString();
        int error = output.IndexOf("Program.cs(2,13): error CS0029", StringComparison.Ordinal);
        Assert.True(error >= 0, $"The build window has no error at its place:\n{output}");
        Click(window, build.Editor, error);
        Assert.Equal(program, window.EditorArea.Active?.Path);
        Assert.Equal(new TextPosition(1, 12), window.EditorArea.CodeEditor.CaretPosition);

        window.ShowToolWindow(ToolWindowIds.Problems);
        string? refused = Ui.Await(window.RunAsync(), "the run's build", TimeSpan.FromMinutes(2))?.English;
        Assert.StartsWith("Build failed: 1 error", refused, StringComparison.Ordinal);
        Assert.True(window.DockHost.IsShown(ToolWindowIds.Build), "The build before the run failed, but the Build window did not come forward with its error as Rider's does");
        Assert.Contains("Program.cs(2,13): error CS0029", window.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.False(window.Runner.IsRunning);
        Assert.Equal(string.Empty, Output(window));
        window.Close();
    }

    private void A_build_error_whose_message_runs_over_several_lines_is_one_problem_showing_its_first_line()
    {
        // A message of many lines, as XAML compilers' and NuGet's are, the error's beginning with empty ones, as Aspire's do (#3655): MSBuild writes each line as its own.
        Write("src/Hello/Hello.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n" +
            "  <Target Name=\"Unreadable\" BeforeTargets=\"Build\">\n" +
            "    <Warning File=\"Program.cs\" Code=\"NU1608\" Text=\"Detected package version outside of dependency constraint.%0A Hello -&gt; A -&gt; X (&gt;= 2.0)%0A Hello -&gt; X (&gt;= 1.0)\" />\n" +
            "    <Error File=\"Views/Main.axaml\" Code=\"AVLN1001\" Text=\"%0A%0AFile doesn't contain valid XAML: 'Hello' is an unexpected token.%0A   at System.Xml.XmlTextReaderImpl.Throw(Exception e)%0A   at System.Xml.XmlTextReaderImpl.ParseAttributes()\" />\n" +
            "  </Target>\n</Project>\n");
        MainWindow window = Open();
        Ui.Press(window, Ui.Shortcut(AppActions.Build));
        Ui.Settle();
        IReadOnlyList<Problem> problems = window.BottomPanel.Problems.Problems;
        Assert.True(problems.Count(p => p.Severity == ProblemSeverity.Error) == 1,
            $"The compiler's one error should be one problem with its stack trace, not a problem a line; Problems lists [{string.Join(" | ", problems.Select(p => p.Message))}]");
        Problem error = Assert.Single(problems, p => p.Severity == ProblemSeverity.Error);
        Assert.Equal("File doesn't contain valid XAML: 'Hello' is an unexpected token.\n   at System.Xml.XmlTextReaderImpl.Throw(Exception e)\n   at System.Xml.XmlTextReaderImpl.ParseAttributes()", error.Message);
        Problem warning = Assert.Single(problems, p => p.Severity == ProblemSeverity.Warning);
        Assert.Equal("Detected package version outside of dependency constraint.\n Hello -> A -> X (>= 2.0)\n Hello -> X (>= 1.0)", warning.Message);
        Assert.StartsWith("Build failed: 1 error, 1 warning", window.Status, StringComparison.Ordinal);

        // MSBuild writes them to standard output, where the Build window draws each of their lines in its severity's colour.
        OutputView build = window.BottomPanel.Build;
        TextSnapshot text = build.Document.Snapshot;
        string stands = text.GetLineText(build.Editor.CaretPosition.Line);
        Assert.True(stands.Contains("File doesn't contain valid XAML", StringComparison.Ordinal), $"The Build window stands at '{stands}' once the build failed, not at the error's first words");
        IReadOnlyList<SyntaxSpan> colours = build.Editor.Highlighter!.GetSpans(text, 0, text.Length);
        SyntaxSpan[] On(int line) =>
            [.. colours.Where(s => s.Start < text.GetLine(line).Start + text.GetLine(line).Length && s.End > text.GetLine(line).Start && s.Kind != TokenKind.Link)];
        string Drawn() => string.Join("\n", Enumerable.Range(0, text.LineCount).Select(l => $"[{string.Join(",", On(l).Select(s => s.Kind))}] {text.GetLineText(l)}"));
        int[] coloured = [0, 0];
        for (int line = 0; line < text.LineCount; line++)
        {
            string said = text.GetLineText(line);
            TokenKind? severity = said.Contains(": error AVLN1001", StringComparison.Ordinal) ? TokenKind.BuildError
                : said.Contains(": warning NU1608", StringComparison.Ordinal) ? TokenKind.BuildWarning : null;
            SyntaxSpan[] on = On(line);
            bool drawn = severity is { } kind
                ? on.Length > 0 && on.All(s => s.Kind == kind) && on[^1].End == text.GetLine(line).Start + text.GetLine(line).Length
                : on.All(s => s.Kind is not (TokenKind.BuildError or TokenKind.BuildWarning));
            Assert.True(drawn, $"Line {line + 1} of the Build window is drawn in the wrong colours, each line's here:\n{Drawn()}");
            if (severity is { } counted)
            {
                coloured[counted == TokenKind.BuildError ? 0 : 1]++;
            }
        }
        Assert.True(coloured[0] > 0 && coloured[1] > 0, $"The Build window shows no line of the error or the warning:\n{Drawn()}");
        window.Perform(AppActions.ShowProblems);
        window.BottomPanel.Problems.Shown = ProblemsTab.Build;
        Ui.Settle();
        TextBlock[] shown = [.. window.ProblemsWindow.GetVisualDescendants().OfType<TextBlock>()];
        Assert.Contains(shown, t => t.Text == "File doesn't contain valid XAML: 'Hello' is an unexpected token.");
        Assert.DoesNotContain(shown, t => t.Text?.Contains("ParseAttributes", StringComparison.Ordinal) == true);
        window.Close();
    }

    private void The_projects_chosen_in_the_explorer_build_rebuild_and_clean_on_their_own(bool preRestored = false)
    {
        if (!preRestored)
        {
            Write("Sample.slnx", "<Solution>\n  <Folder Name=\"/src/\">\n    <Project Path=\"src/Hello/Hello.csproj\" />\n    <Project Path=\"src/Tools/Tools.csproj\" />\n  </Folder>\n</Solution>\n");
            Write("src/Tools/Tools.csproj", TestProjects.Library());
            Write("src/Tools/Tool.cs", "public static class Tool\n{\n    public static int Count => \"none\";\n}\n");
            Restore.Run(Path.Combine(Folder, "Sample.slnx"));
        }
        string hello = Path.Combine(Folder, "src", "Hello", "bin", "Debug", TestProjects.Framework, "Hello.dll");
        string tools = Path.Combine(Folder, "src", "Tools", "bin", "Debug", TestProjects.Framework, "Tools.dll");
        MainWindow window = Open();
        ExplorerTree tree = window.ExplorerView.Tree;
        tree.Expand(Assert.Single(tree.Rows, r => r.Kind == NodeKind.SolutionFolder && r.Name == "src"));
        Ui.Run(window, AppActions.FocusExplorer);
        window.ExplorerView.Choose(Assert.Single(tree.Rows, r => r.Kind == NodeKind.Project && r.Name == "Hello"));

        window.Perform(AppActions.BuildSelected);
        Ui.WaitFor(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(2));
        Assert.True(window.Status == "Build succeeded", $"The build did not succeed: {Ui.Said(window)}");
        Assert.True(File.Exists(hello), "Build Selected Projects did not build the chosen project");
        Assert.False(File.Exists(tools), "Build Selected Projects built a project that was not chosen");

        window.Perform(AppActions.CleanSelected);
        Ui.WaitFor(() => !window.IsBuilding, "the clean", TimeSpan.FromMinutes(2));
        Assert.Equal("Clean succeeded", window.Status);
        Assert.False(File.Exists(hello), "Clean Selected Projects left the project's output");

        Ui.Run(window, AppActions.FocusExplorer);
        window.ExplorerView.Choose([.. tree.Rows.Where(r => r.Kind == NodeKind.Project)]);
        window.Perform(AppActions.RebuildSelected);
        Ui.WaitFor(() => !window.IsBuilding, "the rebuild", TimeSpan.FromMinutes(2));
        Assert.StartsWith("Rebuild failed: 1 error", window.Status, StringComparison.Ordinal);
        Problem problem = Assert.Single(window.BottomPanel.Problems.Problems, p => p.Code == "CS0029");
        Assert.EndsWith("Tool.cs", problem.Path, StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Settings' Build page: Build opens the Build window as it starts, unless "Open the Build window as a build
    /// starts" is off, and a build's end brings it forward as "Bring the Build window forward as a build ends" says, by
    /// default only with errors; Run's build opens it only with "Open it too for the build before Run, Debug or Profile".</summary>
    private void Build_opens_the_build_window_as_it_starts_and_its_end_brings_it_forward_as_settings_say()
    {
        MainWindow window = Open();
        try
        {
            window.ShowToolWindow(ToolWindowIds.Problems);
            window.Perform(AppActions.Build);
            Assert.True(window.IsBuilding && window.DockHost.IsShown(ToolWindowIds.Build), "Build Solution started without opening the Build window, which Rider's opens by default");
            BuildToEnd(window, "Build succeeded");
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Build), "The Build window Build Solution opened went away as the build ended");

            window.ApplySettings(window.Settings with { OpenBuildWindowOnBuild = false });
            window.ShowToolWindow(ToolWindowIds.Problems);
            window.Perform(AppActions.Build);
            Assert.True(window.IsBuilding && window.DockHost.IsShown(ToolWindowIds.Problems), "With \"Open the Build window as a build starts\" off, Build Solution still opened the Build window");
            BuildToEnd(window, "Build succeeded");
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems), "A build that succeeded brought the Build window forward, which Rider does only for errors by default");
            Write("src/Hello/Program.cs", "Console.WriteLine(\"Hello\");\nint count = \"three\";\n");
            window.Perform(AppActions.Build);
            BuildToEnd(window, "Build failed");
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Build), "A build that failed left the Build window behind the Problems window, where Rider brings it forward with its errors");

            window.ApplySettings(window.Settings with { ShowBuildResults = Passenger.App.Settings.BuildResultsMode.Never });
            window.ShowToolWindow(ToolWindowIds.Problems);
            window.Perform(AppActions.Build);
            BuildToEnd(window, "Build failed");
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems), "With build results shown never, a failed build still brought the Build window forward");

            Write("src/Hello/Program.cs", "Console.WriteLine(\"Hello\");\n");
            window.ApplySettings(window.Settings with { ShowBuildResults = Passenger.App.Settings.BuildResultsMode.Always });
            window.ShowToolWindow(ToolWindowIds.Problems);
            window.Perform(AppActions.Build);
            BuildToEnd(window, "Build succeeded");
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Build), "With build results shown always, a build that succeeded did not bring the Build window forward");

            window.ApplySettings(new Passenger.App.Settings.AppSettings());
            window.ShowToolWindow(ToolWindowIds.Problems);
            // A change for it to build, a run right after the Build that succeeded starting with none.
            Write("src/Hello/Program.cs", "Console.WriteLine(\"Hello, run\");\n");
            window.Perform(AppActions.RunProgram);
            Ui.PumpUntil(() => window.IsBuilding, "the run's build to start", TimeSpan.FromMinutes(1));
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems), "Run's build took the bottom panel, which Rider leaves as it was for a build before a run");
            Assert.StartsWith("Building Hello", window.Status, StringComparison.Ordinal);
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program to finish", TimeSpan.FromMinutes(2));
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Run), "The program ran, but its Run window is not in front");

            window.ApplySettings(window.Settings with { OpenBuildWindowOnImplicitBuild = true });
            window.ShowToolWindow(ToolWindowIds.Problems);
            // A change for it to build, a run of what its last build left starting with none.
            Write("src/Hello/Program.cs", "Console.WriteLine(\"Hello again\");\n");
            window.Perform(AppActions.RunProgram);
            Ui.PumpUntil(() => window.IsBuilding, "the second run's build to start", TimeSpan.FromMinutes(1));
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Build), "With \"Open it too for the build before Run, Debug or Profile\" on, Run's build did not open the Build window");
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the second program to finish", TimeSpan.FromMinutes(2));
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Run), "The program ran after a build in the Build window, but its Run window is not in front");
        }
        finally
        {
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
            window.Close();
        }
    }

    /// <summary>Waits for the build under way to end, and checks what the status bar says of it.</summary>
    private static void BuildToEnd(MainWindow window, string said)
    {
        Ui.WaitFor(() => !window.IsBuilding, "the build", TimeSpan.FromMinutes(2));
        Assert.True(window.Status?.StartsWith(said, StringComparison.Ordinal) == true, $"The build did not end saying \"{said}\": {Ui.Said(window)}");
    }
}
