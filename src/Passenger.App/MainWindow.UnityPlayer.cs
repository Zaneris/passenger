using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.EditorLinks;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A Unity project's player built for a start of its Unity Player configuration (<see cref="UnityLaunch"/>) or an
/// export of a platform's (<see cref="BuildRunController.ExportUnityAsync"/>): by the editor linked to the window through
/// Passenger's package where one has the project open, else by the project's version of Unity started in batch mode on it,
/// which runs the package's build; an editor open on the project but not linked is said, as Unity lets one editor at a time
/// open a project.</summary>
public partial class MainWindow
{
    /// <summary>The consoles the editors' messages are written to while each builds its project's player, by project.</summary>
    private readonly Dictionary<string, ConsoleSink> unityBuilding = new(PathNames.Comparer);

    /// <summary>The player of <paramref name="project"/> built as <paramref name="ask"/> says, what Unity says as it builds
    /// written to <paramref name="console"/>; or why not.</summary>
    private async Task<(UnityPlayerBuilt? Built, Words? Problem)> BuildUnityPlayerAsync(string project, UnityPlayerAsk ask, ConsoleSink console, CancellationToken stop)
    {
        UiThread.Check();
        string name = Path.GetFileName(project);
        if (session.UnityEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, project)) is { } linked)
        {
            unityBuilding[project] = console;
            try
            {
                JsonElement answer = await linked.RequestAsync(ask.Platform is null ? "buildPlayer" : "exportPlayer", Asked(ask), UnityEditorLink.Building, stop);
                return UnityPlayers.Read(answer) is { } built ? (built, null) : (null, BuildWords.UnityPlayerUnbuilt(name, BuildWords.UnityPlayerUnnamed));
            }
            catch (Exception refused) when (refused is EditorRefused or EditorUnanswered or EditorBroke)
            {
                return (null, BuildWords.UnityPlayerUnbuilt(name, ((IWordedFailure)refused).Why));
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return (null, BuildRunController.StoppedStarting(name));
            }
            finally
            {
                unityBuilding.Remove(project);
            }
        }
        (DotnetProcess? open, Passenger.Workspace.UnityEditor? installed, string? version, bool packaged) = await BackgroundWork.Run(() =>
            (RunningUnityEditor(project), UnityEditors.For(project), UnityProject.EditorVersion(project), File.Exists(Path.Combine(UnityPackage.FolderIn(project), UnityPackage.Manifest))));
        if (open is not null)
        {
            return (null, Refusals.UnityEditorBuildsUnlinked(name));
        }
        if (installed is null)
        {
            return (null, Refusals.NoUnityEditorInstalled(name, version ?? "?"));
        }
        if (!packaged)
        {
            return (null, Refusals.UnityPackageBuildsPlayer(name));
        }
        console.Say(BuildWords.BuildingUnityPlayerInBatch(name, installed.Version));
        UnityPlayerBuilt? found = null;
        Words? unbuilt = null;
        try
        {
            ConsoleOutcome ran = await ConsoleCommand.RunAsync(console, ChildProcesses.Command(installed.Executable, UnityPlayers.ExportArguments(project, ask), project), stop,
                lines: line =>
                {
                    found ??= UnityPlayers.ReadLine(line);
                    unbuilt ??= UnityPlayers.RefusalIn(line);
                });
            return found is not null && ran.Succeeded ? (found, null)
                : (null, BuildWords.UnityPlayerUnbuilt(name, unbuilt ?? BuildWords.UnityBatchEnded(ran.ExitCode)));
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return (null, BuildRunController.StoppedStarting(name));
        }
        catch (Exception unstarted) when (unstarted is System.ComponentModel.Win32Exception or IOException)
        {
            return (null, BuildWords.UnityPlayerUnbuilt(name, RefusedException.Of(unstarted)));
        }

        // As the package's buildPlayer and exportPlayer read them.
        static JsonObject Asked(UnityPlayerAsk ask) => ask.Platform is not { } platform ? new JsonObject { ["output"] = ask.Output } : new JsonObject
        {
            ["output"] = ask.Output,
            ["target"] = platform.Target,
            ["server"] = platform.Server,
            ["scenes"] = new JsonArray([.. (ask.Scenes ?? []).Select(s => (JsonNode)JsonValue.Create(s))]),
            ["development"] = ask.Development,
        };
    }
}
