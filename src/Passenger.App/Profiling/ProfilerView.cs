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
using Passenger.App.Tables;
using Passenger.App.ToolWindows;

namespace Passenger.App.Profiling;

/// <summary>A row of the call tree or of a type's back traces: a node, how deep it sits, and whether its callees are listed
/// under it.</summary>
public sealed class CallRow(CallNode node, int depth, TreeRows<CallRow> list, Func<Words, Words, Words> weighed, int whole, double scale = 1) : Observable, ITreeRow
{
    private bool isExpanded;
    private List<CallRow>? callees;

    public CallNode Node { get; } = node;
    public int Depth { get; } = depth;

    /// <summary>The rows the row is in, which its callees join when it opens.</summary>
    public TreeRows<CallRow> List { get; } = list;

    /// <summary>Its share and weight said by what the weight counts (<see cref="ProfilingWords.CallTime"/> of samples,
    /// <see cref="ProfilingWords.CallKilobytes"/> allocated), and the whole a share is of.</summary>
    public Func<Words, Words, Words> Weighed { get; } = weighed;
    public int Whole { get; } = whole;

    /// <summary>How much of the unit one count of the weight is: a sample's milliseconds (<see cref="Snapshot.SampleMs"/>).</summary>
    public double Scale { get; } = scale;

    public bool Expands => Node.Children.Count > 0;

    /// <summary>Its callees' rows, the heaviest first, made the first time it opens.</summary>
    public IReadOnlyList<CallRow> Callees => callees ??= [.. Node.Ordered.Select(c => new CallRow(c, Depth + 1, List, Weighed, Whole, Scale))];

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }
}

/// <summary>A method a row of the profiler window names: as the profiler gives it, and its module and token, which find
/// its source by its PDB; none for a native frame.</summary>
public readonly record struct ProfiledMethod(string Name, MethodCode? Code);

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

    private readonly TreeRows<CallRow> rows = [];
    private readonly TreeList tree;
    private readonly CellGrid spots;
    private readonly DockPanel spotsTable;
    private readonly TreeRows<CallRow> traces = [];
    private readonly CellGrid types;
    private readonly DockPanel typesTable;

    /// <summary>The allocated type whose back traces are listed, null for none.</summary>
    private AllocatedType? traced;
    private readonly TreeList backTraces;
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
    private readonly TextBlock status;
    private readonly EmptyState placeholder;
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
        tree = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
        };
        ReusedRows.Use(tree, Row);
        TreeKeys.Attach<CallRow>(tree, Toggle, OpenRow);
        spots = TableOf(ProfilingWords.HotSpotsTab, ColumnTitles.OfNumbers((ProfilingWords.MethodColumn, 0), (ProfilingWords.ShareColumn, NumberWidth),
            (ProfilingWords.OwnTimeColumn, NumberWidth), (ProfilingWords.TimeInAllColumn, NumberWidth)), out spotsTable);
        spots.RowActed += (_, row) => OpenSpot(row);
        spots.RowSourced += (_, row) => OpenSpot(row);
        types = TableOf(ProfilingWords.AllocationsTab, ColumnTitles.OfNumbers((ProfilingWords.TypeColumn, 0), (ProfilingWords.ShareColumn, NumberWidth),
            (ProfilingWords.SizeColumn, NumberWidth)), out typesTable);
        types.CaretMoved += (_, _) => ShowBackTraces();
        backTraces = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = traces,
        };
        ReusedRows.Use(backTraces, Row);
        TreeKeys.Attach<CallRow>(backTraces, Toggle, row => Open(row.Node.Name, row.Node.Code));
        allocations = new PaneSplit(typesTable, backTraces, "2*,1,3*");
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
        frames = new FramesView();
        game = new GameFramesView { IsVisible = false };
        game.FrameOpened += (_, frame) => IdeErrors.Observe(OpenFrameAsync(frame));
        framesPage = new Panel { Children = { frames, game } };
        tasks = new AsyncView();
        tasks.MethodOpened += (_, method) => Open(method.Traced!, method.Code);
        tasks.ActionRequested += (_, action) => ActionRequested?.Invoke(this, action);
        flame = new FlameGraph();
        flameScroll = new ScrollViewer { Content = flame, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        kept = TableOf(ProfilingWords.SnapshotsTab, ColumnTitles.Of($"*,0,{NumberColumn}", [ProfilingWords.ProgramColumn, ProfilingWords.WhenColumn,
            ProfilingWords.SizeColumn], ColumnTitles.OverList, numbersAt: column => column == 2), out keptTable);
        kept.RowActed += (_, row) => OpenKept(row);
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
        keptHead.Children.Add(reveal);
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
            ProfilingWords.GcTab, ProfilingWords.MemoryTab, ProfilingWords.SnapshotsTab];
        foreach (ProfilerPage page in Enum.GetValues<ProfilerPage>())
        {
            // Named for a screenshot's --click-name: ProfilerHotSpots, ProfilerMemory and the rest.
            pages.Add(page, titles[(int)page], name: $"Profiler{page}");
        }
        pages.Chosen += (_, page) => ShowPage(page);
        Button open = ToolButtons.Of(IconKeys.FolderOpen, ProfilingWords.OpenSnapshot, () => OpenSnapshotRequested?.Invoke(this, EventArgs.Empty));
        open.Name = "ProfilerOpenSnapshot";
        heap = new Button { Name = "ProfilerGetMemorySnapshot", [ShownWords.ContentProperty] = ProfilingWords.GetMemorySnapshot, IsVisible = false };
        heap.Click += (_, _) => MemoryRequested?.Invoke(this, EventArgs.Empty);
        ActionButtons.Mark(heap, AppActions.MemorySnapshot);
        StackPanel right = new() { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, Margin = new Thickness(Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center, Children = { heap, stop, kill, open } };
        DockPanel bar = new();
        DockPanel.SetDock(right, Dock.Right);
        bar.Children.Add(right);
        bar.Children.Add(status);
        Border top = ToolBars.Top(bar);
        Children.Add(top);
        offerLink = offer.Link(null, () => offering?.TakeOffer());
        Children.Add(offer);
        timeline = new Timeline();
        timeline.Chosen += (_, stretch) => IdeErrors.Observe(ChooseAsync(stretch));
        tasks.Marked += (_, stretches) => timeline.Marked = Page == ProfilerPage.Async ? stretches : [];
        timelineBand = new Border { [DockProperty] = Dock.Top, BorderThickness = Hairlines.Below, Child = timeline, IsVisible = false, Padding = new Thickness(0, Gaps.Tight) };
        timelineBand.Bind(Border.BorderBrushProperty, timelineBand.GetResourceObservable(TokenKeys.Divider));
        Children.Add(timelineBand);
        Children.Add(new Panel { Children = { tree, spotsTable, flameScroll, framesPage, tasks, allocations, garbage, memory, keptPage, placeholder } });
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

    /// <summary>The action the empty window offers (Profile), asked for by its link.</summary>
    public event EventHandler<string>? ActionRequested;

    /// <summary>Get Snapshot pressed: end the run and show what it found.</summary>
    public event EventHandler? StopRequested;

    public event EventHandler? KillRequested;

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
    public void ShowKept(string folder, IReadOnlyList<SnapshotFile> files)
    {
        keptFolder = folder;
        kept.Table = new ListedTable<SnapshotFile>(KeptColumns, files, key: file => file.Path);
        keptTable.IsVisible = files.Count > 0;
        ShownWords.Set(keptSummary, TextBlock.TextProperty, files.Count == 0 ? ProfilingWords.NoSnapshotsKept(folder, Snapshots.Kept) : ProfilingWords.SnapshotsKept(files.Count, folder, Snapshots.Kept));
        ToolButtons.Grey(pages[ProfilerPage.Snapshots], null);
        ShowPage(Snapshot is null && Memory is null && !ticking.IsEnabled && files.Count > 0 ? ProfilerPage.Snapshots : pages.Choice);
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
            Open(HotSpots[row].Name, HotSpots[row].Code);
        }
    }

    private void OpenKept(int row)
    {
        if (row < Kept.Count)
        {
            OpenKeptRequested?.Invoke(this, Kept[row].Path);
        }
    }

    /// <summary>A kept snapshot's cells: its program, strong, when it ran and its size.</summary>
    private static readonly TableColumn<SnapshotFile>[] KeptColumns =
    [
        // Named for its program and when it ran, which its other cells say already.
        new(ProfilingWords.ProgramColumn, file => System.Text.RegularExpressions.Regex.Replace(file.Name, @"-\d{8}-\d{6}(-\d+)?$", string.Empty), Strong: _ => true),
        new(ProfilingWords.WhenColumn, file => Moments.Words(new DateTimeOffset(file.Written), MomentParts.DayAndClockSeconds).Shown, Muted: _ => true),
        new(ProfilingWords.SizeColumn, file => Sizes.Words(file.Bytes).Shown, Number: true),
    ];

    /// <summary>Open Snapshot pressed: a .nettrace file to read.</summary>
    public event EventHandler? OpenSnapshotRequested;

    /// <summary>A method to find in the source: its name as the profiler gives it, and where it is.</summary>
    public event EventHandler<ProfiledMethod>? OpenRequested;

    public Snapshot? Snapshot { get; private set; }

    /// <summary>The call tree's rows as listed now.</summary>
    public IReadOnlyList<CallRow> Rows => rows;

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
        ShownWords.Set(status, TextBlock.TextProperty, ProfilingWords.StartingUnder(name));
    }

    /// <summary>A run has begun; one attached to a program Profile did not start has no Kill, the program being another's.</summary>
    public void Running(string name, Func<TimeSpan> clock, bool killable = true)
    {
        running = name;
        elapsed = clock;
        stop.IsVisible = true;
        kill.IsVisible = killable;
        heap.IsVisible = true;
        placeholder.Say(ProfilingWords.ProfilingUntilSnapshot(name));
        placeholder.Offer(null, null);
        ticking.Start();
        if (Snapshot is null)
        {
            ShowPage(ProfilerPage.CallTree);
        }
    }

    /// <summary>The run is over, or never began; when it found nothing to show, says why, in the window's middle while
    /// it has no snapshot to show.</summary>
    public void Stopped(Words? why = null)
    {
        ticking.Stop();
        stop.IsVisible = false;
        kill.IsVisible = false;
        heap.IsVisible = false;
        placeholder.Offer(AppActions.Profile, ProfilingWords.ProfileOffer);
        if (why is not null)
        {
            ShownWords.Set(status, TextBlock.TextProperty, why);
            if (Snapshot is null)
            {
                placeholder.Say(why);
                ShowPage(ProfilerPage.CallTree);
            }
        }
    }

    /// <summary>Kill shown or not whatever the run: the program Profile started goes on after its snapshot, until it ends.</summary>
    public void ShowKill(bool shown) => kill.IsVisible = shown;

    /// <summary>Whether Kill is there.</summary>
    public bool CanKill => kill.IsVisible;

    /// <summary>Whether the window follows a run as it goes: its time ticking, Get Snapshot there.</summary>
    public bool IsFollowing => ticking.IsEnabled;

    /// <summary>What the window's middle says while it has nothing on the page shown.</summary>
    public string Placeholder => placeholder.IsVisible ? placeholder.Text ?? string.Empty : string.Empty;

    public void Show(Snapshot snapshot, string name)
    {
        Stopped();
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

    /// <summary>Shows a snapshot, the whole run's or a stretch of it, in every view but the timeline.</summary>
    private void Fill(Snapshot snapshot)
    {
        ProfilerPage current = pages.Choice;
        Snapshot = snapshot;
        Snapshot whole = snapshot.Whole;
        ShownWords.Set(status, TextBlock.TextProperty, snapshot.FramesAlone
            ? ProfilingWords.FramesAloneSummary(snapshotName, Durations.Words(snapshot.Duration), snapshot.GameFrames.Count)
            : ReferenceEquals(whole, snapshot)
            ? ProfilingWords.SnapshotRunSummary(snapshotName, Durations.Words(snapshot.Duration), snapshot.Threads.Count, Numbers.Words(snapshot.Samples),
                snapshot.CutShort is null ? "whole" : "cut")
            : ProfilingWords.StretchSummary(snapshotName, Numbers.Column(snapshot.StartMs - whole.StartMs, 0), Numbers.Column(snapshot.EndMs - whole.StartMs, 0),
                Numbers.Column(whole.Duration.TotalMilliseconds, 0), Numbers.Words(snapshot.Samples)));
        foreach (ToggleButton page in pages.Toggles)
        {
            ToolButtons.Grey(page, null);
        }
        rows.Clear();
        // A Godot game's frames give its GDScript and Godot's own work, counted as samples of the run's period, beside the threads.
        double period = snapshot.SampleMs > 0 ? snapshot.SampleMs : 1;
        IReadOnlyList<CallNode> gameRoots = whole.Game is { } profile && snapshot.GameFrames.Count > 0
            ? profile.CallRoots(snapshot.GameFrames, snapshot.Samples > 0 ? snapshot.Joined(snapshot.GameFrames).FrameMs : [], period)
            : [];
        int counted = snapshot.Samples > 0 ? snapshot.Samples : Math.Max(1, gameRoots.Sum(r => r.Total));
        foreach (CallNode thread in snapshot.Threads)
        {
            rows.Add(new CallRow(thread, 0, rows, ProfilingWords.CallTime, counted, period));
        }
        foreach (CallNode root in gameRoots)
        {
            rows.Add(new CallRow(root, 0, rows, ProfilingWords.CallTime, counted, period));
        }
        if (rows.Count > 0)
        {
            CallRow at = rows[0];
            for (int depth = 0; depth < 60 && at.Node.Children.Count > 0; depth++)
            {
                Expand(at);
                CallNode heaviest = at.Node.Ordered[0];
                if (heaviest.Total * 2 < at.Node.Total && depth > 0)
                {
                    break;
                }
                at = rows.First(r => r.Node == heaviest);
            }
            tree.SelectedItem = at;
        }
        spots.Table = new ListedTable<HotSpot>(SpotColumns(snapshot), snapshot.HotSpots, key: spot => (spot.Name, spot.Module, spot.Code));
        spotsTable.IsVisible = snapshot.HotSpots.Count > 0;
        flame.SampleMs = snapshot.SampleMs;
        flame.Root = snapshot.All;
        frames.Show(snapshot.UiFrames, whole.StartMs, snapshot.Place is { } elsewhere ? FramesView.InContainer(elsewhere.Where) : null);
        // A Godot game's run shows Godot's own frames on the page, an Avalonia app's (or none) every other's.
        game.IsVisible = whole.Game is not null;
        frames.IsVisible = whole.Game is null;
        if (whole.Game is { } played)
        {
            game.Show(played, snapshot.GameFrames, snapshot.Joined, whole.StartMs);
        }
        // A run of a game's frames alone has no samples for the pages of calls to show.
        ShowPageLater(snapshot.FramesAlone && current is ProfilerPage.CallTree or ProfilerPage.HotSpots or ProfilerPage.FlameGraph ? ProfilerPage.Frames : current);
        tasks.Show(snapshot);
        // The type chosen stays chosen in a stretch that allocated it, else the one that allocated the most is.
        types.Table = new ListedTable<AllocatedType>(TypeColumns(snapshot.Allocations.Sum(a => a.Bytes)), snapshot.Allocations, key: type => type.Name);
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

    /// <summary>The Hot Spots page's table, the Allocations page's types and the GC page's collections, for a person's keys
    /// and clicks.</summary>
    public CellGrid HotSpotsGrid => spots;

    public CellGrid TypesGrid => types;

    public CellGrid CollectionsGrid => collections;

    /// <summary>The types allocated, the most first.</summary>
    public IReadOnlyList<AllocatedType> Types => (types.Table as ListedTable<AllocatedType>)?.Items ?? [];

    /// <summary>The chosen type's back traces as listed now.</summary>
    public IReadOnlyList<CallRow> BackTraces => traces;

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
        traces.Clear();
        if (type is null)
        {
            return;
        }
        CallRow root = new(type.BackTraces, 0, traces, ProfilingWords.CallKilobytes, type.BackTraces.Total);
        traces.Add(root);
        Expand(root);
        CallRow at = root;
        for (int depth = 0; depth < 12 && at.Node.Children.Count > 0; depth++)
        {
            CallNode heaviest = at.Node.Ordered[0];
            at = traces.First(r => r.Node == heaviest);
            Expand(at);
        }
    }

    /// <summary>An allocated type's cells: its name, strong, its share of all the run allocated (<paramref name="whole"/>
    /// bytes) and its size.</summary>
    private static TableColumn<AllocatedType>[] TypeColumns(long whole) =>
    [
        new(ProfilingWords.TypeColumn, type => type.Name, Strong: _ => true),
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

    public void Toggle(CallRow row)
    {
        if (row.IsExpanded)
        {
            Collapse(row);
        }
        else
        {
            Expand(row);
        }
    }

    private static void Expand(CallRow row)
    {
        if (row.IsExpanded || !row.Expands)
        {
            return;
        }
        row.IsExpanded = true;
        row.List.Open(row, TreeRows<CallRow>.Shown(row.Callees, r => r.Callees));
    }

    private static void Collapse(CallRow row)
    {
        row.IsExpanded = false;
        row.List.Close(row);
    }

    /// <summary>A row's method opened at its source, a GDScript function's at its script's line; false for a thread or a
    /// type, at the top, which stand for no method.</summary>
    private bool OpenRow(CallRow row)
    {
        if (row.Node.Script is { } function && Snapshot?.Whole.Game is { } game)
        {
            ScriptOpened?.Invoke(this, (function, game.Folder));
            return true;
        }
        return row.Depth > 0 && Open(row.Node.Name, row.Node.Code);
    }

    /// <summary>The page last asked shown.</summary>
    public ProfilerPage Page { get; private set; }

    /// <summary>The call tree's row chosen, or null.</summary>
    public CallRow? ChosenCall => tree.SelectedItem as CallRow;

    /// <summary>A GDScript function's row of the call tree opened: its script, at its line.</summary>
    public event EventHandler<(ScriptFunction Function, string Folder)>? ScriptOpened;

    /// <summary>A frame of a Godot game opened on what it spent: the window narrowed to the frame, the call tree shown with
    /// the frame's costliest function chosen, a GDScript function's or a C# method's by its own time.</summary>
    public async Task OpenFrameAsync(GameFrame frame)
    {
        await ChooseAsync((frame.StartMs, frame.EndMs));
        ShowPage(ProfilerPage.CallTree);
        if (Costliest(rows.Where(r => r.Depth == 0).Select(r => r.Node)) is not { } costliest)
        {
            return;
        }
        // Up to its top row: a thread's node has the whole run's above it, which no row shows.
        HashSet<CallNode> tops = [.. rows.Where(r => r.Depth == 0).Select(r => r.Node)];
        List<CallNode> path = [];
        for (CallNode? at = costliest; at is not null; at = tops.Contains(at) ? null : at.Parent)
        {
            path.Insert(0, at);
        }
        CallRow? row = null;
        foreach (CallNode node in path)
        {
            if (row is not null)
            {
                Expand(row);
            }
            row = rows.FirstOrDefault(r => r.Node == node);
            if (row is null)
            {
                return;
            }
        }
        tree.SelectedItem = row;
        tree.ScrollIntoView(row!);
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
    private bool Open(string method, MethodCode? code)
    {
        if (method.StartsWith('[') || method.StartsWith("Thread ", StringComparison.Ordinal))
        {
            return false;
        }
        OpenRequested?.Invoke(this, new ProfiledMethod(method, code));
        return true;
    }

    /// <summary>Shows a page; the placeholder's words when it has nothing to show.</summary>
    public void ShowPage(ProfilerPage page)
    {
        Page = page;
        pages.Choice = page;
        Control[] views = [tree, spotsTable, flameScroll, framesPage, tasks, allocations, garbage, memory, keptPage];
        bool shown = false;
        for (int i = 0; i < views.Length; i++)
        {
            bool showing = i == (int)page && ((ProfilerPage)i switch
            {
                ProfilerPage.Memory => Memory is not null,
                ProfilerPage.Snapshots => keptFolder is not null,
                _ => Snapshot is not null,
            });
            views[i].IsVisible = showing;
            shown |= showing;
        }
        placeholder.IsVisible = !shown;
        // The run's timeline goes with its views, not with the list of runs; the Frames page has its frames' own.
        timelineBand.IsVisible = timeline.Snapshot is not null && page is not (ProfilerPage.Snapshots or ProfilerPage.Frames);
        // The chosen operation's runs are marked while its page is shown.
        timeline.Marked = page == ProfilerPage.Async ? tasks.Chosen?.Node.Stretches ?? [] : [];
    }

    /// <summary>A row for whichever call the list hands its container: its chevron, its share and weight, and its method.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<CallRow>(Toggle);
        TextBlock share = Mono(Muted(string.Empty, 170));
        MethodName method = new();
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { chevron, share, method.Row } };
        return line.Showing<CallRow>(row =>
        {
            line.Margin = ListRow.Indent(row.Depth);
            chevron.Expands = row.Node.Children.Count > 0;
            chevron.IsOpen = row.IsExpanded;
            Words percent = row.Whole > 0 ? Numbers.Percent(100.0 * row.Node.Total / row.Whole, 1).PaddedLeft(6) : Words.Verbatim(string.Empty);
            ShownWords.Set(share, TextBlock.TextProperty, row.Weighed(percent, Numbers.Column(row.Node.Total * row.Scale, 0).PaddedLeft(7)));
            method.Show(row.Node, row.Depth == 0);
        });
    }

    /// <summary>A hot spot's cells: its method (its type and namespace muted before its own name, strong), its own time's
    /// share of the run's samples, its own time and its time with what it calls.</summary>
    private static TableColumn<HotSpot>[] SpotColumns(Snapshot shot) =>
    [
        new(ProfilingWords.MethodColumn, spot => NamedMethod.Of(spot.Name, spot.Written, false).Whole, Strong: spot => NamedMethod.Of(spot.Name, spot.Written, false).Strong,
            MutedBefore: spot => NamedMethod.Of(spot.Name, spot.Written, false).Owner.Length),
        new(ProfilingWords.ShareColumn, spot => shot.Samples > 0 ? Numbers.Percent(100.0 * spot.Self / shot.Samples, 1).Shown : string.Empty, Number: true),
        new(ProfilingWords.OwnTimeColumn, spot => ProfilingWords.Milliseconds(Numbers.Column(spot.Self * shot.SampleMs, 0)).Shown, Number: true),
        new(ProfilingWords.TimeInAllColumn, spot => ProfilingWords.Milliseconds(Numbers.Column(spot.Total * shot.SampleMs, 0)).Shown, Number: true),
    ];

    /// <summary>A method's name as a row shows it: its type's and namespace's part, muted before its own (none for a thread,
    /// a native frame or words of the person's language), its own name, and whether that is strong.</summary>
    private readonly record struct NamedMethod(string Owner, Words Own, bool Strong)
    {
        /// <summary>Its whole name as a table's cell holds it.</summary>
        public string Whole => Owner + Own.Shown;

        /// <summary>One the compiler made named as its code names it (<paramref name="written"/>); a thread's strong, alone.</summary>
        public static NamedMethod Of(string traced, Words? written, bool thread)
        {
            if (written is { IsVerbatim: false })
            {
                // Top-level statements, or what is written in them: words of the person's language, whole.
                return new(string.Empty, written, true);
            }
            string name = written?.English ?? traced;
            if (thread || name.StartsWith('['))
            {
                return new(string.Empty, Words.Verbatim(name), thread);
            }
            string bare = name.Split('(')[0];
            int dot = bare.LastIndexOf('.');
            string owner = dot > 0 ? bare[..(dot + 1)] : string.Empty;
            return new(owner, Words.Verbatim(name[owner.Length..]), true);
        }
    }

    /// <summary>A method's name: its own strong, its type's and namespace's muted before it, one the compiler made as its code
    /// names it; a thread's, strong, alone.</summary>
    private sealed class MethodName
    {
        private readonly TextBlock before = Muted(string.Empty, double.NaN);
        /// <summary>Its own name, which a reader hears a row of it by, after the row's figures.</summary>
        private readonly TextBlock own = ReusedRows.Names(new TextBlock { VerticalAlignment = VerticalAlignment.Center });

        public MethodName() => Row = new ShrinkingRow { Children = { before, own } };

        public ShrinkingRow Row { get; }

        /// <summary>A node's name: a thread's in words, said in the person's language.</summary>
        public void Show(CallNode node, bool thread)
        {
            if (node.NameWords is { } words)
            {
                before.IsVisible = false;
                ShownWords.Set(own, TextBlock.TextProperty, words);
                own.Classes.Set(StyleClasses.Strong, thread);
                return;
            }
            Show(node.Name, node.Written, thread);
        }

        public void Show(string traced, Words? written, bool thread)
        {
            NamedMethod named = NamedMethod.Of(traced, written, thread);
            before.IsVisible = named.Owner.Length > 0;
            ShownWords.Set(before, TextBlock.TextProperty, Words.Verbatim(named.Owner));
            ShownWords.Set(own, TextBlock.TextProperty, named.Own);
            own.Classes.Set(StyleClasses.Strong, named.Strong);
        }
    }

    /// <summary>Words in the code font, at the size of a row's numbers.</summary>
    private static TextBlock Mono(TextBlock block)
    {
        block.Classes.Add(StyleClasses.Code);
        return block;
    }

    private static TextBlock Muted(string text, double width)
    {
        TextBlock block = MutedText.Of(text);
        block.Width = width;
        return block;
    }
}
