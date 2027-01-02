using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Vcs;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A folder the person has not trusted, as their own window opens it: the question asked once and kept, a parent
/// trusted covering the folders in it, a folder in a Git repository trusted with the repository, none of the folder's code
/// run (its targets, its Git configuration's programs, the C# server, its own TypeScript) and no remote reached until Trust
/// Folder, and then each; its trust taken back in Settings, and its answer forgotten.</summary>
public sealed class WorkspaceTrustTests
{
    /// <summary>A folder not trusted runs none of its code until the person trusts it, saying so where that leaves nothing to
    /// show, and trusting starts what was held back: its targets, Git's programs, the monitor and the language server, its
    /// XAML read asking no share but the person's package cache, its own TypeScript where the carried one served meanwhile, a
    /// project added to its solution without the restore that would run its MSBuild files, a mobile project kept from before
    /// with none of its targets run, the SDK its or a global.json above names, and no build or compose run from beside the toolbar.</summary>
    [AvaloniaFact]
    public void An_untrusted_folder_runs_none_of_its_code_until_the_person_trusts_it()
    {
        Flow.StepApart<WorkspaceTrustTests>("an untrusted folder runs none of its code until trusted then its targets git monitor and language server run", t => t.An_untrusted_folder_runs_none_of_its_code_until_trusted_then_its_targets_git_monitor_and_language_server_run());
        Flow.StepApart<WorkspaceTrustTests>("a folder not trusted has its XAML read asking the disk of no share its assets file or its XAML names but the person's own package cache", t => t.A_folder_not_trusted_has_its_XAML_read_asking_the_disk_of_no_share_its_assets_file_or_its_XAML_names_but_the_persons_own_package_cache());
        Flow.StepApart<WorkspaceTrustTests>("an untrusted folder is served by the carried TypeScript until trusted then by its own", t => t.An_untrusted_folder_is_served_by_the_carried_TypeScript_until_trusted_then_by_its_own());
        Flow.StepApart<WorkspaceTrustTests>("a project added to a solution not trusted is made without its restore which would run the folder's MSBuild files", t => t.A_project_added_to_a_solution_not_trusted_is_made_without_its_restore_which_would_run_the_folders_MSBuild_files());
        Flow.StepApart<WorkspaceTrustTests>("a mobile project kept from before is shown in a folder not trusted and none of its targets run until trusted", t => t.A_mobile_project_kept_from_before_is_shown_in_a_folder_not_trusted_and_none_of_its_targets_run_until_trusted());
        Flow.StepApart<WorkspaceTrustTests>("a folder not trusted never runs the SDK its global.json names until trusted", t => t.A_folder_not_trusted_never_runs_the_sdk_its_global_json_names_until_trusted());
        Flow.StepApart<WorkspaceTrustTests>("a trusted folder never runs the SDK a global.json above it names until that folder is trusted too", t => t.A_trusted_folder_never_runs_the_sdk_a_global_json_above_it_names_until_that_folder_is_trusted_too());
        Flow.StepApart<WorkspaceTrustTests>("a project that a solution names on another computer is listed as being there and found once the folder is trusted", t => t.A_project_on_another_computer_is_listed_as_there_and_found_once_trusted());
        Flow.StepApart<WorkspaceTrustTests>("a folder not trusted builds and runs nothing of its own from a XAML preview or a compose file's run icon", t => t.A_folder_not_trusted_builds_and_runs_nothing_of_its_own_from_a_XAML_preview_or_a_compose_files_run_icon());
    }

    /// <summary>Trust is the person's: asked once and kept, a parent covering its folders and a folder in a Git
    /// repository trusted with the repository, a kept trust below the repository's top asked again naming it, a new
    /// solution made in a repository not trusted opening untrusted, and trust taken back in Settings ending the
    /// language server, saying what runs on, greying its Rerun and asking again at the next open.</summary>
    [AvaloniaFact]
    public void Trust_is_asked_once_kept_covers_what_it_should_and_is_taken_back_only_in_settings()
    {
        Flow.StepApart<WorkspaceTrustTests>("the trust question is asked once and kept and a parent folder trusted covers the folders in it", t => t.The_trust_question_is_asked_once_and_kept_and_a_parent_folder_trusted_covers_the_folders_in_it());
        Flow.StepApart<WorkspaceTrustTests>("a folder in a Git repository is trusted with the repository whose build files its project then evaluates with", t => t.A_folder_in_a_Git_repository_is_trusted_with_the_repository_whose_build_files_its_project_then_evaluates_with());
        Flow.StepApart<WorkspaceTrustTests>("a project of a folder not trusted offers under its Dependencies to trust it and one not there says so and has none", t => t.A_project_of_a_folder_not_trusted_offers_under_its_Dependencies_to_trust_it_and_one_not_there_says_so_and_has_none());
        Flow.StepApart<WorkspaceTrustTests>("a trust kept of a folder below its repository's top is asked again naming the repository", t => t.A_trust_kept_of_a_folder_below_its_repositorys_top_is_asked_again_naming_the_repository());
        Flow.StepApart<WorkspaceTrustTests>("a no kept of a folder below its worktree's top is the worktree's", t => t.A_no_kept_of_a_folder_below_its_worktrees_top_is_the_worktrees());
        Flow.StepApart<WorkspaceTrustTests>("a no said of a folder in one trusted before stands", t => t.A_no_said_of_a_folder_in_one_trusted_before_stands());
        Flow.StepApart<WorkspaceTrustTests>("a new solution made in a Git repository not trusted is not trusted and opens asking of the repository", t => t.A_new_solution_made_in_a_Git_repository_not_trusted_is_not_trusted_and_opens_asking_of_the_repository());
        Flow.StepApart<WorkspaceTrustTests>("a folder with a link to another computer is asked of before it opens naming it and once for each", t => t.A_folder_with_a_link_to_another_computer_is_asked_of_before_it_opens_naming_it_and_once_for_each());
        Flow.StepApart<WorkspaceTrustTests>("trust taken back in Settings ends the language server says what runs on and forgotten asks again at the next open", t => t.Trust_taken_back_in_Settings_ends_the_language_server_says_what_runs_on_and_forgotten_asks_again_at_the_next_open());
    }

    /// <summary>A file Git stores through a filter runs no filter in a folder not trusted: it is offered for commit,
    /// rolled back, stashed and checked out only once the folder is trusted.</summary>
    [AvaloniaFact]
    public void A_file_git_stores_through_a_filter_is_written_or_committed_only_once_the_folder_is_trusted()
    {
        Flow.StepApart<WorkspaceTrustTests>("a file stored through a git filter is offered for commit only once the folder is trusted", t => t.A_file_stored_through_a_git_filter_is_offered_for_commit_only_once_the_folder_is_trusted());
        Flow.StepApart<WorkspaceTrustTests>("rollback stash and checkout writing out a file stored through a git filter are offered only once the folder is trusted", t => t.Rollback_stash_and_checkout_writing_out_a_file_stored_through_a_git_filter_are_offered_only_once_the_folder_is_trusted());
    }

    /// <summary>C# files of folders outside the open, trusted one: a file-based program's opened there, and one that becomes a
    /// program as a line is typed into it, are built by the language server only where their own folder is trusted. Of each
    /// pair the trusted one, given after the other, says when both would have been built. Trust given while the file is open
    /// has it built then, and taken back, no longer.</summary>
    [AvaloniaFact]
    public void A_program_of_another_folder_opened_in_a_trusted_window_is_built_only_once_its_own_folder_is_trusted()
    {
        string home = PathNames.Canonical(TestFolders.Create("programs-home-"));
        string marks = PathNames.Canonical(TestFolders.Create("programs-marks-"));
        TestFolders.Write(home, "Home.csproj", TestProjects.Console());
        TestFolders.Write(home, "Program.cs", "System.Console.WriteLine(\"Home\");\n");
        string stranger = Beside("stranger"), known = Beside("known");
        using IDisposable asked = WorkspaceTrust.Ask(stranger);
        MainWindow window = Ui.OpenFolder(home);
        try
        {
            Assert.Null(window.OpenFile(Path.Combine(home, "Program.cs")));
            Ui.WaitFor(() => window.Session.CSharp?.Session is { IsLoaded: true }, "the trusted project loaded by the language server", TimeSpan.FromMinutes(3));

            Assert.Null(window.OpenFile(Path.Combine(stranger, "tool.cs")));
            Assert.Null(window.OpenFile(Path.Combine(known, "tool.cs")));
            Ui.WaitFor(() => Built("known"), "the program of the trusted folder built by the language server", TimeSpan.FromMinutes(3));
            Assert.False(Built("stranger"), "A program opened from a folder not trusted was built, which ran that folder's MSBuild targets with nobody asked");
            Assert.Null(window.TrustSaid);

            // Read as any loose file is, it keeps .NET's types, and the window says which folder isn't trusted.
            Assert.Null(window.OpenFile(Path.Combine(stranger, "tool.cs")));
            Assert.Equal(Clauses.Below(Words.Verbatim(PathNames.Shown(stranger, null)), Refusals.Untrusted).Shown, window.TrustSaid);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "System.Console.");
            Ui.WaitFor(() =>
            {
                Ui.Run(window, AppActions.Complete);
                return window.Assist.CompletionLabels.Contains("WriteLine");
            }, () => $".NET's types completed in a program not trusted; it offers {string.Join(", ", window.Assist.CompletionLabels.Take(10))}", TimeSpan.FromMinutes(2));
            Ui.Press(window, "Escape");

            Forget();
            foreach (string folder in (string[])[stranger, known])
            {
                Assert.Null(window.OpenFile(Path.Combine(folder, "plain.cs")));
                window.EditorArea.CodeEditor.GoTo(new Passenger.Text.TextPosition(0, 0));
                Ui.Press(window, "Enter");
                window.EditorArea.CodeEditor.GoTo(new Passenger.Text.TextPosition(0, 0));
                window.KeyTextInput("#:property Nullable=enable");
                window.Perform(AppActions.Save);
                Ui.Settle();
            }
            Ui.WaitFor(() => Built("known"), "the file made a program in the trusted folder built by the language server", TimeSpan.FromMinutes(3));
            Assert.False(Built("stranger"), "A file of a folder not trusted was built once a line made it a program, which ran that folder's MSBuild targets");

            Assert.Null(window.OpenFile(Path.Combine(stranger, "tool.cs")));
            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Assert.Equal(stranger, Asked(window).Trusting);
            Ui.ClickButton(Asked(window), WindowWords.Trust.English);
            // Each to its round's end, so nothing begun while the folder is trusted lands after it no longer is.
            Ui.WaitFor(() => Rested("stranger", "tool.cs") && Rested("stranger", "plain.cs"),
                () => $"the open programs of the folder built and restored once it is trusted: {Marks("stranger")}", TimeSpan.FromMinutes(3));
            Assert.Null(window.TrustSaid);

            WorkspaceTrust.TakeBack(stranger);
            Ui.Settle();
            Forget();
            foreach (string folder in (string[])[stranger, known])
            {
                File.AppendAllText(Path.Combine(folder, "tool.cs"), "System.Console.WriteLine(\"more\");\n");
                Ui.Settle();
            }
            Ui.WaitFor(() => Built("known"), "the trusted folder's program built again as its file changed", TimeSpan.FromMinutes(3));
            Assert.False(Built("stranger"), $"A program was built again after its folder's trust was taken back: {Marks("stranger")}");
        }
        finally
        {
            window.Close();
            WorkspaceTrust.TakeBack(stranger);
        }

        string Beside(string name)
        {
            string folder = PathNames.Canonical(TestFolders.Create($"programs-{name}-"));
            TestFolders.Write(folder, "tool.cs", "#:property Nullable=enable\nSystem.Console.WriteLine(\"tool\");\n");
            TestFolders.Write(folder, "plain.cs", "System.Console.WriteLine(\"plain\");\n");
            TestFolders.Write(folder, "Directory.Build.targets", $"""
                <Project InitialTargets="Mark">
                  <PropertyGroup>
                    <Step>built</Step>
                    <Step Condition="'$(MSBuildRestoreSessionId)' != ''">restored</Step>
                  </PropertyGroup>
                  <Target Name="Mark">
                    <WriteLinesToFile File="{Path.Combine(marks, name)}-$(MSBuildProjectName)" Lines="$(Step)" />
                  </Target>
                </Project>
                """);
            return folder;
        }

        bool Built(string name) => Directory.GetFiles(marks, $"{name}-*").Length > 0;

        // A program's round is over once it is built again with what its restore put in place.
        bool Rested(string name, string program) => File.Exists(Path.Combine(marks, $"{name}-{program}"))
            && File.ReadAllLines(Path.Combine(marks, $"{name}-{program}")) is { Length: > 0 } steps && steps.Contains("restored") && steps[^1] == "built";

        string Marks(string name) => string.Join(", ", Directory.GetFiles(marks, $"{name}-*").Select(mark => $"{Path.GetFileName(mark)} {string.Join(" ", File.ReadAllLines(mark))}"));

        void Forget()
        {
            foreach (string mark in Directory.GetFiles(marks))
            {
                File.Delete(mark);
            }
        }
    }

    /// <summary>A project file of a folder outside the open, trusted one is evaluated only where its own folder is trusted: the
    /// SDK package it names, from the feed its folder's nuget.config names, reaches the person's package cache no sooner. A
    /// trusted folder with the same files, opened after, says when both would have.</summary>
    [AvaloniaFact]
    public void A_project_file_of_another_folder_opened_in_a_trusted_window_is_evaluated_only_once_its_own_folder_is_trusted()
    {
        string home = PathNames.Canonical(TestFolders.Create("projects-home-"));
        TestFolders.Write(home, "Home.csproj", TestProjects.Console());
        TestFolders.Write(home, "Program.cs", "System.Console.WriteLine(\"Home\");\n");
        string made = $"{Environment.ProcessId}.{Guid.NewGuid():N}"[..20].Replace('.', 'x');
        string stranger = Beside("stranger"), known = Beside("known");
        string cache = Passenger.Packages.NuGetSettings.PersonsPackageCache() ?? throw new InvalidOperationException("The tests' package cache is not known");
        using IDisposable asked = WorkspaceTrust.Ask(stranger);
        MainWindow window = Ui.OpenFolder(home, languageServer: false);
        try
        {
            Assert.Null(window.OpenFile(Path.Combine(stranger, "Other.csproj")));
            Assert.Null(window.OpenFile(Path.Combine(known, "Other.csproj")));
            Ui.WaitFor(() => Fetched("known"), "the SDK package of the trusted folder's project fetched as it is evaluated", TimeSpan.FromMinutes(2));
            Ui.Settle();
            Assert.False(Fetched("stranger"), "A project file opened from a folder not trusted was evaluated, which put a package of that folder's choosing into the person's package cache");
            Assert.Null(window.TrustSaid);

            Assert.Null(window.OpenFile(Path.Combine(stranger, "Other.csproj")));
            Assert.Equal(Clauses.Below(Words.Verbatim(PathNames.Shown(stranger, null)), Refusals.Untrusted).Shown, window.TrustSaid);
            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.ClickButton(Asked(window), WindowWords.Trust.English);
            Ui.WaitFor(() => Fetched("stranger"), "the open project file evaluated once its folder is trusted", TimeSpan.FromMinutes(2));
            Assert.Null(window.TrustSaid);
        }
        finally
        {
            window.Close();
            WorkspaceTrust.TakeBack(stranger);
            foreach (string name in (string[])["stranger", "known"])
            {
                TestFolders.Delete(Path.Combine(cache, Named(name)));
            }
        }

        string Named(string name) => $"passenger.test.{name}.{made}";

        bool Fetched(string name) => Directory.Exists(Path.Combine(cache, Named(name)));

        string Beside(string name)
        {
            string folder = PathNames.Canonical(TestFolders.Create($"projects-{name}-"));
            Directory.CreateDirectory(Path.Combine(folder, "feed"));
            using (System.IO.Compression.ZipArchive package = System.IO.Compression.ZipFile.Open(Path.Combine(folder, "feed", $"{Named(name)}.1.0.0.nupkg"), System.IO.Compression.ZipArchiveMode.Create))
            {
                foreach ((string file, string text) in new[]
                {
                    ($"{Named(name)}.nuspec", $"<package><metadata><id>{Named(name)}</id><version>1.0.0</version><authors>a</authors><description>a</description></metadata></package>"),
                    ("Sdk/Sdk.props", "<Project />"), ("Sdk/Sdk.targets", "<Project />"),
                })
                {
                    using StreamWriter writer = new(package.CreateEntry(file).Open());
                    writer.Write(text);
                }
            }
            TestFolders.Write(folder, "nuget.config", "<configuration><packageSources><clear /><add key=\"own\" value=\"feed\" /></packageSources></configuration>");
            TestFolders.Write(folder, "Other.csproj", $"<Project Sdk=\"{Named(name)}/1.0.0\" />");
            return folder;
        }
    }

    private void An_untrusted_folder_runs_none_of_its_code_until_trusted_then_its_targets_git_monitor_and_language_server_run()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-"));
        // Outside the folder, whose watcher would hear each mark and have Git's status read again, marking it again.
        string marks = PathNames.Canonical(TestFolders.Create("untrusted-marks-"));
        string built = Path.Combine(marks, "built.marker");
        string monitored = Path.Combine(marks, "monitored.marker");
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "System.Console.WriteLine(\"Hello\");\n");
        File.WriteAllText(Path.Combine(folder, "Directory.Build.targets"),
            $"<Project>\n  <Target Name=\"Mark\" BeforeTargets=\"CoreCompile\">\n    <Exec Command=\"echo ran &gt; &quot;{built}&quot;\" />\n  </Target>\n</Project>\n");
        TestGit.Run(folder, "init", "-q");
        TestGit.Run(folder, "add", "Program.cs");
        string monitor = Path.Combine(folder, ".git", "monitor.sh");
        File.WriteAllText(monitor, $"#!/bin/sh\necho ran > '{monitored.Replace('\\', '/')}'\nexit 1\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(monitor, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        TestGit.Run(folder, "config", GitConfigKeys.CoreFsmonitor, monitor.Replace('\\', '/'));
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();

            Assert.Equal(Refusals.Untrusted.Shown, window.TrustSaid);
            Assert.True(window.Vcs.Branch is { Length: > 0 }, "Git's status was not read in the folder not trusted, where it runs without the repository's programs");
            Assert.False(File.Exists(monitored), "Git ran the repository's fsmonitor in a folder not trusted");
            Assert.Null(window.Session.CSharp);
            Assert.Equal(0, window.Session.Models.Evaluations);
            Assert.Equal(0, window.Session.DesignTimeBuilds.Builds);
            Assert.False(File.Exists(built), "A design-time build ran Directory.Build.targets' Exec in a folder not trusted");
            Assert.Empty(Directory.EnumerateFiles(folder, "project.assets.json", SearchOption.AllDirectories));
            // Choose Build Configuration too: its projects, never evaluated here, offer none until the folder is trusted.
            foreach (string action in (string[])[AppActions.Build, AppActions.RunProgram, AppActions.Debug, AppActions.RunAllTests, AppActions.Profile,
                AppActions.Push, AppActions.Fetch, AppActions.UpdateProject, AppActions.ChooseBuildConfiguration])
            {
                Assert.Equal(Refusals.Untrusted.Shown, window.Actions.WhyNot(action, window.Actions.Context())?.Shown);
            }
            // The toolbar's buttons for them grey with them, their tips saying why.
            Button[] starts = [.. ((string[])["BuildButton", "RunButton", "DebugButton", "ProfileButton"]).Select(name => window.FindControl<Button>(name)!)];
            foreach (Button start in starts)
            {
                Assert.True(!start.IsEnabled && Ui.WordsOf(start, ToolTip.TipProperty).EndsWith(": " + Refusals.Untrusted.Shown, StringComparison.Ordinal),
                    $"The toolbar's {start.Name} in a folder not trusted was to grey saying so; it says \"{Ui.WordsOf(start, ToolTip.TipProperty)}\", enabled: {start.IsEnabled}");
            }
            // What needs the language server or the projects' evaluations says why there is none, never that nothing is there.
            window.OpenFile(Path.Combine(folder, "Program.cs"));
            Ui.Settle();
            foreach (string action in (string[])[AppActions.FindUsages, AppActions.GoToDeclaration, AppActions.CallHierarchy, AppActions.TypeHierarchy, AppActions.RunHere,
                AppActions.ShowDependencyMap, AppActions.ShowInClassDiagram, AppActions.RunInspectionByName])
            {
                Assert.True(window.Actions.WhyNot(action, window.Actions.Context())?.Shown == Refusals.Untrusted.Shown,
                    $"{action} in a file of a folder not trusted was to grey saying so; it says: {window.Actions.WhyNot(action, window.Actions.Context())?.Shown ?? "nothing, and runs"}");
            }
            // Asked anyway, the map, an inspection, Aspire's resources and an agent's tool say it in the same words (#2997).
            Assert.Equal(Refusals.Untrusted.Shown, Ui.Await(window.ShowDependencyMapAsync(window.Actions.Context()), "the Dependency Map in a folder not trusted")?.Shown);
            Hearing inspected = ActionWork.Hear();
            Ui.Await(window.RunInspectionAsync(new Passenger.Roslyn.Extension.EditorConfigDiagnostic("CA1822", "Mark members as static", "Performance", "warning", true,
                "Microsoft.CodeAnalysis.NetAnalyzers", null)), "an inspection run in a folder not trusted");
            Assert.Equal(Refusals.Untrusted.Shown, inspected.Outcome?.Said.Shown);
            Passenger.App.Run.RunConfigurationsDialog configurations = window.ShowRunConfigurations();
            Task<IReadOnlyList<Passenger.Roslyn.Extension.AspireRunResource>> resources = configurations.ReadAspireServices!(
                new Passenger.App.Run.RunConfiguration { Name = "Shop", Project = Path.Combine(folder, "Shop.csproj"), Aspire = true }, CancellationToken.None);
            Ui.Await(resources.Ended(), "Aspire's resources read for Edit Configurations");
            configurations.Close();
            Assert.Equal(Refusals.Untrusted.English, resources.Exception?.InnerException?.Message);
            Task<Passenger.App.Mcp.DependencyLevel> read = new Passenger.App.Mcp.PassengerTools(window).Dependencies();
            Ui.Await(read.Ended(), "an agent's dependencies in a folder not trusted");
            Assert.Equal(Refusals.Untrusted.English, read.Exception?.InnerException?.Message);
            Assert.True(window.Tests.Tree.EmptyText.Shown == Refusals.Untrusted.Shown, $"The Unit Tests window was to say the folder is not trusted; it says: {window.Tests.Tree.EmptyText.Shown}");
            window.Perform(AppActions.ShowNuGet);
            NuGetView nuget = window.NuGet;
            Ui.WaitFor(() => nuget.ListSays == Refusals.Untrusted.Shown, () => $"the NuGet window to say the folder is not trusted, where it says: {nuget.ListSays}");
            window.Perform(AppActions.ShowProblems);
            foreach (ProblemsTab tab in (ProblemsTab[])[ProblemsTab.File, ProblemsTab.Toolset])
            {
                window.BottomPanel.Problems.Shown = tab;
                Ui.WaitFor(() => ProblemsSay(window) == Refusals.Untrusted.Shown, () => $"Problems' {tab} tab to say the folder is not trusted, where it says: {ProblemsSay(window)}");
            }

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.WaitFor(() => File.Exists(monitored), "Git's status to run the repository's fsmonitor once the folder is trusted");
            Ui.WaitFor(() => File.Exists(built), () => $"a design-time build to run Directory.Build.targets' Exec once the folder is trusted (the C# server {window.Session.CSharp?.State ?? "never started"})",
                TimeSpan.FromMinutes(3));
            Assert.Null(window.TrustSaid);
            Assert.True(starts.All(start => start.IsEnabled), "The toolbar's Build, Run, Debug and Profile stayed greyed once the folder was trusted");
            Assert.True(window.Session.Models.Evaluations > 0, "The projects were not evaluated once the folder was trusted");
            Ui.WaitFor(() => window.Tests.Tree.EmptyText.Shown != Refusals.Untrusted.Shown, () => $"the Unit Tests window to say what the trusted folder's projects hold, where it says: {window.Tests.Tree.EmptyText.Shown}");
            Ui.WaitFor(() => nuget.ListSays != Refusals.Untrusted.Shown, () => $"the NuGet window to say what the trusted folder's projects hold, where it says: {nuget.ListSays}");
            foreach (ProblemsTab tab in (ProblemsTab[])[ProblemsTab.Toolset, ProblemsTab.File])
            {
                window.BottomPanel.Problems.Shown = tab;
                Ui.WaitFor(() => ProblemsSay(window) != Refusals.Untrusted.Shown, () => $"Problems' {tab} tab to say what the trusted folder holds, where it says: {ProblemsSay(window)}");
            }
            Assert.Null(window.Actions.WhyNot(AppActions.Build, window.Actions.Context())?.Shown);
            Assert.Null(window.Actions.WhyNot(AppActions.Fetch, window.Actions.Context())?.Shown);
            Ui.WaitFor(() => window.Actions.WhyNot(AppActions.ChooseBuildConfiguration, window.Actions.Context())?.Shown is null,
                () => $"the build configurations offered once the folder is trusted, where Choose Build Configuration says {window.Actions.WhyNot(AppActions.ChooseBuildConfiguration, window.Actions.Context())?.Shown}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A share's stand-in, whose files are there for whoever asks: what the solution, its profiles and its shared and
    /// Compose projects name there is not found before the folder is trusted, and is after, with nobody reading it again.</summary>
    private void A_project_on_another_computer_is_listed_as_there_and_found_once_trusted()
    {
        string folder = PathNames.Canonical(TestFolders.Create("elsewhere-")), share = PathNames.Canonical(TestFolders.Create("elsewhere-share-"));
        string far = TestFolders.Write(share, "one/Far/Far.csproj", TestProjects.Library()), compose = TestFolders.Write(share, "one/compose.yml", "services: {}\n");
        TestFolders.Write(folder, "Near/Near.csproj", TestProjects.Library());
        string run = TestFolders.Write(folder, "Run/Run.dcproj", $"<Project Sdk=\"Microsoft.Docker.Sdk\"><PropertyGroup><DockerComposeBaseFilePath>{compose[..^4]}</DockerComposeBaseFilePath></PropertyGroup></Project>\n");
        TestFolders.Write(folder, "Shop.slnx", $"<Solution><Project Path=\"Near/Near.csproj\" /><Project Path=\"{far}\" /><Project Path=\"Run/Run.dcproj\" /></Solution>\n");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        FoundPaths.StandInShare = share;
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            ProjectModel Far() => window.Session.Workspace!.Projects.Single(p => p.Name == "Far");
            Assert.Equal((false, true), (Far().Exists, Far().IsElsewhere));
            ExplorerNode row = window.ExplorerView.Tree.Rows.Single(r => r.Name == "Far");
            Assert.Equal(ExplorerWords.Elsewhere, row.Detail);
            Assert.Empty(Passenger.App.Containers.ContainerConfigurations.ItemsOf(run));

            WorkspaceTrust.Trust([folder]);
            window.Session.Trust();
            Ui.WaitFor(() => Far().Exists, "the project on the other computer to be found once the folder is trusted");
            Assert.False(Far().IsElsewhere);
            Assert.NotEqual(ExplorerWords.Elsewhere, window.ExplorerView.Tree.Rows.Single(r => r.Name == "Far").Detail);
            Assert.Single(Passenger.App.Containers.ContainerConfigurations.ItemsOf(run));
        }
        finally
        {
            window.Close();
            FoundPaths.StandInShare = null;
            WorkspaceTrust.TakeBack(folder);
        }
    }

    /// <summary>Beside the toolbar's Build and Run, what would build or run a folder not trusted is refused too: Build for
    /// XAML Preview greys and the preview starts no previewer, a build asked of the window any other way (an editor's Play,
    /// a preview's) is refused before MSBuild reads the project, and a compose service's run icon runs nothing, refused
    /// before Compose is asked.</summary>
    private void A_folder_not_trusted_builds_and_runs_nothing_of_its_own_from_a_XAML_preview_or_a_compose_files_run_icon()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-beside-"));
        string marks = PathNames.Canonical(TestFolders.Create("untrusted-beside-marks-"));
        string built = Path.Combine(marks, "built.marker");
        // Its target runs first in any build of it, a restore's too.
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk" InitialTargets="Mark">
              <PropertyGroup>
                <OutputType>WinExe</OutputType>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Avalonia" Version="{AvaloniaApp.Version}" />
              </ItemGroup>
              <Target Name="Mark">
                <WriteLinesToFile File="{built}" Lines="built" Overwrite="true" />
              </Target>
            </Project>

            """);
        string view = Path.Combine(folder, "MainWindow.axaml");
        File.WriteAllText(view, """
            <Window xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Shop.MainWindow">
                <TextBlock Text="Hello" />
            </Window>

            """);
        string compose = Path.Combine(folder, "compose.yaml");
        File.WriteAllText(compose, "services:\n  web:\n    image: passenger-never-pulled\n");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Assert.Null(window.OpenFile(view));
            Ui.Settle();
            Assert.Equal(Refusals.Untrusted.Shown, window.Actions.WhyNot(AppActions.BuildForPreview, window.Actions.Context())?.Shown);
            // Nor does its preview start a previewer on what the folder holds built, saying why in its place.
            Assert.True(window.Perform(AppActions.XamlPreview), $"XAML Preview was refused: {window.Status}");
            Ui.WaitFor(() => window.PreviewOf(window.EditorArea.Active!)?.Status.Shown == Refusals.Untrusted.Shown,
                () => $"the XAML preview to say the folder is not trusted, not '{window.PreviewOf(window.EditorArea.Active!)?.Status.Shown}'");
            Passenger.App.Run.BuildOutcome? outcome = null;
            window.Build(Passenger.App.Run.BuildKind.Build, then: ended => outcome = ended);
            Ui.Settle();
            Assert.True(outcome is { Status: Passenger.App.Run.BuildStatus.Refused } refused && refused.Message.Shown == Refusals.Untrusted.Shown,
                $"A build asked of a folder not trusted ended {outcome?.Status}: {outcome?.Message.Shown}");
            Assert.False(File.Exists(built), "A build ran the project's target in a folder not trusted");

            Assert.Null(window.OpenFile(compose));
            Ui.Settle();
            RunTarget service = Assert.Single(window.RunTargets(window.EditorArea.Active!), t => t.Service == "web");
            Assert.Equal(Refusals.Untrusted.Shown, Ui.Await(window.RunTarget(service), "the run icon's run of the compose service")?.Shown);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The assets file a folder not trusted holds (one committed with it) is read for its XAML, but no path its files
    /// name is asked of the disk where asking reaches a share's host, unless in the person's own package cache, theirs wherever
    /// it lies: no package folder the assets file names so, whose assembly the XAML would take, nor an include its XAML names
    /// so, said nothing of beside a missing one of its own. Shares stand in as spellings FoundPaths refuses: a share's of a
    /// folder this disk holds, and an include climbing to an automount root (each a device's on Windows).</summary>
    private void A_folder_not_trusted_has_its_XAML_read_asking_the_disk_of_no_share_its_assets_file_or_its_XAML_names_but_the_persons_own_package_cache()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-assets-"));
        string packages = PathNames.Canonical(TestFolders.Create("untrusted-assets-packages-"));
        string assembly = Path.Combine(packages, "shared.controls", "1.0.0", "lib", TestProjects.Framework, "Shared.Controls.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(assembly)!);
        File.Copy(typeof(FoundPaths).Assembly.Location, assembly);
        string share = OperatingSystem.IsWindows() ? @"\\.\" + packages : "/" + packages;
        Assert.True(FoundPaths.WhyNotAsked(share) is FoundPathRefusal.Share or FoundPathRefusal.Device && Directory.Exists(share),
            $"{share} is not a path FoundPaths refuses that this disk answers for, so the step holds nothing");
        string included = OperatingSystem.IsWindows() ? @"\\.\" + Path.Combine(folder, "Theme.axaml")
            : string.Concat(Enumerable.Repeat("../", folder.Split('/', StringSplitOptions.RemoveEmptyEntries).Length)) + "net/passenger-share.invalid/Theme.axaml";
        Assert.True(FoundPaths.WhyNotAsked(Path.GetFullPath(Path.Combine(folder, included))) is FoundPathRefusal.Automounted or FoundPathRefusal.Device,
            $"The include {included} reaches no path FoundPaths refuses, so the step holds nothing");
        // Avalonia from the person's own package cache, so the XAML's types are known and its includes checked.
        string cache = AvaloniaApp.Metadata("NuGetPackageRoot");
        // Spelled as a share's where the run's NuGet configuration stands for the person's; Windows keeps theirs, which names none.
        string persons = OperatingSystem.IsWindows() ? cache : "/" + cache;
        Assert.True(OperatingSystem.IsWindows() || (FoundPaths.WhyNotAsked(persons) is FoundPathRefusal.Share && Directory.Exists(persons)),
            $"{persons} is not a share's spelling of the person's package cache that this disk answers for, so the step holds nothing of it");
        string avalonia = $"avalonia/{AvaloniaApp.Version.ToLowerInvariant()}";
        string referenced = Directory.EnumerateDirectories(Path.Combine(cache, avalonia, "ref")).MaxBy(d => FrameworkNames.VersionOf(Path.GetFileName(d)))!;
        string compile = System.Text.Json.JsonSerializer.Serialize(Directory.EnumerateFiles(referenced, "*.dll")
            .ToDictionary(f => $"ref/{Path.GetFileName(referenced)}/{Path.GetFileName(f)}", _ => new Dictionary<string, string>()));
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>WinExe</OutputType>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Avalonia" Version="{AvaloniaApp.Version}" />
                <PackageReference Include="Shared.Controls" Version="1.0.0" />
              </ItemGroup>
            </Project>

            """);
        TestFolders.Write(folder, "obj/project.assets.json", $$"""
            {
              "version": 3,
              "targets": { "{{TestProjects.Framework}}": {
                "Avalonia/{{AvaloniaApp.Version}}": { "type": "package", "compile": {{compile}} },
                "Shared.Controls/1.0.0": { "type": "package", "compile": { "lib/{{TestProjects.Framework}}/Shared.Controls.dll": {} } } } },
              "libraries": {
                "Avalonia/{{AvaloniaApp.Version}}": { "type": "package", "path": "{{avalonia}}" },
                "Shared.Controls/1.0.0": { "type": "package", "path": "shared.controls/1.0.0" } },
              "packageFolders": { {{System.Text.Json.JsonSerializer.Serialize(persons)}}: {}, {{System.Text.Json.JsonSerializer.Serialize(share)}}: {} },
              "project": { "frameworks": { "{{TestProjects.Framework}}": { "frameworkReferences": { "Microsoft.NETCore.App": { "privateAssets": "all" } } } } }
            }

            """);
        string view = Path.Combine(folder, "MainWindow.axaml");
        File.WriteAllText(view, $"""
            <Window xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" x:Class="Shop.MainWindow">
                <Window.Styles>
                    <StyleInclude Source="{included}" />
                    <StyleInclude Source="Missing.axaml" />
                </Window.Styles>
                <TextBlock Text="Hello" />
            </Window>

            """);
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Assert.Null(window.OpenFile(view));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
            Passenger.Xaml.XamlProject read = Ui.Await(window.XamlService.For(document)!.Loaded, "MainWindow.axaml's project read")
                ?? throw new Xunit.Sdk.XunitException("MainWindow.axaml was not read as Avalonia's XAML");
            Assert.True(read.Inputs.AssetsFile is { } assets && PathNames.Same(assets, Path.Combine(folder, "obj", "project.assets.json")),
                $"The XAML was read with the assets file {read.Inputs.AssetsFile ?? "none"}, not the folder's own");
            string[] reached = [.. read.Inputs.References.Concat(read.Inputs.PackageFolders.Values).Where(p => p.Contains("shared.controls", StringComparison.OrdinalIgnoreCase))];
            Assert.True(reached.Length == 0, $"The XAML of a folder not trusted took [{string.Join(", ", reached)}] from the package folder its assets file names as {share}, asking the disk of it");
            Assert.True(read.Inputs.References.Any(r => Path.GetFileName(r) == "Avalonia.Controls.dll" && r.StartsWith(persons, StringComparison.Ordinal)),
                $"The XAML took no Avalonia.Controls.dll from the person's own package cache ({Passenger.Packages.NuGetSettings.PersonsPackageCache() ?? "none read"}), which the assets file names as {persons}, so a person whose cache is on a share has no package's types in XAML: [{string.Join(", ", read.Inputs.References.Where(r => r.Contains("avalonia", StringComparison.OrdinalIgnoreCase)))}]");
            Ui.WaitFor(() => document.Markers.Any(m => m.Message.Contains("'Missing.axaml'", StringComparison.Ordinal)), "the folder's own include that is not there said to be missing");
            string[] said = [.. document.Markers.Select(m => m.Message).Where(m => m.Contains(included, StringComparison.Ordinal))];
            Assert.True(said.Length == 0, $"The XAML of a folder not trusted said of its include {included} \"{string.Join("; ", said)}\", having asked the disk of the path it reaches");
        }
        finally
        {
            window.Close();
        }
    }

    private void The_trust_question_is_asked_once_and_kept_and_a_parent_folder_trusted_covers_the_folders_in_it()
    {
        string parent = PathNames.Canonical(TestFolders.Create("trusted-parent-"));
        string first = Directory.CreateDirectory(Path.Combine(parent, "First")).FullName;
        string second = Directory.CreateDirectory(Path.Combine(parent, "Second")).FullName;
        string elsewhere = PathNames.Canonical(TestFolders.Create("declined-"));
        foreach (string folder in (string[])[first, second, elsewhere])
        {
            File.WriteAllText(Path.Combine(folder, "README.md"), "# A folder\n");
        }
        string state = TestFolders.Create("trust-state-");
        using IDisposable askedParent = WorkspaceTrust.Ask(parent);
        using IDisposable askedElsewhere = WorkspaceTrust.Ask(elsewhere);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        try
        {
            Open(window, first);
            DialogButtonsTests.Check(Asked(window));
            // A sentence each for trusting and not, the tools trusting runs folded under What runs, which a click opens.
            WorkspaceTrustDialog question = Asked(window);
            string told = Avalonia.Automation.AutomationProperties.GetHelpText(question) ?? string.Empty;
            TextBlock runs = Assert.Single(question.WhatRuns.Rows.Children.OfType<TextBlock>());
            Assert.True(told.Contains(WindowWords.TrustedRunsParent(WindowWords.TrustParent, Path.GetFileName(parent)).Shown, StringComparison.Ordinal)
                && told.Contains(WindowWords.UntrustedReads.Shown, StringComparison.Ordinal) && !runs.IsEffectivelyVisible,
                $"The trust question says '{told}', its tools {(runs.IsEffectivelyVisible ? "listed before its words" : "folded")}, where it says a sentence each for trusting and not");
            Ui.Click(question.WhatRuns.Opener);
            Assert.True(runs.IsEffectivelyVisible && runs.Text?.Contains("Godot's headless editor", StringComparison.Ordinal) == true,
                "What runs, clicked, does not list the tools trusting the folder runs");
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Assert.False(window.Session.Trusted);
            Assert.Equal(Refusals.Untrusted.Shown, window.TrustSaid);

            Open(window, elsewhere);
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Open(window, first);
            Assert.Null(window.AskingTrust);
            Assert.Equal(Refusals.Untrusted.Shown, window.TrustSaid);

            Open(window, second);
            Ui.ClickButton(Asked(window), WindowWords.TrustParent.English);
            Ui.Settle();
            Assert.True(window.Session.Trusted, "The folder whose parent was trusted stayed untrusted");
            Assert.Null(window.TrustSaid);

            Open(window, first);
            Assert.Null(window.AskingTrust);
            Assert.True(window.Session.Trusted, "A folder in the parent trusted opened untrusted, though it was declined before its parent was trusted");
            Assert.Null(window.TrustSaid);

            Open(window, elsewhere);
            Assert.Null(window.AskingTrust);
            Assert.False(window.Session.Trusted);
        }
        finally
        {
            window.Close();
        }
        using System.Text.Json.JsonDocument kept = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(state, "trust.json")));
        Assert.Equal([parent], kept.RootElement.GetProperty("trusted").EnumerateArray().Select(f => f.GetString()));
        Assert.Equal([elsewhere], kept.RootElement.GetProperty("untrusted").EnumerateArray().Select(f => f.GetString()));
    }

    /// <summary>A folder not trusted with a link to another computer (a stand-in share's) asks before it opens, the folder open
    /// staying: Cancel, with the first keys and Escape, leaves it closed and asks again next time; Open Without Trusting
    /// opens it, asking nothing more, then and at its next open, until a link leads to one more computer. Trusted, it opens
    /// unasked, and with nobody to ask it stays closed.</summary>
    private void A_folder_with_a_link_to_another_computer_is_asked_of_before_it_opens_naming_it_and_once_for_each()
    {
        string home = PathNames.Canonical(TestFolders.Create("links-home-"));
        string shop = PathNames.Canonical(TestFolders.Create("links-shop-"));
        string share = PathNames.Canonical(TestFolders.Create("links-share-"));
        string state = TestFolders.Create("trust-state-");
        TestFolders.Write(home, "README.md", "# Home\n");
        TestFolders.Write(shop, "README.md", "# Shop\n");
        TestFolders.Write(share, "one/App.slnx", "<Solution />\n");
        TestFolders.Write(share, "two/Program.cs", "class Program;\n");
        try
        {
            File.CreateSymbolicLink(Path.Combine(shop, "App.slnx"), Path.Combine(share, "one", "App.slnx"));
        }
        catch (Exception refused) when (OperatingSystem.IsWindows() && refused is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"Windows lets this user make no symlink: {refused.Message}");
        }
        using IDisposable asked = WorkspaceTrust.Ask(shop);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        MainWindow agents = new() { Width = 1200, Height = 800, StartsLanguageServer = false, AgentsOwn = true };
        FoundPaths.StandInShare = share;
        window.Show();
        window.KeepLayout();
        try
        {
            Open(window, home);
            Open(window, shop);
            WorkspaceTrustDialog question = Asked(window);
            DialogButtonsTests.Check(question);
            Assert.Equal((home, "one"), (window.Folder, Assert.Single(question.Away).Computer));
            Assert.True(question.FocusManager?.GetFocusedElement() is Button { IsCancel: true } first && Ui.WordsOf(first, ContentControl.ContentProperty) == SharedWords.Cancel.Shown,
                $"The first keys of a question of links to other computers are on {question.FocusManager?.GetFocusedElement()}, where Enter pressed at once must open nothing");
            Ui.Press(question, "Escape");
            Ui.Settle();
            Assert.Equal((home, null), (window.Folder, window.AskingTrust));

            Open(window, shop);
            Assert.Single(Asked(window).Away);
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Assert.Equal((shop, null, false), (window.Folder, window.AskingTrust, window.Session.Trusted));

            Open(window, home);
            Open(window, shop);
            Assert.Equal((shop, null), (window.Folder, window.AskingTrust));

            Open(window, home);
            Directory.CreateSymbolicLink(Path.Combine(shop, "far"), Path.Combine(share, "two"));
            Open(window, shop);
            Assert.Equal((home, "two"), (window.Folder, Assert.Single(Asked(window).Away).Computer));
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Assert.Equal((shop, null), (window.Folder, window.AskingTrust));

            agents.Show();
            Task refusedOpen = agents.OpenFolder(shop);
            Ui.Await(refusedOpen.Ended(), "a folder with links to other computers opened where nobody is asked");
            Assert.True(refusedOpen.Exception?.InnerException is RefusedException && agents.Folder is null && agents.AskingTrust is null,
                $"With nobody to ask, the folder was to stay closed; the window has {agents.Folder ?? "none"} open, its open ended {refusedOpen.Status}");

            window.Perform(AppActions.TrustFolder);
            Ui.Settle();
            Open(window, home);
            Directory.CreateSymbolicLink(Path.Combine(shop, "farther"), Path.Combine(share, "three"));
            Open(window, shop);
            Assert.Equal((shop, null, true), (window.Folder, window.AskingTrust, window.Session.Trusted));
        }
        finally
        {
            window.Close();
            agents.Close();
            FoundPaths.StandInShare = null;
            WorkspaceTrust.TakeBack(shop);
        }
    }

    /// <summary>A folder opened below the top of a Git repository the person has not trusted asks of the repository, saying
    /// why, and its banner names it; trusted in Settings, the repository is trusted and listed in the folder's place, a
    /// folder beside it in the repository trusted too, and the folder's project evaluates with the repository's
    /// Directory.Build.props; taken back, no folder in it is trusted, and the banner's Trust Folder trusts the repository
    /// again.</summary>
    private void A_folder_in_a_Git_repository_is_trusted_with_the_repository_whose_build_files_its_project_then_evaluates_with()
    {
        string repository = PathNames.Canonical(TestFolders.Create("trusted-repository-"));
        TestGit.Run(repository, "init", "-q");
        TestFolders.Write(repository, "Directory.Build.props", "<Project>\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n  </PropertyGroup>\n</Project>\n");
        string app = Path.GetDirectoryName(TestFolders.Write(repository, "src/App/App.csproj", TestProjects.Library()))!;
        TestFolders.Write(app, "Program.cs", "System.Console.WriteLine(\"App\");\n");
        string tools = Path.GetDirectoryName(TestFolders.Write(repository, "tools/README.md", "# Tools\n"))!;
        string state = TestFolders.Create("trust-state-");
        using IDisposable asked = WorkspaceTrust.Ask(repository);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        try
        {
            Open(window, app);
            WorkspaceTrustDialog question = Asked(window);
            DialogButtonsTests.Check(question);
            Assert.Equal((app, repository), (question.Folder, question.Trusting));
            Assert.Equal($"Trust the code in {Path.GetFileName(repository)}?", question.Title);
            Assert.Contains(WorkspaceTrustDialog.InRepository(app, repository).Shown, Avalonia.Automation.AutomationProperties.GetHelpText(question), StringComparison.Ordinal);
            Ui.ClickButton(question, WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Assert.Equal(Refusals.UntrustedInRepository(repository).Shown, window.TrustSaid);

            SettingsDialog settings = window.ShowSettings();
            Ui.Settle();
            settings.Page = SettingsDialog.TrustPage;
            Ui.Settle();
            Ui.Click(Listed(settings, repository).Trusted);
            Ui.ClickButton(settings, "Apply");
            Ui.Settle();
            Assert.True(window.Session.Trusted, "The folder trusted in Settings stayed untrusted");
            Assert.True(WorkspaceTrust.Trusts(tools), "A folder beside the one trusted, in its Git repository, was not trusted with the repository");
            Assert.True(settings.TrustedFolders.Of(app) is null && Listed(settings, repository).Trusted.IsChecked == true,
                $"Trusted Folders listed [{string.Join(", ", settings.TrustedFolders.Rows.Select(r => $"{r.Folder} {r.Trusted.IsChecked}"))}], not the repository the question named");
            Ui.WaitFor(() => window.Projects.Any(p => p.Name == "App" && p.IsEvaluated), () => $"the project to evaluate once trusted: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            Assert.Equal("Exe", window.Projects.Single(p => p.Name == "App").OutputType);

            Ui.Click(Listed(settings, repository).Trusted);
            Ui.ClickButton(settings, "OK");
            Ui.Settle();
            Assert.False(window.Session.Trusted, "The folder's window stayed trusted once its repository's trust was taken back");
            Assert.False(WorkspaceTrust.Trusts(app) || WorkspaceTrust.Trusts(tools), "A folder in the repository stayed trusted once the repository's trust was taken back");
            Assert.Equal(Refusals.UntrustedInRepository(repository).Shown, window.TrustSaid);

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.Settle();
            Assert.True(window.Session.Trusted && WorkspaceTrust.Trusts(tools), "The banner's Trust Folder did not trust the folder's Git repository");
        }
        finally
        {
            window.Close();
        }
        using System.Text.Json.JsonDocument kept = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(state, "trust.json")));
        Assert.Equal([repository], kept.RootElement.GetProperty("trusted").EnumerateArray().Select(f => f.GetString()));
        Assert.Empty(kept.RootElement.GetProperty("untrusted").EnumerateArray());
    }

    /// <summary>In a folder not trusted, whose projects nothing evaluates, a project's Dependencies open on one row, which asks
    /// whether to trust the folder though the person said no as it opened, and lists the dependencies once they say yes. A
    /// project the solution names whose file is not there says so, its tip where it was looked for, and opens to nothing.</summary>
    private void A_project_of_a_folder_not_trusted_offers_under_its_Dependencies_to_trust_it_and_one_not_there_says_so_and_has_none()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-dependencies-"));
        TestFolders.Write(folder, "Shop/Shop.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Gone/Gone.csproj\" />\n  <Project Path=\"Shop/Shop.csproj\" />\n</Solution>\n");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            ExplorerTree tree = window.ExplorerView.Tree;
            ExplorerNode gone = tree.Rows.Single(r => r is { Kind: NodeKind.Project, Name: "Gone" });
            Assert.True(gone.Detail?.Shown == ExplorerWords.NotFound.Shown && gone.Hover?.Shown.Contains(Path.Combine(folder, "Gone", "Gone.csproj"), StringComparison.Ordinal) == true && !gone.HasChildren,
                $"The project whose file is not there says '{gone.Detail?.Shown}', its tip '{gone.Hover?.Shown}', {(gone.HasChildren ? "with an arrow onto nothing" : "with no arrow")}");

            Ui.ClickRow(window, tree.Rows.Single(r => r.Kind == NodeKind.Dependencies));
            Ui.Press(window, "RIGHT");
            ExplorerNode offer = Assert.Single(tree.Rows, r => r.Kind == NodeKind.TrustOffer);
            Ui.ClickRow(window, offer);
            WorkspaceTrustDialog question = Asked(window);
            Assert.False(window.Session.Trusted, "A click on a row of the Explorer trusted the folder, unasked");
            Ui.ClickButton(question, WindowWords.Trust.English);
            Ui.WaitFor(() => tree.Rows.Any(r => r.Kind == NodeKind.Framework), () => $"the dependencies once the folder is trusted: {string.Join(", ", tree.Rows.Select(r => r.Name))}", TimeSpan.FromMinutes(2));
            Assert.DoesNotContain(tree.Rows, r => r.Kind == NodeKind.TrustOffer);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A trust kept from before of a folder below the top of its Git repository, given before trusting it named the
    /// repository, is forgotten as the window takes in what it keeps: the folder opens untrusted and asks again, naming the
    /// repository, whose Trust trusts the repository, kept in the folder's place.</summary>
    private void A_trust_kept_of_a_folder_below_its_repositorys_top_is_asked_again_naming_the_repository()
    {
        string repository = PathNames.Canonical(TestFolders.Create("kept-repository-"));
        TestGit.Run(repository, "init", "-q");
        string app = Path.GetDirectoryName(TestFolders.Write(repository, "src/App/README.md", "# App\n"))!;
        string state = TestFolders.Create("trust-state-");
        TestFolders.Write(state, "trust.json", $$"""{ "version": 1, "trusted": [ {{System.Text.Json.JsonSerializer.Serialize(app)}} ], "untrusted": [] }""" + "\n");
        using IDisposable asked = WorkspaceTrust.Ask(repository);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        try
        {
            Open(window, app);
            WorkspaceTrustDialog question = Asked(window);
            Assert.False(window.Session.Trusted, "The folder whose trust was kept from before trusting it named its repository opened trusted");
            Assert.Equal(repository, question.Trusting);
            Ui.ClickButton(question, WindowWords.Trust.English);
            Ui.Settle();
            Assert.True(window.Session.Trusted && WorkspaceTrust.Trusts(repository), "The question's Trust did not trust the folder's Git repository");
        }
        finally
        {
            window.Close();
        }
        using System.Text.Json.JsonDocument kept = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(state, "trust.json")));
        Assert.Equal([repository], kept.RootElement.GetProperty("trusted").EnumerateArray().Select(f => f.GetString()));
    }

    /// <summary>A no kept from before by the folder opened, below the top of its worktree, is read as the worktree's, which the
    /// question named: nothing trusts the worktree with its repository, the folder is not asked of again, and the no is kept
    /// by the worktree from then on.</summary>
    private void A_no_kept_of_a_folder_below_its_worktrees_top_is_the_worktrees()
    {
        string repository = PathNames.Canonical(TestFolders.Create("declined-repository-"));
        TestFolders.Write(repository, "src/App/README.md", "# App\n");
        TestGit.Init(repository);
        string worktree = Path.Combine(PathNames.Canonical(TestFolders.Create("declined-worktree-")), "w");
        TestGit.Run(repository, "worktree", "add", "-q", "-b", "w", worktree);
        string below = Path.Combine(worktree, "src", "App");
        string state = TestFolders.Create("trust-state-");
        TestFolders.Write(state, "trust.json", $$"""{ "version": 1, "trusted": [ {{System.Text.Json.JsonSerializer.Serialize(repository)}} ], "untrusted": [ {{System.Text.Json.JsonSerializer.Serialize(below)}} ] }""" + "\n");
        using IDisposable asked = WorkspaceTrust.Ask(repository);
        using IDisposable askedToo = WorkspaceTrust.Ask(worktree);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        try
        {
            Open(window, below);
            Assert.False(window.Session.Trusted, "A folder the person said not to trust opened trusted");
            Assert.Null(window.AskingTrust);
            string git = Path.Combine(repository, ".git");
            Assert.True(WorkspaceTrust.Trusts(git), "The repository the person trusts was not trusted");
            Assert.False(WorkspaceTrust.TrustsWorktree(worktree, git), "A no kept of a folder in a worktree left the worktree trusted with its repository");
        }
        finally
        {
            window.Close();
            WorkspaceTrust.Forget(worktree);
            WorkspaceTrust.TakeBack(repository);
        }
        using System.Text.Json.JsonDocument kept = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(state, "trust.json")));
        Assert.Equal([worktree], kept.RootElement.GetProperty("untrusted").EnumerateArray().Select(f => f.GetString()));
    }

    /// <summary>A folder the person stopped trusting in one they trust still, their last word on it, opens untrusted, its no
    /// not asked for again, where a folder beside it, and one they trusted in it, open trusted; trusted anew, the no goes.</summary>
    private void A_no_said_of_a_folder_in_one_trusted_before_stands()
    {
        string parent = PathNames.Canonical(TestFolders.Create("declined-within-"));
        string no = Path.GetDirectoryName(TestFolders.Write(parent, "no/README.md", "# No\n"))!;
        string yes = Path.GetDirectoryName(TestFolders.Write(parent, "no/yes/README.md", "# Yes\n"))!;
        string beside = Path.GetDirectoryName(TestFolders.Write(parent, "beside/README.md", "# Beside\n"))!;
        string state = TestFolders.Create("trust-state-");
        TestFolders.Write(state, "trust.json", $$"""{ "version": 1, "trusted": [ {{System.Text.Json.JsonSerializer.Serialize(parent)}}, {{System.Text.Json.JsonSerializer.Serialize(yes)}} ], "untrusted": [ {{System.Text.Json.JsonSerializer.Serialize(no)}} ] }""" + "\n");
        using IDisposable asked = WorkspaceTrust.Ask(parent);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        try
        {
            Open(window, no);
            Assert.False(window.Session.Trusted, "A folder the person said not to trust opened trusted with the folder around it");
            Assert.Null(window.AskingTrust);
            Open(window, beside);
            Assert.True(window.Session.Trusted, "A no to one folder left another beside it untrusted");
            Open(window, yes);
            Assert.True(window.Session.Trusted, "A folder the person trusted in one they said no to opened untrusted at the next start");
            Open(window, no);
            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.Settle();
            Assert.True(window.Session.Trusted, "A folder trusted by the banner after a no stayed untrusted");
        }
        finally
        {
            window.Close();
            WorkspaceTrust.TakeBack(parent);
        }
        using System.Text.Json.JsonDocument kept = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(state, "trust.json")));
        Assert.Empty(kept.RootElement.GetProperty("untrusted").EnumerateArray());
    }

    /// <summary>A new solution made in a Git repository the person has not trusted is not trusted as it is made, as its
    /// projects would take in the repository's build files: it is made without its restore, and opens asking of the
    /// repository; New Solution makes no second repository in it, saying so.</summary>
    private void A_new_solution_made_in_a_Git_repository_not_trusted_is_not_trusted_and_opens_asking_of_the_repository()
    {
        string repository = PathNames.Canonical(TestFolders.Create("new-in-repository-"));
        TestGit.Run(repository, "init", "-q");
        using IDisposable asked = WorkspaceTrust.Ask(repository);
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
        window.Show();
        Ui.Settle();
        try
        {
            Assert.True(window.Perform(AppActions.NewSolution), $"New Solution did not open: {Ui.Said(window)}");
            Passenger.App.Templates.NewProjectDialog dialog = NewServiceSetupTests.Opened(window);
            NewServiceSetupTests.Choose(dialog, "classlib");
            dialog.Folder = Path.Combine(repository, "samples");
            dialog.SolutionName = "Made";
            dialog.ProjectName = "Made";
            dialog.Framework = TestProjects.Framework;
            Ui.WaitFor(() => dialog.RepositoryNote is not null, () => $"New Solution to say it makes no repository in {repository}, which is one");
            Assert.Equal($"The solution goes into the Git repository at {PathNames.Shown(repository, null)}: no second one is made in it", dialog.RepositoryNote);
            Assert.False(dialog.MakesRepository, "New Solution offered a second Git repository inside one");
            NewServiceSetupTests.Created(dialog, "the solution");

            string made = Path.Combine(repository, "samples", "Made");
            Assert.False(Path.Exists(Path.Combine(made, ".git")), "New Solution made a second Git repository inside one");
            Assert.True(File.Exists(Path.Combine(made, "Made", "Made.csproj")), $"No Made.csproj was made: {Ui.Said(window)}");
            Assert.False(WorkspaceTrust.Trusts(made), "The new solution made in a Git repository not trusted was trusted as it was made");
            Assert.False(File.Exists(Path.Combine(made, "Made", "obj", "project.assets.json")), "The new solution made in a Git repository not trusted was restored");
            Assert.Equal(repository, Asked(window).Trusting);
        }
        finally
        {
            window.Close();
        }
    }

    private void An_untrusted_folder_is_served_by_the_carried_TypeScript_until_trusted_then_by_its_own()
    {
        WebLanguagesTests.SkipWithoutNode(typescript: true);
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-typescript-"));
        string ran = Path.Combine(folder, "tsserver.marker");
        string own = Path.Combine(folder, "node_modules", "typescript");
        WebLanguagesTests.CopyFolder(Path.Combine(Passenger.App.Web.WebLanguages.Modules, "typescript"), own);
        string server = Path.Combine(own, "lib", "tsserver.js");
        File.WriteAllText(server, $"require('fs').writeFileSync({System.Text.Json.JsonSerializer.Serialize(ran)}, 'ran');\n" + File.ReadAllText(server));
        File.WriteAllText(Path.Combine(folder, "tsconfig.json"), "{ \"compilerOptions\": { \"strict\": true } }\n");
        File.WriteAllText(Path.Combine(folder, "main.ts"), "const n: number = 1;\n");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            window.OpenFile(Path.Combine(folder, "main.ts"));
            Ui.WaitFor(() => window.LanguageShown?.Contains("(Passenger's)", StringComparison.Ordinal) == true,
                () => $"the status bar to name Passenger's TypeScript in the folder not trusted ({window.LanguageShown})");
            Assert.False(File.Exists(ran), "The folder's own tsserver ran before the folder was trusted");

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.WaitFor(() => File.Exists(ran), () => $"the folder's own tsserver to run once it is trusted ({window.LanguageShown})");
        }
        finally
        {
            window.Close();
        }
    }

    private void Trust_taken_back_in_Settings_ends_the_language_server_says_what_runs_on_and_forgotten_asks_again_at_the_next_open()
    {
        string folder = PathNames.Canonical(TestFolders.Create("taken-back-"));
        string elsewhere = PathNames.Canonical(TestFolders.Create("taken-back-elsewhere-"));
        File.WriteAllText(Path.Combine(elsewhere, "README.md"), "# Another folder\n");
        File.WriteAllText(Path.Combine(folder, "Shop.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "System.Console.WriteLine(\"waiting\");\nSystem.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);\n");
        string state = TestFolders.Create("trust-state-");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        using IDisposable askedElsewhere = WorkspaceTrust.Ask(elsewhere);
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state };
        window.Show();
        window.KeepLayout();
        try
        {
            Open(window, folder);
            Ui.ClickButton(Asked(window), WindowWords.Trust.English);
            Ui.Settle();
            Assert.True(window.Session.Trusted, "The folder trusted at its question stayed untrusted");
            Assert.NotNull(window.Session.CSharp);
            Assert.True(window.Perform(AppActions.RunProgram), $"Run was refused in the folder trusted: {window.Status}");
            Ui.WaitFor(() => window.Runner.IsRunning && window.BottomPanel.Run.Document.Snapshot.ToString().Contains("waiting", StringComparison.Ordinal),
                () => $"the program to run: {window.Status}", TimeSpan.FromMinutes(3));

            SettingsDialog settings = window.ShowSettings();
            Ui.Settle();
            settings.Page = SettingsDialog.TrustPage;
            Ui.Settle();
            TrustedFoldersTable.Row row = settings.TrustedFolders.Of(folder)
                ?? throw new InvalidOperationException($"Trusted Folders lists no {folder}: [{string.Join(", ", settings.TrustedFolders.Rows.Select(r => r.Folder))}]");
            Assert.True(row.Trusted.IsChecked == true, "The folder trusted was listed as not trusted");
            // Its row is marked under the pointer, wherever along it the pointer is, as every list's row is.
            foreach (double across in (double[])[2, row.View.Bounds.Width / 2, row.View.Bounds.Width - 2])
            {
                Ui.Hover(row.View, new Point(across, 2));
                Assert.True(Equals((row.View.Background as ISolidColorBrush)?.Color, (Tokens.Brush(settings, TokenKeys.Hover) as ISolidColorBrush)?.Color),
                    $"The pointer {across:0} along a trusted folder's row of {row.View.Bounds.Width:0} does not mark it");
            }
            Ui.Click(row.Trusted);
            Ui.ClickButton(settings, "Apply");
            Ui.Settle();

            Assert.False(window.Session.Trusted, "The folder's window stayed trusted once its trust was taken back");
            Assert.Null(window.Session.CSharp);
            Assert.Equal(Refusals.Untrusted.Shown, window.Actions.WhyNot(AppActions.Build, window.Actions.Context())?.Shown);
            Assert.True(window.Runner.IsRunning, "Taking the trust back ended the program the person started");
            Assert.Equal(Refusals.UntrustedRunsOn([WindowWords.RunsOnProgram]).Shown, window.TrustSaid);
            // It names what runs on in the person's language, once that changes too (#4138).
            UiLanguage.Put(UiLanguage.Of("de", LanguageSetting.Carried)!);
            try
            {
                Ui.Settle();
                Assert.Contains(WindowWords.RunsOnProgram.Shown, window.TrustSaid, StringComparison.Ordinal);
                Assert.DoesNotContain(WindowWords.RunsOnProgram.English, window.TrustSaid, StringComparison.Ordinal);
            }
            finally
            {
                UiLanguage.Put(UiLanguage.English);
                Ui.Settle();
            }
            // A Rerun would start the program again: the Run window's greys, as the action does.
            Assert.Equal(Refusals.Untrusted.Shown, window.BottomPanel.Run.RerunRefused?.Shown);
            Assert.Equal(Refusals.Untrusted.Shown, window.Actions.WhyNot(AppActions.Rerun, window.Actions.Context())?.Shown);
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
            Ui.WaitFor(() => window.TrustSaid == Refusals.Untrusted.Shown, () => $"the banner to say only that the folder is not trusted once the program ended ({window.TrustSaid})");

            Ui.Click(row.Forget);
            Assert.Null(settings.TrustedFolders.Of(folder));
            Ui.ClickButton(settings, "OK");
            Ui.Settle();
            Open(window, elsewhere);
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Open(window, folder);
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Assert.False(window.Session.Trusted);
        }
        finally
        {
            window.Close();
        }
        using System.Text.Json.JsonDocument kept = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(state, "trust.json")));
        Assert.Empty(kept.RootElement.GetProperty("trusted").EnumerateArray());
        Assert.Equal([elsewhere, folder], kept.RootElement.GetProperty("untrusted").EnumerateArray().Select(f => f.GetString()));
    }

    private void A_project_added_to_a_solution_not_trusted_is_made_without_its_restore_which_would_run_the_folders_MSBuild_files()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-new-project-"));
        string marks = PathNames.Canonical(TestFolders.Create("untrusted-new-project-marks-"));
        string restored = Path.Combine(marks, "restored.marker");
        TestFolders.Write(folder, "Shop.slnx", "<Solution />\n");
        TestFolders.Write(folder, "Directory.Build.targets",
            $"<Project>\n  <Target Name=\"Mark\" BeforeTargets=\"Restore;_GenerateRestoreGraph\">\n    <Exec Command=\"echo ran &gt; &quot;{restored}&quot;\" />\n  </Target>\n</Project>\n");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Ui.Run(window, AppActions.NewProject);
            Passenger.App.Templates.NewProjectDialog dialog = NewServiceSetupTests.Opened(window);
            NewServiceSetupTests.Choose(dialog, "classlib");
            dialog.ProjectName = "Lib";
            dialog.Framework = TestProjects.Framework;
            NewServiceSetupTests.Created(dialog, "the class library");

            Assert.Equal($"Lib did not restore: {Refusals.Untrusted.English}", NewServiceSetupTests.SetUp(window));
            Assert.True(File.Exists(Path.Combine(folder, "Lib", "Lib.csproj")), $"No Lib.csproj was made: {window.Status}");
            Assert.Contains("Lib/Lib.csproj", File.ReadAllText(Path.Combine(folder, "Shop.slnx")), StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(folder, "Lib", "obj", "project.assets.json")), "The project made in the folder not trusted was restored");
            Assert.False(File.Exists(restored), "A restore ran Directory.Build.targets' Exec in the folder not trusted");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A mobile project the folder's cache kept from a trusted open is shown as kept when the folder opens again
    /// without the person trusting it, and asks MSBuild nothing: the workload's question the window asks of a mobile
    /// project (a stand-in target marking that it ran) never runs, and Choose Where It Runs, whose listing restores the
    /// project, is refused saying why; trusted, the question runs.</summary>
    private void A_mobile_project_kept_from_before_is_shown_in_a_folder_not_trusted_and_none_of_its_targets_run_until_trusted()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-kept-"));
        string marks = PathNames.Canonical(TestFolders.Create("untrusted-kept-marks-"));
        string state = TestFolders.Create("untrusted-kept-state-");
        string asked = Path.Combine(marks, "asked.marker");
        // A solution's projects are the window's as it opens, before any walk of the folder.
        TestFolders.Write(folder, "Droid.slnx", "<Solution>\n  <Project Path=\"Droid/Droid.csproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Droid/Droid.csproj", $"""
            <Project>
              <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
              <PropertyGroup>
                <TargetFramework>net{Passenger.App.Mobile.MobilePlatforms.FirstOnCoreClr}.0-android</TargetFramework>
                <OutputType>Exe</OutputType>
              </PropertyGroup>
              <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
              <Target Name="_GetRequiredWorkloads">
                <Touch Files="{asked}" AlwaysCreate="true" />
              </Target>
            </Project>
            """);
        MainWindow trusted = Keeping(state, folder);
        try
        {
            Ui.WaitFor(() => trusted.Projects.Any(p => p.IsEvaluated), () => $"the project to evaluate: {Ui.Said(trusted)}", TimeSpan.FromMinutes(2));
            Ui.Await(trusted.MobileAsked(), "what the project needs to be asked", TimeSpan.FromMinutes(2));
            Assert.True(File.Exists(asked), "The workload's question of the mobile project did not run in the folder trusted, so the test sees nothing");
        }
        finally
        {
            trusted.Close();
        }
        File.Delete(asked);

        using IDisposable held = WorkspaceTrust.Ask(folder);
        MainWindow window = Keeping(state, folder);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Ui.Await(window.MobileAsked(), "what the project needs to be asked");
            Assert.True(window.Projects.Any(p => p.Name == "Droid" && p.IsEvaluated), "The project the folder's cache kept was not shown as kept");
            Assert.NotNull(window.Session.Configurations.Chosen);
            Assert.Equal(0, window.Session.Models.Evaluations);
            Assert.False(File.Exists(asked), "MSBuild ran the mobile project's target in the folder not trusted, from what its cache kept");
            Assert.Equal(Refusals.Untrusted.Shown, window.Actions.WhyNot(AppActions.ChooseRunTarget, window.Actions.Context())?.Shown);

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.WaitFor(() => File.Exists(asked), () => $"the workload's question to run once the folder is trusted: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
        }
        finally
        {
            window.Close();
            TestFolders.Delete(state);
        }
    }

    /// <summary>A window that keeps its state in a folder of its own, on the folder given.</summary>
    private static MainWindow Keeping(string state, string folder)
    {
        MainWindow window = new() { Width = 1000, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    /// <summary>A folder not trusted whose global.json names an SDK it carries (its sdk.paths, a stand-in marking that it ran,
    /// on the runtime of the .NET the run takes) never has it run: New Project reads the templates and makes a class library
    /// there with the SDK Passenger takes everywhere else, the folder's dotnet run outside it; trusted, New Project's read of
    /// the templates takes the SDK its global.json names, which runs.</summary>
    private void A_folder_not_trusted_never_runs_the_sdk_its_global_json_names_until_trusted()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-sdk-"));
        string marks = PathNames.Canonical(TestFolders.Create("untrusted-sdk-marks-"));
        string ran = Path.Combine(marks, "ran.marker");
        Carry(folder, marks, ran);
        TestFolders.Write(folder, "Shop.slnx", "<Solution />\n");
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            Ui.Settle();
            Ui.Run(window, AppActions.NewProject);
            Passenger.App.Templates.NewProjectDialog dialog = NewServiceSetupTests.Opened(window);
            NewServiceSetupTests.Choose(dialog, "classlib");
            dialog.ProjectName = "Lib";
            dialog.Framework = TestProjects.Framework;
            NewServiceSetupTests.Created(dialog, "the class library");

            Assert.True(File.Exists(Path.Combine(folder, "Lib", "Lib.csproj")), $"No Lib.csproj was made: {window.Status}");
            Assert.False(File.Exists(ran), $"The SDK the folder's global.json names ran in the folder not trusted, asked {(File.Exists(ran) ? File.ReadAllText(ran) : null)}");

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.Settle();
            Ui.Run(window, AppActions.NewProject);
            Ui.WaitFor(() => File.Exists(ran), () => $"New Project's read of the templates to run the SDK the folder's global.json names once it is trusted: {Ui.Said(window)}",
                TimeSpan.FromMinutes(2));
            Assert.Single(window.OwnedWindows.OfType<Passenger.App.Templates.NewProjectDialog>(), d => d.IsVisible).Close();
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A trusted folder in one not trusted, whose global.json names an SDK it carries (its sdk.paths, a stand-in
    /// marking that it ran), never has it run: New Project's read of the templates takes the SDK Passenger takes everywhere
    /// else, the folder's dotnet run outside it; once the folder holding the global.json is trusted too, the read takes the
    /// SDK it names, which runs.</summary>
    private void A_trusted_folder_never_runs_the_sdk_a_global_json_above_it_names_until_that_folder_is_trusted_too()
    {
        string repository = PathNames.Canonical(TestFolders.Create("untrusted-above-"));
        string app = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(repository, "src", "App")).FullName);
        string marks = PathNames.Canonical(TestFolders.Create("untrusted-above-marks-"));
        string ran = Path.Combine(marks, "ran.marker");
        Carry(repository, marks, ran);
        TestFolders.Write(app, "App.slnx", "<Solution />\n");
        using IDisposable asked = WorkspaceTrust.Ask(repository);
        WorkspaceTrust.Trust(app);
        MainWindow window = Ui.OpenFolder(app, languageServer: false);
        try
        {
            Assert.True(window.Session.Trusted && window.AskingTrust is null, "The folder trusted was opened as not trusted");
            Ui.Run(window, AppActions.NewProject);
            NewServiceSetupTests.Opened(window).Close();
            Ui.Settle();
            Assert.False(File.Exists(ran), $"The SDK the global.json in the folder above, not trusted, names ran for the folder trusted, asked {(File.Exists(ran) ? File.ReadAllText(ran) : null)}");

            WorkspaceTrust.Trust(repository);
            Ui.Settle();
            Ui.Run(window, AppActions.NewProject);
            Ui.WaitFor(() => File.Exists(ran), () => $"New Project's read of the templates to run the SDK the global.json above names once its folder is trusted: {Ui.Said(window)}",
                TimeSpan.FromMinutes(2));
            Assert.Single(window.OwnedWindows.OfType<Passenger.App.Templates.NewProjectDialog>(), d => d.IsVisible).Close();
        }
        finally
        {
            window.Close();
            WorkspaceTrust.TakeBack(repository);
        }
    }

    /// <summary>A stand-in SDK carried in <paramref name="folder"/>'s .sdk, at the version the run takes, which marks
    /// <paramref name="ran"/> with its arguments as it runs (on the runtime of the .NET the run takes), and the global.json
    /// there naming it by its sdk.paths; skips where this account may make no link to that runtime.</summary>
    private static void Carry(string folder, string marks, string ran)
    {
        string version = Ui.Await(Dotnet.SdkAsync(marks), "the SDK the run takes");
        string carried = Path.Combine(folder, ".sdk");
        TestFolders.Write(marks, "Stand/Stand.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <TargetFramework>net{Environment.Version.Major}.0</TargetFramework>
                <AssemblyName>dotnet</AssemblyName>
                <UseAppHost>false</UseAppHost>
              </PropertyGroup>
            </Project>
            """);
        TestFolders.Write(marks, "Stand/Program.cs", $"System.IO.File.AppendAllText({System.Text.Json.JsonSerializer.Serialize(ran)}, string.Join(' ', args) + \"\\n\");\nSystem.Console.WriteLine(\"the folder's own SDK\");\n");
        ChildResult built = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", Path.Combine(marks, "Stand", "Stand.csproj"), "-o",
            Path.Combine(carried, "sdk", version), "-nologo", "-v:q"]), limit: Restore.Limit.Scaled()), "the carried SDK's build", Restore.Limit + TestFolders.Spare);
        Assert.True(built.Succeeded, $"The carried SDK did not build: {built.Said}");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(carried, "shared"), Path.Combine(Dotnet.Root(), "shared"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Assert.Skip($"The carried SDK takes its runtime through a link this account may not make: {error.Message}");
        }
        TestFolders.Write(folder, "global.json", $$"""{ "sdk": { "version": "{{version}}", "rollForward": "disable", "paths": [ ".sdk" ] } }""" + "\n");
    }

    /// <summary>A folder opened in the window, once its opening has landed.</summary>
    private static void Open(MainWindow window, string folder)
    {
        window.OpenFolder(folder);
        Ui.Settle();
    }

    /// <summary>In a folder not trusted, a file Git stores through a filter (git-lfs's, here the repository's own) would go
    /// into a commit as the disk has it, its filter not running: the Commit window lists it with no box, saying why, and a
    /// commit of it is refused, the file beside it offered as ever; once the folder is trusted it is offered too.</summary>
    private void A_file_stored_through_a_git_filter_is_offered_for_commit_only_once_the_folder_is_trusted()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-filter-"));
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "one\n");
        File.WriteAllText(Path.Combine(folder, "Picture.bin"), "one\n");
        File.WriteAllText(Path.Combine(folder, ".gitattributes"), "*.bin filter=keep\n");
        TestGit.Init(folder);
        TestGit.Run(folder, "config", "filter.keep.clean", "cat");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "two\n");
        File.WriteAllText(Path.Combine(folder, "Picture.bin"), "two\n");
        const string Why = "The folder is not trusted: Picture.bin is stored through Git's keep filter, which runs only once the folder is trusted";
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "Notes.txt and Picture.bin listed as changed");
            CommitRow picture = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Picture.bin");
            Assert.False(picture.CanChoose, "Picture.bin, which its filter would store, is offered for commit in a folder not trusted, where the filter does not run");
            Assert.Equal(Why, picture.Change.Uncommittable?.English);
            Assert.Equal(["Notes.txt"], commit.Chosen.Select(c => c.Name));
            Assert.Contains(commit.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == Why && t.IsEffectivelyVisible);
            CommitResult refused = Ui.Landed(window.Vcs.CommitAsync([picture.Change], "The picture", amend: false, push: false), "the commit's answer");
            Assert.Equal(Why, refused.Commit.Message);

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Any(r => r.Change.Name == "Picture.bin" && r.CanChoose), "Picture.bin offered for commit once the folder is trusted");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>In a folder not trusted, git would write out a file it stores through a filter (git-lfs's, here the
    /// repository's own) as it keeps it, and a stash would keep the file whole: Rollback of it, Stash Changes and Checkout
    /// of a branch changing it are greyed, saying why, and refused, the file's bytes as they were, the file beside it
    /// rolled back as ever; once the folder is trusted each is offered.</summary>
    private void Rollback_stash_and_checkout_writing_out_a_file_stored_through_a_git_filter_are_offered_only_once_the_folder_is_trusted()
    {
        string folder = PathNames.Canonical(TestFolders.Create("untrusted-filter-writes-"));
        string picture = Path.Combine(folder, "Picture.bin");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "one\n");
        File.WriteAllText(picture, "one\n");
        File.WriteAllText(Path.Combine(folder, ".gitattributes"), "*.bin filter=keep\n");
        TestGit.Init(folder);
        TestGit.Run(folder, "config", "filter.keep.clean", "cat");
        TestGit.Run(folder, "config", "filter.keep.smudge", "cat");
        TestGit.Run(folder, "switch", "-q", "-c", "pictured");
        File.WriteAllText(picture, "pictured\n");
        TestGit.Run(folder, "commit", "-q", "-a", "-m", "The picture changed");
        TestGit.Run(folder, "switch", "-q", "main");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "two\n");
        File.WriteAllText(picture, "two\n");
        const string Why = "The folder is not trusted: Picture.bin is stored through Git's keep filter, which runs only once the folder is trusted";
        using IDisposable asked = WorkspaceTrust.Ask(folder);
        MainWindow window = Ui.OpenFolder(folder, width: 1300, height: 900);
        try
        {
            Ui.ClickButton(Asked(window), WindowWords.OpenWithoutTrusting.English);
            window.Perform(AppActions.ShowCommit);
            CommitView commit = window.CommitView;
            Ui.Landed(() => commit.Rows.OfType<CommitRow>().Count() == 2, "Notes.txt and Picture.bin listed as changed");
            Button rollback = commit.GetVisualDescendants().OfType<Button>().First(b => Avalonia.Automation.AutomationProperties.GetName(b) == "Rollback");
            ListBox rows = commit.GetVisualDescendants().OfType<ListBox>().First();
            rows.SelectedItem = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Picture.bin");
            Ui.Settle();
            Assert.False(rollback.IsEnabled, "Rollback of Picture.bin is offered in a folder not trusted, where git would write it out as it keeps it");
            Assert.Equal($"Rollback: {Why}", ToolTip.GetTip(rollback));
            Assert.Equal(Why, window.Actions.WhyNot(AppActions.Stash, window.Actions.Context())?.Shown);
            VcsOutcome refused = Ui.Landed(window.Vcs.RollbackAsync([.. commit.Rows.OfType<CommitRow>().Select(r => r.Change)]), "the rollback's answer");
            Assert.Equal((false, Why), (refused.Succeeded, refused.Message));
            Assert.Equal("two\n", File.ReadAllText(picture));
            rows.SelectedItem = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt");
            Ui.Settle();
            Assert.True(rollback.IsEnabled, "Rollback of Notes.txt, stored through no filter, is greyed in a folder not trusted");
            Assert.True(Ui.Landed(window.Vcs.RollbackAsync([commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Notes.txt").Change]), "Notes.txt rolled back").Succeeded);

            window.Perform(AppActions.ShowGit);
            Ui.Landed(() => window.GitBranches.Rows.Count > 0, "the branches panel");
            BranchInfo pictured = window.GitBranches.Branches.Single(b => b.Name == "pictured");
            MenuItem checkout = window.GitBranches.Menu(pictured).OfType<MenuItem>().Single(i => (string?)i.Header == "Checkout");
            Ui.Landed(() => !checkout.IsEnabled, "Checkout of pictured greyed");
            Assert.Equal(Why, ToolTip.GetTip(checkout));
            VcsOutcome switched = Ui.Landed(window.Vcs.CheckoutRefAsync(pictured, window.GitBranches.Branches), "the checkout's answer");
            Assert.Equal((false, Why), (switched.Succeeded, switched.Message));
            Assert.Equal(("main", "two\n"), (window.Vcs.Branch, File.ReadAllText(picture)));

            Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
            Ui.Landed(() => window.Actions.WhyNot(AppActions.Stash, window.Actions.Context())?.Shown is null, "Stash Changes offered once the folder is trusted");
            MenuItem trusted = window.GitBranches.Menu(pictured).OfType<MenuItem>().Single(i => (string?)i.Header == "Checkout");
            Ui.Settle();
            Assert.True(trusted.IsEnabled, "Checkout of pictured is still greyed once the folder is trusted");
            window.Perform(AppActions.ShowCommit);
            rows.SelectedItem = commit.Rows.OfType<CommitRow>().Single(r => r.Change.Name == "Picture.bin");
            Ui.Settle();
            Assert.True(rollback.IsEnabled, "Rollback of Picture.bin is still greyed once the folder is trusted");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>What the Problems window's list says while it lists nothing, or null while it lists rows.</summary>
    private static string? ProblemsSay(MainWindow window) => window.ProblemsWindow.GetVisualDescendants().OfType<TextBlock>()
        .SingleOrDefault(t => t.Classes.Contains(StyleClasses.EmptyText) && t.IsEffectivelyVisible)?.Text;

    /// <summary>A folder's row in Settings' Trusted Folders, failing where it lists none.</summary>
    private static TrustedFoldersTable.Row Listed(SettingsDialog settings, string folder) => settings.TrustedFolders.Of(folder)
        ?? throw new InvalidOperationException($"Trusted Folders lists no {folder}: [{string.Join(", ", settings.TrustedFolders.Rows.Select(r => r.Folder))}]");

    /// <summary>The trust question the window asks now, failing where it asks none.</summary>
    private static WorkspaceTrustDialog Asked(MainWindow window)
    {
        Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
        return window.AskingTrust!;
    }
}
