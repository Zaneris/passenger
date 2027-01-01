using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A track bar: its channel, its thumb at its value, its ticks.</summary>
internal sealed unsafe partial class TrackBar(Window window) : SystemControl(window)
{
    /// <summary>Its styles (TBS_): a tick every so many, one that stands, ticks at its other side or at both or none.</summary>
    private const uint AutoTicks = 0x1, Upright = 0x2, TicksBefore = 0x4, TicksBoth = 0x8, NoTicks = 0x10;

    private const int MostWide = 11, PointedLong = 19, Channel = 4, TickLength = 3, ThumbTop = 2, TickGap = 1, BoxTop = 10, BoxLong = 22;

    private const uint Groove = 0xFFE7EAEA, GrooveEdge = 0xFFD6D6D6, Thumb = 0xFF0078D7, OffThumb = 0xFFCCCCCC, TickColor = 0xFFC4C4C4;

    private readonly SortedSet<int> set = [];
    private int least;
    private int most = 100;
    private int at;
    private int every = 1;
    private int line = 1;
    private int? page;

    public int Percent => SystemSays.Percent(least, most, at);

    private bool IsUpright => Window.Has(Upright);

    private int Length => IsUpright ? Client.Height : Client.Width;

    /// <summary>Its ticks within its range, where they are its program's own; those at its ends always are.</summary>
    private IEnumerable<int> Set => set.Where(tick => tick > least && tick < most);

    /// <summary>How many it has of itself within its range, one every so many.</summary>
    private long Count(long every) => Math.Max(0, ((long)most - least - 1) / every);

    /// <summary>One of its own, by its number; null where it has fewer.</summary>
    private int? Every(nint number, int every) => number >= 0 && number < Count(every) ? (int)(least + ((number + 1) * (long)every)) : null;

    /// <summary>Where its ticks are to be drawn, each place once or a few times however many ticks stand there, as a film's milliseconds do.</summary>
    private IEnumerable<int> TickPlaces()
    {
        if (!Window.Has(AutoTicks))
        {
            foreach (int tick in Set)
            {
                yield return PlaceOf(tick);
            }
            yield break;
        }
        int first = PlaceOf(least), span = PlaceOf(most) - first;
        for (long tick = (long)least + every; tick < most;)
        {
            int place = PlaceOf((int)tick);
            yield return place;
            // On to the last tick before the next place begins, at least by one.
            long next = span <= 0 ? most : least + (long)((place - first + 0.5) * ((double)most - least) / span);
            tick = Math.Max(tick + every, least + ((next - least) / every * every));
        }
    }

    /// <summary>Where a value is along the channel: the middle of the thumb there.</summary>
    private int PlaceOf(int value)
    {
        int first = Inset + (ThumbWide / 2), span = Length - (2 * first) - 1;
        return first + (most <= least ? 0 : (int)Math.Round(span * ((double)value - least) / ((double)most - least), MidpointRounding.AwayFromZero));
    }

    /// <summary>The room before the thumb across: more where ticks stand there.</summary>
    private int Before => Window.Has(TicksBoth) || Window.Has(TicksBefore) ? BoxTop : ThumbTop;

    /// <summary>How long the thumb is across: longer where it points at neither side, and shorter where the bar is too low for it and its ticks.</summary>
    private int ThumbLong
    {
        get
        {
            const int BesideBoth = 6, BesideNone = 4, BesideOne = 7, Least = 3;
            int across = IsUpright ? Client.Width : Client.Height;
            return Window.Has(TicksBoth) ? (across >= BoxLong ? BoxLong : Math.Max(Least, across - BesideBoth)) : Math.Clamp(across - (Window.Has(NoTicks) ? BesideNone : BesideOne), Least, PointedLong);
        }
    }

    /// <summary>How wide it is, a shorter one less so.</summary>
    private int ThumbWide => ThumbLong * MostWide / (Window.Has(TicksBoth) ? BoxLong : PointedLong);

    /// <summary>The room before the channel and behind it: half the thumb and a little.</summary>
    private int Inset => ((ThumbWide + 1) / 2) + 2;

    /// <summary>Where the channel lies across, in the thumb's middle, and lower with ticks before it.</summary>
    private int ChannelTop => Before + ((ThumbLong - Channel) / 2) - 1 + (Window.Has(TicksBoth) ? 1 : Window.Has(TicksBefore) ? 2 : 0);

    /// <summary>The channel, as one that lies: a pixel shorter where the thumb has no middle one.</summary>
    private Rect ChannelPlace => new(Inset, ChannelTop, Length - Inset - (1 - (ThumbWide % 2)), ChannelTop + Channel);

    /// <summary>A box along the channel, turned where it stands.</summary>
    private Rect Turned(int from, int to, int top, int bottom) => IsUpright ? new Rect(top, from, bottom, to) : new Rect(from, top, to, bottom);

    private Rect ThumbPlace => Turned(PlaceOf(at) - (ThumbWide / 2), PlaceOf(at) - (ThumbWide / 2) + ThumbWide, Before, Before + ThumbLong);

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Common.TrackGetPos:
                return at;
            case Common.TrackSetPos:
                at = Math.Clamp((int)l, least, Math.Max(least, most));
                Repaint();
                return 0;
            case Common.TrackGetLeast:
                return least;
            case Common.TrackGetMost:
                return most;
            case Common.TrackGetPage:
                return Page;
            case Common.TrackGetLine:
                return line;
            case Common.TrackGetTick:
                // One that ticks every so many has all of them as its ticks, those between not shown.
                return (Window.Has(AutoTicks) ? Every(w, 1) : Set.Skip((int)w).Select(tick => (int?)tick).FirstOrDefault()) ?? -1;
            case Common.TrackSetRange:
                (least, most) = ((short)l, (short)(l >> 16));
                at = Math.Clamp(at, least, Math.Max(least, most));
                Repaint();
                return 0;
            case Common.TrackSetLeast or Common.TrackSetMost:
                (least, most) = message == Common.TrackSetLeast ? ((int)l, most) : (least, (int)l);
                at = Math.Clamp(at, least, Math.Max(least, most));
                Repaint();
                return 0;
            case Common.TrackSetTick:
                set.Add((int)l);
                Repaint();
                return 1;
            case Common.TrackClearTicks:
                set.Clear();
                Repaint();
                return 0;
            case Common.TrackSetTickEvery:
                every = Math.Max(1, (int)w);
                Repaint();
                return 0;
            case Common.TrackGetTicks:
                return Window.Has(NoTicks) ? 0 : (nint)(Window.Has(AutoTicks) ? Count(every) : Set.Count()) + 2;
            case Common.TrackGetTickAt:
                return (Window.Has(AutoTicks) ? Every(w, every) : Set.Skip((int)w).Select(tick => (int?)tick).FirstOrDefault()) is int standing ? PlaceOf(standing) : -1;
            case Common.TrackGetThumb:
                *(Rect*)l = ThumbPlace;
                return 0;
            case Common.TrackGetChannel:
                // Told as one that lies, whichever way it stands.
                *(Rect*)l = ChannelPlace;
                return 0;
            case Common.TrackSetLine:
                (int lineBefore, line) = (line, Math.Max(0, (int)l));
                return lineBefore;
            case Common.TrackSetPage:
                int pageBefore = Page;
                page = Math.Max(0, (int)l);
                return pageBefore;
            case Common.TrackSetBuddy:
                return 0;
            default:
                return Used(message, w, l);
        }
    }

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.ButtonFace));
        Rect channel = ChannelPlace;
        context.Draw(canvas =>
        {
            Shapes.Box(canvas, Turned(channel.Left, channel.Right, channel.Top, channel.Bottom), Groove, GrooveEdge);
            if (!Window.Has(NoTicks))
            {
                foreach (int place in TickPlaces().Append(PlaceOf(least)).Append(PlaceOf(most)))
                {
                    DrawTick(canvas, place);
                }
            }
            DrawThumb(canvas);
        });
        if (MarksFocus)
        {
            // One dot wide where all others are two.
            context.Draw(canvas => Shapes.Dotted(canvas, Client));
        }
    }

    private void DrawTick(SKCanvas canvas, int place)
    {
        if (Window.Has(TicksBoth) || Window.Has(TicksBefore))
        {
            Shapes.Box(canvas, Turned(place, place + 1, Before - TickGap - TickLength - 1, Before - TickGap - 1), TickColor);
        }
        if (Window.Has(TicksBoth) || !Window.Has(TicksBefore))
        {
            int from = Before + ThumbLong + TickGap + (Window.Has(TicksBoth) ? TickGap : 0);
            Shapes.Box(canvas, Turned(place, place + 1, from, from + TickLength), TickColor);
        }
    }

    /// <summary>The thumb: a box, with a point where its ticks stand at one side.</summary>
    private void DrawThumb(SKCanvas canvas)
    {
        const float Point = 5;
        SKRect place = ThumbPlace;
        uint color = Window.IsEnabled ? Thumb : OffThumb;
        if (Window.Has(TicksBoth) || Window.Has(NoTicks))
        {
            Shapes.Box(canvas, place, color);
            return;
        }
        bool before = Window.Has(TicksBefore);
        using SKPaint paint = new() { IsAntialias = true, Color = new SKColor(color) };
        using SKPathBuilder shape = new();
        SKPoint[] points = IsUpright
            ? [new(place.Left, place.Top), new(place.Right - Point, place.Top), new(place.Right, place.MidY), new(place.Right - Point, place.Bottom), new(place.Left, place.Bottom)]
            : [new(place.Left, place.Top), new(place.Right, place.Top), new(place.Right, place.Bottom - Point), new(place.MidX, place.Bottom), new(place.Left, place.Bottom - Point)];
        if (before)
        {
            points = [.. points.Select(point => IsUpright ? new SKPoint(place.Left + place.Right - point.X, point.Y) : new SKPoint(point.X, place.Top + place.Bottom - point.Y))];
        }
        shape.AddPoly(points, close: true);
        using SKPath path = shape.Detach();
        canvas.DrawPath(path, paint);
    }
}
