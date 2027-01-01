using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What of the windows shows, and what waits to be painted.</summary>
internal static class Painter
{
    /// <summary>What of a window's client area, or of its whole, shows on its top window's pixels: within each window it stands
    /// in, less the siblings standing over it where its style cuts them out, and its own children where asked.</summary>
    public static SKRegion Showing(Window window, bool whole, bool clipChildren)
    {
        Point corner = window.PixelCorner;
        SKRegion region = new((whole ? new Rect(0, 0, window.Bounds.Width, window.Bounds.Height) : window.Client).Offset(corner.X, corner.Y));
        if ((window.Shape ?? ChildFrame.Outline(window)) is { } shape)
        {
            using SKRegion moved = Moved(shape, corner.X, corner.Y);
            region.Op(moved, SKRegionOperation.Intersect);
        }
        for (Window child = window; child.Parent is { } parent; child = parent)
        {
            (int x, int y) = (parent.PixelCorner.X + parent.Client.Left, parent.PixelCorner.Y + parent.Client.Top);
            region.Op(new Rect(x, y, x + parent.Client.Width, y + parent.Client.Height), SKRegionOperation.Intersect);
            if (child.Has(Style.ClipSiblings))
            {
                CutOut(region, parent.Children.TakeWhile(sibling => sibling != child), x, y);
            }
        }
        if (clipChildren)
        {
            CutOut(region, window.Children, corner.X + window.Client.Left, corner.Y + window.Client.Top);
        }
        return region;
    }

    private static void CutOut(SKRegion region, IEnumerable<Window> over, int x, int y)
    {
        foreach (Window window in over.Where(window => window.IsVisible && !window.HasExtended(ExtendedStyle.Transparent)))
        {
            if ((window.Shape ?? ChildFrame.Outline(window)) is { } shape)
            {
                using SKRegion moved = Moved(shape, x + window.Bounds.Left, y + window.Bounds.Top);
                region.Op(moved, SKRegionOperation.Difference);
            }
            else
            {
                region.Op(window.Bounds.Offset(x, y), SKRegionOperation.Difference);
            }
        }
    }

    public static SKRegion Moved(SKRegion region, int x, int y)
    {
        SKRegion moved = new(region);
        moved.Translate(x, y);
        return moved;
    }

    /// <summary>The pixels a window draws on: its top window's, sized as it is.</summary>
    public static Surface PixelsOf(Window window)
    {
        Window top = window.Top;
        int width = Math.Max(1, top.Bounds.Width);
        int height = Math.Max(1, top.Bounds.Height);
        if (top.Pixels is not { } held)
        {
            top.Pixels = Surface.Of(width, height, top.Scale, opaque: true);
        }
        else if (held.Width != width || held.Height != height)
        {
            held.Resize(width, height);
        }
        return top.Pixels;
    }

    /// <summary>A part of the screen in a device context of its own: all of it where the system gives that to any program, else the program's own windows where they stand,
    /// the front one last, over black.</summary>
    public static DeviceContext Screened(Rect part)
    {
        if (WindowSystem.It?.Screened(part) is var (pixels, scale))
        {
            return new DeviceContext(new Surface(pixels, scale, opaque: true), 0, 0, null);
        }
        Failures.Tell("a picture a program takes of the screen has its own windows alone, over black: what other programs show isn't in it");
        Window[] shown = [.. Desk.Tops.Where(top => top is { IsVisible: true, Pixels: not null } && !top.Has(Style.Minimize)).Reverse()];
        // What waits to be painted would be missing from it; another thread's windows are that one's to paint.
        Array.ForEach([.. shown.Where(top => top.Thread == Environment.CurrentManagedThreadId)], top => PaintNow(top, children: true));
        Surface all = Surface.Of(part.Width, part.Height, shown.Select(top => top.Scale).DefaultIfEmpty(1).Max(), opaque: true);
        all.Bitmap.Erase(SKColors.Black);
        DeviceContext onto = new(all, 0, 0, null);
        foreach (Window top in shown)
        {
            Rect whole = new(0, 0, top.Bounds.Width, top.Bounds.Height);
            Drawing.Copy(onto, whole.Offset(top.Bounds.Left - part.Left, top.Bounds.Top - part.Top), new DeviceContext(top.Pixels!, 0, 0, null), whole);
        }
        return onto;
    }

    /// <summary>A device context of a window's client area, or of its whole, its corner the origin: drawing only where the window
    /// shows, within a region of its own where one is given, and not on the windows in it, as it is styled or as is asked.</summary>
    public static DeviceContext ContextOf(Window window, bool whole, SKRegion? within = null, bool? sparesChildren = null)
    {
        if (window == Desk.Desktop)
        {
            return DeviceContext.Add(new DeviceContext(Surface.Of(1, 1, 1, opaque: true), 0, 0, null) { Window = window });
        }
        Point corner = whole ? window.PixelCorner : new Point(window.PixelCorner.X + window.Client.Left, window.PixelCorner.Y + window.Client.Top);
        SKRegion visible = window.IsShown ? Showing(window, whole, sparesChildren ?? window.Has(Style.ClipChildren)) : new SKRegion();
        if (within is not null)
        {
            using SKRegion moved = Moved(within, corner.X, corner.Y);
            visible.Op(moved, SKRegionOperation.Intersect);
        }
        return DeviceContext.Add(new DeviceContext(PixelsOf(window), corner.X, corner.Y, visible) { Window = window });
    }

    /// <summary>Marks part of a window's client area, or all of it, to be painted, and of the windows in it where asked; its frame
    /// too.</summary>
    public static void Invalidate(Window window, SKRegion? area = null, bool erase = true, bool children = false, bool frame = false)
    {
        if (!window.IsShown || window == Desk.Desktop)
        {
            return;
        }
        Rect client = new(0, 0, window.Client.Width, window.Client.Height);
        using SKRegion asked = area is null ? new SKRegion(client) : new SKRegion(area);
        asked.Op(client, SKRegionOperation.Intersect);
        if (!asked.IsEmpty)
        {
            window.Unpainted.Add(asked, erase);
        }
        window.FrameWaits |= frame;
        if (children)
        {
            foreach (Window child in Desk.ChildrenOf(window))
            {
                using SKRegion? part = area is null ? null : Moved(asked, -child.Bounds.Left - child.Client.Left, -child.Bounds.Top - child.Client.Top);
                Invalidate(child, part, erase: true, children, frame: part is null || part.Bounds.IntersectsWith(new SKRectI(-child.Client.Left, -child.Client.Top, child.Bounds.Width, child.Bounds.Height)));
            }
        }
        Desk.Queue(window.Thread).Wake();
    }

    /// <summary>The first window of a thread that waits to be painted, parents before what they hold and those in front before
    /// those behind, within one window where it is given. A frame that waits is drawn on the way.</summary>
    public static Window? Waiting(int thread, Window? within)
    {
        foreach (Window top in within is null ? Desk.Tops.Where(window => window.Thread == thread) : [within])
        {
            if (Within(top) is { } found)
            {
                return found;
            }
        }
        return null;

        static Window? Within(Window window)
        {
            if (!window.IsShown)
            {
                return null;
            }
            if (!window.Unpainted.IsEmpty)
            {
                return window;
            }
            DrawFrame(window);
            return window.Children.ToArray().Select(Within).FirstOrDefault(found => found is not null);
        }
    }

    private static void DrawFrame(Window window)
    {
        if (window.FrameWaits)
        {
            window.FrameWaits = false;
            Desk.Send(window, Wm.NcPaint, 1);
        }
    }

    /// <summary>Erases the ground of what waits of a window without waiting for it to be painted, its frame drawn first where asked.</summary>
    public static void EraseNow(Window window, bool frame)
    {
        if (frame)
        {
            DrawFrame(window);
        }
        using SKRegion? erased = window.Unpainted.TakeErased();
        if (erased is not null)
        {
            nint context = ContextOf(window, whole: false, erased).Handle;
            if (Desk.Send(window, Wm.EraseBackground, context) == 0)
            {
                window.Unpainted.EraseLater();
            }
            Handles.Remove(context);
        }
    }

    /// <summary>Paints what waits of a window at once, and of the windows in it where asked (UpdateWindow, RDW_UPDATENOW).</summary>
    public static void PaintNow(Window window, bool children)
    {
        if (!window.IsShown)
        {
            return;
        }
        if (window.Unpainted.IsEmpty)
        {
            DrawFrame(window);
        }
        else
        {
            int before = window.Unpainted.Emptied;
            Desk.Send(window, Wm.Paint);
            // A procedure that paints nothing of it is not asked for ever.
            if (window.Unpainted.Emptied == before)
            {
                window.Unpainted.Leave();
            }
        }
        if (children)
        {
            foreach (Window child in window.Children.ToArray())
            {
                PaintNow(child, children);
            }
        }
        Shown.DrawMine(atOnce: false);
    }
}
