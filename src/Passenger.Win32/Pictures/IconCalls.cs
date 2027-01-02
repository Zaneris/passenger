using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Icons and cursors: read from a program's resources, the system's own drawn, copied, taken apart.</summary>
[Answers]
internal static unsafe class IconCalls
{
    /// <summary>The system's icons by their numbers (IDI_), and a large one's size.</summary>
    private const nint Application = 32512, Hand = 32513, Question = 32514, Exclamation = 32515, Asterisk = 32516, Shield = 32518;

    /// <summary>One of them as the layer's own dialogs show it.</summary>
    internal static GdiIcon OfSystem(nint name) => Shown.GetOrAdd(name, static each => new GdiIcon(Drawn(each)));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<nint, GdiIcon> Shown = new();

    /// <summary>Their names there; the last three are shields of a task dialog's alone: all is well, refused, and take care.</summary>
    internal const nint ErrorName = Hand, WarningName = Exclamation, InformationName = Asterisk, ShieldName = Shield, WellName = -1, RefusedName = -2, CareName = -3;

    private const int Large = 32;

    [StructLayout(LayoutKind.Sequential)]
    internal struct IconDescribed
    {
        public int IsIcon;
        public int X, Y;
        public nint Mask, Color;
    }

    private static GdiIcon? Of(nint icon) => Handles.Of<GdiIcon>(icon);

    public static nint CreateIconFromResourceEx(byte* bits, uint size, int icon, uint version, int width, int height, uint flags)
    {
        const int SpotSize = 4;
        ReadOnlySpan<byte> data = new(bits, (int)size);
        (int x, int y) = icon != 0 || data.Length < SpotSize ? (-1, -1) : (((ushort*)bits)[0], ((ushort*)bits)[1]);
        return GdiIcon.FromBits(icon != 0 ? data : data[Math.Min(SpotSize, data.Length)..]) is var (picture, colors) ? Handles.Add(new GdiIcon(picture, x, y, colors).At(width, height)) : 0;
    }

    /// <summary>One of the system's icons; a program's own is in its file, which is not read.</summary>
    public static nint LoadIconW(nint instance, nint name) => instance == 0 ? Handles.Add(new GdiIcon(Drawn(name))) : 0;

    /// <summary>The shapes the system's icons have: a disc or a triangle of their meaning's color with its mark, a window, a shield.</summary>
    private static SKBitmap Drawn(nint which)
    {
        const uint Red = 0xFFC42B1C, Amber = 0xFFF7B900, Blue = 0xFF0067C0, White = 0xFFFFFFFF, Black = 0xFF000000;
        SKBitmap picture = GdiIcon.Blank(Large, Large);
        using SKCanvas canvas = new(picture);
        using SKPaint paint = new() { IsAntialias = true, Color = new SKColor(which switch { Hand => Red, Exclamation => Amber, _ => Blue }) };
        using SKPaint mark = new() { IsAntialias = true, Color = new SKColor(which == Exclamation ? Black : White), Style = SKPaintStyle.Stroke, StrokeWidth = 3, StrokeCap = SKStrokeCap.Round };
        switch (which)
        {
            case Hand:
                canvas.DrawCircle(16, 16, 14, paint);
                canvas.DrawLine(11, 11, 21, 21, mark);
                canvas.DrawLine(21, 11, 11, 21, mark);
                break;
            case Exclamation:
                using (SKPathBuilder shape = new())
                {
                    shape.AddPoly([new(16, 3), new(30, 28), new(2, 28)], close: true);
                    using SKPath triangle = shape.Detach();
                    canvas.DrawPath(triangle, paint);
                }
                canvas.DrawLine(16, 12, 16, 19, mark);
                canvas.DrawPoint(16, 24, mark);
                break;
            case Asterisk:
                canvas.DrawCircle(16, 16, 14, paint);
                canvas.DrawPoint(16, 9, mark);
                canvas.DrawLine(16, 15, 16, 23, mark);
                break;
            case Question:
                canvas.DrawCircle(16, 16, 14, paint);
                canvas.DrawArc(new SKRect(11.5f, 7.5f, 20.5f, 16.5f), 180, 225, useCenter: false, mark);
                canvas.DrawLine(16, 17, 16, 18.5f, mark);
                canvas.DrawPoint(16, 24, mark);
                break;
            case WellName or RefusedName or CareName:
                DrawShield(which);
                break;
            case Shield:
                using (SKPath shield = Shielded())
                {
                    canvas.DrawPath(shield, paint);
                    paint.Color = new SKColor(Amber);
                    canvas.ClipRect(new SKRect(16, 0, Large, 14));
                    canvas.DrawPath(shield, paint);
                }
                break;
            default:
                canvas.DrawRect(new SKRect(3, 5, 29, 27), paint);
                paint.Color = SKColors.White;
                canvas.DrawRect(new SKRect(5, 11, 27, 25), paint);
                break;
        }
        return picture;

        static SKPath Shielded()
        {
            using SKPathBuilder shape = new();
            shape.AddPoly([new(16, 2), new(28, 6), new(27, 18), new(16, 30), new(5, 18), new(4, 6)], close: true);
            return shape.Detach();
        }

        void DrawShield(nint sign)
        {
            // Each stands on a ground of its own color: its rim and its mark are what tells it from that.
            const uint Well = 0xFF0B4F0B, Refused = 0xFF6B0000, Care = 0xFFFFE34D;
            using SKPath shield = Shielded();
            paint.Color = new SKColor(sign switch { WellName => Well, RefusedName => Refused, _ => Care });
            canvas.DrawPath(shield, paint);
            mark.Color = sign == CareName ? SKColors.Black : SKColors.White;
            mark.StrokeWidth = 2;
            canvas.DrawPath(shield, mark);
            mark.StrokeWidth = 3;
            SKPoint[] lines = sign switch
            {
                WellName => [new(11, 15), new(14.5f, 18.5f), new(14.5f, 18.5f), new(21, 11.5f)], RefusedName => [new(12, 11), new(20, 19), new(20, 11), new(12, 19)], _ => [new(16, 9), new(16, 16), new(16, 21), new(16, 21)],
            };
            canvas.DrawPoints(SKPointMode.Lines, lines, mark);
        }
    }

    public static int GetIconInfo(nint icon, IconDescribed* into)
    {
        if (Of(icon) is not { } held)
        {
            return 0;
        }
        *into = new IconDescribed
        {
            IsIcon = held.IsIcon ? 1 : 0, X = held.Spot.X, Y = held.Spot.Y, Mask = Handles.Add(new GdiBitmap(MaskOf(held.Picture)) { BitCount = 1 }), Color = Handles.Add(new GdiBitmap(new Surface(held.Picture.Copy())).With(held.Colors)),
        };
        return 1;
    }

    /// <summary>White where a picture shows nothing, black where it does.</summary>
    internal static Surface MaskOf(SKBitmap picture)
    {
        Surface mask = Surface.Of(picture.Width, picture.Height, 1, opaque: true);
        uint[] colors = PixelRows.Part(picture, 0, 0, picture.Width, picture.Height);
        PixelRows.Fill(mask.Bitmap, (y, pixels) =>
        {
            for (int x = 0; x < pixels.Length; x++)
            {
                pixels[x] = colors[(y * pixels.Length) + x] >> 24 == 0 ? 0xFFFFFFFF : 0xFF000000;
            }
        });
        return mask;
    }

    public static nint CopyIcon(nint icon) => Of(icon) is { } held ? Handles.Add(held.At(0, 0)) : 0;

    /// <summary>A copy of an icon or a cursor at a size, or of a bitmap at its own.</summary>
    public static nint CopyImage(nint image, uint kind, int width, int height, uint flags)
    {
        const uint Bitmap = 0;
        return kind == Bitmap && Handles.Of<GdiBitmap>(image) is { } bitmap
            ? Handles.Add(new GdiBitmap(bitmap.Bits != 0 ? ImageCalls.Upright(bitmap) : new Surface(bitmap.Surface.Bitmap.Copy(), bitmap.Surface.Scale, bitmap.Surface.IsOpaque)) { BitCount = bitmap.BitCount })
            : Of(image) is { } held ? Handles.Add(held.At(width, height)) : 0;
    }

    public static int DestroyIcon(nint icon) => Of(icon) is not null && Handles.Remove(icon) ? 1 : 0;

    public static int DrawIconEx(nint context, int x, int y, nint icon, int width, int height, uint step, nint brush, uint flags)
    {
        const uint DefaultSize = 8;
        if (DeviceContext.Of(context) is not { } held || Of(icon) is not { } drawn)
        {
            return 0;
        }
        bool isDefault = (flags & DefaultSize) != 0;
        width = width != 0 ? width : isDefault ? Large : drawn.Picture.Width;
        height = height != 0 ? height : isDefault ? Large : drawn.Picture.Height;
        drawn.Draw(held, SKRect.Create(x, y, width, height));
        return 1;
    }

    /// <summary>A stock icon by its number (SHSTOCKICONID), where it is one of those a program shows a message with.</summary>
    public static int SHGetStockIconInfo(int which, uint flags, byte* into)
    {
        const int ShieldIcon = 77, WarningIcon = 78, InfoIcon = 79, ErrorIcon = 80, HelpIcon = 23, IconAt = 8;
        *(nint*)(into + IconAt) = Handles.Add(new GdiIcon(Drawn(which switch { ShieldIcon => Shield, WarningIcon => Exclamation, InfoIcon => Asterisk, ErrorIcon => Hand, HelpIcon => Question, _ => Application })));
        return Results.Ok;
    }

    /// <summary>The icon a file is shown with: none is read, so every one is a window's.</summary>
    [Same]
    public static nint ExtractAssociatedIconW(nint instance, char* file, ushort* index) => Handles.Add(new GdiIcon(Drawn(Application)));

    /// <summary>A file's own icon: none is read, so every one is a window's.</summary>
    [Same]
    public static int SHDefExtractIconW(char* file, int index, uint flags, nint* large, nint* small, uint size)
    {
        if (large != null)
        {
            *large = Handles.Add(new GdiIcon(Drawn(Application)).At((int)(size & 0xFFFF), (int)(size & 0xFFFF)));
        }
        if (small != null)
        {
            *small = Handles.Add(new GdiIcon(Drawn(Application)).At((int)(size >> 16), (int)(size >> 16)));
        }
        return Results.Ok;
    }
}
