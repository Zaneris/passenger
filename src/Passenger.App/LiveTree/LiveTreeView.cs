using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.App.ToolWindows;

namespace Passenger.App.LiveTree;

/// <summary>A row of the tree: an element at its depth, open or not.</summary>
public sealed class LiveTreeRow(Element element, int depth, bool expanded, string? says) : Observable, ITreeRow
{
    private bool isExpanded = expanded;
    private string? said = says;

    public Element Element { get; } = element;

    public int Depth { get; } = depth;

    public bool Expands => Element.Children.Count > 0;

    public bool IsExpanded
    {
        get => isExpanded;
        internal set => Set(ref isExpanded, value);
    }

    /// <summary>What it says, a line, as the app last told it; null for nothing, or before it has.</summary>
    public string? Says
    {
        get => said;
        internal set => Set(ref said, value);
    }
}

/// <summary>The Live Visual Tree window: Select Element and Refresh atop the app's windows and their visual trees (a
/// control's type, #name, what it says and .classes; a template's parts dimmed, or left out; at first open down to the app's own XAML),
/// each row cut in the window's width, never scrolled sideways; for a Godot
/// game, what Select Element picks (2D or 3D) and Pause Game Loop and Next Frame beside them. The element chosen shows in
/// the Properties window (<see cref="LiveDetailsView"/>), whose button the window offers; its place keeps its bars and a few
/// rows of the tree in reach, and asks no more height than its rows and a game's charts need (<see cref="Docking.IWantsHeight"/>).
/// The window only shows; <see cref="LiveTreeController"/> asks the app.</summary>
public sealed class LiveTreeView : DockPanel, Docking.IWantsHeight
{
    private readonly TreeRows<LiveTreeRow> rows = [];
    private readonly TreeList tree;
    private readonly EmptyState placeholder;
    private readonly TextBlock status;
    private readonly TextBlock monitors;
    private readonly Banner banner = Banner.Wrapping();

    /// <summary>Debug, offered in the banner while the app shown was started with Run.</summary>
    private readonly Button debugLink;
    private readonly Panel treePane;

    /// <summary>The bar's buttons and, after them, what is shown.</summary>
    private readonly DockPanel top = new() { Margin = new Thickness(Gaps.Small, 0) };

    /// <summary>Rows the person opened or closed themselves, which keep that over the tree's own choice.</summary>
    private readonly HashSet<long> opened = [];
    private readonly HashSet<long> closed = [];

    private AppTree? shown;
    private bool sourced;
    private bool choosing;

    public LiveTreeView()
    {
        SelectElement = ToolButtons.Toggle(IconKeys.SelectElement, LiveTreeWords.SelectElementTip);
        SelectElement.Click += (_, _) => PickRequested?.Invoke(this, SelectElement.IsChecked == true);
        Button refresh = ToolButtons.Of(AppActions.LiveTreeRefresh, IconKeys.Rerun, ActionTitles.LiveTreeRefresh, _ => RefreshRequested?.Invoke(this, EventArgs.Empty));
        Parts = ToolButtons.Toggle(AppActions.LiveTreeParts, IconKeys.Filter, LiveTreeWords.LeaveOutPartsTip, _ => PartsRequested?.Invoke(this, EventArgs.Empty));
        Parts.IsVisible = false;
        status = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        sources = new ToolDropDown { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Small, 0, 0, 0), IsVisible = false };
        sources[ShownWords.NameProperty] = LiveTreeWords.RunningGame;
        sources[ShownWords.TipProperty] = LiveTreeWords.RunningGameTip;
        sources.SelectionChanged += (_, _) =>
        {
            if (!choosingSource && sources.SelectedIndex >= 0)
            {
                SourceChosen?.Invoke(this, sources.SelectedIndex);
            }
        };
        PickIn = new ToolDropDown { ItemsSource = PickKinds, SelectedIndex = 0, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        PickIn[ShownWords.NameProperty] = LiveTreeWords.PicksIn;
        PickIn[ShownWords.TipProperty] = LiveTreeWords.PicksInTip;
        PickIn.SelectionChanged += (_, _) =>
        {
            if (!showingPickIn && PickIn.SelectedIndex >= 0)
            {
                PickInChosen?.Invoke(this, PicksIn3D);
            }
        };
        PauseLoop = ToolButtons.Toggle(IconKeys.Pause, PauseLoopTip);
        ActionTips.Set(PauseLoop, AppActions.PauseGameLoop, PauseLoopTip);
        PauseLoop.IsVisible = false;
        PauseLoop.Click += (_, _) => LoopRequested?.Invoke(this, AppActions.PauseGameLoop);
        NextFrame = ToolButtons.Of(AppActions.NextFrame, IconKeys.NextFrame, LiveTreeWords.NextFrameTip, action => LoopRequested?.Invoke(this, action));
        NextFrame.IsVisible = false;
        Button properties = ToolButtons.Of(AppActions.ShowProperties, IconKeys.Properties, ToolWindowTitles.Properties, _ => PropertiesRequested?.Invoke(this, EventArgs.Empty));
        // What comes and goes with the tree stands after the rest, which it would move from under a press.
        StackPanel buttons = new()
        {
            Orientation = Orientation.Horizontal,
            Spacing = Gaps.Hair,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { SelectElement, PickIn, refresh, PauseLoop, NextFrame, properties, Parts, sources },
        };
        DockPanel.SetDock(buttons, Dock.Left);
        top.Children.Add(buttons);
        top.Children.Add(status);
        Children.Add(ToolBars.Top(top));

        // One line however narrow the window, its words whole in its tip, so what lies under it never moves as they change.
        monitors = new TextBlock { Classes = { StyleClasses.Muted, StyleClasses.Caption }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        ChartsLink = new Button { Classes = { StyleClasses.Link, StyleClasses.Caption }, [ShownWords.ContentProperty] = LiveTreeWords.ShowCharts, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0) };
        ChartsLink[ShownWords.TipProperty] = LiveTreeWords.ChartsTip;
        // The link says what a click does to what shows: Show charts asks for them however often, Hide charts hides them.
        ChartsLink.Click += (_, _) => ChartsRequested?.Invoke(this, !chartsFit);
        DockPanel.SetDock(ChartsLink, Dock.Right);
        monitorsRow = new DockPanel { [DockProperty] = Dock.Top, Margin = new Thickness(ListRow.TextStart, Gaps.Tight), IsVisible = false, Children = { ChartsLink, monitors } };
        Children.Add(monitorsRow);
        noRoom = new WrappingWords { Classes = { StyleClasses.Muted, StyleClasses.Caption }, [DockProperty] = Dock.Top, Margin = new Thickness(ListRow.TextStart, 0, ListRow.TextStart, Gaps.Tight), IsVisible = false };
        noRoom[ShownWords.TextProperty] = LiveTreeWords.NoRoomForCharts;
        Children.Add(noRoom);
        charts = new ContentControl();
        Children.Add(banner);

        tree = new TreeList
        {
            Classes = { StyleClasses.Tree },
            ItemsSource = rows,
        };
        ReusedRows.Use(tree, Row);
        tree.SizeChanged += (_, _) => Indent();
        tree.SelectionChanged += (_, _) =>
        {
            if (!choosing && tree.SelectedItem is LiveTreeRow row)
            {
                ElementChosen?.Invoke(this, row.Element.Id);
            }
        };
        TreeKeys.Attach<LiveTreeRow>(tree, Toggle, row =>
        {
            if (SourceOf?.Invoke(row.Element.Id) is not { } source)
            {
                return false;
            }
            GoToRequested?.Invoke(this, source);
            return true;
        });
        debugLink = banner.Link(ActionTitles.Debug, () => DebugRequested?.Invoke(this, EventArgs.Empty));
        debugLink.IsVisible = false;
        placeholder = new EmptyState();
        placeholder.ActionRequested += (_, _) => DebugRequested?.Invoke(this, EventArgs.Empty);
        treePane = new Panel { Children = { tree, placeholder } };
        rows.CollectionChanged += (_, _) =>
        {
            deepest = rows.Count == 0 ? 0 : rows.Max(row => row.Depth);
            Indent();
            InvalidateMeasure();
            FollowNeeds();
        };
        // The charts over the tree as tall as they are, up to a bound, giving way first to keep the tree's least in reach.
        chartsSplit = new PaneSplit(charts, treePane, "*,1,*", "auto,1,*");
        chartsSplit.SetPresentation(stack: true, onlySecond: true);
        Children.Add(chartsSplit);
        ShowStatus(LiveTreeController.NothingShown, null);
    }

    /// <summary>How deep the deepest row shown sits, which every row's indent is fitted to.</summary>
    private int deepest;

    /// <summary>The rows in sight indented as the tree's depth and width now ask.</summary>
    private void Indent()
    {
        foreach (Control row in tree.GetVisualDescendants().OfType<ShrinkingRow>())
        {
            if (row.DataContext is LiveTreeRow shown)
            {
                row.Margin = IndentOf(shown);
            }
        }
    }

    private Thickness IndentOf(LiveTreeRow row) => ListRow.Indent(row.Depth, deepest, tree.Bounds.Width);

    /// <summary>What the elements were last told to say, by id, kept from one tree to the next until told again.</summary>
    private readonly Dictionary<long, string> says = [];

    /// <summary>The elements whose words were asked for since the tree was last read.</summary>
    private readonly HashSet<long> asked = [];

    /// <summary>The rows that came into sight with words to ask for, asked together.</summary>
    private readonly List<long> wanted = [];

    /// <summary>The words of rows come into sight are wanted: their elements, by id; answered by <see cref="ShowTexts"/>.</summary>
    public event EventHandler<IReadOnlyList<long>>? TextsWanted;

    /// <summary>What the elements asked for say, each row in sight saying it; null where they could not be read, asked for
    /// again as they next come into sight.</summary>
    public void ShowTexts(IReadOnlyList<long> elements, IReadOnlyDictionary<long, string>? texts)
    {
        if (texts is null)
        {
            asked.ExceptWith(elements);
            return;
        }
        foreach (long id in elements)
        {
            if (texts.TryGetValue(id, out string? said))
            {
                says[id] = said;
            }
            else
            {
                says.Remove(id);
            }
        }
        HashSet<long> told = [.. elements];
        foreach (LiveTreeRow row in rows.Where(row => told.Contains(row.Element.Id)))
        {
            row.Says = says.GetValueOrDefault(row.Element.Id);
        }
    }

    /// <summary>A row came into sight: its words asked for, with those of every other that came with it, unless they have been.</summary>
    private void Want(long id)
    {
        if (TextsWanted is null || !asked.Add(id))
        {
            return;
        }
        wanted.Add(id);
        if (wanted.Count == 1)
        {
            UiThread.Post(() =>
            {
                long[] together = [.. wanted];
                wanted.Clear();
                TextsWanted?.Invoke(this, together);
            });
        }
    }

    /// <summary>The room under a short tree's last row, for the list's edges and a sideways scrollbar.</summary>
    private const double TreeSlack = 10;

    /// <summary>The rows the tree keeps in reach under the charts, and in its place however short its side.</summary>
    private const int RowsKept = 3;

    /// <summary>The most the charts take over a tree that has the rows to fill the rest; over a short tree they take what its
    /// rows leave, up to all of them.</summary>
    private const double ChartsMost = 240;

    /// <summary>The charts over the tree, the charts shown only while a game's monitors are and a row of them has the room.</summary>
    private readonly PaneSplit chartsSplit;

    /// <summary>Said in the charts' place while they are asked for and a row of them has no room.</summary>
    private readonly TextBlock noRoom;

    /// <summary>Whether the charts are asked for, a game's monitors there to chart.</summary>
    private bool chartsAsked;

    /// <summary>Whether a row of the charts has the room and they stand over the tree.</summary>
    private bool chartsFit;

    /// <summary>The height of what stands over the charts and the tree (the bars, the monitors' line, a note), each read
    /// whole as last measured.</summary>
    private double over;

    /// <summary>The words in the tree's place, read whole as last measured, while they show.</summary>
    private double placeholderHigh;

    /// <summary>The tree's own room round its rows: its edges and the slack under its last row.</summary>
    private double TreeChrome => tree.Padding.Top + tree.Padding.Bottom + tree.BorderThickness.Top + tree.BorderThickness.Bottom + TreeSlack;

    /// <summary>The tree's least under the charts and in its place: its rows up to a few, with its own room round them.</summary>
    private double TreeKept => (Math.Min(rows.Count, RowsKept) * ListRow.Height) + TreeChrome;

    public double HeightLeast { get; private set; }

    public double HeightWanted { get; private set; }

    /// <summary>Its rows show in part where its place is short: only the charts come whole, by their rows, in its own room.</summary>
    public bool WantedWhole => false;

    public event EventHandler? HeightWantedChanged;

    /// <summary>Shows the charts over the tree while there are monitors and charts of them, else the tree alone.</summary>
    private void FollowCharts()
    {
        chartsAsked = monitorsText is not null && charts.Content is not null;
        InvalidateMeasure();
        FollowNeeds();
    }

    /// <summary>Each part over the tree read whole, as its place may cut it, the charts shown over the tree only where a row
    /// of them has the room the tree's least leaves, ending at a chart's foot (else a note saying so in their place, the link
    /// still offering them), and the heights its place keeps and asks told.</summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        double above = 0;
        foreach (Control part in Children.Where(part => part != chartsSplit && part != noRoom))
        {
            part.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            above += part.IsVisible ? part.DesiredSize.Height : 0;
        }
        // Measured here at a height that is not its place's, it would not be arranged again for a button come or gone.
        top.InvalidateArrange();
        double room = availableSize.Height - above - 1;
        double chartsRoom = Math.Min(room - TreeKept, Math.Max(ChartsMost, room - RowsHeight));
        double chartsHigh = ChartsHigh(chartsRoom);
        bool fit = chartsHigh > 0;
        if (fit != chartsFit)
        {
            chartsFit = fit;
            ChartsLink[ShownWords.ContentProperty] = fit ? LiveTreeWords.HideCharts : LiveTreeWords.ShowCharts;
        }
        chartsSplit.SecondLeastHigh = TreeKept;
        chartsSplit.SetPresentation(stack: true, onlySecond: !fit);
        charts.MaxHeight = chartsHigh;
        noRoom.IsVisible = chartsAsked && !fit;
        noRoom.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        over = above + noRoom.DesiredSize.Height;
        if (placeholder.IsVisible)
        {
            placeholder.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }
        placeholderHigh = placeholder.IsVisible ? placeholder.DesiredSize.Height : 0;
        Size measured = base.MeasureOverride(availableSize);
        FollowNeeds();
        // Shown, the charts read where their rows end anew: where that moves their height, they are laid again.
        if (fit && Math.Abs(ChartsHigh(chartsRoom) - chartsHigh) > 0.5)
        {
            UiThread.Post(InvalidateMeasure);
        }
        return measured;
    }

    /// <summary>The height the charts take of a room, while they are asked for: to a chart's foot, all of them where the room
    /// holds them; 0 where not even the first has room.</summary>
    private double ChartsHigh(double room) => !chartsAsked ? 0
        : charts.Content is Telemetry.MetricsPane pane ? pane.WholeRowsWithin(room)
        : room >= ListRow.Height ? Math.Min(room, ChartsMost) : 0;

    /// <summary>The height every row of the tree takes, with its own room round them.</summary>
    private double RowsHeight => (rows.Count * ListRow.Height) + TreeChrome;

    /// <summary>The heights its place keeps and asks: its bars and its tree's rows up to a few, or the words in its place;
    /// and its bars, the charts asked for whole and every row, or the words alone. A view laid over the tree (the values a game
    /// changed) asks all its place has.</summary>
    private void FollowNeeds()
    {
        double chartsWhole = charts.Content is Telemetry.MetricsPane pane ? pane.WholeHigh : ChartsMost;
        (double least, double wanted) = aside is not null ? (over + (RowsKept * ListRow.Height) + TreeChrome, double.PositiveInfinity)
            : rows.Count > 0 ? (over + TreeKept, over + (chartsAsked ? chartsWhole + 1 : 0) + RowsHeight)
            : (over + placeholderHigh, over + placeholderHigh);
        if (Math.Abs(least - HeightLeast) > 0.5 || !(wanted == HeightWanted || Math.Abs(wanted - HeightWanted) <= 0.5))
        {
            (HeightLeast, HeightWanted) = (least, wanted);
            HeightWantedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The window under its bars: the tree, and what shows in its place.</summary>
    public Control TreePart => treePane;

    private Control? aside;

    /// <summary>What shows over the tree, whatever the tree shows (the values a game that ended changed and did not keep), or
    /// nothing for null.</summary>
    public void ShowAside(Control? shown)
    {
        if (aside is not null)
        {
            treePane.Children.Remove(aside);
        }
        aside = shown;
        if (shown is not null)
        {
            treePane.Children.Add(shown);
        }
        tree.IsVisible = shown is null;
        placeholder.IsVisible = shown is null && rows.Count == 0 && placeholder.Text is { Length: > 0 };
        FollowNeeds();
    }

    /// <summary>What shows over the tree, while something does.</summary>
    public Control? Aside => aside;

    /// <summary>A control chosen in the tree.</summary>
    public event EventHandler<long>? ElementChosen;

    /// <summary>Select Element pressed (on) or let go (off).</summary>
    public event EventHandler<bool>? PickRequested;

    /// <summary>Refresh pressed: its action asked for.</summary>
    public event EventHandler? RefreshRequested;

    /// <summary>Leave Out Template Parts pressed: its action asked for.</summary>
    public event EventHandler? PartsRequested;

    /// <summary>Leave Out Template Parts, pressed while they are left out: shown where the tree holds some.</summary>
    public ToggleButton Parts { get; }

    /// <summary>The app's tree without the parts templates made, or with them.</summary>
    public void LeaveOutParts(bool leaves)
    {
        Parts.IsChecked = leaves;
        if (leaves != leavesOut)
        {
            leavesOut = leaves;
            long? chosen = (tree.SelectedItem as LiveTreeRow)?.Element.Id;
            KeepParts(shown is not null && chosen is long id ? AppQuery.Path(shown.Roots, id) : null);
            Rebuild(chosen);
        }
    }

    private bool leavesOut;

    /// <summary>The app's windows as the tree lists them: <see cref="shown"/>'s, less the parts left out.</summary>
    private IReadOnlyList<Element> listed = [];

    /// <summary>The parts shown all the same: the element chosen, where it is one, and those between it and the app's own that holds it.</summary>
    private readonly HashSet<long> partsKept = [];

    /// <summary>The parts that end the way in to the element chosen, itself the last, shown from now, and no other: none for one
    /// of the app's own.</summary>
    private void KeepParts(List<Element>? path)
    {
        partsKept.Clear();
        partsKept.UnionWith(Enumerable.Reverse(path ?? []).TakeWhile(element => element.FromTemplate).Select(element => element.Id));
        Prune();
    }

    private void Prune() => listed = shown is null ? [] : leavesOut ? AppQuery.WithoutParts(shown.Roots, partsKept) : shown.Roots;

    /// <summary>Properties pressed: the element chosen asked shown in the Properties window.</summary>
    public event EventHandler? PropertiesRequested;

    /// <summary>The XAML of the element whose row is chosen, followed by Enter on it.</summary>
    public event EventHandler<SourcePlace>? GoToRequested;

    /// <summary>Where an element's XAML is, while its details are read; null where it is nowhere to go to.</summary>
    public Func<long, SourcePlace?>? SourceOf { get; set; }

    /// <summary>Select Element, pressed while it is on.</summary>
    public ToggleButton SelectElement { get; }

    /// <summary>What Select Element picks in a game, as <see cref="PickIn"/> offers it.</summary>
    public static readonly IReadOnlyList<string> PickKinds = ["2D", "3D"];

    /// <summary>What Select Element picks in a game, its 2D nodes or its 3D ones: shown while a game is followed.</summary>
    public ComboBox PickIn { get; }

    /// <summary>Whether Select Element picks a game's 3D nodes, as <see cref="PickIn"/> is chosen.</summary>
    public bool PicksIn3D => PickIn.SelectedIndex == 1;

    private bool showingPickIn;

    /// <summary>What Select Element picks shown chosen, without raising the choice back.</summary>
    public void ShowPickIn(bool in3D)
    {
        showingPickIn = true;
        try
        {
            PickIn.SelectedIndex = in3D ? 1 : 0;
        }
        finally
        {
            showingPickIn = false;
        }
    }

    /// <summary>What Select Element picks chosen in <see cref="PickIn"/>: true for a game's 3D nodes.</summary>
    public event EventHandler<bool>? PickInChosen;

    private static Words PauseLoopTip => LiveTreeWords.PauseLoopTip;

    /// <summary>Pause Game Loop, pressed while the game's loop is held: shown while a game is followed.</summary>
    public ToggleButton PauseLoop { get; }

    /// <summary>Next Frame, enabled while the game's loop is held: shown while a game is followed.</summary>
    public Button NextFrame { get; }

    /// <summary>Pause Game Loop or Next Frame pressed: the action asked for.</summary>
    public event EventHandler<string>? LoopRequested;

    /// <summary>The game's tools shown while a game is followed (<paramref name="game"/>), Pause Game Loop pressed while its
    /// loop is held, Next Frame greyed saying why while it cannot step (<paramref name="noStep"/>, as its action says), and
    /// the choice of what Select Element picks among where the game picks in 2D or 3D (<paramref name="picksIn"/>); hidden
    /// for an app.</summary>
    public void ShowGame(bool game, bool held, Words? noStep, bool picksIn)
    {
        PickIn.IsVisible = game && picksIn;
        PauseLoop.IsVisible = game;
        PauseLoop.IsChecked = held;
        NextFrame.IsVisible = game;
        ToolButtons.Grey(NextFrame, noStep, ActionTips.Said(NextFrame));
    }

    /// <summary>The tree as shown, a row a visible element.</summary>
    public IReadOnlyList<LiveTreeRow> Rows => rows;

    public ListBox Tree => tree;


    /// <summary>What the window says while it has no tree (nothing debugged, the app not up, refused, ended), or atop the
    /// tree (paused); and the status bar's line beside the buttons. With <paramref name="debugs"/> Debug is offered under it.</summary>
    public void ShowStatus(Words? message, Words? line, bool debugs = false)
    {
        placeholder.Offer(debugs ? AppActions.Debug : null, ActionTitles.Debug);
        placeholder.Say(message ?? Words.Verbatim(string.Empty));
        placeholder.IsVisible = message is not null && rows.Count == 0 && aside is null;
        ShownWords.Set(status, TextBlock.TextProperty, line ?? Words.Verbatim(string.Empty));
    }

    /// <summary>A running game's performance monitors, on a line of their own under the buttons; none for null. While a game's
    /// first are still to come (<paramref name="coming"/>) the line holds its room saying so, its charts' link greyed, so the
    /// tree and properties under it stay where a person aims as they come.</summary>
    public void ShowMonitors(Words? text, bool coming = false)
    {
        monitorsText = text;
        ShownWords.Set(monitors, TextBlock.TextProperty, text ?? (coming ? LiveTreeWords.MonitorsComing : null));
        monitors[ShownWords.TipProperty] = text;
        monitorsRow.IsVisible = text is not null || coming;
        ToolButtons.Grey(ChartsLink, text is null ? LiveTreeWords.NoMonitorsYet : null, LiveTreeWords.ChartsTip);
        FollowCharts();
    }

    /// <summary>The game's monitors as last shown, null while none have come.</summary>
    private Words? monitorsText;

    private readonly DockPanel monitorsRow;
    private readonly ContentControl charts;

    /// <summary>The link after the monitors' line that shows or hides their charts.</summary>
    public Button ChartsLink { get; }

    /// <summary>The monitors' charts were asked shown (true) or hidden, by their link.</summary>
    public event EventHandler<bool>? ChartsRequested;

    /// <summary>The monitors' charts under their line (a <see cref="Telemetry.MetricsPane"/>), or none: shown where a row of
    /// them has the room.</summary>
    public void ShowCharts(Control? chart)
    {
        charts.Content = chart;
        FollowCharts();
    }

    /// <summary>The monitors' charts shown, while a row of them has the room.</summary>
    public Telemetry.MetricsPane? Charts => chartsAsked && chartsFit ? charts.Content as Telemetry.MetricsPane : null;

    /// <summary>What the charts' place says while they are asked for and have no room, while it says it.</summary>
    public string? NoRoomSaid => noRoom.IsVisible ? noRoom.Text : null;

    private readonly ComboBox sources;
    private bool choosingSource;

    /// <summary>The sources the window can show, by their names, the one shown chosen; hidden with fewer than two.</summary>
    public void ShowSources(IReadOnlyList<string> names, int shown)
    {
        choosingSource = true;
        try
        {
            if (!names.SequenceEqual(SourceNames))
            {
                sources.ItemsSource = names.ToList();
            }
            sources.SelectedIndex = shown;
            sources.IsVisible = names.Count > 1;
        }
        finally
        {
            choosingSource = false;
        }
    }

    /// <summary>The sources offered, while the chooser shows.</summary>
    public IReadOnlyList<string> SourceNames => sources.ItemsSource is IEnumerable<string> names ? [.. names] : [];

    /// <summary>The chooser, shown while more than one source runs.</summary>
    public ComboBox Sources => sources;

    /// <summary>A source chosen in the chooser, by its place among <see cref="SourceNames"/>.</summary>
    public event EventHandler<int>? SourceChosen;

    /// <summary>The game's monitors as shown, while they are.</summary>
    public string? MonitorsLine => monitorsText?.Shown;

    /// <summary>A note over the tree that what it shows is not live (the app paused), or none.</summary>
    /// <param name="debugs">Whether Debug is offered beside it: the app was started with Run.</param>
    public void ShowBanner(Words? text, bool debugs = false)
    {
        debugLink.IsVisible = debugs;
        banner.Say(text);
    }

    /// <summary>Debug was asked for the app started with Run, from the banner or the words in the tree's place.</summary>
    public event EventHandler? DebugRequested;

    /// <summary>The banner's Debug, while it is offered.</summary>
    public Button? DebugLink => debugLink.IsVisible ? debugLink : null;

    /// <summary>The note over the tree, while it shows one.</summary>
    public string? BannerText => banner.Said;

    /// <summary>What the window says in place of a tree (why it has none), while it says it.</summary>
    public string? PlaceholderText => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>The line beside the buttons: what the app runs, or why the last ask of it failed.</summary>
    public string StatusLine => status.Text ?? string.Empty;

    /// <summary>Shows the app's tree, keeping which rows are open and which is chosen; none to empty it.</summary>
    public void ShowTree(AppTree? tree)
    {
        shown = tree;
        Parts.IsVisible = tree is not null && AppTree.Walk(tree.Roots).Any(walked => walked.Element.FromTemplate);
        Prune();
        sourced = tree is not null && HoldsSourced(tree.Roots);
        // Read anew, the elements may say something else by now.
        asked.Clear();
        Rebuild((this.tree.SelectedItem as LiveTreeRow)?.Element.Id);
        placeholder.IsVisible = rows.Count == 0 && placeholder.Text is { Length: > 0 } && aside is null;
        if (tree is null)
        {
            opened.Clear();
            closed.Clear();
            says.Clear();
            partsKept.Clear();
        }
    }

    /// <summary>Chooses an element in the tree, opening its ancestors, as its caller shows its details; false when the tree
    /// has no such element.</summary>
    public bool Choose(long id)
    {
        if (shown is null || AppQuery.Path(shown.Roots, id) is not { } path)
        {
            return false;
        }
        foreach (Element ancestor in path.Take(path.Count - 1))
        {
            opened.Add(ancestor.Id);
            closed.Remove(ancestor.Id);
        }
        KeepParts(path);
        Rebuild(id);
        if (rows.FirstOrDefault(r => r.Element.Id == id) is { } row)
        {
            tree.ScrollIntoView(row);
        }
        return true;
    }

    private void Rebuild(long? select)
    {
        choosing = true;
        try
        {
            rows.Show([.. RowsOf(listed, 0)]);
            if (select is long id && rows.FirstOrDefault(r => r.Element.Id == id) is { } row)
            {
                tree.SelectedItem = row;
            }
        }
        finally
        {
            choosing = false;
        }
    }

    /// <summary>The rows of a level's elements, at a depth, each followed by the rows under it while it is open.</summary>
    private IEnumerable<LiveTreeRow> RowsOf(IReadOnlyList<Element> level, int depth) =>
        AppTree.Walk(level, depth, IsOpen).Select(walked => new LiveTreeRow(walked.Element, walked.Depth, walked.Open, says.GetValueOrDefault(walked.Element.Id)));

    /// <summary>Whether a row is open: as the person left it, else down to the app's own XAML (a template's parts closed),
    /// else, for an app built without source information, its first levels.</summary>
    private bool IsOpen(Element element, int depth) =>
        opened.Contains(element.Id) || (!closed.Contains(element.Id) && (sourced ? HoldsSourced(element.Children) : depth < 6 && element.Children.Any(c => !c.FromTemplate)));

    /// <summary>Whether any of some elements, or what they hold, is in the app's XAML.</summary>
    private static bool HoldsSourced(IReadOnlyList<Element> level) => AppTree.Walk(level).Any(walked => walked.Element.Sourced);

    /// <summary>Opens a row, or closes it, where it is: the rows round it, and the one chosen, stay as they are.</summary>
    public void Toggle(LiveTreeRow row)
    {
        long id = row.Element.Id;
        if (row.IsExpanded || row.Expands)
        {
            row.IsExpanded = !row.IsExpanded;
            (row.IsExpanded ? closed : opened).Remove(id);
            (row.IsExpanded ? opened : closed).Add(id);
            rows.Follow(row, () => RowsOf(row.Element.Children, row.Depth + 1));
        }
    }

    /// <summary>A row for whichever element the list hands its container: its chevron, type, name, what it says and its classes, faint where
    /// the element is hidden, and where it holds more than the tree read, so.</summary>
    private Control Row()
    {
        RowExpander chevron = RowExpander.Of<LiveTreeRow>(Toggle);
        TextBlock type = new() { VerticalAlignment = VerticalAlignment.Center };
        TextBlock name = Colored(new TextBlock { Margin = new Thickness(Gaps.Small, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }, TokenKeys.Syntax_Field);
        TextBlock said = ListRow.BesideText();
        TextBlock classes = ListRow.BesideText();
        TextBlock deeper = ListRow.BesideText();
        deeper[ShownWords.TextProperty] = LiveTreeWords.MoreInside;
        deeper[ShownWords.TipProperty] = LiveTreeWords.ReadLevelsDeep(Element.DeepestNesting);
        ShrinkingRow.SetKeepsWidth(deeper, true);
        ShrinkingRow line = new() { Height = ListRow.Height, Children = { chevron, type, name, said, classes, deeper } };
        return line.Showing<LiveTreeRow>(row =>
        {
            Element element = row.Element;
            chevron.Expands = row.Expands;
            chevron.IsOpen = row.IsExpanded;
            type.Text = element.Type;
            type.Classes.Set(StyleClasses.Muted, element.FromTemplate);
            line.Margin = IndentOf(row);
            ListRow.Dim(line, !element.Visible);
            name.IsVisible = element.Name is { Length: > 0 };
            name.Text = name.IsVisible ? $"#{element.Name}" : null;
            said.IsVisible = row.Says is not null;
            said.Text = row.Says is { } words ? $"\"{words}\"" : null;
            Want(element.Id);
            classes.IsVisible = element.Classes.Count > 0;
            classes.Text = classes.IsVisible ? string.Join(" ", element.Classes.Select(c => "." + c)) : null;
            deeper.IsVisible = element.Deeper == true;
        });
    }


    private static T Colored<T>(T text, string token) where T : TextBlock
    {
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(token));
        return text;
    }
}
