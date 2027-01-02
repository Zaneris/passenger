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

/// <summary>Runs under dotnet watch, and Hot Reload's saves one after another: each save reaches the program, and one
/// that ends it or doesn't build is waited out, saying so.</summary>
public sealed class DotnetWatchRunTests : BuildRunRig<DotnetWatchRunTests>
{
    public DotnetWatchRunTests(RestoredFolders folders)
        : base(folders)
    {
    }

    private DotnetWatchRunTests(RestoredFolders folders, string preRestored)
        : base(folders, preRestored)
    {
    }

    private protected override DotnetWatchRunTests Another(string? preRestored = null) => preRestored is null ? new(folders) : new(folders, preRestored);

    /// <summary>Under dotnet watch a program that ends or whose build fails is said to wait for a change that builds,
    /// each save reaches the program alone however long it takes, what dotnet watch says of the program's own writes is
    /// left out of the Run window, and a web project's browser opens once through the window, as one flow, each step in
    /// an instance of its own.</summary>
    [AvaloniaFact]
    public void Hot_Reload_and_dotnet_watch_follow_each_save_and_wait_for_a_change_that_builds()
    {
        folders.Expect(4);
        string siteFolder = TestFolders.Create("build-site-");
        try
        {
            RestoreParallel(WriteHelloAndSiteSolution(siteFolder));
            Flow.StepApart("a program under dotnet watch that ends on a deleted method is said to wait for a change and a save or rerun starts it again", () => new DotnetWatchRunTests(folders), t => t.A_program_under_dotnet_watch_that_ends_on_a_deleted_method_is_said_to_wait_for_a_change_and_a_save_or_rerun_starts_it_again());
            Flow.StepApart("a program under dotnet watch whose build fails is said to wait for a change naming the error and a change that builds runs it", () => new DotnetWatchRunTests(folders), t => t.A_program_under_dotnet_watch_whose_build_fails_is_said_to_wait_for_a_change_naming_the_error_and_a_change_that_builds_runs_it());
            Flow.StepApart("with hot reload edits saved one after another each reach the program heard as their files change alone however long a save takes", () => new DotnetWatchRunTests(folders), t => t.With_hot_reload_edits_saved_one_after_another_each_reach_the_program_heard_as_their_files_change_alone_however_long_a_save_takes());
            Flow.StepApart("under dotnet watch a program writing a log in its folder leaves no report of it in the run window but a note while a code change still shows", () => new DotnetWatchRunTests(folders), t => t.Under_dotnet_watch_a_program_writing_a_log_in_its_folder_leaves_no_report_of_it_in_the_run_window_but_a_note_while_a_code_change_still_shows());
            Flow.StepApart("Under hot reload a web project whose profile launches the browser opens it once through the window and never through dotnet watch", () => new DotnetWatchRunTests(folders, siteFolder), t => t.Under_hot_reload_a_web_project_whose_profile_launches_the_browser_opens_it_once_through_the_window_and_never_through_dotnet_watch(preRestored: true));
        }
        finally
        {
            TestFolders.Delete(siteFolder);
        }
    }

    /// <summary>Edits saved one after another into a program under dotnet watch, each save's temporary file kept a second
    /// before it takes the file's place, as a loaded machine's disk keeps it, longer than dotnet watch gathers what changed
    /// before it acts: each edit reaches the program, saved by Save or by Apply Hot Reload Changes, which the status bar
    /// says applied, and dotnet watch hears each save as its file's change alone, never as a file added to the project,
    /// which would have it load the projects again and say an edit saved meanwhile had no changes to apply.</summary>
    private void With_hot_reload_edits_saved_one_after_another_each_reach_the_program_heard_as_their_files_change_alone_however_long_a_save_takes()
    {
        Write("src/Hello/Program.cs", """
            while (true)
            {
                Console.WriteLine(Talk.Say());
                Thread.Sleep(200);
            }

            static class Talk
            {
                public static string Say() => "said 0";
            }

            """);
        string folder = PathNames.Canonical(Folder);
        System.Collections.Concurrent.ConcurrentQueue<string> held = new();
        void Slow(string temporary)
        {
            if (PathNames.IsUnder(temporary, folder))
            {
                held.Enqueue(Path.GetFileName(temporary));
                Ui.Stall(TimeSpan.FromSeconds(1), "a save's temporary file kept as a loaded machine's disk keeps it, past the 200 ms dotnet watch gathers changes in");
            }
        }
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { HotReload = true });
        // dotnet watch's words as the runner hears them, each stream's lines whole, where the program's line may split one in the Run window.
        List<string> lines = [];
        void OnLine(object? sender, string line) => lines.Add(line);
        FileText.Placing += Slow;
        window.Runner.Line += OnLine;
        try
        {
            window.OpenFile(Path.Combine(Folder, "src", "Hello", "Program.cs"));
            Ui.Settle();
            window.Perform(AppActions.RunProgram);
            WaitWatched(window, () => Output(window).Contains("said 0", StringComparison.Ordinal) && Output(window).Contains("Waiting for changes", StringComparison.Ordinal),
                "the program to run under dotnet watch", TimeSpan.FromMinutes(2));
            int watching = lines.FindIndex(line => line.StartsWith("dotnet watch", StringComparison.Ordinal) && line.Contains("Waiting for changes", StringComparison.Ordinal));
            Assert.True(watching >= 0, $"dotnet watch's word that it waits for changes was never heard whole: [{string.Join(" | ", lines)}]");
            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;

            for (int edit = 1; edit <= 4; edit++)
            {
                string before = $"said {edit - 1}";
                string after = $"said {edit}";
                int at = program.Text.Snapshot.ToString().IndexOf(before, StringComparison.Ordinal);
                window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, before.Length, after)]);
                if (edit < 4)
                {
                    window.Perform(AppActions.Save);
                    WaitWatched(window, () => Output(window).Contains(after, StringComparison.Ordinal), $"edit {edit}, saved, to reach the program", TimeSpan.FromMinutes(1));
                }
                else
                {
                    Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
                    WaitWatched(window, () => Output(window).Contains(after, StringComparison.Ordinal) && window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null
                        && window.Status?.Contains("dotnet watch applied the changes", StringComparison.Ordinal) == true,
                        "the edit Apply Hot Reload Changes saved to reach the program and the status bar to say dotnet watch applied it", TimeSpan.FromMinutes(1));
                }
            }

            Assert.True(held.Count >= 4, $"{held.Count} saves held their temporary file, of the 4 made");
            string[] heard = [.. lines.Skip(watching).Where(line => line.StartsWith("dotnet watch", StringComparison.Ordinal))];
            string[] more = [.. heard.Where(line => held.Any(name => line.Contains(name, StringComparison.Ordinal))
                || line.Contains(" added: ", StringComparison.Ordinal) || line.Contains(" deleted: ", StringComparison.Ordinal)
                || line.Contains("Loading projects", StringComparison.Ordinal) || line.Contains("No managed code changes", StringComparison.Ordinal))];
            Assert.True(more.Length == 0, "dotnet watch heard a save as more than its file's change, a file added loading the projects again, so an edit saved "
                + $"meanwhile is said to have no changes to apply:\n{string.Join("\n", heard)}");
            Assert.True(heard.Count(line => line.Contains("changes applied", StringComparison.Ordinal)) == 4,
                $"dotnet watch should have applied each of the 4 edits once:\n{string.Join("\n", heard)}");
        }
        finally
        {
            FileText.Placing -= Slow;
            window.Runner.Line -= OnLine;
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
            window.Close();
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
        }
    }

    /// <summary>A program under dotnet watch writing a log of an earlier run on, every 100 ms, in its project folder, as a
    /// file logger does, which dotnet watch reports as a file updated with no code changes to apply: the Run window shows
    /// none of those reports, which drew it again for as long as the program wrote, but says once that writes changing no
    /// code are not listed; then an edit saved, which dotnet watch applies, still shows its report of the file and the
    /// changes applied.</summary>
    private void Under_dotnet_watch_a_program_writing_a_log_in_its_folder_leaves_no_report_of_it_in_the_run_window_but_a_note_while_a_code_change_still_shows()
    {
        // Beside the project's code, whose folder dotnet watch watches whatever kind of project it is.
        string logs = Path.Combine(Folder, "src", "Hello", "logs");
        string log = Path.Combine(logs, "app.log");
        string stop = Path.Combine(Folder, "stop");
        Write("src/Hello/Program.cs", $$"""
            bool said = false;
            for (int written = 0; ; written++)
            {
                if (!File.Exists(@"{{stop}}"))
                {
                    File.AppendAllText(@"{{log}}", $"line {written}\n");
                }
                else if (!said)
                {
                    said = true;
                    Console.WriteLine("logs written");
                }
                if (written % 5 == 0)
                {
                    Console.WriteLine(Talk.Say());
                }
                Thread.Sleep(100);
            }

            static class Talk
            {
                public static string Say() => "said 0";
            }

            """);
        // Moved in with its folder: macOS can call a file made here just made for minutes while it is written without rest.
        Write("src/Hello/made/app.log", "an earlier run\n");
        Directory.Move(Path.Combine(Folder, "src", "Hello", "made"), logs);
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { HotReload = true });
        // What dotnet watch writes as it writes it, before the console passes over anything.
        List<string> written = [];
        void OnOutput(object? sender, Passenger.App.Run.ProcessOutput line) => written.Add(line.Text);
        window.Runner.OutputLine += OnOutput;
        try
        {
            window.OpenFile(Path.Combine(Folder, "src", "Hello", "Program.cs"));
            Ui.Settle();
            window.Perform(AppActions.RunProgram);
            // The IDE is seldom quiet while a program writes in its folder without pause, so this waits with the window running.
            Ui.PumpUntil(() => Pairs(written) >= 3, "dotnet watch to report three of the log's writes as a file updated with no code changes to apply", TimeSpan.FromMinutes(2));
            File.WriteAllText(stop, string.Empty);
            WaitWatched(window, () => Output(window).Contains("logs written", StringComparison.Ordinal), "the program to stop writing its log", TimeSpan.FromMinutes(1));
            Ui.Settle();
            int reported = Pairs(written);
            TestContext.Current.TestOutputHelper?.WriteLine($"dotnet watch reported {reported} of the log's writes as a file updated with no code changes to apply");
            string[] shown = Output(window).Split('\n');
            string[] updates = [.. shown.Where(line => line.Contains("File updated: ", StringComparison.Ordinal) && line.Contains("app.log", StringComparison.Ordinal))];
            Assert.True(updates.Length == 0 && Pairs(shown) == 0,
                $"the Run window lists {updates.Length} of dotnet watch's reports of the log's writes, of the {reported} it made, drawn again at each:\n{Output(window)}");
            string note = Passenger.App.Run.LaunchWords.WatchedWritesUnlisted.Shown;
            Assert.True(shown.Count(line => line == note) == 1, $"the Run window should say once that writes changing no code are not listed:\n{Output(window)}");

            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;
            int at = program.Text.Snapshot.ToString().IndexOf("said 0", StringComparison.Ordinal);
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, "said 0".Length, "said 1")]);
            window.Perform(AppActions.Save);
            WaitWatched(window, () => Output(window).Contains("said 1", StringComparison.Ordinal) && Output(window).Contains("changes applied", StringComparison.Ordinal),
                "the edit saved to reach the program and dotnet watch to say it applied it", TimeSpan.FromMinutes(1));
            Assert.True(Output(window).Split('\n').Any(line => line.Contains("File updated: ", StringComparison.Ordinal) && line.Contains("Program.cs", StringComparison.Ordinal)),
                $"dotnet watch's report of the code it applied should still show:\n{Output(window)}");
        }
        finally
        {
            window.Runner.OutputLine -= OnOutput;
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
            window.Close();
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
        }

        // dotnet watch's lines saying the log was updated, each followed by its next saying nothing was applied.
        static int Pairs(IReadOnlyList<string> lines)
        {
            string[] watch = [.. lines.Where(line => line.StartsWith("dotnet watch", StringComparison.Ordinal))];
            return Enumerable.Range(1, Math.Max(0, watch.Length - 1)).Count(at => watch[at - 1].Contains("File updated: ", StringComparison.Ordinal)
                && watch[at - 1].Contains("app.log", StringComparison.Ordinal) && watch[at].Contains("No managed code changes to apply", StringComparison.Ordinal));
        }
    }

    /// <summary>A program under dotnet watch that ends on calling a method whose signature an applied edit changed, as one
    /// does that calls it before dotnet watch has hooked the deleted body: the Apply ends, and the status bar and the Run
    /// window say the program ended and dotnet watch starts it again when a change is saved, the Run window offering Rerun
    /// and Stop; a change Apply Hot Reload Changes saves starts it again, which the status bar says, the Apply ending and the
    /// offer gone; and after a second such end, the Run window's Rerun starts it again.</summary>
    private void A_program_under_dotnet_watch_that_ends_on_a_deleted_method_is_said_to_wait_for_a_change_and_a_save_or_rerun_starts_it_again()
    {
        string started = Path.Combine(Folder, "program.pid");
        string asked = Path.Combine(Folder, "asked");
        // Unhooked, the call of the deleted body ends the program, as a call before dotnet watch's hook does.
        Write("src/Hello/Program.cs", $$"""
            File.WriteAllText(@"{{started}}", Environment.ProcessId.ToString());
            while (true)
            {
                if (File.Exists(@"{{asked}}"))
                {
                    foreach (System.Reflection.FieldInfo hook in {{DeletedBodyHooks}})
                    {
                        hook.SetValue(null, null);
                    }
                    Console.WriteLine(Talk.Later());
                }
                Thread.Sleep(200);
            }

            static class Talk
            {
                public static string Later() => "asked later";
            }

            """);
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { HotReload = true });
        bool ending = false;
        try
        {
            window.OpenFile(Path.Combine(Folder, "src", "Hello", "Program.cs"));
            Ui.Settle();
            window.Perform(AppActions.RunProgram);
            WaitWatched(window, () => Processes.ReadId(started) > 0 && Output(window).Contains("Waiting for changes", StringComparison.Ordinal),
                "the program to run under dotnet watch", TimeSpan.FromMinutes(2));
            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;

            int first = EndOnDeletedMethod("Later() =>", "Later(int times = 1) =>");
            Assert.True(window.Runner.IsRunning, "dotnet watch ended with the program, where it waits for a change");
            Assert.Equal("open the Run window", window.StatusPlace?.Name.English);
            Assert.Null(window.Actions.Work.Of(AppActions.ApplyHotReloadChanges));

            // A change saved by the Apply: dotnet watch builds and starts the program again, and the window says so.
            File.Delete(asked);
            int at = program.Text.Snapshot.ToString().IndexOf("\"asked later\"", StringComparison.Ordinal);
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, "\"asked later\"".Length, "\"saved again\"")]);
            Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
            WaitWatched(window, () => window.Status == "Running Hello again with Hot Reload: a save applies its changes"
                && Processes.ReadId(started) is int again && again > 0 && again != first,
                "dotnet watch to start the program again once a change was saved, and the status bar to say so", TimeSpan.FromMinutes(1));
            Ui.Settle();
            Assert.True(window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, "Apply Hot Reload Changes went on working after dotnet watch had started the program again");
            Assert.Null(window.BottomPanel.Run.Waiting);
            Assert.DoesNotContain(window.BottomPanel.Run.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && b.Content as string == "Rerun");

            // The Run window's Rerun: dotnet watch ended and run again, which starts the program.
            int second = EndOnDeletedMethod("Later(int times = 1) =>", "Later(int times = 1, bool again = true) =>");
            Ui.ClickButton(window.BottomPanel.Run, "Rerun");
            WaitWatched(window, () => window.Runner.IsRunning && Processes.ReadId(started) is int again && again > 0 && again != second
                && Output(window).Contains("Waiting for changes", StringComparison.Ordinal) && window.BottomPanel.Run.Waiting is null,
                "the Run window's Rerun to run the program under dotnet watch again", TimeSpan.FromMinutes(2));
            Assert.Equal("Running Hello with Hot Reload: a save applies its changes", window.Status);

            ending = true;
            AssertEndsWithTheWindow(window, started, "the program dotnet watch started");

            // Changes the method's signature, applies it, and has the program call it: the window says it ended, offering the way on.
            int EndOnDeletedMethod(string before, string after)
            {
                int running = Processes.ReadId(started);
                int place = program.Text.Snapshot.ToString().IndexOf(before, StringComparison.Ordinal);
                window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(place, before.Length, after)]);
                Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
                WaitWatched(window, () => window.Status?.Contains("dotnet watch applied the changes", StringComparison.Ordinal) == true
                    && window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, "the Apply of a changed signature to end with the changes applied");
                Write("asked", "");
                WaitWatched(window, () => window.Status is { } said && said.StartsWith("Hot Reload: Hello ended with exit code ", StringComparison.Ordinal)
                    && said.EndsWith("; dotnet watch starts it again when a change is saved, or Rerun starts it now", StringComparison.Ordinal),
                    "the status bar to say the program ended on the deleted method and dotnet watch waits for a change", TimeSpan.FromMinutes(1));
                Assert.True(Processes.Gone(running), "The program dotnet watch said had ended still runs");
                string? waiting = window.BottomPanel.Run.Waiting;
                Assert.True(waiting is not null && waiting.StartsWith("Hello ended with exit code ", StringComparison.Ordinal)
                    && waiting.EndsWith(": dotnet watch starts it again when a change is saved", StringComparison.Ordinal),
                    $"The Run window should say the program ended and dotnet watch waits for a change; it says \"{waiting}\"");
                string[] offered = [.. window.BottomPanel.Run.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content).OfType<string>()];
                Assert.True(offered.Contains("Rerun") && offered.Contains("Stop"), $"The Run window should offer Rerun and Stop; it offers [{string.Join(", ", offered)}]");
                return running;
            }
        }
        finally
        {
            if (!ending)
            {
                window.Perform(AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
                window.Close();
            }
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
        }
    }

    /// <summary>A program under dotnet watch whose build fails, as it first starts and once it has ended and a change that does
    /// not compile is saved: the status bar names the build's first error, a click choosing it in Problems' Build, and the
    /// Run window says dotnet watch builds it again when a change is saved, offering Stop, the Apply that saved the change
    /// ending on it; a change that builds, saved, has the program run, which the status bar says, the bar and the error
    /// gone.</summary>
    private void A_program_under_dotnet_watch_whose_build_fails_is_said_to_wait_for_a_change_naming_the_error_and_a_change_that_builds_runs_it()
    {
        string started = Path.Combine(Folder, "program.pid");
        string asked = Path.Combine(Folder, "asked");
        // Its second line fails its first build; once it runs, it ends when asked.
        Write("src/Hello/Program.cs", $$"""
            File.WriteAllText(@"{{started}}", Environment.ProcessId.ToString());
            int broken = "not a number";
            while (!File.Exists(@"{{asked}}"))
            {
                Thread.Sleep(200);
            }

            """);
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { HotReload = true });
        bool ending = false;
        try
        {
            window.OpenFile(Path.Combine(Folder, "src", "Hello", "Program.cs"));
            Ui.Settle();
            window.Perform(AppActions.RunProgram);
            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;
            Problem converted = FailsToBuild("CS0029", "Program.cs:2:14", TimeSpan.FromMinutes(2));
            Assert.Equal(0, Processes.ReadId(started));

            // The status bar's words are a link to the error in Problems' Build.
            ProblemsModel problems = window.BottomPanel.Problems;
            problems.Shown = ProblemsTab.File;
            Ui.Click(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "StatusMessage"));
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Problems) && problems.Shown == ProblemsTab.Build && problems.Selected == converted,
                $"A click on \"{window.Status}\" in the status bar showed {(window.DockHost.IsShown(ToolWindowIds.Problems) ? $"Problems' {problems.Shown} tab, {problems.Selected?.Code ?? "nothing"} chosen" : "nothing")}, "
                + "not dotnet watch's build error in Problems' Build");

            // A change that builds, saved by the Apply: dotnet watch builds and starts the program.
            Mend("int broken = \"not a number\";", "Console.WriteLine(\"mended\");");
            WaitWatched(window, () => window.Status == "Running Hello with Hot Reload: a save applies its changes" && Processes.ReadId(started) > 0,
                "dotnet watch to build and start the program once a change that builds was saved, and the status bar to say so", TimeSpan.FromMinutes(1));
            int first = Processes.ReadId(started);
            Mended("CS0029");

            // Ended, it waits for a change; one that does not compile fails the build that would start it again.
            Write("asked", "");
            WaitWatched(window, () => window.Status == "Hot Reload: Hello ended with exit code 0; dotnet watch starts it again when a change is saved, or Rerun starts it now",
                "the status bar to say the program ended and dotnet watch waits for a change", TimeSpan.FromMinutes(1));
            File.Delete(asked);
            Mend("Console.WriteLine(\"mended\");", "Console.WriteLine(Missing);");
            FailsToBuild("CS0103", "Program.cs:2:19", TimeSpan.FromMinutes(1));
            Assert.True(Processes.Gone(first), "The program that ended still runs");
            Assert.True(window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, "Apply Hot Reload Changes went on working after dotnet watch's build of the change had failed");

            Mend("Console.WriteLine(Missing);", "Console.WriteLine(\"mended again\");");
            WaitWatched(window, () => window.Status == "Running Hello again with Hot Reload: a save applies its changes" && Processes.ReadId(started) is int again && again > 0 && again != first,
                "dotnet watch to build and start the program again once a change that builds was saved, and the status bar to say so", TimeSpan.FromMinutes(1));
            Mended("CS0103");

            ending = true;
            AssertEndsWithTheWindow(window, started, "the program dotnet watch started");

            // Waits for dotnet watch's build to fail on the error with this code at this place, and checks what the window says of it.
            Problem FailsToBuild(string code, string where, TimeSpan limit)
            {
                const string later = "dotnet watch builds it again when a change is saved";
                WaitWatched(window, () => window.Status is { } said && said.StartsWith("Hot Reload: Hello's build failed: ", StringComparison.Ordinal)
                    && said.EndsWith($" ({where}); {later}", StringComparison.Ordinal), $"the status bar to name the build's error at {where}", limit);
                Assert.True(window.Runner.IsRunning, "dotnet watch ended with its build, where it waits for a change");
                Problem? error = window.BottomPanel.Problems.Problems.SingleOrDefault(p => p.Code == code);
                Assert.True(error is not null, $"dotnet watch's build failed on {code}, but Problems' Build lists [{string.Join(", ", window.BottomPanel.Problems.Problems.Select(p => $"{p.Code} {p.Where}"))}]");
                Assert.Equal($"Hot Reload: Hello's build failed: {error.Message} ({where}); {later}", window.Status);
                Assert.Equal("see it in Problems, Build", window.StatusPlace?.Name.English);
                window.ShowToolWindow(ToolWindowIds.Run);
                Ui.Settle();
                Assert.Equal($"Hello's build failed with 1 error: {later}", window.BottomPanel.Run.Waiting);
                string[] offered = [.. window.BottomPanel.Run.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content).OfType<string>()];
                Assert.True(offered.Contains("Stop") && !offered.Contains("Rerun"), $"The Run window should offer Stop alone, a start building as it failed; it offers [{string.Join(", ", offered)}]");
                return error;
            }

            // Has Apply Hot Reload Changes save a change of one line.
            void Mend(string before, string after)
            {
                int at = program.Text.Snapshot.ToString().IndexOf(before, StringComparison.Ordinal);
                window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, before.Length, after)]);
                Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
            }

            // Checks that what the build that failed said is gone once a change built.
            void Mended(string code)
            {
                Ui.Settle();
                Assert.True(window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, "Apply Hot Reload Changes went on working after dotnet watch had started the program");
                Assert.Null(window.BottomPanel.Run.Waiting);
                Assert.DoesNotContain(window.BottomPanel.Problems.Problems, p => p.Code == code);
            }
        }
        finally
        {
            if (!ending)
            {
                window.Perform(AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
                window.Close();
            }
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
        }
    }

    /// <summary>Under Run with Hot Reload, a web project whose profile launches the browser opens its launch URL once,
    /// through the window, once it listens; dotnet watch opens none of its own, which would run the program its
    /// DOTNET_WATCH_BROWSER_PATH names: a stand-in here, writing where it was sent.</summary>
    private void Under_hot_reload_a_web_project_whose_profile_launches_the_browser_opens_it_once_through_the_window_and_never_through_dotnet_watch(bool preRestored = false)
    {
        // The port held until the site, started, waits at its gate, outside its project where dotnet watch hears no change.
        using HeldPort held = new();
        int port = held.Port;
        string gate = HeldPort.GateIn(Folder);
        if (!preRestored)
        {
            Write("Sample.slnx", "<Solution>\n  <Project Path=\"src/Hello/Hello.csproj\" />\n  <Project Path=\"src/Site/Site.csproj\" />\n</Solution>\n");
            Write("src/Site/Site.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
            Restore.Run(Path.Combine(Folder, "src", "Site"));
        }
        Write("src/Site/Program.cs", HeldPort.Gated("WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/orders\", () => \"Orders\");\napp.Run();\n"));
        string sent = Path.Combine(Folder, "dotnet-watch-browsed");
        string browser;
        if (OperatingSystem.IsWindows())
        {
            browser = Path.Combine(Folder, "browser.cmd");
            File.WriteAllText(browser, $"@echo off\r\n{TestFolders.RecordsCmd(sent)}\r\n");
        }
        else
        {
            browser = Path.Combine(Folder, "browser");
            File.WriteAllText(browser, $"#!/bin/sh\n{TestFolders.RecordsSh(sent)}\n");
            File.SetUnixFileMode(browser, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        System.Text.Json.Nodes.JsonObject profiles = new()
        {
            ["Browse"] = new System.Text.Json.Nodes.JsonObject
            {
                ["commandName"] = "Project", ["launchBrowser"] = true, ["launchUrl"] = "orders", ["applicationUrl"] = $"http://127.0.0.1:{port}",
                ["environmentVariables"] = new System.Text.Json.Nodes.JsonObject { ["DOTNET_WATCH_BROWSER_PATH"] = browser, [HeldPort.GateVariable] = gate },
            },
        };
        Write("src/Site/Properties/launchSettings.json", new System.Text.Json.Nodes.JsonObject { ["profiles"] = profiles }.ToJsonString());
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { HotReload = true });
        try
        {
            Assert.True(window.SelectConfiguration("Site: Browse"));
            window.Perform(AppActions.RunProgram);
            WaitWatched(window, () => Output(window).Contains(HeldPort.AtGate, StringComparison.Ordinal), "the site to start under dotnet watch", TimeSpan.FromMinutes(3));
            held.LetGo(gate);
            WaitWatched(window, () => window.Browsed.Count > 0, "the browser to open once the site listens under dotnet watch", TimeSpan.FromMinutes(1));
            Uri opened = Assert.Single(window.Browsed);
            Assert.Equal($"http://127.0.0.1:{port}/orders", opened.AbsoluteUri);
            WaitWatched(window, () => Output(window).Contains("Now listening on:", StringComparison.Ordinal) && Output(window).Contains("Waiting for changes", StringComparison.Ordinal),
                "dotnet watch to watch the listening site", TimeSpan.FromMinutes(1));
            Ui.Hold(TimeSpan.FromSeconds(2), "the site listening under dotnet watch, which launches its own browser as the site says it listens");
            Assert.False(File.Exists(sent), $"dotnet watch opened a browser of its own at {(File.Exists(sent) ? File.ReadAllText(sent).Trim() : null)}, beside the window's");
            Assert.Single(window.Browsed);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the site to stop");
            window.Close();
        }
    }
}
