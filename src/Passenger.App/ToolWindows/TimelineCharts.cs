using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Automation.Peers;
using Avalonia.Media;
using Passenger.App.Charts;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>The axis the Timeline's overview and plot share, a run's kept moments on the time axis's places across
/// (<see cref="TimeAxis"/>): oldest at the left, each moment's place the middle of its share of the width, and the live stop
/// past the newest in a slot of its own at the right edge, which a click reaches however many moments there are; the
/// lanes' marks beside it.</summary>
public static class TimelineAxis
{
    /// <summary>How wide the column before each chart is (its lanes' swatches, its values' range), so the two charts' moments line up.</summary>
    public const double LabelsWidth = 56;

    /// <summary>How wide the live stop's slot is, at the chart's right edge.</summary>
    public const double LiveSlot = 8;

    /// <summary>A chart's columns: the margin before it, then the chart across the rest.</summary>
    public static ColumnDefinitions Columns() => [new ColumnDefinition(LabelsWidth, GridUnitType.Pixel), new ColumnDefinition(1, GridUnitType.Star)];

    /// <summary>Where a place among <paramref name="moments"/> stands across <paramref name="width"/>, the live stop's at
    /// <paramref name="moments"/> the middle of its slot.</summary>
    public static double X(int at, int moments, double width) =>
        at >= moments ? width - LiveSlot / 2 : TimeAxis.Across(at + 0.5, 0, Math.Max(1, moments), Spread(width));

    /// <summary>The place among <paramref name="moments"/> at a point across <paramref name="width"/>, the live stop's
    /// (<paramref name="moments"/>) in its slot.</summary>
    public static int At(double x, int moments, double width) =>
        x >= Spread(width) ? moments : Math.Clamp((int)TimeAxis.Back(x, 0, moments, Spread(width)), 0, Math.Max(0, moments - 1));

    /// <summary>Where a stretch of <paramref name="bins"/> begins and ends across <paramref name="width"/>.</summary>
    public static (double Left, double Right) Stretch(int bin, int bins, int moments, double width)
    {
        int first = (int)Math.Ceiling((double)bin * moments / bins);
        int last = Math.Max(first, (int)Math.Ceiling((double)(bin + 1) * moments / bins) - 1);
        return (TimeAxis.Across(first, 0, Math.Max(1, moments), Spread(width)), TimeAxis.Across(last + 1, 0, Math.Max(1, moments), Spread(width)));
    }

    /// <summary>How wide the moments' part of a chart is, the live stop's slot past it.</summary>
    private static double Spread(double width) => Math.Max(1, width - LiveSlot);
}

/// <summary>A chart on the Timeline's axis, the overview or the plot: the column of its labels, then the chart drawn across
/// the rest (<see cref="Axis"/>). It takes the keys as every timeline reads them (<see cref="TimeAxis.KeyOf"/>), Left,
/// Right, Home and End stepping along the calls from the one chosen, and a press on it gives it them.</summary>
public abstract class TimelineChart : Grid
{
    protected TimelineChart()
    {
        ColumnDefinitions = TimelineAxis.Columns();
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    /// <summary>A step along the calls by the keys: -1 or 1, or to the first (<see cref="int.MinValue"/>) or the last
    /// (<see cref="int.MaxValue"/>).</summary>
    public event EventHandler<int>? Stepped;

    /// <summary>The chart drawn on the axis, past the labels' column.</summary>
    public abstract Control Axis { get; }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (TimeAxis.KeyOf(e) is { Extends: false } key)
        {
            Stepped?.Invoke(this, key.Step switch
            {
                TimeStep.Back => -1,
                TimeStep.On => 1,
                TimeStep.First => int.MinValue,
                _ => int.MaxValue,
            });
            e.Handled = true;
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(NavigationMethod.Pointer);
    }
}

/// <summary>The Timeline's overview of a run, its lanes a timeline's (<see cref="TimeLanes"/>): its method's calls (every
/// call's while every moment is listed) as bars as tall as the stretch is dense, the breakpoints passed, the exceptions
/// thrown or caught in the error's colour, each after its mark as the Timeline's rows mark them, each named in its swatch's
/// tip and in the tip at the pointer; the live stop's line at the right and the chosen moment's. Drawn again only as what
/// it shows changes; a click picks the place it is at, and Left, Right, Home and End step along the method's calls from
/// the one chosen.</summary>
public sealed class TimelineOverview : TimelineChart
{
    /// <summary>How tall a lane is: the three with the gaps between them about a list row's height.</summary>
    private const double LaneHeight = 6;
    private const double LaneGap = Gaps.Hair;

    /// <summary>The breakpoints passed lane's colour and the exceptions', each its moments' rows' mark's.</summary>
    internal static readonly string PassedColour = DebugView.KindMark(DapMomentKinds.Passed).Colour;

    /// <inheritdoc cref="PassedColour"/>
    internal static readonly string ErrorsColour = DebugView.KindMark(DapMomentKinds.Thrown).Colour;

    private readonly Chart chart;

    /// <summary>The lanes' swatches, calls, breakpoints passed and exceptions, each named by its tip.</summary>
    private readonly List<Border> swatches = [];

    /// <summary>The lanes, calls, breakpoints passed and exceptions, top to bottom, named once <see cref="NameLanes"/> names them.</summary>
    private readonly TimeLanes lanes = new();
    private bool named;

    public TimelineOverview()
    {
        StackPanel marks = new() { Spacing = LaneGap, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top };
        foreach (string colour in new[] { TokenKeys.Accent, PassedColour, ErrorsColour })
        {
            // Each lane's swatch, in its colour, names it in its tip.
            Border swatch = new() { Width = 2 * LaneHeight, Height = LaneHeight, Margin = new Thickness(0, 0, Gaps.Small, 0) };
            swatch.Bind(Border.BackgroundProperty, swatch.GetResourceObservable(colour));
            swatches.Add(swatch);
            marks.Children.Add(swatch);
            lanes.Add(Words.Verbatim(string.Empty), LaneHeight, LaneGap);
        }
        Height = lanes.Bottom;
        chart = new Chart(this) { [ColumnProperty] = 1 };
        Children.Add(marks);
        Children.Add(chart);
    }

    /// <summary>A place among the run's moments picked by a click.</summary>
    public event EventHandler<int>? Picked;

    public override Control Axis => chart;

    /// <summary>Its lanes, calls, breakpoints passed and exceptions, top to bottom.</summary>
    public TimeLanes Lanes => lanes;

    /// <summary>The overview's width changed: how many stretches it has room for, one each two pixels.</summary>
    public event EventHandler<int>? Widened;

    /// <summary>What each lane is, said in its swatch's tip and to a screen reader: its calls (whose, where it is one method's),
    /// breakpoints passed and exceptions thrown or caught, each with how many the run holds.</summary>
    public void NameLanes(Words calls, Words passed, Words errors)
    {
        Words[] names = [calls, passed, errors];
        for (int i = 0; i < swatches.Count; i++)
        {
            ShownWords.Set(swatches[i], ToolTip.TipProperty, names[i]);
            ShownWords.Set(swatches[i], Avalonia.Automation.AutomationProperties.NameProperty, names[i]);
            lanes.Rename(i, names[i]);
        }
        named = true;
        chart.TipAgain();
    }

    /// <summary>What it draws: the run counted by stretch, and where the chosen moment stands (null for the live stop).</summary>
    public void Show(TimelineBinsResponse? read, int? chosenAt)
    {
        if (!ReferenceEquals(read, chart.Read) || chosenAt != chart.ChosenAt)
        {
            chart.Read = read;
            chart.ChosenAt = chosenAt;
            chart.InvalidateVisual();
        }
    }

    /// <summary>How many stretches its width holds.</summary>
    public int BinsWide => Math.Clamp((int)(chart.Bounds.Width / 2), 1, 1000);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (chart.Read is { } read && e.GetCurrentPoint(chart).Properties.IsLeftButtonPressed && e.GetPosition(chart) is { X: >= 0 } point)
        {
            Picked?.Invoke(this, TimelineAxis.At(point.X, read.Moments, chart.Bounds.Width));
            e.Handled = true;
        }
    }

    /// <summary>The lanes and the marks, drawn on the theme's tokens; its tip names the lane at the pointer.</summary>
    private sealed class Chart : Control
    {
        private readonly TimelineOverview owner;

        /// <summary>The lane the tip names, -1 for none, and where the pointer rests while it does.</summary>
        private int tipped = -1;
        private Point? pointer;

        public Chart(TimelineOverview owner)
        {
            this.owner = owner;
            Tokens.Follow(this, InvalidateVisual);
        }

        public TimelineBinsResponse? Read { get; set; }

        public int? ChosenAt { get; set; }

        private double widthTold;

        /// <summary>The lanes were named anew: the tip names the one under a resting pointer in its new words.</summary>
        public void TipAgain()
        {
            if (pointer is Point at)
            {
                Tip(at, again: true);
            }
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            pointer = e.GetPosition(this);
            Tip(pointer.Value, again: false);
        }

        protected override void OnPointerExited(PointerEventArgs e)
        {
            base.OnPointerExited(e);
            pointer = null;
            tipped = -1;
            ShownWords.Set(this, ToolTip.TipProperty, null);
        }

        private void Tip(Point at, bool again)
        {
            int lane = owner.named && Read is { Moments: > 0 } ? owner.lanes.At(at.Y) : -1;
            if (lane != tipped || again)
            {
                tipped = lane;
                ShownWords.Set(this, ToolTip.TipProperty, lane < 0 ? null : owner.lanes.NameOf(lane));
            }
        }

        protected override void OnSizeChanged(SizeChangedEventArgs e)
        {
            base.OnSizeChanged(e);
            if (Math.Abs(e.NewSize.Width - widthTold) >= 8)
            {
                widthTold = e.NewSize.Width;
                owner.Widened?.Invoke(owner, owner.BinsWide);
            }
        }

        public override void Render(DrawingContext context)
        {
            double width = Bounds.Width;
            // A ground to take clicks between the marks.
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            if (Read is not { Moments: > 0 } read || width <= 0)
            {
                return;
            }
            int bins = read.Calls.Count;
            int most = 1;
            for (int bin = 0; bin < bins; bin++)
            {
                most = Math.Max(most, read.Calls[bin]);
            }
            IBrush calls = Tokens.Brush(this, TokenKeys.Accent);
            IBrush passed = Tokens.Brush(this, PassedColour);
            IBrush errors = Tokens.Brush(this, ErrorsColour);
            for (int bin = 0; bin < bins; bin++)
            {
                if (read.Calls[bin] == 0 && read.Passed[bin] == 0 && read.Errors[bin] == 0)
                {
                    continue;
                }
                (double left, double right) = TimelineAxis.Stretch(bin, bins, read.Moments, width);
                double wide = Math.Max(2, right - left);
                if (read.Calls[bin] > 0)
                {
                    // At least a third of the lane, so a lone call stands out among dense stretches.
                    double tall = owner.lanes.HeightOf(0) * Math.Max(1 / 3d, (double)read.Calls[bin] / most);
                    context.FillRectangle(calls, new Rect(left, owner.lanes.TopOf(0) + owner.lanes.HeightOf(0) - tall, wide, tall));
                }
                if (read.Passed[bin] > 0)
                {
                    context.FillRectangle(passed, new Rect(left, owner.lanes.TopOf(1), wide, owner.lanes.HeightOf(1)));
                }
                if (read.Errors[bin] > 0)
                {
                    context.FillRectangle(errors, new Rect(left, owner.lanes.TopOf(2), wide, owner.lanes.HeightOf(2)));
                }
            }
            double live = TimelineAxis.X(read.Moments, read.Moments, width);
            context.FillRectangle(Tokens.Brush(this, TokenKeys.Icon), new Rect(live - 1, 0, 2, Bounds.Height));
            if (ChosenAt is int chosen)
            {
                double x = TimelineAxis.X(chosen, read.Moments, width);
                context.FillRectangle(Tokens.Brush(this, TokenKeys.ChosenMark), new Rect(x - 1, 0, 2, Bounds.Height));
            }
        }
    }
}

/// <summary>The Timeline's plot of one numeric column of its method's calls along the run, on the overview's axis: each
/// stretch's values as a point, or a bar from its lowest to its highest where it holds several, the chosen call's ringed;
/// the column's range beside it on its scale's axis, the stretch under the pointer named in its tip, and its latest, least
/// and most values read to a screen reader. Drawn again only as what it shows changes; a click picks the call nearest it,
/// and Left, Right, Home and End step along the calls.</summary>
public sealed class TimelineTrend : TimelineChart
{
    /// <summary>How tall it is over the calls' list.</summary>
    public const double Tall = 40;

    /// <summary>How wide it is at least beside the calls' list.</summary>
    public const double BesideWidth = 200;
    private const double Dot = 3;

    private readonly Chart chart;

    public TimelineTrend()
    {
        Height = Tall;
        chart = new Chart { [ColumnProperty] = 1, Margin = new Thickness(0, Gaps.Tight), HeardAs = this };
        Children.Add(new ValueAxis(chart));
        Children.Add(chart);
    }

    /// <summary>A call picked by a click, by its moment's number.</summary>
    public event EventHandler<int>? Picked;

    public override Control Axis => chart;

    /// <summary>What it draws: the column along the run, and the chosen call's place and value (null for none).</summary>
    public void Show(TrendResponse? read, (int At, double Value)? chosen)
    {
        if (!ReferenceEquals(read, chart.Read) || chosen != chart.Chosen)
        {
            chart.Show(read, chosen);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ChartPeer(this, chart);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (chart.Read is { Bins.Count: > 0 } read && e.GetCurrentPoint(chart).Properties.IsLeftButtonPressed)
        {
            Point point = e.GetPosition(chart);
            DapTrendBin nearest = read.Bins[chart.Nearest(read, point.X)];
            bool low = Math.Abs(chart.YOf(nearest.Low) - point.Y) < Math.Abs(chart.YOf(nearest.High) - point.Y);
            Picked?.Invoke(this, low ? nearest.LowMoment : nearest.HighMoment);
            e.Handled = true;
        }
    }

    /// <summary>The points and bars, drawn on the theme's tokens.</summary>
    private sealed class Chart : ValueChart
    {
        public Chart() : base(fromZero: false) => Scale.Unit = value => Numbers.Words(value, 2);

        public TrendResponse? Read { get; private set; }

        public (int At, double Value)? Chosen { get; private set; }

        /// <summary>The latest call's value (the later of the last stretch's lowest and highest), the least and the most.</summary>
        public override Words? Said => Read is { Bins.Count: > 0 } read
            ? ChartWords.Said(Scale.WordsOf(read.Bins[^1] is var last && last.HighMoment >= last.LowMoment ? last.High : last.Low), Scale.WordsOf(read.Least), Scale.WordsOf(read.Greatest))
            : null;

        /// <summary>What it draws: the column along the run, its scale fitted to the column's range, and the chosen call.</summary>
        public void Show(TrendResponse? read, (int At, double Value)? chosen)
        {
            bool same = ReferenceEquals(read, Read);
            Read = read;
            Chosen = chosen;
            if (!same)
            {
                if (read is { Bins.Count: > 0 })
                {
                    Scale.Fit(read.Least, read.Greatest);
                }
                else
                {
                    Scale.Clear();
                }
                TipAgain();
                SaidChanged();
            }
            InvalidateVisual();
        }

        /// <summary>The stretch whose points stand nearest a point across.</summary>
        public int Nearest(TrendResponse read, double x)
        {
            int nearest = 0;
            for (int i = 1; i < read.Bins.Count; i++)
            {
                if (Math.Abs(XOf(read, read.Bins[i]) - x) < Math.Abs(XOf(read, read.Bins[nearest]) - x))
                {
                    nearest = i;
                }
            }
            return nearest;
        }

        public override int ReadingAt(Point point) => Read is { Bins.Count: > 0 } read ? Nearest(read, point.X) : -1;

        protected override Words? TipOf(int reading) => Read is { } read && reading < read.Bins.Count && read.Bins[reading] is var bin
            ? bin.Count > 1 && bin.High > bin.Low ? ToolWindowWords.TrendStretch(Scale.WordsOf(bin.Low), Scale.WordsOf(bin.High), bin.Count) : Scale.WordsOf(bin.High)
            : null;

        /// <summary>Where a stretch's points stand across: the middle of its first and last moments.</summary>
        public double XOf(TrendResponse read, DapTrendBin bin) =>
            (TimelineAxis.X(bin.LowPosition, read.Moments, Bounds.Width) + TimelineAxis.X(bin.HighPosition, read.Moments, Bounds.Width)) / 2;

        public override (double Top, double Foot) PlotEnds => (Dot, Bounds.Height - Dot);

        /// <summary>Where a value stands up the chart on its scale, the greatest at its top, a column of one value across its middle.</summary>
        public double YOf(double value) => Scale.At(value, PlotEnds.Foot, PlotEnds.Top);

        public override void Render(DrawingContext context)
        {
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            context.DrawLine(PenOf(TokenKeys.Separator, 1), new Point(0, Bounds.Height - 0.5), new Point(Bounds.Width, Bounds.Height - 0.5));
            if (Read is not { Bins.Count: > 0 } read)
            {
                return;
            }
            IBrush points = Tokens.Brush(this, TokenKeys.Accent);
            // The live stop's slot, as the overview marks it, where the plot stands in its place.
            context.FillRectangle(Tokens.Brush(this, TokenKeys.Icon), new Rect(TimelineAxis.X(read.Moments, read.Moments, Bounds.Width) - 1, 0, 2, Bounds.Height));
            foreach (DapTrendBin bin in read.Bins)
            {
                double x = XOf(read, bin);
                double top = YOf(bin.High);
                double bottom = YOf(bin.Low);
                if (bin.Count > 1 && bottom - top >= 1)
                {
                    context.FillRectangle(points, new Rect(x - 1, top, 2, bottom - top));
                }
                context.DrawEllipse(points, null, new Point(x, top), Dot, Dot);
                context.DrawEllipse(points, null, new Point(x, bottom), Dot, Dot);
            }
            if (Chosen is { } chosen)
            {
                context.DrawEllipse(null, PenOf(TokenKeys.ChosenMark, 2), new Point(TimelineAxis.X(chosen.At, read.Moments, Bounds.Width), YOf(chosen.Value)), Dot + 2, Dot + 2);
            }
        }
    }
}
