using System.Runtime.InteropServices;
using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s Graphics: made of a device context, a window or a picture, how it draws, where its units lie and where it may draw.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class GraphicsCalls
{
    public static int GdiplusStartup(nint* token, void* input, void* output) => Give(token, 1);

    public static void GdiplusShutdown(nint token)
    {
    }

    public static nint GdipAlloc(nuint size) => (nint)NativeMemory.Alloc(size);

    public static void GdipFree(nint memory) => NativeMemory.Free((void*)memory);

    /// <summary>The color a screen of true colors shows for one: itself.</summary>
    public static int GdipGetNearestColor(nint g, uint* argb) => Ok;

    public static int GdipCreateFromHDC(nint context, nint* g) => DeviceContext.Of(context) is { } held ? Made(Of(held, owned: false), g) : InvalidParameter;
    public static int GdipCreateFromHDC2(nint context, nint device, nint* g) => GdipCreateFromHDC(context, g);
    public static int GdipCreateFromHWND(nint window, nint* g) => Made(Of(Painter.ContextOf(Desk.Of(window) ?? Desk.Desktop, whole: false), owned: true), g);
    public static int GdipCreateFromHWNDICM(nint window, nint* g) => GdipCreateFromHWND(window, g);
    public static int GdipGetImageGraphicsContext(nint image, nint* g) => !I(image).IsDrawn && !PixelFormat.IsDrawnOn(I(image).Format) ? OutOfMemory : Made(new GpGraphics(I(image).Surface, 0, 0, null) { Printing = I(image).Page, Picture = I(image) }, g);

    private static GpGraphics Of(DeviceContext context, bool owned)
    {
        Point offset = context.Offset;
        return new GpGraphics(context.Surface, offset.X, offset.Y, context.Clip is { } clip ? Painter.Moved(clip, -offset.X, -offset.Y) : null) { Printing = context.Printing, Context = context.Handle, OwnsContext = owned };
    }

    public static int GdipDeleteGraphics(nint g)
    {
        if (Handles.Of<GpGraphics>(g) is { OwnsContext: true, Context: var context })
        {
            Handles.Remove(context);
        }
        return Free(g);
    }

    /// <summary>Nothing waits to be drawn, as each call draws as it is made; what was drawn on memory of the program's is put there.</summary>
    public static int GdipFlush(nint g, int intention)
    {
        G(g).Picture?.HandOver();
        return Ok;
    }

    /// <summary>The device context it draws on, its own again or one made until it is given back.</summary>
    public static int GdipGetDC(nint g, nint* context)
    {
        GpGraphics graphics = G(g);
        bool own = DeviceContext.Of(graphics.Context) is not null;
        return Give(context, own ? graphics.Context
            : DeviceContext.Add(new DeviceContext(graphics.Surface, graphics.X, graphics.Y, graphics.Visible is { } visible ? Painter.Moved(visible, graphics.X, graphics.Y) : null) { Printing = graphics.Printing }).Handle);
    }

    public static int GdipReleaseDC(nint g, nint context)
    {
        int freed = G(g).Context == context ? Ok : Free(context);
        G(g).Picture?.HandOver();
        return freed;
    }

    public static int GdipSaveGraphics(nint g, uint* s) => Give(s, G(g).Save());

    public static int GdipRestoreGraphics(nint g, uint s)
    {
        G(g).Restore(s);
        return Ok;
    }

    public static int GdipBeginContainer2(nint g, uint* s) => Give(s, G(g).Save());

    /// <summary>A container whose units are so stretched that one rectangle of them fills another of the Graphics' own.</summary>
    public static int GdipBeginContainer(nint g, RectF* to, RectF* from, int unit, uint* s)
    {
        GpGraphics graphics = G(g);
        uint state = graphics.Save();
        float pixels = GpGraphics.UnitPixels(unit, graphics.Dots);
        (float across, float down) = (to->Width / (from->Width * pixels), to->Height / (from->Height * pixels));
        graphics.State.World = graphics.State.World.PreConcat(new SKMatrix(across, 0, to->X - (from->X * pixels * across), 0, down, to->Y - (from->Y * pixels * down), 0, 0, 1));
        return Give(s, state);
    }

    public static int GdipEndContainer(nint g, uint s)
    {
        G(g).Restore(s);
        return Ok;
    }

    public static int GdipGetDpiX(nint g, float* dpi) => Give(dpi, G(g).Dots);
    public static int GdipGetDpiY(nint g, float* dpi) => Give(dpi, G(g).Dots);
    public static int GdipGetSmoothingMode(nint g, int* m) => Give(m, G(g).State.Smoothing);
    public static int GdipSetSmoothingMode(nint g, int m) => Set(G(g).State.Smoothing = m switch { GpState.HighQuality => GpState.Antialiased, GpState.Antialiased => m, _ => GpState.None });
    public static int GdipGetPixelOffsetMode(nint g, int* m) => Give(m, G(g).State.PixelOffset);
    public static int GdipSetPixelOffsetMode(nint g, int m) => Set(G(g).State.PixelOffset = m);
    public static int GdipGetInterpolationMode(nint g, int* m) => Give(m, G(g).State.Interpolation);
    public static int GdipSetInterpolationMode(nint g, int m) 
    {
        const int Low = 1, High = 2, Bilinear = 3, HighBicubic = 7;
        return Set(G(g).State.Interpolation = m switch { 0 or Low => Bilinear, High => HighBicubic, _ => m });
    }

    public static int GdipGetCompositingMode(nint g, int* m) => Give(m, G(g).State.Compositing);
    public static int GdipSetCompositingMode(nint g, int m) => Set(G(g).State.Compositing = m);
    public static int GdipGetCompositingQuality(nint g, int* m) => Give(m, G(g).State.Quality);
    public static int GdipSetCompositingQuality(nint g, int m) => Set(G(g).State.Quality = m);
    public static int GdipGetTextRenderingHint(nint g, int* m) => Give(m, G(g).State.TextHint);
    public static int GdipSetTextRenderingHint(nint g, int m) => Set(G(g).State.TextHint = m);
    public static int GdipGetTextContrast(nint g, uint* c) => Give(c, G(g).State.Contrast);
    public static int GdipSetTextContrast(nint g, uint c) => Set(G(g).State.Contrast = c);

    public static int GdipGetRenderingOrigin(nint g, int* x, int* y)
    {
        Point origin = G(g).State.Origin;
        (*x, *y) = (origin.X, origin.Y);
        return Ok;
    }

    public static int GdipSetRenderingOrigin(nint g, int x, int y) => Set(G(g).State.Origin = new Point(x, y));
    public static int GdipGetPageUnit(nint g, int* u) => Give(u, G(g).State.PageUnit);
    public static int GdipSetPageUnit(nint g, int u) => Set(G(g).State.PageUnit = u);
    public static int GdipGetPageScale(nint g, float* s) => Give(s, G(g).State.PageScale);
    public static int GdipSetPageScale(nint g, float s) => Set(G(g).State.PageScale = s);
    public static int GdipGetWorldTransform(nint g, nint m) => Set(Of<GpMatrix>(m).M = G(g).State.World);
    public static int GdipSetWorldTransform(nint g, nint m) => Set(G(g).State.World = GpMatrix.Of(m));
    public static int GdipResetWorldTransform(nint g) => Set(G(g).State.World = SKMatrix.Identity);
    public static int GdipMultiplyWorldTransform(nint g, nint m, int order) => Set(G(g).State.World = GpMatrix.Joined(G(g).State.World, GpMatrix.Of(m), order));
    public static int GdipTranslateWorldTransform(nint g, float x, float y, int order) => Set(G(g).State.World = GpMatrix.Joined(G(g).State.World, SKMatrix.CreateTranslation(x, y), order));
    public static int GdipScaleWorldTransform(nint g, float x, float y, int order) => Set(G(g).State.World = GpMatrix.Joined(G(g).State.World, SKMatrix.CreateScale(x, y), order));
    public static int GdipRotateWorldTransform(nint g, float angle, int order) => Set(G(g).State.World = GpMatrix.Joined(G(g).State.World, SKMatrix.CreateRotationDegrees(angle), order));

    /// <summary>Points from one of its spaces to another (CoordinateSpace: its world, its page, its pixels).</summary>
    public static int GdipTransformPoints(nint g, int to, int from, PointF* p, int n)
    {
        SKMatrix matrix = Between(G(g), from, to);
        for (int i = 0; i < n; i++)
        {
            p[i] = matrix.MapPoint(p[i]);
        }
        return Ok;
    }

    public static int GdipTransformPointsI(nint g, int to, int from, Point* p, int n)
    {
        SKMatrix matrix = Between(G(g), from, to);
        for (int i = 0; i < n; i++)
        {
            SKPoint mapped = matrix.MapPoint(new SKPoint(p[i].X, p[i].Y));
            p[i] = new Point((int)MathF.Round(mapped.X), (int)MathF.Round(mapped.Y));
        }
        return Ok;
    }

    private static SKMatrix Between(GpGraphics graphics, int from, int to)
    {
        const int World = 0, Page = 1;
        SKMatrix page = SKMatrix.CreateScale(graphics.PageUnit, graphics.PageUnit);
        SKMatrix pixels = from switch { World => graphics.Matrix, Page => page, _ => SKMatrix.Identity };
        SKMatrix back = to switch { World => graphics.Matrix.Invert(), Page => page.Invert(), _ => SKMatrix.Identity };
        return pixels.PostConcat(back);
    }

    private static int Clipped(nint g, int mode, object? what)
    {
        GpGraphics graphics = G(g);
        GpRegion clip = graphics.State.Clip?.Clone() ?? GpRegion.Of(null);
        clip.Combine(mode, GpRegion.Of(what).Pixels(graphics.Matrix));
        return Set(graphics.State.Clip = clip);
    }

    public static int GdipResetClip(nint g) => Set(G(g).State.Clip = null);
    public static int GdipSetClipRect(nint g, float x, float y, float w, float h, int mode) => Clipped(g, mode, SKRect.Create(x, y, w, h));
    public static int GdipSetClipPath(nint g, nint p, int mode) => Clipped(g, mode, P(p).Clone());
    public static int GdipSetClipRegion(nint g, nint r, int mode) => Clipped(g, mode, R(r).Clone());

    public static int GdipSetClipHrgn(nint g, nint region, int mode) => Clipped(g, mode, new SKRegion(Of<GdiRegion>(region).Region));

    public static int GdipSetClipGraphics(nint g, nint from, int mode)
    {
        GpRegion clip = G(g).State.Clip?.Clone() ?? GpRegion.Of(null);
        clip.Combine(mode, G(from).Clip);
        return Set(G(g).State.Clip = clip);
    }

    public static int GdipTranslateClip(nint g, float x, float y)
    {
        GpGraphics graphics = G(g);
        SKPoint by = graphics.Matrix.MapVector(new SKPoint(x, y));
        graphics.State.Clip?.Transform(SKMatrix.CreateTranslation(by.X, by.Y));
        return Ok;
    }

    public static int GdipTranslateClipI(nint g, int x, int y) => GdipTranslateClip(g, x, y);

    public static int GdipGetClip(nint g, nint r)
    {
        GpGraphics graphics = G(g);
        GpRegion clip = graphics.State.Clip?.Clone() ?? GpRegion.Of(null);
        clip.Transform(graphics.Matrix.Invert());
        R(r).Combine(GpRegion.Replace, clip);
        return Ok;
    }

    public static int GdipGetClipBounds(nint g, RectF* bounds) => Give(bounds, G(g) is { Clip: { } clip } graphics ? graphics.Matrix.Invert().MapRect(clip.Bounds) : GpRegion.Endless);

    public static int GdipGetVisibleClipBounds(nint g, RectF* bounds)
    {
        GpGraphics graphics = G(g);
        SKRectI drawn = graphics.Drawn?.Bounds ?? new SKRectI(-graphics.X, -graphics.Y, graphics.Surface.Width - graphics.X, graphics.Surface.Height - graphics.Y);
        return Give(bounds, graphics.Matrix.Invert().MapRect(drawn));
    }

    public static int GdipIsClipEmpty(nint g, int* empty) => Give(empty, G(g).Clip is { IsEmpty: true } ? 1 : 0);
    public static int GdipIsVisibleClipEmpty(nint g, int* empty) => Give(empty, G(g).Drawn is { IsEmpty: true } ? 1 : 0);

    public static int GdipIsVisibleRect(nint g, float x, float y, float w, float h, int* visible)
    {
        GpGraphics graphics = G(g);
        return Give(visible, graphics.Drawn?.Intersects(SKRectI.Round(graphics.Matrix.MapRect(SKRect.Create(x, y, w, h)))) == false ? 0 : 1);
    }

    public static int GdipIsVisiblePoint(nint g, float x, float y, int* visible)
    {
        GpGraphics graphics = G(g);
        SKPoint point = graphics.Matrix.MapPoint(x, y);
        return Give(visible, graphics.Drawn?.Contains((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y)) == false ? 0 : 1);
    }
}
