using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Templates;
using Passenger.App.Testing;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Passenger on a machine where no .NET is found (none where the installers put it, none on the PATH, no
/// DOTNET_ROOT): the banner over the window says so on the Welcome screen and over a C# folder, which edits and commits
/// while what needs .NET is refused in the banner's words; Install .NET SDK asks, then installs the SDK a stand-in of
/// Microsoft's release metadata names into the person's own folder, its SHA-512 checked, a wrong one refused with nothing
/// installed, after which the folder's project loads with it and new shells find it, an SDK that does not run taken out
/// again saying why; an SDK where no PATH names it is found and named. It changes what Passenger finds and the process's
/// PATH and DOTNET_ROOT, so it runs alone.</summary>
[Collection(Alone.Name)]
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

    /// <summary>The person's own folder Install .NET SDK installs into, in the test's.</summary>
    private string Installs => Path.Combine(folder, "user-dotnet");

    private string Home => Path.Combine(folder, "home");

    public NoDotnetTests()
    {
        Directory.CreateDirectory(Home);
        Dotnet.PlacesStandIn = [Path.Combine(folder, "nowhere", DotnetName)];
        DotnetInstall.FolderStandIn = Installs;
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
        DotnetInstall.FolderStandIn = null;
        ShellPath.HomeStandIn = null;
        ShellPath.UserStandIn = null;
        OwnEnvironment.Set("PATH", path);
        OwnEnvironment.Set(RuntimeVariables.Root, root);
        OwnEnvironment.Set("ZDOTDIR", zdotdir);
        Environment.SetEnvironmentVariable(DotnetReleases.Variable, "http://127.0.0.1:9/");
        Dotnet.ForgetSdks();
        // A host on the test's SDK would be the one a later folder taking that version is given.
        await ProjectHosts.EndUnderAsync(folder);
        TestFolders.Delete(folder);
    }

    /// <summary>With no dotnet the Welcome screen, a C# folder and a loose file say so in the words of what each lacks,
    /// refusing what needs it, still editing and committing, a GDScript game's tests asking none of it, as one flow,
    /// each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public async Task With_no_dotnet_the_window_says_so_and_refuses_only_what_needs_it()
    {
        await Flow.StepApartAsync<NoDotnetTests>("with no dotnet the Welcome screen says so its New Solution refusing in those words and links the download page", t =>
        {
            t.With_no_dotnet_the_Welcome_screen_says_so_its_New_Solution_refusing_in_those_words_and_links_the_download_page();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("a csharp folder with no dotnet says so refuses what needs it in those words and still edits and commits", t =>
        {
            t.A_csharp_folder_with_no_dotnet_says_so_refuses_what_needs_it_in_those_words_and_still_edits_and_commits();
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

    /// <summary>Install dotnet SDK asks the person, never an agent, installs the SDK the folder's global.json pins from
    /// the feed, its archive checked, and an archive refused or an SDK that does not start leaves the folder as it was,
    /// as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public async Task Install_dotnet_SDK_installs_the_SDK_checked_or_leaves_the_folder_as_it_was()
    {
        await Flow.StepApartAsync<NoDotnetTests>("with no dotnet Install dotnet SDK asks to install the SDK the folders global json pins never the newest", t =>
        {
            t.With_no_dotnet_Install_dotnet_SDK_asks_to_install_the_SDK_the_folders_global_json_pins_never_the_newest();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("an archive whose SHA 512 is not the one published is refused with nothing installed", t =>
        {
            t.An_archive_whose_SHA_512_is_not_the_one_published_is_refused_with_nothing_installed();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("an archive without the runtime its SDK runs on is refused with nothing of it left and what the folder held kept", t =>
        {
            t.An_archive_without_the_runtime_its_SDK_runs_on_is_refused_with_nothing_of_it_left_and_what_the_folder_held_kept();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("an SDK that does not start is taken out again saying so and what the folder held is kept", t =>
        {
            t.An_SDK_that_does_not_start_is_taken_out_again_saying_so_and_what_the_folder_held_is_kept();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("an agents install on a persons window is their question and an agents own passenger refuses it", t =>
        {
            t.An_agents_install_on_a_persons_window_is_their_question_and_an_agents_own_passenger_refuses_it();
            return Task.CompletedTask;
        });
        await Flow.StepApartAsync<NoDotnetTests>("install dotnet SDK asks then installs the SDK from the feed into the persons folder checked and the folder loads with it and new shells find it", t =>
        {
            t.Install_dotnet_SDK_asks_then_installs_the_SDK_from_the_feed_into_the_persons_folder_checked_and_the_folder_loads_with_it_and_new_shells_find_it();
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

    private void With_no_dotnet_the_Welcome_screen_says_so_its_New_Solution_refusing_in_those_words_and_links_the_download_page()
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

        Ui.ClickButton(window, "Download Page");
        Assert.Equal("https://dotnet.microsoft.com/download", Assert.Single(window.Browsed).AbsoluteUri);
        window.Close();
    }

    private void A_csharp_folder_with_no_dotnet_says_so_refuses_what_needs_it_in_those_words_and_still_edits_and_commits()
    {
        string solution = Shop(folder);
        TestGit.Init(folder);
        MainWindow window = Ui.OpenFolder(solution);
        Ui.WaitFor(() => window.Session.Models.MissingSdk is not null, "the project host to find no .NET", TimeSpan.FromMinutes(1));
        Ui.WaitFor(() => window.CSharpService is { IsReady: true } or { IsStopped: true }, () => $"the C# language server to have tried the projects ({window.CSharpService?.State})", TimeSpan.FromMinutes(2));
        Ui.Settle();
        Assert.True(window.DotnetSaid == Refusals.NoDotnet.Shown, $"Over a C# folder with no .NET, the banner said: {window.DotnetSaid}");
        Assert.True(window.Status == Refusals.NoDotnet.Shown, $"Over a C# folder with no .NET, the status bar said: {window.Status}");
        ActionContext here = window.Actions.Context();
        foreach (string action in (string[])[AppActions.Build, AppActions.RunProgram, AppActions.Debug, AppActions.RunAllTests, AppActions.NewProject])
        {
            Assert.True(window.Actions.WhyNot(action, here)?.Shown == Refusals.NoDotnet.Shown, $"{action} with no .NET is refused with: {window.Actions.WhyNot(action, here)?.Shown}");
        }
        Assert.Null(window.Actions.WhyNot(AppActions.InstallDotnetSdk, here)?.Shown);
        Assert.Null(window.Actions.WhyNot(AppActions.InstallDotnetSdk, here.ForAgent())?.Shown);
        Assert.Equal(Refusals.AgentChangesPath.Shown, window.Actions.WhyNot(AppActions.AddDotnetToPath, here.ForAgent())?.Shown);
        // Build's refusal offers the install that mends it, which with no release feed to ask installs nothing, saying why.
        Ui.Run(window, AppActions.Build);
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null, () => $"Install .NET SDK, offered for Build, to end ({window.Status})", TimeSpan.FromMinutes(1));
        Assert.True(window.Status?.StartsWith("No .NET SDK was installed: ", StringComparison.Ordinal) == true, $"Build refused with no .NET offered no install: the status bar says {window.Status}");
        Assert.False(window.Session.Builder.IsRunning, "Build ran again though its install installed nothing");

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
    /// refuse (<see cref="A_csharp_folder_with_no_dotnet_says_so_refuses_what_needs_it_in_those_words_and_still_edits_and_commits"/>).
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

    /// <summary>Run All Tests of a game of GDScript alone where Settings names a Godot that is not there breaks off for want of
    /// Godot and offers Install Godot, its question saying first why and that Run All Tests runs again; Cancel installs
    /// nothing and the tests are not run again. Needs no Godot.</summary>
    [AvaloniaFact]
    public async Task A_GDScript_only_games_tests_with_no_Godot_there_offer_Install_Godot()
    {
        (System.Runtime.InteropServices.OSPlatform system, System.Runtime.InteropServices.Architecture processor) = GodotInstall.ThisSystem();
        string name = $"Godot_v4.8-stable{GodotInstall.ArchiveEndings(system, processor)[0]}";
        await using StandInHttp feed = new(async exchange =>
        {
            await (exchange.Path == "/latest/download/SHA512-SUMS.txt" ? exchange.ReplyAsync(200, "text/plain", $"{new string('a', 128)}  {name}\n")
                : exchange.ReplyAsync(404, "text/plain", "not here"));
        });
        Environment.SetEnvironmentVariable(GodotInstall.Variable, feed.Root + "/");
        GutGame();
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            string missing = Path.Combine(folder, "no-godot", "Godot");
            window.ApplySettings(window.Settings with { GodotExecutable = missing });
            List<string> asked = [];
            window.Confirm = (title, text, yes) =>
            {
                asked.Add($"{title}: {text} [{yes}]");
                return Task.FromResult(false);
            };
            Ui.WaitFor(() => window.Tests.Tree.Methods.Any(m => m.Name == "test_adds"), () => $"the GUT test found in its GDScript ({window.Tests.Tree.EmptyText})");
            Assert.True(window.Perform(AppActions.RunAllTests), $"Run All Tests refused: {window.Actions.WhyNot(AppActions.RunAllTests, window.Actions.Context())?.Shown}");
            Ui.WaitFor(() => asked.Count > 0 && window.Actions.Work.Of(AppActions.InstallGodot) is null && !window.Tests.IsBusy,
                () => $"Run All Tests, broken off for want of Godot, to offer Install Godot ({window.BottomPanel.Tests.Status}; {window.Status})", TimeSpan.FromMinutes(1));
            Assert.True(asked is [{ } question] && question.StartsWith("Install Godot 4.8?: ", StringComparison.Ordinal)
                && question.Contains("GUT's tests cannot run: ", StringComparison.Ordinal) && question.Contains("Once it is installed, Run All Tests runs again.", StringComparison.Ordinal),
                $"Run All Tests with no Godot was to offer Install Godot saying why and that it runs again; asked: {string.Join(" | ", asked)}");
            Assert.Equal(missing, window.Settings.GodotExecutable);
        }
        finally
        {
            window.Close();
            Environment.SetEnvironmentVariable(GodotInstall.Variable, "http://127.0.0.1:9/");
        }
    }

    private void Install_dotnet_SDK_asks_then_installs_the_SDK_from_the_feed_into_the_persons_folder_checked_and_the_folder_loads_with_it_and_new_shells_find_it()
    {
        StandIn sdk = Archive.Value;
        using StandInHttp feed = Feed(sdk, sdk.Sha512);
        string solution = Shop(folder);
        MainWindow window = Ui.OpenFolder(solution, languageServer: false);
        Ui.WaitFor(() => window.DotnetWant.Lack == DotnetLack.NoDotnet && window.Session.Models.MissingSdk is not null, "the window to find no .NET", TimeSpan.FromMinutes(1));

        // Asked through Build's refusal, which the question says first, so Build runs once the SDK is in.
        List<string> stages = Stages(window);
        string? told = null;
        window.Actions.Work.Told += (_, end) => told ??= end.Said.Shown;
        Ui.Run(window, AppActions.Build);
        ConfirmDialog dialog = Question(window, stages);
        Assert.Equal($"Install the .NET SDK {sdk.Version}?", dialog.Title);
        string mends = $"{Refusals.NoDotnet.Shown}. Once it is installed, Build Solution runs again.";
        Assert.True(dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.StartsWith(mends, StringComparison.Ordinal) == true),
            $"The question does not begin with why Build was refused ({mends}): {string.Join(" | ", dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))}");
        // Its size, which the metadata does not give, from the archive's HEAD.
        string size = $", {Sizes.Said(new FileInfo(sdk.Path).Length)},";
        Assert.True(dialog.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains(size, StringComparison.Ordinal) == true),
            $"The question does not give the download's size{size}: {string.Join(" | ", dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text))}");
        CheckBox onPath = dialog.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "AddDotnetToPath");
        Assert.True(onPath.IsChecked == true, "Install .NET SDK does not offer to add it to the shell's PATH, checked");
        Ui.ClickButton(dialog, "Install");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null, () => $"the install to end: {Told(stages, window)}", TimeSpan.FromMinutes(5));
        // Each step named as it runs, and timed in the log, so where an install's time goes reads from it.
        foreach (string step in (string[])[$"Downloading the .NET SDK {sdk.Version}", $"Checking the .NET SDK {sdk.Version}'s archive", $"Unpacking the .NET SDK {sdk.Version}",
            $"Moving the .NET SDK {sdk.Version} into ", $"Starting the .NET SDK {sdk.Version} for the first time"])
        {
            Assert.True(stages.Any(s => s.StartsWith(step, StringComparison.Ordinal)), $"The install never said '{step}': {Told(stages, window)}");
        }
        string log = Ui.IdeLog();
        Assert.True(log.Contains($"Install .NET SDK {sdk.Version}: installed; download ", StringComparison.Ordinal) && log.Contains(", move ", StringComparison.Ordinal)
            && log.Contains($"Install .NET SDK {sdk.Version}: first run ", StringComparison.Ordinal), $"The log does not time the install's steps: {Told(stages, window)}");
        Assert.True(told?.StartsWith($"The .NET SDK {sdk.Version} is installed in ", StringComparison.Ordinal) == true, $"The install did not end installed ({told}): {Told(stages, window)}");
        Assert.True(File.Exists(Path.Combine(Installs, DotnetName)) && File.Exists(Path.Combine(Installs, "sdk", sdk.Version, "dotnet.dll")),
            $"Nothing of the SDK is in {Installs}: {string.Join(", ", Directory.EnumerateFileSystemEntries(Installs).Select(Path.GetFileName))}");
        Assert.DoesNotContain(Directory.EnumerateDirectories(Installs), d => Path.GetFileName(d).StartsWith(".passenger-install-", StringComparison.Ordinal));

        Ui.WaitFor(() => window.Session.Models.MissingSdk is null && window.ExplorerView.Tree.Rows.Any(r => r.Kind == NodeKind.Project && r.Detail?.English == TestProjects.Framework),
            () => $"App to be evaluated with the SDK installed: App's row says {window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Name == "App")?.Detail} ({window.Status})", TimeSpan.FromMinutes(2));
        Assert.True(PathNames.Same(Environment.GetEnvironmentVariable(RuntimeVariables.Root) ?? string.Empty, Installs)
            && PathNames.Same((Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)[0], Installs),
            "What Passenger starts is not given the SDK installed first on its PATH and as its DOTNET_ROOT");
        Assert.Null(window.DotnetSaid);
        // The stand-in SDK has no reference packs to build with: what holds is that Build ran again, on the SDK installed.
        string built = $"{Path.Combine(Installs, DotnetName)} build ";
        Ui.WaitFor(() => !window.Session.Builder.IsRunning && window.BottomPanel.Build.Document.Snapshot.ToString().Contains(built, StringComparison.Ordinal),
            () => $"Build, refused for want of the SDK, to run again on it once it was installed: {Ui.Said(window)}\n{window.BottomPanel.Build.Document.Snapshot}", TimeSpan.FromMinutes(3));
        if (OperatingSystem.IsWindows())
        {
            Assert.True(PathNames.Same(ShellPath.UserStandIn!["Path"].Split(';')[0], Installs) && PathNames.Same(ShellPath.UserStandIn[RuntimeVariables.Root], Installs),
                $"The user's Path is now {ShellPath.UserStandIn.GetValueOrDefault("Path")}");
        }
        else
        {
            string profile = ShellPath.For(Path.Combine(folder, "elsewhere"))!.File!;
            Assert.Contains("export PATH=\"$DOTNET_ROOT:$PATH\"", File.ReadAllText(profile), StringComparison.Ordinal);
        }
        window.Close();
    }

    /// <summary>The feed's newest is no SDK the folder takes: asking for it would need a second install of the one global.json pins.</summary>
    private void With_no_dotnet_Install_dotnet_SDK_asks_to_install_the_SDK_the_folders_global_json_pins_never_the_newest()
    {
        StandIn sdk = Archive.Value;
        using StandInHttp feed = Feed(sdk, sdk.Sha512, newer: $"{Channel}.999");
        TestFolders.Write(folder, "global.json", $$"""{ "sdk": { "version": "{{sdk.Version}}", "rollForward": "disable" } }""");
        MainWindow window = Ui.OpenFolder(Shop(folder), languageServer: false);
        Ui.WaitFor(() => window.DotnetWant.Lack == DotnetLack.NoDotnet && window.Session.Models.MissingSdk is not null, "the window to find no .NET", TimeSpan.FromMinutes(1));

        ConfirmDialog dialog = Asked(window);

        Assert.Equal($"Install the .NET SDK {sdk.Version}?", dialog.Title);
        Ui.ClickButton(dialog, "Cancel");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null, "Install .NET SDK to end, turned down", TimeSpan.FromMinutes(1));
        window.Close();
    }

    private void An_archive_whose_SHA_512_is_not_the_one_published_is_refused_with_nothing_installed()
    {
        string archive = TestFolders.Write(folder, OperatingSystem.IsWindows() ? "fake.zip" : "fake.tar.gz", "not the SDK Microsoft publishes\n");
        StandIn sdk = new(archive, "10.0.999", Convert.ToHexStringLower(SHA512.HashData(File.ReadAllBytes(archive))));
        using StandInHttp feed = Feed(sdk, new string('0', 128));
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        Ui.Settle();
        ConfirmDialog dialog = Asked(window);
        Ui.ClickButton(dialog, "Install");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null, "the install to end", TimeSpan.FromMinutes(1));
        Assert.Equal("The .NET SDK 10.0.999's archive is not the one Microsoft publishes (its SHA-512 differs), so nothing was installed", window.Status);
        Assert.True(!Directory.Exists(Installs), Directory.Exists(Installs)
            ? $"A refused install left the folder it made, {Installs}, holding [{string.Join(", ", Directory.EnumerateFileSystemEntries(Installs).Select(Path.GetFileName))}]"
            : string.Empty);
        Assert.Equal(Refusals.NoDotnet.Shown, window.DotnetSaid);
        window.Close();
    }

    /// <summary>A person's <c>shared</c> folder may be a link to another disk: the runtime goes where it leads, or the SDK
    /// beside it could never start.</summary>
    [AvaloniaFact]
    public void Install_dotnet_SDK_puts_the_runtime_through_a_link_in_the_persons_folder_and_the_SDK_runs()
    {
        StandIn sdk = Archive.Value;
        using StandInHttp feed = Feed(sdk, sdk.Sha512);
        string elsewhere = Directory.CreateDirectory(Path.Combine(folder, "another-disk", "shared")).FullName;
        Directory.CreateDirectory(Installs);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(Installs, "shared"), elsewhere);
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        Ui.Settle();

        List<string> stages = Stages(window);
        Ui.ClickButton(Asked(window), "Install");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null, () => $"the install to end: {Told(stages, window)}", TimeSpan.FromMinutes(5));

        Assert.True(window.Status?.StartsWith($"The .NET SDK {sdk.Version} is installed in ", StringComparison.Ordinal) == true, $"The install did not end installed: {Told(stages, window)}");
        Assert.True(Directory.EnumerateDirectories(Path.Combine(elsewhere, "Microsoft.NETCore.App")).Any(), $"The runtime did not go through the link to {elsewhere}");
        Assert.Contains(sdk.Version, DotnetInstallation.Read(Installs).Sdks);
        window.Close();
    }

    private void An_archive_without_the_runtime_its_SDK_runs_on_is_refused_with_nothing_of_it_left_and_what_the_folder_held_kept()
    {
        Refused(new Dictionary<string, string>
        {
            [DotnetName] = "a host\n",
            ["sdk/10.0.999/dotnet.dll"] = "the CLI\n",
            ["sdk/10.0.999/dotnet.runtimeconfig.json"] = Runs("10.0.99"),
        }, $"The .NET SDK 10.0.999's archive gave {PathNames.Shown(Installs, null)} no sdk/10.0.999 folder with the runtime it runs on, so it did not install");
    }

    /// <summary>The stand-in's host is no program, as a host that cannot start on this system would be.</summary>
    private void An_SDK_that_does_not_start_is_taken_out_again_saying_so_and_what_the_folder_held_is_kept()
    {
        Refused(new Dictionary<string, string>
        {
            [DotnetName] = "no program\n",
            ["sdk/10.0.999/dotnet.dll"] = "the CLI\n",
            ["sdk/10.0.999/dotnet.runtimeconfig.json"] = Runs("10.0.99"),
            ["shared/Microsoft.NETCore.App/10.0.99/System.Private.CoreLib.dll"] = "the runtime\n",
        }, "The .NET SDK 10.0.999 did not start, so it was not installed: ");
    }

    /// <summary>The test's own process is framework-dependent, so the dotnet running it is there to be found first.</summary>
    private void The_installation_Passenger_was_told_to_use_comes_before_the_dotnet_running_it()
    {
        Dotnet.PlacesStandIn = null;
        Assert.Equal(DotnetPlace.Runtime, Dotnet.Find()?.Place);
        string host = TestFolders.Write(Installs, DotnetName, "the installed host\n");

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

    /// <summary>An agent's Install .NET SDK on a person's window is their question, in a window of its own that waits for
    /// them, the install going on only as they say: declined, nothing is installed and no folder made, in words the agent is
    /// told; an agent's own Passenger, which nobody is at, refuses it as before.</summary>
    private void An_agents_install_on_a_persons_window_is_their_question_and_an_agents_own_passenger_refuses_it()
    {
        StandIn sdk = Archive.Value;
        using StandInHttp feed = Feed(sdk, sdk.Sha512);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        Ui.Settle();
        List<string> stages = Stages(window);
        Assert.Null(window.Actions.RunForAgent(AppActions.InstallDotnetSdk)?.English);
        ConfirmDialog asked = Question(window, stages);
        Assert.Equal($"Let an agent install the .NET SDK {sdk.Version}?", asked.Title);
        Assert.True(window.Actions.Work.Of(AppActions.InstallDotnetSdk)?.Stage.Shown == $"Waiting for the person to allow installing the .NET SDK {sdk.Version}",
            $"The agent's install waits saying {window.Actions.Work.Of(AppActions.InstallDotnetSdk)?.Stage.Shown}");
        Ui.ClickButton(asked, "Don't Install");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null, "the agent's install to end", TimeSpan.FromMinutes(1));
        Assert.Equal($"The person did not allow installing the .NET SDK {sdk.Version}, so nothing was installed", window.Status);
        Assert.False(Directory.Exists(Installs), $"The install the person declined made {Installs}");
        window.Close();

        MainWindow own = new() { Width = 1200, Height = 800, StartsLanguageServer = false, AgentsOwn = true };
        own.Show();
        Ui.Settle();
        Assert.Equal(Refusals.AgentInstalls.Shown, own.Actions.WhyNot(AppActions.InstallDotnetSdk, own.Actions.Context().ForAgent())?.Shown);
        own.Close();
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

    /// <summary>Install .NET SDK of an archive of these entries, refused in words starting <paramref name="said"/>: what the
    /// person's folder held is all it holds after.</summary>
    private void Refused(IReadOnlyDictionary<string, string> entries, string said)
    {
        StandIn sdk = Packed("10.0.999", entries);
        using StandInHttp feed = Feed(sdk, sdk.Sha512);
        string kept = TestFolders.Write(Installs, "kept.txt", "the person's\n");
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        Ui.Settle();

        List<string> stages = Stages(window);
        Ui.ClickButton(Asked(window), "Install");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null, () => $"the install to end: {Told(stages, window)}", TimeSpan.FromMinutes(1));

        Assert.True(window.Status?.StartsWith(said, StringComparison.Ordinal) == true, $"The install did not end saying '{said}': {Told(stages, window)}");
        Assert.Equal([kept], Directory.EnumerateFileSystemEntries(Installs));
        Assert.Equal(Refusals.NoDotnet.Shown, window.DotnetSaid);
        Assert.Null(Environment.GetEnvironmentVariable(RuntimeVariables.Root));
        window.Close();
    }

    private static string Runs(string runtime) => $$"""{ "runtimeOptions": { "framework": { "name": "Microsoft.NETCore.App", "version": "{{runtime}}" } } }""";

    /// <summary>A stand-in archive of these entries, each with these words, for this system.</summary>
    private StandIn Packed(string version, IReadOnlyDictionary<string, string> entries)
    {
        string from = Path.Combine(folder, "packed");
        foreach ((string entry, string text) in entries)
        {
            TestFolders.Write(from, entry, text);
        }
        string archive = Path.Combine(folder, OperatingSystem.IsWindows() ? "packed.zip" : "packed.tar.gz");
        using (FileStream into = File.Create(archive))
        {
            if (OperatingSystem.IsWindows())
            {
                using ZipArchive zip = new(into, ZipArchiveMode.Create);
                foreach (string entry in entries.Keys)
                {
                    zip.CreateEntryFromFile(Path.Combine(from, entry), entry, CompressionLevel.Fastest);
                }
            }
            else
            {
                using GZipStream gzip = new(into, CompressionLevel.Fastest);
                using TarWriter tar = new(gzip);
                foreach (string entry in entries.Keys)
                {
                    tar.WriteEntry(Path.Combine(from, entry), entry);
                }
            }
        }
        using FileStream read = File.OpenRead(archive);
        return new StandIn(archive, version, Convert.ToHexStringLower(SHA512.HashData(read)));
    }

    /// <summary>Install .NET SDK clicked in the banner, waited on until it asks.</summary>
    private static ConfirmDialog Asked(MainWindow window)
    {
        List<string> stages = Stages(window);
        Ui.ClickButton(window, "Install .NET SDK…");
        return Question(window, stages);
    }

    /// <summary>The question an Install .NET SDK under way puts to the person, once it does; one that ended without asking
    /// fails with each stage it said, what the window says it came to, and the end of the IDE's log.</summary>
    private static ConfirmDialog Question(MainWindow window, IReadOnlyList<string> stages)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any() || window.Actions.Work.Of(AppActions.InstallDotnetSdk) is null,
            () => $"Install .NET SDK to ask ({window.Actions.Work.Of(AppActions.InstallDotnetSdk)?.Stage.Shown}; {window.Status})", TimeSpan.FromMinutes(1));
        return DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().SingleOrDefault()
            ?? throw new InvalidOperationException($"Install .NET SDK asked nothing. It said: {string.Join(" | ", stages)}. The window says: {window.Status}{Ui.IdeLogTail()}"));
    }

    /// <summary>Each stage Install .NET SDK says in this window from now on, as it says it.</summary>
    private static List<string> Stages(MainWindow window)
    {
        List<string> stages = [];
        window.Actions.Work.Changed += (_, change) =>
        {
            if (change.Work.Id == AppActions.InstallDotnetSdk && !change.Ended)
            {
                stages.Add(change.Work.Stage.Shown);
            }
        };
        return stages;
    }

    /// <summary>What an install told the person, for a failure, since CI keeps no log: each stage it said but its download's
    /// megabytes, what the window says it came to, and the IDE log's lines of it (one held by another program names Windows'
    /// error and the holder).</summary>
    private static string Told(IEnumerable<string> stages, MainWindow window)
    {
        IEnumerable<string> said = stages.Distinct().Where(s => !(s.StartsWith("Downloading the .NET SDK ", StringComparison.Ordinal) && s.Contains(": ", StringComparison.Ordinal)));
        IEnumerable<string> logged = Ui.IdeLog().Split('\n').Where(l => l.Contains("Install .NET SDK", StringComparison.Ordinal));
        return $"it said {string.Join(" | ", said)}; the window says {window.Status}; the IDE's log says:\n{string.Join('\n', logged)}";
    }

    /// <summary>A solution of one console project of the test projects' .NET; its path.</summary>
    private static string Shop(string folder)
    {
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Console());
        TestFolders.Write(folder, "App/Program.cs", "System.Console.WriteLine(\"Shop\");\n");
        return Path.Combine(folder, "Shop.slnx");
    }

    /// <summary>A stand-in of an SDK's archive: where it is, the SDK's version, and its SHA-512.</summary>
    private sealed record StandIn(string Path, string Version, string Sha512);

    /// <summary>The release metadata of one channel naming <paramref name="sdk"/> for this system, its hash given, and the
    /// archive; <paramref name="newer"/>, where given, a newer SDK of the channel, listed with no archive to fetch.</summary>
    private static StandInHttp Feed(StandIn sdk, string hash, string? newer = null)
    {
        string system = DotnetReleases.ThisSystem();
        string name = $"dotnet-sdk-{system}{(OperatingSystem.IsWindows() ? ".zip" : ".tar.gz")}";
        string file = $"/Sdk/{sdk.Version}/dotnet-sdk-{sdk.Version}-{system}{(OperatingSystem.IsWindows() ? ".zip" : ".tar.gz")}";
        string at = string.Empty;
        StandInHttp feed = new(async exchange =>
        {
            if (exchange.Path == "/releases-index.json")
            {
                await exchange.ReplyAsync(200, "application/json",
                    $$"""{ "releases-index": [ { "channel-version": "{{Channel}}", "support-phase": "active", "releases.json": "{{at}}/{{Channel}}/releases.json" } ] }""");
            }
            else if (exchange.Path == $"/{Channel}/releases.json")
            {
                await exchange.ReplyAsync(200, "application/json", $$"""
                    { "channel-version": "{{Channel}}", "releases": [ { "release-version": "{{Channel}}.0", "sdks": [ { "version": "{{sdk.Version}}", "runtime-version": "",
                      "files": [ { "name": "{{name}}", "rid": "{{system}}", "url": "{{at}}{{file}}", "hash": "{{hash}}" } ] } {{(newer is null ? string.Empty : $$"""
                      , { "version": "{{newer}}", "runtime-version": "", "files": [ { "name": "{{name}}", "rid": "{{system}}", "url": "{{at}}/Sdk/{{newer}}/{{name}}", "hash": "{{hash}}" } ] }
                      """)}} ] } ] }
                    """);
            }
            else if (exchange.Path == file && exchange.Method == "HEAD")
            {
                await exchange.HeadAsync(200, "application/octet-stream", new FileInfo(sdk.Path).Length);
            }
            else if (exchange.Path == file)
            {
                await using FileStream body = File.OpenRead(sdk.Path);
                await exchange.HeadAsync(200, "application/octet-stream", body.Length);
                await body.CopyToAsync(exchange.Stream, exchange.Ending);
            }
            else
            {
                await exchange.ReplyAsync(404, "text/plain", "not here");
            }
        });
        at = feed.Root;
        Environment.SetEnvironmentVariable(DotnetReleases.Variable, feed.Root + "/");
        return feed;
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
        using FileStream read = File.OpenRead(archive);
        return new StandIn(archive, version, Convert.ToHexStringLower(SHA512.HashData(read)));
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
