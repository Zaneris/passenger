using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Rendering;
using Avalonia.VisualTree;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.ToolWindows;

/// <summary>The Git window's Log: every branch's commits newest first beside the graph that joins them, each with its
/// branches and tags, author and date, narrowed by text or hash; the chosen commit's files and its message beside the
/// list, HEAD's commit chosen as it opens. A double-click on a file shows what the commit did to it. Given a
/// <see cref="HistoryScope"/> it is a Show History tab: the commits from HEAD that changed a file (under each name it had),
/// a folder or some lines, each listing what it did there; for a file or lines, a double-click or Enter on a commit shows
/// what it did to the file. The Log has the branches panel at its left, a branch chosen there filtering it to that
/// branch's commits (its Branch filter, cleared by its x); given a <see cref="LogRange"/> it lists the commits of one
/// branch another lacks (Compare with Current).</summary>
public sealed class GitLogView : DockPanel, IOwnKeys
{
    private const double LaneWidth = 12;

    // Keep subjects aligned through small forks without reserving the widest merge for the whole log.
    private const int MinimumLanes = 4;

    /// <summary>The least a commit's subject narrows to, its first few letters, once its ref's label is at its least.</summary>
    private const double SubjectLeast = 48;

    /// <summary>The room a subject keeps, about 24 characters, while the author column can go or its label narrow: the
    /// author shows only where every row keeps this much of its subject beside its label at its least.</summary>
    private const double SubjectReadable = 160;

    /// <summary>The widest a ref's label and its "+N" stand, their gap in it.</summary>
    private const double TagsMost = 180;

    /// <summary>The names of seven characters or so a ref's label keeps whole at its least.</summary>
    private static readonly string[] ShortRefs = ["develop", "release", "master"];

    // Include both margins. The date column's until a row has measured it (dateColumn).
    private const double DateColumnWidth = 136;
    private const double NarrowAuthorWidth = 120;
    private const double WideAuthorWidth = 168;

    /// <summary>The lanes every row's graph keeps, as many as the rows listed need up to <see cref="MinimumLanes"/>: set as
    /// they are listed, so a linear history's subjects, or a filter's, start beside its one lane.</summary>
    private int keptLanes = 1;

    /// <summary>The author column's width, its margins in it: the widest author of the rows listed, between
    /// <see cref="NarrowAuthorWidth"/> and <see cref="WideAuthorWidth"/>, measured once they are listed as a row first shows.</summary>
    private double? authorColumn;

    /// <summary>What the rows listed need beside the author and date columns, by the lanes their graphs keep: the most any
    /// of them needs for its subject up to <see cref="SubjectReadable"/> and its ref's label at its least. Measured once
    /// they are listed, as a row first shows in the window.</summary>
    private Dictionary<int, double>? rowNeeds;

    /// <summary>What a ref's label keeps of a longer name's end at its least, in digits: an issue's number, half of it where
    /// the author column takes the room.</summary>
    private const string EndKept = "0000";

    private const string EndKeptBesideAuthor = "00";

    /// <summary>The least each ref's label the rows show narrows to (<see cref="LeastOf"/>), beside the author column and
    /// without it, by its name, measured as a label draws.</summary>
    private readonly Dictionary<string, (double BesideAuthor, double Alone)> labelLeasts = new(StringComparer.Ordinal);

    /// <summary>The date column's width, its margins in it: a full date and time as the rows' words write one, measured once
    /// as a row first shows, so it takes that room even while the log shows only today.</summary>
    private double? dateColumn;
    private const double RowHeight = ListRow.Height;

    private VcsController vcs;
    private IReadOnlyList<GraphRow> rows = [];
    private readonly Dictionary<string, int> sectionWidths = new(StringComparer.Ordinal);
    private readonly ListBox list;
    private readonly ChangedFileList files;
    private readonly TextBox details;
    private readonly TextBox filter;
    private readonly EmptyState placeholder;

    /// <summary>The chosen commit's files and message, and what stands in their place while no commit is chosen.</summary>
    private readonly Grid chosen;
    private readonly EmptyState noCommit = new(ToolWindowWords.ChooseCommitToSee) { IsVisible = false };

    /// <summary>The commit HEAD named as the Log last chose it, which it chooses again where HEAD moves while the person has
    /// chosen no other (<see cref="ChooseHead"/>).</summary>
    private string? chosenHead;

    /// <summary>The commit HEAD names as the log was last read, whose dot the graph rings; null where none is known.</summary>
    private string? head;
    private readonly FilterChip branchFilter;
    private readonly EventHandler onHistoryChanged;
    private readonly EventHandler onSignatures;

    /// <summary>Raised when signatures the rows asked for have been read, for the rows shown to mark them, and as their words
    /// are written in another face or language, to measure their columns again.</summary>
    private event EventHandler? RowsFollow;
    private IReadOnlyList<GraphRow> all = [];

    /// <summary>The commits listed that HEAD's history holds, as last read, on which Cherry-Pick is greyed.</summary>
    private IReadOnlySet<string> onHead = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>A history's commits' changes there, by hash.</summary>
    private Dictionary<string, IReadOnlyList<FileChange>> changes = [];
    private bool stale = true;
    private int loads;

    /// <summary>The newest read of the history (<see cref="LoadAsync"/>): done once it has landed, or a newer one overtook it.</summary>
    private Task reading = Task.CompletedTask;

    /// <summary>The branch filter the rows listed were read for.</summary>
    private string? readFor;

    /// <summary>What the next read of the history waits for once git has answered it (<see cref="HoldNextRead"/>).</summary>
    private (Task Until, TaskCompletionSource Answered)? readHeld;

    /// <summary>How many commits the Log reads: the newest <see cref="Git.LogLength"/>, more once a commit further down is
    /// asked for (a blame's), kept until another folder's working tree is followed.</summary>
    private int most = Git.LogLength;

    /// <summary>How many times the log has been read, which a save never adds to.</summary>
    public int Loads => loads;

    /// <summary>How many pens the graphs have made: one for each lane's colour when a theme gives other brushes, none for
    /// a line drawn.</summary>
    public static int PensMade { get; private set; }
    private int showing;

    /// <param name="scope">What Show History lists the commits of, or null for the Log of every branch.</param>
    /// <param name="range">The commits of one branch another lacks, for Compare with Current.</param>
    public GitLogView(VcsController git, HistoryScope? scope = null, LogRange? range = null)
    {
        vcs = git;
        Scope = scope;
        Range = range;
        list = new ListBox
        {
            Classes = { StyleClasses.Tree },
        };
        ReusedRows.Use(list, Row);
        list.SelectionChanged += (_, _) => IdeErrors.Observe(ShowCommitAsync());
        ListKeys.Act(list, new ListActs { Open = () => RequestFileDiff(), Copied = row => (row as GraphRow)?.Commit.Hash, CopyTitle = ToolWindowWords.CopyRevisionNumber });
        ListMenus.Attach(list, () => Selected is not { } commit ? [] :
        [
            .. ActionItem?.Invoke(AppActions.GitLogOtherEnd) is { } follow ? new Control[] { follow, new Separator() } : [],
            .. FileChangeOf(commit) is { } change ? new Control[]
            {
                ListMenus.Open(ActionTitles.ShowDiff, () => DiffRequested?.Invoke(this, (commit, change)), action: AppActions.ShowDiff),
                ListMenus.Item(ToolWindowWords.CompareWithLocal, () => CompareRequested?.Invoke(this, (Scope!.Path, commit, change))),
                new Separator(),
            } : [],
            .. Branches?.CheckoutsAt(commit.Hash) ?? [],
            ListMenus.Item(ToolWindowWords.CheckoutRevision, () => CheckoutRequested?.Invoke(this, commit)),
            ListMenus.Item(ActionTitles.NewBranch, () => NewBranchRequested?.Invoke(this, commit)),
            ListMenus.Item(ActionTitles.NewTag, () => NewTagRequested?.Invoke(this, commit)),
            new Separator(),
            ListMenus.Item(ToolWindowWords.CherryPick, () => CherryPickRequested?.Invoke(this, commit), onHead.Contains(commit.Hash) ? vcs.HasAlready(commit.Hash) : null),
            ListMenus.Item(ToolWindowWords.RevertCommit, () => RevertRequested?.Invoke(this, commit)),
            ListMenus.Item(ActionTitles.InteractiveRebase, () => InteractiveRebaseRequested?.Invoke(this, commit), vcs.WhyNotInteractiveRebase),
            ListMenus.Sub(ToolWindowWords.ResetToHere,
                ListMenus.Item(ToolWindowWords.ResetSoft, () => ResetRequested?.Invoke(this, (commit, ResetMode.Soft))),
                ListMenus.Item(ToolWindowWords.ResetMixed, () => ResetRequested?.Invoke(this, (commit, ResetMode.Mixed))),
                ListMenus.Item(ToolWindowWords.ResetHard, () => ResetRequested?.Invoke(this, (commit, ResetMode.Hard)))),
        ]);
        // A commit's file offers what the Commit window's changed files do.
        files = new ChangedFileList(() => vcs, change => Selected is not { } commit ? [] :
        [
            ListMenus.Item(ToolWindowWords.CompareWithLocal, () => CompareRequested?.Invoke(this, (change.Path, commit, change)), change.Kind is ChangeKind.Deleted ? Refusals.DeletedByCommit : null),
            ListMenus.Item(ToolWindowWords.GetFrom(commit.Short), () => GetRequested?.Invoke(this, (commit, change)), change.Kind is ChangeKind.Deleted ? Refusals.DeletedByCommit : null),
        ]);
        files.DiffRequested += (_, change) =>
        {
            if (Selected is { } commit)
            {
                DiffRequested?.Invoke(this, (commit, change));
            }
        };
        files.OpenRequested += (_, path) => OpenRequested?.Invoke(this, path);
        files.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        details = new TextBox
        {
            [ShownWords.NameProperty] = ToolWindowWords.CommitDetails,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(ListRow.TextStart, Gaps.Normal),
            Classes = { StyleClasses.Caption },
        };
        placeholder = new EmptyState();
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);

        filter = SearchBox.Finding(ToolWindowWords.FilterCommits);
        ShownWords.Set(filter, ToolTip.TipProperty, ToolWindowWords.FilterCommitsTip);
        TypedText.Hear(filter, Filter);
        Button refresh = ToolButtons.Of(AppActions.GitLogRefresh, IconKeys.Rerun, ActionTitles.GitLogRefresh, action => ActionRequested?.Invoke(this, action));
        // The Branch filter, shown while the log is filtered to a branch, its x showing every branch again.
        branchFilter = new FilterChip(ToolWindowWords.ClearBranchFilter) { Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        branchFilter.Cleared += (_, _) => FilterBranch(null, all: true);
        // Group By stands at the bar's end, over the files it groups.
        Border top = ToolBars.Top(ToolBars.Flow(filter, branchFilter, refresh, ToolFlow.Spring(), files.GroupBy.Button));
        ListFilter.Over(filter, list);

        chosen = new() { RowDefinitions = new RowDefinitions("*,1,*") };
        HairlineDivider between = new(GridResizeDirection.Rows) { [Grid.RowProperty] = 1 };
        Grid.SetRow(details, 2);
        chosen.Children.Add(files.List);
        chosen.Children.Add(between);
        chosen.Children.Add(details);
        PaneSplit split = new(new Panel { Children = { list, placeholder } }, new Panel { Children = { chosen, noCommit } }, "3*,1,2*");
        if (scope is null && range is null)
        {
            Branches = new BranchesPanel(vcs);
            Branches.FilterRequested += (_, branch) => FilterBranch(branch);
            Branches.NavigateRequested += (_, branch) => IdeErrors.Observe(SelectHashAsync(branch.Hash));
            // The log's bar over the log alone, so each list's filter stands over its own list, the branches' at their top.
            Children.Add(new PaneSplit(Branches, new DockPanel { Children = { top, split } }, "240,1,*", "*,1,3*") { FirstAside = true });
        }
        else
        {
            Children.Add(top);
            Children.Add(split);
        }

        onHistoryChanged = (_, _) =>
        {
            // Read again now when shown, else when it next is: a hidden window (or tab) is out of the visual tree.
            stale = true;
            if (VisualRoot is not null)
            {
                IdeErrors.Observe(LoadAsync());
            }
        };
        vcs.HistoryChanged += onHistoryChanged;
        // Once the rows' own words took the face or language: what follows a change here first would measure those before.
        Action remeasure = () => UiThread.Post(() =>
        {
            ForgetMeasures();
            RowsFollow?.Invoke(this, EventArgs.Empty);
        });
        Tokens.Follow(list, remeasure);
        ShownWords.Follow(list, remeasure);
        onSignatures = (_, _) => RowsFollow?.Invoke(this, EventArgs.Empty);
        vcs.Signatures.Landed += onSignatures;
        AttachedToVisualTree += (_, _) =>
        {
            if (stale)
            {
                IdeErrors.Observe(LoadAsync());
            }
        };
    }

    /// <summary>What the commits are of, or null for the Log of every branch.</summary>
    public HistoryScope? Scope { get; }

    /// <summary>The commits of one branch another lacks, for Compare with Current; null elsewhere.</summary>
    public LogRange? Range { get; }

    /// <summary>The Log's branches panel; null in a history or a comparison.</summary>
    public BranchesPanel? Branches { get; }

    /// <summary>The revision the Log is filtered to (refs/heads/feature, or HEAD), or null for every branch.</summary>
    public string? BranchFilter { get; private set; }

    /// <summary>The branch filter as the Log's toolbar shows it.</summary>
    public string? BranchFilterName { get; private set; }

    /// <summary>Update Branch Filter in Log: the Log lists a branch's commits alone (HEAD's for null), or every
    /// branch's again with <paramref name="all"/>.</summary>
    public void FilterBranch(BranchInfo? branch, bool all = false)
    {
        ShowBranchFilter(all ? (null, null) : branch is null ? ("HEAD", "HEAD") : (branch.Ref.FullName, branch.Name));
        IdeErrors.Observe(LoadAsync());
    }

    private void ShowBranchFilter((string? Revision, string? Name) filter)
    {
        (BranchFilter, BranchFilterName) = filter;
        branchFilter.Words = BranchFilter is null ? null : ToolWindowWords.BranchFiltered(BranchFilterName ?? string.Empty);
    }

    /// <summary>A history's tab closed: it stops following the history.</summary>
    public void Close()
    {
        vcs.HistoryChanged -= onHistoryChanged;
        vcs.Signatures.Landed -= onSignatures;
    }

    /// <summary>The Log follows another folder's working tree from now on, its session's in place of the last's: every
    /// branch again, read again when shown.</summary>
    public void Bind(VcsController next)
    {
        Close();
        vcs = next;
        vcs.HistoryChanged += onHistoryChanged;
        vcs.Signatures.Landed += onSignatures;
        Branches?.Bind(next);
        (BranchFilter, BranchFilterName) = (null, null);
        branchFilter.Words = null;
        most = Git.LogLength;
        onHistoryChanged(this, EventArgs.Empty);
    }

    /// <summary>A file of a commit whose change to show: the commit and the file.</summary>
    public event EventHandler<(CommitInfo Commit, FileChange File)>? DiffRequested;

    /// <summary>A file as a commit had it, to compare with the file as it is now (its path now first).</summary>
    public event EventHandler<(string Local, CommitInfo Commit, FileChange File)>? CompareRequested;

    /// <summary>A commit's file to open as it is now.</summary>
    public event EventHandler<string>? OpenRequested;

    /// <summary>A file to take a commit's version of, whole, as a comparison's takes a branch's.</summary>
    public event EventHandler<(CommitInfo Commit, FileChange File)>? GetRequested;

    /// <summary>One of the window's actions asked for by its button.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>A branch to make at a commit, its name to be asked for.</summary>
    public event EventHandler<CommitInfo>? NewBranchRequested;

    /// <summary>A commit to check out on its own, which the window asks of where changes are not yet committed.</summary>
    public event EventHandler<CommitInfo>? CheckoutRequested;

    /// <summary>The commits from one up to HEAD to plan an interactive rebase of.</summary>
    public event EventHandler<CommitInfo>? InteractiveRebaseRequested;

    /// <summary>A commit whose change to make again on the head, which the window asks of where changes not yet committed
    /// are in its way.</summary>
    public event EventHandler<CommitInfo>? CherryPickRequested;

    /// <summary>A commit to undo by a new one, which the window asks of where changes not yet committed are in its way.</summary>
    public event EventHandler<CommitInfo>? RevertRequested;

    /// <summary>A tag to make at a commit, asked for in the New Tag dialog.</summary>
    public event EventHandler<CommitInfo>? NewTagRequested;

    /// <summary>The current branch to move to a commit, in a mode (a hard reset to be agreed to first).</summary>
    public event EventHandler<(CommitInfo Commit, ResetMode Mode)>? ResetRequested;

    /// <summary>The rows listed, after the filter.</summary>
    public IReadOnlyList<GraphRow> Rows => rows;

    /// <summary>The chosen commit's files.</summary>
    public IReadOnlyList<FileChange> Files => files.Files;

    /// <summary>The list of the chosen commit's files.</summary>
    public ChangedFileList FileList => files;

    public CommitInfo? Selected => (list.SelectedItem as GraphRow)?.Commit;

    public string Details => details.Text ?? string.Empty;

    public string FilterText
    {
        get => filter.Text ?? string.Empty;
        set => filter.Text = value;
    }

    /// <summary>Chooses the commit with this hash, reading the log first if it has not been, and down to the commit when it
    /// is older than those read; a filter that hides it, the text's or a branch's whose history lacks it, shows it again.</summary>
    public async Task SelectHashAsync(string hash)
    {
        await ReachAsync(hash);
        if (!all.Any(r => r.Commit.Hash == hash) && BranchFilter is not null)
        {
            ShowBranchFilter((null, null));
            await ReachAsync(hash);
        }
        TypedText.Set(filter, string.Empty);
        Filter();
        ChooseHash(hash);
    }

    private bool ChooseHash(string hash)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].Commit.Hash == hash)
            {
                list.SelectedIndex = i;
                list.ScrollIntoView(i);
                return true;
            }
        }
        return false;
    }

    /// <summary>Reads the log if it has not been, and down to the commit when it is older than those read.</summary>
    private async Task ReachAsync(string hash)
    {
        // Decided on the rows as the filter in force reads them: rows read for another filter, or before a read under way, are read again.
        if (!all.Any(r => r.Commit.Hash == hash) || readFor != BranchFilter || !reading.IsCompleted)
        {
            await LoadAsync();
        }
        while (!reading.IsCompleted)
        {
            await reading;
        }
        if (!all.Any(r => r.Commit.Hash == hash) && Scope is null && Range is null && vcs.Repository is { } repository
            && await repository.LogDepthAsync(hash, BranchFilter is { } branch ? [branch] : null) is int depth && depth > most)
        {
            most = depth;
            await LoadAsync();
        }
    }

    /// <summary>Chooses a commit, as a click on its row does.</summary>
    public void Select(CommitInfo commit) => list.SelectedItem = rows.FirstOrDefault(r => r.Commit.Hash == commit.Hash);

    /// <summary>An item of the commits' menu for an action, as the window's menus show it; null leaves it out.</summary>
    public Func<string, MenuItem?>? ActionItem { get; set; }

    /// <summary>The commits at the other ends of the chosen commit's lines the graph cuts short, where the arrows beside its
    /// row lead: to a parent below, or from a child above.</summary>
    public IReadOnlyList<string> OtherEnds
    {
        get
        {
            int at = list.SelectedIndex;
            if (at < 0 || at >= rows.Count)
            {
                return [];
            }
            GraphRow row = rows[at];
            List<string> ends = [.. row.Arrows.Where(a => a.FromDot).Select(a => a.To)];
            if (at + 1 < rows.Count)
            {
                // A line from this commit's dot ends under it in the arrow pointing on to its parent.
                ends.AddRange(rows[at + 1].Arrows.Where(a => a.Down && !a.FromDot && row.ParentLanes.Contains(a.Lane) && row.Below[a.Lane] is { Cut: true })
                    .Select(a => a.To));
            }
            if (at > 0)
            {
                // A line cut short begins again over this commit, in the arrow pointing back to its child.
                ends.AddRange(rows[at - 1].Arrows.Where(a => !a.Down && rows[at - 1].Below.ElementAtOrDefault(a.Lane)?.Hash == row.Commit.Hash)
                    .Select(a => a.To));
            }
            return ends;
        }
    }

    /// <summary>A commit the log has read, by its hash; null for one further down.</summary>
    public CommitInfo? Read(string hash) => all.FirstOrDefault(r => r.Commit.Hash == hash)?.Commit;

    /// <summary>Chooses the commit at another end of a line, as a click on its arrow does.</summary>
    public void GoToOtherEnd(string hash) => GoTo(hash);

    /// <summary>Reads the history again.</summary>
    public Task LoadAsync() => reading = ReadAsync();

    /// <summary>Holds the next read of the history, once git has answered it, from landing until <paramref name="until"/>
    /// ends, for a test of what the log does meanwhile: done once git has answered.</summary>
    public Task HoldNextRead(Task until)
    {
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readHeld = (until, answered);
        return answered.Task;
    }

    private async Task ReadAsync()
    {
        int load = ++loads;
        stale = false;
        Git? repository = vcs.Repository;
        if (Branches is not null)
        {
            await Branches.LoadAsync();
            if (BranchFilter is { } filtered && filtered != "HEAD" && !Branches.Branches.Any(b => b.Ref.FullName == filtered))
            {
                // The branch filtered to is gone (deleted, renamed): every branch again.
                (BranchFilter, BranchFilterName) = (null, null);
                branchFilter.Words = null;
            }
        }
        IReadOnlyList<HistoryCommit> history = [];
        string? filterRead = BranchFilter;
        IReadOnlyList<CommitInfo> commits = [];
        Words? unread = null;
        try
        {
            history = repository is null || Scope is null ? [] : await repository.HistoryAsync(Scope);
            commits = repository is null ? []
                : Scope is not null ? [.. history.Select(h => h.Commit)]
                : Range is { } range ? await repository.LogAsync(revisions: [$"{range.FromRef}..{range.ToRef}"])
                : BranchFilter is { } branch ? await repository.LogAsync(most, [branch])
                : await repository.LogAsync(most);
        }
        catch (GitUnreadException failed)
        {
            unread = ToolWindowWords.GitCouldNotRead(failed.Why);
        }
        IReadOnlySet<string> headHas = repository is null ? new HashSet<string>(StringComparer.Ordinal) : await repository.OnHeadAsync([.. commits.Select(c => c.Hash)]);
        if (readHeld is { } held)
        {
            readHeld = null;
            held.Answered.SetResult();
            await held.Until;
        }
        IReadOnlyList<GraphRow> laid = await BackgroundWork.Run(() => Layout(commits, onlyListed: Range is not null));
        if (load != loads)
        {
            return;
        }
        changes = history.ToDictionary(h => h.Commit.Hash, h => h.Changes);
        all = laid;
        head = Branches?.Branches.FirstOrDefault(b => b.IsCurrent)?.Hash ?? all.FirstOrDefault(r => r.Commit.Refs.Contains("HEAD"))?.Commit.Hash;
        onHead = headHas;
        readFor = filterRead;
        Filter();
        string name = Scope is null ? string.Empty : Path.GetFileName(Path.TrimEndingDirectorySeparator(Scope.Path));
        placeholder.SayNone(Range is { } compared ? ToolWindowWords.ContainsAll(compared.From, compared.To)
            : Scope is null ? ToolWindowWords.NoCommitsYet
            : Scope.IsLines ? ToolWindowWords.NoCommitChangedLines(name)
            : ToolWindowWords.NoHistoryOf(name), repository is null ? vcs.NoRepository : unread);
        bool creates = repository is null && Scope is null && Range is null && vcs.WhyNotCreate is null;
        placeholder.Offer(creates ? AppActions.CreateRepository : null, ActionTitles.CreateRepository);
        placeholder.IsVisible = rows.Count == 0;
        if (Scope is not null && list.SelectedIndex < 0 && rows.Count > 0)
        {
            list.SelectedIndex = 0;
        }
        ChooseHead();
        SayWhyNoCommit();
    }

    /// <summary>The Log chooses the commit HEAD names (the current branch's tip, or where a detached HEAD stands) as it is
    /// first read, so its files and message show where the working tree stands, and again as HEAD moves (a commit, a
    /// checkout) while the person has chosen no other commit; a commit the person chose stays chosen.</summary>
    private void ChooseHead()
    {
        if (Scope is not null || Range is not null || (Selected is { } now && now.Hash != chosenHead))
        {
            return;
        }
        if (rows.FirstOrDefault(r => r.Commit.Hash == head) is not { } row)
        {
            return;
        }
        bool moved = head != chosenHead;
        chosenHead = head;
        list.SelectedIndex = IndexOf(rows, row);
        if (moved)
        {
            list.ScrollIntoView(list.SelectedIndex);
        }
    }

    /// <summary>Says a commit is to be chosen, in place of its files and message, while none is and there are commits.</summary>
    private void SayWhyNoCommit()
    {
        noCommit.IsVisible = Selected is null && rows.Count > 0;
        chosen.IsVisible = !noCommit.IsVisible;
    }

    /// <summary>Gives the commits the keys on the chosen one, the first chosen where none is, as a click on it does.</summary>
    public void FocusRows() => ListKeys.Hold(list, chooseFirst: true);

    /// <summary>The file a file's or some lines' history follows, as a commit had it; null in the Log or a folder's
    /// history, whose commits change many.</summary>
    private FileChange? FileChangeOf(CommitInfo commit) =>
        Scope is { IsFolder: false } && changes.TryGetValue(commit.Hash, out IReadOnlyList<FileChange>? made) && made.Count == 1 ? made[0] : null;

    /// <summary>A double-click or Enter on a commit of a file's history: what it did to the file. False elsewhere.</summary>
    private bool RequestFileDiff()
    {
        if (Selected is not { } commit || FileChangeOf(commit) is not { } change)
        {
            return false;
        }
        DiffRequested?.Invoke(this, (commit, change));
        return true;
    }

    private IReadOnlyList<GraphRow> Layout(IReadOnlyList<CommitInfo> commits, bool onlyListed) =>
        Scope is null ? CommitGraph.Layout(commits, onlyListed, Graph.ColourCount) : CommitGraph.Line(commits);

    /// <summary>Lists the rows the filter keeps, the chosen commit kept chosen while it is still listed.</summary>
    private void Filter()
    {
        TypedWords typed = TypedWords.Of(FilterText);
        string? chosen = Selected?.Hash;
        rows = all;
        if (!typed.IsEmpty)
        {
            // An arrow on a row can belong to a neighbouring commit the filter hid.
            CommitInfo[] matches = [.. all
                .Select(row => row.Commit)
                .Where(commit => typed.Words.All(word => commit.Hash.StartsWith(word, StringComparison.OrdinalIgnoreCase)
                    || TypedWords.Holds(commit.Subject, word) || TypedWords.Holds(commit.Author, word) || commit.Refs.Any(r => TypedWords.Holds(r, word))))];
            rows = Layout(matches, onlyListed: true);
        }
        keptLanes = Math.Clamp(rows.Count == 0 ? 1 : rows.Max(r => r.Width), 1, MinimumLanes);
        ForgetMeasures();
        MeasureSections();
        list.ItemsSource = rows;
        if (chosen is not null && rows.FirstOrDefault(r => r.Commit.Hash == chosen) is { } again)
        {
            list.SelectedIndex = IndexOf(rows, again);
        }
    }

    /// <summary>Lets go of how wide the rows' words are, measured again as a row next fits itself.</summary>
    private void ForgetMeasures()
    {
        (authorColumn, rowNeeds, dateColumn) = (null, null, null);
        labelLeasts.Clear();
    }

    /// <summary>Rows sharing outer lanes must agree on their spacing where they meet. Once only the
    /// fixed lanes cross between rows, a wide merge no longer needs to squeeze the next section.</summary>
    private void MeasureSections()
    {
        sectionWidths.Clear();
        for (int start = 0; start < rows.Count;)
        {
            int widest = rows[start].Width;
            int end = start + 1;
            while (end < rows.Count && rows[end].Above.Count > keptLanes)
            {
                widest = Math.Max(widest, rows[end].Width);
                end++;
            }

            for (int i = start; i < end; i++)
            {
                if (rows[i].Width > keptLanes && rows[i].Width < widest)
                {
                    sectionWidths.Add(rows[i].Commit.Hash, widest);
                }
            }
            start = end;
        }
    }

    private static int IndexOf(IReadOnlyList<GraphRow> list, GraphRow row)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], row))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>Shows the chosen commit's files and message; when the choice moves (or the log is read again) while
    /// they are read, only the newest reading lands.</summary>
    private async Task ShowCommitAsync()
    {
        int reading = ++showing;
        SayWhyNoCommit();
        if (Selected is not { } commit || vcs.Repository is not { } repository)
        {
            files.Show([], _ => null);
            ShownWords.Set(details, TextBox.TextProperty, null);
            return;
        }
        // A history's commit lists what it did there, which the history read with it.
        IReadOnlyList<FileChange> changed;
        string message;
        try
        {
            changed = Scope is not null && changes.TryGetValue(commit.Hash, out IReadOnlyList<FileChange>? there)
                ? there
                : await repository.CommitFilesAsync(commit);
            message = await repository.MessageAsync(commit.Hash);
        }
        catch (GitUnreadException unread)
        {
            if (reading == showing)
            {
                files.Show([], _ => null);
                ShownWords.Set(details, TextBox.TextProperty, ToolWindowWords.GitCouldNotRead(unread.Why));
            }
            return;
        }
        CommitSignature? signature = (await vcs.Signatures.ReadAsync(repository, [commit.Hash])).GetValueOrDefault(commit.Hash);
        if (reading != showing)
        {
            return;
        }
        files.Show(changed, file => FileVersions.In(commit, file));
        string refs = commit.Refs.Count > 0 ? $"\n{string.Join(", ", Ranked(commit.Refs))}" : string.Empty;
        Words written = Clauses.Below(Words.Verbatim($"{message}\n\n{commit.Hash}{refs}\n{commit.Author} <{commit.Email}>"), Moments.Words(commit.Time, MomentParts.Long));
        ShownWords.Set(details, TextBox.TextProperty, signature is null ? written : Clauses.Below(written, signature.Said));
    }

    /// <summary>Show Diff's keys, as the log's list of a commit's files takes them (<see cref="ChangedFileList.TakesKey"/>).</summary>
    public bool TakesKey(KeyEventArgs e) => files.TakesKey(e);

    /// <summary>A recycled log row. The graph and subject come first, with one label for all the commit's refs
    /// beside the author and date.</summary>
    private Control Row()
    {
        Graph graph = new(GoTo, ArrowTip) { Height = RowHeight };

        DockPanel subject = new() { VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        ShownCommit commit = new();
        TextBlock then = new()
        {
            Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, 0),
            [DockProperty] = Dock.Right, MaxWidth = 280,
        };
        TextBlock words = commit.Subject;
        RowIcon mark = new() { [DockProperty] = Dock.Right, IsVisible = false, Margin = new Thickness(Gaps.Small, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        string? marked = null;
        subject.Children.Add(mark);
        subject.Children.Add(then);
        subject.Children.Add(words);
        ShrinkingRow.SetLeast(subject, SubjectLeast);
        ShrinkingRow.SetReadable(subject, SubjectReadable);

        RefWords named = new();
        Border label = Tags.Around(named, TokenKeys.Vcs_RefText, TokenKeys.Vcs_Ref);
        RefLabel said = default;
        RowIcon kind = Tags.Mark(label, IconKeys.Remote, TokenKeys.Vcs_RefText);
        Border more = Tags.Of(null, TokenKeys.Vcs_RefText, TokenKeys.Vcs_Ref);
        ShrinkingRow.SetKeepsWidth(more, true);
        ShrinkingRow tags = new()
        {
            Spacing = Gaps.Small,
            Margin = new Thickness(Gaps.Normal, 0, 0, 0),
            MaxWidth = TagsMost,
            Children = { label, more },
        };
        // Whole while the subject narrows; then the label narrows to its least; with no room for that both go.
        ShrinkingRow.SetAtEnd(tags, true);
        ShrinkingRow.SetKeepsWidth(tags, true);
        ShrinkingRow.SetGoesWhole(tags, true);
        // A name cut short of its room leaves the rest to the subject.
        ShrinkingRow.SetHandsBack(label, true);
        ShrinkingRow.SetHandsBack(tags, true);

        // Sized once per read, never from the pane, so scrolling a long name out of view leaves the columns in place.
        TextBlock author = commit.Author;
        ColumnCell authorSlot = new() { Child = author, MaxWidth = NarrowAuthorWidth };
        ShrinkingRow.SetAtEnd(authorSlot, true);
        ShrinkingRow.SetKeepsWidth(authorSlot, true);
        TextBlock date = commit.Date;
        ColumnCell dateSlot = new() { Child = date, MaxWidth = DateColumnWidth };
        ShrinkingRow.SetKeepsWidth(dateSlot, true);
        ShrinkingRow line = new()
        {
            Height = RowHeight,
            Children = { graph, subject, tags, authorSlot, dateSlot },
        };
        line.SizeChanged += (_, e) =>
        {
            Fit();
            graph.Fit(e.NewSize.Width);
        };
        EventHandler follow = (_, _) =>
        {
            Mark();
            Fit();
        };
        // A row is styled only in the window, its words' face and a tag's padding with it: what it measures waits for that.
        line.AttachedToVisualTree += (_, _) => Fit();
        line.AttachedToVisualTree += (_, _) => RowsFollow += follow;
        line.DetachedFromVisualTree += (_, _) => RowsFollow -= follow;
        return line.Showing<GraphRow>(row =>
        {
            // HEAD's branch stays named however narrow the log: its subject gives way, to nothing, before its label goes.
            bool atHead = row.Commit.Hash == head;
            ShrinkingRow.SetLeast(subject, atHead ? 0 : SubjectLeast);
            ShrinkingRow.SetGoesWhole(tags, !atHead);
            graph.Show(
                row,
                atHead,
                Math.Max(keptLanes, row.Width),
                sectionWidths.GetValueOrDefault(row.Commit.Hash, row.Width));
            graph.Fit(line.Bounds.Width);

            IReadOnlyList<string> refs = Ranked(row.Commit.Refs);
            tags.IsVisible = refs.Count > 0;
            if (tags.IsVisible)
            {
                said = Labelled(refs[0]);
                (named.Text, named.Drawn) = (said.Name, (said.Words, said.Shorter));
                (kind.IsVisible, kind.DataKey) = (said.Mark is not null, said.Mark);
                more.IsVisible = refs.Count > 1;
                ShownWords.Set(Tags.WordsOf(more), TextBlock.TextProperty, more.IsVisible ? Others(refs.Count - 1) : null);
                ShownWords.Set(tags, ToolTip.TipProperty, Words.Verbatim(string.Join("\n", refs)));
            }
            Fit();

            // Under another name then: the path the commit had the file at.
            string? moved = FileChangeOf(row.Commit) is { } change && change.Path != Scope!.Path && vcs.Repository is { } repository ? repository.Relative(change.Path) : null;
            then.IsVisible = moved is not null;
            then.Text = moved;
            commit.Show(row.Commit);
            marked = row.Commit.Hash;
            Mark();
        });

        // The columns the rows listed share, measured once a row is styled, and whether this row shows its author.
        void Fit()
        {
            if (line.IsAttachedToVisualTree())
            {
                authorColumn ??= AuthorColumn(author);
                dateColumn ??= DateColumn(date);
                rowNeeds ??= RowNeeds(words, label, more, tags);
            }
            authorSlot.MaxWidth = authorColumn ?? NarrowAuthorWidth;
            dateSlot.MaxWidth = dateColumn ?? DateColumnWidth;
            authorSlot.IsVisible = AuthorFits(line.Bounds.Width);
            if (line.IsAttachedToVisualTree() && said.Name is not null)
            {
                (double besideAuthor, double alone) = LeastOf(said, label);
                ShrinkingRow.SetLeast(label, authorSlot.IsVisible ? besideAuthor : alone);
            }
        }

        // The shown commit's signature where it has been read, else asked for; a commit unsigned has none.
        void Mark()
        {
            CommitSignature? signature = null;
            if (marked is not null && vcs.Repository is { } repository && !vcs.Signatures.TryGet(repository, marked, out signature))
            {
                vcs.Signatures.Want(repository, marked);
            }
            mark.IsVisible = signature is not null;
            (mark.DataKey, mark.ForegroundKey) = signature?.State switch
            {
                SignatureState.Good => (IconKeys.SignatureGood, TokenKeys.Vcs_Signature_Good),
                SignatureState.Bad => (IconKeys.SignatureBad, TokenKeys.Vcs_Signature_Bad),
                SignatureState.Expired => (IconKeys.SignatureExpired, TokenKeys.Vcs_Signature_Expired),
                SignatureState.Unverified => (IconKeys.SignatureUnverified, TokenKeys.Vcs_Signature_Unverified),
                _ => (null, null),
            };
            ShownWords.Set(mark, ToolTip.TipProperty, signature?.Said);
        }
    }

    /// <summary>The author column's width, as <paramref name="like"/> draws words: the widest author of the rows listed, its
    /// margins in it, between <see cref="NarrowAuthorWidth"/> and <see cref="WideAuthorWidth"/>.</summary>
    private double AuthorColumn(TextBlock like) =>
        Math.Clamp(Math.Ceiling(Widest(like, rows.Select(r => r.Commit.Author))) + like.Margin.Left + like.Margin.Right, NarrowAuthorWidth, WideAuthorWidth);

    /// <summary>The date column's width, as <paramref name="like"/> draws words: the widest of the ways a row's date is
    /// written (today's, yesterday's, a full date and time), each with its digits all of the widest digit, its margins in it.</summary>
    private static double DateColumn(TextBlock like)
    {
        DateTimeOffset now = DateTimeOffset.Now;
        string[] forms = [.. ((DateTimeOffset[])[now, now.AddDays(-1), FullMoment]).Select(moment => Moments.Words(moment, MomentParts.Recent).Shown)];
        return Math.Ceiling(Widest(like, forms.SelectMany(form => "0123456789".Select(digit => string.Concat(form.Select(c => char.IsAsciiDigit(c) ? digit : c))))))
            + like.Margin.Left + like.Margin.Right;
    }

    /// <summary>A moment written as a full date and time, in whatever year.</summary>
    private static readonly DateTimeOffset FullMoment = new(2000, 10, 28, 20, 58, 0, TimeSpan.Zero);

    /// <summary>The widest of <paramref name="texts"/> as <paramref name="like"/> draws words.</summary>
    private static double Widest(TextBlock like, IEnumerable<string> texts)
    {
        Typeface face = new(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch);
        double widest = 0;
        foreach (string text in texts.Distinct(StringComparer.Ordinal))
        {
            using TextLayout laid = new(text, face, like.FontSize, null);
            widest = Math.Max(widest, laid.WidthIncludingTrailingWhitespace);
        }
        return widest;
    }

    /// <summary>The room a tag takes beyond its words: its padding and border.</summary>
    private static double ChromeOf(Border tag) => tag.Padding.Left + tag.Padding.Right + tag.BorderThickness.Left + tag.BorderThickness.Right;

    /// <summary>The least a ref's label narrows to, as <paramref name="label"/> draws it. Alone: a name of
    /// <see cref="ShortRefs"/>' width whole, after its remote's start where it is named with one; of a longer one, what is
    /// before its cut, the cut and its end (<see cref="EndKept"/>). Beside the author column: what a remote's branch takes
    /// cut to its initial and its last two, or its name where that is less, so one width decides where the column shows.</summary>
    private (double BesideAuthor, double Alone) LeastOf(RefLabel said, Border label)
    {
        if (labelLeasts.TryGetValue(said.Name, out (double, double) known))
        {
            return known;
        }
        TextBlock words = Tags.WordsOf(label);
        double around = ChromeOf(label) + (said.Mark is null ? 0 : Tags.MarkRoom);
        (string shorter, int kept) = said.Shorter ?? (said.Words, 0);
        double least = Taken(ShortRefs) + ChromeOf(label);
        double whole = Taken([shorter]) + around;
        double alone = Taken([shorter[kept..]]) + ChromeOf(label) <= least ? whole : Cut(EndKept);
        double beside = Math.Max(Taken(["o/\u2026" + EndKeptBesideAuthor]) + ChromeOf(label) + Tags.MarkRoom, Math.Min(whole, Cut(EndBesideAuthor(shorter[..kept]))));
        return labelLeasts[said.Name] = (Math.Max(least, beside), Math.Max(least, alone));

        double Cut(string end) => Taken([shorter[..kept] + "\u2026" + end]) + around;
        double Taken(IEnumerable<string> texts) => Math.Ceiling(Widest(words, texts));
    }

    /// <summary>What a name cut after <paramref name="start"/> keeps of its end beside the author column
    /// (<see cref="EndKeptBesideAuthor"/>): less by the letters past an initial its remote's start takes, down to one, where
    /// the names after that start which a "+N" leaves the least room still end apart.</summary>
    private string EndBesideAuthor(string start)
    {
        int kept = Math.Max(1, EndKeptBesideAuthor.Length - Math.Max(0, start.Length - "o/".Length));
        if (kept == EndKeptBesideAuthor.Length)
        {
            return EndKeptBesideAuthor;
        }
        string[] names = [.. rows.Where(r => r.Commit.Refs.Count > 1).Select(r => Labelled(Ranked(r.Commit.Refs)[0]).Shorter).OfType<(string Words, int Kept)>()
            .Where(shorter => shorter.Words[..shorter.Kept] == start).Select(shorter => shorter.Words[shorter.Kept..]).Distinct(StringComparer.Ordinal)];
        return names.DistinctBy(name => name[^kept..], StringComparer.Ordinal).Count() == names.Length ? EndKeptBesideAuthor[..kept] : EndKeptBesideAuthor;
    }

    /// <summary>What the rows listed need beside the author and date columns, by the lanes each row's graph keeps: the most
    /// any row of those lanes needs for its subject, up to <see cref="SubjectReadable"/>, and its ref's label, at most
    /// its least there (<see cref="LeastOf"/>), with its "+N" and their margin: where the author shows, a longer label (a
    /// remote's branch, mostly) stands at its least, its whole name in its tip. A subject is measured only on a row with a ref; any other is
    /// taken to need all of <see cref="SubjectReadable"/>.</summary>
    private Dictionary<int, double> RowNeeds(TextBlock subject, Border label, Border more, ShrinkingRow tags)
    {
        TextBlock words = Tags.WordsOf(label);
        Dictionary<int, double> needs = [];
        foreach (GraphRow row in rows)
        {
            double need = SubjectReadable;
            if (row.Commit.Refs.Count > 0)
            {
                RefLabel said = Labelled(Ranked(row.Commit.Refs)[0]);
                double whole = Math.Min(LeastOf(said, label).BesideAuthor, Math.Ceiling(Widest(words, [said.Words])) + ChromeOf(label) + (said.Mark is null ? 0 : Tags.MarkRoom));
                if (row.Commit.Refs.Count > 1)
                {
                    whole += tags.Spacing + Math.Ceiling(Widest(words, [Others(row.Commit.Refs.Count - 1).Shown])) + ChromeOf(more);
                }
                need = Math.Min(SubjectReadable, Math.Ceiling(Widest(subject, [row.Commit.Subject])))
                    + Math.Min(TagsMost, whole) + tags.Margin.Left + tags.Margin.Right;
            }
            int lanes = Math.Max(keptLanes, row.Width);
            needs[lanes] = Math.Max(needs.GetValueOrDefault(lanes), need);
        }
        return needs;
    }

    /// <summary>The badge after a ref's label counting the commit's other refs.</summary>
    private static Words Others(int count) => Words.Joined(string.Empty, Words.Verbatim("+"), Numbers.Words(count));

    /// <summary>A commit's refs in the order its label takes them: the current branch (or HEAD where none is checked out),
    /// then local branches, tags and remotes' branches, each in git's order.</summary>
    private IReadOnlyList<string> Ranked(IReadOnlyList<string> refs) => refs.Count < 2 ? refs : [.. refs.OrderBy(RankOf)];

    /// <summary>What git writes before a tag among a commit's refs.</summary>
    private const string TagMark = "tag: ";

    private int RankOf(string name) =>
        name == "HEAD" || name == vcs.Branch ? 0
        : name.StartsWith(TagMark, StringComparison.Ordinal) ? 2
        : RemoteOf(name) is not null ? 3
        : 1;

    /// <summary>The remote a ref is a branch of, as the branches panel lists it, else (a remote's HEAD, which it lists under
    /// no name) by a remote's name before it; null for a ref of none.</summary>
    private string? RemoteOf(string name) =>
        Branches?.Branches.FirstOrDefault(b => b.Name == name) is { } branch
            ? branch.Kind == RefKind.Remote && VcsController.RemoteOf(branch, Branches.Remotes) is { Length: > 0 } remote ? remote : null
            : Branches?.Remotes.Where(r => name.StartsWith(r + "/", StringComparison.Ordinal)).MaxBy(r => r.Length);

    /// <summary>A ref by the name git gives it, what its label draws (<see cref="RefWords.Drawn"/>) and the icon marking a
    /// remote's branch or a tag, as the branches panel marks it; null for a local branch.</summary>
    private readonly record struct RefLabel(string Name, string Words, (string Words, int Kept)? Shorter, string? Mark);

    /// <summary>A ref's label: a tag's name and a remote's branch's own, its remote's in the label's tip; where the
    /// repository has more than one remote, by its whole name, so two remotes' branches of one name never read alike.</summary>
    private RefLabel Labelled(string name)
    {
        if (RemoteOf(name) is not { } remote)
        {
            return name.StartsWith(TagMark, StringComparison.Ordinal) ? new(name, name[TagMark.Length..], null, IconKeys.Label) : new(name, name, null, null);
        }
        string branch = name[(remote.Length + 1)..];
        return Branches!.Remotes is { Count: > 1 } remotes && StartOf(remote, remotes) + "/" is { } start
            ? new(name, name, (start + branch, start.Length), IconKeys.Remote)
            : new(name, branch, null, IconKeys.Remote);
    }

    /// <summary>A remote's initial, or as much of its start as no other remote's name begins with.</summary>
    private static string StartOf(string remote, IReadOnlyList<string> remotes) =>
        Enumerable.Range(1, remote.Length).Select(count => TextCuts.First(remote, count))
            .First(start => start == remote || !remotes.Any(other => other != remote && other.StartsWith(start, StringComparison.Ordinal)));

    /// <summary>Whether the author column shows, on every row alike as it hangs on the row's width alone: only where every
    /// row listed holds its own graph (at most half the row, as <see cref="Graph.Fit"/> narrows it), its subject up to
    /// <see cref="SubjectReadable"/>, its ref's label at its least (a longer one cut to it) and the author and date
    /// columns, so the column goes before a subject is cut below that or a label below its least.</summary>
    private bool AuthorFits(double width)
    {
        if (width == 0 || rowNeeds is null)
        {
            return true;
        }
        double columns = (authorColumn ?? NarrowAuthorWidth) + (dateColumn ?? DateColumnWidth);
        foreach ((int lanes, double need) in rowNeeds)
        {
            if (width < Math.Min(width / 2, Graph.WidthOf(lanes)) + need + columns)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>A click on an arrow of the graph: the commit at the other end of its line chosen, read first where it lies
    /// below those read; in a comparison, only where it is listed.</summary>
    private void GoTo(string hash)
    {
        if (!ChooseHash(hash) && Range is null && string.IsNullOrWhiteSpace(FilterText))
        {
            IdeErrors.Observe(SelectHashAsync(hash));
        }
    }

    /// <summary>An arrow's tip: the commit its line leads to, by its subject where it is listed.</summary>
    private Words ArrowTip(GraphArrow arrow)
    {
        CommitInfo? to = all.FirstOrDefault(r => r.Commit.Hash == arrow.To)?.Commit;
        Words commit = Words.Verbatim(to is null ? GitHashes.Short(arrow.To) : $"{to.Short} {to.Subject}");
        return arrow.Down ? ToolWindowWords.GraphLineGoesOn(commit) : ToolWindowWords.GraphLineComesFrom(commit);
    }

    /// <summary>The lanes' colours as a theme gives them, and a pen of each.</summary>
    private sealed record LaneColours(IBrush[] Fills, Pen[] Lines);

    /// <summary>Reserve the column even for short values. A narrow row can still give the date less room.</summary>
    private sealed class ColumnCell : Decorator
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            Size measured = base.MeasureOverride(availableSize);
            return new Size(Math.Min(MaxWidth, availableSize.Width), measured.Height);
        }
    }

    /// <summary>A row's part of the graph: the lines through it, lane by lane, the arrows of lines cut short and the
    /// commit's dot, ringed at HEAD, drawn in the colours its theme gives, which every row shares while the theme gives
    /// the same brushes. An arrow says where its line leads and goes there on a click.</summary>
    private sealed class Graph : Control, ICustomHitTest
    {
        private static readonly string[] Keys = [TokenKeys.Graph_0, TokenKeys.Graph_1, TokenKeys.Graph_2, TokenKeys.Graph_3, TokenKeys.Graph_4, TokenKeys.Graph_5];

        public static int ColourCount => Keys.Length;

        /// <summary>The colours the theme last looked up gave, with their pens.</summary>
        private static LaneColours? shared;

        /// <summary>The radius of the ring around HEAD's dot, clear of the dot and of the next lane's line.</summary>
        private const double HeadRing = 6.5;

        /// <summary>How far an arrow's head reaches back along its line, and to each side.</summary>
        private const double ArrowHead = 4;

        /// <summary>The thickness of every line the graph draws.</summary>
        private const double LineThickness = 1.6;

        /// <summary>The room between a dot's lane and the subject: HEAD's ring and the gap a dot leaves the subject.</summary>
        private const double Trailing = HeadRing + (LineThickness / 2) + 6;

        /// <summary>How far an arrow's head stands clear of HEAD's ring beside it.</summary>
        private const double RingClearance = 2;

        private static Cursor? hand;
        private readonly Action<string> goTo;
        private readonly Func<GraphArrow, Words> tipOf;
        private GraphRow? row;
        private int laneCount;
        private int sectionWidth;
        private double outerStep = LaneWidth;
        private bool head;
        private LaneColours? colours;
        private GraphArrow? pointed;

        public Graph(Action<string> goTo, Func<GraphArrow, Words> tipOf)
        {
            this.goTo = goTo;
            this.tipOf = tipOf;
            // A theme, or a look laid over the application's resources (Settings), gives other brushes.
            Tokens.Follow(this, Recolour);
        }

        /// <summary>The pointer finds the graph only over an arrow, the row's own everywhere else.</summary>
        public bool HitTest(Point point) => ArrowAt(point.X) is not null;

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            PointAt(ArrowAt(e.GetPosition(this).X));
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            PointAt(null);
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && ArrowAt(e.GetPosition(this).X) is { } arrow)
            {
                // The commit at the line's other end is chosen in this one's place.
                e.Handled = true;
                goTo(arrow.To);
            }
        }

        /// <summary>The arrow whose lane the pointer stands over, its tip and the hand shown while it does.</summary>
        private void PointAt(GraphArrow? arrow)
        {
            if (arrow == pointed)
            {
                return;
            }
            pointed = arrow;
            Cursor = arrow is null ? null : hand ??= new Cursor(StandardCursorType.Hand);
            ShownWords.Set(this, ToolTip.TipProperty, arrow is null ? null : tipOf(arrow));
        }

        private GraphArrow? ArrowAt(double x)
        {
            if (row is not null)
            {
                foreach (GraphArrow arrow in row.Arrows)
                {
                    double distance = x - X(arrow.Lane);
                    double gap = Step(distance < 0 ? arrow.Lane - 1 : arrow.Lane);
                    if (Math.Abs(distance) <= gap / 2)
                    {
                        return arrow;
                    }
                }
            }
            return null;
        }

        /// <summary>Draws another commit's part of the graph.</summary>
        public void Show(GraphRow shown, bool isHead, int lanes, int widest)
        {
            row = shown;
            laneCount = lanes;
            sectionWidth = widest;
            head = isHead;
            PointAt(null);
            InvalidateVisual();
        }

        /// <summary>Leave half a narrow row for the date and subject. Only the lanes beyond the usual four
        /// move closer together, so even the outermost arrow can still be followed.</summary>
        public void Fit(double width)
        {
            if (row is null)
            {
                return;
            }

            double room = width / 2 - X(MinimumLanes - 1) - Trailing;
            outerStep = sectionWidth <= MinimumLanes || width == 0
                ? LaneWidth
                : Math.Clamp(room / (sectionWidth - MinimumLanes), 1, LaneWidth);
            Width = X(laneCount - 1) + Trailing;
        }

        /// <summary>The width a graph of <paramref name="lanes"/> takes at full spacing.</summary>
        public static double WidthOf(int lanes) => 10 + ((Math.Max(1, lanes) - 1) * LaneWidth) + Trailing;

        public override void Render(DrawingContext context)
        {
            if (row is null)
            {
                return;
            }
            LaneColours lanes = colours ??= Colours();
            double mid = Bounds.Height / 2;
            double bottom = Bounds.Height;
            string hash = row.Commit.Hash;
            foreach (GraphArrow arrow in row.Arrows)
            {
                // Down, the line from above ends at the row's middle pointing on; up, it begins there pointing back.
                Pen pen = lanes.Lines[arrow.Colour % Keys.Length];
                double x = X(arrow.Lane);
                double start = arrow.Down ? 0 : bottom;
                Point tip = new(x, mid);
                if (arrow.FromDot)
                {
                    // Pass below the arrowheads from the row above.
                    start = mid + 3;
                    context.DrawLine(pen, new Point(X(row.Lane), mid), new Point(x, start));
                    tip = new Point(x, bottom - 1);
                }
                double back = tip.Y + (arrow.Down ? -ArrowHead : ArrowHead);
                double wing = Math.Min(ArrowHead, Step(arrow.Lane) / 3);
                if (head)
                {
                    // A head beside HEAD's ring narrows its wings to stand clear of it.
                    double reach = HeadRing + LineThickness + RingClearance;
                    double rise = back - mid;
                    wing = Math.Max(1, Math.Min(wing, Math.Abs(x - X(row.Lane)) - Math.Sqrt(Math.Max(0, (reach * reach) - (rise * rise)))));
                }
                context.DrawLine(pen, new Point(x, start), tip);
                context.DrawLine(pen, new Point(x - wing, back), tip);
                context.DrawLine(pen, new Point(x + wing, back), tip);
            }
            for (int i = 0; i < row.Above.Count; i++)
            {
                if (row.Above[i] is not { Cut: false } line)
                {
                    continue;
                }
                Point end = line.Hash == hash ? new Point(X(row.Lane), mid) : new Point(X(i), bottom);
                context.DrawLine(lanes.Lines[line.Colour % Keys.Length], new Point(X(i), 0), end);
            }
            Point dot = new(X(row.Lane), mid);
            for (int i = 0; i < row.ParentLanes.Count; i++)
            {
                int lane = row.ParentLanes[i];
                GraphLine parent = row.Below[lane]!;
                context.DrawLine(lanes.Lines[parent.Colour % Keys.Length], dot, new Point(X(lane), bottom));
            }

            int colour = row.Colour % Keys.Length;
            context.DrawEllipse(lanes.Fills[colour], null, dot, 4, 4);
            if (head)
            {
                // HEAD's commit, where the working tree stands, is ringed.
                context.DrawEllipse(null, lanes.Lines[colour], dot, HeadRing, HeadRing);
            }
        }

        private void Recolour()
        {
            colours = null;
            InvalidateVisual();
        }

        /// <summary>The colours the theme gives this graph: the shared ones while it gives their brushes, else new ones
        /// shared from now on.</summary>
        private LaneColours Colours()
        {
            if (shared is { } last && Gives(last.Fills))
            {
                return last;
            }
            IBrush[] fills = new IBrush[Keys.Length];
            Pen[] lines = new Pen[Keys.Length];
            for (int i = 0; i < Keys.Length; i++)
            {
                fills[i] = Tokens.Brush(this, Keys[i]);
                lines[i] = new Pen(fills[i], LineThickness);
                PensMade++;
            }
            return shared = new LaneColours(fills, lines);
        }

        private bool Gives(IBrush[] fills)
        {
            for (int i = 0; i < Keys.Length; i++)
            {
                if (!ReferenceEquals(Tokens.Brush(this, Keys[i]), fills[i]))
                {
                    return false;
                }
            }
            return true;
        }

        private double Step(int lane) => lane < MinimumLanes - 1 ? LaneWidth : outerStep;

        private double X(int lane)
        {
            int inner = Math.Min(lane, MinimumLanes - 1);
            return 10 + inner * LaneWidth + (lane - inner) * outerStep;
        }
    }
}

/// <summary>The commits of <see cref="To"/> that <see cref="From"/> lacks, one way of Compare with Current: the two by
/// their full ref names and as they are shown.</summary>
public sealed record LogRange(string FromRef, string From, string ToRef, string To);
