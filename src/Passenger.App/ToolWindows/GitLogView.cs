using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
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

    /// <summary>The room a narrow log leaves a commit's subject, its first few letters, before its author goes.</summary>
    private const double SubjectLeast = 48;

    /// <summary>The shared size groups of the rows' authors and dates, each column as wide as its widest shown.</summary>
    private const string AuthorColumn = "GitLogAuthor";

    private const string DateColumn = "GitLogDate";
    private const double RowHeight = ListRow.Height;

    private VcsController vcs;
    private IReadOnlyList<GraphRow> rows = [];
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
    private readonly FilterChip branchFilter;
    private readonly EventHandler onHistoryChanged;
    private readonly EventHandler onSignatures;

    /// <summary>Raised when signatures the rows asked for have been read, for the rows shown to mark them.</summary>
    private event EventHandler? SignaturesLanded;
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
        // Its rows' authors and dates share their columns' widths (Row's slots).
        Grid.SetIsSharedSizeScope(list, true);
        list.SelectionChanged += (_, _) => IdeErrors.Observe(ShowCommitAsync());
        ListKeys.Act(list, new ListActs { Open = () => RequestFileDiff() });
        ListMenus.Attach(list, () => Selected is not { } commit ? [] :
        [
            .. FileChangeOf(commit) is { } change ? new Control[]
            {
                ListMenus.Open(ActionTitles.ShowDiff, () => DiffRequested?.Invoke(this, (commit, change))),
                ListMenus.Item(ToolWindowWords.CompareWithLocal, () => CompareRequested?.Invoke(this, (Scope!.Path, commit, change))),
                new Separator(),
            } : [],
            ListMenus.Item(ToolWindowWords.CopyRevisionNumber, () => IdeErrors.Observe(ClipboardText.CopyAsync(this, commit.Hash))),
            new Separator(),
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
        onSignatures = (_, _) => SignaturesLanded?.Invoke(this, EventArgs.Empty);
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
        if (rows.FirstOrDefault(r => r.Commit.Hash == hash) is { } row)
        {
            list.SelectedIndex = IndexOf(rows, row);
            list.ScrollIntoView(list.SelectedIndex);
        }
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
        IReadOnlyList<HistoryCommit> history = repository is null || Scope is null ? [] : await repository.HistoryAsync(Scope);
        string? filterRead = BranchFilter;
        IReadOnlyList<CommitInfo> commits = repository is null ? []
            : Scope is not null ? [.. history.Select(h => h.Commit)]
            : Range is { } range ? await repository.LogAsync(revisions: [$"{range.FromRef}..{range.ToRef}"])
            : BranchFilter is { } branch ? await repository.LogAsync(most, [branch])
            : await repository.LogAsync(most);
        IReadOnlySet<string> headHas = repository is null ? new HashSet<string>(StringComparer.Ordinal) : await repository.OnHeadAsync([.. commits.Select(c => c.Hash)]);
        if (readHeld is { } held)
        {
            readHeld = null;
            held.Answered.SetResult();
            await held.Until;
        }
        IReadOnlyList<GraphRow> laid = await BackgroundWork.Run(() => Scope is null ? CommitGraph.Layout(commits) : CommitGraph.Line(commits));
        if (load != loads)
        {
            return;
        }
        changes = history.ToDictionary(h => h.Commit.Hash, h => h.Changes);
        all = laid;
        onHead = headHas;
        readFor = filterRead;
        Filter();
        string name = Scope is null ? string.Empty : Path.GetFileName(Path.TrimEndingDirectorySeparator(Scope.Path));
        placeholder.Say(repository is null ? vcs.NoRepository
            : Range is { } compared ? ToolWindowWords.ContainsAll(compared.From, compared.To)
            : Scope is null ? ToolWindowWords.NoCommitsYet
            : Scope.IsLines ? ToolWindowWords.NoCommitChangedLines(name)
            : ToolWindowWords.NoHistoryOf(name));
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
        string? head = Branches?.Branches.FirstOrDefault(b => b.IsCurrent)?.Hash ?? all.FirstOrDefault(r => r.Commit.Refs.Contains("HEAD"))?.Commit.Hash;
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

    /// <summary>Lists the rows the filter keeps, the chosen commit kept chosen while it is still listed.</summary>
    private void Filter()
    {
        string text = FilterText.Trim();
        string? chosen = Selected?.Hash;
        rows = [.. all.Where(row => text.Length == 0
            || row.Commit.Hash.StartsWith(text, StringComparison.OrdinalIgnoreCase)
            || row.Commit.Subject.Contains(text, StringComparison.OrdinalIgnoreCase)
            || row.Commit.Author.Contains(text, StringComparison.OrdinalIgnoreCase)
            || row.Commit.Refs.Any(r => r.Contains(text, StringComparison.OrdinalIgnoreCase)))];
        list.ItemsSource = rows;
        if (chosen is not null && rows.FirstOrDefault(r => r.Commit.Hash == chosen) is { } again)
        {
            list.SelectedIndex = IndexOf(rows, again);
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
            files.Show([]);
            details.Text = string.Empty;
            return;
        }
        // A history's commit lists what it did there, which the history read with it.
        IReadOnlyList<FileChange> changed = Scope is not null && changes.TryGetValue(commit.Hash, out IReadOnlyList<FileChange>? there)
            ? there
            : await repository.CommitFilesAsync(commit);
        string message = await repository.MessageAsync(commit.Hash);
        CommitSignature? signature = (await vcs.Signatures.ReadAsync(repository, [commit.Hash])).GetValueOrDefault(commit.Hash);
        if (reading != showing)
        {
            return;
        }
        files.Show(changed);
        string refs = commit.Refs.Count > 0 ? $"\n{string.Join(", ", commit.Refs)}" : string.Empty;
        string signed = signature is null ? string.Empty : $"\n{signature.Said.Shown}";
        details.Text = $"{message}\n\n{commit.Hash}{refs}\n{commit.Author} <{commit.Email}>\n{Moments.Words(commit.Time, MomentParts.Long).Shown}{signed}";
    }

    /// <summary>Show Diff's keys, as the log's list of a commit's files takes them (<see cref="ChangedFileList.TakesKey"/>).</summary>
    public bool TakesKey(KeyEventArgs e) => files.TakesKey(e);

    /// <summary>A commit's row for whichever commit the list hands its container: its part of the graph, its refs as tags,
    /// the path it had the file at (under another name then), its subject, its signature's mark (read as the row is
    /// shown), author and date; a narrow log cuts the subject to its first letters, then the author goes, never the date
    /// or the graph.</summary>
    private Control Row()
    {
        Graph graph = new() { Height = RowHeight };
        // A dock, not a stack, so the subject is given the room left and trims to it.
        DockPanel subject = new() { VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        TextBlock then = Muted();
        then[DockProperty] = Dock.Right;
        then.MaxWidth = 280;
        // A commit is heard by its subject, after its branches.
        TextBlock words = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        RowIcon mark = new() { [DockProperty] = Dock.Right, IsVisible = false, Margin = new Thickness(Gaps.Small, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        string? marked = null;
        subject.Children.Add(mark);
        subject.Children.Add(then);
        subject.Children.Add(words);
        List<(Border Tag, TextBlock Text)> tags = [];
        // The author and the date stand whole at the row's end, each in a column as wide as its widest shown (Slot).
        TextBlock author = Muted();
        Grid authorSlot = Slot(author, AuthorColumn);
        ShrinkingRow.SetAtEnd(authorSlot, true);
        ShrinkingRow.SetKeepsWidth(authorSlot, true);
        ShrinkingRow.SetGoesWhole(authorSlot, true);
        TextBlock date = Muted();
        Grid dateSlot = Slot(date, DateColumn);
        ShrinkingRow.SetKeepsWidth(dateSlot, true);
        DockPanel lead = new();
        DockPanel.SetDock(graph, Dock.Left);
        lead.Children.Add(graph);
        lead.Children.Add(subject);
        ShrinkingRow line = new() { Height = RowHeight, Children = { lead, authorSlot, dateSlot } };
        EventHandler landed = (_, _) => Mark();
        line.AttachedToVisualTree += (_, _) => SignaturesLanded += landed;
        line.DetachedFromVisualTree += (_, _) => SignaturesLanded -= landed;
        return line.Showing<GraphRow>(row =>
        {
            graph.Show(row);
            graph.Width = (row.Width * LaneWidth) + 8;
            ShrinkingRow.SetLeast(lead, graph.Width + SubjectLeast);
            IReadOnlyList<string> refs = row.Commit.Refs;
            while (tags.Count < refs.Count)
            {
                // A long branch's name ends in an ellipsis and leaves the subject room.
                Border tag = Tags.Of(null, TokenKeys.Vcs_RefText, TokenKeys.Vcs_Ref);
                tag.Margin = new Thickness(0, 0, Gaps.Small, 0);
                tag.MaxWidth = 160;
                DockPanel.SetDock(tag, Dock.Left);
                subject.Children.Insert(tags.Count, tag);
                tags.Add((tag, Tags.WordsOf(tag)));
            }
            for (int i = 0; i < tags.Count; i++)
            {
                tags[i].Tag.IsVisible = i < refs.Count;
                tags[i].Text.Text = i < refs.Count ? refs[i] : null;
            }
            // Under another name then: the path the commit had the file at.
            string? moved = FileChangeOf(row.Commit) is { } change && change.Path != Scope!.Path && vcs.Repository is { } repository ? repository.Relative(change.Path) : null;
            then.IsVisible = moved is not null;
            then.Text = moved;
            words.Text = row.Commit.Subject;
            author.Text = row.Commit.Author;
            ShownWords.Set(date, TextBlock.TextProperty, Moments.Words(row.Commit.Time, MomentParts.Recent));
            marked = row.Commit.Hash;
            Mark();
        });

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

        static Grid Slot(TextBlock cell, string column) =>
            new ColumnCell { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto) { SharedSizeGroup = column } }, Children = { cell } };

        static TextBlock Muted()
        {
            TextBlock block = MutedText.Of(string.Empty);
            block.Margin = new Thickness(Gaps.Normal, 0);
            return block;
        }
    }

    /// <summary>The lanes' colours as a theme gives them, and a pen of each.</summary>
    private sealed record LaneColours(IBrush[] Fills, Pen[] Lines);

    /// <summary>A row's cell in a column as wide as the widest of the column shown (a shared size group), its words held
    /// within the room the row gives it: where it gives less, they end in an ellipsis rather than run past the cell.</summary>
    private sealed class ColumnCell : Grid
    {
        protected override Type StyleKeyOverride => typeof(Grid);

        protected override Size ArrangeOverride(Size finalSize)
        {
            Size arranged = base.ArrangeOverride(finalSize);
            foreach (Control child in Children)
            {
                Rect slot = child.Bounds.Inflate(child.Margin);
                if (slot.Right > finalSize.Width)
                {
                    child.Arrange(new Rect(slot.X, slot.Y, Math.Max(0, finalSize.Width - slot.X), slot.Height));
                }
            }
            return arranged;
        }
    }

    /// <summary>A row's part of the graph: the lines through it, lane by lane, and the commit's dot, drawn in the colours
    /// its theme gives, which every row shares while the theme gives the same brushes.</summary>
    private sealed class Graph : Control
    {
        private static readonly string[] Keys = [TokenKeys.Graph_0, TokenKeys.Graph_1, TokenKeys.Graph_2, TokenKeys.Graph_3, TokenKeys.Graph_4, TokenKeys.Graph_5];

        /// <summary>The colours the theme last looked up gave, with their pens.</summary>
        private static LaneColours? shared;

        private GraphRow? row;
        private LaneColours? colours;

        public Graph()
        {
            // A theme, or a look laid over the application's resources (Settings), gives other brushes.
            Tokens.Follow(this, Recolour);
        }

        /// <summary>Draws another commit's part of the graph.</summary>
        public void Show(GraphRow shown)
        {
            row = shown;
            InvalidateVisual();
        }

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
            for (int i = 0; i < row.Above.Count; i++)
            {
                if (row.Above[i] is not { } waiting)
                {
                    continue;
                }
                if (waiting == hash)
                {
                    // A lane that waited for this commit comes into its dot.
                    context.DrawLine(lanes.Lines[i % Keys.Length], new Point(X(i), 0), new Point(X(row.Lane), mid));
                }
                else if (Below(i, waiting) is int j and >= 0)
                {
                    context.DrawLine(lanes.Lines[i % Keys.Length], new Point(X(i), 0), new Point(X(i), mid));
                    context.DrawLine(lanes.Lines[i % Keys.Length], new Point(X(i), mid), new Point(X(j), bottom));
                }
            }
            for (int p = 0; p < row.Joins.Count; p++)
            {
                if ((p == 0 ? Below(row.Lane, row.Joins[p]) : IndexOf(row.Below, row.Joins[p])) is int j and >= 0)
                {
                    context.DrawLine(lanes.Lines[j % Keys.Length], new Point(X(row.Lane), mid), new Point(X(j), bottom));
                }
            }
            context.DrawEllipse(lanes.Fills[row.Lane % Keys.Length], null, new Point(X(row.Lane), mid), 4, 4);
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
                lines[i] = new Pen(fills[i], 1.6);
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

        private static double X(int lane) => 10 + (lane * LaneWidth);

        /// <summary>The lane below the row that goes on from a lane waiting for a commit: its own where it still waits for
        /// it, as two lanes may wait for one commit until its row joins them, else the first that does; -1 for none.</summary>
        private int Below(int lane, string hash) => lane < row!.Below.Count && row.Below[lane] == hash ? lane : IndexOf(row.Below, hash);

        private static int IndexOf(IReadOnlyList<string?> lanes, string hash)
        {
            for (int i = 0; i < lanes.Count; i++)
            {
                if (lanes[i] == hash)
                {
                    return i;
                }
            }
            return -1;
        }
    }
}

/// <summary>The commits of <see cref="To"/> that <see cref="From"/> lacks, one way of Compare with Current: the two by
/// their full ref names and as they are shown.</summary>
public sealed record LogRange(string FromRef, string From, string ToRef, string To);
