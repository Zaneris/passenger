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
            (IReadOnlyList<BranchInfo> branches, _) = await vcs.RecentBranchesAsync();
            IReadOnlyList<WorktreeInfo> worktrees = await vcs.WorktreesAsync();
            start = new WorktreeStart(from, BranchLists.Ordered(branches, BranchFavorites), worktrees.FirstOrDefault(w => w.IsMain)?.Folder ?? vcs.Repository!.Root);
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

    /// <summary>Open Worktree…: the repository's worktrees, or those left of the one a folder now gone was in, to choose from,
    /// each by what it has checked out with its folder's name beside it, in <see cref="WorktreeRow.Ordered"/>'s order; one
    /// chosen opens (<see cref="TakeWorktree"/>), in a window of its own where asked (<see cref="WorktreesPopup.InNewWindow"/>),
    /// and Delete removes it as Remove Worktree… does. Null, said, with no other worktree or the action under way.</summary>
    public async Task<WorktreesPopup?> ShowWorktreesAsync()
    {
        VcsController vcs = session.Vcs;
        if (WhyNotOpenWorktree() is { } refused)
        {
            Refuse(refused);
            return null;
        }
        using Working? reading = BeginWork(AppActions.Worktrees, VcsWords.ReadingWorktrees);
        if (reading is null)
        {
            return null;
        }
        IReadOnlyList<WorktreeInfo> worktrees = await (LeftTree is { } left ? Git.WorktreesAsync(left.CommonDir) : vcs.WorktreesAsync());
        if (vcs != session.Vcs)
        {
            return null;
        }
        WorktreesPopup popup = new(TitleOf(AppActions.Worktrees), WorktreeRows(worktrees), chosen =>
            vcs == session.Vcs ? BeginRemovalAsync(chosen.Worktree) : Task.CompletedTask);
        // However it closes, why a worktree stayed was seen.
        popup.DetachedFromVisualTree += (_, _) => vcs.ForgetStayed(popup.Stayed);
        popups.Show(popup, chosen =>
        {
            if (chosen is { Here: false })
            {
                TakeWorktree(chosen.Worktree, popup.InNewWindow);
            }
        });
        return popup;
    }

    /// <summary>Why Open Worktree… has nothing to offer: the open folder's reason, or, its folder gone, none but for one that
    /// was in no working tree.</summary>
    private Words? WhyNotOpenWorktree() => LeftTree is not null ? null : session.Folder is null ? Refusals.NoFolder : session.Vcs.WhyNotOpenWorktree;

    /// <summary>The working tree a folder now gone was in, while the window has no other folder open: its repository is what
    /// the window opens a worktree of.</summary>
    private Git? LeftTree => session.Folder is null ? goneFolder?.Tree : null;

    /// <summary>The worktrees git lists that are there to open, as Open Worktree… and the Welcome screen show them.</summary>
    private IReadOnlyList<WorktreeRow> WorktreeRows(IReadOnlyList<WorktreeInfo> read)
    {
        IReadOnlyDictionary<WorktreeInfo, DateTimeOffset> opened = WorktreeRow.LastOpened(read, (RecentKept?.Value ?? new()).Solutions.Select(recent => KeyValuePair.Create(recent.Key, recent.Value.Opened)));
        return [.. read.Where(w => w.Gone is null && !w.Bare).Select(w => new WorktreeRow(ToolWindows.BranchesPanel.CheckedOut(w), ToolWindows.BranchesPanel.Named(w, read), w, session.Vcs.Shows(w),
            Elsewhere: ShownElsewhere(w) is not null, Used: opened.TryGetValue(w, out DateTimeOffset at) ? at : w.Made) { Removal = session.Vcs.RemovalOf(w) })];
    }

    /// <summary>A worktree chosen of those listed (Open Worktree…'s, the branches panel's): the window that shows it brought
    /// forward, else it opened (<see cref="OpenWorktree"/>).</summary>
    private void TakeWorktree(WorktreeInfo chosen, bool newWindow)
    {
        if (ShownElsewhere(chosen) is { } other)
        {
            PassengerApp.BringForward(other);
        }
        else
        {
            OpenWorktree(chosen.Folder, newWindow);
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

    /// <summary>What this window opens of a worktree (<see cref="SameInWorktree"/>), as it shows or, its folder gone, showed
    /// its repository, the worktree first trusted as the repository is.</summary>
    private string TrustedInWorktree(string worktree)
    {
        string folder = PathNames.Canonical(worktree);
        Git? tree = LeftTree ?? session.Vcs.Repository;
        TrustAsRepository(folder, tree?.CommonDir);
        return SameInWorktree(LeftTree is null ? session.Workspace?.OpenedAs : goneFolder?.OpenedAs, tree?.Root, folder);
    }

    /// <summary>What a worktree opens on (<see cref="OpenWorktree"/>, <see cref="WorktreeLaunch"/>): the solution, project or
    /// folder at the same path below its folder as <paramref name="shown"/> lies below <paramref name="top"/>, the top of
    /// the worktree it was opened in, where the worktree has one, no link out of it; else the worktree's folder. Canonical
    /// paths.</summary>
    internal static string SameInWorktree(string? shown, string? top, string worktree)
    {
        string? same = shown is not null && top is not null && PathNames.Relative(shown, top) is { } below
            ? PathNames.Canonical(Path.Combine(worktree, below))
            : null;
        return same is not null && PathNames.Within(same, worktree) && (File.Exists(same) || Directory.Exists(same)) ? same : worktree;
    }

    /// <summary>Remove Worktree… (<see cref="BeginRemovalAsync"/>) to its end: whether it was agreed to.</summary>
    public async Task<bool> RemoveWorktreeAsync(WorktreeInfo worktree)
    {
        if (await BeginRemovalAsync(worktree) is not { } removal)
        {
            return false;
        }
        await removal.Ended;
        return true;
    }

    /// <summary>A removal the person agreed to, done once the worktree has gone or stayed.</summary>
    private sealed record Removal(Task Ended);

    /// <summary>Remove Worktree… in the branches panel, and Delete in Open Worktree…: refused, said, by the one rule
    /// (<see cref="ToolWindows.BranchesPanel.WhyNotRemove(WorktreeInfo, VcsController, Func{WorktreeInfo, Words})"/>), before
    /// the question and once it is answered; else, the person agreeing, told what goes to the Trash with its folder (its
    /// changes no commit holds, or that git could not say which, the files git ignores there), its removal begun
    /// (<see cref="VcsController.RemoveWorktreeAsync"/>). That, or null where they did not agree.</summary>
    private async Task<Removal?> BeginRemovalAsync(WorktreeInfo worktree)
    {
        VcsController vcs = session.Vcs;
        if (Refused())
        {
            return null;
        }
        (int? changes, Words? unsaid) = await vcs.WorktreeChangesAsync(worktree);
        string? branch = worktree.BranchName;
        string folder = PathNames.Shown(worktree.Folder, null);
        Words text = worktree.Gone is not null
            ? branch is null ? VcsWords.ForgetWorktree(worktree.Name) : VcsWords.ForgetWorktreeBranchStays(worktree.Name, branch)
            : unsaid is not null
                ? branch is null ? VcsWords.TrashUnreadWorktree(worktree.Name, folder, unsaid) : VcsWords.TrashUnreadWorktreeBranchStays(worktree.Name, folder, unsaid, branch)
            : changes is int changed and > 0
                ? branch is null ? VcsWords.TrashWorktree(worktree.Name, folder, changed) : VcsWords.TrashWorktreeBranchStays(worktree.Name, folder, changed, branch)
                : branch is null ? VcsWords.TrashCommittedWorktree(worktree.Name, folder) : VcsWords.TrashCommittedWorktreeBranchStays(worktree.Name, folder, branch);
        // Asked again once answered: a window may have opened the worktree while the question stood.
        if (!await ConfirmAsync(VcsWords.RemoveWorktreeTitle, text, VcsWords.RemoveAnswer, null, lasting: changes > 0 || unsaid is not null) || vcs != session.Vcs || Refused())
        {
            return null;
        }
        Task<VcsOutcome> ended = vcs.RemoveWorktreeAsync(worktree);
        IdeErrors.Observe(ended);
        return new Removal(ended);

        bool Refused()
        {
            if ((vcs.Repository is null ? vcs.NoRepository : ToolWindows.BranchesPanel.WhyNotRemove(worktree, vcs, WhyNotRemoveWorktree)) is not { } refused)
            {
                return false;
            }
            Refuse(refused);
            return true;
        }
    }

    /// <summary>Why a worktree cannot be removed while a window of this Passenger is on it (<see cref="IsOn"/>); null where
    /// none is, one with no window that answers an agent about it ending as it is removed (<see cref="Mcp.WorktreeClaims"/>).</summary>
    private static Words? WhyNotRemoveWorktree(WorktreeInfo worktree) =>
        PassengerApp.Windows.Any(w => IsOn(w, PathNames.Canonical(worktree.Folder))) ? VcsWords.WorktreeShownElsewhere(worktree.Name) : null;

    /// <summary>A worktree opened as a worktree (Open Worktree…, the branches panel, New Worktree…, a launch's --worktree)
    /// trusted as its repository is (<see cref="WorkspaceTrust.TrustsWorktree"/>, <paramref name="repository"/> the folder git
    /// keeps it in), and never on an agent's input (<see cref="TrustFolder"/>).</summary>
    private void TrustAsRepository(string worktree, string? repository)
    {
        if (repository is not null && !WorkspaceTrust.Trusts(worktree) && WorkspaceTrust.TrustsWorktree(worktree, repository))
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
