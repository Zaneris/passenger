using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.App.Profiling;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Charts;

/// <summary>Every timeline's one time axis: the whole of what it spans, the stretch of it shown (zoomed about the pointer by
/// the command key with the wheel or by a pinch, about the keys' place by Zoom In and Zoom Out's keys, and panned by the
/// wheel as far as WheelSteps moves rows), where a time stands across a plot of any width and the time at a point, the
/// stretch chosen, the keys' meaning, and the ticks along the plot at round steps in their unit's words, laid out once and
/// drawn as they are until the stretch shown, the width, the language, the font or the theme changes. Its unit is a
/// timeline's own (a trace's milliseconds, a recording's moments); each timeline keeps what it draws on it.</summary>
public sealed class TimeAxis : IZoomed
{
    /// <summary>How much a zooming step (a notch, a pinch's step, a key) narrows or widens the stretch shown.</summary>
    private const double ZoomStep = 1.25;

    /// <summary>How many ticks the stretch shown holds at most, so their words keep apart.</summary>
    private const double TicksAcross = 8;

    /// <summary>The wheel's zooming turns and pinches, added up until they make a step.</summary>
    private readonly WheelZoom wheel = new();

    /// <summary>The ticks as last laid out, each its time and its words, with what they were laid out for.</summary>
    private readonly List<Tick> ticks = [];
    private (double From, double To, double Width, UiLanguage? Language, Typeface Face, IBrush? Brush, double Size) ticksLaid;

    /// <summary>A time in its unit's words, as a tick says it, counted from the start: a trace's milliseconds as a while.</summary>
    public Func<double, Words> Unit { get; init; } = ms => Durations.Words(TimeSpan.FromMilliseconds(ms));

    /// <summary>The narrowest stretch the zoom shows, in the unit.</summary>
    public double LeastSpan { get; init; } = 1;

    /// <summary>Where the whole begins and ends.</summary>
    public double Start { get; private set; }

    public double End { get; private set; }

    /// <summary>Where the stretch shown begins and ends, the whole until zoomed.</summary>
    public double From { get; private set; }

    public double To { get; private set; }

    /// <summary>The stretch chosen, or null for none.</summary>
    public (double From, double To)? Chosen { get; private set; }

    /// <summary>Where the keys stand, or null until they move.</summary>
    public double? KeysAt { get; set; }

    /// <summary>How many times narrower than the whole the stretch shown is.</summary>
    public double Zoom => To > From ? (End - Start) / (To - From) : 1;

    /// <summary>The stretch shown moved or changed its width.</summary>
    public event EventHandler? Zoomed;

    /// <summary>The stretch chosen changed.</summary>
    public event EventHandler? ChoiceChanged;

    /// <summary>Spans a new whole, all of it shown, nothing chosen and the keys nowhere.</summary>
    public void Cover(double start, double end)
    {
        bool same = start == Start && end == End && From == start && To == end;
        (Start, End, From, To, KeysAt) = (start, Math.Max(start, end), start, Math.Max(start, end), null);
        if (Chosen is not null)
        {
            Chosen = null;
            ChoiceChanged?.Invoke(this, EventArgs.Empty);
        }
        if (!same)
        {
            Zoomed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Where a time stands across a plot <paramref name="width"/> wide, from its left edge.</summary>
    public double X(double time, double width) => Across(time, From, To, width);

    /// <summary>The time at a point <paramref name="x"/> across a plot <paramref name="width"/> wide, kept within the stretch shown.</summary>
    public double TimeAt(double x, double width) => Back(x, From, To, width);

    /// <summary>Where a time stands across a plot <paramref name="width"/> wide showing <paramref name="from"/> to
    /// <paramref name="to"/>, from its left edge: what every timeline's places across come from.</summary>
    public static double Across(double time, double from, double to, double width) => to > from ? (time - from) / (to - from) * width : 0;

    /// <summary>The time at a point <paramref name="x"/> across a plot <paramref name="width"/> wide showing
    /// <paramref name="from"/> to <paramref name="to"/>, kept within them.</summary>
    public static double Back(double x, double from, double to, double width) => from + (Math.Clamp(x / Math.Max(1, width), 0, 1) * (to - from));

    /// <summary>Chooses the stretch between two times, kept within the whole.</summary>
    public void Choose(double from, double to)
    {
        (double, double) chosen = (Math.Clamp(Math.Min(from, to), Start, End), Math.Clamp(Math.Max(from, to), Start, End));
        if (Chosen != chosen)
        {
            Chosen = chosen;
            ChoiceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Chooses nothing again.</summary>
    public void ClearChoice()
    {
        if (Chosen is not null)
        {
            Chosen = null;
            ChoiceChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Shows the stretch <paramref name="zoom"/> times narrower than the whole, <paramref name="about"/> staying
    /// where it stands across the plot, kept within the whole and no narrower than <see cref="LeastSpan"/>.</summary>
    public void ZoomAbout(double zoom, double about)
    {
        double whole = End - Start;
        if (whole <= 0)
        {
            return;
        }
        double span = Math.Clamp(whole / Math.Max(1, zoom), Math.Min(whole, LeastSpan), whole);
        double share = To > From ? Math.Clamp((about - From) / (To - From), 0, 1) : 0.5;
        Show(about - (share * span), span);
    }

    public void ZoomIn() => ZoomAbout(Zoom * ZoomStep, Middle());

    public void ZoomOut() => ZoomAbout(Zoom / ZoomStep, Middle());

    /// <summary>The whole shown again.</summary>
    public void ActualSize() => Show(Start, End - Start);

    /// <inheritdoc cref="ActualSize"/>
    public void Fit() => ActualSize();

    /// <summary>A turn of the wheel over a plot <paramref name="width"/> wide, the pointer <paramref name="x"/> across it: with
    /// the command key it zooms about the pointer, else it pans the stretch shown as far as WheelSteps moves rows, a turn
    /// up or left earlier, and while the whole is shown leaves an upward or downward turn to what holds the timeline.
    /// Whether it took the turn.</summary>
    public bool Wheel(PointerWheelEventArgs e, double x, double width)
    {
        if (WheelZoom.Zooms(e))
        {
            Stepped(wheel.Turned(e), x, width);
            return true;
        }
        Vector rows = WheelSteps.Rows(e, new Size(ListRow.Height, ListRow.Height), Math.Max(1, width / ListRow.Height));
        double moved = rows.X + (Zoom > 1 ? rows.Y : 0);
        if (moved == 0)
        {
            return false;
        }
        Show(From - (moved * ListRow.Height / Math.Max(1, width) * (To - From)), To - From);
        return true;
    }

    /// <summary>A pinch's step over a plot <paramref name="width"/> wide, zooming about the pointer <paramref name="x"/> across it.</summary>
    public void Pinch(PointerDeltaEventArgs e, double x, double width) => Stepped(wheel.Pinched(e), x, width);

    /// <summary>What a key means on a timeline: Left and Right a step back or on, Home and End to the first or the last,
    /// each with Shift held reaching on from where the stretch chosen began; null for any other key.</summary>
    public static TimeKey? KeyOf(KeyEventArgs e)
    {
        if ((e.KeyModifiers & ~KeyModifiers.Shift) != KeyModifiers.None)
        {
            return null;
        }
        TimeStep? step = e.Key switch
        {
            Key.Left => TimeStep.Back,
            Key.Right => TimeStep.On,
            Key.Home => TimeStep.First,
            Key.End => TimeStep.Last,
            _ => null,
        };
        return step is TimeStep by ? new TimeKey(by, e.KeyModifiers.HasFlag(KeyModifiers.Shift)) : null;
    }

    /// <summary>The time a key's step leaves the keys at, from <paramref name="at"/>: a fiftieth of the stretch shown back or
    /// on, or the stretch shown's first or last time, kept within the whole.</summary>
    public double Step(double at, TimeStep step) => step switch
    {
        TimeStep.Back => Math.Max(Start, at - ((To - From) / 50)),
        TimeStep.On => Math.Min(End, at + ((To - From) / 50)),
        TimeStep.First => From,
        _ => To,
    };

    /// <summary>Brings a time into the stretch shown, moving the stretch no more than it must.</summary>
    public void Reveal(double time)
    {
        if (time < From)
        {
            Show(time, To - From);
        }
        else if (time > To)
        {
            Show(time - (To - From), To - From);
        }
    }

    /// <summary>Draws the ticks along a plot <paramref name="width"/> wide from <paramref name="left"/>: a short line down
    /// from <paramref name="y"/> at each round step of the stretch shown, its time from the start in the unit's words after
    /// it unless they would run past <paramref name="end"/>, in <paramref name="face"/> at <paramref name="size"/> and
    /// <paramref name="brush"/>, laid out once for the stretch, the width, the language, the face and the colour.</summary>
    public void DrawTicks(DrawingContext context, IPen line, IBrush brush, Typeface face, double size, double left, double y, double width, double end)
    {
        if (To <= From || width <= 0)
        {
            return;
        }
        if (ticksLaid != (From, To, width, UiLanguage.InForce, face, brush, size))
        {
            Lay(face, brush, size, width);
        }
        foreach (Tick tick in ticks)
        {
            double x = left + X(tick.At, width);
            context.DrawLine(line, new Point(x, y), new Point(x, y + 3));
            if (x + 2 + tick.Text.Width > end)
            {
                continue;
            }
            if (tick.Run is { } run)
            {
                using (context.PushTransform(Matrix.CreateTranslation(x + 2, y + 1)))
                {
                    context.DrawGlyphRun(brush, run);
                }
            }
            else
            {
                tick.Text.Draw(context, new Point(x + 2, y + 1));
            }
        }
    }

    /// <summary>Lets go of the ticks' words, to be laid out again at the next draw.</summary>
    public void Restyle()
    {
        Forget();
        ticksLaid = default;
    }

    /// <summary>The ticks of the stretch shown: from the first round step in it to its end, each said from the start.</summary>
    private void Lay(Typeface face, IBrush brush, double size, double width)
    {
        Forget();
        ticksLaid = (From, To, width, UiLanguage.InForce, face, brush, size);
        double step = Round((To - From) / TicksAcross);
        for (double at = Math.Ceiling(((From - Start) / step) - 1e-9) * step; Start + at <= To + (step * 1e-9); at += step)
        {
            TextLayout text = Labels.Of(Unit(at).Shown, face, size, brush, null);
            ticks.Add(new Tick(Start + at, text, Labels.Run(text)));
        }
    }

    private void Forget()
    {
        foreach (Tick tick in ticks)
        {
            tick.Run?.Dispose();
            tick.Text.Dispose();
        }
        ticks.Clear();
    }

    /// <summary>A round step: 1, 2 or 5 times a power of ten.</summary>
    private static double Round(double rough)
    {
        double power = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(rough, 0.001))));
        double unit = rough / power;
        return (unit < 1.5 ? 1 : unit < 3.5 ? 2 : unit < 7.5 ? 5 : 10) * power;
    }

    /// <summary>Zooms in or out by <paramref name="steps"/> about the pointer <paramref name="x"/> across a plot <paramref name="width"/> wide.</summary>
    private void Stepped(int steps, double x, double width)
    {
        if (steps != 0)
        {
            ZoomAbout(Zoom * Math.Pow(ZoomStep, steps), TimeAt(x, width));
        }
    }

    /// <summary>The time a zoom's key keeps in its place: where the keys stand while shown, else the stretch shown's middle.</summary>
    private double Middle() => KeysAt is double at && at >= From && at <= To ? at : (From + To) / 2;

    /// <summary>Shows <paramref name="span"/> from <paramref name="from"/>, kept within the whole: the whole itself, exactly,
    /// where the span reaches it.</summary>
    private void Show(double from, double span)
    {
        (double, double) shown = span >= End - Start ? (Start, End) : (Math.Clamp(from, Start, End - span), Math.Min(End, Math.Clamp(from, Start, End - span) + span));
        if (shown == (From, To))
        {
            return;
        }
        (From, To) = shown;
        Zoomed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A tick: its time, its words, and their glyphs as one run where they can be.</summary>
    private sealed record Tick(double At, TextLayout Text, GlyphRun? Run);
}

/// <summary>A step a key takes along a timeline.</summary>
public enum TimeStep
{
    Back,
    On,
    First,
    Last,
}

/// <summary>A key's step along a timeline, and whether it reaches the stretch chosen on to where it leaves the keys (Shift held).</summary>
public readonly record struct TimeKey(TimeStep Step, bool Extends);
