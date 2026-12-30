using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A thread's caret: in which window, how large and where, and whether it shows now, as it goes on and off while it stands. It is laid over a
/// window's picture as that is shown, never drawn into what the program sees.</summary>
internal sealed class Caret
{
    /// <summary>How long it shows and how long it doesn't, in milliseconds.</summary>
    public const int Blink = 530;

    private int width;
    private int height;
    private int hidden;
    private long since;
    private bool isOff;

    /// <summary>What it goes on and off by.</summary>
    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public Window? Window { get; private set; }

    /// <summary>Its corner, in its window's client area.</summary>
    public Point At { get; private set; }

    private bool IsShown => Window is { Destroyed: false } && hidden == 0;

    /// <summary>Its place on its top window, in units; none where it isn't shown.</summary>
    public Rect? Place => IsShown ? Stands : null;

    /// <summary>The same whether or not it shows now, which is where one types: a box puts its caret in place before it shows it.</summary>
    private Rect? Stands => Window is { Destroyed: false, IsShown: true } window
        ? new Rect(0, 0, width, height).Offset(window.PixelCorner.X + window.Client.Left + At.X, window.PixelCorner.Y + window.Client.Top + At.Y) : null;

    /// <summary>A window has it from now on, hidden until it is asked to show.</summary>
    public void Make(Window window, int across, int down)
    {
        End();
        (Window, width, height, hidden, At) = (window, Math.Max(1, across), Math.Max(1, down), 1, default);
    }

    public void End()
    {
        if (Window is { } before)
        {
            Window = null;
            Changed(before);
            Shown.CaretWent(before, null);
        }
    }

    public void Put(Point at)
    {
        At = at;
        Again();
    }

    /// <summary>Shown as many times as it was hidden, it shows.</summary>
    public void Show(bool shows)
    {
        hidden = Math.Max(0, hidden + (shows ? -1 : 1));
        Again();
    }

    /// <summary>It shows from now on for its time: where it went, a person looks for it.</summary>
    private void Again()
    {
        (since, isOff) = (Clock.GetTimestamp(), false);
        if (Window is { } window)
        {
            Changed(window);
            Shown.CaretWent(window, Stands);
        }
    }

    /// <summary>Whether what is typed in a window may be composed has changed: the system is told anew where a person types.</summary>
    public void Tell(Window window)
    {
        if (Window == window)
        {
            Shown.CaretWent(window, Stands);
        }
    }

    private static void Changed(Window window)
    {
        if (!window.Destroyed && window.Top.Pixels is { } pixels)
        {
            pixels.IsDrawnOn = true;
        }
    }

    /// <summary>The picture it is seen on; none where nobody sees it, as its window is hidden, made small or not drawn yet.</summary>
    private Surface? Seen => WindowSystem.It is not null && Place is not null && Window!.Top is { Pixels: { } pixels } top && !top.Has(Style.Minimize) ? pixels : null;

    /// <summary>How long until it goes on or off, in milliseconds; none where nobody sees it, or its thread would never rest.</summary>
    public int? Due => Seen is not null ? (int)Math.Max(0, Blink - Clock.GetElapsedTime(since).TotalMilliseconds) : null;

    /// <summary>Goes on or off once its time has come.</summary>
    public void Look()
    {
        if (Due == 0 && Seen is { } pixels)
        {
            (since, isOff, pixels.HasBlinked) = (Clock.GetTimestamp(), !isOff, true);
        }
    }

    /// <summary>Its part of a top window's picture, whether it is on or off; empty where it isn't on that.</summary>
    public SKRectI PartOf(Window top, SKBitmap picture, float scale)
    {
        if (Window?.Top != top || Place is not { } place || Window is not { } window)
        {
            return SKRectI.Empty;
        }
        SKRectI seen = SKRectI.Intersect(Scaled(place), picture.Info.Rect);
        // A box scrolled out of the panel that holds it is seen no more, and its caret neither.
        for (Window? each = window; each is not null; each = each.Parent)
        {
            seen = SKRectI.Intersect(seen, Scaled(each.Client.Offset(each.PixelCorner.X, each.PixelCorner.Y)));
        }
        return seen;

        SKRectI Scaled(Rect area) => SKRectI.Round(new SKRect(area.Left * scale, area.Top * scale, area.Right * scale, area.Bottom * scale));
    }

    /// <summary>Turns the colors where it stands on a top window's picture into their opposites, and done again back into themselves.</summary>
    public void Lay(Window top, SKBitmap picture, float scale)
    {
        SKRectI pixels = isOff ? SKRectI.Empty : PartOf(top, picture, scale);
        for (int y = pixels.Top; y < pixels.Bottom; y++)
        {
            for (int x = pixels.Left; x < pixels.Right; x++)
            {
                SKColor color = picture.GetPixel(x, y);
                picture.SetPixel(x, y, new SKColor((byte)~color.Red, (byte)~color.Green, (byte)~color.Blue, color.Alpha));
            }
        }
    }
}
