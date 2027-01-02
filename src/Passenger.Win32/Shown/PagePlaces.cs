using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The web pages shown over the program's windows, each where a child window of the program's is: looked at as its thread looks for a message, since that child
/// goes with whatever it stands in.</summary>
internal static class PagePlaces
{
    private sealed class Placed(Window window, ShownPage page)
    {
        public Window Window { get; } = window;
        public ShownPage Page { get; } = page;
        public (nint On, int Left, int Top, int Right, int Bottom, bool IsShown)? Now { get; set; }
        public SKRectI[]? Parts { get; set; }
    }

    private static readonly Lock Gate = new();
    private static Placed[] all = [];

    public static void Add(Window window, ShownPage page)
    {
        lock (Gate)
        {
            all = [.. all, new Placed(window, page)];
        }
    }

    public static void Remove(ShownPage page)
    {
        lock (Gate)
        {
            all = [.. all.Where(each => each.Page != page)];
        }
    }

    /// <summary>Tells each page of this thread's windows where it stands, where that is another place than before.</summary>
    public static void Look()
    {
        foreach (Placed each in all)
        {
            if (each.Window.Thread != Environment.CurrentManagedThreadId || each.Window.Destroyed)
            {
                continue;
            }
            Window top = each.Window.Top;
            Rect face = Shown.PlaceOf(top), place = each.Window.Client.Offset(each.Window.Corner.X - face.Left, each.Window.Corner.Y - face.Top);
            bool isShown = each.Window.IsShown && place is { Width: > 0, Height: > 0 };
            (nint, int, int, int, int, bool) now = (top.Handle, place.Left, place.Top, place.Right, place.Bottom, isShown);
            SKRectI[]? parts = isShown ? PartsOf(each.Window) : null;
            if (each.Now != now || parts is null != each.Parts is null || (parts is not null && !parts.SequenceEqual(each.Parts!)))
            {
                (each.Now, each.Parts) = (now, parts);
                each.Page.Place(top.Handle, place, isShown, parts is null ? null : [.. parts.Select(part => new Rect(part.Left, part.Top, part.Right, part.Bottom))]);
            }
        }
    }

    /// <summary>What of a window's client area a person sees, from its corner; null for all of it.</summary>
    private static SKRectI[]? PartsOf(Window window)
    {
        using SKRegion shows = Painter.Showing(window, whole: false, clipChildren: true);
        (int x, int y) = (window.PixelCorner.X + window.Client.Left, window.PixelCorner.Y + window.Client.Top);
        if (shows.IsRect && shows.Bounds == new SKRectI(x, y, x + window.Client.Width, y + window.Client.Height))
        {
            return null;
        }
        List<SKRectI> parts = [];
        using SKRegion.RectIterator each = shows.CreateRectIterator();
        while (each.Next(out SKRectI part))
        {
            parts.Add(new SKRectI(part.Left - x, part.Top - y, part.Right - x, part.Bottom - y));
        }
        return [.. parts];
    }
}
