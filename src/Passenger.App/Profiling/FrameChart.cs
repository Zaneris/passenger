using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.Core;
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
/// Godot game's physics, scripts and the engine's own); a line at a 60 Hz frame's 16.7 ms. The scale is the frames' usual (a
/// first frame many times longer is cut short, marked at its top), so one slow start leaves the rest readable. A click
/// chooses a frame, which the page then shows alone; a click on it again, all of them.</summary>
public sealed class FrameChart : Control
{
    private const double Bar = 7;
    private const double Gap = 2;
    private const double Axis = 34;
    private const double Budget = 1000.0 / 60;
    private const double Tall = 64;

    private IReadOnlyList<IReadOnlyList<FramePart>> frames = [];
    private int? chosen;

    static FrameChart() => AffectsRender<FrameChart>(TextElement.FontFamilyProperty);

    public FrameChart()
    {
        Height = Tall;
        Cursor = new Cursor(StandardCursorType.Hand);
        Tokens.Follow(this, InvalidateVisual);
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
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// <summary>The frame chosen, by its index, or null for all.</summary>
    public int? Selection => chosen;

    /// <summary>Chooses a frame, as a click on it does (null for all again).</summary>
    public void Select(int? index)
    {
        chosen = index is int at && at >= 0 && at < frames.Count ? at : null;
        InvalidateVisual();
        Chosen?.Invoke(this, chosen);
    }

    protected override Size MeasureOverride(Size availableSize) => new(Axis + (frames.Count * (Bar + Gap)) + 8, Tall);

    /// <summary>A frame's height in milliseconds: its parts together.</summary>
    private static double Total(IReadOnlyList<FramePart> frame) => frame.Sum(p => Math.Max(0, p.Ms));

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Tokens.Brush(this, TokenKeys.Editor_Background), new Rect(Bounds.Size));
        if (frames.Count == 0)
        {
            return;
        }
        double top = 6;
        double bottom = Bounds.Height - 4;
        double[] totals = [.. frames.Select(Total).Order()];
        double span = Math.Max(Budget * 2, Math.Min(totals[^1], UiFrames.Percentile(totals, 0.9) * 1.5));
        double scale = (bottom - top) / span;
        IBrush muted = Tokens.Brush(this, TokenKeys.TextMuted);
        Typeface face = new(TextElement.GetFontFamily(this));

        double budget = bottom - (Budget * scale);
        context.DrawLine(new Pen(muted, 0.5, new DashStyle([3, 3], 0)), new Point(Axis - 4, budget), new Point(Bounds.Width, budget));
        Label(context, ProfilingWords.Milliseconds(Numbers.Column(16.7, 1)).Shown, budget, face, muted);
        Label(context, Durations.Words(TimeSpan.FromMilliseconds(span)).Shown, top, face, muted);

        Dictionary<string, IBrush> brushes = [];
        for (int i = 0; i < frames.Count; i++)
        {
            IReadOnlyList<FramePart> frame = frames[i];
            double x = Axis + (i * (Bar + Gap));
            double y = bottom;
            foreach (FramePart part in frame)
            {
                if (!brushes.TryGetValue(part.Brush, out IBrush? brush))
                {
                    brushes[part.Brush] = brush = Tokens.Brush(this, part.Brush);
                }
                Stack(brush, part.Ms, part.Opacity);
            }
            if (Total(frame) > span)
            {
                // Cut short: its top is the scale's, marked.
                context.FillRectangle(Tokens.Brush(this, TokenKeys.Graph_4), new Rect(x, top - 3, Bar, 2));
            }
            if (chosen == i)
            {
                context.DrawRectangle(null, new Pen(Tokens.Brush(this, TokenKeys.Accent), 1.5), new Rect(x - 1.5, top - 5, Bar + 3, bottom - top + 7));
            }

            void Stack(IBrush brush, double ms, double opacity)
            {
                double height = Math.Min(ms * scale, y - top);
                if (height <= 0)
                {
                    return;
                }
                // Even a sliver shows, so a quick frame is still a bar.
                height = Math.Max(height, 1);
                using (context.PushOpacity(opacity))
                {
                    context.FillRectangle(brush, new Rect(x, y - height, Bar, height));
                }
                y -= height;
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        int at = (int)Math.Floor((e.GetPosition(this).X - Axis) / (Bar + Gap));
        if (at < 0 || at >= frames.Count)
        {
            return;
        }
        Select(chosen == at ? null : at);
        e.Handled = true;
    }

    private static void Label(DrawingContext context, string text, double y, Typeface face, IBrush brush)
    {
        FormattedText label = new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 9, brush);
        context.DrawText(label, new Point(Math.Max(0, Axis - 6 - label.Width), y - (label.Height / 2)));
    }
}
