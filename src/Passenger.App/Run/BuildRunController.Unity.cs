using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>A Unity project's player built before a start of its configuration (<see cref="LaunchPlan.Unity"/>): asked of
/// the window (<see cref="BuildRunParts.UnityPlayer"/>), which has the project's editor build it, the Build window showing
/// what the editor says as it builds and what the build came to; or the one an export just built and handed over.</summary>
public sealed partial class BuildRunController
{
    /// <summary>The plan given the player its start built (its program, its backend), or why there is none.</summary>
    private async Task<(LaunchPlan? Plan, Words? Problem)> BuildUnityPlayerAsync(LaunchPlan plan, string project, Working work)
    {
        string name = Path.GetFileName(project);
        // A player an export just built is the one this start runs: nothing builds it again.
        if (handedPlayer is { } handed && PathNames.Same(handed.Project, project))
        {
            handedPlayer = null;
            return (plan with { Program = handed.Built.Program, UnityBuilt = handed.Built }, null);
        }
        if (parts.UnityPlayer is not { } player)
        {
            return (plan, null);
        }
        work.Say(BuildWords.BuildingUnityPlayer(name));
        parts.Views.Build.Clear();
        parts.Views.Build.Say(BuildWords.BuildingUnityPlayer(name));
        if (OpensBuildWindow(BuildCause.BeforeLaunch))
        {
            parts.Dock.Show(ToolWindowIds.Build);
        }
        (UnityPlayerBuilt? built, Words? unbuilt) = await player(project, new UnityPlayerAsk(UnityPlayers.OutputIn(project)), parts.Views.Build.Sink, work.Stopping);
        if (built is null)
        {
            Words why = unbuilt ?? BuildWords.UnityPlayerUnbuilt(name, BuildWords.UnityPlayerUnnamed);
            parts.Views.Build.Say(why);
            return (null, why);
        }
        parts.Views.Build.Say(BuildWords.UnityPlayerBuilt(name, built.Program));
        return (plan with { Program = built.Program, UnityBuilt = built }, null);
    }
}
