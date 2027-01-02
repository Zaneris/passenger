using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.State;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.ToolWindows;

/// <summary>What a row of the branches panel is: HEAD (Current Branch), a top group (Local, Remote, Tags, Worktrees), a
/// remote, a folder of branches named alike ("feature/" of "feature/login"), a branch or tag, or a working tree.</summary>
public enum BranchNodeKind
{
    Head,
    Group,
    Remote,
    Folder,
    Ref,
    Worktree,
}

/// <summary>A row of the branches panel: what it is, its name, how deep it sits, and the branch or tag or working tree it
/// is; a group's or HEAD's name is what it is known by, its words <paramref name="said"/>.</summary>
public sealed class BranchNode(BranchNodeKind kind, string title, string key, int depth, BranchInfo? branch = null, WorktreeInfo? worktree = null, Words? said = null)
    : Observable, ITreeRow
{
    private bool isExpanded;
    private WorktreeRemoval? removal;

    public BranchNodeKind Kind { get; } = kind;

    public string Title { get; } = title;

    /// <summary>Its name as the row shows it: a group's and HEAD's in the language in force, any other as written.</summary>
    public Words Said { get; } = said ?? Words.Verbatim(title);

    /// <summary>What it is known by from one reading to the next, so it stays open or closed and chosen.</summary>
    public string Key { get; } = key;

    public int Depth { get; } = depth;

    public BranchInfo? Branch { get; } = branch;

    public WorktreeInfo? Worktree { get; } = worktree;

    /// <summary>The working tree's removal, under way or why the last left it there.</summary>
    public WorktreeRemoval? Removal
    {
        get => removal;
        set => Set(ref removal, value);
    }

    public List<BranchNode> Children { get; } = [];

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }

    public bool IsFavorite { get; set; }

    public bool HasFavorites => Children.Any(c => c.IsFavorite || c.HasFavorites);

    public bool IsGroup => Kind is BranchNodeKind.Group or BranchNodeKind.Remote or BranchNodeKind.Folder;

    bool ITreeRow.Expands => IsGroup;

    public override string ToString() => Title;
}

/// <summary>The branches marked as favourites in a folder: those marked, and the predefined ones (main and master, and
/// origin's) unmarked. Full ref names.</summary>
public sealed record GitBranchesState : IStateDocument<GitBranchesState>
{
    /// <summary>The predefined favourites.</summary>
    public static readonly IReadOnlyList<string> Predefined = ["refs/heads/master", "refs/heads/main", "refs/remotes/origin/master", "refs/remotes/origin/main"];

    public List<string> Favorites { get; init; } = [];

    public List<string> NotFavorites { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public static IReadOnlyList<string> Sets { get; } = [nameof(Favorites), nameof(NotFavorites)];

    public GitBranchesState Clamped() => this with
    {
        Favorites = [.. (Favorites ?? []).Where(f => f is not null).Distinct()],
        NotFavorites = [.. (NotFavorites ?? []).Where(f => f is not null).Distinct()],
    };

    /// <summary>Whether a branch is a favourite here: marked, or predefined and not unmarked; a tag never is.</summary>
    public bool Holds(BranchInfo branch) => branch.Kind != RefKind.Tag && (Favorites.Contains(branch.Ref.FullName)
        || (Predefined.Contains(branch.Ref.FullName) && !NotFavorites.Contains(branch.Ref.FullName)));
}

/// <summary>The branches panel at the Git log's left: HEAD (Current Branch), then Local, Remote by remote and Tags, each
/// grouped by directory, the current branch first, then favourites (main and master starred to begin with), then
/// folders, then the rest by name; a search narrows them. A double-click or Enter on one filters the log to it (Update
/// Branch Filter in Log); its menu checks out, branches, tags, compares, rebases, merges, updates, pushes, renames and
/// deletes, and a tag's moves it, pushes it and deletes it here or on a remote.</summary>
public sealed class BranchesPanel : DockPanel
{
    private VcsController vcs;
    private readonly TreeList list;
    private readonly TextBox search;
    private readonly Dictionary<string, bool> expanded = [];
    private readonly Button newBranch;
    private readonly Button update;
    private readonly Button delete;
    private readonly Button favorite;
    private readonly Button navigate;
    private List<BranchNode> roots = [];
    private readonly TreeRows<BranchNode> rows = [];
    private int loads;

    /// <summary>Whether the rows are being listed again, the choice let go and taken again in the same moment.</summary>
    private bool listing;

    public BranchesPanel(VcsController git)
    {
        vcs = git;
        list = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
        };
        ReusedRows.Use(list, Row);
        TreeKeys.Attach<BranchNode>(list, Toggle, node =>
        {
            if (node.IsGroup)
            {
                return false;
            }
            Activate(node);
            return true;
        }, new ListActs { Copied = row => (row as BranchNode)?.Branch?.Name, CopyTitle = SharedWords.CopyName, Keys = Take, Remove = RemoveChosen });
        // A listing again passes through no choice, which would grey every button for that moment and let go of one pressed.
        list.SelectionChanged += (_, _) =>
        {
            if (!listing)
            {
                UpdateTools();
            }
        };
        ListMenus.Attach(list, () => Selected switch
        {
            { Branch: { } branch } => Menu(branch),
            { Worktree: { } worktree } => WorktreeMenu(worktree),
            { Kind: BranchNodeKind.Remote } remote => RemoteMenu(remote.Title),
            { Kind: BranchNodeKind.Group, Key: "local" } => [ListMenus.Item(ActionTitles.DeleteGoneBranches, () => DeleteGoneRequested?.Invoke(this, EventArgs.Empty))],
            { Kind: BranchNodeKind.Group, Key: "remote" } =>
            [
                ListMenus.Item(ToolWindowWords.AddRemote, () => AddRemoteRequested?.Invoke(this, EventArgs.Empty)),
                ListMenus.Item(ActionTitles.ManageRemotes, () => ManageRemotesRequested?.Invoke(this, EventArgs.Empty)),
            ],
            _ => [],
        });
        search = SearchBox.Finding(ToolWindowWords.FilterBranches);
        TypedText.Hear(search, Show);
        newBranch = ToolButtons.Of(IconKeys.Add, ActionTitles.NewBranch, () => Request(NewBranchRequested, WhyNotFrom));
        update = ToolButtons.Of(IconKeys.Update, ToolWindowWords.UpdateSelected, () =>
        {
            if (Selected?.Branch is { } branch && WhyNotUpdate(branch) is null)
            {
                IdeErrors.Observe(vcs.UpdateBranchAsync(branch));
            }
        });
        delete = ToolButtons.Of(IconKeys.Clear, ToolWindowWords.DeleteBranch, RemoveChosen);
        favorite = ToolButtons.Of(IconKeys.Star, ToolWindowWords.ToggleFavorite, () =>
        {
            if (Selected?.Branch is { } branch && WhyNotFavorite(branch) is null)
            {
                ToggleFavorite(branch);
            }
        });
        navigate = ToolButtons.Of(IconKeys.Locate, ToolWindowWords.NavigateToBranch, () => Request(NavigateRequested, WhyNotFrom));
        Border strip = ToolBars.Side(newBranch, update, delete, favorite, navigate);
        Border top = ToolBars.Filter(search);
        ListFilter.Over(search, list);
        Children.Add(strip);
        Children.Add(top);
        Children.Add(new Panel { Children = { list, unread } });
        UpdateTools();
    }

    /// <summary>The rows shown, top to bottom, as the groups open and the search leaves them.</summary>
    public IReadOnlyList<BranchNode> Rows => rows;

    /// <summary>Every branch and tag, as last read.</summary>
    public IReadOnlyList<BranchInfo> Branches { get; private set; } = [];

    /// <summary>The remotes, which a remote branch's name begins with.</summary>
    public IReadOnlyList<string> Remotes { get; private set; } = [];

    /// <summary>The repository's working trees, the main one first, as last read.</summary>
    public IReadOnlyList<WorktreeInfo> Worktrees { get; private set; } = [];

    /// <summary>Why a working tree cannot be removed from here beyond what git refuses (a window of this Passenger shows
    /// it), or null; the window's.</summary>
    public Func<WorktreeInfo, Words?>? WhyNotRemoveWorktree { get; set; }

    public BranchNode? Selected => list.SelectedItem as BranchNode;

    public string SearchText
    {
        get => search.Text ?? string.Empty;
        set => search.Text = value;
    }

    /// <summary>The favourites marked and unmarked, the folder's.</summary>
    public GitBranchesState Favorites { get; set; } = new();

    /// <summary>A branch to filter the log to; null for HEAD (Current Branch).</summary>
    public event EventHandler<BranchInfo?>? FilterRequested;

    public event EventHandler<BranchInfo>? NavigateRequested;

    /// <summary>A branch or tag to check out, with the branches its menu was made among, which the window asks of where
    /// changes are not yet committed.</summary>
    public event EventHandler<(BranchInfo Branch, IReadOnlyList<BranchInfo> All)>? CheckoutRequested;

    public event EventHandler<BranchInfo>? NewBranchRequested;

    /// <summary>A branch to merge into the one checked out, which the window asks of where changes not yet committed are in
    /// its way.</summary>
    public event EventHandler<BranchInfo>? MergeRequested;

    public event EventHandler<BranchInfo>? RebaseRequested;

    public event EventHandler<BranchInfo>? CheckoutAndRebaseRequested;

    /// <summary>Update of the branch checked out, which is Update Project.</summary>
    public event EventHandler? UpdateRequested;

    public event EventHandler<BranchInfo>? RenameRequested;

    /// <summary>Push… of a local branch, which the window asks of in its Push dialog.</summary>
    public event EventHandler<BranchInfo>? PushRequested;

    public event EventHandler<BranchInfo>? DeleteRequested;

    /// <summary>The local branches whose upstream is gone from its remote, to list and delete.</summary>
    public event EventHandler? DeleteGoneRequested;

    public event EventHandler<BranchInfo>? CompareRequested;

    public event EventHandler<BranchInfo>? WorkingTreeDiffRequested;

    /// <summary>A tag to make where a branch is, asked for in the New Tag dialog.</summary>
    public event EventHandler<BranchInfo>? NewTagRequested;

    /// <summary>A tag to move to another commit, asked for in the New Tag dialog.</summary>
    public event EventHandler<BranchInfo>? MoveTagRequested;

    public event EventHandler<BranchInfo>? PushTagRequested;

    public event EventHandler<BranchInfo>? DeleteRemoteTagRequested;

    /// <summary>A working tree to add, its branch the one given where it is free, else a new one made from it.</summary>
    public event EventHandler<BranchInfo>? NewWorktreeRequested;

    /// <summary>A working tree to open, in a window of its own or where Open project in says.</summary>
    public event EventHandler<(WorktreeInfo Worktree, bool NewWindow)>? OpenWorktreeRequested;

    public event EventHandler<WorktreeInfo>? RemoveWorktreeRequested;

    /// <summary>A local branch to push to any remote, asked for in the Push dialog.</summary>
    public event EventHandler<BranchInfo>? PushToRequested;

    public event EventHandler? AddRemoteRequested;

    public event EventHandler? ManageRemotesRequested;

    /// <summary>A remote, by its name, to rename or give another URL in the Edit Remote dialog.</summary>
    public event EventHandler<string>? EditRemoteRequested;

    /// <summary>A remote, by its name, to remove once the person agrees.</summary>
    public event EventHandler<string>? RemoveRemoteRequested;

    /// <summary>A branch was marked or unmarked as a favourite, for the folder to keep.</summary>
    public event EventHandler<GitBranchesState>? FavoritesChanged;

    /// <summary>The menu of a branch or tag here, or among <paramref name="all"/> another list read (the branch menu's): the
    /// items that cannot run on it are left out.</summary>
    public IReadOnlyList<Control> Menu(BranchInfo branch, IReadOnlyList<BranchInfo>? all = null)
    {
        IReadOnlyList<BranchInfo> among = all ?? Branches;
        Words? current = vcs.Branch is { } checkedOut ? Words.Verbatim(Cut(checkedOut)) : null;
        Words it = Words.Verbatim(Cut(branch.Name));
        bool isCurrent = branch.IsCurrent;
        List<Control> items = [];
        void Add(Words header, Action run, Words? whyNot = null) => items.Add(ListMenus.Item(header, run, whyNot));
        Words? detached = current is null ? Refusals.Detached : null;
        void Separate()
        {
            if (items.Count > 0 && items[^1] is not Separator)
            {
                items.Add(new Separator());
            }
        }
        if (!isCurrent)
        {
            items.Add(CheckoutItem(ToolWindowWords.Checkout, branch, among));
        }
        Add(ToolWindowWords.NewBranchFrom(it), () => NewBranchRequested?.Invoke(this, branch));
        if (branch.Kind != RefKind.Tag)
        {
            Add(ToolWindowWords.NewTagAt(it), () => NewTagRequested?.Invoke(this, branch));
        }
        Add(ToolWindowWords.NewWorktreeFrom(it), () => NewWorktreeRequested?.Invoke(this, branch), vcs.WhyNotNewWorktree);
        if (branch.Kind == RefKind.Local && !isCurrent)
        {
            Add(current is null ? ToolWindowWords.CheckoutAndRebaseOntoCurrent : ToolWindowWords.CheckoutAndRebaseOnto(current), () => CheckoutAndRebaseRequested?.Invoke(this, branch), detached ?? vcs.WhyNotUntrusted);
        }
        Separate();
        if (!isCurrent)
        {
            Add(current is null ? ToolWindowWords.CompareWithCurrent : ToolWindowWords.CompareWith(current), () => CompareRequested?.Invoke(this, branch));
        }
        Add(ToolWindowWords.DiffWithWorkingTree, () => WorkingTreeDiffRequested?.Invoke(this, branch));
        Separate();
        if (!isCurrent && branch.Kind != RefKind.Tag)
        {
            Add(current is null ? ToolWindowWords.RebaseCurrentOntoSelected : ToolWindowWords.RebaseOnto(current: current, branch: it), () => RebaseRequested?.Invoke(this, branch), detached ?? vcs.WhyNotUntrusted);
        }
        if (!isCurrent)
        {
            Add(current is null ? ToolWindowWords.MergeIntoCurrent : ToolWindowWords.MergeInto(branch: it, current: current), () => MergeRequested?.Invoke(this, branch));
        }
        Separate();
        if (branch.Kind == RefKind.Local)
        {
            Words? notUpdated = WhyNotUpdate(branch);
            Add(ToolWindowWords.UpdateBranch, () =>
            {
                if (isCurrent)
                {
                    UpdateRequested?.Invoke(this, EventArgs.Empty);
                    return;
                }
                IdeErrors.Observe(vcs.UpdateBranchAsync(branch));
            }, notUpdated);
            Add(ActionTitles.Push, () => PushRequested?.Invoke(this, branch), vcs.WhyNotRemote);
            Add(ActionTitles.PushTo, () => PushToRequested?.Invoke(this, branch), vcs.WhyNotRemote);
            Separate();
            Add(ToolWindowWords.RenameBranch, () => RenameRequested?.Invoke(this, branch));
        }
        if (WhyNotFavorite(branch) is null)
        {
            Add(ToolWindowWords.ToggleFavorite, () => ToggleFavorite(branch));
        }
        if (branch.Kind == RefKind.Tag)
        {
            Add(ToolWindowWords.MoveTag, () => MoveTagRequested?.Invoke(this, branch));
            Add(ActionTitles.Push, () => PushTagRequested?.Invoke(this, branch), vcs.WhyNotRemote);
            Separate();
        }
        if (WhyNotDelete(branch) is var kept && (kept is null || branch.Kind == RefKind.Remote))
        {
            Add(ToolWindowWords.DeleteBranch, () => DeleteRequested?.Invoke(this, branch), kept);
        }
        if (branch.Kind == RefKind.Tag)
        {
            Add(ToolWindowWords.DeleteOnRemote, () => DeleteRemoteTagRequested?.Invoke(this, branch), vcs.WhyNotRemote);
        }
        if (items.Count > 0 && items[^1] is Separator)
        {
            items.RemoveAt(items.Count - 1);
        }
        return items;
    }

    /// <summary>The Checkout of a branch or tag, greyed once git is known to refuse it.</summary>
    private MenuItem CheckoutItem(Words header, BranchInfo branch, IReadOnlyList<BranchInfo> among)
    {
        MenuItem item = ListMenus.Item(header, () => CheckoutRequested?.Invoke(this, (branch, among)));
        IdeErrors.Observe(GreyWhenRefusedAsync(item, vcs.WhyNotCheckoutRefAsync(branch, among)));
        return item;
    }

    /// <summary>What a commit's menu checks out by name: each branch at it, local or a remote's, an item where there is one, else a
    /// submenu of them; none for the branch checked out, nor for a remote's whose Checkout is that one's or another's listed.</summary>
    public IReadOnlyList<Control> CheckoutsAt(string commit)
    {
        IReadOnlyList<BranchInfo> all = Branches;
        List<BranchInfo> at = [.. all.Where(b => b.Kind == RefKind.Local && b.Hash == commit && !b.IsCurrent)];
        at.AddRange(all.Where(b => b.Kind == RefKind.Remote && b.Hash == commit
            && !(VcsController.LocalOf(b, all) is { } local && (local == vcs.Branch || at.Any(l => l.Kind == RefKind.Local && l.Name == local)))).ToList());
        return at switch
        {
            [] => [],
            [{ } only] => [CheckoutItem(ToolWindowWords.CheckoutNamed(Words.Verbatim(only.Name)), only, all)],
            _ => [ListMenus.Sub(ToolWindowWords.CheckoutBranch, () => [.. at.Select(b => CheckoutItem(Words.Verbatim(b.Name), b, all))])],
        };
    }

    /// <summary>The menu of a working tree here: open it where Open project in says or in a window of its own, or remove it,
    /// greyed saying why where it cannot be.</summary>
    public IReadOnlyList<Control> WorktreeMenu(WorktreeInfo worktree)
    {
        Words? here = vcs.Shows(worktree) ? ToolWindowWords.WorktreeShownHere(worktree.Name) : null;
        Words? gone = worktree.Gone is { } why ? ToolWindowWords.WorktreeGone(worktree.Name, why) : Going(worktree, vcs);
        return
        [
            ListMenus.Item(ToolWindowWords.OpenWorktree, () => OpenWorktreeRequested?.Invoke(this, (worktree, false)), here ?? gone),
            ListMenus.Item(ToolWindowWords.OpenInNewWindow, () => OpenWorktreeRequested?.Invoke(this, (worktree, true)), here ?? gone),
            new Separator(),
            ListMenus.Item(ToolWindowWords.RemoveWorktree, () => RemoveWorktreeRequested?.Invoke(this, worktree), WhyNotRemove(worktree)),
        ];
    }

    /// <summary>The menu of a remote here: fetch its branches, rename it or give it another URL, or remove it.</summary>
    public IReadOnlyList<Control> RemoteMenu(string remote) =>
    [
        ListMenus.Item(ActionTitles.Fetch, () => IdeErrors.Observe(vcs.FetchRemoteAsync(remote)), vcs.WhyNotRemote),
        new Separator(),
        ListMenus.Item(ToolWindowWords.EditRemote, () => EditRemoteRequested?.Invoke(this, remote)),
        ListMenus.Item(ToolWindowWords.RemoveRemote, () => RemoveRemoteRequested?.Invoke(this, remote)),
    ];

    /// <summary>Why a working tree cannot be removed: the main one holds the repository itself, git keeps a locked one, and
    /// one a window shows is closed there first.</summary>
    private Words? WhyNotRemove(WorktreeInfo worktree) => WhyNotRemove(worktree, vcs, WhyNotRemoveWorktree);

    /// <summary>Why a working tree cannot be removed, as its row here and Open Worktree… refuse it: a repository's own
    /// reasons, that it is going already, then <paramref name="elsewhere"/>'s, another window showing it.</summary>
    public static Words? WhyNotRemove(WorktreeInfo worktree, VcsController vcs, Func<WorktreeInfo, Words?>? elsewhere) => worktree switch
    {
        _ when Going(worktree, vcs) is { } going => going,
        { IsMain: true } => ToolWindowWords.MainWorktree(worktree.Name),
        { Locked: { } reason } => reason.Length > 0 ? ToolWindowWords.WorktreeLockedFor(worktree.Name, Words.Verbatim(reason)) : ToolWindowWords.WorktreeLocked(worktree.Name),
        _ when vcs.WhyNotUntrusted is { } untrusted => untrusted,
        _ when vcs.Shows(worktree) => ToolWindowWords.WorktreeShownRemove(worktree.Name),
        _ => elsewhere?.Invoke(worktree),
    };

    /// <summary>Why nothing more is done with a working tree being removed; null for any other.</summary>
    private static Words? Going(WorktreeInfo worktree, VcsController vcs) =>
        vcs.RemovalOf(worktree) is { IsUnderWay: true } ? Refusals.AlreadyUnderWay(VcsWords.RemovingWorktree(worktree.Name)) : null;

    /// <summary>A removal of a working tree began, ended or was given up: its row says so where it stands, and one gone leaves
    /// the list.</summary>
    public void FollowRemovals()
    {
        List<WorktreeInfo> gone = [];
        foreach (BranchNode node in roots.SelectMany(root => root.Children).Where(node => node.Worktree is not null))
        {
            WorktreeRemoval? now = vcs.RemovalOf(node.Worktree!);
            if (node.Removal is { IsUnderWay: true } && now is null)
            {
                gone.Add(node.Worktree!);
            }
            else
            {
                node.Removal = now;
            }
        }
        if (gone.Count > 0)
        {
            Worktrees = [.. Worktrees.Except(gone)];
            Show();
        }
        else
        {
            UpdateTools();
        }
    }

    /// <summary>A working tree's folder as its row here and Open Worktree… name it: its name, told apart from another of the
    /// repository's working trees whose folder has its name by the end of its path, "shop (orders)" (<see cref="NamesApart"/>).</summary>
    public static Words Named(WorktreeInfo worktree, IEnumerable<WorktreeInfo> all) =>
        NamesApart.Of(System.IO.Path.TrimEndingDirectorySeparator(worktree.Folder), all.Select(w => System.IO.Path.TrimEndingDirectorySeparator(w.Folder)), projectOf: null) is { } apart
            ? Editors.EditorWords.FileToldApart(Words.Verbatim(worktree.Name), Words.Verbatim(apart))
            : Words.Verbatim(worktree.Name);

    /// <summary>What a working tree has checked out, as its row here and Open Worktree… say it: its branch, else the commit
    /// it stands at, else that it has none yet.</summary>
    public static Words CheckedOut(WorktreeInfo worktree) => worktree.BranchName is { } name ? Words.Verbatim(name)
        : worktree.Head is { } head ? ToolWindowWords.DetachedAt(Words.Verbatim(GitHashes.Short(head) ?? head)) : ToolWindowWords.NoCommitYet;

    /// <summary>A menu's item greyed once what it does is found refused (a checkout writing out a file git cannot here), its
    /// tip saying why.</summary>
    private static async Task GreyWhenRefusedAsync(MenuItem item, Task<Words?> refused)
    {
        if (await refused is { } why)
        {
            ListMenus.Grey(item, why);
        }
    }

    /// <summary>A name as a menu names it, a long one cut short.</summary>
    private static string Cut(string name) => TextCuts.To(name, 40);

    /// <summary>Lists another folder's branches from now on, its session's working tree in place of the last's.</summary>
    public void Bind(VcsController next) => vcs = next;

    /// <summary>Why the branches could not be read, in their place while it has none read before to show.</summary>
    private readonly EmptyState unread = new() { IsVisible = false };

    /// <summary>The working tree whose branches it shows.</summary>
    private string? shownOf;

    /// <summary>What it says in the branches' place where Git could not read them; null while it shows them.</summary>
    public string? Unread => unread.IsVisible ? unread.Text : null;

    /// <summary>Reads the branches again and shows them, the choice and what is open kept. Where Git could not read them, those
    /// of this working tree read before stay, why said in the status bar; with none, the panel says it in their place.</summary>
    public async Task LoadAsync()
    {
        int load = ++loads;
        (IReadOnlyList<BranchInfo> Branches, IReadOnlyList<string> Remotes) read;
        try
        {
            read = await vcs.BranchTreeAsync();
        }
        catch (GitUnreadException failed)
        {
            if (load != loads)
            {
                return;
            }
            if (shownOf is not null && shownOf == vcs.Repository?.Root)
            {
                vcs.Refuse(failed.Why);
                return;
            }
            (Branches, Remotes, Worktrees, shownOf) = ([], [], [], null);
            Show();
            unread.Say(ToolWindowWords.GitCouldNotRead(failed.Why));
            unread.IsVisible = true;
            return;
        }
        (IReadOnlyList<BranchInfo> branches, IReadOnlyList<string> remotes) = read;
        IReadOnlyList<WorktreeInfo> worktrees = await vcs.WorktreesAsync();
        if (load != loads)
        {
            return;
        }
        Branches = branches;
        Remotes = remotes;
        // A bare repository's own folder has no checkout to list.
        Worktrees = [.. worktrees.Where(w => !w.Bare)];
        shownOf = vcs.Repository?.Root;
        unread.IsVisible = false;
        Show();
    }

    /// <summary>Chooses the row of a branch or tag by its name as shown (main, origin/main, v1.0), opening what holds it.</summary>
    public bool Select(string name)
    {
        BranchNode? found = Find(roots, n => n.Branch?.Name == name || (n.Kind == BranchNodeKind.Head && name == "HEAD"));
        if (found is null)
        {
            return false;
        }
        foreach (BranchNode holder in Path(roots, found))
        {
            expanded[holder.Key] = true;
        }
        Show();
        list.SelectedItem = rows.FirstOrDefault(r => r.Key == found.Key);
        return true;
    }

    /// <summary>Gives the search box the keys once the panel is laid out (it may have just been shown), its words chosen,
    /// so what is typed narrows the branches afresh.</summary>
    public void FocusSearch() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        search.Focus();
        search.SelectAll();
    }, Avalonia.Threading.DispatcherPriority.Loaded);

    /// <summary>Gives the chosen row the keys, as a click on it does.</summary>
    public void FocusRows() => ListKeys.Hold(list);

    /// <summary>Opens or closes a group, as a click on its arrow does.</summary>
    public void Toggle(BranchNode node)
    {
        if (!node.IsGroup)
        {
            return;
        }
        node.IsExpanded = !node.IsExpanded;
        expanded[node.Key] = node.IsExpanded;
        rows.Follow(node, () =>
        {
            List<BranchNode> below = [];
            foreach (BranchNode child in node.Children)
            {
                Flatten(child, below, SearchText.Trim().Length > 0);
            }
            return below;
        });
        list.SelectedItem = node;
    }

    /// <summary>A double-click or Enter: a group opens or closes, a branch or HEAD filters the log to it.</summary>
    public void Activate(BranchNode node)
    {
        if (node.IsGroup)
        {
            Toggle(node);
        }
        else if (node.Kind == BranchNodeKind.Head)
        {
            FilterRequested?.Invoke(this, null);
        }
        else if (node.Branch is { } branch)
        {
            FilterRequested?.Invoke(this, branch);
        }
        else if (node.Worktree?.Branch is { } checkedOut && Branches.FirstOrDefault(b => b.Ref.FullName == checkedOut) is { } its)
        {
            FilterRequested?.Invoke(this, its);
        }
    }

    /// <summary>Mark/Unmark As Favorite.</summary>
    public void ToggleFavorite(BranchInfo branch)
    {
        string full = branch.Ref.FullName;
        bool predefined = GitBranchesState.Predefined.Contains(full);
        bool now = IsFavorite(branch);
        Favorites = predefined
            ? Favorites with { NotFavorites = now ? [.. Favorites.NotFavorites, full] : [.. Favorites.NotFavorites.Where(f => f != full)] }
            : Favorites with { Favorites = now ? [.. Favorites.Favorites.Where(f => f != full)] : [.. Favorites.Favorites, full] };
        FavoritesChanged?.Invoke(this, Favorites);
        string? chosen = Selected?.Key;
        Show();
        list.SelectedItem = rows.FirstOrDefault(r => r.Key == chosen);
    }

    public bool IsFavorite(BranchInfo branch) => Favorites.Holds(branch);

    /// <summary>Builds the tree from the branches read and lists the rows the groups and the search leave; a folder in no
    /// repository has no HEAD or groups to list.</summary>
    private void Show()
    {
        string? chosen = Selected?.Key;
        TypedWords text = TypedWords.Of(SearchText);
        bool Keep(BranchInfo b) => BranchLists.Finds(SearchText, b.Name);
        if (vcs.Repository is null)
        {
            roots = [];
            rows.Show([]);
            UpdateTools();
            return;
        }
        List<BranchNode> made = [new BranchNode(BranchNodeKind.Head, "HEAD (Current Branch)", "head", 0, said: ToolWindowWords.HeadNode)];
        BranchNode local = Group(BranchNodeKind.Group, "Local", "local", 0, true, ToolWindowWords.LocalGroup);
        Fill(local, [.. Branches.Where(b => b.Kind == RefKind.Local && Keep(b)).Select(b => (b, b.Name))], 1);
        BranchNode remote = Group(BranchNodeKind.Group, "Remote", "remote", 0, true, ToolWindowWords.RemoteGroup);
        List<BranchInfo> remoteBranches = [.. Branches.Where(b => b.Kind == RefKind.Remote && Keep(b))];
        foreach (IGrouping<string, BranchInfo> byRemote in remoteBranches.GroupBy(RemoteOf).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            if (byRemote.Key.Length == 0)
            {
                // Of no remote, as git svn names one with no prefix: by its whole name.
                Fill(remote, [.. byRemote.Select(b => (b, b.Name))], 1);
                continue;
            }
            BranchNode node = Group(BranchNodeKind.Remote, byRemote.Key, $"remote/{byRemote.Key}", 1, true);
            Fill(node, [.. byRemote.Select(b => (b, b.Name[(byRemote.Key.Length + 1)..]))], 2);
            remote.Children.Add(node);
        }
        // A remote not fetched yet, or with no branches, is listed too, so its menu is there to fetch or change it.
        foreach (string bare in Remotes.Where(r => text.IsEmpty && remote.Children.All(c => c.Title != r)))
        {
            remote.Children.Add(Group(BranchNodeKind.Remote, bare, $"remote/{bare}", 1, true));
        }
        Sort(remote.Children);
        BranchNode tags = Group(BranchNodeKind.Group, "Tags", "tags", 0, false, ToolWindowWords.TagsGroup);
        Fill(tags, [.. Branches.Where(b => b.Kind == RefKind.Tag && Keep(b)).Select(b => (b, b.Name))], 1);
        BranchNode worktrees = Group(BranchNodeKind.Group, "Worktrees", "worktrees", 0, Worktrees.Count > 1, ToolWindowWords.WorktreesGroup);
        worktrees.Children.AddRange(Worktrees
            .Where(w => text.Fit(w.Name, w.BranchName) || BranchLists.Finds(SearchText, w.Name) || (w.BranchName is { } checkedOut && BranchLists.Finds(SearchText, checkedOut)))
            .Select(w => new BranchNode(BranchNodeKind.Worktree, w.Name, $"worktree/{w.Folder}", 1, worktree: w, said: Named(w, Worktrees)) { Removal = vcs.RemovalOf(w) }));
        foreach (BranchNode group in (BranchNode[])[local, remote, tags, worktrees])
        {
            if (group.Children.Count > 0 || (text.IsEmpty && (group == local || group == remote || group == worktrees)))
            {
                made.Add(group);
            }
        }
        roots = made;
        List<BranchNode> shown = [];
        foreach (BranchNode root in roots)
        {
            Flatten(root, shown, !text.IsEmpty);
        }
        listing = true;
        try
        {
            rows.Show(shown);
            list.SelectedItem = rows.FirstOrDefault(r => r.Key == chosen);
        }
        finally
        {
            listing = false;
        }
        UpdateTools();
    }

    private BranchNode Group(BranchNodeKind kind, string title, string key, int depth, bool open, Words? said = null)
    {
        BranchNode node = new(kind, title, key, depth, said: said) { IsExpanded = expanded.GetValueOrDefault(key, open) };
        return node;
    }

    /// <summary>A group's branches under it, those named alike in folders (Group by Directory).</summary>
    private void Fill(BranchNode group, IReadOnlyList<(BranchInfo Branch, string Path)> branches, int depth)
    {
        foreach (IGrouping<string, (BranchInfo Branch, string Path)> folder in branches.Where(b => b.Path.Contains('/')).GroupBy(b => b.Path[..b.Path.IndexOf('/')]))
        {
            BranchNode node = Group(BranchNodeKind.Folder, folder.Key, $"{group.Key}/{folder.Key}/", depth, true);
            Fill(node, [.. folder.Select(b => (b.Branch, b.Path[(folder.Key.Length + 1)..]))], depth + 1);
            group.Children.Add(node);
        }
        foreach ((BranchInfo branch, string path) in branches.Where(b => !b.Path.Contains('/')))
        {
            group.Children.Add(new BranchNode(BranchNodeKind.Ref, path, branch.Ref.FullName, depth, branch) { IsFavorite = IsFavorite(branch) });
        }
        Sort(group.Children);
    }

    /// <summary>The order: the current branch, favourites, folders holding favourites, other folders, then the rest, each
    /// by name.</summary>
    private static void Sort(List<BranchNode> nodes) =>
        nodes.Sort((a, b) => Weight(a) != Weight(b) ? Weight(a).CompareTo(Weight(b)) : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));

    private static int Weight(BranchNode node) => node switch
    {
        { Branch.IsCurrent: true } => 0,
        { Kind: BranchNodeKind.Ref, IsFavorite: true } => 1,
        { IsGroup: true, HasFavorites: true } => 2,
        { IsGroup: true } => 3,
        _ => 4,
    };

    private static void Flatten(BranchNode node, List<BranchNode> into, bool searching)
    {
        into.Add(node);
        if (node.IsGroup && (node.IsExpanded || searching))
        {
            foreach (BranchNode child in node.Children)
            {
                Flatten(child, into, searching);
            }
        }
    }

    private string RemoteOf(BranchInfo branch) => VcsController.RemoteOf(branch, Remotes);

    private static BranchNode? Find(IEnumerable<BranchNode> nodes, Func<BranchNode, bool> match)
    {
        foreach (BranchNode node in nodes)
        {
            if (match(node))
            {
                return node;
            }
            if (Find(node.Children, match) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    /// <summary>The groups that hold a row, outermost first.</summary>
    private static IEnumerable<BranchNode> Path(IEnumerable<BranchNode> nodes, BranchNode target)
    {
        foreach (BranchNode node in nodes)
        {
            if (node == target)
            {
                return [];
            }
            if (Find(node.Children, n => n == target) is not null)
            {
                return [node, .. Path(node.Children, target)];
            }
        }
        return [];
    }

    /// <summary>Asks for what a button does to the chosen branch or tag, where <paramref name="whyNot"/> lets it.</summary>
    private void Request(EventHandler<BranchInfo>? requested, Func<BranchInfo?, Words?> whyNot)
    {
        if (Selected?.Branch is { } branch && whyNot(branch) is null)
        {
            requested?.Invoke(this, branch);
        }
    }

    /// <summary>Delete, by its button and its keys, of whatever row is chosen: what the row's own menu calls Delete of a branch or
    /// tag, Remove… of a worktree or a remote, each with its question; said where it can't be.</summary>
    private void RemoveChosen()
    {
        if (WhyNotRemoveChosen() is { } refused)
        {
            vcs.Refuse(refused);
        }
        else if (Selected is { Worktree: { } worktree })
        {
            RemoveWorktreeRequested?.Invoke(this, worktree);
        }
        else if (Selected is { Kind: BranchNodeKind.Remote } remote)
        {
            RemoveRemoteRequested?.Invoke(this, remote.Title);
        }
        else
        {
            Request(DeleteRequested, WhyNotDelete);
        }
    }

    /// <summary>Why Delete can't act on the row chosen; null where it does.</summary>
    private Words? WhyNotRemoveChosen() => Selected switch
    {
        { Worktree: { } worktree } => WhyNotRemove(worktree),
        { Kind: BranchNodeKind.Remote } => null,
        var other => WhyNotDelete(other?.Branch),
    };

    /// <summary>Each button greyed where the row chosen gives it nothing to act on, saying why; its menu and keys agree.</summary>
    private void UpdateTools()
    {
        BranchInfo? chosen = Selected?.Branch;
        ToolButtons.Grey(newBranch, WhyNotFrom(chosen));
        ToolButtons.Grey(update, WhyNotUpdate(chosen));
        ToolButtons.Grey(delete, WhyNotRemoveChosen());
        ToolButtons.Grey(favorite, WhyNotFavorite(chosen));
        ToolButtons.Grey(navigate, WhyNotFrom(chosen));
    }

    /// <summary>Why New Branch… and Navigate can't act: HEAD, a group or no row is chosen, which names no commit of its own.</summary>
    private static Words? WhyNotFrom(BranchInfo? branch) => branch is null ? Refusals.NoRefChosen : null;

    /// <summary>Why Update Selected can't act: it brings a local branch up to the remote's branch it tracks, as
    /// <see cref="VcsController.UpdateBranchAsync"/> does, and nothing else, where a remote can be reached.</summary>
    private Words? WhyNotUpdate(BranchInfo? branch) => branch switch
    {
        { Kind: RefKind.Local, Upstream: null } => Refusals.Untracked(branch.Name),
        { Kind: RefKind.Local, UpstreamGone: true, Upstream: { } gone } => ToolWindowWords.UpstreamGone(gone),
        { Kind: RefKind.Local } => vcs.WhyNotRemote,
        { Kind: RefKind.Remote } => Refusals.FetchedNotUpdated(branch.Name),
        _ => Refusals.NoLocalBranchChosen,
    };

    /// <summary>Why Delete can't act: git deletes no branch while it is checked out, and a remote's only where it has a remote
    /// and that can be reached.</summary>
    private Words? WhyNotDelete(BranchInfo? branch) => branch switch
    {
        null => Refusals.NoRefChosen,
        { IsCurrent: true } => Refusals.CheckedOut(branch.Name),
        { CheckedOutElsewhere: { } worktree } => Refusals.InWorktree(branch.Name, worktree),
        { Kind: RefKind.Remote } => VcsController.IsOfNoRemote(branch) ? Refusals.DeletedNowhere(branch.Name) : vcs.WhyNotRemote,
        _ => null,
    };

    /// <summary>Why Mark/Unmark As Favorite can't act: a tag is never a favourite (<see cref="GitBranchesState.Holds"/>).</summary>
    private static Words? WhyNotFavorite(BranchInfo? branch) => branch is { Kind: not RefKind.Tag } ? null : Refusals.NoBranchChosen;

    /// <summary>Rider's keys here, beside the tree's (<see cref="TreeKeys"/>, whose Remove keys delete the branch chosen, as
    /// every list's do): F2 or Shift+F6 renames a local branch on the Mac (Rename's Ctrl+R, R elsewhere, which the window
    /// routes here). New Branch's keys are the window's action, which makes the branch from the one chosen here.</summary>
    private bool Take(KeyEventArgs e)
    {
        if (!OperatingSystem.IsMacOS() || Selected?.Branch is not { Kind: RefKind.Local } local
            || !(e.Key == Key.F2 && e.KeyModifiers == KeyModifiers.None || e.Key == Key.F6 && e.KeyModifiers == KeyModifiers.Shift))
        {
            return false;
        }
        RenameRequested?.Invoke(this, local);
        return true;
    }

    /// <summary>What a row says muted after its name: where a local branch pushes and the worktree that has it checked out;
    /// what a worktree has checked out and whether this window shows it, it is locked or its folder is gone.</summary>
    private Words? Detail(BranchNode node)
    {
        if (node.Worktree is { } worktree)
        {
            return ((Words?[])[CheckedOut(worktree), vcs.Shows(worktree) ? ToolWindowWords.ThisWindow : null, worktree.Locked is not null ? ToolWindowWords.Locked : null,
                worktree.Gone is not null ? ToolWindowWords.FolderGone : null, WorktreesPopup.Removing(node.Removal)]).OfType<Words>().Aggregate(Clauses.Beside);
        }
        return node.Branch is { } branch ? BranchLists.Beside(branch, Worktrees) : null;
    }

    /// <summary>A row for whichever group, branch or tag the list hands its container: a group's chevron, a branch's or
    /// tag's mark (a favourite's star; the current branch's in the chosen mark's colour, which reads on every ground a row
    /// stands on, the chosen row's too), its name, where a local branch pushes, and a tag where that is gone.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<BranchNode>(Toggle);
        RowIcon mark = new() { Margin = new Thickness(0, 0, Gaps.Small, 0) };
        TextBlock name = new() { VerticalAlignment = VerticalAlignment.Center };
        // Where it pushes and pulls, muted after its name.
        TextBlock tracked = new() { Classes = { StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        tracked.Classes.Add(StyleClasses.Muted);
        // Before what it tracks, which gives way to it.
        Border gone = Tags.Said(ToolWindowWords.UpstreamGoneTag, TokenKeys.Vcs_RefText, TokenKeys.Vcs_Ref);
        gone.Margin = new Thickness(Gaps.Normal, 0, 0, 0);
        ShrinkingRow.SetKeepsWidth(gone, true);
        ShrinkingRow row = new() { Height = ListRow.Height, Children = { chevron, mark, name, gone, tracked } };
        return row.Showing<BranchNode>(node =>
        {
            row.Margin = ListRow.Indent(node.Depth);
            chevron.Expands = node.IsGroup;
            chevron.IsOpen = node.IsExpanded;
            mark.IsVisible = node.Kind is BranchNodeKind.Ref or BranchNodeKind.Head or BranchNodeKind.Worktree;
            mark.DataKey = node.Kind is BranchNodeKind.Worktree ? IconKeys.Explorer : node.Branch?.Kind == RefKind.Tag ? IconKeys.Label : node.IsFavorite ? IconKeys.StarFilled
                : node.Branch?.Kind == RefKind.Remote ? IconKeys.Remote : IconKeys.Branch;
            mark.ForegroundKey = node.IsFavorite ? TokenKeys.Vcs_Favorite
                : node.Branch?.IsCurrent == true || node.Kind == BranchNodeKind.Head || node.Worktree is { } shown && vcs.Shows(shown) ? TokenKeys.ChosenMark : null;
            ShownWords.Set(name, TextBlock.TextProperty, node.Said);
            name.Classes.Set(StyleClasses.Strong, node.Kind is BranchNodeKind.Group);
            Words? detail = Detail(node);
            ShownWords.Set(tracked, TextBlock.TextProperty, detail);
            tracked.IsVisible = detail is not null;
            gone.IsVisible = node.Branch?.UpstreamGone == true;
            ShownWords.Set(row, ToolTip.TipProperty, node.Branch is { UpstreamGone: true, Upstream: { } was } ? ToolWindowWords.UpstreamGone(was) : node.Removal?.Stayed);
        });
    }
}
