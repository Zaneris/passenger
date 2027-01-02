using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>What an export of a Unity player starts once it is built: nothing, or the player run or debugged as the
/// project's Unity Player configuration runs or debugs it.</summary>
public enum UnityAfterExport
{
    Nothing,
    Run,
    Debug,
}

/// <summary>An export of a Unity project's player asked for: the project's folder, the platform, its scenes in their order
/// (the build's own list where null), whether it is a development build, the folder it goes to, and what starts once it is
/// built.</summary>
public sealed record UnityExportRequest(string Project, UnityPlatform Platform, IReadOnlyList<string>? Scenes, bool Development, string Folder,
    UnityAfterExport Then = UnityAfterExport.Nothing);

/// <summary>A Unity project's export: a platform's CoreCLR player built through Unity's own build pipeline by the project's
/// editor (the one linked to the window, else its version headless), refused before it starts where that editor builds no
/// CoreCLR player of the platform (<see cref="UnityPlatforms.Judge"/>) or the project's copy of Passenger's package is not
/// this Passenger's; a <see cref="Working"/> saying each stage, the editor's log in the Build window, its compilers' errors
/// in Problems. Where asked and the player runs here, it is then run or debugged through the project's Unity Player
/// configuration, its one plan (<see cref="UnityLaunch"/>), taking the player the export built in place of building its own
/// (<see cref="handedPlayer"/>). Stop ends it.</summary>
public sealed partial class BuildRunController
{
    /// <summary>The player an export built, which the next start of its project's Unity Player configuration takes in place
    /// of building its own; null while no export hands one over.</summary>
    private (string Project, UnityPlayerBuilt Built)? handedPlayer;

    /// <summary>Exports a player as Publish of a Unity project does; says how it ended once it has, an export never said to
    /// have succeeded unless Unity built the player.</summary>
    public async Task<BuildOutcome> ExportUnityAsync(UnityExportRequest request, CancellationToken cancel = default)
    {
        (BuildOutcome exported, UnityPlayerBuilt? built) = await ExportUnityPlayerAsync(request, cancel);
        if (built is null || request.Then == UnityAfterExport.Nothing || !request.Platform.RunsHere || session.IsEnded
            || session.Configurations.All.FirstOrDefault(c => c.UnityPlayer && PathNames.Same(c.Project, request.Project)) is not { } player)
        {
            return exported;
        }
        handedPlayer = (request.Project, built);
        try
        {
            Words? unstarted = request.Then == UnityAfterExport.Debug ? await DebugAsync(player, null, cancel) : await RunAsync(player, null, null, cancel, null);
            return unstarted is null ? exported : exported with { Message = Clauses.Then(exported.Message, unstarted) };
        }
        finally
        {
            handedPlayer = null;
        }
    }

    /// <summary>The export itself, its <see cref="Working"/> ended before what starts once built: how it ended, and the player
    /// built where it was.</summary>
    private async Task<(BuildOutcome Outcome, UnityPlayerBuilt? Built)> ExportUnityPlayerAsync(UnityExportRequest request, CancellationToken cancel)
    {
        UiThread.Check();
        string platform = request.Platform.Name;
        if (session.Folder is null || session.IsEnded)
        {
            return Refused(Refusals.NoFolderTo("export"));
        }
        if (IsBuilding)
        {
            return Refused(Refusals.Building);
        }
        if (request.Then == UnityAfterExport.Run && request.Platform.RunsHere && RunsInConsole)
        {
            return Refused(AlreadyRunning());
        }
        if (parts.UnityPlayer is not { } player)
        {
            return Refused(Refusals.NoUnityProject);
        }
        if (parts.Work.Begin(AppActions.Publish, BuildWords.ReadingExport(platform)) is not { } work)
        {
            return Refused(parts.Work.Busy(AppActions.Publish));
        }
        using (work)
        using (cancel.Register(work.Cancel))
        using (BackgroundWork.Scope())
        {
            string project = request.Project;
            string name = Path.GetFileName(project);
            (Passenger.Workspace.UnityEditor? editor, string? version, UnityPackageInstall package) = await BackgroundWork.Run(() =>
                (UnityEditors.For(project), UnityProject.EditorVersion(project),
                    UnityPackage.Plan(project, Unity.UnityPackageFiles.Carried, path => File.Exists(path) ? FileText.Load(path)?.Text ?? string.Empty : null)));
            if (editor is null)
            {
                return Refused(BuildWords.CannotExport(platform, Refusals.NoUnityEditorInstalled(name, version ?? "?")));
            }
            UnityPlatformSupport support = await BackgroundWork.Run(() => UnityPlatforms.Of(editor).First(p => p.Platform == request.Platform));
            if (Refusals.UnityPlayerRefused(support, editor.Version) is { } refused)
            {
                return Refused(BuildWords.CannotExport(platform, refused));
            }
            // A package of another Passenger's (older, or written over) may build only this machine's player: a newer one is its own to answer for.
            if (package.Updated && package.Newer is null && package.Files.Count > 0)
            {
                return Refused(BuildWords.CannotExport(platform, Refusals.UnityPackageExports(name)));
            }
            if (await parts.Editors.SaveAllLandedAsync(work, work.Stopping) is { } unsaved)
            {
                return Refused(unsaved);
            }
            if (session.IsEnded || work.IsStopped)
            {
                return (Said(new BuildOutcome(BuildStatus.Stopped, BuildWords.ExportOfStopped(platform))), null);
            }
            Words building = BuildWords.ExportingUnity(platform: platform, development: request.Development ? "true" : "false");
            work.Say(building);
            session.Problems.Clear();
            parts.Views.Build.Clear();
            parts.Views.Build.Say(building);
            parts.Dock.Show(ToolWindowIds.Build);
            string output = UnityPlatforms.OutputIn(request.Folder, request.Platform, name);
            (UnityPlayerBuilt? built, Words? unbuilt) = await player(project, new UnityPlayerAsk(output, request.Platform, request.Scenes, request.Development),
                parts.Views.Build.Sink, work.Stopping);
            await ProblemsOfUnityAsync(project);
            if (work.IsStopped || session.IsEnded)
            {
                return (Said(new BuildOutcome(BuildStatus.Stopped, BuildWords.ExportOfStopped(platform))), null);
            }
            if (built is null)
            {
                Words why = unbuilt ?? BuildWords.UnityPlayerUnbuilt(name, BuildWords.UnityPlayerUnnamed);
                parts.Views.Build.Say(why);
                return (Said(new BuildOutcome(BuildStatus.Failed, why)), null);
            }
            parts.Views.Build.Say(BuildWords.Exported(platform, PathNames.Canonical(output)));
            session.Publishing.Built(request);
            BuildOutcome exported = new(BuildStatus.Succeeded, BuildWords.Exported(platform, PathNames.Shown(PathNames.Canonical(output), session.Folder)))
            {
                Published = request.Folder,
            };
            return (Said(exported), built);
        }

        (BuildOutcome, UnityPlayerBuilt?) Refused(Words why) => (Said(new BuildOutcome(BuildStatus.Refused, why)), null);
    }

    /// <summary>The problems the Build window's lines name, as Unity's compilers write them (from the project's folder), in
    /// Problems.</summary>
    private async Task ProblemsOfUnityAsync(string project)
    {
        string[] lines = parts.Views.Build.Document.Snapshot.ToString().Split('\n');
        builtTexts = null;
        IReadOnlyList<Problem> found = await BackgroundWork.Run(() => (IReadOnlyList<Problem>)[.. ProblemReader.All(lines.Select(l => l.TrimEnd('\r')))
            .Select(p => p.Path is { } path && !Path.IsPathFullyQualified(path) ? p with { Path = PathNames.Canonical(Path.Combine(project, path)) } : p)
            .Distinct()]);
        foreach (Problem problem in found.Where(p => !session.Problems.Contains(p)))
        {
            session.Problems.Add(Placed(problem));
        }
    }
}
