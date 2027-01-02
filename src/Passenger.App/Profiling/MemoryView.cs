using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>A memory snapshot as the Memory page lists it, with whether it still keeps its objects as last read.</summary>
public sealed class SnapshotRow(MemorySnapshot snapshot) : Observable
{
    private Words? gone = snapshot.Gone;

    public MemorySnapshot Snapshot { get; } = snapshot;

    /// <summary>Why its objects were let go of, or null while it keeps them.</summary>
    public Words? Gone
    {
        get => gone;
        private set => Set(ref gone, value);
    }

    /// <summary>Reads again whether it keeps its objects.</summary>
    public void Follow() => Gone = Snapshot.Gone;
}

/// <summary>The profiler window's Memory page: the run's memory snapshots on the left, only the newest keeping their
/// objects, Delete removing one; on the right the chosen one's types, a comparison of two (Compare with…), or an object
/// set opened from either, with its objects, Shortest Paths to Roots and Key Retention Paths; above it the trail of what
/// was opened, to go back along, and the filter that narrows the list shown by the words of its rows (<see cref="ListFilter"/>):
/// the types' words kept from a snapshot to another and to a comparison, an object set's lists each their own, kept with
/// the set along the trail. What takes a while on a large heap (a comparison, an object set's paths) is worked out off
/// the UI thread.</summary>
public sealed class MemoryView : DockPanel
{
    private const double NumberWidth = 104;

    /// <summary>The least a table's first column keeps (a type's name, an object's, a path's), the table scrolling sideways
    /// where its place is narrower: a row's name is the first thing it shows, at the smallest window too.</summary>
    public const double NameLeast = 200;

    private readonly ObservableCollection<SnapshotRow> snapshots = [];
    private readonly ListBox snapshotList;
    private readonly StackPanel crumbs;
    private readonly StackPanel actions;
    private readonly TextBlock summary;
    private readonly EmptyState waiting;
    private readonly CellGrid types;
    private readonly CellGrid deltas;
    private readonly CellGrid objects;
    private readonly MeasuredTree<RetentionNode> paths;
    private readonly CellGrid keyPaths;
    private readonly TextBox filter = SearchBox.Finding(ProfilingWords.FilterTypes);
    /// <summary>What the filter holds over a snapshot's or a comparison's types, the same on every such page.</summary>
    private string typesFilter = string.Empty;
    /// <summary>What each table says in place of its rows where the filter leaves none.</summary>
    private readonly Dictionary<CellGrid, EmptyState> noneFits = [];
    /// <summary>Each list's rows in their order, before the filter narrows them.</summary>
    private IReadOnlyList<HeapType> typeOrder = [];
    private IReadOnlyList<TypeDelta> deltaOrder = [];
    private IReadOnlyList<RetentionPath> keyPathOrder = [];
    /// <summary>The object set whose objects are listed, or null.</summary>
    private ObjectSet? listedSet;
    /// <summary>The set whose objects the list holds now, a pass over another's still under way meanwhile.</summary>
    private ObjectSet? objectsShown;
    /// <summary>The filter's pass over a set's objects while one is under way, which a later key's ends, as leaving the set
    /// does; and what the next waits for (<see cref="HoldNextObjectsPass"/>).</summary>
    private CancellationTokenSource? objectsPass;
    private (Task Until, TaskCompletionSource Holding)? objectsHeld;
    /// <summary>What waits for the objects to follow the filter's words (<see cref="WhenLanded"/>).</summary>
    private Action? objectsLanded;
    /// <summary>A set's pages: its objects, its shortest paths to roots, its key retention paths.</summary>
    private readonly ToolTabs.Strip<int> setTabs = new() { Margin = new Thickness(Gaps.Normal, 0, Gaps.Normal, Gaps.Tight), [DockProperty] = Dock.Top };
    private readonly Control typePage;
    private readonly Control deltaPage;
    private readonly DockPanel setPage;
    private readonly Control objectsPage;
    private readonly Control pathsPage;
    private readonly Control keyPathsPage;
    private readonly List<Page> trail = [];
    private int loading;
    private int typeSort;
    private int deltaSort;
    private readonly ColumnTitles typeTitles;
    private readonly ColumnTitles deltaTitles;

    /// <summary>An action its empty state's link asks the window for (Get Memory Snapshot).</summary>
    public event EventHandler<string>? ActionRequested;

    public MemoryView()
    {
        snapshotList = new ListBox
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = snapshots,
        };
        ReusedRows.Use(snapshotList, Row);
        snapshotList.SelectionChanged += (_, _) =>
        {
            if (snapshotList.SelectedItem is SnapshotRow { Snapshot: var snapshot } && (trail.Count == 0 || trail[0] is not SnapshotPage { Snapshot: var shown } || shown != snapshot))
            {
                Go([new SnapshotPage(snapshot)]);
            }
        };
        ListKeys.Act(snapshotList, new ListActs
        {
            Remove = () =>
            {
                if (snapshotList.SelectedItem is SnapshotRow { Snapshot: var chosen })
                {
                    Remove(chosen);
                }
            },
        });
        ListMenus.Attach(snapshotList, () => snapshotList.SelectedItem is not SnapshotRow { Snapshot: var chosen } ? [] :
        [
            ListMenus.Remove(ProfilingWords.RemoveSnapshot, () => Remove(chosen)),
        ]);
        Border left = new() { [DockProperty] = Dock.Left, Width = 230, Child = snapshotList, BorderThickness = Hairlines.After };
        left.Bind(Border.BorderBrushProperty, left.GetResourceObservable(TokenKeys.Divider));
        Children.Add(left);

        crumbs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Tight, VerticalAlignment = VerticalAlignment.Center };
        actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, VerticalAlignment = VerticalAlignment.Center };
        TypedText.Hear(filter, Narrow);
        // The trail, the filter and the actions a bar's height, what the page shows under them; in a narrow window, in rows.
        ToolFlow head = ToolBars.Flow(Gaps.Small, crumbs, ToolFlow.Spring(), filter, actions);
        head.Margin = new Thickness(Gaps.Wide, 0, Gaps.Normal, 0);
        head.MinHeight = ToolBars.Height;
        summary = MutedText.CaptionWrapped(string.Empty);
        summary.Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Small);
        Border top = ToolBars.Top(new StackPanel { Children = { head, summary } });

        ColumnTitles typeTable = ColumnTitles.OfNumbers((ProfilingWords.TypeColumn, 0), (ProfilingWords.ObjectsColumn, NumberWidth), (ProfilingWords.BytesColumn, NumberWidth),
            (ProfilingWords.RetainedBytesColumn, NumberWidth + 16));
        typeTitles = typeTable.Sorting(SortTypes);
        types = Framed(typeTitles, ProfilingWords.NoTypeFits, out typePage);
        types.RowActed += (_, _) => OpenType();

        ColumnTitles deltaTable = ColumnTitles.OfNumbers((ProfilingWords.TypeColumn, 0), (ProfilingWords.ObjectsDeltaColumn, NumberWidth), (ProfilingWords.BytesDeltaColumn, NumberWidth),
            (ProfilingWords.NewObjectsColumn, NumberWidth), (ProfilingWords.NewBytesColumn, NumberWidth), (ProfilingWords.DeadObjectsColumn, NumberWidth),
            (ProfilingWords.DeadBytesColumn, NumberWidth), (ProfilingWords.SurvivedObjectsColumn, NumberWidth + 16));
        deltaTitles = deltaTable.Sorting(SortDeltas);
        deltas = Framed(deltaTitles, ProfilingWords.NoTypeFits, out deltaPage);
        deltas.RowActed += (_, _) => OpenDelta(Kind.New);

        ColumnTitles objectTable = ColumnTitles.OfNumbers((ProfilingWords.ObjectColumn, 0), (ProfilingWords.AddressColumn, NumberWidth + 16), (ProfilingWords.BytesColumn, NumberWidth),
            (ProfilingWords.RetainedBytesColumn, NumberWidth + 16));
        objects = Framed(objectTable, ProfilingWords.NoObjectFits, out objectsPage);
        objects.RowActed += (_, _) => OpenObject();

        paths = new MeasuredTree<RetentionNode>(PathColumns, node => node.Children, new TreeLook<RetentionNode>
        {
            TopStrong = true,
            StrongBefore = node => node.Root is { } root ? root.KindWords.Shown.Length : 0,
            Tip = node => node.TextWords,
            NameLeast = NameLeast,
            Order = TreeLook<RetentionNode>.AsGiven,
            Named = ProfilingWords.PathsToRootsTab,
        });
        pathsPage = paths.Table;

        ColumnTitles keyTable = ColumnTitles.OfNumbers((ProfilingWords.KeyPathColumn, 0), (ProfilingWords.ObjectsColumn, NumberWidth), (ProfilingWords.RetainedBytesColumn, NumberWidth + 16));
        keyPaths = Framed(keyTable, ProfilingWords.NoKeyPathFits, out keyPathsPage);
        ShownWords.Set(keyPaths, AutomationProperties.NameProperty, ProfilingWords.KeyPathsTab);
        ListFilter.Over(filter, [types, deltas, objects, keyPaths], () => Current switch
        {
            ComparisonPage => deltas,
            SetPage { Tab: 2 } => keyPaths,
            SetPage => objects,
            _ => types,
        }, landing: WhenLanded);

        setTabs.Add(0, ProfilingWords.ObjectsTab);
        setTabs.Add(1, ProfilingWords.PathsToRootsTab);
        setTabs.Add(2, ProfilingWords.KeyPathsTab);
        setTabs.Chosen += (_, tab) => ShowTab(tab);
        setPage = new DockPanel { Children = { setTabs, new Panel { Children = { objectsPage, pathsPage, keyPathsPage } } } };

        waiting = new EmptyState();
        waiting.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        Children.Add(top);
        Children.Add(new Panel { Children = { typePage, deltaPage, setPage, waiting } });
        Show(null);
    }

    /// <summary>The run's memory snapshots, the oldest first.</summary>
    public IReadOnlyList<MemorySnapshot> Snapshots => [.. snapshots.Select(r => r.Snapshot)];

    /// <summary>The snapshots' rows as listed.</summary>
    public IReadOnlyList<SnapshotRow> SnapshotRows => snapshots;

    /// <summary>The list of snapshots, for a person's keys.</summary>
    public ListBox SnapshotList => snapshotList;

    /// <summary>The snapshot whose types are shown, or null.</summary>
    public MemorySnapshot? Snapshot => Current is SnapshotPage page ? page.Snapshot : null;

    /// <summary>The comparison shown, or null.</summary>
    public SnapshotComparison? Comparison => Current is ComparisonPage page ? page.Comparison : null;

    /// <summary>The object set shown, or null.</summary>
    public ObjectSet? Set => Current is SetPage page ? page.Set : null;

    /// <summary>The rows as listed now: the snapshot's types, the comparison's, the set's objects, its paths' steps (as far
    /// as they are open) and its key retention paths.</summary>
    public IReadOnlyList<HeapType> TypeRows => RowsOf<HeapType>(types);

    public IReadOnlyList<TypeDelta> DeltaRows => RowsOf<TypeDelta>(deltas);

    public IReadOnlyList<HeapObject> ObjectRows => RowsOf<HeapObject>(objects);

    /// <summary>Holds the filter's next pass over a set's objects, on its worker before it reads one, until
    /// <paramref name="until"/> ends, for a test of what the window does meanwhile: done once it is held.</summary>
    public Task HoldNextObjectsPass(Task until)
    {
        TaskCompletionSource holding = new(TaskCreationOptions.RunContinuationsAsynchronously);
        objectsHeld = (until, holding);
        return holding.Task;
    }

    public IReadOnlyList<MeasuredRow<RetentionNode>> PathRows => paths.Rows;

    /// <summary>Whether a set's shortest paths to roots show, the page's one tree.</summary>
    public bool PathsShown => Current is SetPage { Tab: 1 };

    /// <summary>Raised as the page or a set's tab shown changes, which may show the paths or hide them.</summary>
    public event EventHandler? PathsShownChanged;

    /// <summary>Every step of the paths opened, at every depth.</summary>
    public void ExpandAll() => paths.ExpandAll();

    /// <summary>Every step of the paths closed.</summary>
    public void CollapseAll() => paths.CollapseAll();

    public IReadOnlyList<RetentionPath> KeyPathRows => RowsOf<RetentionPath>(keyPaths);

    /// <summary>A table's rows as listed now.</summary>
    private static IReadOnlyList<T> RowsOf<T>(CellGrid grid) => (grid.Table as ListedTable<T>)?.Items ?? [];

    /// <summary>The trail of what was opened, as its crumbs read: "Snapshot #2 › New objects of the type Item".</summary>
    public string Trail => string.Join(" › ", trail.Select(p => p.Crumb.English));

    public string Summary => summary.Text ?? string.Empty;

    /// <summary>What the page says while its work is under way, or why it shows nothing.</summary>
    public string Waiting => waiting.IsVisible ? waiting.Text ?? string.Empty : string.Empty;

    /// <summary>The filter's words.</summary>
    public string Filter
    {
        get => filter.Text ?? string.Empty;
        set => filter.Text = value;
    }

    /// <summary>The filter's field, for a person's keys.</summary>
    public TextBox FilterBox => filter;

    /// <summary>What the list shown says in place of its rows, or null while it lists some.</summary>
    public string? NoneFits => noneFits.Values.FirstOrDefault(n => n.IsEffectivelyVisible)?.Text;

    /// <summary>Compare with…'s menu as last opened.</summary>
    public MenuFlyout? CompareMenu { get; private set; }

    /// <summary>The tables, for a person's keys and clicks.</summary>
    public CellGrid TypesGrid => types;

    public CellGrid DeltasGrid => deltas;

    public CellGrid ObjectsGrid => objects;

    /// <summary>Which of the object set's views is shown: its objects (0), Shortest Paths to Roots (1), Key Retention Paths (2).</summary>
    public int SetTab => setTabs.HasChoice ? setTabs.Choice : -1;

    /// <summary>The tabs over a chosen set: its objects, their shortest paths to the roots, their key retention paths.</summary>
    public ToolTabs.Strip<int> SetTabs => setTabs;

    /// <summary>A snapshot taken: listed and shown, the rows of those it had the run let go of saying so. The first of a run
    /// puts the earlier run's away, which it cannot be compared with.</summary>
    public void Add(MemorySnapshot snapshot)
    {
        if (snapshot.Number == 1)
        {
            Clear();
        }
        SnapshotRow row = new(snapshot);
        snapshots.Add(row);
        foreach (SnapshotRow listed in snapshots)
        {
            listed.Follow();
        }
        snapshotList.SelectedItem = row;
    }

    /// <summary>Removes a snapshot: listed no more and its objects let go at once, what was opened from it going too, the
    /// snapshot after it (else before) shown in its place.</summary>
    public void Remove(MemorySnapshot snapshot)
    {
        int at = snapshots.ToList().FindIndex(r => r.Snapshot == snapshot);
        if (at < 0)
        {
            return;
        }
        snapshot.Remove();
        snapshots.RemoveAt(at);
        if (!trail.Any(p => p.Holds(snapshot)))
        {
            return;
        }
        if (snapshots.Count == 0)
        {
            Go([]);
            return;
        }
        snapshotList.SelectedItem = snapshots[Math.Min(at, snapshots.Count - 1)];
    }

    /// <summary>Puts every snapshot away, their objects let go: the folder whose runs they were of has ended.</summary>
    public void Clear()
    {
        foreach (SnapshotRow row in snapshots)
        {
            row.Snapshot.Remove();
        }
        snapshots.Clear();
        Go([]);
    }

    /// <summary>Chooses a row in its table: a snapshot's type, a comparison's, or an object set's object.</summary>
    public void Choose(object row)
    {
        CellGrid grid = row is TypeDelta ? deltas : row is HeapObject ? objects : types;
        for (int at = 0; grid.Table is { } table && at < table.RowCount; at++)
        {
            if (Equals(table.StandsFor(at), row))
            {
                grid.Choose((at, 0), (at, 0));
                return;
            }
        }
    }

    /// <summary>A table's first row chosen, where it has one, as a page shows it.</summary>
    private static void ChooseFirst(CellGrid grid)
    {
        if (grid.Table is { RowCount: > 0 })
        {
            grid.Choose((0, 0), (0, 0));
        }
    }

    /// <summary>The row the keys stand on among those chosen in a table, null where none is.</summary>
    private static T? ChosenIn<T>(CellGrid grid)
        where T : class => grid.ChosenRows.Count > 0 && RowsOf<T>(grid) is { } rows && grid.Caret.Row < rows.Count ? rows[grid.Caret.Row] : null;

    /// <summary>Compares the snapshot shown with another, the older to the newer, as Compare with…'s menu does.</summary>
    public async Task CompareWithAsync(MemorySnapshot other)
    {
        if (Current is not SnapshotPage { Snapshot: var shown })
        {
            return;
        }
        if (shown.WhyNotComparable(other) is { } why)
        {
            ShownWords.Set(summary, TextBlock.TextProperty, why);
            return;
        }
        int load = Begin(ProfilingWords.ComparingSnapshots);
        SnapshotComparison comparison = await BackgroundWork.Run(() => shown.CompareWith(other));
        if (load == loading)
        {
            Go([.. trail, new ComparisonPage(comparison)]);
        }
    }

    private Page? Current => trail.Count == 0 ? null : trail[^1];

    /// <summary>Work for a page begun: the page gives way to what is under way, and a later page's work supersedes it.</summary>
    private int Begin(Words what)
    {
        waiting.Say(what);
        foreach (Control page in new Control[] { typePage, deltaPage, setPage })
        {
            page.IsVisible = false;
        }
        waiting.IsVisible = true;
        return ++loading;
    }

    /// <summary>Shows the last page of a trail, the trail's crumbs above it.</summary>
    private void Go(IReadOnlyList<Page> pages)
    {
        loading++;
        trail.Clear();
        trail.AddRange(pages);
        Show(Current);
    }

    private void Show(Page? page)
    {
        crumbs.Children.Clear();
        for (int i = 0; i < trail.Count; i++)
        {
            if (i > 0)
            {
                crumbs.Children.Add(Muted("›"));
            }
            if (i == trail.Count - 1)
            {
                TextBlock here = new() { Classes = { StyleClasses.Strong }, VerticalAlignment = VerticalAlignment.Center };
                ShownWords.Set(here, TextBlock.TextProperty, trail[i].Crumb);
                crumbs.Children.Add(here);
                continue;
            }
            int back = i + 1;
            Button crumb = new() { Classes = { StyleClasses.Link }, VerticalAlignment = VerticalAlignment.Center };
            ShownWords.Set(crumb, ContentControl.ContentProperty, trail[i].Crumb);
            crumb.Click += (_, _) => Go([.. trail.Take(back)]);
            crumbs.Children.Add(crumb);
        }
        actions.Children.Clear();
        objectsLanded = null;
        // Only an object set's own list reads its snapshot's objects, which it would hold on after.
        if (page is not SetPage)
        {
            listedSet = null;
            objectsShown = null;
            EndObjectsPass();
            objects.Table = null;
        }
        typePage.IsVisible = page is SnapshotPage;
        deltaPage.IsVisible = page is ComparisonPage;
        setPage.IsVisible = page is SetPage;
        waiting.IsVisible = page is null;
        waiting.Say(page is null ? ProfilingWords.GetMemorySnapshotFirst : null);
        waiting.Offer(page is null ? AppActions.MemorySnapshot : null, ActionTitles.MemorySnapshot);
        switch (page)
        {
            case SnapshotPage { Snapshot: var snapshot }:
                Words taken = ProfilingWords.SnapshotSummary(Core.Numbers.Words(snapshot.Objects), Sizes.Words(snapshot.Bytes), Core.Numbers.Words(snapshot.Types.Count),
                    Moments.Words(new DateTimeOffset(snapshot.Taken), MomentParts.ClockSeconds), Durations.Words(snapshot.Took), snapshot.Phases.Words);
                taken = snapshot.Lacks is { } lacks ? SharedWords.Sentences(taken, lacks) : taken;
                ShownWords.Set(summary, TextBlock.TextProperty, snapshot.Gone is { } gone ? SharedWords.Sentences(taken, ProfilingWords.SnapshotGone(gone)) : taken);
                ShownWords.Set(types, AutomationProperties.NameProperty, snapshot.NameWords);
                // A snapshot lists its types by their bytes, the most first.
                typeSort = 0;
                SortTypes(2);
                ChooseFirst(types);
                Button compare = Action(ProfilingWords.CompareWith, () => ShowCompareMenu(snapshot));
                ToolButtons.Grey(compare, snapshots.Count > 1 ? null : Refusals.NoOtherSnapshot, ProfilingWords.CompareTip);
                break;
            case ComparisonPage { Comparison: var comparison }:
                Words compared = ProfilingWords.ComparisonSummary(Core.Numbers.Words(comparison.NewObjects), Core.Numbers.Words(comparison.DeadObjects),
                    Core.Numbers.Words(comparison.SurvivedObjects), comparison.Older.NameWords, comparison.Newer.NameWords);
                ShownWords.Set(summary, TextBlock.TextProperty, comparison.Unfollowed is { } unfollowed
                    ? SharedWords.Sentences(ProfilingWords.ComparedByType(older: comparison.Older.NameWords, newer: comparison.Newer.NameWords), unfollowed)
                    : comparison.Inexact is { } inexact ? SharedWords.Sentences(compared, ProfilingWords.ComparisonInexact(inexact)) : compared);
                ShownWords.Set(deltas, AutomationProperties.NameProperty, comparison.TitleWords);
                // A comparison lists its types by how many more objects each has, the most first.
                deltaSort = 0;
                SortDeltas(1);
                ChooseFirst(deltas);
                foreach ((Words title, Kind kind) in ((Words, Kind)[])[(ProfilingWords.OpenNewObjects, Kind.New), (ProfilingWords.OpenDeadObjects, Kind.Dead), (ProfilingWords.OpenSurvivedObjects, Kind.Survived)])
                {
                    ToolButtons.Grey(Action(title, () => OpenDelta(kind)), comparison.Unfollowed, null);
                }
                break;
            case SetPage set:
                ShownWords.Set(summary, TextBlock.TextProperty, ProfilingWords.SetSummary(set.Set.Count, Sizes.Words(set.Set.Bytes), Sizes.Words(set.Set.RetainedBytes), set.Set.Snapshot.NameWords));
                listedSet = set.Set;
                ShownWords.Set(objects, AutomationProperties.NameProperty, set.Set.TitleWords);
                NarrowObjects(set.ObjectsFilter, chooseFirst: true);
                ShowPaths(set.Paths);
                keyPathOrder = set.KeyPaths;
                NarrowKeyPaths(set.KeyPathsFilter);
                ShowTab(set.Tab);
                break;
            default:
                ShownWords.Set(summary, TextBlock.TextProperty, null);
                break;
        }
        ShowFilter();
        PathsShownChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The filter typed in over the list shown: what it holds kept as that list's own, which it narrows.</summary>
    private void Narrow()
    {
        switch (Current)
        {
            case SnapshotPage:
                typesFilter = Filter;
                Narrow(types, typeOrder, type => type.Name, typesFilter);
                break;
            case ComparisonPage:
                typesFilter = Filter;
                Narrow(deltas, deltaOrder, type => type.Name, typesFilter);
                break;
            case SetPage { Tab: 0 } set:
                trail[^1] = set with { ObjectsFilter = Filter };
                NarrowObjects(Filter);
                break;
            case SetPage { Tab: 2 } set:
                trail[^1] = set with { KeyPathsFilter = Filter };
                NarrowKeyPaths(Filter);
                break;
        }
    }

    /// <summary>A table given the rows of <paramref name="order"/> that hold every word of <paramref name="typed"/>.</summary>
    private void Narrow<T>(CellGrid grid, IReadOnlyList<T> order, Func<T, string> named, string typed)
    {
        TypedWords words = TypedWords.Of(typed);
        Narrowed(grid, order.Count, words.IsEmpty ? order : [.. order.Where(row => words.Fit(named(row)))]);
    }

    /// <summary>The object set's objects holding every word typed, made as the list asks for them, as the set's own are:
    /// found off the window's thread, a set's objects being as many as millions, the latest key's pass ending any earlier
    /// one; with no word typed, the set's own at once.</summary>
    private void NarrowObjects(string typed, bool chooseFirst = false)
    {
        EndObjectsPass();
        if (listedSet is not { } set)
        {
            return;
        }
        string[] words = [.. TypedWords.Of(typed).Words];
        if (words.Length == 0)
        {
            objectsLanded = null;
            ListObjects(set, set.Objects, chooseFirst);
            return;
        }
        if (!ReferenceEquals(objectsShown, set))
        {
            objectsShown = null;
            objects.Table = null;
            noneFits[objects].IsVisible = false;
        }
        CancellationTokenSource pass = objectsPass = new();
        IdeErrors.Observe(NarrowObjectsAsync(set, words, chooseFirst, pass));
    }

    private async Task NarrowObjectsAsync(ObjectSet set, string[] words, bool chooseFirst, CancellationTokenSource pass)
    {
        (Task Until, TaskCompletionSource Holding)? held = objectsHeld;
        objectsHeld = null;
        CancellationToken cancel = pass.Token;
        IReadOnlyList<HeapObject>? rows = await BackgroundWork.Run(async () =>
        {
            if (held is { } hold)
            {
                hold.Holding.TrySetResult();
                await hold.Until;
            }
            try
            {
                return set.ObjectsHolding(words, cancel);
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                return null;
            }
        });
        pass.Dispose();
        if (rows is not null && !cancel.IsCancellationRequested && ReferenceEquals(listedSet, set))
        {
            objectsPass = null;
            ListObjects(set, rows, chooseFirst);
            Action? then = objectsLanded;
            objectsLanded = null;
            if (Current is SetPage { Tab: 0 })
            {
                then?.Invoke();
            }
        }
    }

    /// <summary>Ends the filter's pass under way and forgets it: it is disposed of as its worker answers, never to be ended again.</summary>
    private void EndObjectsPass()
    {
        objectsPass?.Cancel();
        objectsPass = null;
    }

    /// <summary>Runs what comes next once the list shown follows the filter's words: at once, but for a set's objects with
    /// their pass still under way, once it has listed them.</summary>
    private void WhenLanded(Action then)
    {
        if (objectsPass is null || Current is not SetPage { Tab: 0 })
        {
            then();
            return;
        }
        objectsLanded = then;
    }

    private void ListObjects(ObjectSet set, IReadOnlyList<HeapObject> rows, bool chooseFirst)
    {
        objectsShown = set;
        Narrowed(objects, set.Count, rows);
        if (chooseFirst)
        {
            ChooseFirst(objects);
        }
    }

    /// <summary>The key retention paths whose words, as the list shows them in the person's language, hold every word typed.</summary>
    private void NarrowKeyPaths(string typed)
    {
        Narrow(keyPaths, keyPathOrder, path => path.TextWords.Shown, typed);
    }

    /// <summary>A table given the rows the filter leaves of <paramref name="all"/>, in its columns, the row chosen kept chosen
    /// where it is left, a name cut short whole in its cell's tip; where none is left, the table says so in their place.</summary>
    private void Narrowed<T>(CellGrid grid, int all, IReadOnlyList<T> rows)
    {
        if (!ReferenceEquals(RowsOf<T>(grid), rows))
        {
            grid.Table = rows switch
            {
                IReadOnlyList<HeapType> listed => new ListedTable<HeapType>(TypeColumns, listed, key: type => type),
                IReadOnlyList<TypeDelta> listed => new ListedTable<TypeDelta>(DeltaColumns, listed, key: type => type),
                IReadOnlyList<HeapObject> listed => new ListedTable<HeapObject>(ObjectColumns, listed, key: item => item),
                IReadOnlyList<RetentionPath> listed => new ListedTable<RetentionPath>(KeyPathColumns, listed, key: path => path),
                _ => throw new ArgumentException($"No table lists {typeof(T).Name}", nameof(rows)),
            };
        }
        noneFits[grid].IsVisible = rows.Count == 0 && all > 0;
    }

    /// <summary>A snapshot's types: each one's name, its objects, their bytes and what they keep alive, a number muted where
    /// it is nothing.</summary>
    private static readonly TableColumn<HeapType>[] TypeColumns =
    [
        new(ProfilingWords.TypeColumn, type => type.Name),
        Counted<HeapType>(ProfilingWords.ObjectsColumn, type => type.Count),
        Sized<HeapType>(ProfilingWords.BytesColumn, type => type.Bytes),
        Sized<HeapType>(ProfilingWords.RetainedBytesColumn, type => type.RetainedBytes),
    ];

    /// <summary>A comparison's types: each one's name, how its objects and bytes changed, and the objects made, collected and
    /// kept between the two snapshots.</summary>
    private static readonly TableColumn<TypeDelta>[] DeltaColumns =
    [
        new(ProfilingWords.TypeColumn, type => type.Name),
        new(ProfilingWords.ObjectsDeltaColumn, type => Signed(type.ObjectsDelta, Core.Numbers.Words).Shown, Number: true, Muted: type => type.ObjectsDelta == 0),
        new(ProfilingWords.BytesDeltaColumn, type => Signed(type.BytesDelta, Sizes.Words).Shown, Number: true, Muted: type => type.BytesDelta == 0),
        Followed(Counted<TypeDelta>(ProfilingWords.NewObjectsColumn, type => type.NewObjects)),
        Followed(Sized<TypeDelta>(ProfilingWords.NewBytesColumn, type => type.NewBytes)),
        Followed(Counted<TypeDelta>(ProfilingWords.DeadObjectsColumn, type => type.DeadObjects)),
        Followed(Sized<TypeDelta>(ProfilingWords.DeadBytesColumn, type => type.DeadBytes)),
        Followed(Counted<TypeDelta>(ProfilingWords.SurvivedObjectsColumn, type => type.SurvivedObjects)),
    ];

    /// <summary>A column of what is known only where the run's objects are followed: a dash where they are not, never a 0.</summary>
    private static TableColumn<TypeDelta> Followed(TableColumn<TypeDelta> column) => column with { Text = type => type.Followed ? column.Text(type) : ComparisonView.Absent };

    /// <summary>An object set's objects: each one's type, its address in the code's face, muted, its own bytes and what it
    /// keeps alive.</summary>
    private static readonly TableColumn<HeapObject>[] ObjectColumns =
    [
        new(ProfilingWords.ObjectColumn, item => item.Type),
        new(ProfilingWords.AddressColumn, item => "0x" + item.Address.ToString("x", CultureInfo.InvariantCulture), Number: true, Muted: _ => true),
        Sized<HeapObject>(ProfilingWords.BytesColumn, item => item.Bytes),
        Sized<HeapObject>(ProfilingWords.RetainedBytesColumn, item => item.RetainedBytes),
    ];

    /// <summary>An object set's key retention paths: each one's words, the objects it keeps and their bytes.</summary>
    private static readonly TableColumn<RetentionPath>[] KeyPathColumns =
    [
        new(ProfilingWords.KeyPathColumn, path => path.TextWords.Shown),
        Counted<RetentionPath>(ProfilingWords.ObjectsColumn, path => path.Objects),
        Sized<RetentionPath>(ProfilingWords.RetainedBytesColumn, path => path.RetainedBytes),
    ];

    /// <summary>A column of counts in the person's words, each muted where it is nothing.</summary>
    private static TableColumn<T> Counted<T>(Words title, Func<T, long> count) =>
        new(title, row => Core.Numbers.Words(count(row)).Shown, Number: true, Muted: row => count(row) == 0);

    /// <summary>A column of sizes in the person's words, each muted where it is nothing.</summary>
    private static TableColumn<T> Sized<T>(Words title, Func<T, long> bytes) =>
        new(title, row => Sizes.Words(bytes(row)).Shown, Number: true, Muted: row => bytes(row) == 0);

    /// <summary>The filter shown over a list it narrows, named for that list's rows and holding what was typed over it; none
    /// over the paths' steps, a tree whose steps only mean something under those before them, nor where no page is.</summary>
    private void ShowFilter()
    {
        (bool shown, Words name, string typed) = Current switch
        {
            SnapshotPage or ComparisonPage => (true, ProfilingWords.FilterTypes, typesFilter),
            SetPage { Tab: 0 } set => (true, ProfilingWords.FilterObjects, set.ObjectsFilter),
            SetPage { Tab: 2 } set => (true, ProfilingWords.FilterKeyPaths, set.KeyPathsFilter),
            _ => (false, ProfilingWords.FilterTypes, string.Empty),
        };
        filter.IsVisible = shown;
        SearchBox.Rename(filter, name);
        TypedText.Set(filter, typed);
    }

    private void ShowCompareMenu(MemorySnapshot snapshot)
    {
        MenuFlyout menu = new();
        foreach (MemorySnapshot other in snapshots.Select(r => r.Snapshot).Where(s => s != snapshot))
        {
            menu.Items.Add(ListMenus.Item(ProfilingWords.SnapshotTakenAt(other.NameWords, Moments.Words(new DateTimeOffset(other.Taken), MomentParts.ClockSeconds)),
                () => IdeErrors.Observe(CompareWithAsync(other))));
        }
        CompareMenu = menu;
        menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        menu.ShowAt(actions.Children.OfType<Button>().First());
    }

    private enum Kind
    {
        New,
        Dead,
        Survived,
    }

    private void OpenType()
    {
        if (Current is SnapshotPage { Snapshot: var snapshot } && ChosenIn<HeapType>(types) is { } type)
        {
            IdeErrors.Observe(OpenSetAsync(() => snapshot.ObjectsOf(type), 0));
        }
    }

    private void OpenDelta(Kind kind)
    {
        // Of types alone there are no objects to open, as its buttons and the line over it say.
        if (Current is ComparisonPage { Comparison: { Unfollowed: null } comparison } && ChosenIn<TypeDelta>(deltas) is { } type)
        {
            IdeErrors.Observe(OpenSetAsync(kind switch
            {
                Kind.New => () => comparison.NewObjectsOf(type),
                Kind.Dead => () => comparison.DeadObjectsOf(type),
                _ => () => comparison.SurvivedObjectsOf(type),
            }, 0));
        }
    }

    private void OpenObject()
    {
        if (Current is SetPage { Set: var set } && ChosenIn<HeapObject>(objects) is { } item)
        {
            IdeErrors.Observe(OpenSetAsync(() => set.Snapshot.ObjectAt(item.Address)!, 1));
        }
    }

    /// <summary>Opens an object set, found with its paths off the UI thread, on one of its views; a snapshot that has let go
    /// of its objects says so instead.</summary>
    private async Task OpenSetAsync(Func<ObjectSet> find, int tab)
    {
        List<Page> from = [.. trail];
        int load = Begin(ProfilingWords.BuildingPathsToRoots);
        (SetPage? page, Words? gone) = await BackgroundWork.Run(() =>
        {
            ObjectSet set;
            try
            {
                set = find();
            }
            catch (InvalidOperationException letGo)
            {
                return (null, RefusedException.Of(letGo));
            }
            return ((SetPage?)new SetPage(set, set.ShortestPathsToRoots(), set.KeyRetentionPaths(), tab), (Words?)null);
        });
        if (load != loading)
        {
            return;
        }
        Go(page is null ? from : [.. from, page]);
        if (gone is not null)
        {
            ShownWords.Set(summary, TextBlock.TextProperty, gone);
        }
    }

    private void ShowTab(int tab)
    {
        setTabs.Choice = tab;
        objectsPage.IsVisible = tab == 0;
        pathsPage.IsVisible = tab == 1;
        keyPathsPage.IsVisible = tab == 2;
        if (Current is SetPage page && page.Tab != tab)
        {
            trail[^1] = page with { Tab = tab };
        }
        ShowFilter();
        PathsShownChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The paths' steps, the set's most retaining path open down to its root.</summary>
    private void ShowPaths(RetentionNode top)
    {
        paths.Show([top]);
        List<RetentionNode> path = [];
        for (RetentionNode? at = top; at is not null; at = at.Children.Count > 0 ? at.Children[0] : null)
        {
            path.Add(at);
        }
        paths.Reveal(path);
    }

    /// <summary>Opens or closes a step of the paths.</summary>
    public void Toggle(MeasuredRow<RetentionNode> row) => paths.Toggle(row);

    /// <summary>A column's header clicked: the list by that column, the most first (the type's name from A); again, the other way.</summary>
    private void SortTypes(int column)
    {
        if (Current is not SnapshotPage { Snapshot: var snapshot })
        {
            return;
        }
        typeSort = typeSort == column + 1 ? -(column + 1) : column + 1;
        IEnumerable<HeapType> sorted = column switch
        {
            0 => snapshot.Types.OrderBy(t => t.Name, StringComparer.Ordinal),
            1 => snapshot.Types.OrderByDescending(t => t.Count),
            2 => snapshot.Types.OrderByDescending(t => t.Bytes),
            _ => snapshot.Types.OrderByDescending(t => t.RetainedBytes),
        };
        typeOrder = typeSort < 0 ? [.. sorted.Reverse()] : sorted.ToList();
        typeTitles.SortedBy(column, column == 0 ? typeSort < 0 : typeSort > 0);
        Narrow(types, typeOrder, type => type.Name, typesFilter);
    }

    private void SortDeltas(int column)
    {
        if (Current is not ComparisonPage { Comparison: var comparison })
        {
            return;
        }
        deltaSort = deltaSort == column + 1 ? -(column + 1) : column + 1;
        Func<TypeDelta, long> key = column switch
        {
            1 => t => t.ObjectsDelta,
            2 => t => t.BytesDelta,
            3 => t => t.NewObjects,
            4 => t => t.NewBytes,
            5 => t => t.DeadObjects,
            6 => t => t.DeadBytes,
            _ => t => t.SurvivedObjects,
        };
        IEnumerable<TypeDelta> sorted = column == 0 ? comparison.Types.OrderBy(t => t.Name, StringComparer.Ordinal) : comparison.Types.OrderByDescending(key);
        deltaOrder = deltaSort < 0 ? [.. sorted.Reverse()] : sorted.ToList();
        deltaTitles.SortedBy(column, column == 0 ? deltaSort < 0 : deltaSort > 0);
        Narrow(deltas, deltaOrder, type => type.Name, typesFilter);
    }

    private Button Action(Words label, Action run)
    {
        Button button = new() { [ShownWords.ContentProperty] = label, VerticalAlignment = VerticalAlignment.Center };
        button.Click += (_, _) => run();
        actions.Children.Add(button);
        return button;
    }

    /// <summary>A table of rows under its column titles (<see cref="CellGrid.Under"/>), each column as wide as its title in
    /// any language, scrolled sideways with them where its place is narrower than its columns, with what it says in their
    /// rows' place where the filter leaves none, in sight however the table is scrolled: <paramref name="page"/>.</summary>
    private CellGrid Framed(ColumnTitles titles, Words none, out Control page)
    {
        CellGrid grid = CellGrid.Under(titles.Fitting(_ => { }));
        EmptyState fits = new(none) { IsVisible = false, Margin = new Thickness(0, ListRow.Height, 0, 0) };
        noneFits[grid] = fits;
        page = new Panel { Children = { titles.Across(grid, NameLeast), fits } };
        return grid;
    }

    /// <summary>A step's cells: what it is (a root's kind, strong, before what it names), its objects and the bytes they keep.</summary>
    private static readonly TableColumn<RetentionNode>[] PathColumns =
    [
        new(ProfilingWords.PathColumn, node => node.Root is { } root
            ? root.KindWords.Shown + (root.Name.Length > 0 ? ProfilerWords.AfterKind(root.NameWords).Shown : string.Empty)
            : node.TextWords.Shown),
        new(ProfilingWords.ObjectsColumn, node => Core.Numbers.Words(node.Objects).Shown, Number: true, Muted: node => node.Objects == 0, Width: NumberWidth, Value: node => node.Objects),
        new(ProfilingWords.RetainedBytesColumn, node => Sizes.Words(node.RetainedBytes).Shown, Number: true, Muted: node => node.RetainedBytes == 0, Width: NumberWidth + 16,
            Value: node => node.RetainedBytes),
    ];

    /// <summary>A row for whichever snapshot the list hands its container: its name, whether it let go of its objects, and
    /// when it was taken and what it holds.</summary>
    private static Control Row()
    {
        TextBlock name = new() { Classes = { StyleClasses.Strong } };
        TextBlock letGo = MutedText.Caption(ProfilingWords.ObjectsLetGo);
        letGo.VerticalAlignment = VerticalAlignment.Center;
        TextBlock said = Muted(string.Empty);
        ShrinkingRow.SetKeepsWidth(letGo, true);
        ShrinkingRow head = new() { Spacing = Gaps.Small, Children = { name, letGo } };
        StackPanel row = new() { Margin = new Thickness(Gaps.Hair, Gaps.Tight), Children = { head, said } };
        return row.Showing<SnapshotRow>(listed =>
        {
            MemorySnapshot snapshot = listed.Snapshot;
            ShownWords.Set(name, TextBlock.TextProperty, snapshot.NameWords);
            letGo.IsVisible = listed.Gone is not null;
            ShownWords.Set(said, TextBlock.TextProperty, ProfilingWords.SnapshotRow(Moments.Words(new DateTimeOffset(snapshot.Taken), MomentParts.ClockSeconds), Core.Numbers.Words(snapshot.Objects), Sizes.Words(snapshot.Bytes)));
            ShownWords.Set(row, ToolTip.TipProperty, listed.Gone);
        });
    }

    private static TextBlock Muted(string text)
    {
        return MutedText.Caption(text);
    }

    private static Words Signed(long value, Func<long, Words> said) => value switch
    {
        > 0 => ProfilingWords.MoreBy(said(value)),
        < 0 => ProfilingWords.LessBy(said(-value)),
        _ => Words.Verbatim("0"),
    };

    private abstract record Page(Words Crumb)
    {
        /// <summary>Whether it shows what a snapshot holds.</summary>
        public abstract bool Holds(MemorySnapshot snapshot);
    }

    private sealed record SnapshotPage(MemorySnapshot Snapshot) : Page(Snapshot.NameWords)
    {
        public override bool Holds(MemorySnapshot snapshot) => Snapshot == snapshot;
    }

    private sealed record ComparisonPage(SnapshotComparison Comparison) : Page(Comparison.TitleWords)
    {
        public override bool Holds(MemorySnapshot snapshot) => Comparison.Older == snapshot || Comparison.Newer == snapshot;
    }

    private sealed record SetPage(ObjectSet Set, RetentionNode Paths, IReadOnlyList<RetentionPath> KeyPaths, int Tab) : Page(Set.TitleWords)
    {
        /// <summary>What the filter holds over its objects, and over its key retention paths.</summary>
        public string ObjectsFilter { get; init; } = string.Empty;

        public string KeyPathsFilter { get; init; } = string.Empty;

        public override bool Holds(MemorySnapshot snapshot) => Set.Snapshot == snapshot;
    }
}
