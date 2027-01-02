using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Editor;
using Passenger.Profiler;
using Passenger.Core;
using Passenger.App.Navigation;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;

namespace Passenger.App.Profiling;

/// <summary>A method a row of the profiler window names: as the profiler gives it, and its module and token, which find
/// its source by its PDB; none for a native frame.</summary>
public readonly record struct ProfiledMethod(string Name, MethodCode? Code)
{
    /// <summary>Where in it the row's samples were (<see cref="HotSpot.Offsets"/>), the costliest line of which is opened.</summary>
    public IReadOnlyDictionary<int, int>? Offsets { get; init; }

    /// <summary>The recording the row is of, where it is not the one shown (a comparison's).</summary>
    public Snapshot? In { get; init; }

    /// <summary>The line opened, by its file and number (from one), for a row that stands for one; null for a method's.</summary>
    public (string File, int Line)? At { get; init; }
}

/// <summary>The profiler window's pages, in the order of their tabs.</summary>
public enum ProfilerPage
{
    CallTree,
    HotSpots,
    FlameGraph,
    Frames,
    Async,
    Allocations,
    Collections,
    Memory,
    Snapshots,
    Comparison,
}

/// <summary>The profiler's tool window: while a run goes, its time and Get Snapshot (which ends the run and leaves the
/// program going) and Kill; then the snapshot as a call tree by thread with the hot path opened, the hot spots by their
/// own time, a flame graph, an Avalonia app's frames (<see cref="FramesView"/>), or the async operations
/// (<see cref="AsyncView"/>). A double-click on a method goes to its source. The Memory page shows the heap
/// (<see cref="MemoryView"/>); the Snapshots page lists the open folder's earlier runs.</summary>
public sealed class ProfilerView : DockPanel
{
    /// <summary>A number's column, as wide as in the profiler's other tables, and as a grid's columns are written.</summary>
    private const double NumberWidth = 92;
    private static readonly string NumberColumn = NumberWidth.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A tree's share column, as wide as "100.0%" with a cell's room, so a call's name keeps the rest.</summary>
    private const double ShareWidth = 60;

    /// <summary>A line's place's column, "Program.cs:120" and what tells its file apart.</summary>
    private const string PlaceColumn = "200";

    private readonly MeasuredTree<CallNode> calls;

    /// <summary>The call tree shown (threads, and a Godot game's GDScript and engine), and a sample's milliseconds.</summary>
    private CallTree callTree = new([]);
    private double samplePeriod = 1;
    private readonly CellGrid spots;
    private readonly DockPanel spotsTable;
    private readonly CellGrid mine;
    private readonly DockPanel mineTable;

    /// <summary>My Code Only, over the Hot Spots page, there where the run holds any of the person's own code.</summary>
    private readonly CheckBox mineOnly;

    /// <summary>The person's own methods the run holds, by the lines they are written on.</summary>
    private IReadOnlyDictionary<MethodCode, MethodLines> own = new Dictionary<MethodCode, MethodLines>();
    private readonly CellGrid types;
    private readonly DockPanel typesTable;

    /// <summary>The allocated type whose back traces are listed, null for none.</summary>
    private AllocatedType? traced;
    private readonly MeasuredTree<CallNode> backTraces;
    private readonly PaneSplit allocations;
    private readonly TextBlock collectionsSummary;
    private readonly CellGrid collections;
    private readonly DockPanel collectionsTable;
    private readonly DockPanel garbage;
    private readonly Banner offer = new();
    private readonly Button offerLink;

    /// <summary>The console whose offer the window shows over its run, while it shows one.</summary>
    private OutputView? offering;
    private readonly MemoryView memory;
    private readonly FramesView frames;
    private readonly GameFramesView game;
    private readonly GameFramesView unity;
    private readonly Panel framesPage;
    private readonly AsyncView tasks;
    private readonly Button heap;
    private readonly FlameGraph flame;
    private readonly ScrollViewer flameScroll;
    private readonly CellGrid kept;
    private readonly DockPanel keptTable;
    private readonly TextBlock keptSummary;
    private readonly DockPanel keptPage;
    private string? keptFolder;

    /// <summary>What is kept of the snapshots listed, by their files' names.</summary>
    private IReadOnlyDictionary<string, SnapshotFacts> facts = new Dictionary<string, SnapshotFacts>();
    private readonly Button compare;
    private readonly ComparisonView comparison = new();
    private readonly TextBlock status;

    /// <summary>The link beside a recording of a build not optimized, profiling its Release build instead.</summary>
    private readonly Button release;
    private readonly EmptyState placeholder;

    /// <summary>What a snapshot of a program on .NET Framework says of how it was taken (<see cref="HeldSaid"/>).</summary>
    private readonly WrappingWords heldNote = new()
    {
        Name = "ProfilerHeld", [DockProperty] = Dock.Top, Margin = new Thickness(Gaps.Wide, Gaps.Small), Classes = { StyleClasses.Muted }, IsVisible = false,
    };

    /// <summary>What the window's middle says of a page with nothing to show, the run as it stands.</summary>
    private Words nothing = ProfilingWords.ProfilePlaceholder;
    private readonly Button stop;
    private readonly Button kill;
    private readonly ToolTabs.Strip<ProfilerPage> pages = new();
    private readonly DispatcherTimer ticking;
    private readonly Timeline timeline;
    private readonly Border timelineBand;
    private string snapshotName = string.Empty;
    private Func<TimeSpan>? elapsed;
    private string running = string.Empty;

    public ProfilerView()
    {
        calls = new MeasuredTree<CallNode>(
        [
            MethodOf(node => callTree.Tops.Contains(node)),
            new(ProfilingWords.ShareColumn, node => Numbers.Percent(100 * callTree.Share(node), 1).Shown, Number: true, Width: ShareWidth, Value: node => node.Shared),
            new(ProfilingWords.TimeInAllColumn, node => ProfilingWords.Milliseconds(Numbers.Column(node.Total * samplePeriod, 0)).Shown, Number: true, Width: NumberWidth,
                Value: node => node.Total),
            new(ProfilingWords.OwnTimeColumn, node => ProfilingWords.Milliseconds(Numbers.Column(node.Self * samplePeriod, 0)).Shown, Number: true, Muted: node => node.Self == 0,
                Width: NumberWidth, Value: node => node.Self),
        ], node => node.Ordered, new TreeLook<CallNode>
        {
            FullName = node => node.Whole.Shown,
            Tip = node => node.Whole,
            Open = row => OpenRow(row.Node),
            Menu = node => SourceOf(() => OpenRow(node), node.Script is not null || (node.NameWords is null && node.Called is not null)),
            Order = TreeLook<CallNode>.AsGiven,
            Named = ProfilingWords.CallTreeTab,
        });
        spots = TableOf(ProfilingWords.HotSpotsTab, ColumnTitles.OfNumbers((ProfilingWords.MethodColumn, 0), (ProfilingWords.ShareColumn, NumberWidth),
            (ProfilingWords.OwnTimeColumn, NumberWidth), (ProfilingWords.TimeInAllColumn, NumberWidth)), out spotsTable);
        spots.RowActed += (_, row) => OpenSpot(row);
        spots.RowSourced += (_, row) => OpenSpot(row);
        spots.RowMenu = () => MenuOf(spots, row => row < HotSpots.Count && HotSpots[row].Called is not null, OpenSpot);
        mine = TableOf(ProfilingWords.HotSpotsTab, ColumnTitles.Of($"*,{PlaceColumn},{NumberColumn},{NumberColumn},{NumberColumn}", [ProfilingWords.MethodColumn, ProfilingWords.LineColumn,
            ProfilingWords.ShareColumn, ProfilingWords.TimeInLineColumn, ProfilingWords.TimeInAllColumn], ColumnTitles.OverList, cell: 0, numbersAt: column => column > 1), out mineTable);
        mine.RowActed += (_, row) => OpenLine(row);
        mine.RowSourced += (_, row) => OpenLine(row);
        mine.RowMenu = () => MenuOf(mine, row => row < OwnLines.Count, OpenLine);
        types = TableOf(ProfilingWords.AllocationsTab, ColumnTitles.OfNumbers((ProfilingWords.TypeColumn, 0), (ProfilingWords.ShareColumn, NumberWidth),
            (ProfilingWords.SizeColumn, NumberWidth)), out typesTable);
        types.CaretMoved += (_, _) => ShowBackTraces();
        backTraces = new MeasuredTree<CallNode>(
        [
            MethodOf(node => traced is { } type && node == type.BackTraces),
            new(ProfilingWords.ShareColumn, node => traced is { BackTraces.Total: > 0 } type ? Numbers.Percent(100.0 * node.Total / type.BackTraces.Total, 1).Shown : string.Empty,
                Number: true, Width: ShareWidth, Value: node => node.Total),
            new(ProfilingWords.SizeColumn, node => Sizes.Words(node.Total * 1024L).Shown, Number: true, Width: NumberWidth, Value: node => node.Total),
        ], node => node.Ordered, new TreeLook<CallNode>
        {
            FullName = node => node.Whole.Shown,
            Tip = node => node.Whole,
            Open = row => Open(row.Node.Name, row.Node.Code, row.Node.Offsets),
            Menu = node => SourceOf(() => Open(node.Name, node.Code, node.Offsets), node.Called is not null),
            Order = TreeLook<CallNode>.AsGiven,
        });
        allocations = new PaneSplit(typesTable, backTraces.Table, "2*,1,3*");
        collectionsSummary = new WrappingWords { Margin = new Thickness(Gaps.Wide, Gaps.Normal) };
        collections = TableOf(ProfilingWords.GcTab, ColumnTitles.Of($"{NumberColumn},{NumberColumn},{NumberColumn},{NumberColumn},*", [ProfilingWords.CollectionColumn,
            ProfilingWords.GenerationColumn, ProfilingWords.WhenColumn, ProfilingWords.PauseColumn, ProfilingWords.ReasonColumn], ColumnTitles.OverList, cell: 0,
            numbersAt: column => column < 4), out collectionsTable);
        garbage = new DockPanel();
        DockPanel.SetDock(collectionsSummary, Dock.Top);
        garbage.Children.Add(collectionsSummary);
        garbage.Children.Add(collectionsTable);
        memory = new MemoryView();
        memory.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        memory.PathsShownChanged += (_, _) => TreeShownChanged?.Invoke(this, EventArgs.Empty);
        frames = new FramesView();
        game = new GameFramesView(new GodotFramesLook()) { IsVisible = false };
        game.FrameOpened += (_, frame) => IdeErrors.Observe(OpenFrameAsync(frame));
        unity = new GameFramesView(new UnityFramesLook()) { IsVisible = false };
        unity.MarkerOpened += (_, marker) => Open(marker.Shown, null);
        framesPage = new Panel { Children = { frames, game, unity } };
        tasks = new AsyncView();
        tasks.MethodOpened += (_, method) => Open(method.Traced!, method.Code);
        tasks.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        flame = new FlameGraph();
        flameScroll = new ScrollViewer { Content = flame, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        kept = TableOf(ProfilingWords.SnapshotsTab, ColumnTitles.Of($"*,0,{NumberColumn},{NumberColumn},{NumberColumn}", [ProfilingWords.NameColumn, ProfilingWords.WhenColumn,
            ProfilingWords.LengthColumn, ProfilingWords.BuildColumn, ProfilingWords.SizeColumn], ColumnTitles.OverList, numbersAt: column => column is 2 or 4), out keptTable);
        kept.RowActed += (_, row) => OpenKept(row);
        kept.CaretMoved += (_, _) => ShowPair();
        kept.RowMenu = KeptMenu;
        kept.KeyDown += (_, e) =>
        {
            if (ListKeys.Removes(e) && ChosenKept is { Count: > 0 } chosen)
            {
                RemoveRequested?.Invoke(this, chosen);
                e.Handled = true;
            }
        };
        kept.RowEdited += (_, _) => Renames?.Run();
        compare = new Button { Name = "ProfilerCompare", [ShownWords.ContentProperty] = ProfilingWords.Compare, Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        compare.Click += (_, _) => ComparePair();
        comparison.MethodOpened += (_, method) => OpenRequested?.Invoke(this, OfComparison(method));
        keptSummary = new WrappingWords { Margin = new Thickness(Gaps.Wide, Gaps.Normal), VerticalAlignment = VerticalAlignment.Center };
        Button reveal = new()
        {
            [ShownWords.ContentProperty] = FileManager.Showing,
            Margin = new Thickness(0, 0, Gaps.Wide, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        reveal.Click += (_, _) => RevealSnapshotsRequested?.Invoke(this, EventArgs.Empty);
        DockPanel keptHead = new() { [DockProperty] = Dock.Top };
        DockPanel.SetDock(reveal, Dock.Right);
        DockPanel.SetDock(compare, Dock.Right);
        keptHead.Children.Add(reveal);
        keptHead.Children.Add(compare);
        keptHead.Children.Add(keptSummary);
        keptPage = new DockPanel();
        keptPage.Children.Add(keptHead);
        keptPage.Children.Add(keptTable);
        placeholder = new EmptyState(ProfilingWords.ProfilePlaceholder);
        placeholder.Offer(AppActions.Profile, ProfilingWords.ProfileOffer);
        placeholder.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);

        // Cut where it is longer than its line, its whole text on hover.
        status = new TextBlock { Name = "ProfilerSummary", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Wide, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        stop = new Button { Name = "ProfilerGetSnapshot", [ShownWords.ContentProperty] = ProfilingWords.GetSnapshot, Classes = { StyleClasses.Primary }, IsVisible = false };
        stop.Click += (_, _) => StopRequested?.Invoke(this, EventArgs.Empty);
        kill = new Button { [ShownWords.ContentProperty] = ProfilingWords.Kill, IsVisible = false };
        kill.Click += (_, _) => KillRequested?.Invoke(this, EventArgs.Empty);
        Words[] titles = [ProfilingWords.CallTreeTab, ProfilingWords.HotSpotsTab, ProfilingWords.FlameGraphTab, ProfilingWords.FramesTab, ProfilingWords.AsyncTab, ProfilingWords.AllocationsTab,
            ProfilingWords.GcTab, ProfilingWords.MemoryTab, ProfilingWords.SnapshotsTab, ProfilingWords.ComparisonTab];
        foreach (ProfilerPage page in Enum.GetValues<ProfilerPage>())
        {
            // Named for a screenshot's --click-name: ProfilerHotSpots, ProfilerMemory and the rest.
            pages.Add(page, titles[(int)page], name: $"Profiler{page}");
        }
        // There once two recordings were compared.
        pages[ProfilerPage.Comparison].IsVisible = false;
        pages.Chosen += (_, page) => ShowPage(page);
        Button open = ToolButtons.Of(IconKeys.FolderOpen, ProfilingWords.OpenSnapshot, () => OpenSnapshotRequested?.Invoke(this, EventArgs.Empty));
        open.Name = "ProfilerOpenSnapshot";
        heap = new Button { Name = "ProfilerGetMemorySnapshot", [ShownWords.ContentProperty] = ProfilingWords.GetMemorySnapshot, IsVisible = false };
        heap.Click += (_, _) => MemoryRequested?.Invoke(this, EventArgs.Empty);
        ActionButtons.Mark(heap, AppActions.MemorySnapshot);
        mineOnly = new CheckBox { Name = "ProfilerMyCodeOnly", [ShownWords.ContentProperty] = ProfilingWords.MyCodeOnly, [ShownWords.TipProperty] = ProfilingWords.MyCodeOnlyTip, IsChecked = true, IsVisible = false, Margin = new Thickness(0, 0, Gaps.Normal, 0) };
        mineOnly.IsCheckedChanged += (_, _) => ShowPage(Page);
        StackPanel right = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, Margin = new Thickness(Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center, Children = { mineOnly, heap, stop, kill, open } };
        DockPanel bar = new();
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        release = new Button
        {
            Name = "ProfilerProfileRelease",
            [ShownWords.ContentProperty] = ProfilingWords.ProfileRelease,
            [ShownWords.TipProperty] = ProfilingWords.ProfileReleaseTip,
            Classes = { StyleClasses.Link },
            VerticalAlignment = VerticalAlignment.Center,
            [ShrinkingRow.KeepsWidthProperty] = true,
            IsVisible = false,
        };
        release.Click += (_, _) => ReleaseRequested?.Invoke(this, EventArgs.Empty);
        bar.Children.Add(new ShrinkingRow { Children = { status, release } });
        Border top = ToolBars.Top(bar);
        Children.Add(top);
        offerLink = offer.Link(null, () => offering?.TakeOffer());
        Children.Add(offer);
        Children.Add(heldNote);
        timeline = new Timeline();
        timeline.Chosen += (_, stretch) => IdeErrors.Observe(ChooseAsync(stretch));
        tasks.Marked += (_, stretches) => timeline.Marked = Page == ProfilerPage.Async ? stretches : [];
        timelineBand = new Border { [DockProperty] = Dock.Top, BorderThickness = Hairlines.Below, Child = timeline, IsVisible = false, Padding = new Thickness(0, Gaps.Tight) };
        timelineBand.Bind(Border.BorderBrushProperty, timelineBand.GetResourceObservable(TokenKeys.Divider));
        Children.Add(timelineBand);
        Children.Add(new Panel { Children = { calls.Table, spotsTable, mineTable, flameScroll, framesPage, tasks, allocations, garbage, memory, keptPage, comparison, placeholder } });
        ticking = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        ticking.Tick += (_, _) => ShownWords.Set(status, TextBlock.TextProperty, ProfilingWords.ProfilingFor(running, Durations.Words(elapsed?.Invoke() ?? TimeSpan.Zero)));
        ShowPage(ProfilerPage.CallTree);
        foreach (ToggleButton page in pages.Toggles)
        {
            ToolButtons.Grey(page, Refusals.NoProfileShown);
        }
    }

    /// <summary>The pages' tabs, for the tool window's header, where they give way as every header's tabs do.</summary>
    public Control Pages => pages;

    /// <summary>The Frames page: an Avalonia app's frames and their layout by control.</summary>
    public FramesView FramesPage => frames;

    /// <summary>The Async page: the run's async operations and what they awaited.</summary>
    public AsyncView AsyncPage => tasks;

    /// <summary>The Frames page of a Godot game's run: its frames as Godot measured them, joined with the C# samples.</summary>
    public GameFramesView GamePage => game;

    /// <summary>The Frames page of a Unity Editor's run: its Play mode's frames as Unity measured them.</summary>
    public GameFramesView UnityPage => unity;

    /// <summary>The action the empty window offers (Profile), asked for by its link.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Get Snapshot pressed: end the run and show what it found.</summary>
    public event EventHandler? StopRequested;

    public event EventHandler? KillRequested;

    /// <summary>The link beside a recording of a Debug build pressed: its Release build to profile.</summary>
    public event EventHandler? ReleaseRequested;

    /// <summary>The link that profiles the Release build instead, shown beside a recording of one not optimized.</summary>
    public Button ReleaseLink => release;

    /// <summary>Get Memory Snapshot pressed: the running program's heap to read.</summary>
    public event EventHandler? MemoryRequested;

    /// <summary>The last memory snapshot taken, or null.</summary>
    public MemorySnapshot? Memory { get; private set; }

    /// <summary>The Memory page: the run's memory snapshots, their comparisons and object sets.</summary>
    public MemoryView MemoryPage => memory;

    /// <summary>The Memory page's types as listed.</summary>
    public IReadOnlyList<HeapType> HeapTypes => memory.TypeRows;

    /// <summary>Lists a memory snapshot on the Memory page and shows it.</summary>
    public void ShowMemory(MemorySnapshot snapshot)
    {
        Memory = snapshot;
        memory.Add(snapshot);
        ToolButtons.Grey(pages[ProfilerPage.Memory], null);
        ShowPage(ProfilerPage.Memory);
    }

    /// <summary>Puts the Memory page's snapshots away, their objects let go: the folder whose runs they were of has ended.</summary>
    public void ForgetMemory()
    {
        Memory = null;
        memory.Clear();
        if (pages.Choice == ProfilerPage.Memory)
        {
            ShowPage(ProfilerPage.Memory);
        }
    }

    /// <summary>Puts the recording shown away, its methods' places with it: the folder its program was of is left. What the
    /// window says of a run that ended with the folder stays.</summary>
    public void ForgetSnapshot()
    {
        if (Snapshot is null)
        {
            return;
        }
        Snapshot = null;
        timeline.Snapshot = null;
        own = new Dictionary<MethodCode, MethodLines>();
        release.IsVisible = false;
        heldNote.IsVisible = false;
        calls.Show([]);
        foreach (ProfilerPage page in Enum.GetValues<ProfilerPage>().Where(p => p is not (ProfilerPage.Memory or ProfilerPage.Snapshots or ProfilerPage.Comparison)))
        {
            ToolButtons.Grey(pages[page], Refusals.NoProfileShown);
        }
        if (nothing == ProfilingWords.ProfilePlaceholder)
        {
            ShownWords.Set(status, TextBlock.TextProperty, null);
        }
        ShowPage(pages.Choice);
    }

    /// <summary>The open folder's snapshots, the newest first, as the Snapshots page lists them.</summary>
    public IReadOnlyList<SnapshotFile> Kept => (kept.Table as ListedTable<SnapshotFile>)?.Items ?? [];

    /// <summary>The Snapshots page's line saying where they are kept.</summary>
    public string KeptSummary => keptSummary.Text ?? string.Empty;

    /// <summary>A kept snapshot chosen to open: its path.</summary>
    public event EventHandler<string>? OpenKeptRequested;

    /// <summary>The folder the snapshots are kept in, to show in the file manager.</summary>
    public event EventHandler? RevealSnapshotsRequested;

    /// <summary>Lists the snapshots kept for the open folder on the Snapshots page; with nothing else to show, the window
    /// opens on them.</summary>
    public void ShowKept(string folder, IReadOnlyList<SnapshotFile> files, IReadOnlyDictionary<string, SnapshotFacts> known)
    {
        if (keptFolder != folder)
        {
            // Another folder's: what was compared of the last one's goes.
            pages[ProfilerPage.Comparison].IsVisible = false;
            pages.Choice = pages.Choice == ProfilerPage.Comparison ? ProfilerPage.Snapshots : pages.Choice;
        }
        keptFolder = folder;
        facts = known;
        kept.Table = new ListedTable<SnapshotFile>(KeptColumns(), files, key: file => file.Path);
        keptTable.IsVisible = files.Count > 0;
        ShowPair();
        ToolButtons.Grey(pages[ProfilerPage.Snapshots], null);
        ShowPage(Snapshot is null && Memory is null && !ticking.IsEnabled && files.Count > 0 ? ProfilerPage.Snapshots : pages.Choice);
    }

    /// <summary>A snapshot's row asked for another name.</summary>
    public event EventHandler<SnapshotFile>? RenameRequested;

    /// <summary>Snapshots asked to go to the Trash.</summary>
    public event EventHandler<IReadOnlyList<SnapshotFile>>? RemoveRequested;

    /// <summary>Two snapshots asked to be compared, the earlier first.</summary>
    public event EventHandler<(SnapshotFile Before, SnapshotFile After)>? CompareRequested;

    /// <summary>The Snapshots page's table, for a person's keys and clicks.</summary>
    public CellGrid KeptGrid => kept;

    /// <summary>Compare, there while two snapshots are chosen.</summary>
    public Button CompareButton => compare;

    /// <summary>The Comparison page.</summary>
    public ComparisonView ComparisonPage => comparison;

    /// <summary>The snapshots chosen, the newest first as they are listed.</summary>
    private IReadOnlyList<SnapshotFile> ChosenKept => [.. kept.ChosenRows.Where(row => row < Kept.Count).Select(row => Kept[row])];

    /// <summary>A kept snapshot by the name the person gave it, else its program's.</summary>
    public string NameOf(SnapshotFile file) => facts.GetValueOrDefault(file.Name)?.Name ?? ProgramOf(file);

    /// <summary>The program a snapshot's file is named for, without when it ran.</summary>
    private static string ProgramOf(SnapshotFile file) => System.Text.RegularExpressions.Regex.Replace(file.Name, @"-\d{8}-\d{6}(-\d+)?$", string.Empty);

    /// <summary>A kept snapshot's name and when it ran, which tells it from another of its name.</summary>
    private Words Told(SnapshotFile file) => ProfilingWords.SnapshotTakenAt(NameOf(file), WhenOf(file));

    private static Words WhenOf(SnapshotFile file) => Moments.Words(new DateTimeOffset(file.Written), MomentParts.DayAndClockSeconds);

    /// <summary>Two recordings compared by their names, and by when each ran where both have one name; each with what it was
    /// built as, where <paramref name="compared"/> gives it.</summary>
    public (Words Before, Words After) NamedApart(SnapshotFile before, SnapshotFile after, RunComparison? compared = null)
    {
        Words was = AsBuilt(NameOf(before), compared?.Before.BuiltAs);
        Words now = AsBuilt(NameOf(after), compared?.After.BuiltAs);
        return NameOf(before) == NameOf(after) ? (ProfilingWords.SnapshotTakenAt(was, WhenOf(before)), ProfilingWords.SnapshotTakenAt(now, WhenOf(after))) : (was, now);
    }

    /// <summary>The page's line says which of two snapshots chosen is before and which after, heard too, with Compare beside
    /// it; else where the snapshots are kept.</summary>
    private void ShowPair()
    {
        Words? pair = ChosenKept is [{ } later, { } earlier] ? ProfilingWords.PairChosen(before: Told(earlier), after: Told(later)) : null;
        compare.IsVisible = pair is not null;
        ShownWords.Set(keptSummary, TextBlock.TextProperty, pair ?? (Kept.Count == 0 ? ProfilingWords.NoSnapshotsKept(keptFolder ?? string.Empty, Snapshots.Kept)
            : ProfilingWords.SnapshotsKept(Kept.Count, keptFolder ?? string.Empty, Snapshots.Kept)));
        if (pair is not null)
        {
            Announcer.Of(TopLevel.GetTopLevel(this))?.Tell(pair, Urgency.Polite, kept);
        }
    }

    private void ComparePair()
    {
        if (ChosenKept is [{ } later, { } earlier])
        {
            CompareRequested?.Invoke(this, (earlier, later));
        }
    }

    /// <summary>What Rename does with the keys on the one snapshot chosen; null elsewhere.</summary>
    public RowAct? Renames => kept.IsKeyboardFocusWithin && ChosenKept is [{ } one] ? new RowAct(() => RenameRequested?.Invoke(this, one), null) : null;

    /// <summary>The chosen snapshots' menu: one opened, renamed, or compared with another; two compared.</summary>
    private IReadOnlyList<Control> KeptMenu() => ChosenKept switch
    {
        [{ } one] =>
        [
            ListMenus.Open(ProfilingWords.OpenKept, () => OpenKeptRequested?.Invoke(this, one.Path)),
            ListMenus.Edit(ActionTitles.Rename, () => RenameRequested?.Invoke(this, one)),
            .. Kept.Count > 1 ? (Control[])[ListMenus.Sub(ProfilingWords.CompareWithKept, Kept.Where(other => other.Path != one.Path).Select(other =>
                ListMenus.Item(Told(other), () => CompareRequested?.Invoke(this, other.Written < one.Written ? (other, one) : (one, other)))))] : [],
            RemoveItem([one]),
        ],
        [_, _] pair => [ListMenus.Item(ProfilingWords.Compare, ComparePair), RemoveItem(pair)],
        [] => [],
        var several => [RemoveItem(several)],
    };

    private MenuItem RemoveItem(IReadOnlyList<SnapshotFile> chosen) => ListMenus.Remove(ProfilingWords.DeleteSnapshots(chosen.Count), () => RemoveRequested?.Invoke(this, chosen));

    /// <summary>Shows two recordings compared on the Comparison page, each by its name (<see cref="NamedApart"/>),
    /// the keys going to its table where they were in this window.</summary>
    public void ShowComparison(RunComparison compared, SnapshotFile before, SnapshotFile after)
    {
        (Words was, Words now) = NamedApart(before, after, compared);
        comparison.Show(compared, was, now);
        pages[ProfilerPage.Comparison].IsVisible = true;
        ToolButtons.Grey(pages[ProfilerPage.Comparison], null);
        bool heldKeys = IsKeyboardFocusWithin;
        ShowPage(ProfilerPage.Comparison);
        if (heldKeys)
        {
            comparison.Grid.Focus();
        }
        Announcer.Of(TopLevel.GetTopLevel(this))?.Tell(comparison.Said, Urgency.Polite, comparison);
    }

    /// <summary>A compared method to open: in the later recording that holds it, at the line most of its samples there were at.</summary>
    private ProfiledMethod OfComparison(HotSpot method)
    {
        RunComparison compared = comparison.Comparison!;
        Snapshot shown = compared.After.Methods.Any(m => m.Code == method.Code) ? compared.After : compared.Before;
        return new ProfiledMethod(method.Name, method.Code) { In = shown, Offsets = shown.Methods.FirstOrDefault(m => m.Code == method.Code)?.Offsets };
    }

    /// <summary>A tool window's table of the page's rows (<see cref="CellGrid.Under"/>), named for a screen reader as its tab
    /// is, its <paramref name="titles"/> over it in <paramref name="table"/>, each number's column as wide as its widest number.</summary>
    private static CellGrid TableOf(Words named, ColumnTitles titles, out DockPanel table)
    {
        CellGrid grid = CellGrid.Under(titles.Fitting(_ => { }));
        ShownWords.Set(grid, AutomationProperties.NameProperty, named);
        table = new DockPanel { Children = { titles, grid } };
        return grid;
    }

    private void OpenSpot(int row)
    {
        if (row < HotSpots.Count)
        {
            Open(HotSpots[row].Name, HotSpots[row].Code, HotSpots[row].Offsets);
        }
    }

    private void OpenLine(int row)
    {
        if (row < OwnLines.Count && OwnLines[row] is { } line)
        {
            OpenRequested?.Invoke(this, new ProfiledMethod(line.Spot.Name, line.Spot.Code) { At = (line.File, line.Line) });
        }
    }

    /// <summary>A row's menu: its source first, greyed for one that stands for no code.</summary>
    private static IReadOnlyList<Control> SourceOf(Action open, bool coded) => [ListMenus.Source(open, coded ? null : Refusals.NoCodeBehindRow)];

    private static IReadOnlyList<Control> MenuOf(CellGrid grid, Func<int, bool> coded, Action<int> open) =>
        grid.ChosenRows is [int row, ..] ? SourceOf(() => open(row), coded(row)) : [];

    private void OpenKept(int row)
    {
        if (row < Kept.Count)
        {
            OpenKeptRequested?.Invoke(this, Kept[row].Path);
        }
    }

    /// <summary>A kept snapshot's cells: its name, strong, when it ran, how long and as what build, a dash where that is not
    /// known, and its file's size.</summary>
    private TableColumn<SnapshotFile>[] KeptColumns() =>
    [
        new(ProfilingWords.NameColumn, NameOf, Strong: _ => true),
        new(ProfilingWords.WhenColumn, file => WhenOf(file).Shown, Muted: _ => true),
        new(ProfilingWords.LengthColumn, file => facts.GetValueOrDefault(file.Name)?.LengthMs is double ms ? Durations.Words(TimeSpan.FromMilliseconds(ms)).Shown : ComparisonView.Absent, Number: true),
        new(ProfilingWords.BuildColumn, file => facts.GetValueOrDefault(file.Name) is { Optimized: bool optimized } known
            ? known.Configuration ?? (optimized ? ComparisonView.Absent : ProfilingWords.NotOptimized.Shown) : ComparisonView.Absent),
        new(ProfilingWords.SizeColumn, file => Sizes.Words(file.Bytes).Shown, Number: true),
    ];

    /// <summary>Open Snapshot pressed: a .nettrace file to read.</summary>
    public event EventHandler? OpenSnapshotRequested;

    /// <summary>A method to find in the source: its name as the profiler gives it, and where it is.</summary>
    public event EventHandler<ProfiledMethod>? OpenRequested;

    public Snapshot? Snapshot { get; private set; }

    /// <summary>The call tree's rows as listed now.</summary>
    public IReadOnlyList<MeasuredRow<CallNode>> Rows => calls.Rows;

    public FlameGraph Flame => flame;

    public string Status => status.Text ?? string.Empty;

    /// <summary>Offers over the run what a console offers of its program (a terminal, for one needing it), until that
    /// console's offer goes.</summary>
    public void Offer(OutputView console)
    {
        if (offering != console)
        {
            LetGoOfOffer();
            offering = console;
            console.OfferChanged += ShowOffer;
        }
        ShowOffer(console, EventArgs.Empty);
    }

    private void LetGoOfOffer()
    {
        if (offering is not null)
        {
            offering.OfferChanged -= ShowOffer;
            offering = null;
        }
    }

    /// <summary>What the window offers over its run, null while it offers nothing.</summary>
    public string? Offered => offer.Said;

    private void ShowOffer(object? sender, EventArgs e)
    {
        if (offering?.OfferWords is not { } said)
        {
            LetGoOfOffer();
            offer.Say(null);
            return;
        }
        ShownWords.Set(offerLink, ContentControl.ContentProperty, said.Link);
        offer.Say(said.Said);
    }

    /// <summary>A run is starting, its program not yet at the profiler: Kill ends it, and nothing is recorded to snapshot.</summary>
    public void Starting(string name)
    {
        stop.IsVisible = false;
        heap.IsVisible = false;
        kill.IsVisible = true;
        release.IsVisible = false;
        ShownWords.Set(status, TextBlock.TextProperty, ProfilingWords.StartingUnder(name));
    }

    /// <summary>A run has begun; one attached to a program Profile did not start has no Kill, the program being another's;
    /// <paramref name="heapTip"/> is said under Get Memory Snapshot's tip.</summary>
    public void Running(string name, Func<TimeSpan> clock, bool killable = true, Words? heapTip = null)
    {
        ActionTips.About(heap, heapTip);
        running = name;
        elapsed = clock;
        stop.IsVisible = true;
        kill.IsVisible = killable;
        heap.IsVisible = true;
        release.IsVisible = false;
        nothing = ProfilingWords.ProfilingUntilSnapshot(name);
        ticking.Start();
        ShowPage(Snapshot is null ? ProfilerPage.CallTree : Page);
    }

    /// <summary>The run is over, or never began; when it found nothing to show, says why, in the window's middle while
    /// it has no snapshot to show.</summary>
    public void Stopped(Words? why = null)
    {
        ticking.Stop();
        stop.IsVisible = false;
        kill.IsVisible = false;
        heap.IsVisible = false;
        nothing = why ?? ProfilingWords.ProfilePlaceholder;
        if (why is not null)
        {
            ShownWords.Set(status, TextBlock.TextProperty, why);
            if (Snapshot is null)
            {
                ShowPage(ProfilerPage.CallTree);
            }
        }
        SayNothing(Page == ProfilerPage.Memory);
    }

    /// <summary>Kill shown or not whatever the run: the program Profile started goes on after its snapshot, until it ends.</summary>
    public void ShowKill(bool shown) => kill.IsVisible = shown;

    /// <summary>Whether Kill is there.</summary>
    public bool CanKill => kill.IsVisible;

    /// <summary>Whether the window follows a run as it goes: its time ticking, Get Snapshot there.</summary>
    public bool IsFollowing => ticking.IsEnabled;

    /// <summary>What the window's middle says while it has nothing on the page shown.</summary>
    public string Placeholder => placeholder.IsVisible ? placeholder.Text ?? string.Empty : string.Empty;

    /// <summary>Shows a snapshot of the run named; <paramref name="released"/> where its Release build may be profiled in
    /// its place, offered beside one not optimized, and <paramref name="ownCode"/> the person's own methods in it; with
    /// <paramref name="beside"/>, an older one looked at while a run goes on, which is followed as before.</summary>
    public void Show(Snapshot snapshot, string name, bool released = false, IReadOnlyDictionary<MethodCode, MethodLines>? ownCode = null, bool beside = false)
    {
        if (!beside)
        {
            Stopped();
        }
        own = ownCode ?? new Dictionary<MethodCode, MethodLines>();
        release.IsVisible = released && snapshot.BuiltAs is { Optimized: false };
        snapshotName = name;
        choosing++;
        timeline.Snapshot = snapshot;
        timelineBand.IsVisible = true;
        // A snapshot opened from the list is shown, not the list again.
        if (pages.Choice == ProfilerPage.Snapshots)
        {
            pages.Choice = ProfilerPage.CallTree;
        }
        Fill(snapshot);
    }

    /// <summary>The timeline, where a drag chooses the stretch the other views show.</summary>
    public Timeline Timeline => timeline;

    /// <summary>Which stretch was chosen last, so one worked out after another was chosen is dropped.</summary>
    private int choosing;

    /// <summary>Shows a stretch of the run, or all of it. A stretch's trees are worked out off the UI thread, which a long
    /// run's would hold for a while; the window shows the run as it was until they land.</summary>
    private async Task ChooseAsync((double From, double To)? stretch)
    {
        if (timeline.Snapshot is not { } whole)
        {
            return;
        }
        int chosen = ++choosing;
        if (stretch is not { } span)
        {
            Fill(whole);
            return;
        }
        ShownWords.Set(status, TextBlock.TextProperty, ProfilingWords.ReadingStretch(snapshotName, Numbers.Column(span.From - whole.StartMs, 0), Numbers.Column(span.To - whole.StartMs, 0)));
        // Shown on a later turn of the window's loop even when worked out already, so a choice never fills the views itself.
        Snapshot within = await BackgroundWork.Run(() => whole.Within(span.From, span.To)).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
        if (chosen == choosing)
        {
            Fill(within);
        }
    }

    /// <summary>A run's name with what its program was built as after it: Shop (Debug).</summary>
    public static Words AsBuilt(string name, ProfiledBuild? build) => build switch
    {
        { Configuration: { } configuration } => ProfilingWords.RunBuiltAs(name, configuration),
        { Optimized: false } => ProfilingWords.RunNotOptimized(name),
        _ => Words.Verbatim(name),
    };

    /// <summary>The pages of what .NET's own runtime tells of a run, and .NET Framework's doesn't.</summary>
    private static readonly ProfilerPage[] Untold = [ProfilerPage.Async, ProfilerPage.Allocations, ProfilerPage.Collections];

    /// <summary>What a snapshot of a program on .NET Framework says of how it was taken: held to be looked at for how much of its
    /// time, which its times are the longer by, and how many looks found a stack that could not be walked; null for any other.</summary>
    public static Words? HeldSaid(Snapshot snapshot) => snapshot.HeldShare is { } share
        ? ProfilingWords.HeldToSample(share: Numbers.Percent(100 * share, 0), unwalked: snapshot.Unwalked) : null;

    /// <summary>Shows a snapshot, the whole run's or a stretch of it, in every view but the timeline.</summary>
    private void Fill(Snapshot snapshot)
    {
        ProfilerPage current = pages.Choice;
        Snapshot = snapshot;
        Snapshot whole = snapshot.Whole;
        Words named = AsBuilt(snapshotName, whole.BuiltAs);
        ShownWords.Set(status, TextBlock.TextProperty, snapshot.FramesAlone
            ? ProfilingWords.FramesAloneSummary(named, Durations.Words(snapshot.Duration), snapshot.GameFrames.Count)
            : ReferenceEquals(whole, snapshot)
            ? ProfilingWords.SnapshotRunSummary(named, Durations.Words(snapshot.Duration), snapshot.Threads.Count, Numbers.Words(snapshot.Samples),
                snapshot.CutShort is null ? "whole" : "cut")
            : ProfilingWords.StretchSummary(named, Numbers.Column(snapshot.StartMs - whole.StartMs, 0), Numbers.Column(snapshot.EndMs - whole.StartMs, 0),
                Numbers.Column(whole.Duration.TotalMilliseconds, 0), Numbers.Words(snapshot.Samples)));
        ShownWords.Set(heldNote, TextBlock.TextProperty, HeldSaid(snapshot));
        heldNote.IsVisible = snapshot.HeldShare is not null;
        foreach (ToggleButton page in pages.Toggles)
        {
            ToolButtons.Grey(page, null);
        }
        if (snapshot.HeldShare is not null)
        {
            foreach (ProfilerPage page in Untold)
            {
                ToolButtons.Grey(pages[page], ProfilingWords.FrameworkTellsNone);
            }
            current = Untold.Contains(current) ? ProfilerPage.CallTree : current;
        }
        samplePeriod = snapshot.SampleMs;
        callTree = snapshot.Calls();
        calls.Show(callTree.Tops);
        // The hot path opened: down the heaviest callee while it holds at least half of its caller's time, its last chosen.
        if (callTree.Tops.Count > 0)
        {
            List<CallNode> opened = [];
            CallNode at = callTree.Tops[0];
            for (int depth = 0; depth < 60 && at.Children.Count > 0; depth++)
            {
                opened.Add(at);
                CallNode heaviest = at.Ordered[0];
                if (heaviest.Total * 2 < at.Total && depth > 0)
                {
                    break;
                }
                at = heaviest;
            }
            // As far as the last method of the person's own on it, open where it calls others of theirs, a library's folded below.
            if (opened.Append(at).LastOrDefault(IsOwn) is { } last)
            {
                opened = [.. opened.TakeWhile(node => node != last)];
                if (last.Children.Any(IsOwn))
                {
                    opened.Add(last);
                }
                at = last;
            }
            calls.Open(opened);
            calls.Choose(calls.Rows.FirstOrDefault(r => r.Node == at));
        }
        spots.Table = new ListedTable<HotSpot>(SpotColumns(snapshot), snapshot.HotSpots, tip: spot => spot.Called?.Whole, key: spot => (spot.Name, spot.Module, spot.Code));
        IReadOnlyList<OwnLine> lines = snapshot.LinesOf(own);
        IReadOnlyDictionary<string, string> apart = NamesApart.OfEach(lines.Select(l => l.File), null);
        mine.Table = new ListedTable<OwnLine>(LineColumns(snapshot, apart), lines, tip: line => line.Spot.Called?.Whole, key: line => (line.File, line.Line, line.Spot.Code));
        LinesShown?.Invoke(this, EventArgs.Empty);
        flame.SampleMs = snapshot.SampleMs;
        flame.Root = snapshot.All;
        frames.Show(snapshot.UiFrames, whole.StartMs, FramesView.WhyNone(snapshot));
        // A game's run shows its engine's own frames on the page, an Avalonia app's (or none) every other's.
        GameFramesView? of = whole.Game is null ? null : whole.Game.Kind == FrameEngine.Unity ? unity : game;
        game.IsVisible = of == game;
        unity.IsVisible = of == unity;
        frames.IsVisible = whole.Game is null;
        if (whole.Game is { } played)
        {
            of!.Show(played, snapshot.GameFrames, snapshot.Joined, whole.StartMs);
        }
        // A run of a game's frames alone has no samples for the pages of calls to show.
        ShowPageLater(snapshot.FramesAlone && current is ProfilerPage.CallTree or ProfilerPage.HotSpots or ProfilerPage.FlameGraph ? ProfilerPage.Frames : current);
        tasks.Show(snapshot);
        // The type chosen stays chosen in a stretch that allocated it, else the one that allocated the most is.
        types.Table = new ListedTable<AllocatedType>(TypeColumns(snapshot.Allocations.Sum(a => a.Bytes)), snapshot.Allocations, tip: type => type.Whole, key: type => type.Name);
        typesTable.IsVisible = snapshot.Allocations.Count > 0;
        if (types.ChosenRows.Count == 0 && snapshot.Allocations.Count > 0)
        {
            types.Choose((0, 0), (0, 0));
        }
        ShowBackTraces();
        IReadOnlyList<Collection> gcs = snapshot.Collections;
        collections.Table = new ListedTable<Collection>(CollectionColumns, gcs, key: gc => gc.Number);
        collectionsTable.IsVisible = gcs.Count > 0;
        ShownWords.Set(collectionsSummary, TextBlock.TextProperty, gcs.Count == 0 ? ProfilingWords.NoCollections
            : ProfilingWords.CollectionsSummary(Numbers.Words(gcs.Count),
                gcs.GroupBy(c => c.Generation).OrderBy(g => g.Key).Select(g => ProfilingWords.OfGeneration(Numbers.Words(g.Count()), g.Key.ToString(System.Globalization.CultureInfo.InvariantCulture))).Aggregate(Clauses.Beside),
                Numbers.Column(gcs.Sum(c => c.PauseMs), 1), Numbers.Column(gcs.Max(c => c.PauseMs), 1)));
        ShowPage(shownPage);
    }

    private ProfilerPage shownPage;

    private void ShowPageLater(ProfilerPage page) => shownPage = page;

    /// <summary>The hot spots, the most own time first.</summary>
    public IReadOnlyList<HotSpot> HotSpots => (spots.Table as ListedTable<HotSpot>)?.Items ?? [];

    /// <summary>The time by the lines of the person's own code, as My Code Only lists it, the most first.</summary>
    public IReadOnlyList<OwnLine> OwnLines => (mine.Table as ListedTable<OwnLine>)?.Items ?? [];

    /// <summary>Other lines are shown (<see cref="OwnLines"/>): another recording's, or another stretch's.</summary>
    public event EventHandler? LinesShown;

    /// <summary>Whether Hot Spots lists the person's own lines alone, each with the time of what it called.</summary>
    public bool MyCodeOnly
    {
        get => mineOnly.IsChecked == true;
        set => mineOnly.IsChecked = value;
    }

    /// <summary>The table of the person's own lines, for their keys and clicks.</summary>
    public CellGrid OwnLinesGrid => mine;

    /// <summary>The Hot Spots page's table, the Allocations page's types and the GC page's collections, for a person's keys
    /// and clicks.</summary>
    public CellGrid HotSpotsGrid => spots;

    public CellGrid TypesGrid => types;

    public CellGrid CollectionsGrid => collections;

    /// <summary>The types allocated, the most first.</summary>
    public IReadOnlyList<AllocatedType> Types => (types.Table as ListedTable<AllocatedType>)?.Items ?? [];

    /// <summary>The chosen type's back traces as listed now.</summary>
    public IReadOnlyList<MeasuredRow<CallNode>> BackTraces => backTraces.Rows;

    /// <summary>The GC page's summary line.</summary>
    public string CollectionsSummary => collectionsSummary.Text ?? string.Empty;

    /// <summary>Chooses a type on the Allocations page.</summary>
    public void SelectType(AllocatedType type)
    {
        int row = Types.ToList().IndexOf(type);
        if (row >= 0)
        {
            types.Choose((row, 0), (row, 0));
        }
    }

    /// <summary>The back traces of the type the keys stand on among those chosen, listed again only where it changed.</summary>
    private void ShowBackTraces()
    {
        AllocatedType? type = types.ChosenRows.Count > 0 && types.Caret.Row < Types.Count ? Types[types.Caret.Row] : null;
        if (ReferenceEquals(type, traced))
        {
            return;
        }
        traced = type;
        TreeShownChanged?.Invoke(this, EventArgs.Empty);
        backTraces.Show(type is null ? [] : [type.BackTraces]);
        if (type is null)
        {
            return;
        }
        // Opened down the heaviest callee a dozen deep, as the type is chosen.
        List<CallNode> opened = [type.BackTraces];
        for (CallNode at = type.BackTraces; opened.Count <= 12 && at.Children.Count > 0; opened.Add(at))
        {
            at = at.Ordered[0];
        }
        backTraces.Open(opened);
    }

    /// <summary>An allocated type's cells: its name, strong, its share of all the run allocated (<paramref name="whole"/>
    /// bytes) and its size.</summary>
    private static TableColumn<AllocatedType>[] TypeColumns(long whole) =>
    [
        new(ProfilingWords.TypeColumn, type => type.Written.Shown, Strong: _ => true),
        new(ProfilingWords.ShareColumn, type => Numbers.Percent(whole > 0 ? 100.0 * type.Bytes / whole : 0, 1).Shown, Number: true),
        new(ProfilingWords.SizeColumn, type => Sizes.Words(type.Bytes).Shown, Number: true),
    ];

    /// <summary>A collection's cells: its number in the run, its generation, when it began, how long it paused the program,
    /// and why, in the runtime's words, muted.</summary>
    private static readonly TableColumn<Collection>[] CollectionColumns =
    [
        new(ProfilingWords.CollectionColumn, gc => Numbers.Words(gc.Number).Shown, Number: true),
        new(ProfilingWords.GenerationColumn, gc => Numbers.Words(gc.Generation).Shown, Number: true),
        new(ProfilingWords.WhenColumn, gc => ProfilingWords.Milliseconds(Numbers.Column(gc.AtMs, 0)).Shown, Number: true),
        new(ProfilingWords.PauseColumn, gc => ProfilingWords.Milliseconds(Numbers.Column(gc.PauseMs, 2)).Shown, Number: true),
        new(ProfilingWords.ReasonColumn, gc => gc.Reason, Muted: _ => true),
    ];

    /// <summary>Opens or closes a row of the call tree, as a click on its chevron does.</summary>
    public void Toggle(MeasuredRow<CallNode> row) => calls.Toggle(row);

    /// <summary>The method's column of the call tree or the back traces: its type's and namespace's part muted before its own
    /// name, which is strong; a top row's (a thread's, a type's) strong, alone.</summary>
    private static TableColumn<CallNode> MethodOf(Func<CallNode, bool> top) =>
        new(ProfilingWords.MethodColumn, node => NamedMethod.Of(node, top(node)).Whole, Strong: node => NamedMethod.Of(node, top(node)).Strong,
            MutedBefore: node => NamedMethod.Of(node, top(node)).Owner.Length);

    /// <summary>A row's method opened at its source, a GDScript function's at its script's line; false for a thread or a
    /// type, at the top, which stand for no method.</summary>
    private bool OpenRow(CallNode node)
    {
        if (node.Script is { } function && Snapshot?.Whole.Game is { } game)
        {
            ScriptOpened?.Invoke(this, (function, game.Folder));
            return true;
        }
        return !callTree.Tops.Contains(node) && Open(node.Name, node.Code, node.Offsets);
    }

    /// <summary>Whether a call is of a method of the person's own.</summary>
    private bool IsOwn(CallNode node) => node.Code is { } code && own.ContainsKey(code);

    /// <summary>The page last asked shown.</summary>
    public ProfilerPage Page { get; private set; }

    /// <summary>The call tree's row chosen, or null.</summary>
    public MeasuredRow<CallNode>? ChosenCall => calls.List.SelectedItem as MeasuredRow<CallNode>;

    /// <summary>A GDScript function's row of the call tree opened: its script, at its line.</summary>
    public event EventHandler<(ScriptFunction Function, string Folder)>? ScriptOpened;

    /// <summary>A frame of a Godot game opened on what it spent: the window narrowed to the frame, the call tree shown with
    /// the frame's costliest function chosen, a GDScript function's or a C# method's by its own time.</summary>
    public async Task OpenFrameAsync(GameFrame frame)
    {
        await ChooseAsync((frame.StartMs, frame.EndMs));
        ShowPage(ProfilerPage.CallTree);
        if (Costliest(callTree.Tops) is not { } costliest)
        {
            return;
        }
        // Up to its top row: a thread's node has the whole run's above it, which no row shows.
        List<CallNode> path = [];
        for (CallNode? at = costliest; at is not null; at = callTree.Tops.Contains(at) ? null : at.Parent)
        {
            path.Insert(0, at);
        }
        calls.Reveal(path);
    }

    /// <summary>The function under some roots that spent the most time in itself: a GDScript function, or a C# method with
    /// its source; the runtime's and Godot's native frames left aside.</summary>
    public static CallNode? Costliest(IEnumerable<CallNode> roots)
    {
        CallNode? best = null;
        Stack<CallNode> left = new(roots);
        while (left.TryPop(out CallNode? node))
        {
            if ((node.Script is not null || node.Code is not null) && (best is null || node.Self > best.Self))
            {
                best = node;
            }
            foreach (CallNode child in node.Children)
            {
                left.Push(child);
            }
        }
        return best;
    }

    /// <summary>Goes to a method's source; false for a row no source has (a thread, the runtime's own frames).</summary>
    private bool Open(string method, MethodCode? code, IReadOnlyDictionary<int, int>? offsets = null)
    {
        if (method.StartsWith('[') || method.StartsWith("Thread ", StringComparison.Ordinal))
        {
            return false;
        }
        OpenRequested?.Invoke(this, new ProfiledMethod(method, code) { Offsets = offsets });
        return true;
    }

    /// <summary>Whether the page shown holds a tree: the call tree, the back traces, a Frames page's table, the async
    /// operations, or a set's shortest paths to roots on the Memory page.</summary>
    public bool TreeShown => TreeOfPage() is not null;

    /// <summary>Raised as what decides <see cref="TreeShown"/> may have changed: the page shown, its tab, the type traced.</summary>
    public event EventHandler? TreeShownChanged;

    /// <summary>Every row of the page's tree opened, for the window's Expand All.</summary>
    public void ExpandAll() => TreeOfPage()?.Expand();

    /// <summary>Every row of the page's tree closed, for the window's Collapse All.</summary>
    public void CollapseAll() => TreeOfPage()?.Collapse();

    private (Action Expand, Action Collapse)? TreeOfPage() => Page switch
    {
        ProfilerPage.CallTree when calls.Table.IsVisible => (() => calls.ExpandAll(), () => calls.CollapseAll()),
        ProfilerPage.Allocations when allocations.IsVisible && traced is not null => (() => backTraces.ExpandAll(), () => backTraces.CollapseAll()),
        ProfilerPage.Frames when framesPage.IsVisible && game.IsVisible => (() => game.ExpandAll(), () => game.CollapseAll()),
        ProfilerPage.Frames when framesPage.IsVisible && unity.IsVisible => (() => unity.ExpandAll(), () => unity.CollapseAll()),
        ProfilerPage.Frames when framesPage.IsVisible => (() => frames.ExpandAll(), () => frames.CollapseAll()),
        ProfilerPage.Async when tasks.IsVisible => (() => tasks.ExpandAll(), () => tasks.CollapseAll()),
        ProfilerPage.Memory when memory.IsVisible && memory.PathsShown => (() => memory.ExpandAll(), () => memory.CollapseAll()),
        _ => null,
    };

    /// <summary>What the window's middle says and offers: on the Memory page a memory snapshot while the program runs, and once a
    /// run is read that its recording holds none.</summary>
    private void SayNothing(bool memoryPage)
    {
        bool following = IsFollowing;
        placeholder.Say(!memoryPage ? nothing : following ? ProfilingWords.GetMemorySnapshotFirst : Snapshot is not null ? ProfilingWords.RecordingHoldsNoMemory : nothing);
        (string Action, Words Title)[] offers = !following ? [(AppActions.Profile, ProfilingWords.ProfileOffer)] : memoryPage ? [(AppActions.MemorySnapshot, ActionTitles.MemorySnapshot)] : [];
        placeholder.Offer(offers);
    }

    /// <summary>Shows a page; the placeholder's words when it has nothing to show.</summary>
    public void ShowPage(ProfilerPage page)
    {
        Page = page;
        pages.Choice = page;
        Control[] views = [calls.Table, spotsTable, flameScroll, framesPage, tasks, allocations, garbage, memory, keptPage, comparison];
        bool shown = false;
        for (int i = 0; i < views.Length; i++)
        {
            bool showing = i == (int)page && ((ProfilerPage)i switch
            {
                ProfilerPage.Memory => Memory is not null,
                ProfilerPage.Snapshots => keptFolder is not null,
                ProfilerPage.Comparison => comparison.Comparison is not null,
                _ => Snapshot is not null,
            });
            views[i].IsVisible = showing;
            shown |= showing;
        }
        // The person's own lines in the place of every method, while asked for and there are any.
        bool ownLines = page == ProfilerPage.HotSpots && spotsTable.IsVisible && OwnLines.Count > 0;
        mineOnly.IsVisible = ownLines || (page == ProfilerPage.Comparison && comparison.Comparison is { HoldsOwn: true });
        comparison.OwnAlone = MyCodeOnly;
        mineTable.IsVisible = ownLines && MyCodeOnly;
        spotsTable.IsVisible = spotsTable.IsVisible && !mineTable.IsVisible;
        SayNothing(page == ProfilerPage.Memory);
        placeholder.IsVisible = !shown;
        TreeShownChanged?.Invoke(this, EventArgs.Empty);
        // The run's timeline goes with its views, not with the list of runs; the Frames page has its frames' own.
        timelineBand.IsVisible = timeline.Snapshot is not null && page is not (ProfilerPage.Snapshots or ProfilerPage.Comparison or ProfilerPage.Frames);
        // The chosen operation's runs are marked while its page is shown.
        timeline.Marked = page == ProfilerPage.Async ? tasks.Chosen?.Stretches ?? [] : [];
    }

    /// <summary>A hot spot's cells: its method (its type and namespace muted before its own name, strong), its own time's
    /// share of the run's samples, its own time and its time with what it calls.</summary>
    private static TableColumn<HotSpot>[] SpotColumns(Snapshot shot) =>
    [
        MethodNamed<HotSpot>(spot => spot),
        new(ProfilingWords.ShareColumn, spot => shot.Samples > 0 ? Numbers.Percent(100.0 * spot.Self / shot.Samples, 1).Shown : string.Empty, Number: true),
        new(ProfilingWords.OwnTimeColumn, spot => ProfilingWords.Milliseconds(Numbers.Column(spot.Self * shot.SampleMs, 0)).Shown, Number: true),
        new(ProfilingWords.TimeInAllColumn, spot => ProfilingWords.Milliseconds(Numbers.Column(spot.Total * shot.SampleMs, 0)).Shown, Number: true),
    ];

    /// <summary>The column naming a row's method, its type muted before its own name.</summary>
    internal static TableColumn<T> MethodNamed<T>(Func<T, HotSpot> spot) =>
        new(ProfilingWords.MethodColumn, row => NamedOf(spot(row)).Whole, Strong: row => NamedOf(spot(row)).Strong, MutedBefore: row => NamedOf(spot(row)).Owner.Length);

    private static NamedMethod NamedOf(HotSpot spot) => NamedMethod.Of(spot.Name, spot.Called, false);

    /// <summary>A line's cells: its method, where it is, its share of the run's samples and its time with what it called of a
    /// library's, and with every call under it.</summary>
    private static TableColumn<OwnLine>[] LineColumns(Snapshot shot, IReadOnlyDictionary<string, string> apart) =>
    [
        MethodNamed<OwnLine>(line => line.Spot),
        new(ProfilingWords.LineColumn, line => FilePlace.Of(line.File, line.Line - 1, apart).Shown),
        .. SpotColumns(shot)[1..].Select(column => new TableColumn<OwnLine>(column.Title, line => column.Text(line.Spot), Number: true)),
    ];

    /// <summary>A method's name as a row shows it: its type's and namespace's part, muted before its own (none for a thread,
    /// a native frame or words of the person's language), its own name, and whether that is strong.</summary>
    private readonly record struct NamedMethod(string Owner, Words Own, bool Strong)
    {
        /// <summary>Its whole name as a table's cell holds it.</summary>
        public string Whole => Owner + Own.Shown;

        /// <summary>A node's name: a thread's or a type's in words, strong where it is a top row's.</summary>
        public static NamedMethod Of(CallNode node, bool top) =>
            node.NameWords is { } words ? new(string.Empty, words, top) : Of(node.Name, node.Called, top);

        /// <summary>A method as its code names it, its type before its own name; a native frame by its module, quiet.</summary>
        public static NamedMethod Of(string traced, ProfiledName? called, bool top) => called is null ? new(string.Empty, Words.Verbatim(traced), top)
            : called.Owner == 0 ? new(string.Empty, called.Written, true)
            : new(called.Written.English[..called.Owner], Words.Verbatim(called.Written.English[called.Owner..]), true);
    }
}
