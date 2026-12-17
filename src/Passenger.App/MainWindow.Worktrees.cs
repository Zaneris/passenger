using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>Git's worktrees, other checkouts of the repository in folders of their own: made in the New Worktree dialog
/// (the Git menu, or New Worktree from… in a branch's or tag's menu in the Git log's branches), opened one way wherever
/// asked (<see cref="OpenWorktree"/>), and removed once the person agrees, told what is lost.</summary>
public partial class MainWindow
{
    private WorktreeDialog? worktreeDialog;

    /// <summary>The New Worktree dialog while it is open.</summary>
    public WorktreeDialog? WorktreeWindow => worktreeDialog;

    /// <summary>New Worktree… from a branch or tag (null for HEAD): the dialog over the window, then the worktree it closes
    /// with made, trusted as the repository is and opened in a window of its own where asked.</summary>
    public async Task ShowNewWorktreeAsync(BranchInfo? from)
    {
        VcsController vcs = session.Vcs;
        if (vcs.WhyNotNewWorktree is { } refused)
        {
            Refuse(refused);
            return;
        }
        WorktreeStart start;
        using (Working? reading = BeginWork(AppActions.NewWorktree, VcsWords.ReadingBranchesAndWorktrees))
        {
            if (reading is null)
            {
                return;
            }
            (IReadOnlyList<BranchInfo> branches, _) = await vcs.BranchTreeAsync();
            IReadOnlyList<WorktreeInfo> worktrees = await vcs.WorktreesAsync();
            start = new WorktreeStart(from, branches, worktrees.FirstOrDefault(w => w.IsMain)?.Folder ?? vcs.Repository!.Root);
        }
        WorktreeDialog dialog = new(start, vcs.CommitAtAsync);
        worktreeDialog = dialog;
        dialog.Closed += (_, _) => worktreeDialog = worktreeDialog == dialog ? null : worktreeDialog;
        if (await dialog.ShowDialog<WorktreeChoice?>(this) is not { } choice || vcs != session.Vcs || !(await vcs.AddWorktreeAsync(choice.Plan)).Succeeded)
        {
            return;
        }
        await CarryIntoWorktreeAsync(PathNames.Canonical(choice.Plan.Folder));
        if (choice.Open)
        {
            OpenWorktree(choice.Plan.Folder, newWindow: true);
        }
        else
        {
            TrustAsRepository(PathNames.Canonical(choice.Plan.Folder), vcs.Repository?.CommonDir);
        }
    }

    /// <summary>What configures the work in this window's folder carried into the same folder of a worktree just made, where
    /// the folder keeps its documents in its .passenger (<see cref="State.PassengerFolder.CarryOver"/>), before any window opens
    /// it; written first.</summary>
    private async Task CarryIntoWorktreeAsync(string worktree)
    {
        if (session.State is not { Top: { } top } kept || session.Folder is not { } folder || PathNames.Relative(folder, top) is not { } below)
        {
            return;
        }
        kept.Flush();
        string opened = below == "." ? worktree : Path.GetFullPath(Path.Join(worktree, below));
        string root = StateFolder;
        await BackgroundWork.Run(() =>
        {
            try
            {
                State.PassengerFolder.CarryOver(kept.Place, State.PassengerFolder.DocumentsOf(opened, worktree), worktree,
                    Path.Join(kept.Folder, State.ProjectState.RunSecretsFile), Path.Join(State.ProjectState.FolderOf(root, opened), State.ProjectState.RunSecretsFile));
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                IdeErrors.Write($"State: what configures the work in {folder} was not carried into the worktree {worktree} ({refused.Message})");
            }
        });
    }

    /// <summary>Open Worktree…: the repository's worktrees to choose from, each by what it has checked out with its folder's
    /// name beside it, this window's first and marked so, then the last used first (opened in Passenger, else made), one
    /// another window shows saying so and, chosen, bringing that window forward (<see cref="ShownElsewhere"/>); another opens
    /// through <see cref="OpenWorktree"/>, in a window of its own where asked (<see cref="WorktreesPopup.InNewWindow"/>), and
    /// Delete removes the one chosen as Remove Worktree… does. Null, said, with no other worktree or the action under way.</summary>
    public async Task<WorktreesPopup?> ShowWorktreesAsync()
    {
        VcsController vcs = session.Vcs;
        if (vcs.WhyNotOpenWorktree is { } refused)
        {
            Refuse(refused);
            return null;
        }
        using Working? reading = BeginWork(AppActions.Worktrees, VcsWords.ReadingWorktrees);
        if (reading is null)
        {
            return null;
        }
        IReadOnlyList<WorktreeInfo> worktrees = await vcs.WorktreesAsync();
        if (vcs != session.Vcs)
        {
            return null;
        }
        WorktreesPopup popup = new(TitleOf(AppActions.Worktrees), Listed(worktrees), async chosen =>
            vcs == session.Vcs && await RemoveWorktreeAsync(chosen.Worktree) ? Listed(await vcs.WorktreesAsync()) : null);
        popups.Show(popup, chosen =>
        {
            if (chosen is not { Here: false })
            {
                return;
            }
            if (ShownElsewhere(chosen.Worktree) is { } other)
            {
                PassengerApp.BringForward(other);
            }
            else
            {
                OpenWorktree(chosen.Worktree.Folder, popup.InNewWindow);
            }
        });
        return popup;

        IReadOnlyList<WorktreeRow> Listed(IReadOnlyList<WorktreeInfo> read)
        {
            IReadOnlyDictionary<WorktreeInfo, DateTimeOffset> opened = WorktreeRow.LastOpened(read, (RecentKept?.Value ?? new()).Solutions.Select(recent => KeyValuePair.Create(recent.Key, recent.Value.Opened)));
            return [.. read.Where(w => w.Gone is null && !w.Bare).Select(w => new WorktreeRow(ToolWindows.BranchesPanel.CheckedOut(w), ToolWindows.BranchesPanel.Named(w, read), w, vcs.Shows(w),
                Elsewhere: ShownElsewhere(w) is not null, Used: opened.TryGetValue(w, out DateTimeOffset at) ? at : w.Made))];
        }
    }

    /// <summary>Another window on a worktree (<see cref="IsOn"/>): the one a row's mark in Open Worktree… is for, which
    /// choosing the row brings forward.</summary>
    private MainWindow? ShownElsewhere(WorktreeInfo worktree) =>
        PassengerApp.Windows.FirstOrDefault(other => other != this && IsOn(other, PathNames.Canonical(worktree.Folder)));

    /// <summary>Whether a window is on the worktree in a folder, whatever solution, project or folder of it the window shows
    /// or is opening: its repository's top is that folder, so a window in a worktree nested in another counts for the nested
    /// one alone and one on a submodule for neither; its repository not yet read, it holds that folder itself. The one rule
    /// for Open Worktree…'s mark and choice, the refusal to remove a worktree, and the window a launch's --worktree goes to.</summary>
    internal static bool IsOn(MainWindow window, string worktree) =>
        window.Vcs.Repository is { } read ? PathNames.Same(read.Root, worktree) : window.FolderHeld is { } held && PathNames.Same(held, worktree);

    /// <summary>The one way a worktree opens (Open Worktree…, the branches panel's Open, New Worktree…): showing what this
    /// window shows of its repository, the solution, project or folder at the same path below the worktree's top where it
    /// has one, else its folder; trusted as the repository is, and in a window of its own with <paramref name="newWindow"/>,
    /// else where Open project in says.</summary>
    public void OpenWorktree(string worktree, bool newWindow)
    {
        if (newWindow)
        {
            OpenWorktreeApart(worktree);
        }
        else
        {
            OpenChosen(TrustedInWorktree(worktree), null);
        }
    }

    /// <summary>A worktree opened in a window of its own as <see cref="OpenWorktree"/> opens one (a launch's too,
    /// <see cref="WorktreeLaunch"/>): that window.</summary>
    internal MainWindow OpenWorktreeApart(string worktree) => PassengerApp.OpenProject(TrustedInWorktree(worktree), OpenTarget.NewWindow, this);

    /// <summary>What this window opens of a worktree (<see cref="SameInWorktree"/>), the worktree first trusted as the
    /// repository is.</summary>
    private string TrustedInWorktree(string worktree)
    {
        string folder = PathNames.Canonical(worktree);
        TrustAsRepository(folder, session.Vcs.Repository?.CommonDir);
        return SameInWorktree(session.Workspace?.OpenedAs, session.Vcs.Repository?.Root, folder);
    }

    /// <summary>What a worktree opens on (<see cref="OpenWorktree"/>, <see cref="WorktreeLaunch"/>): the solution, project or
    /// folder at the same path below its folder as <paramref name="shown"/> lies below <paramref name="top"/>, the top of
    /// the worktree it was opened in, where the worktree has one; else the worktree's folder. Canonical paths.</summary>
    internal static string SameInWorktree(string? shown, string? top, string worktree)
    {
        string? same = shown is not null && top is not null && PathNames.Relative(shown, top) is { } below
            ? PathNames.Canonical(Path.Combine(worktree, below))
            : null;
        return same is not null && (File.Exists(same) || Directory.Exists(same)) ? same : worktree;
    }

    /// <summary>Remove Worktree… in the branches panel, and Delete in Open Worktree…: refused, said, by the one rule
    /// (<see cref="ToolWindows.BranchesPanel.WhyNotRemove(WorktreeInfo, VcsController, Func{WorktreeInfo, Words})"/>) or while
    /// another removal is under way, before the question and once it is answered; else, the person agreeing, told what goes
    /// to the Trash with its folder (its changes no commit holds, the files git ignores there), the folder moved there and
    /// the worktree forgotten by git (<see cref="VcsController.RemoveWorktreeAsync"/>). Whether it went.</summary>
    public async Task<bool> RemoveWorktreeAsync(WorktreeInfo worktree)
    {
        VcsController vcs = session.Vcs;
        if (Refused())
        {
            return false;
        }
        int? changes = await vcs.WorktreeChangesAsync(worktree);
        string? branch = worktree.BranchName;
        string folder = PathNames.Shown(worktree.Folder, null);
        Words text = worktree.Gone is not null
            ? branch is null ? VcsWords.ForgetWorktree(worktree.Name) : VcsWords.ForgetWorktreeBranchStays(worktree.Name, branch)
            : changes is int changed and > 0
                ? branch is null ? VcsWords.TrashWorktree(worktree.Name, folder, changed) : VcsWords.TrashWorktreeBranchStays(worktree.Name, folder, changed, branch)
                : branch is null ? VcsWords.TrashCommittedWorktree(worktree.Name, folder) : VcsWords.TrashCommittedWorktreeBranchStays(worktree.Name, folder, branch);
        // Asked again once answered: a window may have opened the worktree while the question stood.
        if (!await ConfirmAsync(VcsWords.RemoveWorktreeTitle, text, VcsWords.RemoveAnswer, null) || vcs != session.Vcs || Refused())
        {
            return false;
        }
        await vcs.RemoveWorktreeAsync(worktree);
        return true;

        bool Refused()
        {
            if ((work.Of(AppActions.Worktrees) is { } under ? ActionWork.Busy(under) : ToolWindows.BranchesPanel.WhyNotRemove(worktree, vcs, WhyNotRemoveWorktree)) is not { } refused)
            {
                return false;
            }
            Refuse(refused);
            return true;
        }
    }

    /// <summary>Why a worktree cannot be removed while a window of this Passenger is on it (<see cref="IsOn"/>); null where
    /// none is.</summary>
    private static Words? WhyNotRemoveWorktree(WorktreeInfo worktree) =>
        PassengerApp.Windows.Any(w => IsOn(w, PathNames.Canonical(worktree.Folder))) ? VcsWords.WorktreeShownElsewhere(worktree.Name) : null;

    /// <summary>The one rule a worktree opened as a worktree (Open Worktree…, the branches panel, New Worktree…, a launch's
    /// --worktree) is trusted by: as its repository is, the folder git keeps it in (<paramref name="repository"/>, its common
    /// folder, which trusting the main worktree trusts), never as the worktree it was opened from happens to be; only where
    /// trusting it trusts it alone (beside the repository, in no other), and never on an agent's input (<see cref="TrustFolder"/>).</summary>
    private void TrustAsRepository(string worktree, string? repository)
    {
        if (repository is not null && WorkspaceTrust.Trusts(repository) && !WorkspaceTrust.Trusts(worktree) && WorkspaceTrust.TrustsAlone(worktree))
        {
            TrustFolder(worktree);
        }
    }

    /// <summary>A launch's worktree this window is about to open, with its repository's folder, trusted as Open Worktree…
    /// trusts one (<see cref="TrustAsRepository"/>) as the folder begins, once the person's kept trust is in.</summary>
    private (string Worktree, string Repository)? launchedWorktree;

    /// <summary>The next folder this window opens is a launch's worktree (<c>--worktree</c>): it begins trusted as its
    /// repository is (<see cref="TrustLaunchedWorktree"/>).</summary>
    internal void OpensWorktree(string worktree, string repository) => launchedWorktree = (worktree, repository);

    /// <summary>The folder beginning, where it is the launch's worktree this window was opening, trusted as its repository
    /// is, before its session asks the person; the launch's mark gone either way.</summary>
    private void TrustLaunchedWorktree(string folder)
    {
        if (launchedWorktree is { } launched && PathNames.Within(folder, launched.Worktree))
        {
            TrustAsRepository(launched.Worktree, launched.Repository);
        }
        launchedWorktree = null;
    }
}
