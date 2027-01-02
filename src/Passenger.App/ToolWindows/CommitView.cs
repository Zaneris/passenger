using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.ToolWindows;

/// <summary>A changed file in the Commit window, and whether it goes into the next commit.</summary>
public sealed class CommitRow(FileChange change, bool chosen) : Observable, ITreeRow
{
    private bool isChosen = chosen && IsChoosable(change);
    private int depth = 1;

    public FileChange Change { get; } = change;

    /// <summary>Whether it is listed under Held Back: held back whole as it was listed, or since by its box.</summary>
    public bool ListedHeld { get; internal set; }

    /// <summary>How deep it is listed: under its group, or under its folders while the window groups by directory.</summary>
    public int Depth
    {
        get => depth;
        internal set => Set(ref depth, value);
    }

    public bool Expands => false;

    public bool IsExpanded => false;

    /// <summary>Whether it has a box: a file in conflict is resolved first, and a submodule whose own files alone changed
    /// has nothing to commit here.</summary>
    public bool CanChoose => IsChoosable(Change);

    private static bool IsChoosable(FileChange change) => change.Kind is not ChangeKind.Conflicted && change.Uncommittable is null;

    /// <summary>The changes that go in where only some of the file's do; null where all or none do.</summary>
    public PartialCommit? Partial { get; private set; }

    /// <summary>The lines of the whole change as last counted, of the version a commit would take; null while they are not.</summary>
    internal LinesCounted? Counted { get; set; }

    /// <summary>The lines that go in where only some of the file's changes do, else the whole change's; null for none, or
    /// none counted yet.</summary>
    public LinesChanged? Lines => Partial is { } part ? LinesChanged.Of(part.Hunks) : Counted?.Lines;

    /// <summary>The file's box: chosen, not, or null where only some of its changes go in.</summary>
    public bool? CheckState => Partial is null ? IsChosen : null;

    /// <summary>Whether each change of <paramref name="diff"/> goes in, asked as a diff of the file is shown: a choice of
    /// some changes made on another text of the file moves onto the changes it still makes (<see cref="PartialCommit.Following"/>),
    /// and one against another last commit, a commit made since, leaves out the same changes as before, by their lines.</summary>
    public bool[] ChosenIn(FileDiff diff)
    {
        if (Partial is { } partial && !ReferenceEquals(partial.Diff, diff))
        {
            if (partial.Diff.Head == diff.Head)
            {
                Choose(diff, partial.Following(diff));
            }
            else
            {
                FollowHead(partial, diff);
            }
        }
        if (Partial is { } chosen)
        {
            HashSet<DiffHunk> taken = [.. chosen.Hunks];
            return [.. diff.Hunks.Select(taken.Contains)];
        }
        return [.. diff.Hunks.Select(_ => IsChosen)];
    }

    private void FollowHead(PartialCommit partial, FileDiff diff)
    {
        HashSet<string> left = [.. HeldBack.ChangesOf(partial.Diff, partial.Diff.Hunks.Except(partial.Hunks))];
        IReadOnlyList<string> made = HeldBack.ChangesOf(diff, diff.Hunks);
        DiffHunk[] held = [.. diff.Hunks.Where((_, i) => left.Contains(made[i]))];
        // The last commit moved, not the person's choice: what they hold back stays the changes it is.
        IsFollowing = held.Length > 0;
        try
        {
            HoldOut(diff, held);
        }
        finally
        {
            IsFollowing = false;
        }
    }

    /// <summary>Whether its box is being set as the last commit moved, holding back what it held.</summary>
    internal bool IsFollowing { get; private set; }

    public void ChooseHunk(FileDiff diff, int index, bool take)
    {
        bool[] chosen = ChosenIn(diff);
        chosen[index] = take;
        Choose(diff, [.. diff.Hunks.Where((_, i) => chosen[i])]);
    }

    /// <summary>Every change of <paramref name="diff"/> goes in but <paramref name="held"/>, as kept from before.</summary>
    internal void HoldOut(FileDiff diff, IReadOnlyCollection<DiffHunk> held) => Choose(diff, [.. diff.Hunks.Where(h => !held.Contains(h))]);

    private void Choose(FileDiff diff, IReadOnlyList<DiffHunk> hunks)
    {
        IsChosen = hunks.Count > 0;
        if (hunks.Count > 0 && hunks.Count < diff.Hunks.Count)
        {
            Partial = new PartialCommit(diff, hunks, Change.From);
            Raise(nameof(CheckState));
        }
    }

    public bool IsChosen
    {
        get => isChosen;
        set
        {
            Partial = null;
            Set(ref isChosen, value);
            Raise(nameof(CheckState));
        }
    }
}

/// <summary>A row the Commit window's files sit under, a group or a folder: every file under it, the rows right under it,
/// whether it is open, and whether every file under it goes in (true), none (false) or some (null).</summary>
public abstract class CommitBranch(string key, string name, int depth, IReadOnlyList<CommitRow> rows, IReadOnlyList<ITreeRow> children) : Observable, ITreeRow
{
    private bool? isChosen;
    private bool isExpanded = true;
    private LinesChanged? lines;

    /// <summary>What it is kept open or closed by, as the list is filled again.</summary>
    public string Key { get; } = key;

    /// <summary>What it shows: a group's name, a folder's, or the names of the folders it stands for with '/' between them.</summary>
    public string Name { get; } = name;

    public int Depth { get; } = depth;

    /// <summary>Every file under it, however deep.</summary>
    public IReadOnlyList<CommitRow> Rows { get; } = rows;

    /// <summary>The folders and files right under it, folders first.</summary>
    public IReadOnlyList<ITreeRow> Children { get; } = children;

    /// <summary>Whether it has a box: some file under it can be chosen.</summary>
    public bool CanChoose { get; } = rows.Any(r => r.CanChoose);

    public bool Expands => true;

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }

    public bool? IsChosen
    {
        get => isChosen;
        private set => Set(ref isChosen, value);
    }

    /// <summary>The lines that go in of the files under it, together; null where none go in, or until each of theirs is counted.</summary>
    public LinesChanged? Lines
    {
        get => lines;
        private set => Set(ref lines, value);
    }

    /// <summary>Adds <see cref="Lines"/> up again from every file under it, none while <paramref name="shown"/> is false.</summary>
    internal void Total(bool shown)
    {
        LinesChanged? total = null;
        for (int i = 0; shown && i < Rows.Count; i++)
        {
            CommitRow row = Rows[i];
            if (row.CheckState == false)
            {
                continue;
            }
            if (row.Partial is null && row.Counted is null && FileVersions.HasLines(row.Change))
            {
                total = null;
                break;
            }
            total = (total ?? default) + (row.Lines ?? default);
        }
        Lines = total;
    }

    /// <summary>Works out <see cref="IsChosen"/> again from the rows right under it, its folders worked out first.</summary>
    internal void Update()
    {
        int some = 0;
        int boxed = 0;
        bool whole = true;
        foreach (ITreeRow child in Children)
        {
            (bool? state, bool can) = child switch
            {
                CommitRow file => (file.CheckState, file.CanChoose),
                CommitBranch branch => (branch.IsChosen, branch.CanChoose),
                _ => ((bool?)false, false),
            };
            some += state != false ? 1 : 0;
            boxed += can ? 1 : 0;
            whole &= state != null;
        }
        IsChosen = some == 0 ? false : some == boxed && whole ? true : null;
    }
}

/// <summary>A group of the Commit window's files: Changes, Unversioned Files, Held Back or Merge Conflicts.</summary>
public sealed class CommitGroup([VerbatimWords("the name a group is known by, which the Commit window says by its words")] string name, IReadOnlyList<CommitRow> rows, IReadOnlyList<ITreeRow> children) : CommitBranch(name, name, 0, rows, children);

/// <summary>A folder of a group's files as Group by Directory lists them, by its path from the repository's top; a folder
/// holding only one folder is one row with it ("src/App").</summary>
public sealed class CommitFolder(string key, string name, int depth, IReadOnlyList<CommitRow> rows, IReadOnlyList<ITreeRow> children)
    : CommitBranch(key, name, depth, rows, children);

/// <summary>The Commit window: the changed files under Changes and the new ones under Unversioned Files, each with a box
/// for whether it goes in (changes in, new files out until chosen), a file unticked whole under Held Back at the
/// foot (kept for the repository, <see cref="HeldBack"/>), files in conflict above them under Merge Conflicts, with its
/// Resolve link and no box; git's index moves no file nor box and a box never changes it, a file it holds changes of
/// tagged staged and going in as staged (<see cref="VcsController.GoesInAsStaged"/>). Its Changes and Stashes tabs in the
/// header (<see cref="Pages"/>); Amend, Sign-off (kept for the folder), whether and with which key this commit is signed
/// (git's config, turned for one commit) and the message history, then the message (a merge's own while one is under
/// way); Commit and Commit and Push. Group By | Directory lists each group's files under their folders, each folder with a
/// box for every file under it. Double-click opens a file's diff or a conflicted file's merge; Rollback puts the chosen
/// ones back. In a folder of no repository it shows its empty state alone.</summary>
public sealed class CommitView : DockPanel, IOwnKeys
{
    /// <summary>A check box's box, as the theme draws one with no words.</summary>
    private const double CheckWidth = 20;

    /// <summary>A row's check box and the room after it, which a row with none leaves, so its name lines up with its
    /// neighbours'.</summary>
    private const double BoxRoom = CheckWidth + Gaps.Hair;

    private VcsController vcs;
    private readonly TreeRows<ITreeRow> rows = [];

    /// <summary>What is typed and chosen for each repository's commit, by its top, and the one shown, with its top: none before the
    /// folder's repository is found.</summary>
    private readonly Dictionary<string, CommitDraft> drafts = new(PathNames.Comparer);
    private CommitDraft draft = new();
    private string? draftOf;

    /// <summary>Whether the boxes are being set as the window has them, by no person.</summary>
    private bool showing;

    /// <summary>The rows of a commit pressed, whose changes held back are found though another repository is listed meanwhile.</summary>
    private readonly HashSet<CommitRow> going = [];

    /// <summary>The rows whose changes held back are being found in their files, until they are.</summary>
    private readonly Dictionary<CommitRow, Task> resolving = [];

    /// <summary>The files whose changes held back git could not find in them, with why: left out until it can, or the person
    /// sets their box.</summary>
    private readonly Dictionary<CommitRow, Words> unfound = [];

    /// <summary>Whether rows' boxes are being set from what is held back, so setting them holds back nothing new.</summary>
    private bool restoring;

    /// <summary>Whether the list is to be filled again once the boxes being set now are, a file having left Held Back.</summary>
    private bool regrouping;

    /// <summary>The groups as last filled, and every group and folder under them, each before those under it.</summary>
    private List<CommitGroup> groups = [];
    private List<CommitBranch> branches = [];

    /// <summary>The groups and folders the person closed, by their keys, kept closed as the list is filled again.</summary>
    private readonly HashSet<string> closed = [];
    private readonly TreeList list;
    private readonly ToolTabs.Strip<bool> pages = new();

    /// <summary>The repositories the folder holds, one tab each, while it holds more than one; the one chosen is listed.</summary>
    private readonly ToolTabs.Strip<VcsController> repositories = new();
    private readonly Border repositoriesRow;
    private bool listingRepositories;
    private readonly Panel pagesShown = new();
    private readonly ToolFlow bar;
    private readonly Grid changes;
    private readonly StackPanel tools;
    private StashesView? stashes;
    private readonly TextBox message;
    private readonly CheckBox amend;
    private readonly CheckBox signOff;
    private readonly CheckBox sign;
    private readonly TextBlock signWith;
    private readonly TextBlock unsigned;

    /// <summary>That the commit Amend changes is on a remote's branch already, while it is ticked, and the last look for it.</summary>
    private readonly TextBlock pushed;
    private int pushedLooks;

    /// <summary>How git's config has commits signed, as last read; whether the person turned Sign over for this commit.</summary>
    private SigningSetup signing = SigningSetup.None;
    private bool signTurned;
    private Git? signingOf;
    private bool showingSigning;
    private int signingReads;
    private readonly Button commit;
    private readonly Button commitAndPush;
    private readonly Button rollback;
    private readonly GroupByButton groupBy;

    /// <summary>Whether the list was last filled grouped by directory.</summary>
    private bool grouped;
    private readonly EmptyState placeholder;
    private readonly Border form;
    private readonly StackPanel underWay;
    private readonly TextBlock underWayText;
    private readonly WrapPanel steps;
    private readonly DockPanel options;
    private readonly WrapPanel buttons;
    private readonly Button continueRebase;
    private readonly Button skipCommit;
    private readonly Button abort;

    /// <summary>The offer to commit the chosen files' moves first, shown where git would lose one: the box, why, and the
    /// first commit's message, which the person may change.</summary>
    private readonly StackPanel movesOffer;
    private readonly CheckBox movesFirst;
    private readonly TextBlock movesSaid;
    private readonly TextBox movesMessage;

    /// <summary>What the last look for lost moves was of (the status and the chosen files), and how many have begun.</summary>
    private (IReadOnlyList<FileChange> Changes, string Chosen)? lostOf;
    private int lostLooks;

    public CommitView(VcsController git)
    {
        vcs = git;
        rollback = ToolButtons.Of(IconKeys.Rollback, ToolWindowWords.Rollback, RollbackChosenOrSelected);
        groupBy = new GroupByButton(() => vcs.GroupsByDirectory, action => ActionRequested?.Invoke(this, action));
        list = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
            SelectionMode = SelectionMode.Multiple,
        };
        ReusedRows.Use(list, Row);
        ListMenus.Attach(list, () => list.SelectedItem is not CommitRow chosen ? [] : chosen.Change.Kind is ChangeKind.Conflicted ?
        [
            ListMenus.Open(ToolWindowWords.CommitMerge, () => MergeRequested?.Invoke(this, chosen.Change.Path), OneAlone),
            ListMenus.Item(ActionTitles.ResolveConflicts, () => ResolveRequested?.Invoke(this, EventArgs.Empty)),
            ListMenus.Source(() => OpenRequested?.Invoke(this, chosen.Change.Path), OneAlone),
        ] :
        [
            ListMenus.Open(ActionTitles.ShowDiff, () => DiffRequested?.Invoke(this, chosen.Change.Path), OneAlone, AppActions.ShowDiff),
            ListMenus.Source(() => OpenRequested?.Invoke(this, chosen.Change.Path), OneAlone ?? Deleted([chosen.Change])),
            .. vcs.SolvedConflicts.Any(path => PathNames.Same(path, chosen.Change.Path)) ? [ListMenus.Item(ActionTitles.ReopenConflict, () => ReopenRequested?.Invoke(this, chosen.Change.Path))] : Array.Empty<Control>(),
            new Separator(),
            ListMenus.Keyed(ActionTitles.Rollback, AppActions.Rollback, () => RollbackRequested?.Invoke(this, [.. ChosenChanges(chosen)]), vcs.WhyNotRollback([.. ChosenChanges(chosen)])),
            ListMenus.Keyed(ActionTitles.Stage, AppActions.Stage, () => StageRequested?.Invoke(this, ([.. ChosenChanges(chosen)], true)), WhyNotStage([.. ChosenChanges(chosen)], stage: true)),
            ListMenus.Keyed(ActionTitles.Unstage, AppActions.Unstage, () => StageRequested?.Invoke(this, ([.. ChosenChanges(chosen)], false)), WhyNotStage([.. ChosenChanges(chosen)], stage: false)),
            ListMenus.Remove(ToolWindowWords.DeleteFile, DeleteChosen, Deleted([.. ChosenChanges(chosen)])),
            ListMenus.Keyed(ActionTitles.AddToGitIgnore, AppActions.AddToGitIgnore, () => IgnoreRequested?.Invoke(this, [.. ChosenChanges(chosen).Select(c => c.Path)]),
                ChosenChanges(chosen).All(c => c.Kind is ChangeKind.Unversioned) ? null : Refusals.Tracked),
        ]);
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedItems is [CommitRow { Change.Kind: not ChangeKind.Conflicted } chosen])
            {
                ChoiceMoved?.Invoke(this, chosen.Change.Path);
            }
            UpdateRollback();
        };
        // A double click and Enter show the diff, F4 the file, Space flips the boxes of the files selected and under them.
        TreeKeys.Attach<ITreeRow>(list, Toggle, acts: new ListActs
        {
            Files = row => (row as CommitRow)?.Change.Path,
            Copied = row => (row as CommitRow)?.Change.Path,
            CopyTitle = SharedWords.CopyPath,
            Open = OpenChosen,
            Source = () =>
            {
                if (list.SelectedItem is CommitRow shown)
                {
                    Do(() => OpenRequested?.Invoke(this, shown.Change.Path), OneAlone ?? Deleted([shown.Change]));
                }
            },
            Remove = DeleteChosen,
            Keys = e =>
            {
                if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.None)
                {
                    CommitRow[] selected = [.. SelectedFiles().Where(r => r.CanChoose)];
                    Choose(selected, !selected.All(r => r.CheckState == true));
                    return true;
                }
                bool diff = AppActions.Presses(AppActions.ShowDiff, e);
                if (diff)
                {
                    OpenChosen();
                }
                return diff;
            },
        });
        placeholder = new EmptyState();
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);

        // What git is in the middle of, said over Amend until it ends, or in place of the form while a rebase waits.
        underWayText = new WrappingWords();
        continueRebase = new Button { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = ActionTitles.ContinueRebase };
        continueRebase.Click += (_, _) => ActionRequested?.Invoke(this, AppActions.ContinueRebase);
        skipCommit = new Button { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = ActionTitles.SkipRebase };
        skipCommit.Click += (_, _) => ActionRequested?.Invoke(this, AppActions.SkipRebase);
        abort = new Button { Classes = { StyleClasses.Link } };
        abort.Click += (_, _) =>
        {
            if (AbortOf(vcs.Merge.Operation) is { } action)
            {
                ActionRequested?.Invoke(this, action.Id);
            }
        };
        steps = new WrapPanel { ItemSpacing = Gaps.Wide, LineSpacing = Gaps.Small, Children = { continueRebase, skipCommit, abort } };
        underWay = new StackPanel { Margin = new Thickness(ListRow.TextStart, Gaps.Small, ListRow.TextStart, 0), Spacing = Gaps.Hair, IsVisible = false, Children = { underWayText, steps } };

        amend = new CheckBox { [ShownWords.ContentProperty] = ToolWindowWords.Amend };
        amend.IsCheckedChanged += (_, _) =>
        {
            ShowAmend();
            if (!showing)
            {
                draft.AmendTurns++;
                IdeErrors.Observe(AmendChangedAsync(vcs, draft));
            }
        };
        signOff = new CheckBox { [ShownWords.ContentProperty] = ToolWindowWords.SignOff, [ShownWords.TipProperty] = ToolWindowWords.SignOffTip };
        signOff.IsCheckedChanged += (_, _) =>
        {
            if (!showingSigning)
            {
                vcs.SignOff = signOff.IsChecked == true;
            }
        };
        signWith = new WrappingWords { [ShownWords.TextProperty] = ToolWindowWords.Sign };
        sign = new CheckBox { Content = signWith };
        sign.IsCheckedChanged += (_, _) =>
        {
            if (!showingSigning)
            {
                signTurned = true;
            }
        };
        Button setUp = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = SigningFailure.SetUp, VerticalAlignment = VerticalAlignment.Center };
        setUp.Click += (_, _) => ActionRequested?.Invoke(this, AppActions.CommitSigning);
        WrapPanel choices = new() { ItemSpacing = Gaps.Group, Children = { amend, signOff, sign, setUp } };
        Button history = ToolButtons.Of(AppActions.CommitMessageHistory, IconKeys.History, ActionTitles.CommitMessageHistory, action => ActionRequested?.Invoke(this, action));
        history.VerticalAlignment = VerticalAlignment.Top;
        options = new DockPanel { Margin = new Thickness(ListRow.TextStart, Gaps.Tight, ListRow.TextStart, 0), Children = { history, choices } };
        SetDock(history, Dock.Right);
        unsigned = new WrappingWords { IsVisible = false, Margin = new Thickness(ListRow.TextStart, Gaps.Hair, ListRow.TextStart, 0) };
        unsigned.Classes.Add(StyleClasses.Error);
        pushed = new WrappingWords { Classes = { StyleClasses.Warning }, IsVisible = false, Margin = new Thickness(ListRow.TextStart, Gaps.Hair, ListRow.TextStart, 0) };
        movesFirst = new CheckBox { [ShownWords.ContentProperty] = ToolWindowWords.MovesFirst, IsChecked = true };
        movesSaid = MutedText.Wrapped(string.Empty);
        movesMessage = new TextBox { [ShownWords.PlaceholderTextProperty] = ToolWindowWords.MovesMessage, [ShownWords.NameProperty] = ToolWindowWords.MovesMessage };
        movesFirst.IsCheckedChanged += (_, _) => movesMessage.IsEnabled = movesFirst.IsChecked == true;
        movesOffer = new StackPanel { Margin = new Thickness(ListRow.TextStart, Gaps.Small, ListRow.TextStart, 0), Spacing = Gaps.Tight, IsVisible = false, Children = { movesSaid, movesFirst, movesMessage } };
        message = new TextBox
        {
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            [ShownWords.PlaceholderTextProperty] = ToolWindowWords.CommitMessage,
            [ShownWords.NameProperty] = ToolWindowWords.CommitMessageName,
            MinHeight = 90,
            MaxHeight = 220,
            Margin = new Thickness(ListRow.TextStart, Gaps.Tight, ListRow.TextStart, Gaps.Normal),
        };
        TypedText.Hear(message, UpdateButtons);
        // Ctrl+Enter (Cmd+Enter on the Mac) commits, seen as it tunnels: the box takes any Enter as a new line first.
        message.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == Keystroke.Command)
            {
                IdeErrors.Observe(CommitAsync(push: false));
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        commit = new Button { [ShownWords.ContentProperty] = ToolWindowWords.CommitButton, Classes = { StyleClasses.Primary } };
        commit.Click += (_, _) => IdeErrors.Observe(CommitAsync(push: false));
        commitAndPush = new Button { [ShownWords.ContentProperty] = ActionTitles.CommitAndPush };
        commitAndPush.Click += (_, _) => IdeErrors.Observe(CommitAsync(push: true));
        // Narrower than both, Commit and Push… goes under Commit rather than being cut at the window's edge.
        buttons = new WrapPanel
        {
            ItemSpacing = Gaps.Normal,
            LineSpacing = Gaps.Normal,
            Margin = new Thickness(ListRow.TextStart, 0, ListRow.TextStart, ListRow.TextStart),
            Children = { commit, commitAndPush },
        };
        // A window shorter than the form scrolls it, so Commit is still reached sharing a column with another window.
        form = new Border
        {
            [Grid.RowProperty] = 1,
            BorderThickness = Hairlines.Above,
            Child = new ScrollViewer { Content = new StackPanel { Children = { underWay, options, pushed, unsigned, movesOffer, message, buttons } } },
        };
        form.Bind(Border.BorderBrushProperty, form.GetResourceObservable(TokenKeys.Divider));

        tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Gaps.Hair,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                ToolButtons.Of(AppActions.CommitRefresh, IconKeys.Rerun, ActionTitles.CommitRefresh, action => ActionRequested?.Invoke(this, action)),
                rollback,
                ToolButtons.Of(AppActions.ShowDiff, IconKeys.Diff, ActionTitles.ShowDiff, _ =>
                {
                    if (list.SelectedItem is CommitRow row)
                    {
                        DiffRequested?.Invoke(this, row.Change.Path);
                    }
                }),
                groupBy.Button,
            },
        };
        pages.Add(false, ToolWindowWords.ChangesTab, name: "commitChangesTab");
        pages.Add(true, ToolWindowWords.StashesTab, name: "commitStashesTab");
        pages.Choice = false;
        pages.Chosen += (_, shown) => ShowStashes(shown);
        bar = new ToolFlow { Margin = new Thickness(Gaps.Small, Gaps.Hair), Children = { tools } };
        Border top = ToolBars.Top(bar);
        // The files first, so Tab goes from them to the form under them, whose message still takes the keys as the window shows.
        changes = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { new Panel { Children = { list, placeholder }, [PaneSplit.AsideProperty] = true }, form } };
        // However short the window, three rows of the changes stay in sight: the form scrolls first.
        changes.SizeChanged += (_, e) => form.MaxHeight = Math.Max(0, e.NewSize.Height - (ListRow.Height * 3));

        repositories.Chosen += (_, chosen) =>
        {
            if (!listingRepositories && chosen != vcs)
            {
                Bind(chosen);
                RepositoryChosen?.Invoke(this, chosen);
            }
        };
        repositoriesRow = ToolBars.Top(new ToolFlow { Margin = new Thickness(Gaps.Small, Gaps.Hair), Children = { repositories } });
        repositoriesRow.IsVisible = false;

        Children.Add(repositoriesRow);
        Children.Add(top);
        Children.Add(pagesShown);
        pagesShown.Children.Add(changes);
        vcs.Changed += OnChanged;
        vcs.HistoryChanged += OnHistoryChanged;
        vcs.BusyChanged += OnBusyChanged;
        vcs.Refreshed += OnSigning;
        vcs.SigningChanged += OnSigning;
        vcs.KeptChanged += OnKept;
        vcs.Lines.Edited += OnEdited;
        Fill();
        ShowSigning();
        // Counted only while the window shows them: what changed unseen is counted as it comes back.
        AttachedToVisualTree += (_, _) => WantLines();
        LinesText.Follow(this, WantLines);
    }

    /// <summary>Has the lines of every file listed counted, the names standing without them until they are.</summary>
    private void WantLines()
    {
        if (this.IsAttachedToVisualTree() && LinesText.AreShown(this))
        {
            vcs.Lines.Want(this, [.. Files.Select(r => vcs.ToCommit(r.Change)).OfType<FileVersions>()], ShowLines);
        }
        else
        {
            Total();
        }
    }

    /// <summary>The files' lines as counted so far put in their rows.</summary>
    private void ShowLines()
    {
        foreach (CommitRow row in Files)
        {
            // One changed since stands at its last number until it is counted again.
            row.Counted = vcs.ToCommit(row.Change) is { } versions ? vcs.Lines.Of(versions) ?? row.Counted : null;
        }
        Total();
        ReusedRows.ShowAgain(list);
    }

    /// <summary>A file typed in has other lines: its row's and those of what it is under, no other file looked at.</summary>
    private void OnEdited(object? sender, FileVersions file)
    {
        if (Files.FirstOrDefault(r => PathNames.Same(r.Change.Path, file.Path) && vcs.ToCommit(r.Change) == file) is { } row)
        {
            row.Counted = vcs.Lines.Of(file);
            Total();
            ReusedRows.ShowAgain(list);
        }
    }

    private void Total()
    {
        bool shown = LinesText.AreShown(this);
        foreach (CommitBranch branch in branches)
        {
            branch.Total(shown);
        }
    }

    /// <summary>The Stashes tab: every stash, its files and what Pop, Apply and Drop do; built as it is first shown or asked for.</summary>
    public StashesView Stashes => stashes ??= MakeStashes();

    private StashesView MakeStashes()
    {
        StashesView made = new(vcs) { IsVisible = false };
        made.Tools.IsVisible = false;
        made.DiffRequested += (_, asked) => StashDiffRequested?.Invoke(this, asked);
        made.OpenRequested += (_, path) => OpenRequested?.Invoke(this, path);
        made.Drop = stash => DropStash?.Invoke(stash) ?? Task.CompletedTask;
        made.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        bar.Children.Add(made.Tools);
        pagesShown.Children.Add(made);
        return made;
    }

    /// <summary>The repository whose changes are listed and committed.</summary>
    public VcsController Vcs => vcs;

    /// <summary>Another of the folder's repositories chosen to list and commit.</summary>
    public event EventHandler<VcsController>? RepositoryChosen;

    /// <summary>The tab of each repository the folder holds, by its name, branch and how many files changed, shown while
    /// there are several: the one listed chosen, the first where the one listed has no repository.</summary>
    public void ShowRepositories(IReadOnlyList<VcsController> shown)
    {
        repositoriesRow.IsVisible = shown.Count > 1;
        listingRepositories = true;
        try
        {
            // The same repositories keep their tabs, only their words said again, as each status read calls here.
            if (shown.Count > 1 && repositories.Keys.SequenceEqual(shown))
            {
                foreach (VcsController each in shown)
                {
                    repositories[each][ShownWords.ContentProperty] = Titled(each);
                    repositories[each].ContextMenu = RepositoryMenu(each);
                }
            }
            else
            {
                repositories.Clear();
                foreach (VcsController each in shown.Count > 1 ? shown : [])
                {
                    repositories.Add(each, Titled(each)).ContextMenu = RepositoryMenu(each);
                }
            }
            if (shown.Count > 1)
            {
                repositories.Choice = shown.Contains(vcs) ? vcs : shown[0];
            }
        }
        finally
        {
            listingRepositories = false;
        }
        if (shown.Count > 0 && !shown.Contains(vcs) && vcs.Repository is null)
        {
            Bind(shown[0]);
            RepositoryChosen?.Invoke(this, shown[0]);
        }
    }

    /// <summary>Push… of a repository's tab, which the window asks of in its Push dialog.</summary>
    public event EventHandler<VcsController>? PushRequested;

    /// <summary>Update Project of a repository's tab, which may ask of the changes in its way.</summary>
    public event EventHandler<VcsController>? UpdateRequested;

    /// <summary>A repository's tab's menu: its own Update Project, Push… and Fetch, whichever tab is chosen.</summary>
    private ContextMenu RepositoryMenu(VcsController repository) => new()
    {
        ItemsSource = (Control[])
        [
            ListMenus.Item(ActionTitles.UpdateProject, () => UpdateRequested?.Invoke(this, repository), repository.WhyNotRemote),
            ListMenus.Item(ActionTitles.Push, () => PushRequested?.Invoke(this, repository), repository.WhyNotRemote),
            ListMenus.Item(ActionTitles.Fetch, () => IdeErrors.Observe(repository.FetchAsync()), repository.WhyNotRemote),
        ],
    };

    /// <summary>The repositories' tabs, for a test to choose in.</summary>
    public IReadOnlyList<Avalonia.Controls.Primitives.ToggleButton> RepositoryTabs => repositoriesRow.IsVisible ? repositories.Toggles : [];

    /// <summary>A repository's tab's words: its name, its branch, and how many files changed.</summary>
    public static Words Titled(VcsController repository)
    {
        Words name = repository.Repository is { } tree ? Words.Verbatim(VcsController.NameOf(tree)) : ToolWindowWords.NoRepositoryName;
        Words branch = repository.Branch is null && repository.Merge.Operation is not MergeOperation.Rebase ? ToolWindowWords.Detached : repository.BranchNamed;
        return repository.Changes.Count > 0 ? ToolWindowWords.RepositoryTabCounted(name, branch, repository.Changes.Count) : ToolWindowWords.RepositoryTab(name, branch);
    }

    /// <summary>The Changes and Stashes tabs, for the window's header, where they give way as every header's tabs do.</summary>
    public Control Pages => pages;

    /// <summary>The Stashes tab's own toggle in the window's header.</summary>
    public Avalonia.Controls.Primitives.ToggleButton StashesTab => pages[true];

    /// <summary>Whether the Stashes tab is shown, else the changes and the commit's form.</summary>
    public bool ShowsStashes => pages.Choice;

    /// <summary>The Changes or the Stashes tab shown, with its toolbar's buttons.</summary>
    public void ShowStashes(bool shown)
    {
        pages.Choice = shown;
        changes.IsVisible = !shown;
        tools.IsVisible = !shown;
        if (shown || stashes is not null)
        {
            Stashes.IsVisible = shown;
            Stashes.Tools.IsVisible = shown;
        }
    }

    /// <summary>A file of a stash to show beside what it was before the stash.</summary>
    public event EventHandler<(StashInfo Stash, FileChange File)>? StashDiffRequested;

    /// <summary>Drops a stash once the person agrees, done when it is dropped or kept; the window's.</summary>
    public Func<StashInfo, Task>? DropStash { get; set; }

    /// <summary>Lists another folder's changes from now on, its session's working tree in place of the last's.</summary>
    public void Bind(VcsController next)
    {
        stashes?.Bind(next);
        vcs.Changed -= OnChanged;
        vcs.HistoryChanged -= OnHistoryChanged;
        vcs.BusyChanged -= OnBusyChanged;
        vcs.Refreshed -= OnSigning;
        vcs.SigningChanged -= OnSigning;
        vcs.KeptChanged -= OnKept;
        vcs.Lines.Edited -= OnEdited;
        KeepDraft();
        // The rows left are the other repository's, whose boxes are kept with what is typed for it.
        groups = [];
        branches = [];
        vcs = next;
        vcs.Changed += OnChanged;
        vcs.HistoryChanged += OnHistoryChanged;
        vcs.BusyChanged += OnBusyChanged;
        vcs.Refreshed += OnSigning;
        vcs.SigningChanged += OnSigning;
        vcs.KeptChanged += OnKept;
        vcs.Lines.Edited += OnEdited;
        TakeDraft();
        Fill();
        ShowSigning();
        IdeErrors.Observe(WarnOfPushedAsync());
        IdeErrors.Observe(FollowLastAsync(vcs, draft));
    }

    /// <summary>What the boxes say kept in the draft they are of.</summary>
    private void KeepDraft()
    {
        KeepBoxes();
        draft.Message = Message;
        draft.Amend = Amend;
        draft.Sign = signTurned ? Sign : null;
        draft.Unsigned = Unsigned;
        draft.MovesFirst = MovesFirst;
        draft.MovesMessage = MovesMessage;
    }

    private void KeepBoxes()
    {
        // A box is a choice but a conflicted file's, which has none yet.
        foreach (CommitRow row in Files.Where(r => r.CanChoose))
        {
            draft.Boxes[row.Change.Path] = (row.Partial is null && row.IsChosen, row.Change.Kind is ChangeKind.Unversioned);
        }
    }

    /// <summary>Shows what is typed and chosen for the repository listed now, a new one's empty. What was typed before the repository
    /// was found is its own.</summary>
    private void TakeDraft()
    {
        string? top = vcs.Repository?.Root;
        CommitDraft next = top is null ? new CommitDraft() : drafts.GetValueOrDefault(top) ?? (draftOf is null && draft.Boxes.Count == 0 ? draft : new CommitDraft());
        if (top is not null)
        {
            drafts[top] = next;
        }
        draftOf = top;
        draft = next;
        showing = true;
        try
        {
            message.Text = next.Message;
            if (next.AmendGave is { } gave && gave.Given == next.Message)
            {
                next.AmendGave = (gave.Before, message.Text);
            }
            amend.IsChecked = next.Amend;
            movesFirst.IsChecked = next.MovesFirst;
            movesMessage.Text = next.MovesMessage;
            unsigned.Text = next.Unsigned;
            unsigned.IsVisible = next.Unsigned is not null;
        }
        finally
        {
            showing = false;
        }
        signTurned = next.Sign is not null;
        showingSigning = true;
        sign.IsChecked = next.Sign ?? sign.IsChecked;
        showingSigning = false;
    }

    private string Typed(CommitDraft of) => of == draft ? Message : of.Message;

    private void Type(CommitDraft of, string text)
    {
        if (of == draft)
        {
            message.Text = text;
        }
        else
        {
            of.Message = text;
        }
    }

    private bool Amends(CommitDraft of) => of == draft ? Amend : of.Amend;

    /// <summary>Unticks Amend for a draft, as no person does: what is typed stays.</summary>
    private void EndAmend(CommitDraft of)
    {
        of.Amend = false;
        if (of == draft)
        {
            showing = true;
            amend.IsChecked = false;
            showing = false;
        }
    }

    private void OnSigning(object? sender, EventArgs e) => ShowSigning();

    /// <summary>Group by Directory turned on or off lists the files again.</summary>
    private void OnKept(object? sender, EventArgs e)
    {
        if (grouped != vcs.GroupsByDirectory)
        {
            Fill();
        }
    }

    /// <summary>The Group By menu while it is open, for a test to choose in.</summary>
    public ContextMenu? GroupByMenu => groupBy.OpenMenu;

    /// <summary>Reads git's config for how commits are signed and says it: Sign with the key, checked as the config has it
    /// unless the person turned it over for this commit; off with no key to sign with. Sign-off as the folder keeps it.</summary>
    private void ShowSigning() => IdeErrors.Observe(ShowSigningAsync());

    private async Task ShowSigningAsync()
    {
        int read = ++signingReads;
        signingOf = vcs.Repository;
        SigningSetup setup = await vcs.SigningAsync();
        if (read != signingReads)
        {
            return;
        }
        signing = setup;
        showingSigning = true;
        try
        {
            signOff.IsChecked = vcs.SignOff;
            sign.IsEnabled = setup.CanSign && vcs.Repository is not null;
            ShownWords.Set(signWith, TextBlock.TextProperty, setup.CanSign ? ToolWindowWords.SignWith(setup.KeyShown) : setup.IsSetUp ? ToolWindowWords.SignNoKey : ToolWindowWords.SignNotSetUp);
            if (!signTurned || !sign.IsEnabled)
            {
                sign.IsChecked = setup.CanSign && setup.Signs;
                signTurned = false;
            }
        }
        finally
        {
            showingSigning = false;
        }
    }

    /// <summary>How this commit is to be signed and signed off, as the window says it: Sign as git's config has it is left
    /// to the config.</summary>
    public CommitSigning Signing
    {
        get
        {
            bool signs = sign.IsChecked == true;
            return new CommitSigning(signs == (signing.CanSign && signing.Signs) ? null : signs, signOff.IsChecked == true);
        }
    }

    /// <summary>Whether this commit is to be signed.</summary>
    public bool Sign
    {
        get => sign.IsChecked == true;
        set => sign.IsChecked = value;
    }

    /// <summary>The Sign box's words: the key it signs with.</summary>
    public string SignWith => signWith.Text ?? string.Empty;

    /// <summary>Whether Sign can be turned on: git has a key to sign with.</summary>
    public bool CanSign => sign.IsEnabled;

    public bool SignOff
    {
        get => signOff.IsChecked == true;
        set => signOff.IsChecked = value;
    }

    /// <summary>Why the last commit was not made for its signing, as the window says it under the signing line; null
    /// while it says none.</summary>
    public string? Unsigned => unsigned.IsVisible ? unsigned.Text : null;

    private void OnChanged(object? sender, EventArgs e)
    {
        Fill();
        // The folder's working tree found, or another taken: how it signs is read for it.
        if (vcs.Repository != signingOf)
        {
            ShowSigning();
        }
    }

    /// <summary>What warns under Amend that the last commit is pushed already; null where nothing does.</summary>
    public string? AmendsPushed => pushed.IsVisible ? pushed.Text : null;

    /// <summary>The last commit moved: whether what Amend changes is pushed is looked at again.</summary>
    private void OnHistoryChanged(object? sender, EventArgs e)
    {
        IdeErrors.Observe(WarnOfPushedAsync());
        IdeErrors.Observe(FollowLastAsync(vcs, draft));
    }

    /// <summary>The message Amend gave follows the last commit where another was made meanwhile (an agent's, a terminal's), so none is
    /// amended with the message of the one before it; one the person wrote over stays.</summary>
    private async Task FollowLastAsync(VcsController git, CommitDraft of)
    {
        if (Amends(of) && await WentElsewhereAsync(git, of))
        {
            EndAmend(of);
            TakeGivenBack(of);
            return;
        }
        if (!Amends(of) || of.AmendGave is not { } gave || Typed(of) != gave.Given)
        {
            return;
        }
        string? last;
        try
        {
            last = await git.LastMessageAsync();
        }
        catch (GitUnreadException)
        {
            // Read again as the history moves; a commit is refused by git itself where it can't be amended.
            return;
        }
        if (last is not null && Amends(of) && of.AmendGave == gave && Typed(of) == gave.Given && last != gave.Given)
        {
            Type(of, last);
            of.AmendGave = (gave.Before, Typed(of));
        }
    }

    /// <summary>Whether another branch's last commit, or one that does not follow it with no branch checked out, stands where the one
    /// Amend was ticked for did: that one alone is to be amended. A branch made or named anew at it is no other.</summary>
    private async Task<bool> WentElsewhereAsync(VcsController git, CommitDraft of)
    {
        if (of.AmendsOn is not { } on)
        {
            return false;
        }
        (string? Branch, string? Commit) now = (git.Branch, git.HeadCommit);
        bool went = now.Commit != on.Commit && (now.Branch != on.Branch
            || now.Branch is null && on.Commit is { } was && git.Repository is { } repository && !await repository.IsMergedAsync(was));
        if (!Amends(of) || of.AmendsOn != on)
        {
            return false;
        }
        of.AmendsOn = now;
        return went;
    }

    /// <summary>What the form says of Amend as it is ticked: the buttons' words, and what it would change.</summary>
    private void ShowAmend()
    {
        ShownWords.Set(commit, ContentControl.ContentProperty, Amend ? ToolWindowWords.Amend : ToolWindowWords.CommitButton);
        ShownWords.Set(commitAndPush, ContentControl.ContentProperty, Amend ? ToolWindowWords.AmendAndPush : ActionTitles.CommitAndPush);
        IdeErrors.Observe(WarnOfPushedAsync());
        UpdateButtons();
        LookForLostMoves();
    }

    /// <summary>With Amend ticked, warns of a last commit a remote's branch has, which only a force push changes there: it stops
    /// nobody, so where git cannot say, nothing is said.</summary>
    private async Task WarnOfPushedAsync()
    {
        int look = ++pushedLooks;
        string? on = null;
        if (Amend && vcs.Repository is { } repository)
        {
            try
            {
                on = await repository.PushedToAsync();
            }
            catch (GitUnreadException unread)
            {
                IdeErrors.Write($"Whether the last commit is pushed did not read: {unread.Message}");
            }
        }
        if (look == pushedLooks)
        {
            pushed.IsVisible = on is not null;
            ShownWords.Set(pushed, TextBlock.TextProperty, on is null ? null : ToolWindowWords.AmendsPushed(Words.Verbatim(on)));
        }
    }

    /// <summary>Amend checked starts from the last commit's message, unless something is typed before git answers or Amend
    /// is unchecked by then, and unchecked takes that message away again; what was written over it since stays.</summary>
    private async Task AmendChangedAsync(VcsController git, CommitDraft of)
    {
        if (Amends(of))
        {
            of.AmendsOn = (git.Branch, git.HeadCommit);
            string typed = Typed(of);
            string? read;
            try
            {
                read = await git.LastMessageAsync();
            }
            catch (GitUnreadException unread)
            {
                // Not amended with a message the person never saw.
                git.Refuse(unread.Why);
                EndAmend(of);
                return;
            }
            if (read is { } last && typed.Trim().Length == 0 && Amends(of) && Typed(of) == typed)
            {
                Type(of, last);
                of.AmendGave = (typed, Typed(of));
            }
        }
        else
        {
            TakeGivenBack(of);
        }
    }

    /// <summary>The message Amend gave taken away again, for what was typed before it; what was written over it since stays.</summary>
    private void TakeGivenBack(CommitDraft of)
    {
        if (of.AmendGave is { } gave)
        {
            of.AmendGave = null;
            if (Typed(of) == gave.Given)
            {
                Type(of, gave.Before ?? string.Empty);
            }
        }
    }

    private void OnBusyChanged(object? sender, EventArgs e) => UpdateButtons();

    /// <summary>The Merge Conflicts group's Resolve link: the Conflicts dialog.</summary>
    public event EventHandler? ResolveRequested;

    /// <summary>Asks the person to agree (a title, the question, the button that agrees).</summary>
    public Func<Words, Words, Words, Task<bool>>? Confirm { get; set; }

    /// <summary>A conflicted file to merge, double-clicked.</summary>
    public event EventHandler<string>? MergeRequested;

    /// <summary>A file whose conflict was solved earlier in the merge, to be put in conflict again.</summary>
    public event EventHandler<string>? ReopenRequested;

    /// <summary>Show Diff's keys, as the Commit window takes them (<see cref="AppActions.KeysIn"/>), ahead of what they run
    /// elsewhere while a file is chosen.</summary>
    public bool TakesKey(KeyEventArgs e) => list.IsKeyboardFocusWithin && list.SelectedItem is CommitRow && AppActions.Presses(AppActions.ShowDiff, e);

    /// <summary>What a double-click or Enter opens: a conflicted file's merge, any other file's diff; a group or folder
    /// opens or closes.</summary>
    private void OpenChosen()
    {
        if (list.SelectedItem is CommitRow row)
        {
            Do(() => Open(row.Change), OneAlone);
        }
        else if (list.SelectedItem is CommitBranch branch)
        {
            Toggle(branch);
            list.Retell();
        }
    }

    /// <summary>Opens or closes a group or folder, kept so as the list is filled again.</summary>
    private void Toggle(ITreeRow row)
    {
        if (row is not CommitBranch branch)
        {
            return;
        }
        branch.IsExpanded = !branch.IsExpanded;
        if (branch.IsExpanded)
        {
            closed.Remove(branch.Key);
        }
        else
        {
            closed.Add(branch.Key);
        }
        rows.Follow(branch, () => TreeRows<ITreeRow>.Shown(branch.Children, ChildrenOf));
    }

    private static IEnumerable<ITreeRow>? ChildrenOf(ITreeRow row) => (row as CommitBranch)?.Children;

    /// <summary>Every file listed, open or not.</summary>
    private IEnumerable<CommitRow> Files => groups.SelectMany(g => g.Rows);

    /// <summary>The files selected and those under the groups and folders selected, each once.</summary>
    private IEnumerable<CommitRow> SelectedFiles() => (list.SelectedItems?.OfType<ITreeRow>() ?? [])
        .SelectMany(r => r is CommitBranch branch ? branch.Rows : r is CommitRow file ? [file] : [])
        .Distinct();

    private void Open(FileChange change)
    {
        if (change.Kind is ChangeKind.Conflicted)
        {
            MergeRequested?.Invoke(this, change.Path);
        }
        else
        {
            DiffRequested?.Invoke(this, change.Path);
        }
    }

    /// <summary>One changed file chosen in the list, which a diff following the choice shows (<see cref="Vcs.DiffTab.Follows"/>).</summary>
    public event EventHandler<string>? ChoiceMoved;

    /// <summary>Moves the choice to the next (1) or previous (-1) changed file as the list shows them, the diff following it;
    /// false where the choice is no file, or none comes after it that way.</summary>
    public bool StepChoice(int step)
    {
        CommitRow[] files = [.. rows.OfType<CommitRow>().Where(r => r.Change.Kind != ChangeKind.Conflicted)];
        int at = list.SelectedItem is CommitRow chosen ? Array.IndexOf(files, chosen) : -1;
        if (at < 0 || at + step < 0 || at + step >= files.Length)
        {
            return false;
        }
        list.SelectedItem = files[at + step];
        list.ScrollIntoView(files[at + step]);
        return true;
    }

    /// <summary>A file to open in the editor.</summary>
    public event EventHandler<string>? OpenRequested;

    /// <summary>One of the window's actions asked for by its button.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Changed files to move to the Trash.</summary>
    public event EventHandler<IReadOnlyList<string>>? DeleteRequested;

    /// <summary>Unversioned files to leave out of Git for good, by their paths in the repository's .gitignore.</summary>
    public event EventHandler<IReadOnlyList<string>>? IgnoreRequested;

    /// <summary>The rows chosen with the one the menu is for: every one when it is among them, else it alone.</summary>
    private IEnumerable<FileChange> ChosenChanges(CommitRow row)
    {
        List<CommitRow> chosen = [.. list.SelectedItems?.OfType<CommitRow>() ?? []];
        return chosen.Contains(row) ? chosen.Select(r => r.Change) : [row.Change];
    }

    /// <summary>A file's diff against the last commit, to show.</summary>
    public event EventHandler<string>? DiffRequested;

    /// <summary>Rollback pressed: the files to put back, once the person has said so.</summary>
    public event EventHandler<IReadOnlyList<FileChange>>? RollbackRequested;

    /// <summary>Rollback pressed where it puts nothing back, or a key on rows that can't do it: why.</summary>
    public event EventHandler<Words>? Refused;

    /// <summary>The files and the groups and folders over them, as the window shows them.</summary>
    public IReadOnlyList<object> Rows => rows;

    /// <summary>What is held back of the files of each repository, as the window keeps it; null keeps nothing.</summary>
    public Func<HeldBack?>? Held { get; set; }

    /// <summary>What is held back and the repository listed.</summary>
    private (HeldBack Kept, Git Repository)? HoldingBack =>
        Held?.Invoke() is { } kept && vcs.Repository is { } repository ? (kept, repository) : null;

    /// <summary>The files that go into the next commit.</summary>
    public IReadOnlyList<FileChange> Chosen => [.. Files.Where(r => r.IsChosen).Select(r => r.Change)];

    /// <summary>Gives a diff of a changed file against the last commit a box beside each change, for whether it goes in,
    /// the file's row found as the list stands; none while a merge's commit, which takes files whole, is under way.</summary>
    public void ConfigureDiff(string path, DiffView view)
    {
        // A file staged in part now may be staged whole or not at all by the time its diff is shown again.
        if (ChoosableRow(path) is null && !(Files.FirstOrDefault(r => PathNames.Same(r.Change.Path, path)) is { } row && TakesStagedPart(row)))
        {
            return;
        }
        view.ChooseForCommit(diff => ChoosableRow(path)?.ChosenIn(diff), (diff, index, take) => ChoosableRow(path)?.ChooseHunk(diff, index, take));
        CommitRow? followed = null;
        void Follow(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => view.RefreshCommitChoices();
        void Refollow(object? sender, EventArgs e)
        {
            if (followed is not null)
            {
                followed.PropertyChanged -= Follow;
            }
            followed = sender is null ? null : ChoosableRow(path);
            if (followed is not null)
            {
                followed.PropertyChanged += Follow;
            }
            view.RefreshCommitChoices();
        }
        view.AttachedToVisualTree += (_, _) =>
        {
            Listed += Refollow;
            Refollow(this, EventArgs.Empty);
        };
        view.DetachedFromVisualTree += (_, _) =>
        {
            Listed -= Refollow;
            Refollow(null, EventArgs.Empty);
        };
        if (view.IsAttachedToVisualTree())
        {
            Listed += Refollow;
            Refollow(this, EventArgs.Empty);
        }
    }

    /// <summary>The row of a changed file whose changes are chosen one by one: a text file modified or renamed, its mode as
    /// it was, no submodule, and none staged in part that goes in as staged, which its diff's stage buttons choose for.</summary>
    private CommitRow? ChoosableRow(string path) =>
        vcs.Merge.CommitsWhole ? null
        : Files.FirstOrDefault(r => PathNames.Same(r.Change.Path, path)) is { CanChoose: true, Change.ChangesApart: true } row && !TakesStagedPart(row)
            ? row : null;

    /// <summary>Whether a row's file goes in as git's index holds part of it, with no change of it chosen apart.</summary>
    private bool TakesStagedPart(CommitRow row) => row.Change.Staged == StagedState.Part && row.Partial is null && vcs.GoesInAsStaged(row.Change);

    public string Message
    {
        get => message.Text ?? string.Empty;
        set => message.Text = value;
    }

    public bool Amend
    {
        get => amend.IsChecked == true;
        set => amend.IsChecked = value;
    }

    /// <summary>Whether Amend can be turned on: git amends the last commit now.</summary>
    public bool CanAmend => amend.IsEnabled;

    /// <summary>Puts the keys in the message (the Commit shortcut), or while a rebase waits in Continue Rebase, or the list while
    /// that is greyed, once laid out: the form's scroller places the message in
    /// the tree only at its first layout, and a window just shown has had none.</summary>
    public void FocusMessage() => Avalonia.Threading.Dispatcher.UIThread.Post(
        () => (!RebaseWaits ? message : continueRebase.IsEffectivelyEnabled ? continueRebase : (InputElement)list).Focus(), Avalonia.Threading.DispatcherPriority.Loaded);

    /// <summary>A message from the history put in the box in place of what it held, the keys in it at its end.</summary>
    public void TakeMessage(string taken)
    {
        message.Text = taken;
        message.CaretIndex = taken.Length;
        FocusMessage();
    }

    /// <summary>Whether what has the keys is the message box, where the history's keys are its.</summary>
    public bool HasMessageKeys(object? focused) => focused is Visual inside && (inside == message || message.IsVisualAncestorOf(inside));

    /// <summary>A commit was made, with the message it took and the top of the repository it was made in.</summary>
    public event EventHandler<(string Top, string Message)>? Committed;

    /// <summary>Commits the chosen files with the message (pushing after when asked), as the window stands at the press, whichever
    /// repository is listed and whatever is typed by the time it is made; then empties the message where it is still that one
    /// (<see cref="Took"/>). Whether the commit was made, whatever came of the push.</summary>
    public async Task<bool> CommitAsync(bool push)
    {
        Pressed pressed = new(vcs, draft, vcs.Repository?.Root, Message, Amend, draft.AmendTurns, signTurned ? Sign : null);
        VcsController git = vcs;
        CommitSigning signs = Signing;
        CommitRow[] listed = [.. Files];
        string? first = movesOffer.IsVisible && MovesFirst && !Amend ? (MovesMessage.Trim().Length > 0 ? MovesMessage : draft.MovesWritten) : null;
        // A merge's commit takes in every change but those left out, which stay changes, once the person agrees.
        bool excluding = git.Merge.CommitsWhole && !pressed.Amends && git.Conflicts.Count == 0
            && listed.Any(r => r.CanChoose && r.CheckState != true && r.Change.Kind is not ChangeKind.Unversioned);
        if (excluding && Confirm is { } ask
            && !await ask(ToolWindowWords.ExcludedFromMerge, ToolWindowWords.ExcludeFromMerge, ToolWindowWords.CommitButton))
        {
            return false;
        }
        // Begun before what is held back is waited for: a commit pressed meanwhile shows under way at once.
        if (git.BeginCommit(listed.Count(r => r.IsChosen || resolving.ContainsKey(r)), out Working? work) is not null)
        {
            return false;
        }
        using Working? held = work;
        going.UnionWith(listed);
        try
        {
            await Task.WhenAll([.. resolving.Values]);
            foreach (CommitRow row in vcs == git ? unfound.Keys.Where(Files.Contains).ToArray() : [])
            {
                Resolve(row);
            }
            while (RowsNow().Any(resolving.ContainsKey))
            {
                await Task.WhenAll([.. resolving.Values]);
            }
        }
        finally
        {
            going.ExceptWith(listed);
        }
        CommitRow[] rowsNow = RowsNow();
        if (unfound.FirstOrDefault(u => rowsNow.Contains(u.Key)) is { Key: { } unknown, Value: var why })
        {
            git.Refuse(VcsWords.HeldBackUnread(Words.Verbatim(unknown.Change.Name), why));
            return false;
        }
        Dictionary<string, PartialCommit> partial = PartialOf(rowsNow);
        CommitResult made = await git.CommitAsync([.. rowsNow.Where(r => r.IsChosen).Select(r => r.Change)], pressed.Message, pressed.Amends, push, signing: signs, partial: partial,
            movesFirst: first, begun: work, committed: () => Took(pressed, partial));
        pressed.Draft.Unsigned = !made.Commit.Succeeded && SigningFailure.Begins(made.Commit.Message) ? made.Commit.Message : null;
        if (pressed.Draft == draft)
        {
            unsigned.Text = draft.Unsigned;
            unsigned.IsVisible = draft.Unsigned is not null;
        }
        return made.Commit.Succeeded;

        // The list may have been filled again since the press, or with another repository's files.
        CommitRow[] RowsNow() => draft == pressed.Draft ? [.. Files] : listed;
    }

    /// <summary>A commit as it was pressed: where, and what the form said then.</summary>
    private sealed record Pressed(VcsController Git, CommitDraft Draft, string? Top, string Message, bool Amends, int Turns, bool? Sign)
    {
        /// <summary>Whether the message is one the person wrote, not a merge's as git wrote it.</summary>
        public bool Wrote { get; } = Message != Draft.Prefilled;
    }

    /// <summary>A commit was made, its push still to come: its message goes to the history and out of the box, and Amend and Sign go back,
    /// but what was typed or turned since the press stays, as it is the next commit's. Amend ticked since means the commit just
    /// made, whose message stays for it.</summary>
    private void Took(Pressed pressed, Dictionary<string, PartialCommit> partial)
    {
        CommitDraft of = pressed.Draft;
        // What a part left out of the commit is held back as stays so.
        restoring = true;
        try
        {
            foreach (CommitRow row in Files.Where(r => partial.TryGetValue(r.Change.Path, out PartialCommit? submitted) && ReferenceEquals(r.Partial, submitted)))
            {
                row.IsChosen = false;
                ListUnder(row, held: true);
            }
        }
        finally
        {
            restoring = false;
        }
        if (pressed.Wrote && pressed.Top is { } top)
        {
            Committed?.Invoke(this, (top, pressed.Message));
        }
        if (pressed.Amends && of.AmendTurns == pressed.Turns)
        {
            EndAmend(of);
        }
        bool same = Typed(of) == pressed.Message;
        of.AmendGave = Amends(of) ? same ? (string.Empty, pressed.Message) : of.AmendGave : null;
        if (same && !Amends(of))
        {
            Type(of, string.Empty);
        }
        if (of != draft)
        {
            of.Sign = of.Sign == pressed.Sign ? null : of.Sign;
        }
        else if ((signTurned ? Sign : null) == pressed.Sign)
        {
            signTurned = false;
            ShowSigning();
        }
    }

    private Dictionary<string, PartialCommit> Partial() => PartialOf(Files);

    private static Dictionary<string, PartialCommit> PartialOf(IEnumerable<CommitRow> files) => files.Where(r => r.IsChosen && r.Partial is not null)
        .ToDictionary(r => r.Change.Path, r => r.Partial!, PathNames.Comparer);

    /// <summary>Whether the window offers to commit the chosen files' moves first, as git would lose one of them.</summary>
    public bool OffersMovesFirst => movesOffer.IsVisible;

    /// <summary>Why it offers to commit the moves first, as it says it; null while it offers nothing.</summary>
    public string? MovesSaid => movesOffer.IsVisible ? movesSaid.Text : null;

    /// <summary>Whether the moves go first, in a commit of their own, where the window offers it.</summary>
    public bool MovesFirst
    {
        get => movesFirst.IsChecked == true;
        set => movesFirst.IsChecked = value;
    }

    /// <summary>The message of the moves' own commit, as written in its box.</summary>
    public string MovesMessage
    {
        get => movesMessage.Text ?? string.Empty;
        set => movesMessage.Text = value;
    }

    /// <summary>Looks again, where what it was of changed, for chosen moves git would lose committed with their edits, off
    /// the window's thread, and offers to commit the moves first where it finds one; the latest look's answer wins.</summary>
    private void LookForLostMoves()
    {
        IReadOnlyList<FileChange> chosen = Amend || vcs.Merge.CommitsWhole ? [] : Chosen;
        string moved = string.Join('\0', chosen.Where(c => c.From is not null).Select(c => $"{c.From}\0{c.Path}"));
        if (lostOf is { } last && ReferenceEquals(last.Changes, vcs.Changes) && last.Chosen == moved)
        {
            return;
        }
        lostOf = (vcs.Changes, moved);
        IdeErrors.Observe(LookForLostMovesAsync(chosen, ++lostLooks));
    }

    private async Task LookForLostMovesAsync(IReadOnlyList<FileChange> chosen, int look)
    {
        IReadOnlyList<FileChange> lost = chosen.Any(c => c.From is not null) ? await vcs.LostMovesAsync(chosen, Partial()) : [];
        if (look != lostLooks)
        {
            return;
        }
        movesOffer.IsVisible = lost.Count > 0 && !RebaseWaits;
        if (lost.Count == 0)
        {
            return;
        }
        ShownWords.Set(movesSaid, TextBlock.TextProperty, lost is [{ } one] ? ToolWindowWords.MoveLost(one.Name, Moved(one)) : ToolWindowWords.MovesLost(lost.Count));
        List<FileChange> moves = [.. chosen.Where(c => c.From is not null && !Partial().ContainsKey(c.Path))];
        string written = moves is [{ } only] ? $"{(InPlace(only) ? "Rename" : "Move")} {Path.GetFileName(only.From)} to {(InPlace(only) ? only.Name : Shown(only.Path))}"
            : $"{(moves.All(InPlace) ? "Rename" : "Move")} {Plural.Of(moves.Count, "file")}";
        // The window's own words follow the moves, in English as a commit's message stays; what the person typed stays.
        if (MovesMessage.Length == 0 || MovesMessage == draft.MovesWritten)
        {
            MovesMessage = written;
        }
        draft.MovesWritten = written;

        Words Moved(FileChange change) => InPlace(change) ? ToolWindowWords.RenamedFrom(Words.Verbatim(Path.GetFileName(change.From) ?? string.Empty)) : ToolWindowWords.MovedFrom(Words.Verbatim(Shown(change.From!)));
        static bool InPlace(FileChange change) => Path.GetDirectoryName(change.From) == Path.GetDirectoryName(change.Path);
        string Shown(string path) => vcs.Repository is { } repository ? repository.Relative(path) : Path.GetFileName(path);
    }

    /// <summary>Rollback of the files selected (those under a group or folder selected too), else of those chosen: refused where a chosen file goes in only in part, as
    /// a rollback puts back whole files, or where git cannot write one out here (<see cref="RollbackOf"/>).</summary>
    private void RollbackChosenOrSelected()
    {
        (IReadOnlyList<FileChange> changes, Words? refused) = RollbackOf();
        if (refused is not null)
        {
            Refused?.Invoke(this, refused);
            return;
        }
        RollbackRequested?.Invoke(this, changes);
    }

    /// <summary>What Rollback puts back, the files selected else those chosen, or why it puts back none of them.</summary>
    private (IReadOnlyList<FileChange> Changes, Words? Refused) RollbackOf()
    {
        if (!SelectedFiles().Any() && Files.FirstOrDefault(r => r.Partial is not null) is { } part)
        {
            return ([], ToolWindowWords.RollbackWhole(part.Change.Name));
        }
        IReadOnlyList<FileChange> changes = RollbackTargets();
        return (changes, vcs.WhyNotRollback(changes));
    }

    /// <summary>The files selected, else those ticked.</summary>
    private IReadOnlyList<FileChange> RollbackTargets() =>
        SelectedFiles().ToArray() is { Length: > 0 } selected ? [.. selected.Select(r => r.Change).Distinct()] : Chosen;

    /// <summary>Rollback greyed where it would put back a file git cannot write out here, its tip saying why.</summary>
    private void UpdateRollback() => ToolButtons.Grey(rollback, vcs.WhyNotRollback(RollbackTargets()));

    /// <summary>Why a file's own item (Go to Source, Delete…) cannot act on changes of which one deleted its file; null where it can.</summary>
    private static Words? Deleted(IReadOnlyList<FileChange> changes) => changes.Any(c => c.Kind is ChangeKind.Deleted) ? Refusals.FileDeleted : null;

    /// <summary>Why what shows one file (its diff, its merge, the file itself) greys with several rows chosen; null with one.</summary>
    private Words? OneAlone => list.SelectedItems is { Count: > 1 } ? Refusals.OneRowAlone : null;

    /// <summary>Runs what a key asks for on the files chosen, or says why not, as its menu item's tip does.</summary>
    private void Do(Action run, Words? whyNot)
    {
        if (whyNot is null)
        {
            run();
        }
        else
        {
            Refused?.Invoke(this, whyNot);
        }
    }

    /// <summary>Delete on the files chosen, those under a folder chosen among them, once the person agrees.</summary>
    private void DeleteChosen()
    {
        FileChange[] going = [.. SelectedChanges.Where(c => c.Kind is not ChangeKind.Conflicted)];
        Do(() => DeleteRequested?.Invoke(this, [.. going.Select(c => c.Path)]), going.Length == 0 ? Refusals.NoRowChosen : Deleted(going));
    }

    /// <summary>Lists the status again in place: a file still changed as it was keeps its row, its box and whether it is
    /// selected, so a refresh with nothing new (the window coming to the front, a save) leaves the list as it was, and
    /// what Rollback acts on with it. A file changed another way (modified, now deleted) is selected again by path. Under
    /// Group by Directory each group's files are listed under their folders; a group or folder closed stays closed.</summary>
    private void Fill()
    {
        if (!PathNames.Comparer.Equals(vcs.Repository?.Root, draftOf))
        {
            // The folder's repository found, or another in its place.
            KeepDraft();
            groups = [];
            branches = [];
            TakeDraft();
        }
        HashSet<string> selected = [.. list.SelectedItems?.OfType<CommitRow>().Select(r => r.Change.Path) ?? []];
        Dictionary<FileChange, CommitRow> kept = [];
        Dictionary<string, CommitBranch> was = branches.ToDictionary(b => b.Key);
        KeepBoxes();
        foreach (CommitRow row in Files)
        {
            kept.TryAdd(row.Change, row);
        }
        IReadOnlyList<FileChange> changes = vcs.Changes;
        // A file no longer changed, committed elsewhere or put back, has its box forgotten: changed again, it goes in as any does.
        if (vcs.Repository is { } repository && vcs.ChangesOf is { } of && PathNames.Same(of, repository.Root))
        {
            HashSet<string> listed = new(changes.Select(c => c.Path), PathNames.Comparer);
            foreach (string gone in draft.Boxes.Keys.Where(path => !listed.Contains(path)).ToArray())
            {
                draft.Boxes.Remove(gone);
            }
        }
        List<CommitGroup> filled = [];
        List<CommitBranch> under = [];
        (HeldBack Kept, Git Repository)? holding = HoldingBack;
        // A merge's commit takes or leaves each file whole.
        bool whole = vcs.Merge.CommitsWhole;
        // Set before the rows' depths move, as a row shown hears its depth change and shows its folder by it.
        grouped = vcs.GroupsByDirectory;
        Group(MergeConflicts, [.. changes.Where(c => c.Kind is ChangeKind.Conflicted).OrderBy(c => c.Path, NameOrder.Instance).Select(c => Row(c, false))]);
        IEnumerable<FileChange> tracked = changes.Where(c => c.Kind is not (ChangeKind.Unversioned or ChangeKind.Conflicted)).OrderBy(c => c.Path, NameOrder.Instance);
        HashSet<FileChange> underHeld = [.. tracked.Where(UnderHeld)];
        Group(ChangesGroup, [.. tracked.Where(c => !underHeld.Contains(c)).Select(c => Row(c, true, held: HeldOf(c)))]);
        Group(UnversionedGroup, [.. changes.Where(c => c.Kind is ChangeKind.Unversioned).OrderBy(c => c.Path, NameOrder.Instance).Select(c => Row(c, false))]);
        Group(HeldBackGroup, [.. tracked.Where(underHeld.Contains).Select(c => Row(c, true, held: HeldOf(c)))]);

        groups = filled;
        branches = under;
        foreach (CommitBranch branch in branches)
        {
            branch.IsExpanded = !closed.Contains(branch.Key);
        }
        rows.Show([.. TreeRows<ITreeRow>.Shown(groups, ChildrenOf)]);
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i] is CommitRow row && selected.Contains(row.Change.Path) && !list.Selection.IsSelected(i))
            {
                list.Selection.Select(i);
            }
        }
        placeholder.SayNone(ToolWindowWords.NoChanges, vcs.Repository is null ? vcs.NoRepository : vcs.Unread is { } why ? ToolWindowWords.GitCouldNotRead(why) : null);
        bool creates = vcs.Repository is null && vcs.WhyNotCreate is null;
        placeholder.Offer(creates ? AppActions.CreateRepository : null, ActionTitles.CreateRepository);
        placeholder.IsVisible = rows.Count == 0;
        // Nothing of the form can be used before there is a repository, and the window is its empty state's.
        form.IsVisible = vcs.Repository is not null;
        underWay.IsVisible = vcs.Merge.UnderWay is not null;
        ShownWords.Set(underWayText, TextBlock.TextProperty, vcs.Merge.UnderWay);
        // Greyed while git would refuse it, and taken off, so the commit that finishes what is under way can be made.
        if (vcs.WhyNotAmend is not null || RebaseWaits)
        {
            amend.IsChecked = false;
        }
        ToolButtons.Grey(amend, vcs.WhyNotAmend);
        ShowSteps();
        continueRebase.IsVisible = vcs.Merge.Operation is MergeOperation.Rebase;
        // Only where it stopped for conflicts: at an edit its commit is made already.
        skipCommit.IsVisible = RebaseWaits;
        ShownWords.Set(abort, ContentControl.ContentProperty, AbortOf(vcs.Merge.Operation)?.Title);
        // A merge under way gives the commit that finishes it the message git wrote for it, until it ends.
        string? merging = vcs.Merge.CommitsWhole ? vcs.Merge.Message : null;
        if (merging is not null && Message.Trim().Length == 0 && merging != draft.Prefilled)
        {
            Message = merging;
            draft.Prefilled = merging;
        }
        else if (merging is null && draft.Prefilled is not null)
        {
            if (Message == draft.Prefilled)
            {
                Message = string.Empty;
            }
            draft.Prefilled = null;
        }
        Recount();
        WantLines();
        Listed?.Invoke(this, EventArgs.Empty);

        HeldFile? HeldOf(FileChange change) => holding is { } h ? h.Kept.Of(h.Repository, change) : null;

        // A row listed already stays where it is; a new one goes under Held Back where its file is held back whole.
        bool UnderHeld(FileChange change) => kept.TryGetValue(change, out CommitRow? listed) ? listed.ListedHeld : Whole(HeldOf(change));

        // One held in part stays under Changes, but in a merge's commit, which takes no part of a file.
        bool Whole(HeldFile? held) => held is not null && (held.Changes is null || whole);

        CommitRow Row(FileChange change, bool byDefault, HeldFile? held = null)
        {
            if (kept.Remove(change, out CommitRow? same))
            {
                // Unticked, as all it made was held, it may make more by now, which goes in.
                if (held is { Changes: not null } && !whole && same.CheckState is false && !resolving.ContainsKey(same))
                {
                    Resolve(same);
                }
                return same;
            }
            // Never in: conflicted, nothing to commit here, or held back whole or in a merge; held in part: in but for its changes, once found.
            CommitRow row = new(change, held is not null ? held.Changes is not null && !whole
                : draft.Boxes.TryGetValue(change.Path, out (bool Chosen, bool New) before) && before.New == (change.Kind is ChangeKind.Unversioned) ? before.Chosen
                // A new file git began tracking since, or a file it stopped tracking, takes its new group's box.
                : byDefault)
            {
                ListedHeld = Whole(held),
            };
            row.PropertyChanged += (_, e) =>
            {
                if (!choosing && e.PropertyName != nameof(CommitRow.Depth))
                {
                    Recount();
                }
                if (e.PropertyName == nameof(CommitRow.CheckState))
                {
                    Hold(row);
                }
            };
            // Its changes held found in it, or a hold whose change went and came back seen to be that change.
            if (held is not null && (held.Gone is not null || held.Changes is not null && !whole))
            {
                Resolve(row);
            }
            return row;
        }

        void Group(string name, CommitRow[] members)
        {
            if (members.Length == 0)
            {
                return;
            }
            int at = under.Count;
            IReadOnlyList<ITreeRow> children = vcs.GroupsByDirectory ? Folders(name, FolderTree<CommitRow>.Of(members, r => ChangedFileRow.Folder(vcs.Repository?.Relative(r.Change.Path) ?? r.Change.Path)), 1) : Flat(members);
            CommitGroup group = Kept(new CommitGroup(name, members, children));
            filled.Add(group);
            under.Insert(at, group);
        }

        static IReadOnlyList<ITreeRow> Flat(CommitRow[] members)
        {
            foreach (CommitRow member in members)
            {
                member.Depth = 1;
            }
            return members;
        }

        // Folders come before files, each by name.
        IReadOnlyList<ITreeRow> Folders(string key, FolderTree<CommitRow> tree, int depth)
        {
            List<ITreeRow> children = [];
            foreach ((string shown, FolderTree<CommitRow> inner) in tree.Shown())
            {
                string path = key + "/" + shown;
                int at = under.Count;
                IReadOnlyList<ITreeRow> below = Folders(path, inner, depth + 1);
                CommitFolder made = Kept(new CommitFolder(path, shown, depth, [.. inner.All()], below));
                under.Insert(at, made);
                children.Add(made);
            }
            foreach (CommitRow file in tree.Files)
            {
                file.Depth = depth;
                children.Add(file);
            }
            return children;
        }

        // The row shown before for the same group or folder shown alike (its depth, name and rows), so it stays selected.
        T Kept<T>(T made)
            where T : CommitBranch =>
            was.TryGetValue(made.Key, out CommitBranch? before) && before is T same && same.Depth == made.Depth && same.Name == made.Name
                && same.Rows.SequenceEqual(made.Rows) && same.Children.SequenceEqual(made.Children)
                ? same : made;
    }

    /// <summary>A file's box set by the person: unticked whole or in part, what stays out is held back for its repository, the
    /// file under Held Back where none of it goes in; ticked, it goes in again under Changes.</summary>
    private void Hold(CommitRow row)
    {
        if (restoring || !row.CanChoose || row.Change.Kind is ChangeKind.Unversioned || HoldingBack is not { } holding)
        {
            return;
        }
        if (row.IsFollowing)
        {
            ListUnder(row, held: row.CheckState is false);
            return;
        }
        unfound.Remove(row);
        string root = holding.Repository.Root;
        string path = holding.Repository.Relative(row.Change.Path);
        if (row.CheckState is true)
        {
            holding.Kept.Release(root, path);
        }
        else if (row.CheckState is false)
        {
            holding.Kept.Hold(root, path);
            holding.Kept.ReadChanges(vcs, [row.Change.Path]);
        }
        else if (row.Partial is { } part)
        {
            holding.Kept.Hold(root, path, HeldBack.ChangesOf(part.Diff, part.Diff.Hunks.Where(h => !part.Hunks.Contains(h))));
        }
        ListUnder(row, held: row.CheckState is false && holding.Kept.Of(root, path) is not null);
    }

    /// <summary>Lists a file under Held Back, or under Changes, where it is not there yet.</summary>
    private void ListUnder(CommitRow row, bool held)
    {
        if (held != row.ListedHeld)
        {
            row.ListedHeld = held;
            Regroup();
        }
    }

    /// <summary>The list filled again once the boxes being set now are, so a file no longer held back leaves Held Back.</summary>
    private void Regroup()
    {
        if (regrouping)
        {
            return;
        }
        regrouping = true;
        UiThread.Post(() =>
        {
            regrouping = false;
            Fill();
        });
    }

    /// <summary>What is held back of a file found in it as it is now (<see cref="HeldBack.NowAsync"/>), and its box set to
    /// leave it out: with nothing held any more, the file goes in whole and leaves Held Back; where git could not say what is
    /// held, all of it stays out, and a commit is refused until it can.</summary>
    private void Resolve(CommitRow row)
    {
        Task found = Found();
        if (!found.IsCompleted)
        {
            resolving[row] = found;
        }
        IdeErrors.Observe(found);

        async Task Found()
        {
            try
            {
                if (HoldingBack is not { } holding)
                {
                    return;
                }
                HeldNow? now;
                try
                {
                    now = await holding.Kept.NowAsync(vcs, row.Change, vcs.Merge.CommitsWhole);
                }
                catch (GitUnreadException unread)
                {
                    unfound[row] = unread.Why;
                    restoring = true;
                    row.IsChosen = false;
                    restoring = false;
                    ListUnder(row, held: true);
                    return;
                }
                unfound.Remove(row);
                if (!going.Contains(row) && (HoldingBack is null || !Files.Contains(row)))
                {
                    return;
                }
                restoring = true;
                try
                {
                    if (now is null)
                    {
                        row.IsChosen = true;
                        ListUnder(row, held: false);
                    }
                    else if (now is { Diff: { } diff, Hunks: { } held })
                    {
                        row.HoldOut(diff, held);
                        ListUnder(row, held: row.CheckState is false);
                    }
                }
                finally
                {
                    restoring = false;
                }
            }
            finally
            {
                resolving.Remove(row);
            }
        }
    }

    /// <summary>The group of the files unticked whole, kept so for the repository, at the foot of the list.</summary>
    public const string HeldBackGroup = "Held Back";

    /// <summary>Files to stage (true) or unstage, from their menu, each once.</summary>
    public event EventHandler<(IReadOnlyList<FileChange> Changes, bool Stage)>? StageRequested;

    /// <summary>The list filled again, after a read of the status.</summary>
    public event EventHandler? Listed;

    /// <summary>Why files can't be staged (or unstaged): git's index holds them whole already (or holds nothing of them), or
    /// they can't be at all (<see cref="VcsController.WhyNotStage"/>).</summary>
    public Words? WhyNotStage(IReadOnlyList<FileChange> changes, bool stage) => vcs.WhyNotStage(changes)
        ?? (stage && changes.All(c => c.Staged == StagedState.Whole && !c.MovedOnlyInIndex) ? ToolWindowWords.StagedWhole(changes.Count)
        : !stage && changes.All(c => c.Staged == StagedState.None) ? ToolWindowWords.NothingStaged(changes.Count)
        : null);

    /// <summary>The files selected and those under the groups and folders selected, for Stage and Unstage's keys.</summary>
    public IReadOnlyList<FileChange> SelectedChanges => [.. SelectedFiles().Select(r => r.Change).Distinct()];

    /// <summary>Whether the files selected are staged whole, as their tags say, so Stage's keys unstage them.</summary>
    public bool SelectedStaged => SelectedFiles().ToArray() is { Length: > 0 } selected
        && selected.All(r => r.Change.Staged == StagedState.Whole && r.Change.HoldsStaged);

    /// <summary>Whether rows' boxes are being set together, so no row's change counts the groups until all have.</summary>
    private bool choosing;

    /// <summary>How many rows the groups' counts have looked at, a measure of what a box costs: a group ticked whole is
    /// counted once, however many rows it has.</summary>
    public long RowsCounted { get; private set; }

    /// <summary>Sets rows' boxes as one change: the groups are counted once, after them all.</summary>
    private void Choose(IEnumerable<CommitRow> chosen, bool to)
    {
        choosing = true;
        try
        {
            // What each box holds back or lets go is kept once, after them all.
            if (Held?.Invoke() is { } kept)
            {
                kept.Together(SetEach);
            }
            else
            {
                SetEach();
            }
        }
        finally
        {
            choosing = false;
        }
        Recount();

        void SetEach()
        {
            foreach (CommitRow row in chosen)
            {
                row.IsChosen = to;
            }
        }
    }

    /// <summary>Each group's and folder's box and the buttons follow the rows' boxes, the deepest folders first.</summary>
    private void Recount()
    {
        for (int i = branches.Count - 1; i >= 0; i--)
        {
            RowsCounted += branches[i].Children.Count;
            branches[i].Update();
        }
        Total();
        UpdateButtons();
        LookForLostMoves();
    }

    /// <summary>Whether a rebase waits for its conflicts, when git takes no commit but the rebase's own.</summary>
    private bool RebaseWaits => vcs.Merge is { Operation: MergeOperation.Rebase, Stop: null };

    /// <summary>What can be done of what is under way: while a rebase waits, Continue Rebase (greyed until its conflicts are
    /// solved), Skip Commit and Abort Rebase as buttons in place of the message, its options and Commit; else links over them.
    /// The first two wait for the folder's trust.</summary>
    private void ShowSteps()
    {
        bool waits = RebaseWaits;
        foreach (Control part in (Control[])[options, message, buttons])
        {
            part.IsVisible = !waits;
        }
        foreach (Button step in (Button[])[continueRebase, skipCommit, abort])
        {
            step.Classes.Set(StyleClasses.Link, !waits);
        }
        continueRebase.Classes.Set(StyleClasses.Primary, waits);
        steps.ItemSpacing = waits ? Gaps.Normal : Gaps.Wide;
        steps.Margin = new Thickness(0, waits ? Gaps.Tight : 0, 0, waits ? ListRow.TextStart : 0);
        ToolButtons.Grey(continueRebase, waits && vcs.Conflicts.Count > 0 ? VcsWords.ResolveToContinue : vcs.WhyNotUntrusted);
        ToolButtons.Grey(skipCommit, vcs.WhyNotUntrusted);
    }

    /// <summary>Commit and Commit and Push… greyed while no commit can be made (and the push while none can go), their tips
    /// saying why as a press would.</summary>
    private void UpdateButtons()
    {
        Words? why = vcs.Repository is null ? vcs.NoRepository : vcs.WhyNotCommit(groups.Any(g => g.IsChosen != false), Message, Amend);
        foreach (Button button in (Button[])[commit, commitAndPush])
        {
            Words? refused = button == commitAndPush ? why ?? vcs.WhyNotRemote : why;
            ToolButtons.Grey(button, refused);
            // Off while a commit (or a stash, a rollback) runs, so a second press cannot start another on git's index lock.
            button.IsEnabled = refused is null && !vcs.IsBusy;
        }
        UpdateRollback();
    }

    private const string MergeConflicts = "Merge Conflicts";

    private const string ChangesGroup = "Changes";

    private const string UnversionedGroup = "Unversioned Files";

    /// <summary>A group's words, by the name it is known by.</summary>
    private static Words GroupWords(string name) => name switch
    {
        ChangesGroup => ToolWindowWords.ChangesGroup,
        UnversionedGroup => ToolWindowWords.UnversionedGroup,
        HeldBackGroup => ToolWindowWords.HeldBackGroup,
        _ => ToolWindowWords.ConflictsGroup,
    };

    /// <summary>What git is in the middle of as the Commit window says it; null with nothing under way.</summary>
    public string? UnderWay => underWay.IsVisible ? underWayText.Text : null;

    /// <summary>The Abort action of what is under way, by its id and title; null with nothing to abort.</summary>
    private static (string Id, Words Title)? AbortOf(MergeOperation operation) => operation switch
    {
        MergeOperation.Rebase => (AppActions.AbortRebase, ActionTitles.AbortRebase),
        MergeOperation.Merge => (AppActions.AbortMerge, ActionTitles.AbortMerge),
        MergeOperation.CherryPick => (AppActions.AbortCherryPick, ActionTitles.AbortCherryPick),
        MergeOperation.Revert => (AppActions.AbortRevert, ActionTitles.AbortRevert),
        _ => null,
    };

    /// <summary>A row for whichever group, folder or file the list hands its container, set in by its depth: a group's or
    /// folder's chevron, box, name and count (a folder with its icon; Merge Conflicts with its Resolve link and no box), or
    /// a file's box and line (a conflicted file's with no box: it is resolved first). A box follows its item while shown,
    /// and a click on it chooses the item it shows, a group's or folder's every file under it.</summary>
    private Control Row()
    {
        RowExpander toggle = RowExpander.Of<ITreeRow>(Toggle);
        CheckBox box = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Hair, 0) };
        Button resolve = new() { Classes = { StyleClasses.Link }, [ShownWords.ContentProperty] = ToolWindowWords.Resolve, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        resolve.Click += (_, _) => ResolveRequested?.Invoke(this, EventArgs.Empty);
        FolderLine branchLine = new(resolve);
        TextBlock branchName = branchLine.Name;
        ChangedFileRow shown = new() { Line = { Margin = default } };
        Panel content = new() { Children = { branchLine.Line, shown.Line } };
        DockPanel.SetDock(toggle, Dock.Left);
        DockPanel.SetDock(box, Dock.Left);
        DockPanel row = new() { Height = ListRow.Height, Children = { toggle, box, content } };
        RowPeer.Ticks(row, box);
        bool setting = false;
        string? nameColour = null;
        box.IsCheckedChanged += (_, _) =>
        {
            if (setting)
            {
                return;
            }
            // A box showing part ticks whole, its group's, folder's or file's every change going in.
            if (row.DataContext is CommitBranch branch)
            {
                Choose(branch.Rows.Where(r => r.CanChoose), branch.IsChosen is null || box.IsChecked != false);
            }
            else if (row.DataContext is CommitRow file)
            {
                file.IsChosen = file.CheckState is null || box.IsChecked == true;
            }
        };
        return row.Showing<ITreeRow>(item =>
        {
            setting = true;
            row.Margin = ListRow.Indent(item.Depth);
            toggle.Expands = item.Expands;
            toggle.IsOpen = item.IsExpanded;
            branchLine.ShowIn(shown, item is CommitBranch);
            // Held Back says its hold lasts, and a box showing part how many of the file's changes it holds back.
            ShownWords.Set(branchLine.Line, ToolTip.TipProperty, item is CommitGroup { Name: HeldBackGroup } ? ToolWindowWords.HeldBackTip : null);
            ShownWords.Set(box, ToolTip.TipProperty, item is CommitRow { Partial: { } part }
                ? ToolWindowWords.ChangesHeldBack(held: part.Diff.Hunks.Count - part.Hunks.Count, all: part.Diff.Hunks.Count) : null);
            bool boxed = false;
            if (item is CommitBranch branch)
            {
                bool conflicts = branch is CommitGroup { Name: MergeConflicts };
                // A group none of whose files can be chosen (a submodule's own changes alone) has no box either.
                boxed = !conflicts && branch.CanChoose;
                box.IsChecked = branch.IsChosen;
                CommitFolder? folder = branch as CommitFolder;
                if (folder is not null)
                {
                    branchLine.ShowFolder(folder.Name, branch.IsExpanded, branch.Rows.Count, branch.Lines);
                }
                else
                {
                    branchLine.ShowGroup(GroupWords(((CommitGroup)branch).Name), branch.Rows.Count, branch.Lines);
                }
                branchName.Classes.Set(StyleClasses.Strong, folder is null);
                branchName.Resource(TextBlock.ForegroundProperty, ref nameColour, conflicts ? TokenKeys.Vcs_File_Conflicted : null);
                resolve.IsVisible = conflicts;
            }
            else if (item is CommitRow file)
            {
                boxed = file.CanChoose;
                box.IsChecked = file.CheckState;
                ShowFile(shown, file.Change, vcs.Repository, file.Lines, underFolders: grouped);
                // A merge's commit takes files whole, whatever the index holds of them.
                shown.ShowStaged(file.Change.HoldsStaged && !vcs.Merge.CommitsWhole ? file.Change.Staged : StagedState.None);
                shown.ShowPart(file.Partial);
            }
            box.IsVisible = boxed;
            content.Margin = new Thickness(boxed ? 0 : BoxRoom, 0, 0, 0);
            setting = false;
        });
    }

    /// <summary>The files as this window lists them, without their boxes, for Rollback's question to name: each with the
    /// lines of its whole change as the working tree has it, which is what a rollback takes back.</summary>
    internal static Control FileList(IReadOnlyList<FileChange> changes, VcsController vcs)
    {
        StackPanel lines = new() { Margin = new Thickness(Gaps.Normal, Gaps.Hair) };
        List<(ChangedFileRow Row, FileChange Change, FileVersions? Versions)> rows = [];
        foreach (FileChange change in changes.OrderBy(c => c.Kind is ChangeKind.Unversioned).ThenBy(c => c.Path, NameOrder.Instance))
        {
            ChangedFileRow row = new() { Line = { Margin = default } };
            rows.Add((row, change, FileVersions.Between(change, FileVersions.Head, FileVersions.WorkingTree)));
            lines.Children.Add(row.Line);
        }
        Show();
        lines.AttachedToVisualTree += (_, _) =>
        {
            if (LinesText.AreShown(lines))
            {
                vcs.Lines.Want(lines, [.. rows.Select(r => r.Versions).OfType<FileVersions>()], Show);
            }
        };

        void Show()
        {
            foreach ((ChangedFileRow row, FileChange change, FileVersions? versions) in rows)
            {
                ShowFile(row, change, vcs.Repository, versions is { } of ? vcs.Lines.Of(of)?.Lines : null);
            }
        }

        return new Border
        {
            Classes = { StyleClasses.Framed },
            MaxHeight = (24 * 8) + 6,
            Child = new ScrollViewer { Content = lines, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled },
        };
    }

    /// <summary>Shows a changed file in a line, its folder from the repository's top, none where it is listed under its
    /// folders.</summary>
    private static void ShowFile(ChangedFileRow line, FileChange change, Git? repository, LinesChanged? lines, bool underFolders = false)
    {
        // A change with nothing to commit here says why in its folder's place.
        line.Show(change, repository, change.Uncommittable?.Shown ?? (underFolders ? string.Empty : null), lines);
        Words kind = ChangedFileRow.WordOf(change.Kind);
        Words path = Words.Verbatim(change.Path);
        ShownWords.Set(line.Line, ToolTip.TipProperty, change.From is { } from ? ToolWindowWords.MovedTip(kind, Words.Verbatim(from), path)
            : change.Uncommittable is { } why ? ToolWindowWords.UncommittableTip(kind, path, why)
            : ToolWindowWords.ChangeTip(kind, path));
    }
}
