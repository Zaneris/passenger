using System.Runtime.InteropServices;
using Avalonia.Controls;
using SkiaSharp;

namespace Passenger.FormsWindows;

/// <summary>Has an X server know what of a window is seen, by its shape extension: a press beside that goes to whatever is behind, and where nothing blends windows (no compositor
/// runs) what isn't seen is cut out, which would be black. A Mac does both by how solid each pixel is. On the windows' thread alone.</summary>
internal sealed class WindowCut
{
    /// <summary>A part of a window, in the screen's pixels.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public readonly record struct Part(short Left, short Top, ushort Width, ushort Height);

    private Part[]? parts;
    private (double Scale, bool Blends) laid;

    /// <summary>What of a picture is there at all, as rows of parts each as wide as it goes and as high as it stays so.</summary>
    /// <param name="shown">The part of the picture that the window shows.</param>
    public static Part[] Of(SKBitmap picture, SKRectI shown)
    {
        List<Part> found = [];
        List<(int From, int To)> before = [];
        int began = 0;
        for (int y = 0; y <= shown.Height; y++)
        {
            List<(int, int)> now = y < shown.Height ? Runs(picture, shown, y) : [];
            if (now.SequenceEqual(before))
            {
                continue;
            }
            foreach ((int from, int until) in before)
            {
                found.Add(new Part((short)from, (short)began, (ushort)(until - from), (ushort)(y - began)));
            }
            (before, began) = (now, y);
        }
        return [.. found];
    }

    private static List<(int From, int To)> Runs(SKBitmap picture, SKRectI shown, int y)
    {
        const uint Solid = 0xFF000000;
        ReadOnlySpan<uint> row = MemoryMarshal.Cast<byte, uint>(picture.GetPixelSpan().Slice((shown.Top + y) * picture.RowBytes, picture.RowBytes)).Slice(shown.Left, shown.Width);
        List<(int, int)> runs = [];
        for (int x = 0; x < row.Length; x++)
        {
            int from = x;
            while (x < row.Length && (row[x] & Solid) != 0)
            {
                x++;
            }
            if (x > from)
            {
                runs.Add((from, x));
            }
        }
        return runs;
    }

    /// <summary>Cuts a window to parts of it; null for all of it again.</summary>
    /// <param name="scale">How many of the window's pixels there are to one of the parts'.</param>
    /// <param name="blends">Whether the screen blends windows: one that is cut for presses alone keeps its smooth edges.</param>
    public void To(Window window, Part[]? wanted, double scale, bool blends)
    {
        if (window.TryGetPlatformHandle() is not { HandleDescriptor: "XID" } shown || (wanted is null && parts is null))
        {
            return;
        }
        if (parts is null || wanted is null || !parts.AsSpan().SequenceEqual(wanted) || laid != (scale, blends))
        {
            (parts, laid) = (wanted, (scale, blends));
            Part[]? all = wanted is null ? null : [.. wanted.Select(each => Scaled(each, scale))];
            PageCut.Shape(shown.Handle, all, blends ? null : all);
        }
    }

    private static Part Scaled(Part part, double scale)
    {
        (int left, int top) = ((int)Math.Floor(part.Left * scale), (int)Math.Floor(part.Top * scale));
        return new Part((short)left, (short)top, (ushort)(Math.Ceiling((part.Left + part.Width) * scale) - left), (ushort)(Math.Ceiling((part.Top + part.Height) * scale) - top));
    }
}
