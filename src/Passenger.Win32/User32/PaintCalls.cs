using SkiaSharp;

namespace Passenger.Win32;

/// <summary>user32's painting: what of a window is to be drawn again, and the device contexts it is drawn on.</summary>
[Answers]
internal static unsafe class PaintCalls
{
    /// <summary>The device context of a window, or the screen's for none: one drawing nowhere, as no screen is behind the windows.</summary>
    private static nint ContextOf(nint window, bool whole) => window == 0 ? Painter.ContextOf(Desk.Desktop, whole).Handle : Desk.Of(window) is { } held ? Painter.ContextOf(held, whole).Handle : 0;

    public static nint GetDC(nint window) => ContextOf(window, whole: false);

    public static nint GetWindowDC(nint window) => ContextOf(window, whole: true);

    public static nint GetDCEx(nint window, nint region, uint flags)
    {
        const uint Whole = 0x1, ButChildren = 0x8, Within = 0x80, Without = 0x40, ByStyle = 0x10000;
        // Over the windows in it too, unless it is to leave them out: so is a splitter's bar drawn as it is dragged.
        nint context = Desk.Of(window) is { } drawn ? Painter.ContextOf(drawn, (flags & Whole) != 0, sparesChildren: (flags & ByStyle) != 0 ? null : (flags & ButChildren) != 0).Handle : ContextOf(window, (flags & Whole) != 0);
        if ((flags & (Within | Without)) != 0 && Handles.Of<GdiRegion>(region) is { } given && DeviceContext.Of(context) is { Visible: { } visible } held)
        {
            using SKRegion moved = Painter.Moved(given.Region, held.X, held.Y);
            visible.Op(moved, (flags & Within) != 0 ? SKRegionOperation.Intersect : SKRegionOperation.Difference);
        }
        return context;
    }

    public static int ReleaseDC(nint window, nint context) => DeviceContext.Of(context) is not null && Handles.Remove(context) ? 1 : 0;

    public static nint WindowFromDC(nint context) => DeviceContext.Of(context)?.Window is { } window && window != Desk.Desktop ? window.Handle : 0;

    /// <summary>Begins to paint what waits of a window: its device context cut to that, its frame drawn and its ground erased first
    /// where they wait too.</summary>
    public static nint BeginPaint(nint handle, Painting* painting)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        if (window.FrameWaits)
        {
            window.FrameWaits = false;
            Desk.Send(window, Wm.NcPaint, 1);
        }
        using SKRegion update = window.Unpainted.Take(out bool erases);
        nint context = Painter.ContextOf(window, whole: false, update).Handle;
        *painting = new Painting { Context = context, Area = update.Bounds };
        if (erases)
        {
            painting->Erase = Desk.Send(window, Wm.EraseBackground, context) == 0 ? 1 : 0;
        }
        return context;
    }

    public static int EndPaint(nint window, Painting* painting)
    {
        Handles.Remove(painting->Context);
        return 1;
    }

    private static SKRegion? AreaOf(Rect* area) => area == null ? null : new SKRegion(*area);

    /// <summary>A window's area to be drawn again; every window's where none is named.</summary>
    public static int InvalidateRect(nint handle, Rect* area, int erase)
    {
        if (handle == 0)
        {
            foreach (Window top in Desk.Tops)
            {
                Painter.Invalidate(top, children: true, frame: true);
            }
            return 1;
        }
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        using SKRegion? asked = AreaOf(area);
        Painter.Invalidate(window, asked, erase != 0, children: !window.Has(Style.ClipChildren));
        return 1;
    }

    public static int InvalidateRgn(nint handle, nint region, int erase)
    {
        if (Desk.Of(handle) is { } window)
        {
            Painter.Invalidate(window, Handles.Of<GdiRegion>(region)?.Region, erase != 0, children: !window.Has(Style.ClipChildren));
        }
        return 1;
    }

    /// <summary>A window's area, or all of it, taken as drawn.</summary>
    public static int ValidateRect(nint handle, Rect* area)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        window.Unpainted.Leave(area == null ? null : *area);
        return 1;
    }

    public static int RedrawWindow(nint handle, Rect* area, nint region, uint flags)
    {
        const uint Invalidates = 0x1, Erases = 0x4, Validates = 0x8, NoChildren = 0x40, AllChildren = 0x80, Now = 0x100, Frame = 0x400;
        if ((handle == 0 ? Desk.Desktop : Desk.Of(handle)) is not { } window)
        {
            return 0;
        }
        if (window == Desk.Desktop)
        {
            return InvalidateRect(0, null, 1);
        }
        bool children = (flags & AllChildren) != 0 || ((flags & NoChildren) == 0 && !window.Has(Style.ClipChildren));
        if ((flags & Invalidates) != 0)
        {
            using SKRegion? asked = AreaOf(area);
            Painter.Invalidate(window, Handles.Of<GdiRegion>(region)?.Region ?? asked, (flags & Erases) != 0, children, (flags & Frame) != 0);
        }
        else if ((flags & Validates) != 0)
        {
            ValidateRect(handle, area);
        }
        if ((flags & Now) != 0)
        {
            Painter.PaintNow(window, (flags & NoChildren) == 0);
        }
        return 1;
    }

    public static int UpdateWindow(nint handle)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        Painter.PaintNow(window, children: true);
        return 1;
    }

    public static int GetUpdateRect(nint handle, Rect* area, int erase)
    {
        using SKRegion? waits = Desk.Of(handle)?.Unpainted.Copy();
        SKRectI bounds = waits?.Bounds ?? default;
        if (area != null)
        {
            *area = bounds;
        }
        return bounds.IsEmpty ? 0 : 1;
    }

    public static int GetUpdateRgn(nint handle, nint into, int erase)
    {
        if (Desk.Of(handle) is not { } window || Handles.Of<GdiRegion>(into) is not { } region)
        {
            return GdiRegion.Error;
        }
        region.Region = window.Unpainted.Copy() ?? new SKRegion();
        return GdiRegion.KindOf(region.Region);
    }

    /// <summary>A window's pixels drawn on another device context: all of it, or its client area alone.</summary>
    public static int PrintWindow(nint handle, nint context, uint flags)
    {
        const uint ClientOnly = 1;
        if (Desk.Of(handle) is not { } window || DeviceContext.Of(context) is not { } to)
        {
            return 0;
        }
        Desktop.Settle();
        Rect part = (flags & ClientOnly) != 0 ? window.Client : new Rect(0, 0, window.Bounds.Width, window.Bounds.Height);
        DeviceContext from = new(Painter.PixelsOf(window), 0, 0, null);
        Drawing.Copy(to, new Rect(0, 0, part.Width, part.Height), from, part.Offset(window.PixelCorner.X, window.PixelCorner.Y));
        return 1;
    }
}
