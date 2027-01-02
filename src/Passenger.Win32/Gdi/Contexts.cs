using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>gdi32's device contexts: made, chosen into, saved, and what they are set to.</summary>
[Answers]
internal static unsafe class Contexts
{
    private const uint NoColor = 0xFFFFFFFF, GdiError = 0xFFFFFFFF;

    /// <summary>OBJ_, as GetObjectType and GetCurrentObject name an object's kind.</summary>
    private const uint PenKind = 1, BrushKind = 2, ContextKind = 3, PaletteKind = 5, FontKind = 6, BitmapKind = 7, RegionKind = 8, MemoryKind = 10;

    /// <summary>A COLORREF (red lowest) as a color, opaque.</summary>
    internal static SKColor ColorOf(uint reference) => new((byte)reference, (byte)(reference >> 8), (byte)(reference >> 16));

    internal static uint ReferenceOf(SKColor color) => (uint)(color.Red | (color.Green << 8) | (color.Blue << 16));

    public static nint CreateCompatibleDC(nint context) => DeviceContext.Add(new DeviceContext(Surface.Of(1, 1, 1, opaque: true), 0, 0, null) { IsMemory = true }).Handle;

    /// <summary>A screen's, or where a device is named that is no display, that printer's; zero where there is none.</summary>
    public static nint CreateDCW(char* driver, char* device, char* port, [HasText] nint mode) => device != null && new string(device) is var name && !name.StartsWith(@"\\.\DISPLAY", StringComparison.OrdinalIgnoreCase) ? PrintCalls.ContextOf(name, (PrintMode*)mode)
        : DeviceContext.Add(new DeviceContext(Surface.Of(1, 1, Screen.Scale, opaque: true), 0, 0, null)).Handle;

    public static nint CreateICW(char* driver, char* device, char* port, [HasText] nint mode) => CreateDCW(driver, device, port, mode);

    public static int DeleteDC(nint context)
    {
        // A document nobody ended is given up with its printer's context.
        DeviceContext.Of(context)?.Printing?.Dispose();
        Handles.Of<GdiBitmap>(DeviceContext.Of(context)?.State.Bitmap ?? 0)?.Settle();
        return DeviceContext.Of(context) is not null && Handles.Remove(context) ? 1 : 0;
    }

    public static nint GetStockObject(int index) => Stock.Of(index);

    public static int DeleteObject(nint handle)
    {
        if (Handles.Of<GdiObject>(handle) is not { } held)
        {
            return 0;
        }
        if (!held.IsStock)
        {
            Handles.Remove(handle);
        }
        return 1;
    }

    public static uint GetObjectType(nint handle) => Handles.Of<object>(handle) switch
    {
        GdiPen => PenKind, GdiBrush => BrushKind, DeviceContext { IsMemory: true } => MemoryKind, DeviceContext => ContextKind, GdiPalette => PaletteKind, GdiFont => FontKind, GdiBitmap => BitmapKind,
        GdiRegion => RegionKind, _ => 0,
    };

    public static nint GetCurrentObject(nint context, uint kind) => DeviceContext.Of(context) is { State: { } state } held ? kind switch
    {
        PenKind => state.Pen, BrushKind => state.Brush, FontKind => state.Font, BitmapKind => held.IsMemory && state.Bitmap == 0 ? Stock.Bitmap : state.Bitmap, _ => 0,
    } : 0;

    public static nint SelectObject(nint context, nint handle)
    {
        if (DeviceContext.Of(context) is not { State: { } state } held)
        {
            return 0;
        }
        nint before = 0;
        switch (Handles.Of<GdiObject>(handle))
        {
            case GdiPen:
                (before, state.Pen) = (state.Pen, handle);
                break;
            case GdiBrush:
                (before, state.Brush) = (state.Brush, handle);
                break;
            case GdiFont:
                (before, state.Font) = (state.Font, handle);
                break;
            case GdiBitmap bitmap when held.IsMemory:
                (before, state.Bitmap) = (state.Bitmap == 0 ? Stock.Bitmap : state.Bitmap, handle);
                Handles.Of<GdiBitmap>(before)?.Settle();
                held.Surface = bitmap.Surface;
                break;
            case GdiRegion:
                before = Regions.SelectClipRgn(context, handle);
                break;
        }
        return before;
    }

    /// <summary>An object as its kind is described: a LOGFONT, a BITMAP, a LOGBRUSH, a LOGPEN.</summary>
    public static int GetObjectW(nint handle, int size, [HasText] void* into)
    {
        switch (Handles.Of<GdiObject>(handle))
        {
            case GdiFont font:
                FontDescribed described = font.Described;
                return Given(&described, sizeof(FontDescribed), size, into);
            case GdiBitmap bitmap:
                BitmapDescribed shape = new() { Width = bitmap.Surface.Width, Height = bitmap.Surface.Height, Stride = bitmap.Stride, Planes = 1, BitsPixel = (ushort)bitmap.BitCount, Bits = bitmap.Bits };
                return Given(&shape, sizeof(BitmapDescribed), size, into, whole: true);
            case GdiBrush brush:
                const uint Solid = 0, Hollow = 1, Hatched = 2, Pattern = 3;
                BrushDescribed brushed = new() { Style = brush.IsHollow ? Hollow : brush.IsHatch ? Hatched : brush.Pattern is not null ? Pattern : Solid, Color = brush.IsHollow ? 0 : ReferenceOf(brush.Color), Pattern = brush.Hatch ?? brush.PatternHandle };
                return Given(&brushed, sizeof(BrushDescribed), size, into) > 0 || into == null ? sizeof(BrushDescribed) : 0;
            case GdiPen pen:
                // Windows' own pens are as thin as can be, which it says as 0.
                PenDescribed drawn = new() { Style = (uint)pen.Style, Width = new Point(pen.IsStock ? 0 : pen.Width, 0), Color = ReferenceOf(pen.Color) };
                return Given(&drawn, sizeof(PenDescribed), size, into, whole: true);
            default:
                return 0;
        }
    }

    /// <summary>A description copied where there is room, all of it or none where it must be whole; its length where nowhere is
    /// given.</summary>
    private static int Given(void* from, int length, int room, void* into, bool whole = false)
    {
        if (into == null)
        {
            return length;
        }
        if (room <= 0 || (whole && room < length))
        {
            return 0;
        }
        int copied = Math.Min(room, length);
        Buffer.MemoryCopy(from, into, room, copied);
        return copied;
    }

    public static int SaveDC(nint context) => DeviceContext.Of(context)?.Save() ?? 0;

    public static int RestoreDC(nint context, int to) => DeviceContext.Of(context)?.Restore(to) == true ? 1 : 0;

    /// <summary>What the screen is and can do: 96 dots an inch, 32 bits a pixel, one plane.</summary>
    public static int GetDeviceCaps(nint context, int index)
    {
        const int Technology = 2, HorizontalSize = 4, VerticalSize = 6, HorizontalPixels = 8, VerticalPixels = 10, BitsPixel = 12, Planes = 14, Colors = 24, RasterCaps = 38, DotsAcross = 88, DotsDown = 90,
            Refresh = 116, DesktopHeight = 117, DesktopWidth = 118;
        const int RasterDisplay = 1, AllRaster = 0x7E99, Dots = 96, TenthsOfMillimeters = 254;
        if (DeviceContext.Of(context)?.Printing is { } printing)
        {
            return PrintCalls.CapsOf(printing, index);
        }
        return index switch
        {
            Technology => RasterDisplay,
            HorizontalSize => Screen.Width * TenthsOfMillimeters / Dots / 10,
            VerticalSize => Screen.Height * TenthsOfMillimeters / Dots / 10,
            HorizontalPixels or DesktopWidth => Screen.Width,
            VerticalPixels or DesktopHeight => Screen.Height,
            BitsPixel => 32,
            Planes => 1,
            Colors => -1,
            RasterCaps => AllRaster,
            DotsAcross or DotsDown => Dots,
            Refresh => 60,
            _ => 0,
        };
    }

    public static uint SetTextColor(nint context, uint color)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return NoColor;
        }
        uint before = ReferenceOf(state.TextColor);
        state.TextColor = ColorOf(color);
        return before;
    }

    public static uint GetTextColor(nint context) => DeviceContext.Of(context) is { } held ? ReferenceOf(held.State.TextColor) : NoColor;

    public static uint SetBkColor(nint context, uint color)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return NoColor;
        }
        uint before = ReferenceOf(state.BackColor);
        state.BackColor = ColorOf(color);
        return before;
    }

    public static uint GetBkColor(nint context) => DeviceContext.Of(context) is { } held ? ReferenceOf(held.State.BackColor) : NoColor;

    public static uint GetNearestColor(nint context, uint color) => DeviceContext.Of(context) is null ? NoColor : color & 0xFFFFFF;

    public static int SetBkMode(nint context, int mode)
    {
        if (DeviceContext.Of(context) is not { State: { } state } || mode is not (DeviceContextState.Transparent or DeviceContextState.Opaque))
        {
            return 0;
        }
        int before = state.BackMode;
        state.BackMode = mode;
        return before;
    }

    public static int GetBkMode(nint context) => DeviceContext.Of(context)?.State.BackMode ?? 0;

    public static uint SetTextAlign(nint context, uint align)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return GdiError;
        }
        uint before = state.Align;
        state.Align = align;
        return before;
    }

    public static uint GetTextAlign(nint context) => DeviceContext.Of(context)?.State.Align ?? GdiError;

    public static int SetROP2(nint context, int mode)
    {
        const int Most = 16;
        if (DeviceContext.Of(context) is not { State: { } state } || mode is < 1 or > Most)
        {
            return 0;
        }
        int before = state.MixMode;
        state.MixMode = mode;
        return before;
    }

    public static int GetROP2(nint context) => DeviceContext.Of(context)?.State.MixMode ?? 0;

    /// <summary>A pixel is a unit, the one mode kept: another asked for is refused, and said to the log.</summary>
    public static int SetMapMode(nint context, int mode)
    {
        if (DeviceContext.Of(context) is null)
        {
            return 0;
        }
        if (mode != DeviceContextState.TextMode)
        {
            Failures.Tell($"SetMapMode does not answer mode {mode}");
            return 0;
        }
        return DeviceContextState.TextMode;
    }

    public static int GetMapMode(nint context) => DeviceContext.Of(context) is null ? 0 : DeviceContextState.TextMode;

    public static int SetViewportOrgEx(nint context, int x, int y, Point* before)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return 0;
        }
        Give(before, state.Viewport);
        state.Viewport = new Point(x, y);
        return 1;
    }

    public static int OffsetViewportOrgEx(nint context, int x, int y, Point* before) =>
        DeviceContext.Of(context) is { State.Viewport: var at } ? SetViewportOrgEx(context, at.X + x, at.Y + y, before) : 0;

    public static int GetViewportOrgEx(nint context, Point* into) => Give(context, into, state => state.Viewport);

    public static int SetWindowOrgEx(nint context, int x, int y, Point* before)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return 0;
        }
        Give(before, state.WindowOrigin);
        state.WindowOrigin = new Point(x, y);
        return 1;
    }

    public static int GetWindowOrgEx(nint context, Point* into) => Give(context, into, state => state.WindowOrigin);

    public static int SetBrushOrgEx(nint context, int x, int y, Point* before)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return 0;
        }
        Give(before, state.BrushOrigin);
        state.BrushOrigin = new Point(x, y);
        return 1;
    }

    public static int GetBrushOrgEx(nint context, Point* into) => Give(context, into, state => state.BrushOrigin);

    private static int Give(nint context, Point* into, Func<DeviceContextState, Point> asked)
    {
        if (DeviceContext.Of(context) is not { } held || into == null)
        {
            return 0;
        }
        *into = asked(held.State);
        return 1;
    }

    private static void Give(Point* into, Point point)
    {
        if (into != null)
        {
            *into = point;
        }
    }

    /// <summary>The transform of a context that takes none: the identity (XFORM).</summary>
    public static int GetWorldTransform(nint context, float* matrix)
    {
        if (DeviceContext.Of(context) is null)
        {
            return 0;
        }
        (matrix[0], matrix[1], matrix[2], matrix[3], matrix[4], matrix[5]) = (1, 0, 0, 1, 0, 0);
        return 1;
    }

    public static int LPtoDP(nint context, Point* points, int count)
    {
        if (DeviceContext.Of(context) is not { State: { } state })
        {
            return 0;
        }
        for (int i = 0; i < count; i++)
        {
            points[i] = new Point(points[i].X + state.Viewport.X - state.WindowOrigin.X, points[i].Y + state.Viewport.Y - state.WindowOrigin.Y);
        }
        return 1;
    }

    public static nint CreateHalftonePalette(nint context) => Handles.Add(new GdiPalette());

    /// <summary>A screen of true colors keeps no palette: the stock one was there, whatever was chosen.</summary>
    public static nint SelectPalette(nint context, nint palette, int background)
    {
        const int DefaultPalette = 15;
        return DeviceContext.Of(context) is null || Handles.Of<GdiPalette>(palette) is null ? 0 : Stock.Of(DefaultPalette);
    }

    public static uint RealizePalette(nint context) => DeviceContext.Of(context) is null ? GdiError : 0;

    public static nint CreateFontIndirectW(FontDescribed* described) => described == null ? 0 : Handles.Add(new GdiFont(*described));

    /// <summary>CreateFontIndirect as a library names it with no letter, its text .NET's own there: the face's name in UTF-8.</summary>
    public static nint CreateFontIndirect(byte* described)
    {
        const int NameAt = 28;
        FontDescribed font = default;
        Buffer.MemoryCopy(described, &font, NameAt, NameAt);
        string name = Marshal.PtrToStringUTF8((nint)described + NameAt) ?? string.Empty;
        name.AsSpan(0, Math.Min(FontDescribed.NameLength - 1, name.Length)).CopyTo(new Span<char>(font.Name, FontDescribed.NameLength));
        return Handles.Add(new GdiFont(font));
    }

    public static nint CreateSolidBrush(uint color) => Handles.Add(new GdiBrush(ColorOf(color)));

    public static nint CreateBrushIndirect(uint* described)
    {
        const uint Solid = 0, Hollow = 1, Pattern = 3;
        switch (described[0])
        {
            case Solid:
                return CreateSolidBrush(described[1]);
            case Hollow:
                return Handles.Add(new GdiBrush(SKColors.Transparent) { IsHollow = true });
            case Pattern:
                return CreatePatternBrush(((nint*)described)[1]);
            default:
                Failures.Tell($"CreateBrushIndirect does not answer style {described[0]}");
                return 0;
        }
    }

    public static nint CreatePatternBrush(nint bitmap) =>
        Handles.Of<GdiBitmap>(bitmap) is { } pattern ? Handles.Add(new GdiBrush(SKColors.Black) { Pattern = pattern.Surface.Plain.Copy().Weighed(), PatternHandle = bitmap, IsOfTwo = pattern.BitCount == 1 }) : 0;

    public static nint CreatePen(int style, int width, uint color) => Handles.Add(new GdiPen(style, width, ColorOf(color)));
}
