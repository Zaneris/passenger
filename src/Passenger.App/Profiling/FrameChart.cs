using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.App.Charts;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>A part of a frame's bar: its time, the colour token it is drawn in, and how strongly.</summary>
public readonly record struct FramePart(double Ms, string Brush, double Opacity = 1)
{
    /// <summary>How faint the rest of a frame stands, what its named parts leave, in the chart and in its legend.</summary>
    public const double Faint = 0.35;

    /// <summary>The rest of a frame, muted and faint.</summary>
    public static FramePart Rest(double ms) => new(ms, TokenKeys.TextMuted, Faint);
}

/// <summary>Frames as bars, one a frame in order, each as tall as its time and stacked from its parts, the first at the
/// bottom (an Avalonia app's measuring, arranging, recording what to render, the rest of its UI work and the compositor; a
/// Godot game's physics, scripts and the engine's own); a line at a 60 Hz frame's 16.7 ms, marked on its scale. The scale
/// is the frames' usual (a first frame many times longer is cut short, marked at its top), so one slow start leaves the
/// rest readable. A click chooses a frame, which the page then shows alone; a click on it again, all of them.</summary>
public sealed class FrameChart : ValueChart
{
    private const double Bar = 7;
    private const double Gap = 2;
    private const double LeastAxis = 34;
    private const double Budget = 1000.0 / 60;
    private const double Tall = 64;
    private const double Top = 6;

    private IReadOnlyList<IReadOnlyList<FramePart>> frames = [];
    private double[] totals = [];
    private int? chosen;

    static FrameChart() => AffectsRender<FrameChart>(TextElement.FontFamilyProperty);

    public FrameChart() : base(fromZero: true)
    {
        Height = Tall;
        Cursor = new Cursor(StandardCursorType.Hand);
        Scale.Unit = ms => Durations.Words(TimeSpan.FromMilliseconds(ms));
        Scale.Least = Budget * 2;
        Scale.Mark = Budget;
        ShownWords.Set(this, AutomationProperties.NameProperty, ProfilingWords.FramesTab);
    }

    /// <summary>A frame was chosen (by its index), or none.</summary>
    public event EventHandler<int?>? Chosen;

    /// <summary>The frames drawn, in order, each its parts.</summary>
    public IReadOnlyList<IReadOnlyList<FramePart>> Frames
    {
        get => frames;
        set
        {
            frames = value;
            chosen = null;
            totals = [.. frames.Select(Total)];
            if (totals.Length == 0)
            {
                Scale.Clear();
            }
            else
            {
                double[] ordered = [.. totals.Order()];
                Scale.Fit(ordered[0], ordered[^1], UiFrames.Percentile(ordered, 0.9) * 1.5);
            }
            ForgetTip();
            InvalidateMeasure();
            InvalidateVisual();
            SaidChanged();
        }
    }

    /// <summary>The frame chosen, by its index, or null for all.</summary>
    public int? Selection => chosen;

    public override Words? Said => totals.Length == 0 ? null
        : ChartWords.Said(Scale.WordsOf(totals[^1]), Scale.WordsOf(Scale.Lowest), Scale.WordsOf(Scale.Highest));

    /// <summary>Chooses a frame, as a click on it does (null for all again).</summary>
    public void Select(int? index)
    {
        chosen = index is int at && at >= 0 && at < frames.Count ? at : null;
        InvalidateVisual();
        Chosen?.Invoke(this, chosen);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Axis() + (frames.Count * (Bar + Gap)) + 8, Tall);

    public override int ReadingAt(Point point)
    {
        int at = (int)Math.Floor((point.X - Axis()) / (Bar + Gap));
        return at >= 0 && at < frames.Count ? at : -1;
    }

    protected override Words? TipOf(int reading) => reading < totals.Length ? ProfilingWords.FrameTip(Numbers.Words(reading + 1), Scale.WordsOf(totals[reading])) : null;

    /// <summary>How wide the column of the scale's words is before the bars.</summary>
    private double Axis() => Math.Max(LeastAxis, Scale.LabelsWidth(this, AxisColour) + ValueScale.Apart + 2);

    /// <summary>A frame's height in milliseconds: its parts together.</summary>
    private static double Total(IReadOnlyList<FramePart> frame) => frame.Sum(p => Math.Max(0, p.Ms));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Tokens.Brush(this, TokenKeys.Editor_Background), new Rect(Bounds.Size));
        if (frames.Count == 0)
        {
            return;
        }
        double bottom = Bounds.Height - 4;
        double axis = Axis();
        IBrush words = AxisColour;
        Scale.DrawMark(context, words, axis - 4, Bounds.Width, Top, bottom);
        Scale.DrawAxis(context, this, words, axis - ValueScale.Apart, Top, bottom);
        for (int i = 0; i < frames.Count; i++)
        {
            IReadOnlyList<FramePart> frame = frames[i];
            double x = axis + (i * (Bar + Gap));
            double y = bottom;
            foreach (FramePart part in frame)
            {
                double height = Math.Min(Scale.At(part.Ms, 0, bottom - Top), y - Top);
                if (height <= 0)
                {
                    continue;
                }
                // Even a sliver shows, so a quick frame is still a bar.
                height = Math.Max(height, 1);
                using (context.PushOpacity(part.Opacity))
                {
                    context.FillRectangle(Tokens.Brush(this, part.Brush), new Rect(x, y - height, Bar, height));
                }
                y -= height;
            }
            if (totals[i] > Scale.High)
            {
                // Cut short: its top is the scale's, marked.
                context.FillRectangle(Tokens.Brush(this, TokenKeys.Graph_4), new Rect(x, Top - 3, Bar, 2));
            }
            if (chosen == i)
            {
                context.DrawRectangle(null, PenOf(TokenKeys.Accent, 1.5), new Rect(x - 1.5, Top - 5, Bar + 3, bottom - Top + 7));
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        int at = ReadingAt(e.GetPosition(this));
        if (at < 0)
        {
            return;
        }
        Select(chosen == at ? null : at);
        e.Handled = true;
    }
}
