using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.App.Vcs;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App;

/// <summary>The window's Git: the toolbar's branch widget and its menu, the Commit tool window, the change bars in
/// every editor, the Explorer's colours, and the change actions (next and previous change, Rollback Lines).</summary>
public partial class MainWindow
{
    private ToolWindows.CommitView? commitView;
    private ToolWindows.GitView? gitView;
    private DiffPanes? diffs;

    /// <summary>The Git tool window's log.</summary>
    public ToolWindows.GitLogView GitLog => GitWindow.Log;

    /// <summary>The Git tool window: its Log and the histories Show History opened beside it.</summary>
    public ToolWindows.GitView GitWindow => gitView ?? (ToolWindows.GitView)Dock[ToolWindowIds.Git].Content;

    /// <summary>The open folder's version control, its session's.</summary>
    public VcsController Vcs => session.Vcs;

    /// <summary>The window in front: the last diff or dialog opened over this one and still open (or over that, as the
    /// merge window opens over the Conflicts dialog), else the editor window the person works in, else this.</summary>
    public Window Frontmost
    {
        get
        {
            Window? front = OwnedWindows.LastOrDefault(w => w.IsVisible);
            while (front?.OwnedWindows.LastOrDefault(w => w.IsVisible) is { } over)
            {
                front = over;
            }
            return front ?? Editors.InFront?.Window ?? this;
        }
    }

    /// <summary>The Commit tool window, built as it is first shown or asked for.</summary>
    public ToolWindows.CommitView CommitView => commitView ?? (ToolWindows.CommitView)Dock[ToolWindowIds.Commit].Content;

    /// <summary>Asks the person to agree to something Undo takes back (a stash dropped, a fix, a commit leaving files out of
    /// a merge): its title, what happens, and the button that does it, which Enter clicks.</summary>
    public Func<string, string, string, Task<bool>> Confirm
    {
        get => confirm ?? ((title, text, yes) => ConfirmAsync(title, text, yes, null, lasting: false));
        set => confirm = value;
    }

    private Func<string, string, string, Task<bool>>? confirm;

    /// <summary>Asks as <see cref="Confirm"/> does, with what it applies to under the question (Rollback's files), whether
    /// what it agrees to lasts past Undo (<see cref="ConfirmDialog.Lasting"/>), one only the person answers saying why
    /// (<see cref="ConfirmDialog.PersonsAlone"/>). The window in front owns the question (<see cref="Frontmost"/>), so one asked
    /// from a dialog holds that dialog until answered. <paramref name="loses"/>: whether it loses anything for good, where that
    /// is known beside <paramref name="lasting"/> (<see cref="ConfirmDialog.WithNobody"/>).</summary>
    private Task<bool> ConfirmAsync(Words title, Words text, Words yes, Control? detail, bool lasting, Words? personsAlone = null, bool? loses = null) =>
        confirm is { } answer ? answer(title.Shown, text.Shown, yes.Shown)
        : ConfirmDialog.WithNobody(title, loses ?? lasting, personsAlone) is { } agreed ? Task.FromResult(agreed)
        : new ConfirmDialog(title, text, yes, detail: detail) { Lasting = lasting, PersonsAlone = personsAlone }.AskAsync(Frontmost);

    /// <summary>Asks the person for a value a fix sets (an AppHost parameter's), as <see cref="Confirm"/> asks, with a box for
    /// it under the question, its characters masked for a secret; null when they cancel or give none.</summary>
    private async Task<string?> AskValueAsync(Words title, Words text, bool secret)
    {
        TextBox box = new() { Name = "AskedValue", PasswordChar = secret ? '•' : default, RevealPassword = false };
        ConfirmDialog dialog = new(title, text, WindowWords.SetAnswer, detail: box) { Lasting = false };
        return await dialog.ShowDialog<bool>(Frontmost) && box.Text is { Length: > 0 } value ? value : null;
    }

    private void AddVcs()
    {
        // A diff's tab brought back (Reopen Closed Tab, Back) is asked for afresh, else shown again while its file is open.
        Editors.ReopenDiff = shown =>
        {
            if (shown.Again is { } again)
            {
                IdeErrors.Observe(again());
                return true;
            }
            if (shown.File is not null && !Editors.Documents.Contains(shown.File))
            {
                return false;
            }
            ShowDiff(shown);
            return true;
        };
        // Each built as it is first shown or asked for, over the session's Git then.
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Commit, ToolWindowTitles.Commit, IconKeys.Commit, MakeCommit, Docking.ToolAnchor.LeftTop)
        {
            // Outside a repository it offers to create one, as Git does.
            Purpose = ToolWindowPurposes.Commit,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowCommit,
            ActionTitle = ActionTitles.ShowCommit,
            Tools = () => commitView?.Pages,
            Menus = [new MenuPlace("Git", 3, 0)],
        });
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Git, ToolWindowTitles.Git, IconKeys.Branch, MakeGit, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.Git,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowGit,
            Menus = [new MenuPlace("Git", 3, 1)],
            Tools = () => gitView?.Tabs,
            TabNames = [ToolWindows.ToolWindowWords.GitLogTab],
            Renames = RenamedBranch,
        });
        AddVcsActions();
        AddHistoryActions();
        AddMergeConflicts();
        // Back from another program, the open files take what it changed on disk, and Git is read again.
        Activated += (_, _) =>
        {
            session.Vcs.TakeOpenFilesFromDisk();
            IdeErrors.Observe(session.Vcs.RefreshAsync());
        };
    }

    /// <summary>The Commit window's view, as it is first shown or asked for.</summary>
    private ToolWindows.CommitView MakeCommit()
    {
        ToolWindows.CommitView view = commitView = new ToolWindows.CommitView(session.Vcs) { Held = () => session.HeldBack };
        view.OpenRequested += (_, path) => OpenFile(path);
        view.ActionRequested += (_, action) => Request(action, ToolContext(ToolWindowIds.Commit, view));
        view.DiffRequested += (_, path) => ObserveGit(ShowChosenDiffAsync(path));
        view.ChoiceMoved += (_, path) => FollowCommitChoice(path);
        view.RollbackRequested += (_, changes) => IdeErrors.Observe(RollbackAsync(changes));
        view.Refused += (_, why) => Refuse(why);
        view.DeleteRequested += (_, paths) => IdeErrors.Observe(DeleteAsync(paths));
        view.IgnoreRequested += (_, paths) => IdeErrors.Observe(IgnoreAsync(paths));
        view.ResolveRequested += (_, _) => ShowConflicts(view.Vcs);
        view.MergeRequested += (_, path) => IdeErrors.Observe(MergeAsync(path));
        view.ReopenRequested += (_, path) => IdeErrors.Observe(ReopenConflictAsync(path));
        view.StageRequested += (_, asked) => IdeErrors.Observe(StageFilesAsync(asked.Changes, asked.Stage));
        view.RepositoryChosen += (_, _) => ShowGitStatus();
        view.UpdateRequested += (_, repository) => ObserveGit(UpdateProjectAsync(repository));
        view.PushRequested += (_, repository) => ObserveGit(ShowPushAsync(null, elsewhere: false, repository));
        view.Committed += (_, made) => session.CommitMessages.Committed(made.Top, made.Message);
        view.ShowRepositories(session.Repositories);
        view.StashDiffRequested += (_, asked) => ObserveGit(ShowStashDiffAsync(asked.Stash, asked.File, view.Vcs));
        view.DropStash = stash => AskDropStashAsync(stash, view.Vcs);
        view.Confirm = (title, text, yes) => Confirm(title.Shown, text.Shown, yes.Shown);
        return view;
    }

    /// <summary>The Git window's view, as it is first shown or asked for (Show History, a branch's menu, a blamed line's
    /// commit), its branches panel given the folder's favourites.</summary>
    private ToolWindows.GitView MakeGit()
    {
        ToolWindows.GitView view = gitView = new ToolWindows.GitView(session.Vcs);
        view.DiffRequested += (_, chosen) => ObserveGit(ShowCommitDiffAsync(chosen.Commit, chosen.File));
        view.CompareRequested += (_, chosen) => ObserveGit(CompareWithAsync(chosen.Local, chosen.Commit.Hash, chosen.Commit.Short, chosen.File.Path));
        view.WorkingTreeDiffRequested += (_, chosen) => ObserveGit(CompareWithWorkingTreeAsync(chosen.Compared, chosen.File));
        view.GetFromRequested += (_, chosen) =>
            ObserveGit(GetFromAsync(chosen.Compared.Revision, chosen.Compared.Name, [(chosen.File.Path, chosen.File.From ?? chosen.File.Path, null)]));
        view.GetFromCommitRequested += (_, chosen) => ObserveGit(GetFromAsync(chosen.Commit.Hash, chosen.Commit.Short, [(chosen.File.Path, chosen.File.Path, null)]));
        view.OpenRequested += (_, path) => OpenFile(path);
        view.ActionRequested += (_, action) => Request(action);
        view.NewBranchRequested += (_, commit) =>
        {
            NamePopup popup = new(VcsWords.NewBranchFrom(commit.Short), string.Empty,
                async name => (await SwitchWithChangesAsync(name.Trim(), commit.Hash, () => session.Vcs.NewBranchAtAsync(name, commit.Hash)))?.Problem);
            popups.Show(popup, _ => { });
        };
        view.CheckoutRequested += (_, commit) => ObserveGit(CheckoutRevisionAsync(commit));
        view.NewTagRequested += (_, commit) => ObserveGit(ShowNewTagAsync(commit.Hash));
        view.ResetRequested += (_, reset) => IdeErrors.Observe(ResetToAsync(reset));
        view.InteractiveRebaseRequested += (_, commit) => ObserveGit(InteractiveRebaseAsync(commit));
        view.CherryPickRequested += (_, commit) => IdeErrors.Observe(CherryPickAsync(commit));
        view.RevertRequested += (_, commit) => IdeErrors.Observe(RevertCommitAsync(commit));
        view.LogActionItem = (log, id) => RowMenuItem(id, () => ToolContext(ToolWindowIds.Git, log));
        FollowBranches(view.Log.Branches!);
        return view;
    }

    /// <summary>A session's Git in the window: its Commit and Git windows, what it says in the status bar, the branch
    /// widget and the Explorer's colours, and its Conflicts dialog, while it is the window's. One left takes its dialog.</summary>
    private void BindVcs(ProjectSession next)
    {
        conflictsDialog?.Close();
        VcsController vcs = next.Vcs;
        commitView?.Bind(vcs);
        gitView?.Bind(vcs);
        vcs.SaveFirst = Editors.SaveAllLandedAsync;
        vcs.MoveToTrash = TrashForGitAsync;
        vcs.KeptChanged += (_, _) => WhileBound(next, () => session.State?.Commit.Set(session.State.Commit.Value with { SignOff = vcs.SignOff, GroupsByDirectory = vcs.GroupsByDirectory, Returning = [.. vcs.Returning] }));
        vcs.ChooseRemote = ChooseRemoteAsync;
        vcs.AskGit = AskGitAsync;
        vcs.Message += (_, message) => WhileBound(next, () => status.Text = message);
        vcs.Changed += (_, _) => WhileBound(next, () =>
        {
            OnVcsChanged();
            next.FileChecks.WorkingTreeChanged();
        });
        vcs.ConflictsFound += (_, _) => WhileBound(next, () => ShowConflicts());
        vcs.RemovalsChanged += (_, _) => WhileBound(next, () =>
        {
            gitView?.Log.Branches?.FollowRemovals();
            (Popup as WorktreesPopup)?.Follow(vcs.RemovalOf);
        });
        // A worktree made or removed: a recent one in it is kept with its repository, or forgotten.
        vcs.HistoryChanged += (_, _) => WhileBound(next, () => IdeErrors.Observe(LookAtRecentAsync()));
        next.RepositoriesChanged += (_, _) => WhileBound(next, () => FollowOthers(next));
        OnVcsChanged();
    }

    private void OnVcsChanged()
    {
        VcsController vcs = session.Vcs;
        BranchName[ShownWords.TextProperty] = vcs.Repository is null ? VcsWords.VersionControl : BranchWords;
        BranchButton[ShownWords.TipProperty] = vcs.Repository is null ? vcs.Refused ?? VcsWords.VersionControl : VcsWords.ToolbarBranchTip(BranchWords);
        BranchButton[ShownWords.NameProperty] = vcs.Repository is null ? VcsWords.VersionControl : VcsWords.ToolbarBranchTip(BranchWords);
        // Every repository's files take their colours, each file's from the innermost holding it.
        Dictionary<string, ChangeKind> changed = new(PathNames.Comparer);
        foreach (VcsController each in (VcsController[])[vcs, .. session.Others])
        {
            foreach (FileChange change in each.Changes.Where(c => c.Kind is not ChangeKind.Deleted))
            {
                changed[change.Path] = change.Kind;
            }
        }
        Explorer.Tree.SetChanges(changed);
        Explorer.ShowSubmodules(vcs.Submodules);
        ShowGitStatus();
        FollowConflicts();
        commitView?.ShowRepositories(session.Repositories);
    }

    /// <summary>What a working tree's branch is called where the window shows it (the toolbar's Git widget, the status bar):
    /// with the folder's repository's name before it where the folder holds others.</summary>
    private Words BranchWords => session.Others.Count > 0 && session.Vcs.Repository is { } own
        ? VcsWords.RepositoryBranch(VcsController.NameOf(own), session.Vcs.BranchNamed)
        : session.Vcs.BranchNamed;

    /// <summary>The folder's other repositories as the window follows them: each asks and says as its own does, and its
    /// changes are listed and coloured as its own's are.</summary>
    private void FollowOthers(ProjectSession next)
    {
        foreach (VcsController other in next.Others.Where(o => o.SaveFirst is null))
        {
            other.SaveFirst = Editors.SaveAllLandedAsync;
            other.MoveToTrash = TrashForGitAsync;
            other.ChooseRemote = ChooseRemoteAsync;
            other.AskGit = AskGitAsync;
            other.Message += (_, message) => WhileBound(next, () => status.Text = message);
            other.Changed += (_, _) => WhileBound(next, () => OnVcsChanged());
            other.ConflictsFound += (_, _) => WhileBound(next, () => ShowConflicts(other));
        }
        next.Vcs.LeftOut = [.. next.Others.Select(o => o.Repository?.Root).OfType<string>()];
        IdeErrors.Observe(next.Vcs.RefreshAsync());
        OnVcsChanged();
    }

    /// <summary>The branch popup: new branch, commit, push, then the local branches (the current, favourites and last
    /// committed to, at most <see cref="BranchesListed"/>), each with its own menu and what it tracks, More Branches… for the
    /// rest, and each remote's branches in a menu of its own; letters typed search the locals and the remotes' together.</summary>
    private void OnBranchClicked(object? sender, RoutedEventArgs e) => ShowBranches(Standing(BranchButton, BranchButton));

    /// <summary>The branch popup from the status bar's branch, as from the toolbar's Git widget.</summary>
    private void OnGitBranchClicked(object? sender, RoutedEventArgs e) => ShowBranches(GitBranchButton);

    /// <summary>The branch popup, opened from <paramref name="widget"/>: the toolbar's Git widget or the status bar's branch.</summary>
    private void ShowBranches(Button widget)
    {
        ObserveGit(ShowBranchesAsync(widget));
    }

    private async Task ShowBranchesAsync(Button widget)
    {
        using Working? listing = BeginWork(AppActions.Branches, VcsWords.ReadingBranches);
        if (listing is null)
        {
            return;
        }
        ContextMenu menu = new();
        ActionContext context = actions!.Context();
        MenuItem Action(string id)
        {
            MenuItem item = ToolWindows.ListMenus.Item(actions[id]!.Title, () => Request(id, context));
            // In the menu's column of keys, as every menu's are, not run on after the title.
            actions.ShowKeys(item, id);
            return item;
        }
        if (session.Vcs.Repository is null)
        {
            if (session.Vcs.Refused is { } refused)
            {
                // Git's reason names what lets it in, or installs it; a new repository in the folder would not.
                status.Text = session.Vcs.GitMissing ? Refusals.OrInShell(refused) : refused;
                menu.Items.Add(ToolWindows.ListMenus.Notice(session.Vcs.GitMissing ? VcsWords.GitNotInstalled : VcsWords.GitRefusesRepository));
            }
            else if (Folder is not null)
            {
                menu.Items.Add(Action(AppActions.CreateRepository));
            }
            else
            {
                menu.Items.Add(ToolWindows.ListMenus.Notice(Refusals.NoFolder));
            }
            Open(menu, widget);
            return;
        }
        menu.Items.Add(Action(AppActions.UpdateProject));
        menu.Items.Add(Action(AppActions.Fetch));
        menu.Items.Add(Action(AppActions.NewBranch));
        menu.Items.Add(Action(AppActions.Commit));
        menu.Items.Add(Action(AppActions.Push));
        menu.Items.Add(Action(AppActions.Stash));
        menu.Items.Add(Action(AppActions.Unstash));
        Control[] acts = [.. menu.Items.OfType<Control>()];
        (IReadOnlyList<BranchInfo> all, IReadOnlyList<string> remotes) = await session.Vcs.RecentBranchesAsync();
        IReadOnlyList<WorktreeInfo> worktrees = all.Any(b => b.CheckedOutElsewhere is not null) ? await session.Vcs.WorktreesAsync() : [];
        BranchMenus branches = new(this, all, remotes, BranchFavorites, worktrees);
        MenuSearch.Attach(menu, typed => typed.Length == 0 ? [.. acts, .. branches.Whole()] : branches.Found(typed));
        Open(menu, widget);
    }

    /// <summary>The branch popup's branches, as read as it opened: each opens its own menu (Checkout, Merge into Current and
    /// the rest), so only Checkout checks one out.</summary>
    private sealed class BranchMenus(MainWindow window, IReadOnlyList<BranchInfo> all, IReadOnlyList<string> remotes, ToolWindows.GitBranchesState favorites, IReadOnlyList<WorktreeInfo> worktrees)
    {
        private readonly IReadOnlyList<BranchInfo> ordered = BranchLists.Ordered(all, favorites);
        private readonly List<BranchInfo> local = [.. BranchLists.Ordered(all, favorites).Where(b => b.Kind == RefKind.Local)];

        /// <summary>The branches as the popup lists them before any search: the locals, More Branches… for the rest, and a
        /// menu of each remote's.</summary>
        public List<Control> Whole()
        {
            List<Control> items = [new Separator(), ToolWindows.ListMenus.Heading(VcsWords.LocalHeading), .. local.Take(BranchesListed).Select(b => Item(b, b.Name))];
            if (local.Count > BranchesListed)
            {
                items.Add(ToolWindows.ListMenus.Item(VcsWords.MoreBranches, () => window.ShowAllBranches()));
            }
            string[] named = [.. remotes.Concat(all.Where(b => b.Kind == RefKind.Remote).Select(b => VcsController.RemoteOf(b, remotes))).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.OrdinalIgnoreCase)];
            if (named.Length > 0)
            {
                items.Add(ToolWindows.ListMenus.Heading(VcsWords.RemoteHeading));
                items.AddRange(named.Where(remote => remote.Length > 0).Select(remote => ToolWindows.ListMenus.Sub(remote, () => Remote(remote))));
                // Of no remote, as git svn names one with no prefix.
                items.AddRange(Of(string.Empty).Take(BranchesListed).Select(b => Item(b, b.Name)));
            }
            return items;
        }

        /// <summary>The locals, the remotes' branches and the tags a typed name finds (<see cref="BranchLists.Found"/>), said above them,
        /// each at most <see cref="BranchesListed"/>, with More Branches… searching the rest in the Git window.</summary>
        public List<Control> Found(string typed)
        {
            IReadOnlyList<BranchInfo> matched = BranchLists.Found(ordered, typed, b => b.Name);
            List<Control> items = [ToolWindows.ListMenus.Notice(DropDownSearch.Said(typed, matched.Count))];
            bool more = false;
            foreach ((Words heading, RefKind kind) in (ReadOnlySpan<(Words, RefKind)>)[(VcsWords.LocalHeading, RefKind.Local), (VcsWords.RemoteHeading, RefKind.Remote), (ToolWindows.ToolWindowWords.TagsGroup, RefKind.Tag)])
            {
                List<BranchInfo> found = [.. matched.Where(b => b.Kind == kind)];
                more |= found.Count > BranchesListed;
                if (found.Count > 0)
                {
                    items.Add(ToolWindows.ListMenus.Heading(heading));
                    items.AddRange(found.Take(BranchesListed).Select(b => Item(b, b.Name)));
                }
            }
            if (more)
            {
                items.Add(ToolWindows.ListMenus.Item(VcsWords.MoreBranches, () => window.ShowAllBranches(typed)));
            }
            return items;
        }

        private IEnumerable<BranchInfo> Of(string remote) => ordered.Where(b => b.Kind == RefKind.Remote && VcsController.RemoteOf(b, remotes) == remote);

        /// <summary>A remote's menu: its branches, favourites first, then those committed to last, with More Branches… for
        /// the rest; where none is fetched, words saying Fetch reads them.</summary>
        private List<Control> Remote(string remote)
        {
            List<BranchInfo> its = [.. Of(remote)];
            List<Control> items = [.. its.Take(BranchesListed).Select(b => Item(b, b.Name[(remote.Length + 1)..]))];
            if (its.Count > BranchesListed)
            {
                items.Add(ToolWindows.ListMenus.Item(VcsWords.MoreBranches, () => window.ShowAllBranches(remote + "/")));
            }
            return items.Count > 0 ? items : [ToolWindows.ListMenus.Notice(Refusals.NothingFetched(remote))];
        }

        /// <summary>A branch, shown as <paramref name="shown"/>, opening its own menu, a favourite starred; a local one saying what it
        /// tracks and the other worktree that has it.</summary>
        private MenuItem Item(BranchInfo branch, string shown)
        {
            MenuItem item = MenuChoice.Holding(shown, branch.IsCurrent, () => window.GitBranches.Menu(branch, all), branch is { UpstreamGone: true, Upstream: { } tracked }
                ? ToolWindows.ToolWindowWords.UpstreamGoneBeside(tracked) : BranchLists.Beside(branch, worktrees));
            if (!branch.IsCurrent && favorites.Holds(branch))
            {
                item.Icon = new RowIcon { DataKey = IconKeys.StarFilled, ForegroundKey = TokenKeys.Vcs_Favorite };
            }
            return item;
        }
    }

    /// <summary>The favourites marked and unmarked, as the branches panel has them once there is one.</summary>
    internal ToolWindows.GitBranchesState BranchFavorites => gitView?.Log.Branches?.Favorites ?? branchFavorites;

    /// <summary>How many local branches the branch popup lists at most, whatever the repository holds, and how many of a
    /// remote's or of a search's.</summary>
    private const int BranchesListed = 10;

    /// <summary>More Branches… of the branch popup: the Git window's branches panel, its search box given the keys, holding
    /// what the popup searched for (<paramref name="search"/>) chosen, so what is typed searches afresh.</summary>
    private void ShowAllBranches(string search = "")
    {
        ShowToolWindow(ToolWindowIds.Git);
        GitWindow.ShowLog();
        GitBranches.SearchText = search;
        GitBranches.FocusSearch();
    }

    /// <summary>Stash Changes: what is open saved first, then every change put away under the message given, the new
    /// files with them unless the person unticks them; in the folder's own repository, or <paramref name="of"/> another it holds.</summary>
    public NamePopup? ShowStash(VcsController? of = null)
    {
        VcsController vcs = of ?? session.Vcs;
        if ((vcs.Repository is null ? vcs.NoRepository : vcs.WhyNotStash) is { } refused)
        {
            status.Text = refused;
            return null;
        }
        NamePopup? popup = null;
        popup = new(VcsWords.StashChangesTitle, string.Empty, async message => (await vcs.StashAsync(message, popup!.Option?.IsChecked != false)).Problem,
            option: (IncludeNewFiles, true));
        popups.Show(popup, _ => { });
        return popup;
    }

    /// <summary>Stash Changes' box for whether new files, which git does not track yet, are put away too.</summary>
    public static Words IncludeNewFiles => VcsWords.IncludeNewFiles;

    /// <summary>Which of several remotes to take (a branch that tracks none pushed to, a tag pushed or deleted on), asked in
    /// <paramref name="asking"/>'s words: chosen from a list of them, null once the popup closes with none chosen (Escape, a
    /// click outside it).</summary>
    private Task<string?> ChooseRemoteAsync(Words asking, IReadOnlyList<string> remotes)
    {
        TaskCompletionSource<string?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string? chosen = null;
        ChoicePopup popup = new(asking, VcsWords.SearchRemotes, [.. remotes.Select(r => new Choice(r, string.Empty, r))], VcsWords.NoRemoteMatches);
        // Heard before the popup closes for it, which ends the question.
        popup.Done += (_, choice) => chosen = choice?.Value as string;
        popup.DetachedFromVisualTree += (_, _) => answer.TrySetResult(chosen);
        popups.Show(popup, _ => { });
        return answer.Task;
    }

    /// <summary>The question git asked last while it reached a remote, while the window asks it; null once answered.</summary>
    public GitQuestionDialog? GitQuestion { get; private set; }

    /// <summary>What git asks while it reaches a remote (a login, a key's passphrase), put to the person: at once for their
    /// own action, Stop taking the question away; for an agent's call only where someone is at the window, as the agent's
    /// own questions are put, never an agent's input reaching it. An agent's own IDE, or a window nobody is at, gives no
    /// answer and says why.</summary>
    private async Task<GitAnswer> AskGitAsync(GitQuestion question, Mcp.AgentCall? call, CancellationToken stop)
    {
        UiThread.Check();
        if (call is not null && (AgentsOwn || AgentsUnattended))
        {
            IdeErrors.Write($"Git: {call.Agent.English}'s {call.Tool} needed {question.Asks.English}, with nobody at the window to give it");
            return GitAnswer.No(VcsWords.NobodyToGive(question.Asks, AgentsOwn ? "ide" : "window", question.Signs ? "signs" : "reaches"));
        }
        GitQuestionDialog dialog = new(question, call?.Agent);
        GitQuestion = dialog;
        IdeErrors.Write($"Git: asks the person for {question.Asks.English}{(call is null ? string.Empty : $" for {call.Agent.English}'s {call.Tool}")}");
        try
        {
            GitAnswer? answer;
            Words? unanswered = null;
            if (call is null)
            {
                using CancellationTokenRegistration closing = stop.Register(() => UiThread.Post(() =>
                {
                    if (dialog.IsVisible)
                    {
                        dialog.Close();
                    }
                }));
                await dialog.ShowDialog(Frontmost);
                answer = dialog.Answer;
            }
            else
            {
                call.Waits($"Waiting for the person at {Mcp.AgentConnection.Where(this).English} to give {question.Asks.English} (at most {Mcp.AgentConnection.Limit(this)})");
                Mcp.Admission said = await AskForAgentAsync(dialog, () => dialog.Answered switch
                {
                    true => Mcp.Admission.Allowed,
                    false => Mcp.Admission.NotAllowed,
                    null => null,
                }, VcsWords.WaitsForYou(call.Agent, dialog.Title ?? string.Empty), stop);
                call.Waited(said.ToString());
                // A No to a yes-or-no question is git's answer too.
                answer = said is Mcp.Admission.Allowed or Mcp.Admission.NotAllowed ? dialog.Answer : null;
                unanswered = said switch
                {
                    Mcp.Admission.Allowed => null,
                    Mcp.Admission.NotAllowed => VcsWords.PersonGaveNot(Mcp.AgentConnection.Where(this), question.Asks),
                    Mcp.Admission.FolderChanged => VcsWords.NotGivenFolderLeft(question.Asks),
                    _ => VcsWords.NobodyGave(Mcp.AgentConnection.Where(this), question.Asks, Durations.Words(AgentAnswerLimit)),
                };
            }
            if (answer is { Text: not null })
            {
                IdeErrors.Write($"Git: {question.Asks.English} given");
                return answer;
            }
            Words why = unanswered ?? (stop.IsCancellationRequested ? VcsWords.NotGivenStopped(question.Asks) : VcsWords.AskCancelled(question.Asks));
            IdeErrors.Write($"Git: {why.English}");
            return GitAnswer.No(why);
        }
        finally
        {
            if (GitQuestion == dialog)
            {
                GitQuestion = null;
            }
        }
    }

    /// <summary>Unstash Changes: the stashes to pop, apply or drop (once the person agrees), or to look at beside the
    /// working tree.</summary>
    public async Task<UnstashPopup?> ShowUnstashAsync()
    {
        if (session.Vcs.Repository is null)
        {
            status.Text = session.Vcs.NoRepository;
            return null;
        }
        using Working? reading = BeginWork(AppActions.Unstash, VcsWords.ReadingStashes);
        if (reading is null)
        {
            return null;
        }
        UnstashPopup popup = new(await session.Vcs.StashesAsync(), async (stash, pop) => (await session.Vcs.UnstashAsync(stash, pop)).Succeeded,
            stash => AskDropStashAsync(stash, session.Vcs), stash => ShowWorkingTreeDiff(WorkingTreeComparison.Of(stash)));
        popup.Done += (_, _) =>
        {
            // Escape may have closed it while a pop ran, and another popup taken its place since.
            if (popups.Open == popup)
            {
                popups.Close();
            }
        };
        popups.Show(popup);
        return popup;
    }

    /// <summary>VCS Operations: the Git menu's actions that can run where it was asked, in the menu's order with their keys, in
    /// a popup narrowed as words are typed; the one chosen runs there.</summary>
    public ChoicePopup ShowVcsOperations(ActionContext context) =>
        ShowQuickList(context, AppActions.VcsOperations, "Git", VcsWords.SearchGitActions, Refusals.NoVcsOperations);

    /// <summary>Create New Branch: from the head, checked out at once.</summary>
    public void ShowNewBranch()
    {
        NamePopup popup = new(VcsWords.CreateNewBranch, string.Empty, async name => (await session.Vcs.NewBranchAsync(name)).Problem);
        popups.Show(popup, _ => { });
    }

    /// <summary>Show Diff: the last commit's text beside the file's, where Settings opens diffs (<see cref="ReadDiffAsync"/>).
    /// The right side is the file's own text, open in a tab or not (<see cref="WorkingFile"/>), so an edit or a change put
    /// back there is the file's, in the file's colours as they change; a change of the file's encoding, byte order mark or
    /// mode is said over them. A binary file has no lines to compare: its diff's place says how it differs.</summary>
    public Task<IDiffHost?> ShowDiffAsync(string path) => HeadDiffAsync(path, follows: false);

    /// <summary>Show Diff from the Commit window: the file's diff in the tab that follows the Commit window's choice, made
    /// where none does (<see cref="DiffTab.Follows"/>), unless a tab the person kept shows that diff already.</summary>
    public Task<IDiffHost?> ShowChosenDiffAsync(string path) => HeadDiffAsync(path, follows: true);

    /// <summary>The last commit's text beside the file's, as Show Diff shows it, in <paramref name="following"/> where it is
    /// given; null, said in the status bar, where the folder is in no working tree.</summary>
    private async Task<IDiffHost?> HeadDiffAsync(string path, bool follows, DiffTab? following = null)
    {
        VcsController vcs = session.VcsFor(path);
        if (vcs.Repository is null)
        {
            status.Text = vcs.NoRepository;
            return null;
        }
        string name = Path.GetFileName(path);
        FileChange? change = vcs.Changes.FirstOrDefault(c => PathNames.Same(c.Path, path));
        if (change?.Moved is { } moved)
        {
            DiffContent submodule = SubmoduleDiff(path, moved, "HEAD", VcsWords.HeadAndYours(name), (Words.Verbatim("HEAD"), VcsWords.YourVersionReadOnly));
            following?.Take(submodule);
            return following ?? ShowDiff(submodule, follows);
        }
        ModeChange? mode = change?.Mode;
        DiffContent waiting = DiffContent.Waiting(VcsWords.VersionAndYours(name, Words.Verbatim("HEAD")), DiffKey("HEAD", path, path), path, AskedAgain(path));
        return await ReadDiffAsync(waiting, follows, async show =>
        {
            if (change is null && !await session.IsFollowedAsync(path))
            {
                // One of another repository than those followed here has no last commit of theirs to stand beside.
                show(waiting.Saying(VcsWords.NotInRepository(name)));
                return;
            }
            await vcs.KnownHeadAsync(path);
            if (await vcs.BinaryChangeAsync(path) is { } binary)
            {
                show(waiting.Saying(mode is null ? binary.Said(name) : Clauses.Then(binary.Said(name), mode.Said)));
                return;
            }
            (OpenDocument? open, IDisposable? lent) = WorkingFile(path);
            using IDisposable? lending = lent;
            Task<Words?> encoding = vcs.EncodingChangeAsync(path);
            TextDocument mine = open?.Text ?? new TextDocument(EditorArea.ReadText(path) ?? string.Empty);
            MergeSide? noFile = open is null && !File.Exists(path) ? MergeSide.Right : null;
            // An open file's differences are its change bars' own when they are of its text now.
            if (open is null || await vcs.DiffAsync(open) is not { } diff)
            {
                string? head = await vcs.HeadTextAsync(path);
                noFile = head is null ? MergeSide.Left : noFile;
                diff = await ComparedAsync(head ?? string.Empty, mine.Snapshot);
            }
            Words[] besides = [.. new[] { await encoding, mode?.Said }.OfType<Words>()];
            show(LocalDiff(path, open, mine, diff, "HEAD", note: besides.Length == 0 ? null : besides.Aggregate((first, then) => Clauses.Then(first, then)),
                again: AskedAgain(path), noFile: noFile, leftPlace: noFile == MergeSide.Left ? null : VersionPlace("HEAD", path),
                breaksAlike: () => vcs.BreaksStoredAlikeAsync(path)));
        }, following);
    }

    /// <summary>Show Diff of a file asked again, in a closure of its own, so a tab kept to open again holds the path alone.</summary>
    private Func<Task<IDiffHost?>> AskedAgain(string path) => () => ShowDiffAsync(path);

    /// <summary>What makes two diffs the same: the version compared with, and each side's file.</summary>
    private static string DiffKey(string version, string left, string right) => $"{version}\n{left}\n{right}";

    /// <summary>A diff whose versions are read first, its place answering at once: a tab or window opens on
    /// <paramref name="waiting"/>, a tab showing it already comes to the front as it is, one showing another file's gives way
    /// after a <see cref="DiffNotice.Moment"/>. What <paramref name="read"/> shows, or why it failed, lands there while its
    /// place waits for it; asked for again meanwhile, it is the same read. Over a dialog, it has a window. Null for nowhere.</summary>
    /// <param name="following">The tab to show it in, left where it is; none to bring it to the front.</param>
    private async Task<IDiffHost?> ReadDiffAsync(DiffContent waiting, bool follows, Func<Action<DiffContent>, Task> read, DiffTab? following = null, Window? over = null)
    {
        UiThread.Check();
        if ((following is null ? DiffHosts : [following]).FirstOrDefault(h => h.Coming?.Waiting.Key == waiting.Key) is { Coming: { } asked } waits)
        {
            if (following is null)
            {
                BringForward(waits);
            }
            return await asked.Landed;
        }
        IDiffHost? host = following ?? (over is null ? DiffTabFor(waiting.Key, follows) : null);
        if (host is null)
        {
            host = OpenDiff(waiting, follows, over);
        }
        else if (following is null)
        {
            if (host.View is null)
            {
                host.Take(waiting);
            }
            BringForward(host);
        }
        ComingDiff coming = new(waiting);
        host.Coming = coming;
        IDiffHost? Place() => DiffHosts.FirstOrDefault(h => h.Coming == coming);
        Debounce late = new(DiffNotice.Moment, () =>
        {
            if (Place() is { } place && place.Shown.Key != waiting.Key)
            {
                place.Take(waiting);
            }
            return Task.CompletedTask;
        }, unheld: "the read it waits for is held itself");
        late.Restart();
        IDiffHost? landed = null;
        void Show(DiffContent shown)
        {
            if (Place() is { } place)
            {
                place.Take(shown);
                landed = place;
            }
        }
        try
        {
            await read(Show);
        }
        catch (GitUnreadException unread)
        {
            Show(waiting.Saying(VcsWords.DiffNotRead(unread.Why)));
        }
        catch (Exception failed) when (failed is not OperationCanceledException)
        {
            IdeErrors.Report(failed);
            Show(waiting.Saying(VcsWords.DiffNotRead(RefusedException.Of(failed))));
        }
        finally
        {
            late.Stop();
            if (Place() is { } left)
            {
                left.Coming = null;
            }
            coming.Land(landed);
        }
        return landed;
    }

    /// <summary>Every diff open, in a tab of the editors or in a window of its own.</summary>
    private IEnumerable<IDiffHost> DiffHosts => [.. Editors.Diffs.Select(d => d.Diff!), .. OwnedWindows.OfType<DiffWindow>(), .. pushDialog?.OwnedWindows.OfType<DiffWindow>() ?? []];

    private void BringForward(IDiffHost host)
    {
        if (host is DiffTab tab)
        {
            Editors.Activate(tab.Document);
        }
        else if (host is DiffWindow window && !AgentAsks.Beside)
        {
            window.Activate();
        }
    }

    /// <summary>The file a diff's right side shows as it is now, so that what is typed or put back there is the file's own
    /// edit, saved as its tab's would be: its open document, else one borrowed with no tab, held by the hold given until
    /// the diff's host holds it; neither for a file not on disk, or not text, a copy of which is shown read-only.</summary>
    private (OpenDocument? File, IDisposable? Lending) WorkingFile(string path)
    {
        if (Editors.Find(path) is { } open)
        {
            return (open.HoldsText ? open : null, null);
        }
        return File.Exists(path) && Editors.Borrow(path) is { } lent ? (lent.Document, lent.Hold) : (null, null);
    }

    /// <summary>A version's text (the last commit's, a branch's, a revision's), or another file's (Compare With, named by
    /// <paramref name="other"/>), beside the file's where Settings opens diffs (<see cref="LocalDiff"/>).</summary>
    private IDiffHost OpenLocalDiff(string path, OpenDocument? open, TextDocument mine, FileDiff diff, string version, string? other = null, Words? note = null,
        Func<Task<IDiffHost?>>? again = null, MergeSide? noFile = null, string? leftPlace = null) =>
        ShowDiff(LocalDiff(path, open, mine, diff, version, other, note, again, noFile, leftPlace));

    /// <summary>A version's text beside the file's, the right side the open file's own text when it is still open,
    /// <paramref name="note"/> said after the differences, <paramref name="again"/> how it is asked for afresh,
    /// <paramref name="noFile"/> the side whose version has no such file, <paramref name="leftPlace"/> where the left
    /// side's lines are (<see cref="DiffView.Places"/>), <paramref name="breaksAlike"/> whether git keeps a separator's change.</summary>
    private DiffContent LocalDiff(string path, OpenDocument? open, TextDocument mine, FileDiff diff, string version, string? other = null, Words? note = null,
        Func<Task<IDiffHost?>>? again = null, MergeSide? noFile = null, string? leftPlace = null, Func<Task<bool>>? breaksAlike = null)
    {
        // Closed while the differences were read, the file's text is one nothing would save: it is shown, not edited.
        if (open is not null && !Editors.Documents.Contains(open))
        {
            open = null;
        }
        Words mineTitle = other is null ? VcsWords.YourVersion : Words.Verbatim(InFolder(path));
        Words title = other is null ? VcsWords.VersionAndYours(Path.GetFileName(path), version) : VcsWords.FilesCompared(Path.GetFileName(other), Path.GetFileName(path));
        (Words Left, Words Right) titles = (Words.Verbatim(version), open is not null ? mineTitle : VcsWords.ReadOnlySide(mineTitle));
        return new DiffContent(title, DiffKey(version, other ?? path, path), path, open, () =>
        {
            DiffView view = Diffs.ForFile(other is null ? Path.GetFileName(path) : title, diff, mine, open, titles, other ?? path, path,
                (leftPlace, noFile == MergeSide.Right ? null : FilePlace(path)), noFile, breaksAlike);
            view.Note = note;
            if (open is null)
            {
                view.PutsBackOnDisk = (compared, edit, what) => PutBackOnDiskAsync(path, version, compared, edit, what);
                FollowDisk(path, view);
            }
            if (version == "HEAD" && other is null && note is null)
            {
                CommitView.ConfigureDiff(path, view);
            }
            if (version == "HEAD" && other is null)
            {
                StageIn(path, view);
                FollowHead(path, view);
            }
            return view;
        })
        { Again = again };
    }

    /// <summary>A submodule's move as its diff shows it, read-only: the commit recorded beside the one it moved to, each as
    /// git writes a submodule's line, the commits it moved past below the latter as git's submodule log lists them.</summary>
    private DiffContent SubmoduleDiff(string path, SubmoduleMove moved, string version, Words title, (Words Left, Words Right) titles)
    {
        string before = moved.From is { } from ? $"Subproject commit {from}\n" : string.Empty;
        string after = moved.To is { } to ? $"Subproject commit {to}\n" + string.Concat(moved.Commits.Select(c => $"  {(c.Back ? '<' : '>')} {c.Subject}\n")) : string.Empty;
        TextDocument mine = new(after);
        FileDiff diff = FileDiff.Compare(before, mine.Snapshot);
        string name = Path.GetFileName(path);
        MergeSide? noFile = moved.From is null ? MergeSide.Left : moved.To is null ? MergeSide.Right : null;
        return new DiffContent(title, DiffKey(version, path, path), path, null, () =>
        {
            DiffView view = Diffs.ForFile(name, diff, mine, null, titles, path, path, (null, null), noFile);
            view.CountsLines = false;
            return view;
        });
    }

    /// <summary>A text's differences from another, worked out off the window's thread in a closure of their own, so a way of
    /// asking for the diff again made beside the call (<see cref="DiffContent.Again"/>) holds neither text.</summary>
    private static Task<FileDiff> ComparedAsync(string before, TextSnapshot after) => BackgroundWork.Run(() => FileDiff.Compare(before, after));

    /// <summary>How the window's diffs and merges are made: Highlighting Differences as Settings has it, kept when a diff
    /// changes it, each pane taking the editor's settings as the window's editors do, Soft-Wrap as Settings starts one, and
    /// a diff's sides their menu.</summary>
    private DiffPanes Diffs => diffs ??= new(() => settings.DiffHighlighting, way => ApplySettings(settings with { DiffHighlighting = way }),
        pane => TakeEditorSettings(pane, EditorSettingsTaken.Look), () => new PaneLook(settings.DiffSoftWrap, settings.ShowWhitespaces), ShowDiffSideMenu);

    /// <summary>A file on disk as Copy Path with Line names its lines.</summary>
    private string FilePlace(string path) => LinePlaces.OfFile(path, session.Folder);

    /// <summary>A version of a file as Copy Path with Line names its lines, as git writes it in the repository the file lies in; none outside one.</summary>
    private string? VersionPlace(string revision, string path) => session.VcsFor(path).Repository is { } repository ? LinePlaces.OfVersion(revision, repository.Relative(path)) : null;

    /// <summary>What a commit did to a file: its first parent's text beside its own, both read-only; in a window over the dialog that
    /// asks, where one does (<paramref name="over"/>), which holds the window's tabs back.</summary>
    public async Task<IDiffHost?> ShowCommitDiffAsync(CommitInfo commit, FileChange file, Window? over = null)
    {
        if (session.Vcs.Repository is null)
        {
            return null;
        }
        string? parent = commit.Parents.Count > 0 ? commit.Parents[0] : null;
        if (file.Moved is { } moved)
        {
            return ShowDiff(SubmoduleDiff(file.Path, moved, commit.Hash, VcsWords.CommitDiffTitle(file.Name, commit.Short, commit.Subject),
                (parent is null ? VcsWords.BeforeFirstCommit : GitHashes.Short(parent), commit.Short)), over: over);
        }
        VcsController vcs = session.Vcs;
        string from = file.From ?? file.Path;
        Words title = VcsWords.CommitDiffTitle(file.Name, commit.Short, commit.Subject);
        DiffContent waiting = DiffContent.Waiting(title, DiffKey(commit.Hash, from, file.Path), file.Path, () => ShowCommitDiffAsync(commit, file, over));
        return await ReadDiffAsync(waiting, follows: false, async show =>
        {
            Task<FileVersion?> was = parent is null || file.Kind is ChangeKind.Added ? Task.FromResult<FileVersion?>(null) : vcs.VersionAsync(parent, from, file.Path);
            Task<FileVersion?> made = file.Kind is ChangeKind.Deleted ? Task.FromResult<FileVersion?>(null) : vcs.VersionAsync(commit.Hash, file.Path, file.Path);
            (FileVersion? before, FileVersion? after) = (await was, await made);
            if (before is { IsBinary: true } || after is { IsBinary: true })
            {
                show(waiting.Saying(VcsWords.BinaryInVersion(file.Name, commit.Short)));
                return;
            }
            Words leftTitle = parent is null ? VcsWords.BeforeFirstCommit : GitHashes.Short(parent);
            MergeSide? noFile = parent is null || file.Kind is ChangeKind.Added ? MergeSide.Left : file.Kind is ChangeKind.Deleted ? MergeSide.Right : null;
            TextDocument mine = new(after?.Text ?? string.Empty);
            FileDiff diff = await ComparedAsync(before?.Text ?? string.Empty, mine.Snapshot);
            show(new DiffContent(title, waiting.Key, file.Path, null,
                () => Diffs.ForFile(file.Name, diff, mine, null, (leftTitle, commit.Short), from, file.Path,
                    (noFile == MergeSide.Left ? null : VersionPlace(GitHashes.Short(parent)!, from), noFile == MergeSide.Right ? null : VersionPlace(commit.Short, file.Path)),
                    noFile)));
        }, over: over);
    }

    /// <summary>Shows a diff where Settings opens them (Open diffs in): in a window of its own over this one, or in a tab of
    /// the active group, the tab open for the same versions taking it afresh (<see cref="DiffTabFor"/>).</summary>
    private IDiffHost ShowDiff(DiffContent shown, bool follows = false, Window? over = null)
    {
        if (over is not null || DiffTabFor(shown.Key, follows) is not { } open)
        {
            return OpenDiff(shown, follows, over);
        }
        open.Take(shown);
        Editors.Activate(open.Document);
        return open;
    }

    /// <summary>The tab a diff goes in: one open for the same versions, one the person kept before one that follows; for one
    /// the Commit window <paramref name="follows"/> with, the following tab where no tab shows it. Null where there is none,
    /// or Settings opens diffs in windows.</summary>
    private DiffTab? DiffTabFor(string key, bool follows) => settings.OpenDiffsIn != DiffPlace.Tab ? null
        : Editors.Diffs.Select(d => d.Diff!).Where(d => d.Shown.Key == key).OrderBy(d => d.Follows).FirstOrDefault() ?? (follows ? FollowingDiff : null);

    /// <summary>A diff in a tab or a window made for it, as Settings opens them; <paramref name="over"/> a dialog, in a window.</summary>
    private IDiffHost OpenDiff(DiffContent shown, bool follows, Window? over = null)
    {
        if (over is null && settings.OpenDiffsIn == DiffPlace.Tab)
        {
            DiffTab tab = new(Editors, shown, WireDiff, follows);
            Editors.Activate(tab.Document);
            return tab;
        }
        DiffWindow window = new(Editors, shown, WireDiff);
        if (over is null)
        {
            ShowOwn(window);
        }
        else
        {
            windowKeys.Attach(window);
            window.Show(over);
        }
        return window;
    }

    /// <summary>The diff tab that follows the file chosen in the Commit window, while one does.</summary>
    public DiffTab? FollowingDiff => Editors.Diffs.Select(d => d.Diff!).FirstOrDefault(d => d.Follows);

    /// <summary>The file chosen in the Commit window that the following diff tab is to show next, once the choice rests.</summary>
    private string? diffChosen;

    /// <summary>How long the Commit window's choice rests before the following diff tab takes its file, so keys held down
    /// through the list read the diff of the file they stop at alone.</summary>
    private static readonly TimeSpan ChoiceRests = TimeSpan.FromMilliseconds(80);

    private Debounce? diffFollowing;

    /// <summary>Another file chosen in the Commit window: the diff tab that follows it, while one shows, takes that file's
    /// diff once the choice rests, the keys left in the list.</summary>
    private void FollowCommitChoice(string path)
    {
        if (FollowingDiff is not { IsInFront: true } following || PathNames.Same((following.Coming?.Waiting ?? following.Shown).Path, path))
        {
            diffChosen = null;
            return;
        }
        diffChosen = path;
        (diffFollowing ??= new Debounce(ChoiceRests, FollowChoiceAsync)).Restart();
    }

    private async Task FollowChoiceAsync()
    {
        (string? chosen, diffChosen) = (diffChosen, null);
        // Kept, closed or asked for the file by a double-click meanwhile, there is nothing to follow with.
        if (chosen is { } path && FollowingDiff is { } following && !PathNames.Same((following.Coming?.Waiting ?? following.Shown).Path, path))
        {
            await HeadDiffAsync(path, follows: true, following);
        }
    }

    /// <summary>A diff's view as its host shows it (<see cref="WireDiff(DiffView, OpenDocument, Action, Func{bool}, Canvas)"/>),
    /// worked in while its tab is the active group's or it has a window of its own.</summary>
    private void WireDiff(DiffView view, IDiffHost host)
    {
        WireDiff(view, host.Shown.File, host.GiveWay, host is DiffWindow ? () => true : () => Editors.ActiveGroup.Diff == view, (host as DiffWindow)?.Assist);
        if (host is DiffTab tab)
        {
            // Past a file's last difference the step goes on into the Commit window's next changed file, while the tab follows it.
            view.CrossesFiles = step =>
            {
                if (!tab.Follows || commitView?.StepChoice(step) != true)
                {
                    return false;
                }
                tab.Arriving = step;
                return true;
            };
        }
    }

    /// <summary>The one way a diff is wired, wherever it shows (a tab, a window, Local History's): its Jump to Source opens the
    /// file here (<see cref="JumpToSource"/>), <paramref name="giveWay"/> first, and its side that is <paramref name="file"/>'s
    /// own text shows the card of what the pointer rests on and Go to Declaration's reach, as the file's editor does, while
    /// <paramref name="worked"/> says, a gesture's action there run from the file (<see cref="FromDiff"/>).</summary>
    private void WireDiff(DiffView view, OpenDocument? file, Action giveWay, Func<bool> worked, Canvas? layer)
    {
        view.SourceRequested += (_, _) => JumpToSource(view, giveWay);
        if (view.IsEditable && file is not null && view.Right.Document == file.Text)
        {
            assist.HoverIn(view.Right, file, worked, layer);
            view.Right.ActionRequested += (_, action) =>
            {
                view.Right.Focus();
                Request(action);
            };
        }
    }

    /// <summary>Go to Declaration asked on a diff's side that is the working file, by its keys or gesture, whether or not
    /// the file is open in a tab: the file is shown at the diff's caret (Jump to Source), where it goes from, as from the
    /// file's editor, Back returning to the diff; null where no such side has the keys.</summary>
    private ActionContext? FromDiff(string action, ActionContext context)
    {
        if (action != AppActions.GoToDeclaration || DiffWithKeys(context) is not { IsWorkingFile: true, Source: { } file } diff || !diff.Right.IsKeyboardFocusWithin)
        {
            return null;
        }
        diff.AskForSource();
        return Editors.Active is { } shown && PathNames.Same(shown.Path, file) ? actions!.Context() : null;
    }

    /// <summary>The diffs open go where Settings now opens them: each window's into a tab, or each tab's into a window,
    /// the file each edits held open throughout.</summary>
    private void MoveDiffs(DiffPlace to)
    {
        List<IDiffHost> moving = to == DiffPlace.Tab ? [.. OwnedWindows.OfType<DiffWindow>()] : [.. Editors.Diffs.Select(d => d.Diff!)];
        foreach (IDiffHost host in moving)
        {
            ComingDiff? coming = host.Coming;
            ShowDiff(host.Shown).Coming = coming;
            host.Close();
        }
    }

    /// <summary>A diff's Jump to Source: its file at the line its caret is on, a diff's window closed so the file shows.</summary>
    private void JumpToSource(DiffView diff, Action giveWay)
    {
        if (WhyNotJump(diff) is { } why)
        {
            status.Text = why;
            return;
        }
        TextPosition at = diff.SourcePlace;
        giveWay();
        NavigateTo(diff.Source!, at);
        Activate();
    }

    private static Words? WhyNotJump(DiffView diff) => diff.Source is { } file && File.Exists(file) ? null : VcsWords.NotOnDisk(Path.GetFileName(diff.Source) ?? string.Empty);

    /// <summary>The change bar a gutter click on a line falls on, or null.</summary>
    private static ChangeMark? ChangeAt(OpenDocument document, int line) => ChangeColumn.At(document.ChangeMarks, line);

    /// <summary>A click on a change bar: a popup of what the lines were, with the change's actions.</summary>
    private async Task ShowChangePopupAsync(CodeEditor editor, OpenDocument document, ChangeMark change)
    {
        FileDiff? diff;
        using (BackgroundWork.Scope())
        {
            diff = await session.VcsFor(document.Path).DiffAsync(document);
        }
        if (diff is null || Editors.Active != document)
        {
            return;
        }
        DiffHunk? hunk = diff.Hunks.Cast<DiffHunk?>().FirstOrDefault(h => h!.Value.NewStart == change.Line);
        string? before = hunk is { OldCount: > 0 } found ? diff.Before(found) : null;
        InlineChanges words = InlineChanges.Empty;
        void Then(Action run)
        {
            popups.Close();
            run();
        }
        void Move(int step)
        {
            GoToChange(step);
            if (Editors.Active is { } now && ChangeAt(now, Editors.CodeEditor.CaretPosition.Line) is { } next)
            {
                IdeErrors.Observe(ShowChangePopupAsync(Editors.CodeEditor, now, next));
            }
        }
        // The file's changed words are marked in it while the popup shows them; an edit since moves them.
        void MarkFile(bool on) => editor.SetInlineChanges(on && ReferenceEquals(editor.Document.Snapshot, diff.Text) ? words.Right : []);
        ChangePopup popup = new(
            before,
            settings.ChangePopupWords,
            highlightWordsChanged: on =>
            {
                MarkFile(on);
                ApplySettings(settings with { ChangePopupWords = on });
            },
            previous: () => Then(() => Move(-1)),
            next: () => Then(() => Move(1)),
            rollback: () => Then(() =>
            {
                editor.GoTo(new TextPosition(Math.Min(change.Line, document.Text.Snapshot.LineCount - 1), 0));
                IdeErrors.Observe(RollbackLinesAsync());
            }),
            diff: () => Then(() => ObserveGit(ShowDiffAsync(document.Path))));
        bool open = true;
        popup.DetachedFromVisualTree += (_, _) =>
        {
            open = false;
            MarkFile(false);
        };
        double top = Math.Max(0, editor.SpanOf(change.Line).Top);
        double foot = editor.SpanOf(change.Line + Math.Max(1, change.Count) - 1).Foot;
        popups.Show(popup, popups.PointIn(editor, new Avalonia.Point(4, foot + Gaps.Hair)), clear: foot - top + (2 * Gaps.Hair));
        if (hunk is not { } compared)
        {
            return;
        }
        // The popup opens at once; the words that changed land in it, and in the file, once worked out.
        words = await BackgroundWork.Run(() => diff.InnerChanges(compared, DiffHighlighting.Words));
        if (open)
        {
            popup.ShowWords(words.Left);
            MarkFile(popup.HighlightToggle.IsChecked == true);
        }
    }

    /// <summary>Annotate with Git Blame, or Close Annotations when the file shows them or is about to.</summary>
    public async Task ToggleAnnotationsAsync(OpenDocument document)
    {
        VcsController vcs = session.VcsFor(document.Path);
        if (vcs.IsAnnotated(document))
        {
            vcs.CloseAnnotations(document);
            return;
        }
        if (!await vcs.AnnotateAsync(document))
        {
            status.Text = await session.IsFollowedAsync(document.Path) ? VcsWords.NotTracked(document.Name) : VcsWords.NotInRepository(document.Name);
        }
    }

    /// <summary>A click on a line's annotation: its commit, chosen in the Git window's log.</summary>
    private async Task ShowBlamedCommitAsync(OpenDocument document, int line)
    {
        VcsController vcs = session.VcsFor(document.Path);
        if (vcs.BlameOf(document) is not { } lines || line >= lines.Count || !lines[line].IsCommitted)
        {
            return;
        }
        // The log is the folder's repository's: a line of another's is said alone.
        if (vcs == session.Vcs)
        {
            await ShowInLogAsync(lines[line]);
        }
        SayCommit(lines[line]);
    }

    private void SayCommit(BlameLine commit) =>
        status.Text = Clauses.Then(Words.Verbatim($"{commit.Short} {commit.Summary}"), Clauses.Beside(Words.Verbatim(commit.Author), Moments.Words(commit.Time, MomentParts.Long)));

    /// <summary>The gutter menu of a line: its breakpoints to set, take away or edit (<see cref="BreakpointItems"/>), then
    /// annotations on or off.</summary>
    private void ShowGutterMenu(CodeEditor editor, OpenDocument document, int line)
    {
        ContextMenu menu = new();
        foreach (Control item in BreakpointItems(document, line))
        {
            menu.Items.Add(item);
        }
        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new Separator());
        }
        menu.Items.Add(ToolWindows.ListMenus.Item(session.VcsFor(document.Path).IsAnnotated(document) ? VcsWords.CloseAnnotations : VcsWords.AnnotateWithBlame,
            () => ObserveGit(ToggleAnnotationsAsync(document)), session.VcsFor(document.Path).Repository is null ? Refusals.NoRepository : null));
        Open(menu, editor);
    }

    /// <summary>The version control actions over the folder's working tree, each needing a repository, and those on a
    /// file the file shown.</summary>
    private void AddVcsActions()
    {
        Add(AppActions.Commit, ActionTitles.Commit, context =>
        {
            // Every file is saved before a commit, so the window lists what the editors show.
            Editors.SaveAll();
            ShowToolWindow(ToolWindowIds.Commit);
            IdeErrors.Observe(session.Vcs.RefreshAsync());
            CommitView.FocusMessage();
        }, new("Git", 0, 0));
        // In the Commit window the commit is made and pushed; elsewhere the window is shown to write its message.
        Add(AppActions.CommitAndPush, ActionTitles.CommitAndPush, context =>
        {
            if (context.ToolWindow?.Id == ToolWindowIds.Commit)
            {
                IdeErrors.Observe(CommitView.CommitAsync(push: true));
            }
            else
            {
                Request(AppActions.Commit, context);
            }
        }, new("Git", 0, 1), remote: true);
        // An agent's Push pushes as it stands, the dialog and a remote's choice being the person's to answer.
        Add(AppActions.Push, ActionTitles.Push, context => ObserveGit(AskedByAgent(context) ? session.Vcs.PushAsync(ask: false) : ShowPushAsync(null, elsewhere: false)), new("Git", 0, 2), remote: true);
        Add(AppActions.UpdateProject, ActionTitles.UpdateProject, context => ObserveGit(UpdateProjectAsync(session.Vcs)), new("Git", 0, 4), remote: true);
        Add(AppActions.Fetch, ActionTitles.Fetch, context => IdeErrors.Observe(session.Vcs.FetchAsync()), new("Git", 0, 5), remote: true);
        Add(AppActions.UpdateSubmodules, ActionTitles.UpdateSubmodules, context => IdeErrors.Observe(session.Vcs.UpdateSubmodulesAsync()), new("Git", 0, 6),
            whyNot: () => session.Vcs.WhyNotUpdateSubmodules);
        // From the branch chosen in the branches panel where it has the keys, else from the head.
        Add(AppActions.NewBranch, ActionTitles.NewBranch, context =>
        {
            if ((context.Focused as Visual)?.FindAncestorOfType<ToolWindows.BranchesPanel>(includeSelf: true)?.Selected?.Branch is { } from)
            {
                ShowNewBranchFrom(from);
            }
            else
            {
                ShowNewBranch();
            }
        }, new("Git", 0, 8));
        Add(AppActions.Branches, ActionTitles.Branches, _ => ShowBranches(Standing(BranchButton, BranchButton)), new("Git", 0, 9));
        Add(AppActions.DeleteGoneBranches, ActionTitles.DeleteGoneBranches, _ => ObserveGit(ShowGoneBranchesAsync()), new("Git", 0, 10));
        actions!.Add(new IdeAction(AppActions.VcsOperations, ActionTitles.VcsOperations, ActionGroups.Git, context => ShowVcsOperations(context))
        {
            WhyNot = NeedsFolder,
            Words = ["Git Operations", "Quick List", "Version Control"],
        });
        // At the commit chosen in the Git log where the log has the keys, else at HEAD; the dialog takes any other.
        Add(AppActions.NewTag, ActionTitles.NewTag, context => ObserveGit(ShowNewTagAsync(
            (context.Focused as Visual)?.FindAncestorOfType<ToolWindows.GitLogView>(includeSelf: true)?.Selected?.Hash ?? "HEAD")), new("Git", 0, 11));
        Add(AppActions.NewWorktree, ActionTitles.NewWorktree, _ => ObserveGit(ShowNewWorktreeAsync(null)), new("Git", 0, 12), whyNot: () => session.Vcs.WhyNotNewWorktree);
        actions!.Add(new IdeAction(AppActions.Worktrees, ActionTitles.Worktrees, ActionGroups.Git, _ => ObserveGit(ShowWorktreesAsync()))
        {
            WhyNot = _ => WhyNotOpenWorktree(),
            Menus = [new MenuPlace("Git", 0, 13)],
        });
        AddRemoteActions();
        Add(AppActions.Stash, ActionTitles.Stash, context => ShowStash(GitOf(context)), new("Git", 1, 0), whyNotIn: vcs => vcs.WhyNotStash);
        Add(AppActions.Unstash, ActionTitles.Unstash, context => ObserveGit(ShowUnstashAsync()), new("Git", 1, 1));
        actions!.Add(new IdeAction(AppActions.Annotate, ActionTitles.Annotate, ActionGroups.Git, context => ObserveGit(ToggleAnnotationsAsync(context.File!)))
        {
            WhyNot = context => WhyNoRepository(context, context.File?.Path) ?? Refusals.NeedsFile(context),
            Menus = [new MenuPlace("Git", 2, 1)],
            IsChecked = context => context.File is { } file && session.VcsFor(file.Path).IsAnnotated(file),
        });
        // In a diff, the change at the caret of the side with the keys, as its band's arrow puts it back.
        actions!.Add(new IdeAction(AppActions.RollbackLines, ActionTitles.RollbackLines, ActionGroups.Git, context => IdeErrors.Observe(DiffWithKeys(context) is { } diff
            ? RollingBackAsync(diff.RollBackAtCaretAsync)
            : RollbackLinesAsync()))
        {
            WhyNot = context => DiffWithKeys(context) is { } diff ? diff.WhyNotRollBack : WhyNoRepository(context, context.File?.Path) ?? Refusals.NeedsFile(context),
            Menus = [new MenuPlace("Git", 2, 2)],
        });
        // Whole files: those chosen where the keys are, else the one shown.
        actions.Add(new IdeAction(AppActions.Rollback, ActionTitles.Rollback, ActionGroups.Git, context => IdeErrors.Observe(RollbackAsync(ChangesAt(context))))
        {
            WhyNot = context => WhyNoRepository(context, ChangesAt(context).FirstOrDefault()?.Path ?? Target(context, fileOnly: true)) ?? WhyNotRollback(context),
            Menus = [new MenuPlace("Git", 2, 12)],
        });
        // In a diff, the changes at its carets; in the Commit window, the files chosen there.
        actions!.Add(new IdeAction(AppActions.Stage, ActionTitles.Stage, ActionGroups.Git, context => Staging(context, stage: true))
        {
            WhyNot = context => NeedsFolder(context) ?? WhyNotStaging(context, stage: true),
            Menus = [new MenuPlace("Git", 2, 3)],
        });
        actions.Add(new IdeAction(AppActions.Unstage, ActionTitles.Unstage, ActionGroups.Git, context => Staging(context, stage: false))
        {
            WhyNot = context => NeedsFolder(context) ?? WhyNotStaging(context, stage: false),
            Menus = [new MenuPlace("Git", 2, 4)],
            KeysOf = () => AppActions.Stage,
        });
        Add(AppActions.NextChange, ActionTitles.NextChange, _ => GoToChange(1), new("Navigate", 3, 4), onFile: true);
        Add(AppActions.PreviousChange, ActionTitles.PreviousChange, _ => GoToChange(-1), new("Navigate", 3, 5), onFile: true);
        // A diff's own, whatever it compares, and a merge's: how its differences are highlighted, whether its lines wrap.
        actions!.Add(new IdeAction(AppActions.DiffSettings, ActionTitles.DiffSettings, ActionGroups.Git, context =>
        {
            if (DiffWithKeys(context) is { } diff)
            {
                diff.ShowSettings();
            }
            else
            {
                MergeWithKeys(context)!.ShowSettings();
            }
        })
        {
            WhyNot = context => DiffWithKeys(context) is null && MergeWithKeys(context) is null ? NoDiff : null,
        });
        foreach ((string id, Words title, int step) in (ReadOnlySpan<(string, Words, int)>)
            [(AppActions.NextDifference, ActionTitles.NextDifference, 1), (AppActions.PreviousDifference, ActionTitles.PreviousDifference, -1)])
        {
            actions.Add(new IdeAction(id, title, ActionGroups.Git, context =>
            {
                if (DiffWithKeys(context) is { } diff)
                {
                    diff.Step(step);
                }
                else
                {
                    MergeWithKeys(context)!.Step(step);
                }
            })
            {
                WhyNot = context => DiffWithKeys(context) is null && MergeWithKeys(context) is null ? NoDiff : null,
            });
        }
        foreach ((string id, Words title, MergeSide side) in (ReadOnlySpan<(string, Words, MergeSide)>)
            [(AppActions.AcceptLeftSide, ActionTitles.AcceptLeftSide, MergeSide.Left), (AppActions.AcceptRightSide, ActionTitles.AcceptRightSide, MergeSide.Right)])
        {
            actions.Add(new IdeAction(id, title, ActionGroups.Git, context => MergeWithKeys(context)!.AcceptAtCaret(side))
            {
                WhyNot = context => MergeWithKeys(context) is { } merge ? merge.WhyNotAccept(side) : VcsWords.NoMergeHasKeys,
            });
        }
        actions.Add(new IdeAction(AppActions.DiffJumpToSource, ActionTitles.DiffJumpToSource, ActionGroups.Git, context => DiffWithKeys(context)!.AskForSource())
        {
            WhyNot = context => DiffWithKeys(context) is { } diff ? WhyNotJump(diff) : NoDiff,
        });
        // Offered too where the Commit and Git windows say the folder is in no repository.
        actions.Add(new IdeAction(AppActions.CreateRepository, ActionTitles.CreateRepository, ActionGroups.Git, _ => IdeErrors.Observe(session.Vcs.InitAsync()))
        {
            WhyNot = context => NeedsFolder(context) ?? session.Vcs.WhyNotCreate,
            Menus = [new MenuPlace("Git", 4, 1)],
        });
        actions.Add(new IdeAction(AppActions.CommitSigning, ActionTitles.CommitSigning, ActionGroups.Git, context => IdeErrors.Observe(ShowCommitSigningAsync(GitOf(context))))
        {
            WhyNot = NeedsRepository,
            Menus = [new MenuPlace("Git", 4, 2)],
        });
        // The Commit and Git windows' Refresh: the working tree's changes, and the log shown, read again.
        actions.Add(new IdeAction(AppActions.CommitRefresh, ActionTitles.CommitRefresh, ActionGroups.Git, context => IdeErrors.Observe(GitOf(context).RefreshAsync())) { WhyNot = NeedsRepository });
        // The Commit window's message history: a message committed from it put back in its box, to change and commit again.
        actions.Add(new IdeAction(AppActions.CommitMessageHistory, ActionTitles.CommitMessageHistory, ActionGroups.Git, _ => ShowCommitMessageHistory())
        {
            WhyNot = context => NeedsFolder(context) ?? WhyNoCommitMessages(),
        });
        // Group By | Directory, the Commit window's and the Git window's lists of changed files: under their folders, else flat.
        actions.Add(new IdeAction(AppActions.GroupByDirectory, ActionTitles.GroupByDirectory, ActionGroups.Git, context => GitOf(context).GroupsByDirectory = !GitOf(context).GroupsByDirectory)
        {
            WhyNot = NeedsRepository,
            IsChecked = context => GitOf(context).GroupsByDirectory,
        });
        // The commit chosen in the Git log and those after it, as its menu's Interactively Rebase from Here plans them.
        actions.Add(new IdeAction(AppActions.InteractiveRebase, ActionTitles.InteractiveRebase, ActionGroups.Git, _ => ObserveGit(InteractiveRebaseAsync(gitView!.Log.Selected!)))
        {
            WhyNot = context => NeedsRepository(context) ?? session.Vcs.WhyNotInteractiveRebase
                ?? (gitView?.Log.Selected is null ? VcsWords.ChooseOldestCommit : null),
        });
        // The arrow of a line the log's graph cuts short, followed from the commit chosen, as a click on it follows it.
        actions.Add(new IdeAction(AppActions.GitLogOtherEnd, ActionTitles.GitLogOtherEnd, ActionGroups.Git, context => GoToOtherEnd(LogWithKeys(context)!))
        {
            WhyNot = context => NeedsRepository(context) ?? (LogWithKeys(context) is { OtherEnds.Count: > 0 } ? null : Refusals.NoLineCutShort),
        });
        actions.Add(new IdeAction(AppActions.GitLogRefresh, ActionTitles.GitLogRefresh, ActionGroups.Git, _ =>
        {
            session.Vcs.Signatures.Forget();
            IdeErrors.Observe(GitWindow.RefreshAsync());
        }) { WhyNot = NeedsRepository });
        // The Commit window's Stashes read again, with the stash chosen and those open kept.
        actions.Add(new IdeAction(AppActions.StashesRefresh, ActionTitles.StashesRefresh, ActionGroups.Git, _ => IdeErrors.Observe(CommitView.Stashes.LoadAsync()))
        {
            WhyNot = NeedsRepository,
        });

        Words? NeedsRepository(ActionContext context) => NeedsFolder(context) ?? (GitOf(context) is { Repository: null } none ? none.NoRepository : null);

        void Add(string id, Words title, Action<ActionContext> run, MenuPlace menu, bool onFile = false, bool remote = false, Func<Words?>? whyNot = null,
            Func<VcsController, Words?>? whyNotIn = null) =>
            actions!.Add(new IdeAction(id, title, ActionGroups.Git, run)
            {
                WhyNot = context => onFile ? WhyNoRepository(context, context.File?.Path) ?? Refusals.NeedsFile(context)
                    : whyNotIn is not null ? NeedsRepository(context) ?? whyNotIn(GitOf(context))
                    : NeedsFolder(context) ?? (session.Vcs.Repository is null ? session.Vcs.NoRepository : remote ? session.Vcs.WhyNotRemote : whyNot?.Invoke()),
                Menus = [menu],
            });
    }

    /// <summary>The Git an action is asked of: the repository the Commit window shows, where it is asked there, else the folder's own.</summary>
    private VcsController GitOf(ActionContext context) => context.ToolWindow?.Id == ToolWindowIds.Commit ? CommitGit : session.Vcs;

    /// <summary>Whether a repository's Git is one of the folder open now, as another may be open since something was asked of it.</summary>
    private bool IsOfFolder(VcsController vcs) => vcs == session.Vcs || session.Others.Contains(vcs);

    /// <summary>Why an action on a file has no Git to ask: no folder is open, or the repository the file is in is none, the folder's own
    /// or another it holds (<see cref="ProjectSession.VcsFor"/>); for no file, where the folder holds none at all.</summary>
    private Words? WhyNoRepository(ActionContext context, string? path) => NeedsFolder(context)
        ?? (path is null ? session.Repositories.Count == 0 ? session.Vcs.NoRepository : null : session.VcsFor(path) is { Repository: null } none ? none.NoRepository : null);

    private static Words NoDiff => VcsWords.NoDiffHasKeys;

    /// <summary>Git's name of the commit checked out where no branch is, written as git writes it in every language.</summary>
    private static Words Head => Words.Verbatim("HEAD");

    /// <summary>The Git the Commit window commits in: the repository chosen in it, else the folder's own.</summary>
    private VcsController CommitGit => commitView?.Vcs ?? session.Vcs;

    /// <summary>Why the Commit window's repository offers no message to commit again: none, or none committed from it yet.</summary>
    private Words? WhyNoCommitMessages() => CommitGit.Repository is not { } repository ? CommitGit.NoRepository
        : session.CommitMessages.Of(repository.Root).Count == 0 ? Refusals.NoCommitMessages
        : null;

    /// <summary>Commit Message History: the Commit window shown with its repository's messages in a popup over the window,
    /// newest first, each by its first line, narrowed as words are typed; the one chosen goes in its message box in place
    /// of what it held, to change and commit.</summary>
    public ChoicePopup ShowCommitMessageHistory()
    {
        ShowToolWindow(ToolWindowIds.Commit);
        IReadOnlyList<string> messages = session.CommitMessages.Of(CommitGit.Repository!.Root);
        ChoicePopup popup = new(VcsWords.CommitMessageHistory, VcsWords.SearchMessages, [.. messages.Select(m => Choice.OfLines(m, m))], Refusals.NoCommitMessages);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is string message)
            {
                CommitView.TakeMessage(message);
            }
        });
        return popup;
    }

    /// <summary>The Commit Signing dialog while it is open; null once it closes.</summary>
    public CommitSigningDialog? CommitSigning { get; private set; }

    /// <summary>How long Commit Signing waits for the person's keys before it shows without them.</summary>
    private static readonly TimeSpan SigningKeysLimit = TimeSpan.FromSeconds(2);

    /// <summary>Commit Signing…: how commits are signed, set up in the dialog as git's config has it now, then written to git's
    /// config as chosen.</summary>
    private async Task ShowCommitSigningAsync(VcsController vcs)
    {
        using Working? reading = BeginWork(AppActions.CommitSigning, VcsWords.ReadingSigning);
        if (reading is null)
        {
            return;
        }
        SigningSetup setup = await vcs.SigningAsync();
        CommitSigningDialog dialog = new(setup, vcs.Repository, VcsController.GlobalAllowedSigners);
        // A key agent that does not answer holds it no longer.
        await Task.WhenAny(dialog.Looked, Task.Delay(Waits.Of(SigningKeysLimit)));
        CommitSigning = dialog;
        try
        {
            Task asked = dialog.ShowDialog(this);
            // The answer is the person's, however long they take: the work ends as the dialog asks.
            reading.Dispose();
            await asked;
        }
        finally
        {
            CommitSigning = null;
        }
        if (dialog.Choice is { } choice && IsOfFolder(vcs))
        {
            await vcs.SetUpSigningAsync(choice);
        }
    }

    /// <summary>The Git log with the keys, else the Git window's Log.</summary>
    private ToolWindows.GitLogView? LogWithKeys(ActionContext context) =>
        (context.Focused as Visual)?.FindAncestorOfType<ToolWindows.GitLogView>(includeSelf: true) ?? gitView?.Log;

    /// <summary>The commit at the other end of the chosen commit's line cut short chosen; of several, the one the person
    /// picks.</summary>
    private void GoToOtherEnd(ToolWindows.GitLogView log)
    {
        IReadOnlyList<string> ends = log.OtherEnds;
        if (ends.Count == 1)
        {
            log.GoToOtherEnd(ends[0]);
            return;
        }
        ChoicePopup popup = new(TitleOf(AppActions.GitLogOtherEnd), VcsWords.SearchRevisions, [.. ends.Select(hash => log.Read(hash) is { } commit
            ? new Choice(commit.Subject, VcsWords.RevisionDetail(commit.Short, commit.Author, Moments.Words(commit.Time, MomentParts.Recent)), hash)
            : new Choice(GitHashes.Short(hash)!, string.Empty, hash))], VcsWords.NoRevisionMatches);
        popups.Show(popup, chosen =>
        {
            if (chosen?.Value is string hash)
            {
                log.GoToOtherEnd(hash);
            }
        });
    }

    private static DiffView? DiffWithKeys(ActionContext context) => (context.Focused as Visual)?.FindAncestorOfType<DiffView>(includeSelf: true);

    /// <summary>How the diff or merge with the keys shows its lines, which Soft-Wrap and Show Whitespaces turn there.</summary>
    private static PaneLooks? LooksWithKeys(ActionContext context) => DiffWithKeys(context)?.Looks ?? MergeWithKeys(context)?.Looks;

    /// <summary>The merge whose window has the keys, wherever in it they are.</summary>
    private static MergeView? MergeWithKeys(ActionContext context) => context.Focused is Visual focused ? (TopLevel.GetTopLevel(focused) as MergeWindow)?.View : null;

    /// <summary>The Git window's Reset Current Branch to Here: a hard reset, which drops changes, only once confirmed.</summary>
    private async Task ResetToAsync((CommitInfo Commit, ResetMode Mode) reset)
    {
        if (reset.Mode == ResetMode.Hard && !await ConfirmAsync(VcsWords.ResetToHereTitle, VcsWords.ResetToHereAsked(session.Vcs.Branch ?? Head, reset.Commit.Short),
            VcsWords.ResetAnswer, null, lasting: true))
        {
            return;
        }
        await session.Vcs.ResetAsync(reset.Commit.Hash, reset.Mode);
    }

    private InteractiveRebaseDialog? interactiveRebaseDialog;

    /// <summary>The Interactive Rebase dialog while it is open.</summary>
    public InteractiveRebaseDialog? InteractiveRebaseWindow => interactiveRebaseDialog;

    /// <summary>Interactively Rebase from Here: the commits from <paramref name="from"/> up to HEAD planned in the Interactive
    /// Rebase dialog, and the plan it closes with run, one change in Local History stopping where git stops.</summary>
    private async Task InteractiveRebaseAsync(CommitInfo from)
    {
        RebasePlan? plan;
        string? onto = null;
        using (Working? reading = BeginWork(AppActions.InteractiveRebase, VcsWords.ReadingCommits))
        {
            if (reading is null)
            {
                return;
            }
            (plan, Words? why) = await session.Vcs.RebasePlanAsync(from);
            if (plan is null)
            {
                status.Text = why;
                reading.Tell(false, why ?? VcsWords.NoCommitsToRebase);
                return;
            }
            if (plan.Base is { } upon && session.Vcs.Repository is { } repository)
            {
                onto = $"{GitHashes.Short(upon)} {(await repository.MessageAsync(upon)).Split('\n')[0]}";
            }
        }
        InteractiveRebaseDialog dialog = new(plan, session.Vcs.Branch ?? VcsWords.DetachedHead.Shown, onto, session.Vcs.ConflictsAheadAsync);
        interactiveRebaseDialog = dialog;
        dialog.Closed += (_, _) => interactiveRebaseDialog = interactiveRebaseDialog == dialog ? null : interactiveRebaseDialog;
        if (await dialog.ShowDialog<RebasePlan?>(this) is { } planned)
        {
            await session.Vcs.InteractiveRebaseAsync(planned);
        }
    }

    /// <summary>The Git of the repository the Commit window's files are in: the first's.</summary>
    private VcsController VcsOf(IReadOnlyList<FileChange> changes) => changes.Count > 0 ? session.VcsFor(changes[0].Path) : session.Vcs;

    private async Task RollbackAsync(IReadOnlyList<FileChange> changes)
    {
        if ((changes.Count == 0 ? VcsWords.NoFilesToRollBack : VcsOf(changes).WhyNotRollback(changes)) is { } refused)
        {
            status.Text = refused;
            return;
        }
        // The files are listed, so what goes back is seen before it does, and every file a rollback deletes is said to be.
        Words text = RollbackWords(changes).Aggregate(VcsWords.RollbackAsked(changes.Count, changes[0].Name), Clauses.Apart);
        if (await ConfirmAsync(VcsWords.RollbackChangesTitle, text, VcsWords.RollbackAnswer, ToolWindows.CommitView.FileList(changes, VcsOf(changes)), lasting: changes.Any(IsSubmodule)))
        {
            await RollBackAsync(VcsOf(changes), changes);
        }
    }

    private static bool IsSubmodule(FileChange change) => change.Submodule.HasFlag(SubmoduleChange.Submodule);

    /// <summary>What a rollback does with files, as its question says it: those added to Git stay on disk, new ones go to the
    /// Trash, and Undo brings each change back but a submodule's checkout.</summary>
    private static IEnumerable<Words> RollbackWords(IReadOnlyList<FileChange> changes)
    {
        bool unversioned = changes.Any(c => c.Kind is ChangeKind.Unversioned);
        if (changes.Any(c => c.Kind is ChangeKind.Added))
        {
            yield return VcsWords.AddedStayUnversioned;
        }
        if (unversioned)
        {
            yield return VcsWords.UnversionedToTrash;
        }
        if (changes.Any(c => c.Kind is not (ChangeKind.Unversioned or ChangeKind.Added) && !IsSubmodule(c)))
        {
            yield return unversioned ? VcsWords.UndoBringsOthersBack : VcsWords.UndoBringsBack;
        }
        if (changes.Any(IsSubmodule))
        {
            yield return VcsWords.SubmoduleNotUndone;
        }
    }

    /// <summary>The command a rollback is recorded as while it runs, which its files' way to the Trash is part of.</summary>
    private CommandHistory.Recording? rollingBack;

    /// <summary>A rollback as one command of Undo, which puts each file's bytes back (an open one's text and encoding, as a step
    /// of its own) and what Git's index held of it, and brings the new ones back from the Trash, while each is as the
    /// rollback left it.</summary>
    private async Task<VcsOutcome> RollBackAsync(VcsController vcs, IReadOnlyList<FileChange> changes)
    {
        if (vcs.Repository is not { } git)
        {
            return await vcs.RollbackAsync(changes);
        }
        Words title = VcsWords.RollbackNamed(FewNames.Of([.. changes.Select(c => c.Name)]));
        string[] paths = [.. changes.Where(c => c.Kind is not ChangeKind.Unversioned && !IsSubmodule(c)).SelectMany(c => c.From is { } from ? new[] { from, c.Path } : [c.Path])];
        // A file whose place a link takes, or had, is another file by then: it is put back whole, and as no text of a tab's.
        HashSet<string> shown = new(changes.Where(c => c.Kind is ChangeKind.Modified or ChangeKind.Conflicted && c.From is null && c.Mode is not { IsOfLink: true }).Select(c => c.Path)
            .Where(path => Editors.Find(path) is { HoldsText: true }), PathNames.Comparer);
        string state = StateFolder;
        string aside = MadeFolders.Aside(state, git.Root);
        LandedFiles landed = new(aside);
        string? before = null;
        using CommandHistory.Recording made = Editors.Commands.RecordWrites(title);
        rollingBack = made;
        VcsOutcome outcome;
        try
        {
            outcome = await vcs.RollbackAsync(changes, async inTheWay =>
            {
                made.ClearedTheWay();
                landed.GoneFirst = inTheWay;
                before = await git.IndexOfAsync(paths);
                foreach (string path in shown)
                {
                    made.Watch(path);
                }
                return await BackgroundWork.Run(() =>
                {
                    MadeFolders.Sweep(state);
                    return landed.Hold(paths);
                });
            }, TakeShown);
        }
        finally
        {
            rollingBack = null;
        }
        foreach ((string path, Exception why) in await BackgroundWork.Run(() => landed.Took(shown)))
        {
            IdeErrors.Write($"What the rollback left in {path} is not kept for Undo: {why.Message}");
        }
        (string after, Words? unread) = await IndexAsync();
        // Nothing read before it is nothing it changed: it was refused before its first write.
        if (landed.Paths.Count == 0 && (before is null || before == after || unread is not null))
        {
            MadeFolders.Forget(aside);
            return outcome;
        }
        CommandHistory.Part files = LandedPart(landed, aside, title);
        made.Also(new CommandHistory.Part(landed.Paths.Count == 0 ? VcsWords.IndexPart : files.Name, files.Blocked,
            async redo => await files.Put(redo) ?? (unread is null ? await PutIndexAsync(redo ? after : before!) : null))
        {
            Read = async redo => await files.Read!(redo) ?? (unread is null ? await IndexMovedAsync(redo ? before! : after) : null),
            Dropped = files.Dropped,
            First = true,
        });
        return outcome;

        // Before the tabs follow the disk, which takes the text alone in a step of theirs; a file that is binary now has no text to take, and is put back whole.
        void TakeShown()
        {
            foreach (string path in shown.ToArray())
            {
                try
                {
                    byte[] bytes = FileText.Read(path);
                    if (FileText.LooksBinary(bytes))
                    {
                        shown.Remove(path);
                        Editors.Find(path)?.Reload(overUnsaved: true);
                        continue;
                    }
                    Editors.Find(path)?.TakeWritten(bytes);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    IdeErrors.Write($"The tab of {path} follows the rollback with its text alone: {error.Message}");
                }
            }
        }

        async Task<(string Entries, Words? Unread)> IndexAsync()
        {
            try
            {
                return (await git.IndexOfAsync(paths), null);
            }
            catch (GitUnreadException error)
            {
                return (string.Empty, error.Why);
            }
        }

        async Task<Words?> IndexMovedAsync(string left)
        {
            (string now, Words? why) = await IndexAsync();
            return why ?? (now == left ? null : EditorWords.ChangedSince(Path.GetFileName(paths[0])));
        }

        async Task<Words?> PutIndexAsync(string entries)
        {
            GitResult put = await git.PutIndexAsync(entries);
            await vcs.RefreshAsync();
            return put.Succeeded ? null : put.Said;
        }
    }

    /// <summary>How often Git's operation tries to move a file to the Trash, half a second apart: on Windows another program
    /// holding it open (a virus scanner, an indexer) refuses it for that moment.</summary>
    private const int GitTrashAttempts = 3;

    /// <summary>Files Git's operation takes away that git has nothing of (a rollback's unversioned files), moved to the
    /// Trash in one command of Undo named <paramref name="command"/>, which brings them back: each that stayed, saying why.</summary>
    private async Task<IReadOnlyList<Words>> TrashForGitAsync(Words command, IReadOnlyList<string> paths)
    {
        using CommandHistory.Recording? own = rollingBack is null ? Editors.Commands.RecordWrites(command) : null;
        CommandHistory.Recording recording = rollingBack ?? own!;
        IReadOnlyList<string> left = paths;
        for (int attempt = 1; ; attempt++)
        {
            if (await TrashAsync(left, recording) is not { } refused)
            {
                return [status.Text ?? VcsWords.NotTrashed(Plural.Listed(Words.Names(left.Select(Path.GetFileName).OfType<string>())))];
            }
            if (refused.Count == 0 || attempt == GitTrashAttempts)
            {
                return [.. refused.Select(r => VcsWords.FileNotTrashed(Words.Verbatim(Path.GetFileName(r.Path)), r.Why))];
            }
            left = [.. refused.Select(r => r.Path)];
            await Task.Delay(TimeSpan.FromMilliseconds(500));
        }
    }

    /// <summary>Next Change and Previous Change: the caret to the start of the next or previous change bar, round past
    /// the file's end.</summary>
    private void GoToChange(int step)
    {
        if (Editors.Active is not { } document || document.ChangeMarks.Count == 0)
        {
            status.Text = VcsWords.NoChangesInFile;
            return;
        }
        int line = Editors.CodeEditor.CaretPosition.Line;
        IReadOnlyList<ChangeMark> marks = [.. document.ChangeMarks.OrderBy(m => m.Line)];
        ChangeMark target = step > 0
            ? marks.FirstOrDefault(m => m.Line > line, marks[0])
            : marks.LastOrDefault(m => m.Line + Math.Max(1, m.Count) <= line, marks[^1]);
        int at = Math.Min(target.Line, document.Text.Snapshot.LineCount - 1);
        Editors.CodeEditor.GoTo(new TextPosition(at, 0));
    }

    /// <summary>Rollback Lines: the change under the caret goes back to what the last commit has there, said once done.</summary>
    private Task RollbackLinesAsync() => RollingBackAsync(RolledBackLinesAsync);

    /// <summary>Rollback Lines' work, in an editor or a diff, held from its first moment, what it came to said in the status
    /// bar and told.</summary>
    private Task RollingBackAsync(Func<Task<(bool RolledBack, Words Said)>> rollBack) =>
        WorkingAsync(AppActions.RollbackLines, VcsWords.RollingBackChange, async () =>
        {
            (bool rolledBack, Words said) = await rollBack();
            status.Text = said;
            return (rolledBack, said);
        });

    private async Task<(bool RolledBack, Words Said)> RolledBackLinesAsync()
    {
        if (Editors.Active is not { } document)
        {
            return (false, DiffView.NoChangeHere);
        }
        FileDiff? diff;
        using (BackgroundWork.Scope())
        {
            // A comparison of a text edited while it ran says nothing of where the change is now: the newer is compared.
            do
            {
                diff = await session.VcsFor(document.Path).DiffAsync(document);
            }
            while (diff is not null && !ReferenceEquals(diff.Text, document.Text.Snapshot) && Editors.Active == document);
        }
        if (Editors.Active != document)
        {
            return (false, VcsWords.NoLongerShown(document.Name));
        }
        if (diff?.HunkAt(Editors.CodeEditor.CaretPosition.Line) is not { } hunk)
        {
            return (false, DiffView.NoChangeHere);
        }
        Editors.CodeEditor.ApplyEdits([diff.Restore(hunk)]);
        return (true, VcsWords.RolledBackLine((hunk.NewStart + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), document.Name));
    }

    /// <summary>A diff's change put back in a file not open (<see cref="DiffView.PutsBackOnDisk"/>): written as a save writes
    /// it, keeping its encoding and line breaks, as one command of global Undo, unless the file changed on disk since its
    /// diff read it or was opened since. Null once written, else why not.</summary>
    private Task<Words?> PutBackOnDiskAsync(string path, string version, TextSnapshot compared, TextEdit edit, Words what) =>
        ChangeFileAsync(VcsWords.RollBackOf(what, Path.GetFileName(path), version), [path], () =>
        {
            if (Editors.Find(path) is not null)
            {
                return VcsWords.OpenedSinceDiff(Path.GetFileName(path));
            }
            if (FileText.Load(path) is not { } file || file.Text != compared.ToString())
            {
                return VcsWords.ChangedSinceDiff(Path.GetFileName(path));
            }
            FileText.SaveOver(path, file, string.Concat(file.Text.AsSpan(0, edit.Start), edit.Text, file.Text.AsSpan(edit.Start + edit.Length)));
            return null;
        });

    /// <summary>A diff whose file's side is a copy of a file not open takes the file's text again from disk whenever git's
    /// status is read (after a rollback written there, its Undo, another program's write), read off the window's thread.</summary>
    private void FollowDisk(string path, DiffView view)
    {
        VcsController vcs = session.VcsFor(path);
        void Follow(object? sender, EventArgs e) => IdeErrors.Observe(FollowDiskAsync());
        async Task FollowDiskAsync() => view.FollowDisk(await BackgroundWork.Run(() => EditorArea.ReadText(path)));
        view.AttachedToVisualTree += (_, _) => vcs.Changed += Follow;
        view.DetachedFromVisualTree += (_, _) => vcs.Changed -= Follow;
    }

    /// <summary>A diff against the last commit takes the commit's text anew as HEAD moves (a commit of some of its changes,
    /// an amend, a checkout) while it is shown, and as it is shown again; the file there before and after.</summary>
    private void FollowHead(string path, DiffView view)
    {
        VcsController vcs = session.VcsFor(path);
        void Follow(object? sender, EventArgs e) => IdeErrors.Observe(FollowHeadAsync());
        async Task FollowHeadAsync()
        {
            if (await vcs.HeadTextAsync(path) is { } head)
            {
                view.FollowHead(head);
            }
        }
        view.AttachedToVisualTree += (_, _) =>
        {
            vcs.Changed += Follow;
            Follow(null, EventArgs.Empty);
        };
        view.DetachedFromVisualTree += (_, _) => vcs.Changed -= Follow;
    }

    /// <summary>A diff of a changed text file against the last commit stages its changes into git's index: a change's own
    /// button and Stage's keys turn as the index holds it, read again whenever the status is.</summary>
    private void StageIn(string path, DiffView view)
    {
        VcsController vcs = session.VcsFor(path);
        if (vcs.Changes.FirstOrDefault(c => PathNames.Same(c.Path, path)) is not { Kind: ChangeKind.Modified or ChangeKind.Renamed, Submodule: SubmoduleChange.None })
        {
            return;
        }
        view.StageWith(diff => HeldInIndexAsync(vcs, path, diff));
        view.StageRequested += (_, asked) => IdeErrors.Observe(StageChangesAsync(view, path, asked.Changes, asked.Stage));
        void Follow(object? sender, EventArgs e) => view.RefreshStaged();
        view.AttachedToVisualTree += (_, _) => vcs.Changed += Follow;
        view.DetachedFromVisualTree += (_, _) => vcs.Changed -= Follow;
    }

    /// <summary>Which changes of a file's diff git's index holds whole, its text there read in the file's encoding; null
    /// where it holds no text of it.</summary>
    private static async Task<bool[]?> HeldInIndexAsync(VcsController vcs, string path, FileDiff diff)
    {
        if (await vcs.IndexTextAsync(path) is not { } index)
        {
            return null;
        }
        TextSnapshot text = diff.Text;
        return await BackgroundWork.Run(() => diff.HeldIn(FileDiff.Compare(index, text)));
    }

    /// <summary>Stage or Unstage: in a diff that stages, the changes at its carets; in the Commit window, the files chosen
    /// there, said once done.</summary>
    private void Staging(ActionContext context, bool stage)
    {
        if (DiffWithKeys(context) is { } diff)
        {
            if (diff.StageAtCarets(stage) is { } refused)
            {
                status.Text = refused;
            }
            return;
        }
        IdeErrors.Observe(StageFilesAsync(CommitView.SelectedChanges, stage));
    }

    /// <summary>Why Stage (or Unstage) can't run: no diff that stages nor the Commit window has the keys, or nothing chosen
    /// there can be.</summary>
    private Words? WhyNotStaging(ActionContext context, bool stage) =>
        DiffWithKeys(context) is { } diff ? diff.Stages ? null : VcsWords.OnlyWorkingTreeDiffStages
        : context.ToolWindow?.Id == ToolWindowIds.Commit && commitView is { } commit ? commit.WhyNotStage(commit.SelectedChanges, stage)
        : stage ? VcsWords.NothingToStage : VcsWords.NothingToUnstage;

    /// <summary>Stage's keys where what they act on is staged whole already (the changes at a diff's carets, the files chosen
    /// in the Commit window) run Unstage, as the change's own button turns.</summary>
    private string ByPlace(string action, ActionContext context) =>
        action == AppActions.Stage && windowKeys.Pressing is not null
            && (DiffWithKeys(context) is { Stages: true } diff ? diff.ChangesAtCarets() is { Count: > 0 } changes && changes.All(c => diff.HeldAt(diff.Hunks.ToList().IndexOf(c)) == true)
                : context.ToolWindow?.Id == ToolWindowIds.Commit && commitView is { SelectedStaged: true })
            ? AppActions.Unstage : action;

    /// <summary>The Commit window's Undo and Redo take back or make again the last command, a stage or unstage among them, as
    /// the Explorer's do; its message box takes its history's keys.</summary>
    private bool CommitTakes(string action, object? focused)
    {
        if (action is EditorActions.Undo or EditorActions.Redo)
        {
            return commitView is { } commit && focused is Visual inside && commit.IsVisualAncestorOf(inside) && UndoCommand(action == EditorActions.Redo, null);
        }
        // The message box takes the keys an editor's action has elsewhere for its history (Match Brace's in the Mac's IntelliJ IDEA).
        if (action == AppActions.KeysIn(AppActions.CommitMessageHistory) && action != AppActions.CommitMessageHistory && commitView?.HasMessageKeys(focused) == true)
        {
            Request(AppActions.CommitMessageHistory);
            return true;
        }
        return false;
    }

    /// <summary>Stages or unstages files whole, from the Commit window, one command of global Undo where git's index changed.</summary>
    private async Task StageFilesAsync(IReadOnlyList<FileChange> changes, bool stage)
    {
        using Working? work = BeginWork(stage ? AppActions.Stage : AppActions.Unstage, stage ? VcsWords.Staging : VcsWords.Unstaging);
        if (work is null)
        {
            return;
        }
        if (VcsOf(changes).WhyNotStage(changes) is { } refused)
        {
            status.Text = refused;
            work.Tell(false, refused);
            return;
        }
        string[] paths = [.. changes.SelectMany(c => c.From is { } from ? new[] { c.Path, from } : [c.Path])];
        Words named = Plural.Listed(Words.Names(changes.Select(c => c.Name)));
        VcsOutcome outcome = await IndexChangedAsync(stage ? VcsWords.StageFiles(named) : VcsWords.UnstageFiles(named), paths,
            () => VcsOf(changes).StageAsync(changes, stage));
        work.Tell(outcome.Succeeded, outcome.Said);
    }

    /// <summary>Stages or unstages some of a file's changes from its diff, one command of global Undo where git's index changed.</summary>
    private async Task StageChangesAsync(DiffView view, string path, IReadOnlyList<DiffHunk> changes, bool stage)
    {
        using Working? work = BeginWork(stage ? AppActions.Stage : AppActions.Unstage, stage ? VcsWords.Staging : VcsWords.Unstaging);
        if (work is null)
        {
            return;
        }
        VcsController vcs = session.VcsFor(path);
        if (vcs.Changes.FirstOrDefault(c => PathNames.Same(c.Path, path)) is not { } change)
        {
            Words none = stage ? VcsWords.FileNoChangeToStage(Path.GetFileName(path)) : VcsWords.FileNoChangeToUnstage(Path.GetFileName(path));
            status.Text = none;
            work.Tell(false, none);
            return;
        }
        FileDiff diff = view.Compared;
        string[] paths = change.From is { } from ? [path, from] : [path];
        Words said = VcsController.Said(diff, changes);
        VcsOutcome outcome = await IndexChangedAsync(stage ? VcsWords.StageChangesOf(said, Words.Verbatim(change.Name)) : VcsWords.UnstageChangesOf(said, Words.Verbatim(change.Name)), paths,
            () => stage ? vcs.StageChangesAsync(path, new PartialCommit(diff, changes, change.From)) : vcs.UnstageChangesAsync(change, diff, changes));
        work.Tell(outcome.Succeeded, outcome.Message);
        view.RefreshStaged();
    }

    /// <summary>Runs a change of git's index over <paramref name="paths"/>, kept as one command of global Undo named
    /// <paramref name="command"/> where the index changed: its Undo puts each entry back as it was, its Redo as it left
    /// it, while the index still holds them as the other left them. What came of it, said in the status bar.</summary>
    public async Task<VcsOutcome> IndexChangedAsync(Words command, IReadOnlyList<string> paths, Func<Task<VcsOutcome>> change)
    {
        VcsController vcs = paths.Count > 0 ? session.VcsFor(paths[0]) : session.Vcs;
        IReadOnlyList<(string Path, (string Mode, string Blob)? Entry)> before;
        try
        {
            before = await vcs.IndexEntriesAsync(paths);
        }
        catch (GitUnreadException unread)
        {
            // What its Undo is to put back is not known, so nothing is changed.
            Refuse(unread.Why);
            return new VcsOutcome(false, unread.Why);
        }
        VcsOutcome outcome = await change();
        IReadOnlyList<(string Path, (string Mode, string Blob)? Entry)> after;
        try
        {
            after = await vcs.IndexEntriesAsync(paths);
        }
        catch (GitUnreadException unread)
        {
            // Changed, and kept with no Undo, which could not tell the index changed since.
            status.Text = Clauses.Then(outcome.Said, unread.Why);
            return outcome;
        }
        status.Text = outcome.Message;
        if (outcome.Succeeded && !before.SequenceEqual(after) && IsOfFolder(vcs))
        {
            using CommandHistory.Recording made = Editors.Commands.Record(command);
            made.Also(new CommandHistory.Part(VcsWords.GitIndexOf(Plural.Listed(Words.Names(paths.Select(Path.GetFileName).OfType<string>().Distinct()))), _ => null,
                async redo => await vcs.PutIndexEntriesAsync(redo ? after : before))
            {
                Read = async redo => await WhyNotAsAsync(redo ? before : after),
            });
        }
        return outcome;

        async Task<Words?> WhyNotAsAsync(IReadOnlyList<(string Path, (string Mode, string Blob)? Entry)> left)
        {
            try
            {
                return (await vcs.IndexEntriesAsync(paths)).SequenceEqual(left) ? null : VcsWords.GitIndexChanged;
            }
            catch (GitUnreadException unread)
            {
                return unread.Why;
            }
        }
    }

    /// <summary>Add to .gitignore: a line for each file in its repository's top .gitignore matching that file alone (<see
    /// cref="Git.IgnoreLine"/>), which keeps its encoding, byte order mark and line breaks and is written as a save writes
    /// (through a temporary file, to Local History), one made as its .editorconfig asks; open with unsaved edits, it is saved
    /// first, and shows the line after; one command Undo takes back, said once the write has landed.</summary>
    private async Task IgnoreAsync(IReadOnlyList<string> paths)
    {
        foreach (IGrouping<VcsController, string> held in paths.GroupBy(session.VcsFor).ToList())
        {
            if (held.Key.Repository is { } repository)
            {
                await IgnoreInAsync(held.Key, repository, [.. held]);
            }
        }
    }

    private async Task IgnoreInAsync(VcsController vcs, Git repository, IReadOnlyList<string> paths)
    {
        string ignore = Path.Combine(repository.Root, ".gitignore");
        List<string> lines = [];
        foreach (string path in paths)
        {
            if (repository.IgnoreLine(path, Directory.Exists(path)) is not { } own)
            {
                status.Text = VcsWords.GitIgnoreUnchangedBreak(repository.Relative(path).TrimEnd('/'));
                return;
            }
            lines.Add(own);
        }
        Words name = FewNames.Of([.. paths.Select(path => repository.Relative(path).TrimEnd('/'))]);
        if (await ChangeFileAsync(VcsWords.AddToGitIgnore(name), [ignore], () =>
        {
            if (!File.Exists(ignore))
            {
                FileText.SaveNew(ignore, string.Join('\n', lines) + "\n");
                return null;
            }
            if (FileText.Load(ignore) is not { } file)
            {
                return VcsWords.GitIgnoreNotText;
            }
            FileText.SaveOver(ignore, file, file.Text + (file.Text.Length > 0 && !file.Text.EndsWith('\n') ? file.Break : string.Empty) + string.Join(file.Break, lines) + file.Break);
            return null;
        }) is { } refused)
        {
            status.Text = VcsWords.GitIgnoreUnchanged(refused);
            return;
        }
        status.Text = VcsWords.AddedToGitIgnore(name);
        IdeErrors.Observe(vcs.RefreshAsync());
    }
}
