using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s matrices, six numbers each: two across, two down, and where the origin goes.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class MatrixCalls
{
    private static SKMatrix Of(float a, float b, float c, float d, float x, float y) => new(a, c, x, b, d, y, 0, 0, 1);

    private static int Join(nint matrix, SKMatrix with, int order) => Set(Of<GpMatrix>(matrix).M = GpMatrix.Joined(Of<GpMatrix>(matrix).M, with, order));

    public static int GdipCreateMatrix(nint* m) => Made(new GpMatrix(SKMatrix.Identity), m);
    public static int GdipCreateMatrix2(float a, float b, float c, float d, float e, float f, nint* m) => Made(new GpMatrix(Of(a, b, c, d, e, f)), m);
    public static int GdipCreateMatrix3(RectF* r, PointF* p, nint* m) => Made(new GpMatrix(GpMatrix.ToPoints(*r, Points(p, 3))), m);
    public static int GdipCloneMatrix(nint m, nint* to) => Made(new GpMatrix(GpMatrix.Of(m)), to);
    public static int GdipDeleteMatrix(nint m) => Free(m);
    public static int GdipSetMatrixElements(nint m, float a, float b, float c, float d, float e, float f) => Set(Of<GpMatrix>(m).M = Of(a, b, c, d, e, f));

    public static int GdipGetMatrixElements(nint m, float* into)
    {
        SKMatrix matrix = GpMatrix.Of(m);
        (into[0], into[1], into[2], into[3], into[4], into[5]) = (matrix.ScaleX, matrix.SkewY, matrix.SkewX, matrix.ScaleY, matrix.TransX, matrix.TransY);
        return Ok;
    }

    public static int GdipMultiplyMatrix(nint m, nint with, int order) => Join(m, GpMatrix.Of(with), order);
    public static int GdipTranslateMatrix(nint m, float x, float y, int order) => Join(m, SKMatrix.CreateTranslation(x, y), order);
    public static int GdipScaleMatrix(nint m, float x, float y, int order) => Join(m, SKMatrix.CreateScale(x, y), order);
    public static int GdipRotateMatrix(nint m, float angle, int order) => Join(m, SKMatrix.CreateRotationDegrees(angle), order);
    public static int GdipShearMatrix(nint m, float x, float y, int order) => Join(m, SKMatrix.CreateSkew(x, y), order);

    public static int GdipInvertMatrix(nint m)
    {
        GpMatrix matrix = Of<GpMatrix>(m);
        return matrix.M.TryInvert(out SKMatrix inverse) ? Set(matrix.M = inverse) : InvalidParameter;
    }

    public static int GdipIsMatrixIdentity(nint m, int* r) => Give(r, GpMatrix.Of(m).IsIdentity ? 1 : 0);
    public static int GdipIsMatrixInvertible(nint m, int* r) => Give(r, GpMatrix.Of(m).IsInvertible ? 1 : 0);
    public static int GdipIsMatrixEqual(nint a, nint b, int* r) => Give(r, GpMatrix.Of(a) == GpMatrix.Of(b) ? 1 : 0);

    public static int GdipTransformMatrixPoints(nint m, PointF* p, int n)
    {
        SKMatrix matrix = GpMatrix.Of(m);
        for (int i = 0; i < n; i++)
        {
            p[i] = matrix.MapPoint(p[i]);
        }
        return Ok;
    }

    public static int GdipTransformMatrixPointsI(nint m, Point* p, int n) => Mapped(p, n, GpMatrix.Of(m).MapPoint);

    /// <summary>Points taken as directions: turned and scaled, never moved.</summary>
    public static int GdipVectorTransformMatrixPoints(nint m, PointF* p, int n)
    {
        SKMatrix matrix = GpMatrix.Of(m);
        for (int i = 0; i < n; i++)
        {
            p[i] = matrix.MapVector(p[i]);
        }
        return Ok;
    }

    public static int GdipVectorTransformMatrixPointsI(nint m, Point* p, int n) => Mapped(p, n, GpMatrix.Of(m).MapVector);

    private static int Mapped(Point* points, int count, Func<SKPoint, SKPoint> by)
    {
        for (int i = 0; i < count; i++)
        {
            SKPoint mapped = by(new SKPoint(points[i].X, points[i].Y));
            points[i] = new Point((int)MathF.Round(mapped.X), (int)MathF.Round(mapped.Y));
        }
        return Ok;
    }
}
