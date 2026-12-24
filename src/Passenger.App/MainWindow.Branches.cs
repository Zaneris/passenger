using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The Git log's branches panel's actions that ask the person something or open something: New Branch from and
/// Rename (a name), Delete (asked first for a branch not merged or a remote's), Compare with Current and Show Diff with
/// Working Tree (each a tab of the Git window); and the favourites, kept with the folder.</summary>
public partial class MainWindow
{
    /// <summary>The Git log's branches panel.</summary>
    public BranchesPanel GitBranches => GitLog.Branches!;

    /// <summary>The folder's favourite branches, kept for the branches panel until the Git window is built.</summary>
    private GitBranchesState branchFavorites = new();

    /// <summary>The branches panel's requests and favourites, as the Git window is built.</summary>
    private void FollowBranches(BranchesPanel panel)
    {
        panel.Favorites = branchFavorites;
        panel.NewBranchRequested += (_, branch) => ShowNewBranchFrom(branch);
        panel.CheckoutRequested += (_, asked) => ObserveGit(CheckoutAsync(asked.Branch, asked.All));
        panel.MergeRequested += (_, branch) => ObserveGit(MergeBranchAsync(branch));
        panel.RebaseRequested += (_, onto) => ObserveGit(RebaseOntoAsync(onto));
        panel.CheckoutAndRebaseRequested += (_, branch) => ObserveGit(CheckoutAndRebaseAsync(branch));
        panel.UpdateRequested += (_, _) => ObserveGit(UpdateProjectAsync(session.Vcs));
        panel.RenameRequested += (_, branch) => ShowRenameBranch(branch);
        panel.PushRequested += (_, branch) => ObserveGit(ShowPushAsync(branch, elsewhere: false));
        panel.DeleteRequested += (_, branch) => ObserveGit(DeleteBranchAsync(branch));
        panel.CompareRequested += (_, branch) => CompareWithCurrent(branch);
        panel.WorkingTreeDiffRequested += (_, branch) => ShowWorkingTreeDiff(WorkingTreeComparison.Of(branch));
        panel.NewTagRequested += (_, branch) => ObserveGit(ShowNewTagAsync(branch.Ref.GitName ?? branch.Ref.FullName));
        panel.MoveTagRequested += (_, tag) => ObserveGit(ShowNewTagAsync("HEAD", tag.Name));
        panel.PushTagRequested += (_, tag) => ObserveGit(PushTagAsync(tag));
        panel.DeleteRemoteTagRequested += (_, tag) => ObserveGit(DeleteRemoteTagAsync(tag));
        panel.NewWorktreeRequested += (_, branch) => ObserveGit(ShowNewWorktreeAsync(branch));
        panel.OpenWorktreeRequested += (_, asked) => OpenWorktree(asked.Worktree.Folder, asked.NewWindow);
        panel.RemoveWorktreeRequested += (_, worktree) => ObserveGit(RemoveWorktreeAsync(worktree));
        panel.WhyNotRemoveWorktree = WhyNotRemoveWorktree;
        panel.PushToRequested += (_, branch) => ObserveGit(ShowPushAsync(branch, elsewhere: true));
        panel.AddRemoteRequested += (_, _) => ObserveGit(EditRemoteAsync(null));
        panel.ManageRemotesRequested += (_, _) => ShowRemotes();
        panel.EditRemoteRequested += (_, name) => ObserveGit(EditRemoteNamedAsync(name, EditRemoteAsync));
        panel.RemoveRemoteRequested += (_, name) => ObserveGit(EditRemoteNamedAsync(name, AskRemoveRemoteAsync));
        panel.FavoritesChanged += (_, favorites) => session.State?.GitBranches.Set(favorites);
    }

    /// <summary>Rider's Git.Rename.Local.Branch shares Rename's keys (Ctrl+R, R in its Visual Studio keymap): while the
    /// branches panel has them, they rename the local branch chosen there rather than a symbol.</summary>
    private bool BranchesTake(string action)
    {
        if (action != AppActions.Rename || gitView?.Log.Branches is not { IsKeyboardFocusWithin: true } panel || panel.Selected is not { Branch: { Kind: RefKind.Local } branch })
        {
            return false;
        }
        ShowRenameBranch(branch);
        return true;
    }

    /// <summary>New Branch from: its name asked for (a remote branch's own name to begin with), then made there and
    /// checked out.</summary>
    public NamePopup ShowNewBranchFrom(BranchInfo from)
    {
        string initial = from.Kind switch
        {
            RefKind.Local => from.Name,
            RefKind.Remote => from.Name[(from.Name.IndexOf('/', StringComparison.Ordinal) + 1)..],
            _ => string.Empty,
        };
        NamePopup popup = new(VcsWords.CreateBranchFrom(from.Name), initial,
            async name => (await SwitchWithChangesAsync(name.Trim(), from.Ref.FullName, () => session.Vcs.NewBranchFromAsync(name.Trim(), from)))?.Problem);
        popups.Show(popup, _ => { });
        return popup;
    }

    /// <summary>Rename of a local branch; a log filtered to it follows it to its new name.</summary>
    public NamePopup ShowRenameBranch(BranchInfo branch)
    {
        NamePopup popup = new(VcsWords.RenameBranchNamed(branch.Name), branch.Name, async name =>
        {
            string renamed = name.Trim();
            bool followed = GitLog.BranchFilter == branch.Ref.FullName;
            VcsOutcome outcome = await session.Vcs.RenameBranchAsync(branch, renamed);
            if (outcome.Succeeded && followed)
            {
                GitLog.FilterBranch(branch with { Ref = branch.Ref with { FullName = $"refs/heads/{renamed}", Name = renamed } });
            }
            return outcome.Problem;
        });
        popups.Show(popup, _ => { });
        return popup;
    }

    /// <summary>Delete: a local branch at once when its commits are all in HEAD's history, else once the person agrees
    /// to lose them; a remote's branch, on the remote, once they agree; a tag at once.</summary>
    public async Task<VcsOutcome?> DeleteBranchAsync(BranchInfo branch)
    {
        bool force = false;
        if (branch.Kind == RefKind.Local && !await session.Vcs.IsMergedAsync(branch))
        {
            if (!await ConfirmAsync(VcsWords.NotFullyMergedTitle, VcsWords.NotFullyMergedAsked(branch.Name, session.Vcs.Branch ?? Head), VcsWords.DeleteAnswer, null, lasting: true))
            {
                return null;
            }
            force = true;
        }
        else if (branch.Kind == RefKind.Remote && !await ConfirmAsync(VcsWords.DeleteRemoteBranchTitle, VcsWords.DeleteRemoteBranchAsked(branch.Name), VcsWords.DeleteAnswer, null, lasting: true))
        {
            return null;
        }
        return await session.Vcs.DeleteRefAsync(branch, force, GitBranches.Remotes);
    }

    /// <summary>Compare with Current: a tab of the Git window with the commits the branch has that the current one
    /// lacks above, and those it lacks below.</summary>
    public GitLogView CompareWithCurrent(BranchInfo branch)
    {
        string current = session.Vcs.Branch ?? "HEAD";
        string currentRef = session.Vcs.Branch is { } name ? $"refs/heads/{name}" : "HEAD";
        ShowToolWindow(ToolWindowIds.Git);
        return GitWindow.ShowCompare(new LogRange(currentRef, current, branch.Ref.FullName, branch.Name), new LogRange(branch.Ref.FullName, branch.Name, currentRef, current));
    }

    /// <summary>Show Diff with Working Tree: a tab of the Git window listing the files that differ between a branch and the
    /// working tree, or those a stash holds (nothing applied), each opening as the branch or stash has it beside the file,
    /// where Settings opens diffs.</summary>
    public WorkingTreeDiffView? ShowWorkingTreeDiff(WorkingTreeComparison compared)
    {
        if (session.Vcs.Repository is null)
        {
            status.Text = session.Vcs.NoRepository;
            return null;
        }
        ShowToolWindow(ToolWindowIds.Git);
        return GitWindow.ShowWorkingTreeDiff(compared);
    }

    /// <summary>A file of a Show Diff with Working Tree tab beside the file now, as the branch or stash has it; an empty side
    /// where it has none of the file (a branch's file added since, one a stash deleted). A file a stash renamed is beside
    /// where the working tree still has it.</summary>
    private Task<IDiffHost?> CompareWithWorkingTreeAsync(WorkingTreeComparison compared, FileChange file)
    {
        if (compared.Stash is null)
        {
            return CompareWithAsync(file.Path, compared.Revision, compared.Name, file.From ?? file.Path, added: file.Kind == ChangeKind.Added);
        }
        string local = file is { Kind: ChangeKind.Renamed, From: { } from } && !File.Exists(file.Path) ? from : file.Path;
        return CompareWithAsync(local, compared.RevisionOf(file), compared.Name, file.Path, added: file.Kind == ChangeKind.Deleted);
    }
}
