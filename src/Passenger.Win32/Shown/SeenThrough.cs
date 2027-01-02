using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What of a top window is seen through: outside the shape it is cut to (SetWindowRgn), where it is of a color that stands for none (SetLayeredWindowAttributes), or as solid
/// as each pixel of a picture is that the program gives in the place of what the window draws (UpdateLayeredWindow). A press where nothing is seen goes to what is behind.</summary>
internal sealed class SeenThrough
{
    /// <summary>The color that stands for none; null where each is one.</summary>
    public SKColor? Clear { get; set; }

    /// <summary>The picture given, its colors as solid as they are, and how many of its pixels there are to a unit; null for none.</summary>
    public (SKBitmap Picture, float Scale)? Given { get; private set; }

    /// <summary>Whether the program said by SetLayeredWindowAttributes how it is seen through, after which Windows takes no picture for it.</summary>
    public bool IsByColor { get; set; }

    public void Give((SKBitmap, float)? picture)
    {
        Given?.Picture.Dispose();
        Given = picture;
    }

    /// <summary>A picture with nothing in it.</summary>
    public void GiveNone() => Give((Blank(1, 1), 1));

    /// <summary>Whether nothing of a window is seen at a point of it, in its units.</summary>
    public static bool IsClearAt(Window window, int x, int y)
    {
        const float Middle = 0.5f;
        if (window.Shape is { } shape && !shape.Contains(x, y))
        {
            return true;
        }
        // Another thread may be giving it a new picture just now.
        if (window.Through is not { } through || window.Thread != Environment.CurrentManagedThreadId)
        {
            return false;
        }
        if (through.Given is var (picture, scale))
        {
            return ColorAt(picture, scale) is not { Alpha: > 0 };
        }
        return through.Clear is { } clear && window.Pixels is { } pixels && ColorAt(pixels.Bitmap, pixels.Scale) is { } color && color.WithAlpha(byte.MaxValue) == clear;

        SKColor? ColorAt(SKBitmap of, float scale)
        {
            (int across, int down) = ((int)((x + Middle) * scale), (int)((y + Middle) * scale));
            return across >= 0 && down >= 0 && across < of.Width && down < of.Height ? of.GetPixel(across, down) : null;
        }
    }

    /// <summary>What a person sees of a window that is seen through, from its corner: a picture of its own, with how many of its pixels there are to a unit.</summary>
    public static (SKBitmap Picture, float Scale) Of(Window window, Surface pixels)
    {
        if (window.Through?.Given is var (given, scale))
        {
            return (given.Copy(), scale);
        }
        SKBitmap seen = Blank(pixels.Bitmap.Width, pixels.Bitmap.Height);
        using (SKCanvas canvas = new(seen))
        {
            if (window.Shape is { } shape)
            {
                using SKPath outline = shape.GetBoundaryPath();
                canvas.Save();
                canvas.Scale(pixels.Scale);
                canvas.ClipPath(outline);
                canvas.Scale(1 / pixels.Scale);
            }
            canvas.DrawBitmap(pixels.Bitmap, 0, 0, SKSamplingOptions.Default);
        }
        if (window.Through?.Clear is { } clear)
        {
            Each(seen, color => (color | Solid) == (uint)clear ? 0 : color);
        }
        return (seen, pixels.Scale);
    }

    /// <summary>Whether a part lies in the bitmap a program drew on in memory, all of it.</summary>
    public static bool IsIn(DeviceContext from, Rect part) =>
        from.X + part.Left >= 0 && from.Y + part.Top >= 0 && from.X + part.Right <= from.Surface.Width && from.Y + part.Bottom <= from.Surface.Height;

    /// <summary>A part of what a program drew in memory, each pixel as solid as the program left it where that is asked for, and all of it besides.</summary>
    /// <param name="whole">How solid all of it is, 255 for as it is.</param>
    /// <param name="clear">The color that stands for none; null where each is one.</param>
    public static unsafe (SKBitmap Picture, float Scale) Of(DeviceContext from, Rect part, bool byPixel, byte whole, SKColor? clear)
    {
        GdiBitmap? held = Handles.Of<GdiBitmap>(from.State.Bitmap);
        held?.Read();
        Surface surface = from.Surface;
        float scale = surface.Scale;
        SKBitmap made = Blank((int)MathF.Ceiling(part.Width * scale), (int)MathF.Ceiling(part.Height * scale));
        (int left, int top) = ((int)((from.X + part.Left) * scale), (int)((from.Y + part.Top) * scale));
        // A picture .NET made a bitmap of keeps apart how solid it was; one of the program's own bits says it in them.
        bool isInBits = held is { SeenThrough: null, Bits: not 0, BitCount: 32 };
        // What of the part lies beside the bitmap stays clear.
        for (int y = Math.Max(0, -top); y < made.Height && top + y < surface.Bitmap.Height; y++)
        {
            uint* source = (uint*)surface.Bitmap.GetAddress(0, surface.RowAt(top + y)), into = (uint*)made.GetAddress(0, y);
            for (int x = Math.Max(0, -left); x < made.Width && left + x < surface.Bitmap.Width; x++)
            {
                uint color = source[left + x], solid = !byPixel ? byte.MaxValue : isInBits ? color >> 24 : held?.SeenThrough is { } picture ? picture.GetPixel(left + x, top + y).Alpha : byte.MaxValue;
                into[x] = clear is { } none && (color | Solid) == (uint)none ? 0 : Lessened((color & ~Solid) | (solid << 24), whole);
            }
        }
        return (made, scale);
    }

    private const uint Solid = 0xFF000000;

    /// <summary>A color already less by how solid it is, all of it by so much less again.</summary>
    private static uint Lessened(uint color, byte whole)
    {
        const uint Most = byte.MaxValue;
        return whole == Most ? color : (Part(24) << 24) | (Part(16) << 16) | (Part(8) << 8) | Part(0);

        uint Part(int at) => ((((color >> at) & Most) * whole) + (Most / 2)) / Most;
    }

    private static SKBitmap Blank(int width, int height)
    {
        SKBitmap made = new(new SKImageInfo(Math.Max(1, width), Math.Max(1, height), SKColorType.Bgra8888, SKAlphaType.Premul));
        made.Erase(SKColors.Transparent);
        return made;
    }

    private static void Each(SKBitmap picture, Func<uint, uint> color)
    {
        foreach (ref uint pixel in MemoryMarshal.Cast<byte, uint>(picture.GetPixelSpan()))
        {
            pixel = color(pixel);
        }
    }
}
