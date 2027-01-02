using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The Git log's branches panel's actions that ask the person something or open something: New Branch from and
/// Rename (a name), Delete (asked first for a branch with commits of its own or a remote's), Compare with Current and Show Diff with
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
        panel.DeleteGoneRequested += (_, _) => Request(AppActions.DeleteGoneBranches);
        panel.CompareRequested += (_, branch) => CompareWithCurrent(branch);
        panel.WorkingTreeDiffRequested += (_, branch) => ShowWorkingTreeDiff(WorkingTreeComparison.Of(branch));
        panel.NewTagRequested += (_, branch) => ObserveGit(ShowNewTagAsync(branch.Ref.GitName ?? branch.Ref.FullName));
        panel.MoveTagRequested += (_, tag) => ObserveGit(ShowNewTagAsync("HEAD", tag.Name));
        panel.PushTagRequested += (_, tag) => ObserveGit(PushTagAsync(tag));
        panel.DeleteRemoteTagRequested += (_, tag) => ObserveGit(DeleteRemoteTagAsync(tag));
        panel.NewWorktreeRequested += (_, branch) => ObserveGit(ShowNewWorktreeAsync(branch));
        panel.OpenWorktreeRequested += (_, asked) => TakeWorktree(asked.Worktree, asked.NewWindow);
        panel.RemoveWorktreeRequested += (_, worktree) => ObserveGit(RemoveWorktreeAsync(worktree));
        panel.WhyNotRemoveWorktree = WhyNotRemoveWorktree;
        panel.PushToRequested += (_, branch) => ObserveGit(ShowPushAsync(branch, elsewhere: true));
        panel.AddRemoteRequested += (_, _) => ObserveGit(EditRemoteAsync(null));
        panel.ManageRemotesRequested += (_, _) => ShowRemotes();
        panel.EditRemoteRequested += (_, name) => ObserveGit(EditRemoteNamedAsync(name, EditRemoteAsync));
        panel.RemoveRemoteRequested += (_, name) => ObserveGit(EditRemoteNamedAsync(name, AskRemoveRemoteAsync));
        panel.FavoritesChanged += (_, favorites) => session.State?.GitBranches.Set(favorites);
    }

    /// <summary>What Rename does in the Git window, as Rider's Git.Rename.Local.Branch shares its keys: with the keys in the
    /// branches panel, the local branch chosen there renamed; null elsewhere in it.</summary>
    private RowAct? RenamedBranch() => gitView?.Log.Branches is not { IsKeyboardFocusWithin: true } panel ? null
        : panel.Selected is { Branch: { Kind: RefKind.Local } branch } ? new RowAct(() => ShowRenameBranch(branch), null)
        : new RowAct(() => { }, Refusals.NoLocalBranchChosen);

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

    /// <summary>Delete: a local branch at once where another branch, a remote or a tag holds its commits, else once the person
    /// agrees, either way one command of global Undo (<see cref="DeleteBranchesAsync"/>); a remote's branch, on the remote, or
    /// a tag, once they agree.</summary>
    public async Task<VcsOutcome?> DeleteBranchAsync(BranchInfo branch)
    {
        if (branch.Kind == RefKind.Local)
        {
            return (await session.Vcs.WithOwnCommitsAsync([branch])).Count == 0
                || await ConfirmAsync(VcsWords.DeleteBranchTitle, VcsWords.DeleteBranchAsked(branch.Name), VcsWords.DeleteAnswer, null, lasting: false)
                ? await DeleteBranchesAsync([branch]) : null;
        }
        if (!VcsController.IsOfNoRemote(branch) && branch.Kind == RefKind.Remote && !await ConfirmAsync(VcsWords.DeleteRemoteBranchTitle, VcsWords.DeleteRemoteBranchAsked(branch.Name), VcsWords.DeleteAnswer, null, lasting: true))
        {
            return null;
        }
        if (branch.Kind == RefKind.Tag && !await ConfirmAsync(VcsWords.DeleteTagTitle, VcsWords.DeleteTagAsked(branch.Name), VcsWords.DeleteAnswer, null, lasting: true))
        {
            return null;
        }
        return await session.Vcs.DeleteRefAsync(branch, GitBranches.Remotes);
    }

    /// <summary>Local branches deleted, those that went one command of global Undo, whose Undo makes each again at its commit
    /// with its upstream, and whose Redo deletes them again.</summary>
    private async Task<VcsOutcome> DeleteBranchesAsync(IReadOnlyList<BranchInfo> branches)
    {
        VcsController vcs = session.Vcs;
        (VcsOutcome outcome, IReadOnlyList<DeletedBranch> deleted) = await vcs.DeleteBranchesAsync(branches);
        if (deleted.Count == 0 || vcs != session.Vcs)
        {
            return outcome;
        }
        BranchInfo[] gone = [.. branches.Take(deleted.Count)];
        using CommandHistory.Recording made = Editors.Commands.Record(gone is [var only] ? VcsWords.DeleteBranchNamed(only.Name) : VcsWords.DeleteBranchesNamed(gone.Length));
        made.Also(new CommandHistory.Part(VcsWords.TheBranches(count: gone.Length, names: FewNames.Of([.. gone.Select(b => b.Name)])), _ => null, async redo => redo
            ? (await vcs.DeleteBranchesAsync(gone)).Outcome.Problem
            : await vcs.RestoreBranchesAsync(deleted)));
        return outcome;
    }

    /// <summary>The dialog of <see cref="ShowGoneBranchesAsync"/> while it is open.</summary>
    public GoneBranchesDialog? GoneBranchesWindow { get; private set; }

    /// <summary>Delete Local Branches Gone from Remote…: the branches whose upstream is gone listed, but those checked out here
    /// or in another worktree, and the ones the person leaves checked deleted once they agree to the list; with none, said.</summary>
    public async Task ShowGoneBranchesAsync()
    {
        VcsController vcs = session.Vcs;
        GoneBranchesDialog dialog;
        using (Working? reading = BeginWork(AppActions.DeleteGoneBranches, VcsWords.ReadingBranches))
        {
            if (reading is null)
            {
                return;
            }
            BranchInfo[] gone = [.. (await vcs.BranchTreeAsync()).Branches.Where(b => b.UpstreamGone).OrderBy(b => b.Name, NameOrder.Instance)];
            BranchInfo[] free = [.. gone.Where(b => b is { IsCurrent: false, CheckedOutElsewhere: null })];
            string[] checkedOut = [.. gone.Except(free).Select(b => b.Name)];
            if (free.Length == 0)
            {
                reading.Tell(false, checkedOut.Length == 0 ? VcsWords.NoGoneBranches : VcsWords.GoneCheckedOut(count: checkedOut.Length, names: FewNames.Of(checkedOut)));
                return;
            }
            dialog = new GoneBranchesDialog(free, await vcs.WithOwnCommitsAsync(free), checkedOut);
        }
        GoneBranchesWindow = dialog;
        dialog.Closed += (_, _) => GoneBranchesWindow = GoneBranchesWindow == dialog ? null : GoneBranchesWindow;
        if (await dialog.ShowDialog<IReadOnlyList<BranchInfo>?>(this) is not { Count: > 0 } chosen || vcs != session.Vcs)
        {
            return;
        }
        using Working? deleting = BeginWork(AppActions.DeleteGoneBranches, VcsWords.DeletingBranches);
        if (deleting is not null)
        {
            await DeleteBranchesAsync(chosen);
        }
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
        return CompareWithAsync(compared.LocalOf(file), compared.RevisionOf(file), compared.Name, file.Path, added: file.Kind == ChangeKind.Deleted);
    }
}
