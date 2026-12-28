using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Passenger.App.Charts;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>The run's timeline on its <see cref="TimeAxis"/>: from left to right, a lane per busy thread shaded where it was
/// sampled (the denser, the darker), the garbage collections marked above them. A drag across it, or Shift with Left,
/// Right, Home or End, chooses a stretch, which the other views then show alone; a click without a drag, or Escape, goes
/// back to the whole run. The command key with the wheel, a pinch, or Zoom In and Zoom Out's keys zoom it, the wheel pans
/// it; its tip names the lane and the time at the pointer, and a screen reader hears what it spans and what is chosen. The
/// stretch is drawn by a layer of its own above the lanes, so a drag draws the stretch alone; the lanes' shades and words
/// are worked out once for the stretch shown and the width. The runs of what a page has chosen are marked on that layer too.</summary>
public sealed class Timeline : Control, IOwnKeys
{
    private const double Label = 170;
    private const double Row = 16;
    private const double CollectionsRow = 12;
    private const double Axis = 16;
    private const int MostThreads = 8;

    /// <summary>The longest frame drawn as one in time: half a 60 Hz screen's refresh over its own, past which it missed one.</summary>
    private const double InTime = 1.5 * 1000 / 60;

    /// <summary>The narrowest a frame is drawn apart from the next.</summary>
    private const double Apart = 4;

    /// <summary>Whether the run tells of its collections, in the first lane: .NET Framework's tells of none, so it has no lane.</summary>
    private bool Collects => whole?.HeldShare is null;

    /// <summary>The lane of a game's frames, under the collections' and above the threads'.</summary>
    private int FramesLane => Collects ? 1 : 0;

    /// <summary>The first thread's lane.</summary>
    private int ThreadsFrom => whole is { GameFrames.Count: > 0 } ? FramesLane + 1 : FramesLane;

    /// <summary>The narrowest stretch the zoom shows: ten of the sampler's milliseconds.</summary>
    private const double LeastShown = 10;

    /// <summary>The words' size, as the lanes' names and the ticks' are drawn.</summary>
    private const double WordsSize = 10;

    private readonly Stretch stretch;
    private readonly TimeAxis axis = new() { LeastSpan = LeastShown };
    private readonly TimeLanes lanes = new();
    private Snapshot? whole;
    private double? dragFrom;

    /// <summary>Where a stretch Shift and the keys reach on began, while they do.</summary>
    private double? anchor;
    private Palette? palette;
    private Drawn? drawn;
    private ChartPeer? peer;

    /// <summary>What the tip names: the lane, the pixel's column across and the collection under the pointer, so a move within
    /// them makes no words.</summary>
    private (int Lane, int Column, Collection? Collection)? tipped;

    public Timeline()
    {
        ClipToBounds = true;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        stretch = new Stretch(this) { IsHitTestVisible = false };
        VisualChildren.Add(stretch);
        Tokens.Follow(this, Restyle);
        // Its lanes' names and ticks, drawn again.
        ShownWords.Follow(this, () =>
        {
            Called();
            Restyle();
        });
        axis.Zoomed += (_, _) =>
        {
            tipped = null;
            InvalidateVisual();
            stretch.InvalidateVisual();
        };
        axis.ChoiceChanged += (_, _) =>
        {
            stretch.InvalidateVisual();
            peer?.Changed();
        };
        AddHandler(PointerTouchPadGestureMagnifyEvent, (_, e) =>
        {
            if (whole is not null)
            {
                axis.Pinch(e, e.GetPosition(this).X - Label, RowsWidth());
                e.Handled = true;
            }
        });
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextElement.FontFamilyProperty)
        {
            Restyle();
        }
    }

    /// <summary>A stretch was chosen (null for the whole run again).</summary>
    public event EventHandler<(double From, double To)?>? Chosen;

    /// <summary>The run drawn.</summary>
    public Snapshot? Snapshot
    {
        get => whole;
        set
        {
            whole = value?.Whole;
            anchor = null;
            tipped = null;
            laidMarks = null;
            lanes.Clear();
            if (whole is not null)
            {
                if (Collects)
                {
                    lanes.Add(ProfilingWords.CollectionsRow, CollectionsRow);
                }
                if (whole.GameFrames.Count > 0)
                {
                    lanes.Add(ProfilingWords.FramesTab, Row);
                }
                for (int row = 0; row < Math.Min(MostThreads, whole.Timeline.Count); row++)
                {
                    lanes.Add(whole.Timeline[row].NameWords, Row);
                }
            }
            axis.Cover(whole?.StartMs ?? 0, whole?.EndMs ?? 0);
            Called();
            InvalidateMeasure();
            InvalidateVisual();
            stretch.InvalidateVisual();
        }
    }

    /// <summary>The stretches marked over the lanes, in milliseconds as the trace's and in the order they began: the runs of
    /// what a page has chosen.</summary>
    public IReadOnlyList<AsyncStretch> Marked
    {
        get => marked;
        set
        {
            if (!ReferenceEquals(marked, value) && (marked.Count > 0 || value.Count > 0))
            {
                marked = value;
                stretch.InvalidateVisual();
            }
        }
    }

    private IReadOnlyList<AsyncStretch> marked = [];

    /// <summary>The marked stretches as laid at a width and the stretch shown, those meeting within a pixel one, kept while none changes.</summary>
    private (IReadOnlyList<AsyncStretch> Of, double Width, double From, double To, List<(double From, double To)> Spans)? laidMarks;

    /// <summary>Its time axis: the run's whole, the stretch shown and the stretch chosen.</summary>
    public TimeAxis TimeAxis => axis;

    /// <summary>Its lanes, the collections' first, then a busy thread's each.</summary>
    public TimeLanes Lanes => lanes;

    /// <summary>Where a moment of the run (milliseconds as the trace's) stands across the timeline, as a drag there takes it.</summary>
    public double XOf(double ms) => Label + axis.X(ms, RowsWidth());

    /// <summary>The moment of the run at a point across the timeline, kept within the stretch shown.</summary>
    public double MsAt(double x) => axis.TimeAt(x - Label, RowsWidth());

    /// <summary>The stretch chosen, in milliseconds from the trace's start, or null for all of it.</summary>
    public (double From, double To)? Selection => axis.Chosen;

    /// <summary>What its tip says now, or null while it says nothing.</summary>
    public string? Tip => ToolTip.GetTip(this)?.ToString();

    /// <summary>Chooses a stretch, as a drag across it does.</summary>
    public void Select(double fromMs, double toMs)
    {
        axis.Choose(fromMs, toMs);
        Chosen?.Invoke(this, axis.Chosen);
    }

    public void ClearSelection()
    {
        anchor = null;
        axis.ClearChoice();
        Chosen?.Invoke(this, null);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        stretch.Measure(availableSize);
        return new Size(0, whole is null ? 0 : lanes.Bottom + Axis + 4);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        stretch.Arrange(new Rect(finalSize));
        return finalSize;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => peer = new ChartPeer(this, Said);

    public override void Render(DrawingContext context)
    {
        Palette colours = palette ??= Palette.From(this);
        context.FillRectangle(colours.Background, new Rect(Bounds.Size));
        if (whole is null || whole.EndMs <= whole.StartMs)
        {
            return;
        }
        double width = RowsWidth();
        Drawn shown = Draw(width, colours);

        // The collections, each as long as it paused the program (at least a hairline), those in the stretch shown.
        if (Collects)
        {
            shown.Collections.Draw(context, new Point(6, 1));
        }
        foreach (Collection collection in whole.Collections)
        {
            (double left, double wide) = CollectionAt(collection, width);
            if (left + wide >= 0 && left <= width)
            {
                context.FillRectangle(colours.Collections, new Rect(Label + Math.Max(0, left), 2, Math.Min(wide, wide + left), CollectionsRow - 4));
            }
        }

        if (shown.Frames is { } framed)
        {
            double top = lanes.TopOf(FramesLane);
            framed.Name.Draw(context, new Point(6, top + 1));
            foreach ((double x, double wide, bool late) in framed.Marks)
            {
                context.FillRectangle(late ? colours.LateFrame : colours.Frame, new Rect(Label + x, top + 2, wide, Row - 4));
            }
        }

        double msPerPixel = (axis.To - axis.From) / width;
        for (int row = 0; row < shown.Rows.Length; row++)
        {
            double y = lanes.TopOf(row + ThreadsFrom);
            shown.Names[row].Draw(context, new Point(6, y + 1));
            double[] counts = shown.Rows[row];
            IBrush?[] shades = shown.Shades[row];
            for (int column = 0; column < counts.Length; column++)
            {
                if (counts[column] <= 0)
                {
                    continue;
                }
                // A sample stands for its millisecond, which may be wider than a pixel.
                Rect sampled = new(Label + column, y + 2, Math.Max(1, 1 / msPerPixel), Row - 4);
                if (shades[column] is { } shade)
                {
                    context.FillRectangle(shade, sampled);
                    continue;
                }
                using (context.PushOpacity(Shade(counts[column], msPerPixel)))
                {
                    context.FillRectangle(colours.Busy, sampled);
                }
            }
        }

        axis.DrawTicks(context, colours.Tick, colours.Text, colours.Face, WordsSize, Label, AxisY(), width, Bounds.Width);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus(NavigationMethod.Pointer);
        if (whole is null || e.GetPosition(this).X < Label)
        {
            return;
        }
        dragFrom = MsAt(e.GetPosition(this).X);
        (double From, double To)? before = axis.Chosen;
        HeldDrag.Begin(this, () =>
        {
            dragFrom = null;
            if (before is { } stretch)
            {
                axis.Choose(stretch.From, stretch.To);
            }
            else
            {
                axis.ClearChoice();
            }
        });
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point at = e.GetPosition(this);
        if (dragFrom is { } from)
        {
            axis.Choose(from, MsAt(at.X));
            return;
        }
        TipAt(at);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        tipped = null;
        ShownWords.Set(this, ToolTip.TipProperty, null);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (dragFrom is not { } from)
        {
            return;
        }
        dragFrom = null;
        e.Pointer.Capture(null);
        double to = MsAt(e.GetPosition(this).X);
        axis.KeysAt = to;
        // A click is no stretch: the whole run again.
        if (Math.Abs(XOf(to) - XOf(from)) < 3)
        {
            ClearSelection();
            return;
        }
        anchor = null;
        Select(from, to);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (whole is not null && axis.Wheel(e, e.GetPosition(this).X - Label, RowsWidth()))
        {
            e.Handled = true;
        }
    }

    /// <summary>Its keys, taken ahead of the IDE's keymap: the zoom's, Escape while a stretch is chosen, and the steps along it.</summary>
    public bool TakesKey(KeyEventArgs e) => whole is not null
        && (ZoomBar.CommandFor(axis, e) is not null || (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && axis.Chosen is not null) || TimeAxis.KeyOf(e) is not null);

    /// <summary>The keys: Left, Right, Home and End move where the keys stand, with Shift choosing the stretch from where it
    /// began; Escape goes back to the whole run; Zoom In, Zoom Out and Actual Size's keys zoom about where the keys stand.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (whole is null || e.Handled)
        {
            return;
        }
        if (ZoomBar.CommandFor(axis, e) is { } zoom)
        {
            zoom();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && axis.Chosen is not null)
        {
            ClearSelection();
            e.Handled = true;
            return;
        }
        if (TimeAxis.KeyOf(e) is not { } key)
        {
            return;
        }
        double from = axis.KeysAt ?? axis.Chosen?.From ?? axis.From;
        double to = axis.Step(from, key.Step);
        axis.KeysAt = to;
        axis.Reveal(to);
        if (key.Extends)
        {
            anchor ??= axis.Chosen is { } chosen ? (from == chosen.From ? chosen.To : chosen.From) : from;
            if (XOf(to) != XOf(anchor.Value))
            {
                Select(anchor.Value, to);
            }
        }
        else
        {
            anchor = null;
        }
        stretch.InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        stretch.InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        stretch.InvalidateVisual();
    }

    /// <summary>What a screen reader hears it say now: the stretch chosen, else the whole run.</summary>
    private Words? Said() => whole is null ? null
        : axis.Chosen is { } chosen ? ProfilingWords.TimelineChosen(axis.Unit(chosen.From - whole.StartMs), axis.Unit(chosen.To - whole.StartMs))
        : ProfilingWords.TimelineWhole;

    /// <summary>Names it for a screen reader: how long the run is, its threads and, where it tells of them, its collections.</summary>
    private void Called() => ShownWords.Set(this, AutomationProperties.NameProperty, whole is null ? null
        : !Collects ? ProfilingWords.TimelineSaidThreads(Durations.Words(whole.Duration), whole.Timeline.Count)
        : ProfilingWords.TimelineSaid(Durations.Words(whole.Duration), whole.Timeline.Count, whole.Collections.Count));

    /// <summary>The tip names the lane under the pointer: a lane's whole name at its label, a collection by what it was, else
    /// the lane and the moment of the run at the pointer; made only as the lane, the pixel or the collection changes.</summary>
    private void TipAt(Point at)
    {
        if (whole is null)
        {
            return;
        }
        double width = RowsWidth();
        int lane = lanes.At(at.Y);
        int column = at.X < Label ? -1 : (int)(at.X - Label);
        Collection? collection = Collects && lane == 0 && column >= 0 ? CollectionUnder(column, width) : null;
        if (tipped == (lane, column, collection))
        {
            return;
        }
        tipped = (lane, column, collection);
        Words time = axis.Unit(MsAt(at.X) - whole.StartMs);
        GameFrame? frame = lane == FramesLane && ThreadsFrom > FramesLane && column >= 0 ? FrameAt(MsAt(at.X)) : null;
        ShownWords.Set(this, ToolTip.TipProperty, collection is not null
            ? ProfilingWords.TimelineCollection(collection.Number, collection.Generation, Durations.Words(TimeSpan.FromMilliseconds(collection.PauseMs)))
            : frame is not null ? ProfilingWords.TimelineFrame(FramesView.FrameNumber(frame.Number), Durations.Words(TimeSpan.FromMilliseconds(frame.FrameMs)), time)
            : lane < 0 ? column < 0 ? null : time
            : column < 0 ? lanes.NameOf(lane)
            : ProfilingWords.TimelineAt(lanes.NameOf(lane), time));
    }

    /// <summary>The game's frame that ran at a moment of the run, or null between frames.</summary>
    private GameFrame? FrameAt(double ms)
    {
        IReadOnlyList<GameFrame> frames = whole!.GameFrames;
        int at = Sorted.FirstAtOrAfter(frames, static f => f.EndMs, ms);
        return at < frames.Count && frames[at].StartMs <= ms ? frames[at] : null;
    }

    /// <summary>The frames' marks across the lane: a frame wide enough stands apart from the next, those narrower stand
    /// together a pixel's column at least, late where one of them is.</summary>
    private List<(double X, double Width, bool Late)> FrameMarks(double width)
    {
        List<(double X, double Width, bool Late)> marks = [];
        IReadOnlyList<GameFrame> frames = whole!.GameFrames;
        for (int at = Sorted.FirstAtOrAfter(frames, static f => f.EndMs, axis.From); at < frames.Count && frames[at].StartMs <= axis.To; at++)
        {
            double from = Math.Max(0, axis.X(frames[at].StartMs, width));
            double to = Math.Min(width, axis.X(frames[at].EndMs, width));
            bool late = frames[at].FrameMs > InTime;
            if (marks.Count > 0 && marks[^1] is var before && to - before.X < 1)
            {
                marks[^1] = (before.X, Math.Max(before.Width, to - before.X), before.Late || late);
                continue;
            }
            marks.Add((from, Math.Max(1, to - from - (to - from >= Apart ? 1 : 0)), late));
        }
        return marks;
    }

    /// <summary>The collection drawn at a pixel's column across the lanes, within a couple of pixels, or null for none.</summary>
    private Collection? CollectionUnder(int column, double width)
    {
        foreach (Collection collection in whole!.Collections)
        {
            (double left, double wide) = CollectionAt(collection, width);
            if (column >= left - 2 && column <= left + wide + 2)
            {
                return collection;
            }
        }
        return null;
    }

    /// <summary>Where a collection begins across the lanes and how wide it is: as long as it paused the program, at least a hairline.</summary>
    private (double Left, double Wide) CollectionAt(Collection collection, double width) =>
        (axis.X(collection.AtMs, width), Math.Max(1.5, axis.X(collection.AtMs + collection.PauseMs, width) - axis.X(collection.AtMs, width)));

    /// <summary>The lanes, their shades and the words drawn for the stretch shown and a width: the samples in each pixel's
    /// column of the busiest threads' lanes, a run's spread evenly over the columns it spans, counted once for the stretch
    /// and the width, not again for each frame.</summary>
    private Drawn Draw(double width, Palette colours)
    {
        if (drawn is { } kept && ReferenceEquals(kept.Of, whole) && kept.Width == width && ReferenceEquals(kept.Colours, colours) && kept.From == axis.From && kept.To == axis.To)
        {
            return kept;
        }
        Snapshot run = whole!;
        double msPerPixel = (axis.To - axis.From) / width;
        int threads = Math.Min(MostThreads, run.Timeline.Count);
        double[][] rows = new double[threads][];
        IBrush?[][] shades = new IBrush?[threads][];
        TextLayout[] names = new TextLayout[threads];
        Dictionary<double, IBrush?> faded = [];
        for (int row = 0; row < threads; row++)
        {
            ThreadLine line = run.Timeline[row];
            names[row] = Text(line.Label.Shown, colours, Label - 10);
            double[] counts = new double[(int)Math.Ceiling(width) + 1];
            foreach (SampleRun samples in line.Runs)
            {
                if (samples.ToMs < axis.From || samples.FromMs > axis.To)
                {
                    continue;
                }
                int from = Math.Clamp((int)axis.X(samples.FromMs, width), 0, counts.Length - 1);
                int to = Math.Clamp((int)axis.X(samples.ToMs, width), 0, counts.Length - 1);
                double each = (double)samples.Count / (to - from + 1);
                for (int column = from; column <= to; column++)
                {
                    counts[column] += each;
                }
            }
            IBrush?[] shaded = new IBrush?[counts.Length];
            for (int column = 0; column < counts.Length; column++)
            {
                if (counts[column] > 0)
                {
                    double opacity = Shade(counts[column], msPerPixel);
                    if (!faded.TryGetValue(opacity, out IBrush? shade))
                    {
                        faded[opacity] = shade = colours.Faded(opacity);
                    }
                    shaded[column] = shade;
                }
            }
            rows[row] = counts;
            shades[row] = shaded;
        }
        Drawn made = new(run, width, axis.From, axis.To, colours, Text(ProfilingWords.CollectionsRow.Shown, colours, Label - 10), names, rows, shades)
        {
            Frames = run.GameFrames.Count > 0 ? (Text(ProfilingWords.FramesTab.Shown, colours, Label - 10), FrameMarks(width)) : null,
        };
        drawn?.Dispose();
        drawn = made;
        return made;
    }

    /// <summary>A column's shade for its samples: one a millisecond, a column whose every millisecond was sampled, is solid.</summary>
    private static double Shade(double count, double msPerPixel) => Math.Clamp(0.25 + (0.75 * count / Math.Max(1, msPerPixel)), 0.25, 1);

    private static TextLayout Text(string words, Palette colours, double? room) => Labels.Of(words, colours.Face, WordsSize, colours.Text, room);

    private void Restyle()
    {
        palette = null;
        drawn?.Dispose();
        drawn = null;
        axis.Restyle();
        InvalidateVisual();
        stretch.InvalidateVisual();
    }

    private double RowsWidth() => Math.Max(1, Bounds.Width - Label - 8);

    private double AxisY() => lanes.Bottom + 2;

    /// <summary>What the lanes of a run at a width and a stretch shown draw: each lane's samples per column and its shade
    /// there (null where the frame's opacity must fade it), the lanes' names.</summary>
    private sealed record Drawn(Snapshot Of, double Width, double From, double To, Palette Colours, TextLayout Collections, TextLayout[] Names, double[][] Rows,
        IBrush?[][] Shades) : IDisposable
    {
        /// <summary>A game's frames across their lane, with the lane's name; null for a run of none.</summary>
        public (TextLayout Name, IReadOnlyList<(double X, double Width, bool Late)> Marks)? Frames { get; init; }

        public void Dispose()
        {
            Collections.Dispose();
            Frames?.Name.Dispose();
            foreach (TextLayout name in Names)
            {
                name.Dispose();
            }
        }
    }

    /// <summary>The theme's brushes and pens, and the window's typeface.</summary>
    private sealed record Palette(IBrush Background, IBrush Text, IBrush Collections, IBrush Busy, IBrush Accent, IBrush Chosen, IPen Tick, IPen Edge, Typeface Face)
    {
        /// <summary>A game's frame in time, and one that missed a 60 Hz screen's refresh (<see cref="InTime"/>).</summary>
        public required IBrush Frame { get; init; }

        public required IBrush LateFrame { get; init; }

        public static Palette From(Control control)
        {
            IBrush text = Brush(TokenKeys.TextMuted);
            IBrush accent = Brush(TokenKeys.Accent);
            return new Palette(Brush(TokenKeys.Editor_Background), text, Brush(TokenKeys.Graph_2), Brush(TokenKeys.Graph_0), accent, Brush(TokenKeys.ChosenMark), new Pen(text, 0.5),
                new Pen(accent, 1), new Typeface(TextElement.GetFontFamily(control))) { Frame = Brush(TokenKeys.Graph_1), LateFrame = Brush(TokenKeys.Graph_4) };

            IBrush Brush(string key) => Tokens.Brush(control, key);
        }

        /// <summary>The busy colour faded to an opacity, or null where its brush is no solid colour to carry it.</summary>
        public IBrush? Faded(double opacity) => Busy is ISolidColorBrush solid ? new ImmutableSolidColorBrush(solid.Color, solid.Opacity * opacity) : null;
    }

    /// <summary>The stretch chosen, the stretches marked and where the keys stand, drawn over the lanes as a layer of its own.</summary>
    private sealed class Stretch(Timeline timeline) : Control
    {
        /// <summary>How tall a marked stretch's bar is, over the axis.</summary>
        private const double MarkHeight = 3;

        public override void Render(DrawingContext context)
        {
            // What the layer draws spans the timeline, so a change of the stretch draws the lanes below it again whole.
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            if (timeline.whole is null || timeline.whole.EndMs <= timeline.whole.StartMs)
            {
                return;
            }
            Palette colours = timeline.palette ??= Palette.From(timeline);
            double width = timeline.RowsWidth();
            double axisY = timeline.AxisY();
            using (context.PushClip(new Rect(Label - 1, 0, width + 2, axisY)))
            {
                Mark(context, colours, width, axisY);
                if (timeline.axis.Chosen is { } chosen)
                {
                    double from = timeline.XOf(chosen.From);
                    double to = timeline.XOf(chosen.To);
                    using (context.PushOpacity(0.25))
                    {
                        context.FillRectangle(colours.Accent, new Rect(from, 0, Math.Max(1, to - from), axisY));
                    }
                    context.DrawLine(colours.Edge, new Point(from, 0), new Point(from, axisY));
                    context.DrawLine(colours.Edge, new Point(to, 0), new Point(to, axisY));
                }
                // Where the keys stand, while they are the timeline's.
                if (timeline.IsKeyboardFocusWithin && timeline.axis.KeysAt is double keys)
                {
                    double x = Math.Round(timeline.XOf(keys)) + 0.5;
                    context.DrawLine(colours.Edge, new Point(x, 0), new Point(x, axisY));
                }
            }
        }

        /// <summary>The marked stretches, shaded faintly over the lanes with a bar along the axis in the chosen row's mark,
        /// those meeting within a pixel drawn as one and laid once for the width and the stretch shown, so thousands of runs
        /// cost what the width does.</summary>
        private void Mark(DrawingContext context, Palette colours, double width, double axisY)
        {
            if (timeline.marked.Count == 0)
            {
                return;
            }
            TimeAxis axis = timeline.axis;
            if (timeline.laidMarks is not { } kept || !ReferenceEquals(kept.Of, timeline.marked) || kept.Width != width || kept.From != axis.From || kept.To != axis.To)
            {
                List<(double From, double To)> spans = [];
                foreach (AsyncStretch run in timeline.marked)
                {
                    double from = timeline.XOf(run.FromMs);
                    double to = Math.Max(from + 1, timeline.XOf(run.ToMs));
                    if (spans.Count > 0 && from <= spans[^1].To + 1)
                    {
                        spans[^1] = (spans[^1].From, Math.Max(spans[^1].To, to));
                    }
                    else
                    {
                        spans.Add((from, to));
                    }
                }
                timeline.laidMarks = kept = (timeline.marked, width, axis.From, axis.To, spans);
            }
            foreach ((double from, double to) in kept.Spans)
            {
                using (context.PushOpacity(0.18))
                {
                    context.FillRectangle(colours.Chosen, new Rect(from, 0, to - from, axisY));
                }
                context.FillRectangle(colours.Chosen, new Rect(from, axisY - MarkHeight, to - from, MarkHeight));
            }
        }
    }
}
