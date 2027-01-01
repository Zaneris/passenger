using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Passenger.App.Containers;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App;

/// <summary>The window's run configurations (the session's <see cref="RunConfigurations"/>): the one chosen in the toolbar,
/// its menu and Edit Configurations; Run and Debug, which the session's <see cref="BuildRunController"/> launches; and the
/// tab of the Terminal window a configuration that uses one runs in.</summary>
public partial class MainWindow
{
    /// <summary>How a start of a configuration that runs goes on: asked of the person where Settings says so, never of an
    /// agent's start or where nobody sees the window; Cancel once the start is stopped meanwhile. Don't ask again, ticked
    /// as a way on is chosen, turns the question off.</summary>
    private async Task<RunAgain> AskRunAgainAsync(string configuration, string doing, CancellationToken stop)
    {
        if (!settings.AskBeforeRerun || Unseen || AgentsOwn || AgentAsks.Beside || AgentAsks.Inputting)
        {
            return RunAgain.StopAndRerun;
        }
        ChoiceDialog question = new(WindowWords.IsRunningTitle(configuration), WindowWords.IsRunningAsked(configuration, doing), [StopAndRerun, StopAlone], StopAndRerun,
            offersNotAgain: true);
        RunAgainQuestion = question;
        try
        {
            Words? answer = await AnswerAsync(question, stop);
            if (answer is not null && question.NotAgain)
            {
                ApplySettings(settings with { AskBeforeRerun = false });
            }
            return answer == StopAndRerun ? RunAgain.StopAndRerun : answer == StopAlone ? RunAgain.Stop : RunAgain.Cancel;
        }
        finally
        {
            if (RunAgainQuestion == question)
            {
                RunAgainQuestion = null;
            }
        }
    }

    /// <summary>The way on chosen for a start; null for none, or once the start is stopped meanwhile.</summary>
    private async Task<Words?> AnswerAsync(ChoiceDialog question, CancellationToken stop)
    {
        using CancellationTokenRegistration closing = stop.Register(() => UiThread.Post(() =>
        {
            if (question.IsVisible)
            {
                question.Close(null);
            }
        }));
        return await question.ShowDialog<Words?>(this);
    }

    /// <summary>Asks whether a Windows Forms project is given the package it runs with here, for a start of it; no once the start is stopped meanwhile. Where its solution needs more
    /// than that, the look at all of it is offered beside (<see cref="ShowFormsAnywhere"/>), which takes the start's place.</summary>
    private async Task<bool> AskFormsPackageAsync(ProjectModel project, CancellationToken stop)
    {
        Words title = LaunchWords.AddFormsPackageTitle(FormsPackage.Id), asked = LaunchWords.AddFormsPackageAsked(project: project.Shown, package: FormsPackage.Id), add = LaunchWords.AddPackageAnswer;
        if (!await NeedsMoreThanPackageAsync(project, stop))
        {
            return await AskAsync(new ConfirmDialog(title, asked, add) { Lasting = false }, stop);
        }
        Words look = LaunchWords.LookAtSolutionAnswer;
        Words? answer = await AnswerAsync(new ChoiceDialog(title, Words.Joined(" ", asked, LaunchWords.FormsNeedsMore), [add, look], add), stop);
        if (answer == look)
        {
            UiThread.Post(() => ShowFormsAnywhere(null));
        }
        return answer == add;
    }

    /// <summary>How long a start's question waits to hear whether the code has places that work on Windows alone.</summary>
    private static readonly TimeSpan PlacesWait = TimeSpan.FromSeconds(3);

    /// <summary>Whether a solution has more to see to than one app's package before all of it builds and runs here: other projects for Windows that don't say they are built elsewhere, or
    /// places in the app's code that work on Windows alone, which are looked for only once C# has loaded, as a start waits for no load.</summary>
    private async Task<bool> NeedsMoreThanPackageAsync(ProjectModel project, CancellationToken stop)
    {
        IReadOnlyList<ProjectModel> own = ClassicProjects.With(project, session.Projects);
        if (session.Projects.Any(other => other.WindowsTargeting && !own.Any(each => PathNames.Same(each.Path, other.Path))))
        {
            return true;
        }
        using CancellationTokenSource looking = CancellationTokenSource.CreateLinkedTokenSource(stop);
        looking.CancelAfter(Waits.Of(PlacesWait));
        try
        {
            return session.CSharp is { IsReady: true } && (await WindowsPlacesAsync([.. own.Select(each => each.Path)], looking.Token)).Places.Count > 0;
        }
        catch (OperationCanceledException) when (looking.IsCancellationRequested)
        {
            return false;
        }
    }

    /// <summary>Asks how a project to be published with native AOT goes on without the package that links it on Windows; Cancel once the
    /// publish is stopped meanwhile.</summary>
    private async Task<AotLinkerAnswer> AskAotLinkerAsync(string project, CancellationToken stop)
    {
        Words add = LaunchWords.AddAotLinkerAnswer, without = LaunchWords.WithoutAotLinkerAnswer;
        ChoiceDialog question = new(LaunchWords.AddFormsPackageTitle(AotLinkerPackage.Id), LaunchWords.AddAotLinkerAsked(project: project, package: AotLinkerPackage.Id), [add, without], add);
        using CancellationTokenRegistration closing = stop.Register(() => UiThread.Post(() =>
        {
            if (question.IsVisible)
            {
                question.Close(null);
            }
        }));
        Words? answer = await question.ShowDialog<Words?>(this);
        return answer == add ? AotLinkerAnswer.Add : answer == without ? AotLinkerAnswer.Without : AotLinkerAnswer.Cancel;
    }

    private static Words StopAndRerun => WindowWords.StopAndRerunAnswer;
    private static Words StopAlone => WindowWords.StopAnswer;

    /// <summary>The question of a start of a configuration that runs, while it is asked.</summary>
    public ChoiceDialog? RunAgainQuestion { get; private set; }

    /// <summary>Whether a program Run started runs, in the Run window or the terminal.</summary>
    public bool IsRunning => buildRun.IsRunning;

    /// <summary>The program Run last started, when it runs in the terminal; null when the last ran in the Run window.</summary>
    public TerminalRun? RunInTerminal => buildRun.LastBeside is { } own ? own as TerminalRun : session.InTerminal;

    /// <summary>The parts of runs of several parts and the copies of a game in tabs of the Run window, in the order they
    /// started.</summary>
    public IReadOnlyList<PartRun> RunParts => buildRun.PartRuns;

    /// <summary>The end of the program Run last started, in the Run window or the terminal, with its exit code.</summary>
    public Task<int> RunEnd => buildRun.RunEnd;

    /// <summary>Every configuration: the generated ones, then the folder's own.</summary>
    public IReadOnlyList<RunConfiguration> Configurations => session.Configurations.All;

    /// <summary>The configuration chosen in the toolbar, which Run, Debug and Profile launch.</summary>
    public RunConfiguration? Configuration => session.Configurations.Chosen;

    /// <summary>The run configurations dialog open over the window, or null.</summary>
    public RunConfigurationsDialog? RunConfigurationsDialog { get; private set; }

    /// <summary>Chooses the run configuration by name, as the toolbar's menu does; false when there is none.</summary>
    public bool SelectConfiguration(string name) => session.Configurations.Select(name);

    /// <summary>Takes the folder's own configurations as Edit Configurations leaves them, and the one chosen there; kept
    /// with the folder when the window keeps state.</summary>
    public void SetConfigurations(IReadOnlyList<RunConfiguration> mine, string? chosen) => session.Configurations.Set(mine, chosen, Projects);

    /// <summary>Run's Edit Configurations: the dialog over the window, its changes the folder's once applied.</summary>
    public RunConfigurationsDialog ShowRunConfigurations()
    {
        RunConfigurations configurations = session.Configurations;
        RunConfigurationsDialog dialog = new([.. configurations.All.Where(c => c.Generated)], [.. configurations.Own.Where(c => !c.IsMultiple)], [.. session.RunProjects.Where(p => p.Exists && (p.GodotFolder is not null || LaunchProfile.Runs(p)))],
            configurations.Chosen?.Name, (mine, generated, chosen) => configurations.Set(mine, generated, chosen, Projects), Listed,
            configurations.Several, configurations.Solution, configurations.ProfileProblems, session.BuildChoices.Offered, session.BuildChoices.Chosen)
        {
            Folder = Folder,
            WriteProfiles = WriteLaunchProfilesAsync,
            Packages = configurations.Packages,
            // WSL's distributions run no script of this machine's by its path.
            Shells = async () => [.. (await Passenger.Terminal.InstalledShells.FindAsync()).Where(shell => !Path.GetFileName(CommandLine.Split(shell)[0]).Equals("wsl.exe", StringComparison.OrdinalIgnoreCase))],
            GodotSetting = settings.GodotExecutable,
            BrowserSetting = settings.Browser,
            ReadServices = ReadServices(Projects, Engine),
            WriteToProfile = WriteToLaunchProfileAsync,
            Actions = Actions,
            ReadAspireServices = ReadAspireConfigurationResourcesAsync,
        };
        RunConfigurationsDialog = dialog;
        dialog.Closed += (_, _) =>
        {
            if (RunConfigurationsDialog == dialog)
            {
                RunConfigurationsDialog = null;
            }
        };
        IdeErrors.Observe(dialog.ShowDialog(this));
        return dialog;
    }

    /// <summary>Edit Configurations' Write to Launch Profile: what of a generated configuration's changes its launch profile
    /// has a place for written into the project's launchSettings.json (saved first if open, taken in after), the rest still
    /// kept with the folder; one command Undo takes back whole, the file and the changes kept here as they were. The
    /// configuration as it then stands once the file has landed, or why not.</summary>
    public async Task<(RunConfiguration? Configuration, Words? Problem)> WriteToLaunchProfileAsync(string name)
    {
        RunConfigurations configurations = session.Configurations;
        if (configurations.All.FirstOrDefault(c => c.Generated && string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is not { Source: { } source } edited)
        {
            return (null, LaunchWords.NoChangeToWrite(name));
        }
        if (Projects.FirstOrDefault(p => PathNames.Same(p.Path, edited.Project)) is not { } project
            || LaunchProfile.Read(project).FirstOrDefault(p => p.Name == edited.LaunchProfile) is not { } profile)
        {
            return (null, LaunchWords.ProfileGone(edited.LaunchProfile, LaunchProfile.SettingsName(edited.Project)));
        }
        IReadOnlyList<LaunchSettingsEdits.Change> changes = LaunchSettingsEdits.For(project, profile, source, edited);
        if (changes.Count == 0)
        {
            return (null, LaunchWords.NoPlaceForNamesChanges(LaunchProfile.SettingsName(project.Path), name));
        }
        string path = LaunchProfile.SettingsPath(project);
        JsonObject? before = configurations.EditOf(name);
        using CommandHistory.Recording made = Editors.Commands.Record(LaunchWords.WriteToProfileCommand(name));
        if (await ChangeFileAsync([path], () => LaunchSettingsEdits.Write(path, profile.Name, changes), made) is { } problem)
        {
            return (null, LaunchWords.FileNotChanged(Path.GetFileName(path), await made.TakenBackAsync(problem)));
        }
        RunConfiguration? now = configurations.Rebase(name, edited);
        JsonObject? after = configurations.EditOf(name);
        made.Also(new CommandHistory.Part(LaunchWords.TheRunConfiguration(name),
            redo => JsonNode.DeepEquals(configurations.EditOf(name), redo ? before : after) ? null : EditorWords.ChangedSince(name),
            redo =>
            {
                configurations.SetEdit(name, redo ? after : before);
                return Task.FromResult<Words?>(null);
            }));
        return (now, null);
    }

    /// <summary>Edit Configurations' runs of several parts as it leaves them, each where it is kept: one Visual Studio's format
    /// holds (<see cref="RunConfiguration.FitsSolutionLaunch"/>) in the solution's <c>.slnLaunch</c> or <c>.slnLaunch.user</c>,
    /// any other in the folder's <see cref="RunsFile"/> where shared, else with the person's own configurations; each file saved
    /// first if open, written as text where each run stands, and taken in after, as one command Undo takes back whole. The
    /// runs as read again once the files have landed, or why not.</summary>
    public async Task<(IReadOnlyList<RunConfiguration>? Profiles, Words? Problem)> WriteLaunchProfilesAsync(IReadOnlyList<RunConfiguration> profiles)
    {
        RunConfigurations configurations = session.Configurations;
        if (Folder is not { } top)
        {
            return (null, Refusals.NoFolder);
        }
        string? solution = configurations.Solution;
        IReadOnlyList<RunConfiguration> before = configurations.Several;
        List<RunConfiguration> launched = [.. profiles.Where(p => p.FitsSolutionLaunch(solution))];
        List<RunConfiguration> filed = [.. profiles.Where(p => !p.FitsSolutionLaunch(solution) && p.Shared)];
        List<RunConfiguration> own = [.. profiles.Where(p => !p.FitsSolutionLaunch(solution) && !p.Shared)];
        // Each file with how its text is written now, or why it cannot be; null for one left as it is.
        List<(string File, Func<string?, (string? Text, Words? Problem)> Write, bool Holds)> files = [];
        if (solution is not null)
        {
            string folder = Path.GetDirectoryName(solution)!;
            foreach ((string file, bool shared) in (ReadOnlySpan<(string, bool)>)[(SolutionLaunch.SharedFile(solution), true), (SolutionLaunch.UserFile(solution), false)])
            {
                List<SolutionLaunchProfile> kept = [.. launched.Where(p => p.Shared == shared)
                    .Select(p => RunConfigurations.ToProfile(p, before.FirstOrDefault(b => b.Launch is not null && ReferenceEquals(b.Launch, p.Launch))?.Name))];
                files.Add((file, had => SolutionLaunch.Written(had, kept, folder, Path.GetFileName(file)), kept.Count > 0));
            }
        }
        List<RunsFileRun> runs = [.. filed.Select(r => RunConfigurations.ToRun(r, before.FirstOrDefault(b => b.RunRead is not null && ReferenceEquals(b.RunRead, r.RunRead))?.Name))];
        files.Add((State.TeamFiles.Of(top, RunsFile.FileName), had => RunsFile.Written(had, runs, top), runs.Count > 0));
        (string? Text, Words? Problem) Written((string File, Func<string?, (string? Text, Words? Problem)> Write, bool Holds) each)
        {
            bool there = File.Exists(each.File);
            FileText? had = there ? FileText.Load(each.File) : null;
            if (there && had is null)
            {
                return (null, RunFileWords.FileNotText(Path.GetFileName(each.File)));
            }
            if (had is null && !each.Holds)
            {
                return (null, null);
            }
            (string? text, Words? problem) = each.Write(had?.Text);
            return problem is not null ? (null, problem) : (text == had?.Text ? null : text, null);
        }
        List<(string File, Func<string?, (string? Text, Words? Problem)> Write, bool Holds)> changing = [];
        try
        {
            foreach ((string File, Func<string?, (string? Text, Words? Problem)> Write, bool Holds) each in files)
            {
                (string? text, Words? problem) = Written(each);
                if (problem is not null)
                {
                    return (null, problem);
                }
                if (text is not null)
                {
                    changing.Add(each);
                }
            }
        }
        catch (IOException unread)
        {
            return (null, RefusedException.Of(unread));
        }
        IReadOnlyList<RunConfiguration> ownBefore = [.. configurations.Own.Where(c => c.IsMultiple)];
        bool ownChanging = own.Count > 0 || ownBefore.Count > 0;
        // The person's own runs change in the same command as the files, so Undo puts back a run that moved between them.
        using CommandHistory.Recording? made = changing.Count > 0 || ownChanging ? Editors.Commands.Record(LaunchWords.ChangeRunsCommand) : null;
        if (changing.Count > 0)
        {
            Words? refused = await ChangeFileAsync([.. changing.Select(c => c.File)], () =>
            {
                // Read again as the change writes: what was open was saved first.
                foreach ((string File, Func<string?, (string? Text, Words? Problem)> Write, bool Holds) each in changing)
                {
                    (string? text, Words? problem) = Written(each);
                    if (problem is not null)
                    {
                        return problem;
                    }
                    if (text is null)
                    {
                        continue;
                    }
                    if (File.Exists(each.File))
                    {
                        FileText.SaveOver(each.File, FileText.Load(each.File) ?? throw new Passenger.App.Workspace.FileRefusedException(WindowWords.NotTextFile(Path.GetFileName(each.File))), text);
                    }
                    else
                    {
                        FileText.SaveNew(each.File, text);
                    }
                }
                return null;
            }, made);
            if (refused is not null)
            {
                return (null, LaunchWords.RunsNotWritten(await made!.TakenBackAsync(refused)));
            }
        }
        if (ownChanging)
        {
            configurations.SetOwnRuns(own);
            IReadOnlyList<RunConfiguration> ownAfter = [.. configurations.Own.Where(c => c.IsMultiple)];
            if (ownAfter.Count != ownBefore.Count || ownAfter.Zip(ownBefore).Any(p => !ConfigurationEdit.Same(p.First, p.Second)))
            {
                made!.Also(new CommandHistory.Part(LaunchWords.OwnRunsOfParts, _ => null, redo =>
                {
                    configurations.SetOwnRuns(redo ? ownAfter : ownBefore);
                    return Task.FromResult<Words?>(null);
                }));
            }
        }
        configurations.Configure(Projects);
        return (configurations.Several, null);
    }

    /// <summary>Why Save as Launch Profile cannot save the configuration it would (the one chosen in Edit Configurations
    /// while it is open, else the toolbar's), among those listed there; null when it can.</summary>
    private Words? WhyNotShare() => RunConfigurationsDialog is { } dialog
        ? WhyNotShare(dialog.Chosen, dialog.Rows)
        : WhyNotShare(Configuration, Configurations);

    /// <summary>Why a configuration cannot be saved as a launch profile: none is chosen, it is generated, it runs containers,
    /// its project is not loaded, or its name, less its project's, is a profile's already or would make the name of another
    /// listed; null when it can.</summary>
    private Words? WhyNotShare(RunConfiguration? shared, IReadOnlyList<RunConfiguration> listed)
    {
        if (Folder is null)
        {
            return Refusals.NoFolder;
        }
        if (shared is null)
        {
            return LaunchWords.NoRunConfigurationChosen;
        }
        if (shared.Generated)
        {
            return shared.LaunchProfile.Length > 0 && !shared.IsContainer ? LaunchWords.GeneratedFromProfileAlready(shared.Name) : LaunchWords.GeneratedNotOwn(shared.Name);
        }
        if (shared.IsContainer)
        {
            return LaunchWords.ShareRunsContainers(shared.Name);
        }
        if (shared.IsMultiple)
        {
            return LaunchWords.SolutionProfileAlready(shared.Name);
        }
        if (shared.IsScript)
        {
            return LaunchWords.ShareRunsScript(shared.Name);
        }
        if (shared.IsShell)
        {
            return LaunchWords.ShareRunsShell(shared.Name);
        }
        if (Projects.FirstOrDefault(p => p.Exists && PathNames.Same(p.Path, shared.Project) && LaunchProfile.Runs(p)) is not { } project)
        {
            return shared.Project.Length == 0 ? LaunchWords.NoProjectToRun(shared.Name) : LaunchWords.ProjectOfNotLoaded(shared.Name, Path.GetFileNameWithoutExtension(shared.Project));
        }
        string profile = LaunchSettingsEdits.ProfileName(project, shared);
        if (profile.Length == 0)
        {
            return Refusals.ConfigurationUnnamed;
        }
        if (LaunchProfile.Read(project).FirstOrDefault(p => string.Equals(p.Name, profile, StringComparison.OrdinalIgnoreCase)) is { } taken)
        {
            return LaunchWords.ProfileNamedAlready(project.Shown, LaunchProfile.SettingsName(project.Path), taken.Name);
        }
        string generated = RunConfiguration.NameOf(project, profile);
        return listed.FirstOrDefault(c => !ReferenceEquals(c, shared) && string.Equals(c.Name, generated, StringComparison.OrdinalIgnoreCase)) is { } named
            ? LaunchWords.WouldBeNamed(profile, generated, named.Name)
            : null;
    }

    /// <summary>Save as Launch Profile, from Edit Configurations (the dialog applied first, then shown as it then stands) or
    /// Find Action (the toolbar's configuration, what was done said in the status bar).</summary>
    private async Task ShareChosenAsync()
    {
        if (RunConfigurationsDialog is not { } dialog)
        {
            if (Configuration is { } chosen)
            {
                (RunConfiguration? shared, Words said) = await SaveAsLaunchProfileAsync(chosen.Name);
                status.Text = (shared is null ? said : KeptOf(said, shared));
            }
            return;
        }
        if (dialog.Chosen is not { } listed || !dialog.Applied())
        {
            return;
        }
        (RunConfiguration? now, Words done) = await SaveAsLaunchProfileAsync(listed.Name);
        RunConfigurations configurations = session.Configurations;
        // As it was opened: the person's runs of several parts are listed among the solution's.
        dialog.Took([.. configurations.All.Where(c => c.Generated)], [.. configurations.Own.Where(c => !c.IsMultiple)], now, done);
    }

    /// <summary>What Save as Launch Profile did, with what the configuration saved keeps with the folder, by the store's
    /// names of its fields, as the status bar and an agent are told it.</summary>
    private static Words KeptOf(Words said, RunConfiguration shared) => shared.Source is { } source && ConfigurationEdit.Changed(source, shared) is { Count: > 0 } left
        ? LaunchWords.SavedKeepingFields(said, Words.Verbatim(string.Join(", ", left)))
        : said;

    /// <summary>An agent's Save as Launch Profile (ide_action) of one of the folder's own configurations by name, else the
    /// one chosen: what was done, or why not as an <see cref="InvalidOperationException"/>.</summary>
    [VerbatimWords("an agent's answer, English in every language")]
    public async Task<string> SaveAsLaunchProfileForAgentAsync(string? name)
    {
        string? why = RunConfigurationsDialog is not null ? "Run/Debug Configurations is open in the window, its changes not yet applied"
            : name is null && Configuration is null ? "No run configuration is chosen"
            : null;
        if (why is not null)
        {
            throw new InvalidOperationException($"{AppActions.SaveAsLaunchProfile} did not run: {why}");
        }
        (RunConfiguration? shared, Words said) = await SaveAsLaunchProfileAsync(name ?? Configuration!.Name);
        return shared is null ? throw new InvalidOperationException($"{AppActions.SaveAsLaunchProfile} did not run: {said.English}") : KeptOf(said, shared).English;
    }

    /// <summary>Save as Launch Profile: one of the folder's own configurations, by name, written as a new profile of its
    /// project's launchSettings.json (saved first if open, taken in after; made in dotnet new's shape if the project has
    /// none), and from then on the configuration that profile generates, what the profile has no place for kept with the
    /// folder as its change; one command Undo takes back whole. The configuration as it then stands, with what was done,
    /// or null with why not, once the file has landed.</summary>
    public async Task<(RunConfiguration? Configuration, Words Said)> SaveAsLaunchProfileAsync(string name)
    {
        RunConfigurations configurations = session.Configurations;
        if (configurations.Own.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } mine)
        {
            return (null, configurations.All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase)) is { } other
                ? WhyNotShare(other, configurations.All) ?? LaunchWords.NotFolderOwn(other.Name)
                : LaunchWords.NoConfigurationNamed(name));
        }
        if (WhyNotShare(mine, configurations.All) is { } why)
        {
            return (null, why);
        }
        ProjectModel project = Projects.First(p => PathNames.Same(p.Path, mine.Project));
        string profile = LaunchSettingsEdits.ProfileName(project, mine);
        string path = LaunchProfile.SettingsPath(project);
        string properties = Path.GetDirectoryName(path)!;
        bool madeFolder = !Directory.Exists(properties);
        bool madeFile = !File.Exists(path);
        int at = configurations.Own.ToList().IndexOf(mine);
        bool chosen = configurations.Chosen == mine;
        JsonObject? before = configurations.EditOf(RunConfiguration.NameOf(project, profile));
        using CommandHistory.Recording made = Editors.Commands.Record(LaunchWords.SaveAsProfileCommand(mine.Name));
        if (await ChangeFileAsync([path], () => LaunchSettingsEdits.Add(path, profile, LaunchSettingsEdits.ProfileOf(mine)), made) is { } problem)
        {
            return (null, LaunchWords.FileNotChanged(Path.GetFileName(path), await made.TakenBackAsync(problem)));
        }
        if (madeFolder)
        {
            // Redo makes it again with the file; Undo, the file gone, takes it away if nothing else is in it.
            made.Also(new CommandHistory.Part(LaunchWords.ThePropertiesFolder, _ => null, redo =>
            {
                try
                {
                    if (!redo && Directory.Exists(properties) && !Directory.EnumerateFileSystemEntries(properties).Any())
                    {
                        Directory.Delete(properties);
                    }
                    return Task.FromResult<Words?>(null);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    return Task.FromResult<Words?>(LaunchWords.PropertiesFolderUndeleted(RefusedException.Of(error)));
                }
            }));
        }
        if (configurations.Share(mine.Name, project.Path, profile) is not { } now)
        {
            return (null, LaunchWords.ProfileMakesNone(profile));
        }
        JsonObject? after = configurations.EditOf(now.Name);
        made.Also(new CommandHistory.Part(LaunchWords.TheRunConfiguration(mine.Name),
            redo => redo
                ? configurations.Own.FirstOrDefault(c => string.Equals(c.Name, mine.Name, StringComparison.OrdinalIgnoreCase)) is not { } back || !ConfigurationEdit.Same(back, mine)
                    ? EditorWords.ChangedSince(mine.Name) : null
                : !JsonNode.DeepEquals(configurations.EditOf(now.Name), after) ? EditorWords.ChangedSince(now.Name)
                : configurations.Own.Any(c => string.Equals(c.Name, mine.Name, StringComparison.OrdinalIgnoreCase)) ? LaunchWords.ConfigurationNamedAgain(mine.Name)
                : null,
            redo =>
            {
                if (redo)
                {
                    return Task.FromResult(configurations.Share(mine.Name, project.Path, profile) is null ? LaunchWords.ProfileMakesNoRun(profile) : null);
                }
                configurations.Unshare(mine, at, now.Name, before, chosen);
                return Task.FromResult<Words?>(null);
            }));
        return (now, LaunchWords.SavedAsProfile(profile, project.Shown, LaunchProfile.SettingsShown(project.Path), madeFile ? "true" : "false", now.Name));
    }

    /// <summary>How Edit Configurations reads a Compose configuration's services: Compose's model through the window's engine,
    /// asked only once the engine answers as ready.</summary>
    private static Func<RunConfiguration, CancellationToken, Task<IReadOnlyList<(ComposeService Service, string? Project, bool Built)>>> ReadServices(
        IReadOnlyList<ProjectModel> projects, ContainerEngine engine) => async (configuration, cancel) =>
        {
            EngineState state = await engine.StateAsync(cancel: cancel);
            return state.IsReady ? await ContainerPlans.ServicesAsync(configuration, projects, engine, cancel)
                : throw new ContainerCommandException(state.Problem ?? ContainerWords.EngineNotReady);
        };

    /// <summary>Runs the chosen configuration as Run does: null once it runs (<see cref="RunEnd"/> is its end), else why it
    /// could not, which the status bar says too.</summary>
    public Task<Words?> RunAsync(string? arguments = null) => buildRun.RunAsync(arguments);

    /// <summary>Debugs the chosen configuration as Debug does: null once its session is open, else what stopped it.</summary>
    public Task<Words?> DebugAsync(string? arguments = null) => buildRun.DebugAsync(arguments);

    /// <summary>What the command line's <c>--run</c> or <c>--debug</c> came to (<see cref="StartConfigurationAsync"/>) in
    /// the window that opened its folder: null once its action ran, or with neither given; else why not, which ends
    /// Passenger at its start as a malformed flag does.</summary>
    public Task<Words?> StartedRun { get; private set; } = Task.FromResult<Words?>(null);

    /// <summary>Why the start the command line's <c>--run</c> or <c>--debug</c> handed over came to nothing (its build failed,
    /// its program did not start), which the log and standard error say beside what a person's Run says; the window stays
    /// open on it. Null where it runs, or with neither given.</summary>
    public Words? NotStarted { get; private set; }

    private static async Task<Words?> StartOnceBegunAsync(Task<MainWindow> begun, ConfigurationStart start) =>
        await (await begun).StartConfigurationAsync(start);

    /// <summary>Runs or debugs a configuration through Run's or Debug's action, as the person's key runs it, once the person
    /// has said whether they trust the folder, where they are asked, and its projects are read: the one named chosen first,
    /// as the toolbar's menu chooses it. Null once the action ran and handed its start over, one that came to nothing said as
    /// theirs is and in <see cref="NotStarted"/>, as a no just given is; else why not: no folder open, one not trusted, a name
    /// none of the folder's configurations has (those it has listed), or why the action is greyed.</summary>
    public async Task<Words?> StartConfigurationAsync(ConfigurationStart start)
    {
        UiThread.Check();
        ProjectSession reading = session;
        if (reading.Folder is not { } folder)
        {
            return start.NoFolder;
        }
        string shown = PathNames.Shown(folder, folder);
        bool answered = await TrustAnsweredAsync();
        // As an agent's open waits: its single-file AppHosts and Node packages, and its projects.
        await reading.AspireFilesRead;
        await reading.NodeFilesRead;
        await reading.EvaluatedAsync();
        if (reading.IsEnded)
        {
            return start.ClosedFirst(shown);
        }
        if (!reading.Trusted)
        {
            Words untrusted = start.Cannot(start.Name ?? shown, Refusals.Untrusted);
            if (!answered)
            {
                return untrusted;
            }
            // The person has just said so in this window, which stays, the folder open in it as any not trusted is.
            NotStarted = untrusted;
            Program.SayNotStarted(untrusted);
            Refuse(Refusals.Untrusted);
            return null;
        }
        RunConfigurations configurations = reading.Configurations;
        if (start.WhyNot(shown, [.. configurations.All.Select(c => c.Name)]) is { } unknown)
        {
            return unknown;
        }
        if (start.Name is { } name)
        {
            configurations.Select(name);
        }
        Hearing heard = ActionWork.Hear();
        Words? why;
        try
        {
            why = actions!.Run(start.Debug ? AppActions.Debug : AppActions.RunProgram);
        }
        finally
        {
            heard.Ran();
        }
        if (why is not null)
        {
            return start.Cannot(configurations.Chosen?.Name ?? shown, why);
        }
        await heard.DoneAsync(CancellationToken.None);
        if (heard.Outcome is { Failed: true, Said: { } failed })
        {
            NotStarted = start.Cannot(configurations.Chosen?.Name ?? shown, failed, reading.Problems.Find(p => p.Severity == ProblemSeverity.Error) is { } first ? $"{first.Where}: {first.Message}" : null);
            Program.SayNotStarted(NotStarted);
        }
        return null;
    }

    /// <summary>Debug Another Copy (<see cref="BuildRunController.DebugAnotherCopyAsync"/>): what stopped it, if anything, goes to
    /// the status bar; null once the copy's session is open.</summary>
    public async Task<Words?> DebugAnotherCopyAsync()
    {
        Words? problem = await buildRun.DebugAnotherCopyAsync();
        if (problem is not null)
        {
            status.Text = problem;
        }
        return problem;
    }

    /// <summary>Starts in a tab of the Terminal window, named for the configuration being debugged, the plan's program as the
    /// debugger asks for it (its runInTerminal request): held at its start by the variables the debugger gives it until the debugger
    /// has hold of it.</summary>
    private Task<TerminalRun> RunForDebugger(LaunchPlan plan, Dap.RunInTerminalArguments arguments)
    {
        if (arguments.Args is not [string program, ..])
        {
            throw new LaunchException(LaunchWords.TerminalAskedNothing);
        }
        IEnumerable<string> rest = arguments.Args.Skip(1);
        // A program named without a folder (a .dll's "dotnet") is the one the IDE builds with, or one on the PATH.
        System.Diagnostics.ProcessStartInfo start = ChildProcesses.Command(program is "dotnet" ? Core.Dotnet.Host(arguments.Cwd ?? Folder) : program, rest, arguments.Cwd ?? Folder, arguments.Env);
        return ShowInTerminal(plan.Name, plan.Asked(start));
    }

    /// <summary>Runs a program in a tab of the Terminal window and shows the window on it: the tab first, so a window opened
    /// for it starts no shell of its own.</summary>
    private Task<TerminalRun> ShowInTerminal(string name, System.Diagnostics.ProcessStartInfo start)
    {
        Task<TerminalRun> starting = TerminalPanel.RunAsync(name, start);
        ShowToolWindow(ToolWindowIds.Terminal);
        return starting;
    }

    /// <summary>Run, from its key, the toolbar or the Run window: what stopped it, if anything, is in the status bar. Asked
    /// for again while it waits for the last run to shut down, it waits no longer (<see cref="BuildRunController.Hurry"/>).</summary>
    private void RunSelected()
    {
        if (buildRun.Hurry(AppActions.RunProgram))
        {
            return;
        }
        IdeErrors.Observe(RunAsync());
    }

    /// <summary>A program run with the Run window's console, or a Debug tab's, said it needs a terminal: that console offers,
    /// over what it wrote, to start it again in one, as the Profiler window does over its run for a program Profile started.</summary>
    private void OfferTerminal(TerminalNeed need, ToolWindows.OutputView console)
    {
        UiThread.Check();
        string start = need.Debugged ? AppActions.DebugInTerminal : need.Profiled ? AppActions.ProfileInTerminal : AppActions.RunInTerminal;
        console.ShowOffer(need.Said, actions![start]!.Title, () => Request(start));
        if (need.Profiled)
        {
            ProfilerView.Offer(console);
        }
    }

    /// <summary>A build that needs rebuilding (its XAML never compiled): the Build window offers, over its output, Rebuild
    /// Solution, saying why.</summary>
    private void OfferRebuild(string said)
    {
        UiThread.Check();
        BottomPanel.Build.ShowOffer(said, actions![AppActions.RebuildSolution]!.Title, () => Request(AppActions.RebuildSolution));
    }

    /// <summary>Run, Debug or Profile in the Terminal: the configuration whose program said it needs a terminal set to run in
    /// one, kept with the folder as Edit Configurations keeps its Use external console, chosen, and started again through
    /// <paramref name="start"/>, Run's, Debug's or Profile's action, which stops the run it ends first.</summary>
    private void StartInTerminal(ActionContext context, string start)
    {
        if ((start == AppActions.Debug ? buildRun.DebugNeed : buildRun.RunNeed) is not { } need)
        {
            return;
        }
        if (!session.Configurations.UseConsole(need.Configuration, ConsoleKind.Terminal) || !SelectConfiguration(need.Configuration))
        {
            status.Text = WindowWords.NoLongerConfiguration(need.Configuration);
            return;
        }
        if (actions!.Run(start, context) is { } why)
        {
            status.Text = why;
        }
    }

    /// <summary>Rerun, of the configuration chosen (<see cref="BuildRunController.RerunAsync"/>): what stopped it, if anything,
    /// is in the status bar.</summary>
    private Task RerunAsync() => buildRun.RerunAsync();

    /// <summary>Debug, from its key or the toolbar: what stopped it, if anything, goes to the status bar. With
    /// <paramref name="record"/>, the program records its calls or not as it says, whatever Settings says. Asked for again
    /// while it waits for the last to shut down, it waits no longer (<see cref="BuildRunController.Hurry"/>).</summary>
    public void DebugSelected(bool? record = null)
    {
        if (buildRun.Hurry(AppActions.Debug))
        {
            return;
        }
        IdeErrors.Observe(record is bool on ? session.Debug.StartingAsync(on, Debug) : Debug());

        async Task<Words?> Debug()
        {
            Words? problem = await DebugAsync();
            if (problem is not null)
            {
                status.Text = problem;
            }
            return problem;
        }
    }

    /// <summary>Why a configuration cannot launch here (a launch profile Passenger does not run, a WPF app off Windows), as
    /// the toolbar's menu greys it; null when it can.</summary>
    public Words? WhyNotHere(RunConfiguration configuration) => session.Configurations.WhyNotHere(configuration);

    /// <summary>A configuration as every list of them shows it now: the one place that is asked.</summary>
    public ListedConfiguration Listed(RunConfiguration configuration) => Listed(configuration, Configurations);

    /// <summary><see cref="Listed(RunConfiguration)"/> of one among <paramref name="all"/>, as Edit Configurations has them.</summary>
    private ListedConfiguration Listed(RunConfiguration configuration, IReadOnlyList<RunConfiguration> all)
    {
        IReadOnlyList<(ToolWindows.DebugTab Tab, int Copy)> debugged = session.Debug.CopiesOf(configuration.Name);
        bool paused = debugged.Count > 0 && debugged.All(copy => copy.Tab.Session?.State == Debugging.DebugState.Paused);
        int running = AppHostsOf(configuration).Count();
        return new ListedConfiguration(configuration, configuration.Name == session.Configurations.Chosen?.Name,
            new ConfigurationRuns(Math.Max(running, buildRun.IsRunningConfiguration(configuration.Name) ? 1 : 0), paused), Untrusted() ?? session.Configurations.WhyNotHere(configuration, all));
    }

    /// <summary>The AppHosts running that a configuration starts.</summary>
    private IEnumerable<Aspire.AspireAppRun> AppHostsOf(RunConfiguration configuration) =>
        session.Aspire.Apps.Where(app => !app.IsTest && app.Runner.IsRunning
            && (PathNames.Same(app.Configuration.Project, configuration.Project)
                || configuration.LinkedAppHosts.Any(path => PathNames.Same(path, app.Configuration.Project))));

    /// <summary>The toolbar's Run, Debug and Profile as the configuration chosen stands (#3792): the one it was started with
    /// starts it again while it runs and shows so, the others as they were; another configuration's run changes none, as a
    /// press starts the one chosen. Of one run and debugged at once (Run Another Copy), both.</summary>
    private void ShowStarts()
    {
        if (actions is not { } bound)
        {
            return;
        }
        RunConfiguration? chosen = session.Configurations.Chosen;
        HashSet<string> by = chosen is null ? [] : [.. buildRun.StartsOf(chosen.Name), .. AppHostsOf(chosen).Select(app => BuildRunController.StartOf(app.How))];
        foreach ((Button button, string action) in (ReadOnlySpan<(Button, string)>)[(RunButton, AppActions.RunProgram), (DebugButton, AppActions.Debug), (ProfileButton, AppActions.Profile)])
        {
            ActionButtons.Shows(button, ProgramButton.Start(action, by.Contains(action) ? Words.Verbatim(chosen!.Name) : null), bound);
        }
    }

    /// <summary>Pause on the toolbar while a program is debugged, Resume in its place while the one the Debug window shows,
    /// which both act on, is paused; Pause again, of none, once nothing is, so no press left from Resume starts a program.</summary>
    private void ShowPause(ActionRegistry bound)
    {
        bool debugging = session.Debug.IsDebugging;
        Words? program = debugging ? Bottom.Debug.ShownProgram : null;
        ActionButtons.Shows(PauseButton, session.Debug.Session is { State: Debugging.DebugState.Paused } ? ProgramButton.Resume(program) : ProgramButton.Pause(program), bound);
        PauseButton.IsVisible = debugging;
    }

    /// <summary>The toolbar widget names the configuration chosen, greyed with why when it cannot launch here, and says it
    /// runs while a run of it is up in its tip.</summary>
    private void ShowChosenConfiguration(RunConfigurations configurations)
    {
        RunConfiguration? chosen = configurations.Chosen;
        ListedConfiguration? listed = chosen is null ? null : Listed(chosen);
        Words standing = listed?.Shown ?? LaunchWords.NoConfigurations;
        Words named = chosen is null ? standing : Words.Verbatim(chosen.Name);
        // The name alone, so the buttons beside it stand still as a program starts (#3632); whether it runs, its tip says.
        ShownWords.Set(RunConfigName, TextBlock.TextProperty, named);
        RunConfigName.Classes.Set(StyleClasses.Muted, listed?.WhyNot is not null);
        RunConfigButton[ShownWords.NameProperty] = chosen is null ? LaunchWords.NoConfigurations : LaunchWords.RunConfigurationNamed(standing);
        ShownWords.Set(RunConfigButton, ToolTip.TipProperty, listed?.Tip ?? (standing.English != named.English ? standing : LaunchWords.RunConfigurationTip));
        RunConfigurationsDialog?.ShowRunsAgain();
        ShowStarts();
        // Of a project's several frameworks, which one a press starts.
        Words? starts = chosen?.StartsOn(session.Projects) is { } framework ? LaunchWords.StartsFramework(chosen.Name, framework) : null;
        ActionTips.About(RunButton, starts);
        ActionTips.About(DebugButton, starts);
        // Before the press: what Profile measures of a Debug build is not what the program takes once released.
        Words? measures = chosen is { GodotEditor: false } && session.Workspace is { } workspace && chosen.AsRelease(workspace, session.BuildChoices) is not null
            && chosen.BuildsAs(workspace) is { } built && built.Equals(BuildConfigurations.GivenNone.Configuration, StringComparison.OrdinalIgnoreCase)
            ? Passenger.App.Profiling.ProfilingWords.MeasuresBuild(chosen.Name, built) : null;
        ActionTips.About(ProfileButton, starts is not null && measures is not null ? Clauses.Then(starts, measures) : measures ?? starts);
    }


    /// <summary>The run configurations to choose from, as a menu under the toolbar widget, and Edit Configurations
    /// below them: one that cannot launch here is listed greyed, with why beside it, and can still be chosen, so Run
    /// says why and Edit Configurations shows it.</summary>
    private void OnRunConfigClicked(object? sender, RoutedEventArgs e)
    {
        ContextMenu menu = new();
        foreach (RunConfiguration each in Configurations.Where(c => !c.IsPackageScript))
        {
            menu.Items.Add(Choice(each));
        }
        // A package's scripts after the rest, each package's under its name where there are several.
        List<IGrouping<string, RunConfiguration>> scripts = [.. Configurations.Where(c => c.IsPackageScript).GroupBy(c => c.Project, PathNames.Comparer)];
        if (scripts.Count > 0 && menu.Items.Count > 0)
        {
            menu.Items.Add(new Separator());
        }
        foreach (IGrouping<string, RunConfiguration> package in scripts)
        {
            if (scripts.Count == 1)
            {
                foreach (RunConfiguration each in package)
                {
                    menu.Items.Add(Choice(each));
                }
                continue;
            }
            NodePackage? read = session.NodeFiles.Packages.FirstOrDefault(p => PathNames.Same(p.Manifest, package.Key));
            string header = read is null ? PathNames.Shown(Path.GetDirectoryName(package.Key)!, session.Folder) : $"{read.Name} ({NodeProjects.ProgramOf(read.Manager)})";
            menu.Items.Add(MenuChoice.Holding(header, package.Any(c => c.Name == session.Configurations.Chosen?.Name), () => [.. package.Select(Choice)]));
        }
        if (menu.Items.Count == 0)
        {
            menu.Items.Add(ToolWindows.ListMenus.Notice(LaunchWords.NoExecutableProjects));
        }
        menu.Items.Add(new Separator());
        menu.Items.Add(RowMenuItem(AppActions.EditConfigurations));
        Open(menu, RunConfigButton);

        MenuItem Choice(RunConfiguration each)
        {
            ListedConfiguration listed = Listed(each);
            MenuItem item = MenuChoice.Of(listed.Shown, listed.IsChosen, () => SelectConfiguration(each.Name));
            if (listed.Beside is { } beside)
            {
                MenuChoice.Detailed(item, listed.Shown, beside, refused: listed.WhyNot is not null);
                ShownWords.Set(item, ToolTip.TipProperty, listed.Tip);
            }
            return item;
        }
    }

}
