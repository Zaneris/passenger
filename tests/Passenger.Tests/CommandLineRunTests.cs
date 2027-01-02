using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Passenger started on a folder with <c>--run</c>, as from a shell: once the folder's projects are read, however
/// new the folder is to it, the configuration is run as Run runs it, its build first and its output in the Run window; a
/// name no configuration of the folder has is refused naming those it has, a folder not trusted for that, and nothing runs
/// in its place.</summary>
public sealed class CommandLineRunTests : IClassFixture<RestoredFolders>, IDisposable
{
    private readonly RestoredFolders folders;

    private readonly string folder;

    /// <summary>A folder of one console project, Hello, with no solution, so its project comes only once the walk for it
    /// has landed, restored.</summary>
    public CommandLineRunTests(RestoredFolders folders) => (this.folders, folder) = (folders, folders.Take("command-line-run-", made =>
    {
        TestFolders.Write(made, "Hello.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(made, "Program.cs", "Console.WriteLine(\"Hello from --run\");\n");
        return Path.Combine(made, "Hello.csproj");
    }));

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>A folder opened with --run builds its configuration and runs it in the Run window, and one naming a
    /// configuration the folder lacks or one that cannot build runs nothing, saying why, as one flow, each step the
    /// check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void Run_from_the_command_line_builds_and_runs_a_configuration_or_says_why_not()
    {
        Flow.StepApart("a folder opened with run builds its configuration and runs it in the Run window", () => new CommandLineRunTests(folders), t => t.A_folder_opened_with_run_builds_its_configuration_and_runs_it_in_the_Run_window());
        Flow.StepApart("Run naming a configuration the folder lacks is refused naming those it has and runs nothing", () => new CommandLineRunTests(folders), t => t.Run_naming_a_configuration_the_folder_lacks_is_refused_naming_those_it_has_and_runs_nothing());
        Flow.StepApart("Run of a configuration that cannot build says why in the log and the window and runs nothing", () => new CommandLineRunTests(folders), t => t.Run_of_a_configuration_that_cannot_build_says_why_in_the_log_and_the_window_and_runs_nothing());
        Flow.StepApart("Run of a solution never opened before waits for its projects, the first start's question over it", () => new CommandLineRunTests(folders), t => t.Run_of_a_solution_never_opened_before_waits_for_its_projects_the_first_starts_question_over_it());
        Flow.StepApart("Debug naming a configuration a solution never opened before lacks is refused naming those it has", () => new CommandLineRunTests(folders), t => t.Debug_naming_a_configuration_a_solution_never_opened_before_lacks_is_refused_naming_those_it_has());
        Flow.StepApart("Run in a folder not trusted waits for the answer and runs once trusted, or stays open saying why not", () => new CommandLineRunTests(folders), t => t.Run_in_a_folder_not_trusted_waits_for_the_answer_and_runs_once_trusted_or_stays_open_saying_why_not());
        Flow.StepApart("Run in a folder not trusted that nobody sees is refused for it", () => new CommandLineRunTests(folders), t => t.Run_in_a_folder_not_trusted_that_nobody_sees_is_refused_for_it());
    }

    private void A_folder_opened_with_run_builds_its_configuration_and_runs_it_in_the_Run_window()
    {
        MainWindow window = Start([folder, "--run"]);
        try
        {
            Ui.Launched(window, window.StartedRun, "the run --run started, built first", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), () => $"Hello's run to end: {Ui.Said(window)}", TimeSpan.FromMinutes(1));

            string output = Output(window);
            Assert.True(window.Configuration?.Name == "Hello" && output.Contains("Hello from --run", StringComparison.Ordinal)
                && output.Contains("Process finished with exit code 0.", StringComparison.Ordinal),
                $"--run was to run Hello as Run runs it, its output in the Run window; the configuration is {window.Configuration?.Name} and the Run window shows:\n{output}");
        }
        finally
        {
            window.Close();
        }
    }

    private void Run_naming_a_configuration_the_folder_lacks_is_refused_naming_those_it_has_and_runs_nothing()
    {
        MainWindow window = Start([folder, "--run", "Nope"]);
        try
        {
            Words? refused = Ui.Await(window.StartedRun, "--run Nope's answer, once the folder's projects were read", TimeSpan.FromMinutes(1));
            Ui.Settle();

            string named = Path.GetFileName(PathNames.Canonical(folder));
            Words expected = CommandLineWords.RunNamesNone(Words.Verbatim("--run"), "Nope", named, Plural.Listed([CommandLineWords.Quoted("Hello")]));
            Assert.True(refused?.English == expected.English, $"--run Nope was to be refused naming Hello, the folder's one configuration; it came to: {refused?.English ?? "a run"}");
            UiLanguage german = UiLanguage.Of("de", Passenger.App.Settings.LanguageSetting.Carried)!;
            string? saidInGerman = refused?.In(german);
            Assert.True(saidInGerman == expected.In(german) && saidInGerman != expected.English,
                $"--run Nope's refusal, said on the terminal of a German system, was to read \"{expected.In(german)}\"; it reads: {saidInGerman}");
            Assert.True(!window.IsRunning && !window.IsBuilding && Output(window).Length == 0,
                $"--run Nope ran something in its place: {Ui.Said(window)}\n{Output(window)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A configuration that can't build leaves the window open on its failure, as a person's Run does, its status bar
    /// and Problems saying so, and says why in the log too, its first error named, for whoever started it from a shell or a
    /// script that sees no window: nothing waits in silence for a run that will never come.</summary>
    private void Run_of_a_configuration_that_cannot_build_says_why_in_the_log_and_the_window_and_runs_nothing()
    {
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "manConsole.WriteLine(\"Hello from --run\");\n");
        MainWindow window = Start([folder, "--run", "Hello"]);
        try
        {
            Words? refused = Ui.Await(window.StartedRun, "--run's answer, once its build ended", TimeSpan.FromMinutes(2));
            Ui.Settle();

            Assert.True(refused is null, $"A failed build ends a person's Run with its window open, its errors to fix; --run came to: {refused?.English}");
            string said = window.NotStarted?.English ?? string.Empty;
            Assert.True(said.StartsWith("--run: Hello cannot run: Build failed: 1 error", StringComparison.Ordinal) && said.Contains("Program.cs:1:", StringComparison.Ordinal),
                $"--run was to say the build's failure and its first error; it says: {said}");
            Assert.True(window.Status?.StartsWith("Build failed", StringComparison.Ordinal) == true, $"The window was to say the build failed; its status says: {window.Status}");
            IdeLog.Flush();
            string log = Ui.Shared(IdeLog.PathOf(IdeLog.Ide));
            Assert.True(log.Contains($"Launch: {said}", StringComparison.Ordinal), $"The log was to say why the run never came:\n{log}");
            Assert.True(!window.IsRunning && !Output(window).Contains("Process finished", StringComparison.Ordinal), $"--run ran something with no build: {Output(window)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A solution's own configurations are read, through its project host, before its projects are, so with nothing
    /// kept of the folder its run configurations come later than one's with no solution; and the first start's question of
    /// the theme, over the window meanwhile, holds back no run.</summary>
    private void Run_of_a_solution_never_opened_before_waits_for_its_projects_the_first_starts_question_over_it()
    {
        WriteSolution();
        MainWindow window = Start([folder, "--run", "hello"], firstStart: true);
        try
        {
            Ui.Launched(window, window.StartedRun, "the run --run started in a solution never opened before", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Output(window).Contains("Hello from --run", StringComparison.Ordinal), () => $"Hello's run to write its line: {Ui.Said(window)}\n{Output(window)}", TimeSpan.FromMinutes(1));
            Assert.True(window.FirstStart is not null, "The first start's question went with no answer as --run ran");
        }
        finally
        {
            window.Close();
        }
    }

    private void Debug_naming_a_configuration_a_solution_never_opened_before_lacks_is_refused_naming_those_it_has()
    {
        WriteSolution();
        MainWindow window = Start([folder, "--debug", "Nope"]);
        try
        {
            Words? refused = Ui.Await(window.StartedRun, "--debug Nope's answer, once the solution's projects were read", TimeSpan.FromMinutes(1));
            Words expected = CommandLineWords.RunNamesNone(Words.Verbatim("--debug"), "Nope", Path.GetFileName(PathNames.Canonical(folder)), Plural.Listed([CommandLineWords.Quoted("Hello")]));
            Assert.True(refused?.English == expected.English, $"--debug Nope was to be refused naming Hello, the solution's one configuration; it came to: {refused?.English ?? "a run"}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Asked whether the folder is trusted, a person has not yet said what --run waits for: a yes reads the projects
    /// and runs; a no leaves the window they gave it in open, its status bar saying why nothing ran, where a refusal would
    /// end Passenger.</summary>
    private void Run_in_a_folder_not_trusted_waits_for_the_answer_and_runs_once_trusted_or_stays_open_saying_why_not()
    {
        WriteSolution();
        foreach (bool trusted in (bool[])[false, true])
        {
            using IDisposable asked = WorkspaceTrust.Ask(folder);
            MainWindow window = Start([folder, "--run", "Hello"], seen: true);
            try
            {
                Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
                Assert.True(!window.StartedRun.IsCompleted, "--run gave its answer while the person was still asked whether the folder is trusted");
                Ui.ClickButton(window.AskingTrust!, trusted ? WindowWords.Trust.English : WindowWords.OpenWithoutTrusting.English);
                Words? refused = Ui.Await(window.StartedRun, "--run's answer, once the folder's trust was answered", TimeSpan.FromMinutes(2));
                Assert.True(refused is null, $"--run ended Passenger on the person who had just answered whether the folder is trusted: {refused?.English}");
                if (trusted)
                {
                    Ui.WaitFor(() => Output(window).Contains("Process finished with exit code 0.", StringComparison.Ordinal), () => $"Hello's run to end: {Ui.Said(window)}\n{Output(window)}", TimeSpan.FromMinutes(1));
                    continue;
                }
                Assert.True(window.Status == Refusals.Untrusted.Shown && window.NotStarted?.English == NotTrusted.English && window.IsVisible && Output(window).Length == 0,
                    $"After a no the window was to stay, saying \"{Refusals.Untrusted.Shown}\"; it is {(window.IsVisible ? "open" : "closed")}, saying \"{window.Status}\", its Run window:\n{Output(window)}");
            }
            finally
            {
                window.Close();
            }
        }
    }

    /// <summary>In a window nobody sees nobody answers whether the folder is trusted: --run is refused for that at once, never
    /// as in a folder of no run configuration.</summary>
    private void Run_in_a_folder_not_trusted_that_nobody_sees_is_refused_for_it()
    {
        WriteSolution();
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Start([folder, "--run", "Hello"]);
        try
        {
            Words? refused = Ui.Await(window.StartedRun, "--run's answer in a folder not trusted that nobody sees", TimeSpan.FromMinutes(1));
            Assert.True(refused?.English == NotTrusted.English, $"--run was to come to \"{NotTrusted.English}\"; it came to: {refused?.English ?? "a run"}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Why --run Hello runs nothing in a folder not trusted.</summary>
    private static Words NotTrusted => new ConfigurationStart("Hello", Debug: false).Cannot("Hello", Refusals.Untrusted);

    private void WriteSolution() => TestFolders.Write(folder, "Hello.slnx", "<Solution>\n  <Project Path=\"Hello.csproj\" />\n</Solution>\n");

    /// <summary>A person's window started as Passenger's command line starts it, with no language server, which Run needs none of;
    /// the first start's question over it where asked, and <paramref name="seen"/> where the person is to answer one.</summary>
    private static MainWindow Start(IReadOnlyList<string> args, bool firstStart = false, bool seen = false)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = !seen };
        window.Show();
        if (firstStart)
        {
            window.ShowFirstStart();
        }
        window.Start(LaunchOptions.Parse(args));
        return window;
    }

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();
}
