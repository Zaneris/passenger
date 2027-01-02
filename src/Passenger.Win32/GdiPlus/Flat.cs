using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

[StructLayout(LayoutKind.Sequential)]
internal struct PointF(float x, float y)
{
    public float X = x, Y = y;

    public static implicit operator SKPoint(PointF point) => new(point.X, point.Y);

    public static implicit operator PointF(SKPoint point) => new(point.X, point.Y);
}

/// <summary>A rectangle as GDI+ gives one: its corner and its size.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct RectF(float x, float y, float width, float height)
{
    public float X = x, Y = y, Width = width, Height = height;

    public static implicit operator SKRect(RectF area) => SKRect.Create(area.X, area.Y, area.Width, area.Height);

    public static implicit operator RectF(SKRect area) => new(area.Left, area.Top, area.Width, area.Height);

    public static implicit operator RectF(SKRectI area) => new(area.Left, area.Top, area.Width, area.Height);
}

[StructLayout(LayoutKind.Sequential)]
internal struct RectI
{
    public int X, Y, Width, Height;

    public static implicit operator SKRect(RectI area) => SKRect.Create(area.X, area.Y, area.Width, area.Height);
}

/// <summary>What GDI+'s flat functions share: their answers' numbers, an object of a handle, and how one is given back. A function
/// names a handle by its object's first letter: g a Graphics, p a path, b a brush, r a region, m a matrix, f a format.</summary>
internal static unsafe class Flat
{
    /// <summary>GpStatus.</summary>
    public const int Ok = 0, GenericError = 1, InvalidParameter = 2, OutOfMemory = 3, WrongState = 8, FileNotFound = 10, FontFamilyNotFound = 14;

    public static T Of<T>(nint handle) where T : class => Handles.Of<T>(handle) ?? throw new ErrorAnsweredException($"no {typeof(T).Name} has the handle 0x{handle:X}", InvalidParameter);

    public static GpPath P(nint path) => Of<GpPath>(path);

    public static GpRegion R(nint region) => Of<GpRegion>(region);

    public static GpGraphics G(nint graphics) => Of<GpGraphics>(graphics);

    public static GpImage I(nint image) => Of<GpImage>(image);

    public static int Made(object made, nint* into) => Give(into, Handles.Add(made));

    public static int Give<T>(T* into, T value) where T : unmanaged
    {
        if (into != null)
        {
            *into = value;
        }
        return Ok;
    }

    /// <summary>Done, whatever was set.</summary>
    public static int Set<T>(T _) => Ok;

    public static int Free(nint handle) => Handles.Remove(handle) ? Ok : InvalidParameter;

    public static SKPoint[] Points(PointF* points, int count) => new ReadOnlySpan<SKPoint>(points, count).ToArray();

    public static SKPoint[] Points(Point* points, int count)
    {
        SKPoint[] made = new SKPoint[count];
        for (int i = 0; i < count; i++)
        {
            made[i] = new SKPoint(points[i].X, points[i].Y);
        }
        return made;
    }

    public static float[] Numbers(float* numbers, int count) => new ReadOnlySpan<float>(numbers, count).ToArray();

    public static uint[] Colors(uint* colors, int count) => new ReadOnlySpan<uint>(colors, count).ToArray();

    /// <summary>A text of so many characters, or up to its end where it is given none.</summary>
    public static string Text(char* text, int length) => length < 0 ? new string(text) : new string(text, 0, length);
}

internal sealed class GpMatrix(SKMatrix matrix)
{
    public SKMatrix M { get; set; } = matrix;

    /// <summary>A matrix with another before it (0) or after it (1).</summary>
    public static SKMatrix Joined(SKMatrix matrix, SKMatrix with, int order) => order == 0 ? matrix.PreConcat(with) : matrix.PostConcat(with);

    /// <summary>The matrix of a handle; the identity for none.</summary>
    public static SKMatrix Of(nint handle) => Handles.Of<GpMatrix>(handle)?.M ?? SKMatrix.Identity;

    /// <summary>What maps a rectangle's corners (its first, the next across, the next down) to three points.</summary>
    public static SKMatrix ToPoints(RectF from, SKPoint[] to)
    {
        SKMatrix unit = new((to[1].X - to[0].X) / from.Width, (to[2].X - to[0].X) / from.Height, to[0].X, (to[1].Y - to[0].Y) / from.Width, (to[2].Y - to[0].Y) / from.Height, to[0].Y, 0, 0, 1);
        return unit.PreConcat(SKMatrix.CreateTranslation(-from.X, -from.Y));
    }
}
