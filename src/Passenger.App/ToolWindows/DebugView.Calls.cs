using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>A row of the Timeline's calls: a recorded call of its method, or how many came before or after those read
/// (<see cref="Count"/>), which choosing reads.</summary>
public sealed class CallRow(DapCall? call, TimelinePlace place = TimelinePlace.Moment, int count = 0) : Observable, ITreeRow
{
    /// <summary>The call it is, null for the rows round them.</summary>
    public DapCall? Call { get; } = call;

    public TimelinePlace Place { get; } = place;

    /// <summary>How many calls an earlier or later row stands for.</summary>
    public int Count { get; } = count;

    public int Depth => 0;

    public bool Expands => false;

    public bool IsExpanded => false;

    /// <summary>Has its row name its caller's place again, whose code an edit may have moved.</summary>
    internal void PlacesMoved() => Raise(nameof(Call));
}

/// <summary>The Timeline's view of one method: a row per recorded call of it (its moment, where it was called from, each
/// argument in its column, what it returned or threw, how long it ran), read a page at a time; over them the overview of
/// the run and the plot of a numeric column the person picks, each a click or a key from a call.</summary>
public sealed partial class DebugView
{
    private readonly Segments<TimelineShows> timelineViews = new() { Margin = new Thickness(0, 0, Gaps.Normal, 0) };
    private readonly ListBox calls = new() { Classes = { StyleClasses.Tree } };
    private readonly TreeRows<CallRow> callRows = [];
    private readonly DockPanel callsTable = new() { IsVisible = false };
    private readonly TimelineOverview overview = new() { [DockProperty] = Dock.Top, Margin = new Thickness(0, Gaps.Tight, Gaps.Normal, 0) };
    private readonly TimelineTrend trend = new() { [DockProperty] = Dock.Top, Margin = new Thickness(0, 0, Gaps.Normal, 0), IsVisible = false };

    /// <summary>The column beside the calls' list holding the overview over the plot, where the plot has no room over the list.</summary>
    private readonly DockPanel chartsBeside = new() { [DockProperty] = Dock.Right, IsVisible = false };

    /// <summary>The calls' column titles, made again as the method's columns change.</summary>
    private ColumnTitles? callTitles;

    /// <summary>The column widths the rows are laid in, the titles'.</summary>
    private string callColumns = string.Empty;

    /// <summary>The widths last asked of the titles and those they laid, fitting their words, which titles asked the same
    /// widths again start from, so a new read lays its rows once.</summary>
    private (string Asked, string Laid) callColumnsFitted = (string.Empty, string.Empty);

    /// <summary>The read the call rows were made of, and the column plotted as their titles were.</summary>
    private CallsResponse? callsShown;
    private int? plottedShown;

    /// <summary>Each call's row by its moment's number, and by its end's (its return's, the throw that ended it), those read.</summary>
    private readonly Dictionary<int, CallRow> callsByMoment = [];
    private readonly Dictionary<int, CallRow> callsByEnd = [];

    /// <summary>The place among the method's calls (from the oldest, 0) to choose once the read an edge's row asked for lands.</summary>
    private int? callChoiceAfterRead;

    /// <summary>The moment whose calls round it were last asked for, so a moment past those read asks once.</summary>
    private int callsAskedAround;

    /// <summary>How many calls the filter leaves of those read.</summary>
    private int callsFitting;

    /// <summary>Whether the view chooses a call row itself, as the moment shown changes, so no moment is asked for.</summary>
    private bool choosingCall;

    /// <summary>The Timeline's calls list, oldest first.</summary>
    public ListBox CallsList => calls;

    /// <summary>The Timeline's overview of the run.</summary>
    public TimelineOverview Overview => overview;

    /// <summary>The titles over the Timeline's calls, as their columns' widths lay them.</summary>
    public ColumnTitles? CallTitles => callTitles;

    /// <summary>The Timeline's plot of a column of its calls.</summary>
    public TimelineTrend Trend => trend;

    /// <summary>What the Timeline lists: its method's calls or every moment, as its segments choose it.</summary>
    public Segments<TimelineShows> TimelineViews => timelineViews;

    /// <summary>Hears the calls' list, overview and plot, and the model's calls; the segments' words.</summary>
    private void HearCalls()
    {
        timelineViews.Add(TimelineShows.Calls, ToolWindowWords.ThisMethod);
        timelineViews.Add(TimelineShows.Moments, ToolWindowWords.AllMoments);
        timelineViews.Choice = model.TimelineShows;
        timelineViews.Chosen += (_, shows) => model.WantTimelineOf(shows);
        calls.ItemsSource = callRows;
        ReusedRows.Use(calls, CallRowView);
        calls.SelectionChanged += (_, _) =>
        {
            if (!choosingCall && calls.SelectedItem is CallRow row)
            {
                TakeCall(row);
            }
        };
        ListKeys.Act(calls, new ListActs
        {
            Open = () =>
            {
                if (calls.SelectedItem is CallRow row)
                {
                    TakeCall(row);
                }
            },
        });
        ListMenus.Attach(calls, CallsMenu);
        callsTable.Children.Add(chartsBeside);
        callsTable.Children.Add(calls);
        overview.Widened += (_, bins) => model.WantBins(bins);
        overview.Picked += (_, at) => PickPlace(at);
        overview.Stepped += (_, by) => StepCalls(by);
        trend.Picked += (_, number) => ChooseCall(number);
        trend.Stepped += (_, by) => StepCalls(by);
        model.CallsChanged += (_, _) => ShowCalls();
    }

    /// <summary>The calls' header, overview, plot and rows as the model last read them, the moment shown chosen among them, and
    /// why the segment chosen lists nothing where it does, each segment saying its own.</summary>
    private void ShowCalls()
    {
        timelineViews.Choice = model.TimelineShows;
        bool listsCalls = model.TimelineShows == TimelineShows.Calls;
        callsTable.IsVisible = listsCalls;
        moments.IsVisible = !listsCalls;
        SearchBox.Rename(momentsFilter, listsCalls ? ToolWindowWords.FilterCalls : ToolWindowWords.FilterMoments);
        ShownWords.Set(calls, AutomationProperties.NameProperty, model.Subject is { } subject ? ToolWindowWords.CallsOf(subject.Said) : ToolWindowWords.TimelineTab);
        // Rows made again only for a new read or plot, so a moment shown moves the overview's mark and nothing else.
        if (!ReferenceEquals(callsShown, model.CallsRead) || plottedShown != model.Plotted)
        {
            callsShown = model.CallsRead;
            plottedShown = model.Plotted;
            TitleCalls(callsShown);
            FilterCalls();
        }
        ShowOverview();
        ShowTimelineSaid();
        ShowWhyNoMoments();
    }

    /// <summary>The overview and the plot as last read, the moment shown marked on both.</summary>
    private void ShowOverview()
    {
        (bool overviewFits, bool trendFits) = ChartsFit();
        overview.IsVisible = model.BinsRead is { Moments: > 0 } && overviewFits;
        overview.Show(model.BinsRead, ShownAt());
        if (model.BinsRead is { } bins)
        {
            int counted = bins.Calls.Sum();
            overview.NameLanes(model.TimelineShows == TimelineShows.Calls && model.CallsRead?.Method is { } method
                ? ToolWindowWords.CallsSaid(counted, method.Said) : ToolWindowWords.LaneCalls(counted),
                ToolWindowWords.LanePassed(bins.Passed.Sum()), ToolWindowWords.LaneErrors(bins.Errors.Sum()));
            ShownWords.Set(overview, AutomationProperties.NameProperty, ToolWindowWords.OverviewSaid(counted, bins.Passed.Sum(), bins.Errors.Sum()));
        }
        bool plots = model.TimelineShows == TimelineShows.Calls && model.Plotted is not null && model.CallsRead?.Method is not null;
        trend.IsVisible = plots && trendFits;
        if (!plots)
        {
            return;
        }
        DapCall? chosen = model.MomentShown is { } shown ? ShownCall(shown)?.Call : null;
        (int, double)? point = chosen is not null && PlottedValue(chosen) is double value ? (chosen.Position, value) : null;
        trend.Show(model.TrendRead, point);
        ShownWords.Set(trend, AutomationProperties.NameProperty, model.TrendRead is { Bins.Count: > 0 } read
            ? ToolWindowWords.TrendOf(PlottedName())
            : ToolWindowWords.NothingPlotted(PlottedName()));
    }

    /// <summary>The row of a moment shown: its call's, or the call it ended; null for any other.</summary>
    private CallRow? ShownCall(DapMoment shown) => callsByMoment.GetValueOrDefault(shown.Index) ?? callsByEnd.GetValueOrDefault(shown.Index);

    /// <summary>Where the moment shown stands among the run's moments: a call's place, or its place among the moments read,
    /// else as the overview last read it; null for the live stop.</summary>
    private int? ShownAt()
    {
        if (model.MomentShown is not { } shown)
        {
            return null;
        }
        if (callsByMoment.GetValueOrDefault(shown.Index)?.Call is { } call)
        {
            return call.Position;
        }
        if (model.TimelineRead is { } read && Sorted.FirstAtOrAfter(read.Moments, static moment => moment.Index, shown.Index) is int offset
            && offset < read.Moments.Count && read.Moments[offset].Index == shown.Index)
        {
            return read.First + offset;
        }
        return model.BinsRead?.MarkedAt;
    }

    /// <summary>How many rows the list keeps under its titles before the charts take room.</summary>
    public const int RowsKept = 5;

    /// <summary>The charts a pane of a docked window's few rows has room for once its list keeps <see cref="RowsKept"/> rows
    /// under its titles: the overview where it fits, and the plot asked for over the list where it fits too, else the two
    /// beside the list, the overview over the plot as tall as the list, taking a third of its width, so wherever the plot
    /// stands it shares the overview's axis; a pane too short for the overview whole shows none of it.</summary>
    private (bool Overview, bool Trend) ChartsFit()
    {
        double below = timelinePane.Bounds.Height - timelineBar.Bounds.Height;
        double room = below - ListRow.Height * (RowsKept + 1);
        double strip = overview.Height + overview.Margin.Top + overview.Margin.Bottom;
        bool plots = model.TimelineShows == TimelineShows.Calls && model.Plotted is not null;
        bool beside = plots && room < strip + TimelineTrend.Tall;
        PlaceCharts(beside);
        return ((beside ? below : room) >= strip, plots);
    }

    /// <summary>The overview and the plot across the pane over the list, or in the column beside it, as tall as the list.</summary>
    private void PlaceCharts(bool beside)
    {
        chartsBeside.Width = Math.Max(TimelineTrend.BesideWidth, timelinePane.Bounds.Width / 3);
        if (beside == chartsBeside.IsVisible)
        {
            return;
        }
        timelinePane.Children.Remove(overview);
        timelinePane.Children.Remove(trend);
        chartsBeside.Children.Clear();
        trend.Height = beside ? double.NaN : TimelineTrend.Tall;
        if (beside)
        {
            // The plot last, taking the height the overview leaves.
            chartsBeside.Children.AddRange([overview, trend]);
        }
        else
        {
            int under = timelinePane.Children.IndexOf(timelineBar) + 1;
            timelinePane.Children.InsertRange(under, [overview, trend]);
        }
        chartsBeside.IsVisible = beside;
    }

    /// <summary>A call's value in the plotted column, where it reads as a number.</summary>
    private double? PlottedValue(DapCall call) => model.Plotted is int column
        ? RecordedCalls.NumberOf(column < 0 ? call.Result : column < call.Values.Count ? call.Values[column] : null)
        : null;

    /// <summary>The plotted column's name: an argument's, or the result's.</summary>
    private Words PlottedName() => model.Plotted is int column && model.CallsRead is { } read && column >= 0 && column < read.Columns.Count
        ? Words.Verbatim(read.Columns[column].Name) : ToolWindowWords.ResultColumn;

    /// <summary>The calls' titles for a read's columns: the moment, where it was called from, each argument, the result and
    /// how long it ran; a numeric column's title plots it, the plotted one's saying so.</summary>
    private void TitleCalls(CallsResponse? read)
    {
        IReadOnlyList<DapCallColumn> arguments = read?.Columns ?? [];
        string columns = $"64,*,{string.Concat(arguments.Select(_ => "*,"))}*,88";
        List<Words> named = [ToolWindowWords.MomentColumn, ToolWindowWords.CalledFromColumn, .. arguments.Select((column, at) => Plotted(Words.Verbatim(column.Name), at)),
            Plotted(ToolWindowWords.ResultColumn, -1), ToolWindowWords.TookColumn];
        if (callTitles is not null)
        {
            callsTable.Children.Remove(callTitles);
        }
        bool Numeric(int at) => at >= 2 && at < 2 + arguments.Count ? arguments[at - 2].Numeric : at == 2 + arguments.Count && read?.ReturnsNumbers == true;
        int ColumnAt(int at) => at == 2 + arguments.Count ? -1 : at - 2;
        // The moment's number and how long a call took stand as every table's numbers do.
        callTitles = ColumnTitles.Of(columns, named, ColumnTitles.OverList, numbersAt: at => at == 0 || at == named.Count - 1)
            .Pressing(at => model.WantPlot(model.Plotted == ColumnAt(at) ? null : ColumnAt(at)), Numeric)
            .Tips(at => Numeric(at) ? model.Plotted == ColumnAt(at) ? ToolWindowWords.StopPlotting : ToolWindowWords.PlotColumn(named[at]) : null)
            .Fitting(laid =>
            {
                // Words grown in another language widen their columns: the rows follow.
                callColumnsFitted = (columns, laid);
                if (laid != callColumns && callTitles?.Columns == laid)
                {
                    callColumns = laid;
                    FilterCalls();
                }
            });
        callsTable.Children.Insert(callsTable.Children.IndexOf(calls), callTitles);
        callColumns = callColumnsFitted.Asked == columns ? callColumnsFitted.Laid : columns;

        Words Plotted(Words title, int column) => model.Plotted == column ? ToolWindowWords.PlottedTitle(title) : title;
    }

    /// <summary>The calls read as the filter leaves them (all of them read for the filter first), the moment shown chosen.</summary>
    private void FilterCalls()
    {
        string[] words = MomentsFilter.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        CallsResponse? read = model.CallsRead;
        if (model.TimelineShows == TimelineShows.Calls && words.Length > 0 && read is not null && (read.First > 0 || read.Calls.Count < read.Total))
        {
            // The filter weighs every call the run keeps.
            model.Want(new CallsArguments(new CallsOf()));
        }
        callsByMoment.Clear();
        callsByEnd.Clear();
        List<CallRow> rows = [];
        if (read is { Calls.Count: > 0 })
        {
            if (read.First > 0 && words.Length == 0)
            {
                rows.Add(new CallRow(null, TimelinePlace.Earlier, read.First));
            }
            foreach (DapCall call in read.Calls)
            {
                CallRow row = new(call);
                callsByMoment[call.Moment.Index] = row;
                if (call.EndMoment is int end)
                {
                    callsByEnd[end] = row;
                }
                if (words.All(word => CallFits(call, word)))
                {
                    rows.Add(row);
                }
            }
            if (read.Total - read.First - read.Calls.Count is int later and > 0 && words.Length == 0)
            {
                rows.Add(new CallRow(null, TimelinePlace.Later, later));
            }
        }
        callsFitting = rows.Count(row => row.Call is not null);
        choosingCall = true;
        try
        {
            callRows.Show(rows);
        }
        finally
        {
            choosingCall = false;
        }
        ShowWhyNoMoments();
        if (callChoiceAfterRead is int place && read is not null && place >= read.First && place < read.First + read.Calls.Count)
        {
            // An edge's row asked for what lies past it: the call beside it, as Up or Down would have gone.
            callChoiceAfterRead = null;
            TakeCall(callsByMoment[read.Calls[place - read.First].Moment.Index]);
        }
        ChooseShownCall();
    }

    /// <summary>Whether a call's place, values or end hold a word of the filter's.</summary>
    private bool CallFits(DapCall call, string word) =>
        (call.Caller is { } caller ? CallerPlace(caller) : string.Empty).Contains(word, StringComparison.OrdinalIgnoreCase)
        || call.Values.Any(value => value?.Contains(word, StringComparison.OrdinalIgnoreCase) == true)
        || (call.Result ?? string.Empty).Contains(word, StringComparison.OrdinalIgnoreCase)
        || call.Threw?.Format.Contains(word, StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>The moment shown chosen among the call rows, a call's end as its call (none where it is neither of the
    /// method's), those round it asked for where it is a call past those read.</summary>
    private void ChooseShownCall()
    {
        CallRow? row = model.MomentShown is { } shown ? ShownCall(shown) : null;
        if (row is null && model.MomentShown is { Kind: DapMomentKinds.Call } past && model.CallsRead is { } read && read.Calls.Count < read.Total
            && callsAskedAround != past.Index && MomentsFilter.Length == 0)
        {
            callsAskedAround = past.Index;
            model.Want(new CallsArguments(new CallsOf(), Count: DebugModel.CallsReadAtOnce, Around: past.Index));
        }
        if (row is not null)
        {
            callsAskedAround = 0;
        }
        if (row is not null && !callRows.Contains(row))
        {
            row = null;
        }
        if (calls.SelectedItem == row)
        {
            return;
        }
        choosingCall = true;
        try
        {
            calls.SelectedItem = row;
        }
        finally
        {
            choosingCall = false;
        }
        if (row is not null)
        {
            calls.ScrollIntoView(row);
        }
    }

    /// <summary>A call row chosen by the person: its moment shown, an edge's the calls past it read.</summary>
    private void TakeCall(CallRow row)
    {
        CallsResponse? read = callsShown;
        switch (row.Place)
        {
            case TimelinePlace.Moment when model.MomentShown?.Index != row.Call!.Moment.Index:
                model.Choose(row.Call.Moment);
                break;
            case TimelinePlace.Earlier when read is not null:
                callChoiceAfterRead = read.First - 1;
                int from = Math.Max(0, read.First - DebugModel.CallsReadAtOnce);
                model.Want(new CallsArguments(new CallsOf(), Count: read.First + read.Calls.Count - from, From: from));
                break;
            case TimelinePlace.Later when read is not null:
                callChoiceAfterRead = read.First + read.Calls.Count;
                model.Want(new CallsArguments(new CallsOf(), Count: read.Calls.Count + DebugModel.CallsReadAtOnce, From: read.First));
                break;
        }
    }

    /// <summary>A call chosen by its moment's number (a plot's point): shown where it is read, else read round it and chosen.</summary>
    private void ChooseCall(int number)
    {
        if (callsByMoment.GetValueOrDefault(number) is { Call: { } call })
        {
            model.Choose(call.Moment);
            return;
        }
        callsAskedAround = number;
        model.Want(new CallsArguments(new CallsOf(), Count: DebugModel.CallsReadAtOnce, Around: number));
    }

    /// <summary>A place on the overview picked: in the method's view its call in the stretch there, else the nearest one
    /// counted; listing every moment, the moment there (the live stop past the newest).</summary>
    private void PickPlace(int at)
    {
        if (model.BinsRead is not { } bins)
        {
            return;
        }
        if (at >= bins.Moments)
        {
            model.BackToLive();
            return;
        }
        if (model.TimelineShows == TimelineShows.Moments)
        {
            ChooseMomentAt(at);
            return;
        }
        int bin = (int)((long)at * bins.Calls.Count / Math.Max(1, bins.Moments));
        int nearest = -1;
        for (int i = 0; i < bins.Calls.Count; i++)
        {
            if (bins.FirstCalls[i] > 0 && (nearest < 0 || Math.Abs(i - bin) < Math.Abs(nearest - bin)))
            {
                nearest = i;
            }
        }
        if (nearest >= 0)
        {
            ChooseCall(bins.FirstCalls[nearest]);
        }
    }

    /// <summary>The moment at a place among the run's moments shown, read round it where it is not.</summary>
    private void ChooseMomentAt(int at)
    {
        if (model.TimelineRead is { } read && at >= read.First && at < read.First + read.Moments.Count)
        {
            model.Choose(read.Moments[at - read.First]);
            return;
        }
        choiceAfterRead = at;
        int from = Math.Max(0, at - DebugModel.MomentsRead / 2);
        model.Want(new TimelineArguments(Count: DebugModel.MomentsRead, From: from));
    }

    /// <summary>A step along the method's calls from the one chosen by the overview's or the plot's keys (the newest from
    /// none), or along the moments while every moment is listed.</summary>
    private void StepCalls(int by)
    {
        ListBox list = model.TimelineShows == TimelineShows.Calls ? calls : moments;
        int count = list.ItemCount;
        if (count == 0)
        {
            return;
        }
        int at = list.SelectedIndex < 0 ? count : list.SelectedIndex;
        int to = by switch
        {
            int.MinValue => 0,
            int.MaxValue => count - 1,
            _ => Math.Clamp(at + by, 0, count - 1),
        };
        // The keys stay where they are: the row chosen shows its moment as a click on it would.
        list.SelectedIndex = to;
        list.ScrollIntoView(to);
    }

    /// <summary>A call row's menu: Show Frames and Values, and each numeric column plotted along the run, or no longer.</summary>
    private IReadOnlyList<Control> CallsMenu()
    {
        if (calls.SelectedItem is not CallRow { Call: { } chosen } || model.CallsRead is not { } read)
        {
            return [];
        }
        List<Control> items = [ListMenus.Open(ShowAsStop, () => model.Choose(chosen.Moment))];
        for (int i = 0; i < read.Columns.Count; i++)
        {
            int column = i;
            if (read.Columns[i].Numeric && model.Plotted != column)
            {
                items.Add(ListMenus.Item(ToolWindowWords.PlotColumn(Words.Verbatim(read.Columns[i].Name)), () => model.WantPlot(column)));
            }
        }
        if (read.ReturnsNumbers && model.Plotted != -1)
        {
            items.Add(ListMenus.Item(ToolWindowWords.PlotColumn(ToolWindowWords.ResultColumn), () => model.WantPlot(-1)));
        }
        if (model.Plotted is not null)
        {
            items.Add(ListMenus.Item(ToolWindowWords.StopPlotting, () => model.WantPlot(null)));
        }
        return items;
    }

    /// <summary>A call's row in the titles' columns: its moment, where it was called from, its arguments, what it returned (or
    /// threw, in the error's colour, or that it runs still, in words), how long it ran, the moment and the time as every
    /// table's numbers stand; the rows round them say how many calls they stand for. Its cells are laid again only as the
    /// method's columns change.</summary>
    private Control CallRowView()
    {
        Grid row = new() { Height = ListRow.Height };
        TextBlock moment = ColumnTitles.Number();
        moment.Margin = new Thickness(0, 0, Gaps.Normal, 0);
        TextBlock took = ColumnTitles.Number();
        // Before the time of a call the debugger held as it ran, which leaves that hold out; the row's tip says how long.
        RowIcon held = RowIcon.Glyph(IconKeys.Pause);
        held.ForegroundKey = TokenKeys.TextMuted;
        held.VerticalAlignment = VerticalAlignment.Center;
        held.Margin = new Thickness(0, 0, Gaps.Small, 0);
        DockPanel.SetDock(held, Dock.Left);
        DockPanel time = new() { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, Gaps.Normal, 0), Children = { held, took } };
        row.Children.Add(moment);
        row.Children.Add(time);
        // The cells between the moment and the time: where it was called from, each argument, the result.
        List<TextBlock> cells = [];
        string laid = string.Empty;
        string? resultColour = null;
        return row.Showing<CallRow>(shown =>
        {
            if (laid != callColumns)
            {
                laid = callColumns;
                row.ColumnDefinitions = new ColumnDefinitions(laid);
                int between = row.ColumnDefinitions.Count - 2;
                while (cells.Count < between)
                {
                    TextBlock cell = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(Gaps.Normal, 0) };
                    cells.Add(cell);
                    row.Children.Add(cell);
                }
                for (int i = 0; i < cells.Count; i++)
                {
                    Grid.SetColumn(cells[i], Math.Min(i + 1, between));
                    cells[i].IsVisible = i < between;
                }
                Grid.SetColumn(time, row.ColumnDefinitions.Count - 1);
            }
            // The result's cell, the last between.
            int result = row.ColumnDefinitions.Count - 3;
            if (shown.Call is not { } call)
            {
                // The rows round those read say how many calls they stand for, across the row after the moment's column.
                ShownWords.Set(moment, TextBlock.TextProperty, null);
                ShownWords.Set(took, TextBlock.TextProperty, null);
                for (int i = 0; i <= result; i++)
                {
                    ShownWords.Set(cells[i], TextBlock.TextProperty, i == 0 ? shown.Place == TimelinePlace.Earlier ? ToolWindowWords.EarlierCalls(shown.Count) : ToolWindowWords.LaterCalls(shown.Count) : null);
                    cells[i].Classes.Set(StyleClasses.Muted, true);
                    cells[i].Classes.Set(StyleClasses.Code, false);
                }
                cells[result].Resource(TextBlock.ForegroundProperty, ref resultColour, null);
                Grid.SetColumnSpan(cells[0], row.ColumnDefinitions.Count - 1);
                ShownWords.Set(row, AutomationProperties.NameProperty, null);
                ShownWords.Set(row, ToolTip.TipProperty, null);
                held.IsVisible = false;
                return;
            }
            Grid.SetColumnSpan(cells[0], 1);
            string caller = call.Caller is { } from ? CallerPlace(from) : string.Empty;
            Words ended = Result(call);
            Words tookFor = call.Milliseconds is double ms ? Core.Durations.Words(TimeSpan.FromMilliseconds(ms)) : Words.Verbatim(string.Empty);
            Words? heldFor = call.Milliseconds is not null && call.Held > 0 ? Core.Durations.Words(TimeSpan.FromMilliseconds(call.Held)) : null;
            held.IsVisible = heldFor is not null;
            ShownWords.Set(row, ToolTip.TipProperty, heldFor is { } holding ? ToolWindowWords.CallHeldTip(tookFor, holding) : null);
            ShownWords.Set(moment, TextBlock.TextProperty, Words.Verbatim(string.Create(CultureInfo.InvariantCulture, $"#{call.Moment.Index}")));
            ShownWords.Set(cells[0], TextBlock.TextProperty, Words.Verbatim(caller));
            for (int i = 1; i < result; i++)
            {
                ShownWords.Set(cells[i], TextBlock.TextProperty, Words.Verbatim(i - 1 < call.Values.Count ? ValueIn(call, call.Values[i - 1]) : string.Empty));
            }
            ShownWords.Set(cells[result], TextBlock.TextProperty, ended);
            ShownWords.Set(took, TextBlock.TextProperty, tookFor);
            for (int i = 0; i <= result; i++)
            {
                cells[i].Classes.Set(StyleClasses.Muted, i == 0);
                // Values are code; a call that threw or runs still says so in words.
                cells[i].Classes.Set(StyleClasses.Code, i > 0 && (i < result || call.Ended == DapCallEnds.Returned));
            }
            cells[result].Resource(TextBlock.ForegroundProperty, ref resultColour, call.Ended == DapCallEnds.Threw ? TokenKeys.Error : null);
            ShownWords.Set(row, AutomationProperties.NameProperty, ToolWindowWords.CallSaid(call.Moment.Index, Words.Verbatim(caller),
                Words.Verbatim(string.Join(", ", call.Values.Select((value, i) => Debugging.InlineValues.Whole(i < (callsShown?.Columns.Count ?? 0) ? callsShown!.Columns[i].Name : string.Empty, ValueIn(call, value))))), ended,
                heldFor is { } heldWords ? ToolWindowWords.TookHeld(tookFor, heldWords) : tookFor));
        });
    }

    /// <summary>Where a call was made from, as the frames name a place: its file and its line in the editor now.</summary>
    private string CallerPlace(DapStackFrame caller) => model.PlaceOrName(caller).Shown;

    /// <summary>A call's value as its method's language writes it; empty for one not read.</summary>
    private static string ValueIn(DapCall call, string? value) =>
        value is null ? string.Empty : VisualBasicNames.IsFile(call.Moment.Place.Source?.Path) ? VisualBasicNames.Value(value, null) : value;

    /// <summary>What a call came to, as its row's result says it.</summary>
    private static Words Result(DapCall call) => call.Ended switch
    {
        DapCallEnds.Returned => Words.Verbatim(ValueIn(call, call.Result)),
        DapCallEnds.Threw => call.Threw is { } threw ? threw.Said : ToolWindowWords.CallThrew,
        DapCallEnds.Running => ToolWindowWords.CallRunning,
        _ => Words.Verbatim(string.Empty),
    };
}
