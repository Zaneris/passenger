using Passenger.App.Workspace;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The share the open folder lies on isn't answering (<see cref="ProjectSession.Volume"/>): a banner over the editors says
/// so while it lasts, but for a break over before it could be read, and that what is typed and saved is kept; what builds, runs
/// or asks Git greys saying the same. Back, the folder is looked at again and the banner goes by itself.</summary>
public partial class MainWindow
{
    /// <summary>How long the share stays away before the person is told.</summary>
    private static readonly TimeSpan ShareToldAfter = TimeSpan.FromSeconds(2);

    /// <summary>What of Build, Run and Git asks nothing of the folder's files: it ends what runs, or chooses or shows something.</summary>
    private static readonly HashSet<string> NeedNoShare = new(StringComparer.Ordinal)
    {
        AppActions.CancelBuild, AppActions.Stop, AppActions.StopAll, AppActions.RunWindowStop, AppActions.DebugWindowStop, AppActions.EditConfigurations, AppActions.ChooseBuildConfiguration,
        AppActions.ChooseRunTarget, AppActions.ChooseRunConfiguration, AppActions.ChooseDebugConfiguration, AppActions.RunAnything, AppActions.GameKeys,
        AppActions.DiffSettings, AppActions.DiffJumpToSource, AppActions.NextDifference, AppActions.PreviousDifference, AppActions.CommitMessageHistory, AppActions.GroupByDirectory, AppActions.GitLogOtherEnd,
        AppActions.VcsOperations, AppActions.CloneRepository,
    };

    /// <summary>What the banner of a share that isn't answering says, null while it says nothing.</summary>
    public string? ShareAwaySaid => ShareBanner.Said;

    /// <summary>Why an action greys while the open folder's share isn't answering; null where it needs nothing of it, or it answers.</summary>
    private Words? ShareRefuses(IdeAction action) =>
        session.Volume is { IsAway: true } volume && !NeedNoShare.Contains(action.Id)
        && (action.Group == ActionGroups.Build || action.Group == ActionGroups.Run || action.Group == ActionGroups.Git) ? Refusals.ShareAway(volume.Name) : null;

    private void FollowVolume(ProjectSession next)
    {
        ShareBanner.Say(null);
        next.VolumeGone += (_, _) => WhileBound(next, () =>
        {
            FollowActionButtons();
            IdeErrors.Observe(TellShareAwayAsync(next));
        });
        next.VolumeBack += (_, _) => WhileBound(next, () =>
        {
            if (ShareBanner.Said is not null)
            {
                ShareBanner.Say(null);
                status.Text = WindowWords.ShareBack(next.Volume!.Name);
            }
            FollowActionButtons();
            ReadDotnet();
            IdeErrors.Observe(LookAgainAsync());
        });
    }

    private async Task TellShareAwayAsync(ProjectSession open)
    {
        using (BackgroundWork.Scope())
        {
            await Task.Delay(ShareToldAfter);
        }
        if (session == open && open.Volume is { IsAway: true } volume)
        {
            ShareBanner.Say(WindowWords.ShareAwayKept(volume.Name));
        }
    }
}
