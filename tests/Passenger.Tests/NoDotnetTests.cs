using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Templates;
using Passenger.App.Testing;
using Passenger.App.Web;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Passenger on a machine where no .NET is found (none where the installers put it, none on the PATH, no
/// DOTNET_ROOT): the banner over the window names what is missing on the Welcome screen and over a C# folder, offering no
/// install and no link, which edits and commits while what needs .NET is refused in the banner's words, an agent told the
/// same; an SDK where no PATH names it is found and named. It changes what Passenger finds and the process's PATH and
/// DOTNET_ROOT, so it runs alone.</summary>
[Collection(ProcessAlone.Name)]
[AboutMacOS]
public sealed class NoDotnetTests : IAsyncDisposable
{
    private static readonly string DotnetName = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

    /// <summary>The machine's own .NET, read before any test hides it.</summary>
    private static readonly string Machine = Dotnet.Root();

    /// <summary>The .NET the test projects target ("10.0"), whose SDK the stand-in archive carries.</summary>
    private static readonly string Channel = TestProjects.Framework["net".Length..];

    private readonly string folder = PathNames.Canonical(TestFolders.Create("no-dotnet-"));
    private readonly string? path = Environment.GetEnvironmentVariable("PATH");
    private readonly string? root = Environment.GetEnvironmentVariable(RuntimeVariables.Root);
    private readonly string? zdotdir = Environment.GetEnvironmentVariable("ZDOTDIR");

    /// <summary>A .NET installation's folder of the test's own, the one Passenger is told to use.</summary>
    private string Installs => Path.Combine(folder, "user-dotnet");

    private readonly string? shellHome = ShellPath.HomeStandIn;

    private string Home => Path.Combine(folder, "home");

    public NoDotnetTests()
    {
        Directory.CreateDirectory(Home);
        Dotnet.PlacesStandIn = [Path.Combine(folder, "nowhere", DotnetName)];
        ShellPath.HomeStandIn = Home;
        ShellPath.UserStandIn = [];
        OwnEnvironment.Set("ZDOTDIR", Home);
        OwnEnvironment.Set("PATH", string.Join(Path.PathSeparator, (path ?? string.Empty).Split(Path.PathSeparator)
            .Where(at => at.Length > 0).Select(WithoutDotnet).OfType<string>()));
        OwnEnvironment.Set(RuntimeVariables.Root, null);
        Dotnet.ForgetSdks();
    }

    /// <summary>A folder of the PATH as the test's PATH has it: as it is where it holds no dotnet; where it does, on macOS and
    /// Linux (whose /usr/bin may link dotnet beside git) a folder of the test's linking each of its other programs, and on
    /// Windows, where .NET's folder holds .NET alone, none.</summary>
    private string? WithoutDotnet(string at, int place)
    {
        if (!File.Exists(Path.Combine(at, DotnetName)))
        {
            return at;
        }
        if (OperatingSystem.IsWindows())
        {
            return null;
        }
        string kept = Directory.CreateDirectory(Path.Combine(folder, "path-without-dotnet", place.ToString(System.Globalization.CultureInfo.InvariantCulture))).FullName;
        foreach (string program in Directory.EnumerateFileSystemEntries(at).Where(p => Path.GetFileName(p) != DotnetName))
        {
            File.CreateSymbolicLink(Path.Combine(kept, Path.GetFileName(program)), program);
        }
        return kept;
    }

    public async ValueTask DisposeAsync()
    {
        Dotnet.PlacesStandIn = null;
        ShellPath.HomeStandIn = shellHome;
        ShellPath.UserStandIn = null;
        OwnEnvironment.Set("PATH", path);
        OwnEnvironment.Set(RuntimeVariables.Root, root);
        OwnEnvironment.Set("ZDOTDIR", zdotdir);
        Dotnet.ForgetSdks();
        // A host on the test's SDK would be the one a later folder taking that version is given.
        await ProjectHosts.EndUnderAsync(folder);
        TestFolders.Delete(folder);
    }

    /// <summary>With no dotnet the Welcome screen, a C# folder and a loose file name what each lacks, offering no install
    /// and no link, refusing what needs it, still editing and committing, a GDScript game's tests asking none of it, as one
    /// flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public async Task With_no_dotnet_the_window_says_so_and_refuses_only_what_needs_it()
    {
        await Flow.StepApartAsync<NoDotnetTests>("with no dotnet the Welcome screen names it its New Solution refusing in those words with no install or link", t =>
        {
            t.With_no_dotnet_the_Welcome_screen_names_it_its_New_Solution_refusing_in_those_words_with_no_install_or_link();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("with no dotnet found and the login shells environment unread the window says so and never that none is installed", t =>
        {
            t.With_no_dotnet_found_and_the_login_shells_environment_unread_the_window_says_so_and_never_that_none_is_installed();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("a csharp folder with no dotnet names it refuses what needs it in those words to the person and an agent and still edits and commits", t =>
        {
            t.A_csharp_folder_with_no_dotnet_names_it_refuses_what_needs_it_in_those_words_to_the_person_and_an_agent_and_still_edits_and_commits();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("a GDScript only games tests ask no dotnet of their actions", t =>
        {
            t.A_GDScript_only_games_tests_ask_no_dotnet_of_their_actions();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("a loose csharp file with no dotnet has the banner say it knows no framework types and why", t =>
        {
            t.A_loose_csharp_file_with_no_dotnet_has_the_banner_say_it_knows_no_framework_types_and_why();
            return Task.CompletedTask;
        });
    }

    /// <summary>The installation Passenger was told to use comes before its own, goes first on the PATH once, and one
    /// in the home folder no PATH names is found and added, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public async Task The_dotnet_used_is_the_one_named_and_goes_first_on_the_PATH()
    {
        await Flow.StepApartAsync<NoDotnetTests>("the installation Passenger was told to use comes before the dotnet running it", t =>
        {
            t.The_installation_Passenger_was_told_to_use_comes_before_the_dotnet_running_it();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("an installation used goes first on the PATH once and keeps its empty entry", t =>
        {
            t.An_installation_used_goes_first_on_the_PATH_once_and_keeps_its_empty_entry();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("an SDK in the home dotnet folder no PATH names is found named and used and Add to PATH puts it there", t =>
        {
            t.An_SDK_in_the_home_dotnet_folder_no_PATH_names_is_found_named_and_used_and_Add_to_PATH_puts_it_there();
            return Task.CompletedTask;
        });
    }

    private void With_no_dotnet_the_Welcome_screen_names_it_its_New_Solution_refusing_in_those_words_with_no_install_or_link()
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        Ui.Settle();
        Assert.True(window.DotnetSaid == Refusals.NoDotnet.Shown, $"With no .NET, the Welcome screen's banner said: {window.DotnetSaid}");
        Assert.Equal(DotnetLack.NoDotnet, window.DotnetWant.Lack);

        Assert.True(!window.Welcome.NewSolutionButton.IsEnabled && ToolTip.GetTip(window.Welcome.NewSolutionButton) as string == Refusals.NoDotnet.Shown,
            $"The Welcome screen's New Solution is {(window.Welcome.NewSolutionButton.IsEnabled ? "not greyed" : "greyed")}, its tip saying {ToolTip.GetTip(window.Welcome.NewSolutionButton)}");
        bool ran = window.Perform(AppActions.NewSolution);
        Ui.Settle();
        Assert.True(!ran && window.Actions.WhyNot(AppActions.NewSolution, window.Actions.Context())?.Shown == Refusals.NoDotnet.Shown && !window.OwnedWindows.OfType<NewProjectDialog>().Any(),
            $"New Solution with no .NET {(ran ? "ran" : "refused")}, saying {window.Actions.WhyNot(AppActions.NewSolution, window.Actions.Context())?.Shown} ({window.OwnedWindows.Count} windows over it)");

        NothingOffered(window);
        window.Close();
    }

    /// <summary>Started from the desktop over a login shell whose environment could not be read, which may name a .NET, the
    /// banner, its link to the log that says why, and New Solution's refusal say that.</summary>
    private void With_no_dotnet_found_and_the_login_shells_environment_unread_the_window_says_so_and_never_that_none_is_installed()
    {
        ShellEnvironment.Unread = true;
        try
        {
            MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
            window.Show();
            Ui.Settle();
            string said = "No .NET SDK was found, and your shell's settings couldn't be read. Quit Passenger and start it from a terminal to use them.";
            Assert.True(window.DotnetSaid == said, $"With no .NET found and the shell's environment unread, the banner said: {window.DotnetSaid}");
            Assert.Equal(said, window.Actions.WhyNot(AppActions.NewSolution, window.Actions.Context())?.Shown);
            Assert.True(window.GetVisualDescendants().OfType<Button>().Any(b => b.IsEffectivelyVisible && Equals(b.Content, ActionTitles.ShowLog(FileManager.Name).Shown)),
                "The window has no link to the log over it, which alone says why the shell's environment could not be read");
            window.Close();
            string? had = Environment.GetEnvironmentVariable("PATH");
            OwnEnvironment.Set("PATH", folder);
            try
            {
                Assert.Equal(Refusals.NotFoundShellUnread(WebWords.RuntimeNotFound("Bun", NodeRuntime.SettingsPlace)).Shown,
                    Ui.Await(NodeRuntime.FindAsync(ScriptRuntime.Bun, null, null), "Bun looked for").Problem?.Shown);
            }
            finally
            {
                OwnEnvironment.Set("PATH", had);
            }
        }
        finally
        {
            ShellEnvironment.Unread = false;
        }
    }

    private void A_csharp_folder_with_no_dotnet_names_it_refuses_what_needs_it_in_those_words_to_the_person_and_an_agent_and_still_edits_and_commits()
    {
        string solution = Shop(folder);
        TestGit.Init(folder);
        // What the status bar's right end says of the C# language server's work, each time it changes, with whether the banner stood (#3877).
        List<(bool Lacking, string Said)> work = [];
        MainWindow window = Ui.OpenFolder(solution, shown: window => window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "LanguageText").PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBlock.TextProperty && e.NewValue is string { Length: > 0 } said)
            {
                work.Add((window.DotnetSaid is not null, said));
            }
        });
        Ui.WaitFor(() => window.Session.Models.MissingSdk is not null, "the project host to find no .NET", TimeSpan.FromMinutes(1));
        Ui.WaitFor(() => window.CSharpService is { IsReady: true } or { IsStopped: true }, () => $"the C# language server to have tried the projects ({window.CSharpService?.State})", TimeSpan.FromMinutes(2));
        Ui.Settle();
        Assert.True(window.DotnetSaid == Refusals.NoDotnet.Shown, $"Over a C# folder with no .NET, the banner said: {window.DotnetSaid}");
        Assert.True(window.Status == Refusals.NoDotnet.Shown, $"Over a C# folder with no .NET, the status bar said: {window.Status}");
        Assert.True(string.IsNullOrEmpty(window.LanguageShown) && !work.Any(w => w.Lacking),
            $"While the banner said that no .NET is installed, the status bar said that projects are loading: {string.Join("; ", work.Where(w => w.Lacking).Select(w => w.Said).Append(window.LanguageShown))}");
        ActionContext here = window.Actions.Context();
        foreach (string action in (string[])[AppActions.Build, AppActions.RunProgram, AppActions.Debug, AppActions.RunAllTests, AppActions.NewProject])
        {
            Assert.True(window.Actions.WhyNot(action, here)?.Shown == Refusals.NoDotnet.Shown, $"{action} with no .NET is refused with: {window.Actions.WhyNot(action, here)?.Shown}");
        }
        NothingOffered(window);
        Assert.Equal(Refusals.NoDotnet.English, Ui.Await(new App.Mcp.PassengerTools(window).GetWorkspace(), "an agent's workspace").SdkMissing);
        Assert.Equal(Refusals.AgentChangesPath.Shown, window.Actions.WhyNot(AppActions.AddDotnetToPath, here.ForAgent())?.Shown);
        Ui.Run(window, AppActions.Build);
        Assert.Equal(Refusals.NoDotnet.Shown, window.Status);

        window.OpenFile(Path.Combine(folder, "App", "Program.cs"));
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "(\"Shop\");");
        window.KeyTextInput(" // open");
        window.EditorArea.SaveAll();
        Ui.Settle();
        Assert.Contains("(\"Shop\"); // open", File.ReadAllText(Path.Combine(folder, "App", "Program.cs")), StringComparison.Ordinal);
        Task read = window.Vcs.RefreshAsync();
        Ui.WaitFor(() => read.IsCompleted && window.Vcs.Changes.Any(c => c.Path.EndsWith("Program.cs", StringComparison.Ordinal)),
            () => $"Program.cs listed as changed, where Git lists [{string.Join(", ", window.Vcs.Changes.Select(c => $"{c.Kind} {c.Path}"))}]");
        Ui.Landed(window.Vcs.CommitAsync([.. window.Vcs.Changes.Where(c => c.Path.EndsWith("Program.cs", StringComparison.Ordinal))], "Open", amend: false, push: false), "the commit");
        Assert.Contains("Open", TestGit.Run(folder, "log", "-1", "--format=%s"), StringComparison.Ordinal);

        // Nothing that cannot start without .NET is started again and again.
        string[] log = Ui.IdeLog().Split('\n');
        int servers = log.Count(l => l.Contains($") started for {folder}", StringComparison.Ordinal) && l.Contains("C# language server", StringComparison.Ordinal));
        int hosts = log.Count(l => l.Contains("Project host (process", StringComparison.Ordinal) && l.Contains($"started with the .NET SDK", StringComparison.Ordinal)
            && l.EndsWith($"for {folder}", StringComparison.Ordinal));
        Assert.True(servers == 1 && hosts == 0, $"With no .NET the C# language server started {servers} times and a project host {hosts} times for the folder");

        // The machine's .NET comes while the folder is open, seen as the window comes in front: its load is said as any is.
        work.Clear();
        Dotnet.PlacesStandIn = null;
        OwnEnvironment.Set("PATH", path);
        OwnEnvironment.Set(RuntimeVariables.Root, root);
        window.Activate();
        Ui.WaitFor(() => window.DotnetSaid is null && window.CSharpService is { IsReady: true }, () => $"the projects to load with the .NET that came ({window.DotnetSaid}; {window.CSharpService?.State})", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => window.LanguageShown == "C#", () => $"the status bar to say the file's language alone once its project loaded: {window.LanguageShown}", TimeSpan.FromMinutes(1));
        Assert.True(work.Any(w => w.Said != "C#"), "The projects loaded with the .NET that came, and the status bar said nothing of it");
        window.Close();
    }

    /// <summary>A Godot game of GDScript alone that carries GUT (the stand-in), one test under test/.</summary>
    private void GutGame()
    {
        TestFolders.Write(folder, "project.godot", "config_version=5\n\n[application]\n\nconfig/name=\"Spinner\"\nconfig/features=PackedStringArray(\"4.7\")\n");
        GodotGutTests.WriteGut(folder);
        TestFolders.Write(folder, "test/test_spinner.gd", "extends GutTest\n\n\nfunc test_adds():\n\tassert_eq(1 + 1, 2, \"adds\")\n");
    }

    /// <summary>A game of GDScript alone builds nothing, so its tests' actions stay open with no .NET, where a C# folder's
    /// refuse (<see cref="A_csharp_folder_with_no_dotnet_names_it_refuses_what_needs_it_in_those_words_to_the_person_and_an_agent_and_still_edits_and_commits"/>).
    /// Needs no Godot: nothing runs.</summary>
    private void A_GDScript_only_games_tests_ask_no_dotnet_of_their_actions()
    {
        GutGame();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Tests.Tree.Methods.Any(m => m.Name == "test_adds"), () => $"the GUT test found in its GDScript ({window.Tests.Tree.EmptyText})");
            Assert.Equal(DotnetLack.NoDotnet, window.DotnetWant.Lack);
            ActionContext here = window.Actions.Context();
            foreach (string action in (string[])[AppActions.RunAllTests, AppActions.RerunTests, AppActions.RerunFailedTests])
            {
                Assert.True(window.Actions.WhyNot(action, here)?.Shown is null, $"{action} of a game of GDScript alone is refused with: {window.Actions.WhyNot(action, here)?.Shown}");
            }
            Assert.True(window.Actions.WhyNot(AppActions.RunTests, here)?.Shown != Refusals.NoDotnet.Shown, "Run Unit Tests of a game of GDScript alone is refused for want of .NET");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>With no .NET, Run All Tests runs a game of GDScript alone's GUT test on the Godot found, and it passes.</summary>
    [AvaloniaFact]
    public void A_GDScript_only_games_tests_run_on_Godot_with_no_dotnet()
    {
        GodotFound? godot = GodotExecutables.Find(null);
        Assert.SkipWhen(godot is not { WhyNotScripts: null }, "No Godot 4 that runs GDScript was found: install one to run this test");
        GutGame();
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false, GodotEnvironment = GodotTests.Game.Home(Path.Combine(folder, "godot-home")) };
        window.Show();
        try
        {
            window.OpenFolder(folder);
            Ui.WaitFor(() => window.Tests.Tree.Methods.Any(m => m.Name == "test_adds"), () => $"the GUT test found in its GDScript ({window.Tests.Tree.EmptyText})");
            Assert.True(window.Perform(AppActions.RunAllTests), $"Run All Tests refused: {window.Actions.WhyNot(AppActions.RunAllTests, window.Actions.Context())?.Shown}");
            Ui.WaitFor(() => !window.Tests.IsBusy && window.Tests.Tree.Methods.Single(m => m.Name == "test_adds").State == TestState.Passed,
                () => $"the GUT test to pass ({window.BottomPanel.Tests.Status}; {window.BottomPanel.Build.Document.Snapshot})", TimeSpan.FromMinutes(3));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The test's own process is framework-dependent, so the dotnet running it is there to be found first.</summary>
    private void The_installation_Passenger_was_told_to_use_comes_before_the_dotnet_running_it()
    {
        Dotnet.PlacesStandIn = null;
        Assert.Equal(DotnetPlace.Runtime, Dotnet.Find()?.Place);
        string host = StandInProgram.Write(Path.Combine(Installs, DotnetName), "the installed host\n");

        Dotnet.Use(Installs);

        Assert.Equal(new DotnetFound(host, DotnetPlace.Installed), Dotnet.Find());
        Assert.True(PathNames.Same(Dotnet.Root(), Installs), $"With {Installs} chosen, Passenger starts the dotnet in {Dotnet.Root()}");
    }

    /// <summary>A POSIX shell reads an empty entry of the PATH as the folder it works in.</summary>
    private void An_installation_used_goes_first_on_the_PATH_once_and_keeps_its_empty_entry()
    {
        string bin = Path.Combine(folder, "bin");
        OwnEnvironment.Set("PATH", string.Join(Path.PathSeparator, bin, string.Empty, Installs, "/usr/bin"));

        Dotnet.Use(Installs);

        Assert.True(Environment.GetEnvironmentVariable("PATH") == string.Join(Path.PathSeparator, Installs, bin, string.Empty, "/usr/bin"),
            $"With {Installs} used the PATH every program Passenger starts takes is {Environment.GetEnvironmentVariable("PATH")}, so a program the person runs from its own folder by name is no longer found");
    }

    private void An_SDK_in_the_home_dotnet_folder_no_PATH_names_is_found_named_and_used_and_Add_to_PATH_puts_it_there()
    {
        string own = Path.Combine(Home, ".dotnet");
        Unpack(Archive.Value.Path, own);
        Dotnet.PlacesStandIn = [Path.Combine(own, DotnetName)];
        string solution = Shop(folder);
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Project && r.Detail?.English == TestProjects.Framework),
            () => $"App to be evaluated with the SDK in {own}: App's row says {window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Name == "App")?.Detail} ({window.Status})", TimeSpan.FromMinutes(2));
        Assert.Equal(DotnetLack.OffPath, window.DotnetWant.Lack);
        Assert.True(window.DotnetSaid == $"Passenger uses the .NET SDK {Archive.Value.Version} in {PathNames.Shown(own, null)}, which your shell's PATH does not name, so a terminal outside Passenger finds no dotnet",
            $"The banner over an SDK no PATH names said: {window.DotnetSaid}");

        Ui.ClickButton(window, "Add .NET to the Shell's PATH…");
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "Add to PATH to ask");
        ConfirmDialog dialog = DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single());
        Ui.ClickButton(dialog, "Add to PATH");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.AddDotnetToPath) is null && window.DotnetSaid is null, () => $"the banner to go once the PATH has it ({window.Status})", TimeSpan.FromMinutes(1));
        Assert.Equal(Refusals.OnPathAlready(own).Shown, window.Actions.WhyNot(AppActions.AddDotnetToPath, window.Actions.Context())?.Shown);
        window.Close();
    }

    /// <summary>What Passenger 0.5 wrote into a startup file, naming <paramref name="root"/>.</summary>
    private static string Earlier(string root) => $"# The .NET SDK Passenger installed\nexport DOTNET_ROOT=\"{root}\"\nexport PATH=\"$DOTNET_ROOT:$PATH\"\n";

    /// <summary>What somebody's own set-up of a .NET (dotnetup's) writes into one.</summary>
    private static string SetUp(string root) => $"export DOTNET_ROOT=\"{root}\"\nexport PATH=\"{root}:$PATH\"\n";

    /// <summary>The .NET somebody sets up in their login shell is the one Passenger reads there, whether before Passenger's lines
    /// or after them; the lines of 0.5 outweighed one set up before (#3618). With none set up, the lines name theirs.</summary>
    [Fact]
    public async Task A_dotnet_set_up_in_the_login_shell_wins_over_Passengers_lines_wherever_they_stand()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no login shell");
        string passengers = Path.Combine(folder, "found", "libexec");
        string persons = Path.Combine(folder, "person's own");
        foreach (string root in (string[])[passengers, persons])
        {
            StandInProgram.Write(Path.Combine(root, DotnetName), "#!/bin/sh\n");
        }
        string[] shells = [.. ((string[])["/bin/zsh", "/bin/bash", "/usr/bin/zsh", "/usr/bin/bash"]).Where(File.Exists).DistinctBy(Path.GetFileName)];
        Assert.NotEmpty(shells);
        foreach (string shell in shells)
        {
            (string file, string lines) = ShellPath.Of(ShellKinds.Of(shell), Home, passengers, OperatingSystem.IsMacOS(), null, File.Exists);
            // Linux's bash reads .bashrc from its login file, as every distribution's does.
            TestFolders.Write(Home, ".profile", ShellKinds.Of(shell) == ShellKind.Bash && !OperatingSystem.IsMacOS() ? ". \"$HOME/.bashrc\"\n" : string.Empty);
            await File.WriteAllTextAsync(file, string.Empty, TestContext.Current.CancellationToken);
            ShellRead bare = await ReadAsync(shell);
            // A machine whose own login files name a .NET, as the system's installer has a Mac's do, needs none of Passenger's.
            bool named = bare.Variables?.GetValueOrDefault("PATH")?.Split(':').Any(at => File.Exists(Path.Combine(at, DotnetName))) == true;
            foreach ((string startup, string wins, string which) in new[]
            {
                (SetUp(persons) + "\n" + lines, persons, "set up before Passenger's lines"),
                (lines + "\n" + SetUp(persons), persons, "set up after Passenger's lines"),
                (lines, named ? string.Empty : passengers, named ? "in the system's own login files" : "set up nowhere else"),
                (SetUp(persons) + "\n" + Earlier(passengers), passengers, "set up before the lines of Passenger 0.5, which outweigh it"),
            })
            {
                await File.WriteAllTextAsync(file, startup, TestContext.Current.CancellationToken);
                ShellRead read = await ReadAsync(shell);
                Assert.True(read.Variables is { } given && (given.GetValueOrDefault(RuntimeVariables.Root) ?? string.Empty) == wins && (wins.Length == 0 || given["PATH"].StartsWith(wins + ":", StringComparison.Ordinal)),
                    $"In {shell}, with a .NET {which}, DOTNET_ROOT is {read.Variables?.GetValueOrDefault(RuntimeVariables.Root)} and the PATH {read.Variables?.GetValueOrDefault("PATH")}, not {wins}'s ({read.Why})");
            }
            File.Delete(file);
        }

        Task<ShellRead> ReadAsync(string shell) => ShellEnvironment.OfAsync(shell, TimeSpan.FromSeconds(30).Scaled(),
            new Dictionary<string, string> { ["HOME"] = Home, ["ZDOTDIR"] = Home, ["PATH"] = "/usr/bin:/bin", [RuntimeVariables.Root] = string.Empty });
    }

    /// <summary>Lines of Passenger 0.5 that put their .NET before one the person set up (#3618) are named in the banner, shown as
    /// they stand in the question and, agreed to, taken out alone, the rest of the file as it was; the person's .NET is used
    /// from then on, and said to be, with why.</summary>
    [AvaloniaFact]
    public void Lines_of_an_earlier_Passenger_in_the_way_of_the_persons_dotnet_are_shown_and_taken_out_of_the_startup_file()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Passenger 0.5 wrote no lines on Windows");
        string persons = Path.Combine(folder, "persons");
        string earlier = Path.Combine(folder, "earlier");
        Unpack(Archive.Value.Path, persons);
        Unpack(Archive.Value.Path, earlier);
        string startup = Path.Combine(Home, ".zshrc");
        string before = "# mine\n" + SetUp(persons) + "\n";
        const string After = "alias l='ls -l' # é\n";
        File.WriteAllText(startup, before + Earlier(earlier) + After);
        // As the login shell of that home gives them.
        OwnEnvironment.Set("PATH", $"{earlier}:{persons}:{Environment.GetEnvironmentVariable("PATH")}");
        OwnEnvironment.Set(RuntimeVariables.Root, earlier);
        Dotnet.ForgetSdks();
        MainWindow window = Ui.OpenFolder(Shop(folder), languageServer: false);
        try
        {
            Ui.WaitFor(() => window.DotnetSaid is not null, "the banner to name the old lines");
            Assert.Equal(MachineWords.EarlierLinesSaid(found: "true", file: PathNames.Shown(startup, null), root: PathNames.Shown(earlier, null), other: PathNames.Shown(persons, null)).Shown, window.DotnetSaid);

            Ui.ClickButton(window, ActionTitles.TakeOutDotnetLines.Shown);
            Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), "the question");
            ConfirmDialog dialog = DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single());
            Assert.Equal(Earlier(earlier).TrimEnd('\n'), Assert.Single(dialog.GetVisualDescendants().OfType<ColouredCode>()).Code);
            Assert.Equal(before + Earlier(earlier) + After, File.ReadAllText(startup));
            Ui.ClickButton(dialog, MachineWords.TakeOutLines.Shown);
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.TakeOutDotnetLines) is null && window.DotnetSaid is null, () => $"the banner to go with the lines ({window.Status})", TimeSpan.FromMinutes(1));

            Assert.Equal(before + After, File.ReadAllText(startup));
            Assert.True(PathNames.Same(Dotnet.Root(), persons), $"With the lines gone Passenger uses the .NET in {Dotnet.Root()}, not the person's in {persons}");
            Assert.Equal(Refusals.NoEarlierLines.Shown, window.Actions.WhyNot(AppActions.TakeOutDotnetLines, window.Actions.Context())?.Shown);
            window.Perform(AppActions.DotnetInUse);
            Ui.Settle();
            Assert.Equal(MachineWords.DotnetUsed(sdk: Archive.Value.Version, root: PathNames.Shown(persons, null), why: "path", first: PathNames.Shown(persons, null)).Shown, window.Status);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A DOTNET_ROOT naming a .NET since uninstalled is said to, though Passenger has found another and uses it; hidden, it
    /// is said no more.</summary>
    [AvaloniaFact]
    public void A_DOTNET_ROOT_whose_dotnet_is_gone_is_said_while_another_is_used()
    {
        string own = Path.Combine(folder, "own");
        string gone = Path.Combine(folder, "gone");
        Unpack(Archive.Value.Path, own);
        OwnEnvironment.Set("PATH", string.Join(Path.PathSeparator, own, Environment.GetEnvironmentVariable("PATH")));
        OwnEnvironment.Set(RuntimeVariables.Root, gone);
        ShellPath.UserStandIn = new() { [RuntimeVariables.Root] = gone };
        Dotnet.ForgetSdks();
        MainWindow window = Ui.OpenFolder(Shop(folder), languageServer: false);
        try
        {
            string said = MachineWords.RootGoneSaid(PathNames.Shown(gone, null)).Shown;
            Ui.WaitFor(() => window.DotnetSaid == said, () => $"the banner to say that DOTNET_ROOT names a folder with no .NET; it says \"{window.DotnetSaid}\"");
            Assert.True(PathNames.Same(Dotnet.Root(), own), $"Passenger uses the .NET in {Dotnet.Root()}, not the one on the PATH in {own}");
            Ui.ClickButton(window, WindowWords.HideBanner.Shown);
            Ui.WaitFor(() => window.DotnetSaid is null, "the banner to go");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What Passenger puts in DOTNET_ROOT for itself is never said to be the person's, though that .NET goes and another is
    /// taken; what the person put there is, through as many of Passenger's own, until the lines that named it are gone.</summary>
    [Fact]
    public void Only_a_DOTNET_ROOT_of_the_persons_own_is_said_to_name_no_dotnet()
    {
        string persons = Path.Combine(folder, "persons");
        foreach (string? own in (string?[])[null, persons])
        {
            OwnEnvironment.Set(RuntimeVariables.Root, own);
            ShellPath.UserStandIn = own is null ? [] : new() { [RuntimeVariables.Root] = own };
            Assert.Equal(own, Dotnet.RootGone());
            foreach (string version in (string[])["11.0.100", "11.0.101", "11.0.102"])
            {
                string root = Path.Combine(folder, own is null ? "none" : "set", version);
                StandInProgram.Write(Path.Combine(root, DotnetName), "#!/bin/sh\n");
                Dotnet.Use(root);
                Assert.True(Dotnet.RootGone() == own, $"With {own ?? "no DOTNET_ROOT"} set by the person and {version} used, {Dotnet.RootGone() ?? "nothing"} is said to name no .NET");
                Directory.Delete(root, recursive: true);
                Assert.True(Dotnet.RootGone() == own, $"With {own ?? "no DOTNET_ROOT"} set by the person, once {version} was gone {Dotnet.RootGone() ?? "nothing"} is said to name no .NET");
            }
        }
        if (!OperatingSystem.IsWindows())
        {
            string used = Environment.GetEnvironmentVariable(RuntimeVariables.Root)!;
            Dotnet.LetGo(persons);
            Assert.True(Dotnet.RootGone() is null && Environment.GetEnvironmentVariable(RuntimeVariables.Root) == used,
                $"With the person's lines gone {Dotnet.RootGone() ?? "nothing"} is said to name no .NET, and Passenger's own choice is {Environment.GetEnvironmentVariable(RuntimeVariables.Root)}");
        }
    }

    /// <summary>Lines of Passenger 0.5 naming a folder the system's own files put on the PATH too (macOS's /etc/paths.d) are in the
    /// way only of a .NET a shell finds first without them; taken out, their own entry alone goes, as in every shell started
    /// after, so what Passenger uses then is what the next one started uses.</summary>
    [Fact]
    public void Lines_naming_the_systems_own_dotnet_are_in_the_way_only_of_one_the_PATH_names_before_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Passenger 0.5 wrote no lines on Windows");
        string systems = Path.Combine(folder, "systems");
        string persons = Path.Combine(folder, "persons");
        foreach (string root in (string[])[systems, persons])
        {
            StandInProgram.Write(Path.Combine(root, DotnetName), "#!/bin/sh\n");
        }
        TestFolders.Write(Home, ".zshrc", Earlier(systems));
        string rest = Environment.GetEnvironmentVariable("PATH")!;

        // The system's before the person's: without the lines a shell finds the system's all the same.
        Shell(systems, systems, persons);
        Assert.Null(ShellPath.InTheWay());

        Shell(systems, persons, systems);
        EarlierLines lines = ShellPath.InTheWay() ?? throw new InvalidOperationException($"Lines putting {systems} before {persons} were not found in the way");
        Assert.True(PathNames.Same(lines.Other!.Root, persons), $"The lines are said to stand before {lines.Other.Root}, not the person's {persons}");
        lines.TakeOut();
        Dotnet.LetGo(lines.Root);
        Assert.Equal(string.Join(Path.PathSeparator, persons, systems, rest), Environment.GetEnvironmentVariable("PATH"));
        Assert.Null(Environment.GetEnvironmentVariable(RuntimeVariables.Root));

        // Read in no shell of this process's (started from a terminal of another kind), they put nothing on its PATH to let go of.
        OwnEnvironment.Set("PATH", string.Join(Path.PathSeparator, systems, rest));
        Dotnet.LetGo(systems);
        Assert.Equal(string.Join(Path.PathSeparator, systems, rest), Environment.GetEnvironmentVariable("PATH"));

        void Shell(params string[] path)
        {
            OwnEnvironment.Set("PATH", string.Join(Path.PathSeparator, [.. path, rest]));
            OwnEnvironment.Set(RuntimeVariables.Root, path[0]);
            Dotnet.ForgetSdks();
        }
    }

    /// <summary>A C# file of no project shown with no .NET at all has the banner say, after what is missing, that it knows no
    /// framework types until an SDK is installed, and why: Roslyn's server reads a loose file's framework only from a project
    /// the SDK's MSBuild builds, so the carried runtime cannot stand in.</summary>
    private void A_loose_csharp_file_with_no_dotnet_has_the_banner_say_it_knows_no_framework_types_and_why()
    {
        string loose = TestFolders.Write(folder, "Basket.cs", "namespace Shop;\n\npublic class Basket\n{\n}\n");
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        Ui.Settle();
        Assert.Null(window.OpenFile(loose));
        Ui.Settle();
        Assert.Equal($"{Refusals.NoDotnet.Shown}. {Refusals.LooseWithoutSdk("Basket.cs").Shown}", window.DotnetSaid);
        window.Close();
    }

    /// <summary>A solution of one console project of the test projects' .NET; its path.</summary>
    private static string Shop(string folder)
    {
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Console());
        TestFolders.Write(folder, "App/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        return Path.Combine(folder, "Shop.slnx");
    }

    /// <summary>A stand-in of an SDK's archive: where it is, and the SDK's version.</summary>
    private sealed record StandIn(string Path, string Version);

    /// <summary>The window offers no install and no download of the .NET SDK: no such action, no link in the banner, and
    /// nothing opened in the browser.</summary>
    private static void NothingOffered(MainWindow window)
    {
        string[] links = [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content).OfType<string>()];
        Assert.True(!links.Any(l => l.StartsWith("Install .NET SDK", StringComparison.Ordinal) || l.StartsWith("Download", StringComparison.Ordinal))
            && window.Browsed.Count == 0 && window.Actions["app.dotnet.install"] is null,
            $"The window offers the .NET SDK, which Passenger does not make: [{string.Join(", ", links)}], {window.Browsed.Count} pages opened");
    }

    /// <summary>A stand-in of Microsoft's SDK archive for this system, made once for the run from the machine's own .NET: its
    /// dotnet, the newest SDK of the test projects' .NET and the runtime and hostfxr it runs on, without the tools no
    /// evaluation reads (F#, the bundled global tools, .NET Framework's test host).</summary>
    private static readonly Lazy<StandIn> Archive = new(() =>
    {
        string version = DotnetInstallation.Read(Machine).Sdks.First(v => v.StartsWith(Channel + ".", StringComparison.Ordinal) && !VersionOrder.IsPrerelease(v));
        string sdk = Path.Combine(Machine, "sdk", version);
        string runtime = JsonNode.Parse(File.ReadAllText(Path.Combine(sdk, "dotnet.runtimeconfig.json")))!["runtimeOptions"]!["framework"]!["version"]!.GetValue<string>();
        string fxr = Directory.Exists(Path.Combine(Machine, "host", "fxr", runtime)) ? runtime
            : Directory.EnumerateDirectories(Path.Combine(Machine, "host", "fxr")).Select(Path.GetFileName).OfType<string>().Max(VersionOrder.Instance)!;
        string[] left = ["FSharp", "DotnetTools", "TestHostNetFramework"];
        List<(string From, string Entry)> files = [(Path.Combine(Machine, DotnetName), DotnetName)];
        foreach (string part in (string[])[Path.Combine("host", "fxr", fxr), Path.Combine("sdk", version), Path.Combine("shared", "Microsoft.NETCore.App", runtime)])
        {
            string from = Path.Combine(Machine, part);
            files.AddRange(Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories)
                .Where(f => !left.Any(l => Path.GetRelativePath(from, f).StartsWith(l + Path.DirectorySeparatorChar, StringComparison.Ordinal)))
                .Select(f => (f, Path.Combine(part, Path.GetRelativePath(from, f)).Replace('\\', '/'))));
        }
        string archive = Path.Combine(TestRun.Root, $"dotnet-sdk-{version}-stand-in{(OperatingSystem.IsWindows() ? ".zip" : ".tar.gz")}");
        using (FileStream into = File.Create(archive))
        {
            if (OperatingSystem.IsWindows())
            {
                using ZipArchive zip = new(into, ZipArchiveMode.Create);
                foreach ((string from, string entry) in files)
                {
                    zip.CreateEntryFromFile(from, entry, CompressionLevel.Fastest);
                }
            }
            else
            {
                using GZipStream gzip = new(into, CompressionLevel.Fastest);
                using TarWriter tar = new(gzip);
                foreach ((string from, string entry) in files)
                {
                    tar.WriteEntry(from, entry);
                }
            }
        }
        return new StandIn(archive, version);
    });

    /// <summary>The stand-in archive unpacked by hand, as a person's own install of it would leave it.</summary>
    private static void Unpack(string archive, string into)
    {
        Directory.CreateDirectory(into);
        if (OperatingSystem.IsWindows())
        {
            ZipFile.ExtractToDirectory(archive, into);
            return;
        }
        using FileStream file = File.OpenRead(archive);
        using GZipStream gzip = new(file, CompressionMode.Decompress);
        TarFile.ExtractToDirectory(gzip, into, overwriteFiles: false);
    }
}
