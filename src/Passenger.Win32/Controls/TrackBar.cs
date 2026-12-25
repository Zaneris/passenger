using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A track bar: its channel, its thumb at its value, its ticks.</summary>
internal sealed unsafe partial class TrackBar(Window window) : SystemControl(window)
{
    /// <summary>Its styles (TBS_): a tick every so many, one that stands, ticks at its other side or at both or none.</summary>
    private const uint AutoTicks = 0x1, Upright = 0x2, TicksBefore = 0x4, TicksBoth = 0x8, NoTicks = 0x10;

    private const int ThumbWide = 11, PointedLong = 19, Channel = 4, Inset = 8, TickLength = 3, ThumbTop = 2, TickGap = 1, BoxTop = 10, BoxLong = 21;

    private const uint Groove = 0xFFE7EAEA, GrooveEdge = 0xFFD6D6D6, Thumb = 0xFF0078D7, OffThumb = 0xFFCCCCCC, TickColor = 0xFFC4C4C4;

    private readonly SortedSet<int> set = [];
    private int least;
    private int most = 100;
    private int at;
    private int every = 1;
    private int line = 1;
    private int? page;

    private bool IsUpright => Window.Has(Upright);

    private int Length => IsUpright ? Client.Height : Client.Width;

    /// <summary>Its ticks within its range; those at its ends always are.</summary>
    private IEnumerable<int> Ticks => Window.Has(AutoTicks) ? Between().Where(tick => (tick - least) % every == 0) : set.Where(tick => tick > least && tick < most);

    private IEnumerable<int> Between() => Enumerable.Range(least + 1, Math.Max(0, most - least - 1));

    /// <summary>Where a value is along the channel: the middle of the thumb there.</summary>
    private int PlaceOf(int value)
    {
        const int First = Inset + (ThumbWide / 2);
        int span = Length - (2 * First) - 1;
        return First + (most <= least ? 0 : (int)MathF.Round(span * (value - least) / (float)(most - least), MidpointRounding.AwayFromZero));
    }

    /// <summary>The room before the thumb across: more where ticks stand there.</summary>
    private int Before => Window.Has(TicksBoth) || Window.Has(TicksBefore) ? BoxTop : ThumbTop;

    /// <summary>How long the thumb is across: longer where it points at neither side.</summary>
    private int ThumbLong => Window.Has(TicksBoth) ? BoxLong : PointedLong;

    /// <summary>A box along the channel, turned where it stands.</summary>
    private Rect Turned(int from, int to, int top, int bottom) => IsUpright ? new Rect(top, from, bottom, to) : new Rect(from, top, to, bottom);

    private Rect ThumbPlace => Turned(PlaceOf(at) - (ThumbWide / 2), PlaceOf(at) + (ThumbWide / 2) + 1, Before, Before + ThumbLong);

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
                return Window.Has(NoTicks) ? 0 : Ticks.Count() + 2;
            case Common.TrackGetTickAt:
                return Ticks.Skip((int)w).Select(tick => (int?)PlaceOf(tick)).FirstOrDefault() ?? -1;
            case Common.TrackGetThumb:
                *(Rect*)l = ThumbPlace;
                return 0;
            case Common.TrackGetChannel:
                // Told as one that lies, whichever way it stands.
                int top = Before + ((ThumbLong - Channel) / 2) - 1;
                *(Rect*)l = new Rect(Inset, top, Length - Inset, top + Channel);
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
        int top = Before + ((ThumbLong - Channel) / 2) - 1;
        context.Draw(canvas =>
        {
            Shapes.Box(canvas, Turned(Inset, Length - Inset, top, top + Channel), Groove, GrooveEdge);
            if (!Window.Has(NoTicks))
            {
                foreach (int tick in Ticks.Append(least).Append(most))
                {
                    DrawTick(canvas, PlaceOf(tick));
                }
            }
            DrawThumb(canvas);
        });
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
