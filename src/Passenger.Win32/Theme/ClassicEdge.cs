using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The edges of the look before themes, two lines each, which what no theme has still takes: raised, sunken, an upright
/// tab's.</summary>
internal static class ClassicEdge
{
    private static readonly SKColor Highlight = SystemColors.Of(SystemColor.ButtonHighlight), Light = SystemColors.Of(SystemColor.Light), Shadow = SystemColors.Of(SystemColor.ButtonShadow), Dark = SystemColors.Of(SystemColor.DarkShadow);

    private static readonly Lazy<SKPaint> Dithered = new(MakeDither);

    /// <summary>The ground of a button held down: the face's color and the highlight's, dot by dot.</summary>
    public static SKPaint Dither => Dithered.Value;

    private static SKPaint MakeDither()
    {
        using SKBitmap dots = new(2, 2, SKColorType.Bgra8888, SKAlphaType.Premul);
        (SKColor face, SKColor light) = (SystemColors.Of(SystemColor.ButtonFace), Highlight);
        dots.SetPixel(0, 0, face);
        dots.SetPixel(1, 1, face);
        dots.SetPixel(1, 0, light);
        dots.SetPixel(0, 1, light);
        return new SKPaint { Shader = SKShader.CreateBitmap(dots, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat) };
    }

    public static void Raised(DeviceContext context, Rect at) => context.Draw(canvas => Ring(canvas, at, Highlight, Dark, Light, Shadow));

    public static void Sunken(DeviceContext context, Rect at) => context.Draw(canvas => Ring(canvas, at, Dark, Highlight, Shadow, Light));

    /// <summary>The raised edge round a window that is a dialog without a title bar (WS_EX_DLGMODALFRAME), three lines of it.</summary>
    public static void Dialog(SKCanvas canvas, Rect at)
    {
        SKColor face = SystemColors.Of(SystemColor.ButtonFace);
        Ring(canvas, at, Light, Dark, Highlight, Shadow);
        Corner(canvas, new Rect(at.Left + 2, at.Top + 2, at.Right - 2, at.Bottom - 2), face, face);
    }

    /// <summary>The sunken edge round a window (WS_EX_CLIENTEDGE).</summary>
    public static void Window(SKCanvas canvas, Rect at) => Ring(canvas, at, Shadow, Highlight, Dark, Light);

    /// <summary>The thin sunken edge round a window (WS_EX_STATICEDGE).</summary>
    public static void Thin(SKCanvas canvas, Rect at) => Corner(canvas, at, Shadow, Highlight);

    private static void Ring(SKCanvas canvas, Rect at, SKColor outerLight, SKColor outerDark, SKColor innerLight, SKColor innerDark)
    {
        Corner(canvas, at, outerLight, outerDark);
        Corner(canvas, new Rect(at.Left + 1, at.Top + 1, at.Right - 1, at.Bottom - 1), innerLight, innerDark);
    }

    /// <summary>One line round a box, its left and top of one color, its right and bottom of another, which has the corners.</summary>
    private static void Corner(SKCanvas canvas, Rect at, SKColor light, SKColor dark)
    {
        Line(canvas, at.Left, at.Top, at.Right, at.Top + 1, light);
        Line(canvas, at.Left, at.Top, at.Left + 1, at.Bottom, light);
        Line(canvas, at.Right - 1, at.Top, at.Right, at.Bottom, dark);
        Line(canvas, at.Left, at.Bottom - 1, at.Right, at.Bottom, dark);
    }

    private static void Line(SKCanvas canvas, int left, int top, int right, int bottom, SKColor color)
    {
        using SKPaint paint = new() { Color = color };
        canvas.DrawRect(new SKRect(left, top, right, bottom), paint);
    }

    /// <summary>An upright tab at a page's left, or right: lit above and outside, shaded below, open to its page.</summary>
    public static void Tab(DeviceContext context, Rect at, bool right)
    {
        context.Fill(at, SystemColors.Of(SystemColor.ButtonFace));
        context.Draw(canvas =>
        {
            Line(canvas, at.Left, at.Top, at.Right, at.Top + 1, Highlight);
            Line(canvas, at.Left + (right ? 0 : 1), at.Bottom - 1, at.Right, at.Bottom, Dark);
            Line(canvas, at.Left + (right ? 0 : 1), at.Bottom - 2, at.Right - (right ? 1 : 0), at.Bottom - 1, Shadow);
            if (right)
            {
                Line(canvas, at.Right - 1, at.Top + 1, at.Right, at.Bottom - 1, Dark);
                Line(canvas, at.Right - 2, at.Top + 1, at.Right - 1, at.Bottom - 1, Shadow);
            }
            else
            {
                Line(canvas, at.Left, at.Top + 1, at.Left + 1, at.Bottom - 1, Highlight);
            }
        });
    }
}
