using Avalonia.Controls;
using Avalonia.Interactivity;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The status bar's Git, in a working tree: the branch checked out, a click opening the branch popup as the
/// toolbar's Git widget does; the commits the branch's upstream has that it lacks and those it has that the upstream
/// lacks, as last fetched, while it tracks one; and the files changed since the last commit, each a click to the window
/// that lists them: the Git window's comparison of the branch with its upstream, and the Commit window. Worded from what
/// the window's Git read last (<see cref="VcsController.Branch"/>, <see cref="VcsController.Divergence"/>,
/// <see cref="VcsController.Changes"/>), never by a git of its own.</summary>
public partial class MainWindow
{
    /// <summary>The status bar's Git as the window's Git last read it: nothing outside a working tree, and no commits for a
    /// detached head or a branch that tracks none.</summary>
    private void ShowGitStatus()
    {
        VcsController vcs = session.Vcs;
        bool tree = vcs.Repository is not null;
        GitBranchButton.IsVisible = tree;
        GitBranchText[ShownWords.TextProperty] = BranchWords;
        GitBranchButton[ShownWords.TipProperty] = VcsWords.GitBranchTip(BranchWords);
        GitChangesButton.IsVisible = tree;
        int changed = vcs.Changes.Count;
        int unversioned = vcs.Changes.Count(c => c.Kind is ChangeKind.Unversioned);
        ShownWords.SetText(GitChangesText, Numbers.Words(changed));
        GitChangesButton[ShownWords.TipProperty] = changed == 0 ? VcsWords.NoChangesToCommit
            : unversioned > 0 ? VcsWords.ChangesToCommitUnversioned(changed, unversioned) : VcsWords.ChangesToCommit(changed);
        if (!tree || vcs.Branch is not { } branch || vcs.Upstream is not { } upstream || vcs.Divergence is not { } apart)
        {
            GitSyncButton.IsVisible = false;
            return;
        }
        GitSyncButton.IsVisible = true;
        ShownWords.SetText(GitIncomingText, Numbers.Words(apart.Behind));
        ShownWords.SetText(GitOutgoingText, Numbers.Words(apart.Ahead));
        GitSyncButton[ShownWords.TipProperty] = VcsWords.SyncTip(apart.Behind, upstream, apart.Ahead, branch);
    }

    private void OnGitSyncClicked(object? sender, RoutedEventArgs e) => CompareWithUpstream();

    private void OnGitChangesClicked(object? sender, RoutedEventArgs e) => ShowToolWindow(ToolWindowIds.Commit);

    /// <summary>The branch beside its upstream in the Git window, as Compare with Current shows a branch: the commits the
    /// upstream has that the branch lacks (incoming) above, and those the branch has that the upstream lacks (outgoing)
    /// below. Null, said, where the branch tracks none.</summary>
    public GitLogView? CompareWithUpstream()
    {
        if (session.Vcs.Branch is not { } branch || session.Vcs.Upstream is not { } upstream)
        {
            status.Text = (session.Vcs.Branch is { } untracked ? Refusals.Untracked(untracked) : VcsWords.DetachedTracksNone);
            return null;
        }
        string current = $"refs/heads/{branch}";
        ShowToolWindow(ToolWindowIds.Git);
        return GitWindow.ShowCompare(new LogRange(current, branch, upstream, upstream), new LogRange(upstream, upstream, current, branch));
    }
}
