using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Vcs;

namespace Passenger.App.ToolWindows;

/// <summary>A stash's row in the Commit window's Stashes, which opens to the files it holds.</summary>
public sealed class StashNode(StashInfo stash) : Observable, ITreeRow
{
    private bool isExpanded;

    public StashInfo Stash { get; } = stash;

    /// <summary>What the stash's subject says: its message and the branch it was made on.</summary>
    public StashSaid Said { get; } = stash.Said;

    /// <summary>The files the stash holds, once read; null until then.</summary>
    public IReadOnlyList<FileChange>? Files { get; set; }

    /// <summary>Its files' rows as last listed (<see cref="ChangedFileTree.Rows"/>).</summary>
    internal IReadOnlyList<ITreeRow> Below { get; set; } = [];

    public int Depth => 0;

    public bool Expands => true;

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }
}

/// <summary>The Commit window's Stashes: every stash, the newest first, by its message, the branch it was made on and when,
/// each opening to the files it holds (its new files among them), listed and acted on as every changed file is
/// (<see cref="ChangedFileTree"/>), a file's diff opened by a double click or Enter; and for
/// the stash chosen, what Pop, Apply and Drop do, in words and in git's, with their buttons. Stash Changes… puts the changes
/// away; the list follows the repository as it changes while shown.</summary>
public sealed class StashesView : DockPanel
{
    private VcsController vcs;
    private readonly TreeList list;
    private readonly TreeRows<ITreeRow> rows = [];

    /// <summary>The folders closed under the stashes, each stash's by its commit.</summary>
    private readonly HashSet<string> closed = new(StringComparer.Ordinal);

    /// <summary>Whether the files were last listed under their folders.</summary>
    private bool grouped;
    private readonly EmptyState empty = new();
    private readonly GitPreview whatItDoes = new();
    private readonly Button pop;
    private readonly Button apply;
    private readonly Button drop;
    private readonly Border actions;
    private List<StashNode> roots = [];
    private bool stale = true;
    private bool running;
    private int loads;

    public StashesView(VcsController git)
    {
        vcs = git;
        // It holds the keys only where its list has no row to give them to, never as a stop of Tab's.
        Focusable = true;
        KeyboardNavigation.SetIsTabStop(this, false);
        list = new TreeList { Classes = { StyleClasses.Tree }, ItemsSource = rows };
        ReusedRows.Use(list, Row);
        TreeKeys.Attach<ITreeRow>(list, Toggle, row =>
        {
            Diff(row);
            return row is ChangedFile;
        }, new ListActs
        {
            Remove = () => Act(DropChosen),
            Files = row => (row as ChangedFile)?.Change.Path,
            Copied = row => row is ChangedFile file ? file.Change.Path : (row as StashNode)?.Said.Message,
            Source = () => Open(list.SelectedItem as ChangedFile),
        });
        list.SelectionChanged += (_, _) => Lay();
        ListMenus.Attach(list, Menu);
        pop = new Button { [ShownWords.ContentProperty] = ToolWindowWords.PopStash, Classes = { StyleClasses.Primary } };
        pop.Click += (_, _) => Act(() => Chosen is { } stash ? UnstashAsync(stash, pop: true) : Task.CompletedTask);
        apply = new Button { [ShownWords.ContentProperty] = ToolWindowWords.ApplyStash };
        apply.Click += (_, _) => Act(() => Chosen is { } stash ? UnstashAsync(stash, pop: false) : Task.CompletedTask);
        drop = new Button { [ShownWords.ContentProperty] = ToolWindowWords.DropStash };
        drop.Click += (_, _) => Act(DropChosen);
        actions = new Border
        {
            [DockProperty] = Dock.Bottom,
            BorderThickness = Hairlines.Above,
            Padding = new Thickness(ListRow.TextStart, Gaps.Normal, ListRow.TextStart, ListRow.TextStart),
            Child = new StackPanel
            {
                Spacing = Gaps.Normal,
                Children =
                {
                    whatItDoes,
                    new WrapPanel { ItemSpacing = Gaps.Normal, LineSpacing = Gaps.Normal, Children = { pop, apply, drop } },
                },
            },
        };
        actions.Bind(Border.BorderBrushProperty, actions.GetResourceObservable(TokenKeys.Divider));
        Tools = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = Gaps.Hair,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                ToolButtons.Of(AppActions.Stash, IconKeys.Add, ActionTitles.Stash, action => ActionRequested?.Invoke(this, action)),
                ToolButtons.Of(AppActions.StashesRefresh, IconKeys.Rerun, ToolWindowWords.Refresh, action => ActionRequested?.Invoke(this, action)),
                ToolButtons.Of(AppActions.ShowDiff, IconKeys.Diff, ActionTitles.ShowDiff, _ => Diff(list.SelectedItem)),
                new GroupByButton(() => vcs.GroupsByDirectory, action => ActionRequested?.Invoke(this, action)).Button,
            },
        };
        Children.Add(actions);
        Children.Add(new Panel { Children = { list, empty } });
        empty.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        vcs.Changed += OnChanged;
        vcs.KeptChanged += OnKept;
        AttachedToVisualTree += (_, _) =>
        {
            if (stale)
            {
                IdeErrors.Observe(LoadAsync());
            }
        };
        Lay();
        LinesText.Follow(this, WantLines);
    }

    /// <summary>The buttons the Commit window's toolbar shows while the stashes are: Stash Changes…, Refresh, Show Diff, Group By.</summary>
    public StackPanel Tools { get; }

    /// <summary>The rows shown, top to bottom.</summary>
    public IReadOnlyList<ITreeRow> Rows => rows;

    /// <summary>The stashes as last read, the newest first.</summary>
    public IReadOnlyList<StashInfo> Stashes => [.. roots.Select(r => r.Stash)];

    /// <summary>The stash chosen, or the one whose file is chosen.</summary>
    public StashInfo? Chosen => HolderOf(list.SelectedItem)?.Stash;

    /// <summary>The stash a row is of: its own, or the one its file or folder stands under.</summary>
    private static StashNode? HolderOf(object? row) => row switch
    {
        StashNode stash => stash,
        ChangedFile file => file.Of as StashNode,
        ChangedFolder folder => folder.Of as StashNode,
        _ => null,
    };

    public Button PopButton => pop;

    public Button ApplyButton => apply;

    public Button DropButton => drop;

    /// <summary>What Pop, Apply and Drop do with the stash chosen, a sentence each.</summary>
    public IReadOnlyList<string> WhatItDoes => whatItDoes.Sentences;

    /// <summary>The same in git's words.</summary>
    public string GitWords => whatItDoes.GitWords;

    /// <summary>What it says while nothing is listed.</summary>
    public string? Placeholder => empty.IsVisible ? empty.Text : null;

    /// <summary>A file of a stash to show beside what it was before the stash.</summary>
    public event EventHandler<(StashInfo Stash, FileChange File)>? DiffRequested;

    /// <summary>A file asked for as it is now, by its path.</summary>
    public event EventHandler<string>? OpenRequested;

    /// <summary>Drops a stash once the person agrees, done when it is dropped or kept; the window's.</summary>
    public Func<StashInfo, Task>? Drop { get; set; }

    /// <summary>One of the window's actions asked for by its button (Stash Changes…).</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>The menu of the row chosen: Pop, Apply and Drop… of its stash, and what every changed file's offers.</summary>
    private IReadOnlyList<Control> Menu()
    {
        if (Chosen is not { } stash)
        {
            return [];
        }
        List<Control> items =
        [
            ListMenus.Item(ToolWindowWords.PopStash, () => Act(() => UnstashAsync(stash, pop: true)), WhyNotUnstash),
            ListMenus.Item(ToolWindowWords.ApplyStash, () => Act(() => UnstashAsync(stash, pop: false)), WhyNotUnstash),
            ListMenus.Item(ToolWindowWords.DropStash, () => Act(DropChosen), WhyNotUnstash),
        ];
        if (list.SelectedItem is ChangedFile file)
        {
            items.Add(new Separator());
            items.AddRange(ChangedFileTree.Menu(file.Change, () => Diff(file), () => Open(file)));
        }
        return items;
    }

    /// <summary>Asks for a file's diff, where the row is one.</summary>
    private void Diff(object? row)
    {
        if (row is ChangedFile { Of: StashNode of } file)
        {
            DiffRequested?.Invoke(this, (of.Stash, file.Change));
        }
    }

    private void Open(ChangedFile? file)
    {
        if (file is { Change: { Kind: not ChangeKind.Deleted } change })
        {
            OpenRequested?.Invoke(this, change.Path);
        }
    }

    /// <summary>Lists another folder's stashes from now on.</summary>
    public void Bind(VcsController next)
    {
        vcs.Changed -= OnChanged;
        vcs.KeptChanged -= OnKept;
        vcs = next;
        vcs.Changed += OnChanged;
        vcs.KeptChanged += OnKept;
        roots = [];
        rows.Show([]);
        OnChanged(this, EventArgs.Empty);
    }

    /// <summary>Gives the chosen row the keys, as a click on it does.</summary>
    public void FocusRows() => ListKeys.Hold(list);

    /// <summary>Chooses a stash by its place in the list, or one of its files by name, opening the stash.</summary>
    public async Task ChooseAsync(int index, string? file = null)
    {
        if (index >= roots.Count)
        {
            return;
        }
        StashNode stash = roots[index];
        if (file is null)
        {
            list.SelectedItem = stash;
            return;
        }
        if (!stash.IsExpanded)
        {
            await OpenAsync(stash, chooses: true);
        }
        list.SelectedItem = rows.FirstOrDefault(r => r is ChangedFile named && named.Of == stash && named.Change.Name == file);
    }

    /// <summary>Reads the stashes again, the one chosen and those open kept by their commits, an open one's files read again.</summary>
    public async Task LoadAsync()
    {
        int load = ++loads;
        stale = false;
        List<StashNode> made = [];
        Words? unread = null;
        try
        {
            IReadOnlyList<StashInfo> stashes = await vcs.StashesAsync();
            HashSet<string> open = [.. roots.Where(r => r.IsExpanded).Select(r => r.Stash.Commit)];
            made = [.. stashes.Select(s => new StashNode(s))];
            foreach (StashNode stash in made.Where(s => open.Contains(s.Stash.Commit)))
            {
                stash.Files = await vcs.StashFilesAsync(stash.Stash);
                stash.IsExpanded = true;
            }
        }
        catch (GitUnreadException failed)
        {
            unread = ToolWindowWords.GitCouldNotRead(failed.Why);
        }
        if (load != loads)
        {
            return;
        }
        roots = made;
        ListRows();
        empty.SayNone(ToolWindowWords.NothingStashed, vcs.Repository is null ? vcs.NoRepository : unread);
        empty.Offer(vcs.Repository is null || unread is not null ? null : AppActions.Stash, ActionTitles.Stash);
        empty.IsVisible = roots.Count == 0;
        Lay();
        WantLines();
    }

    /// <summary>Lists the stashes and what is open under them as the folder groups its changed files, the row chosen kept.</summary>
    private void ListRows()
    {
        object? was = list.SelectedItem;
        (string? commit, string? file) = (HolderOf(was)?.Stash.Commit, (was as ChangedFile)?.Change.Path);
        grouped = vcs.GroupsByDirectory;
        foreach (StashNode stash in roots)
        {
            stash.Below = stash.Files is null ? [] : FilesOf(stash);
        }
        rows.Show([.. TreeRows<ITreeRow>.Shown(roots, Under)]);
        list.SelectedItem = rows.FirstOrDefault(r => file is not null && r is ChangedFile at && at.Change.Path == file && HolderOf(at)?.Stash.Commit == commit)
            ?? rows.FirstOrDefault(r => r is StashNode stash && stash.Stash.Commit == commit) ?? rows.FirstOrDefault();
    }

    private IReadOnlyList<ITreeRow> FilesOf(StashNode stash) =>
        ChangedFileTree.Rows(stash.Files!, grouped, RelativeOf, closed, change => LinesOf(stash, change), depth: 1, key: stash.Stash.Commit, of: stash);

    private static IReadOnlyList<ITreeRow>? Under(ITreeRow row) => row is StashNode stash ? stash.Below : ChangedFileTree.ChildrenOf(row);

    private string RelativeOf(string path) => vcs.Repository?.Relative(path) ?? path;

    /// <summary>The files listed again as Group by Directory turns.</summary>
    private void OnKept(object? sender, EventArgs e)
    {
        if (grouped != vcs.GroupsByDirectory)
        {
            ListRows();
        }
    }

    /// <summary>Opens or closes a stash, its files read as it first opens, or a folder of one.</summary>
    private void Toggle(ITreeRow row)
    {
        if (row is ChangedFolder folder)
        {
            ChangedFileTree.Turn(folder, closed);
            rows.Follow(folder, () => TreeRows<ITreeRow>.Shown(folder.Children, Under));
            ReusedRows.ShowAgain(list);
            return;
        }
        if (row is not StashNode node)
        {
            return;
        }
        if (node.IsExpanded)
        {
            node.IsExpanded = false;
            rows.Close(node);
            list.SelectedItem = node;
            return;
        }
        IdeErrors.Observe(OpenAsync(node, chooses: !list.IsOpeningAll));
    }

    private async Task OpenAsync(StashNode node, bool chooses)
    {
        try
        {
            node.Files ??= await vcs.StashFilesAsync(node.Stash);
        }
        catch (GitUnreadException unread)
        {
            vcs.Refuse(unread.Why);
            return;
        }
        if (node.IsExpanded || !rows.Contains(node))
        {
            return;
        }
        node.IsExpanded = true;
        node.Below = FilesOf(node);
        rows.Open(node, TreeRows<ITreeRow>.Shown(node.Below, Under));
        if (chooses)
        {
            list.SelectedItem = node;
        }
        Lay();
        WantLines();
    }

    /// <summary>Has the lines of the open stashes' files counted, the names standing without them until they are.</summary>
    private void WantLines()
    {
        if (LinesText.AreShown(this))
        {
            vcs.Lines.Want(this, [.. roots.Where(r => r is { IsExpanded: true, Files: not null }).SelectMany(r => r.Files!.Select(f => FileVersions.In(r.Stash, f))).OfType<FileVersions>()], () =>
            {
                foreach (ChangedFolder folder in rows.OfType<ChangedFolder>())
                {
                    folder.Total(change => LinesOf((StashNode)folder.Of!, change));
                }
                ReusedRows.ShowAgain(list);
            });
        }
    }

    /// <summary>The lines a stash changed in a file, and whether they are known.</summary>
    private (bool Known, LinesChanged? Lines) LinesOf(StashNode stash, FileChange change) =>
        !LinesText.AreShown(this) ? (false, null) : FileVersions.In(stash.Stash, change) is not { } versions ? (true, null)
            : vcs.Lines.Of(versions) is { } counted ? (true, counted.Lines) : (false, null);

    private void OnChanged(object? sender, EventArgs e)
    {
        stale = true;
        if (VisualRoot is not null)
        {
            IdeErrors.Observe(LoadAsync());
        }
    }

    /// <summary>Runs one of the stash's actions unless one runs, the buttons greyed meanwhile, then reads the list again.</summary>
    private void Act(Func<Task> action) => IdeErrors.Observe(ActingAsync(action));

    private async Task ActingAsync(Func<Task> action)
    {
        if (running)
        {
            return;
        }
        running = true;
        Lay();
        try
        {
            await action();
        }
        finally
        {
            running = false;
        }
        await LoadAsync();
        // The keys come back to the stashes acted in, so Undo there takes back what was done, though its button has gone.
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not InputElement { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } focused
            || !this.IsVisualAncestorOf(focused))
        {
            // A list with no rows takes no keys of its own: the view holds them.
            if (!ListKeys.Hold(list))
            {
                Focus();
            }
        }
    }

    private Task UnstashAsync(StashInfo stash, bool pop) => vcs.UnstashAsync(stash, pop);

    private Task DropChosen() => Chosen is { } stash && Drop is { } drop ? drop(stash) : Task.CompletedTask;

    private Words? WhyNotUnstash => vcs.IsBusy || running ? VcsWords.GitBusy : null;

    /// <summary>What the chosen stash's buttons do, said again, the buttons greyed with why where none is chosen or Git is busy.</summary>
    private void Lay()
    {
        StashNode? stash = HolderOf(list.SelectedItem) is { } node ? roots.FirstOrDefault(r => r.Stash.Commit == node.Stash.Commit) : null;
        Words? why = stash is null ? ToolWindowWords.ChooseStashFirst : WhyNotUnstash;
        foreach (Button button in (Button[])[pop, apply, drop])
        {
            ToolButtons.Grey(button, why);
        }
        actions.IsVisible = roots.Count > 0;
        string place = stash is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"stash@{{{stash.Stash.Index}}}");
        whatItDoes.Show(Sentences(stash), stash is null ? null : Words.Verbatim($"git stash pop {place}\ngit stash apply {place}\ngit stash drop {place}"));
    }

    /// <summary>Pop's, Apply's and Drop's words for a stash: what it puts back, as far as its files are read.</summary>
    private static IEnumerable<Words> Sentences(StashNode? stash)
    {
        if (stash is null)
        {
            yield return ToolWindowWords.ChooseStash;
            yield break;
        }
        Words what = stash.Files is { } files ? Held(files) : ToolWindowWords.ItsChanges;
        yield return ToolWindowWords.PopPutsBack(what);
        yield return ToolWindowWords.StashConflicts;
        yield return ToolWindowWords.DropDeletes;
    }

    /// <summary>A stash's files as Pop names them: the changes to some, the new files apart.</summary>
    private static Words Held(IReadOnlyList<FileChange> files)
    {
        string[] changed = [.. files.Where(f => f.Kind is not ChangeKind.Unversioned).Select(f => f.Name)];
        string[] added = [.. files.Where(f => f.Kind is ChangeKind.Unversioned).Select(f => f.Name)];
        Words? changes = changed.Length == 0 ? null : ToolWindowWords.ChangesTo(FewNames.Of(changed));
        Words? news = added.Length == 0 ? null : ToolWindowWords.NewFiles(added.Length, FewNames.Of(added));
        return changes is not null && news is not null ? ToolWindowWords.ChangesAndNew(changes, news) : changes ?? news ?? ToolWindowWords.NothingHeld;
    }

    /// <summary>A row for whichever the list hands its container: a stash's chevron, its message, and the branch it was made on and
    /// when, muted; or a file's or folder's as every tree of changed files shows it.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<StashNode>(Toggle);
        TextBlock message = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock detail = ListRow.BesideText();
        ShrinkingRow stashLine = new() { Height = ListRow.Height, Children = { chevron, message, detail } };
        ChangedFileTreeRow changed = new(Toggle);
        Panel row = new() { Children = { stashLine, changed.Row } };
        return row.Showing<ITreeRow>(item =>
        {
            stashLine.IsVisible = item is StashNode;
            changed.Row.IsVisible = item is not StashNode;
            if (item is not StashNode node)
            {
                StashNode of = HolderOf(item)!;
                changed.Show(item, opens: true, grouped, f => ChangedFileRow.Folder(RelativeOf(f.Path)), vcs.Repository, f => LinesOf(of, f).Lines);
                return;
            }
            chevron.Expands = true;
            chevron.IsOpen = node.IsExpanded;
            message.Text = node.Said.Message;
            ShownWords.Set(detail, TextBlock.TextProperty, Made(node.Stash));
        });
    }

    /// <summary>What a stash's row says after its message: the branch it was made on, where it was on one, and when.</summary>
    internal static Words Made(StashInfo stash) => Moments.Words(stash.Time, MomentParts.Recent) is var when && stash.Said.Branch is { } branch ? ToolWindowWords.StashedOn(branch, when) : when;
}
