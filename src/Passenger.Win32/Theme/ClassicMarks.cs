using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The marks of the look before themes, in whole pixels: an arrow, a check, a cross and a radio button's rings.</summary>
internal static class ClassicMarks
{
    /// <summary>An arrow in a box's middle, a fifth of it to each side of its point.</summary>
    public static void Arrow(SKCanvas canvas, Rect at, Pointing pointing, uint ink)
    {
        const int Side = 5;
        int reach = Math.Max(1, Math.Min(at.Width, at.Height) / Side);
        (int x, int y) = ((at.Left + at.Right - 1) / 2, (at.Top + at.Bottom - 1) / 2);
        for (int i = 0; i <= reach; i++)
        {
            // Each line of it, from the point, which lies a little before the middle or past it, to its widest.
            int line = pointing is Pointing.Up or Pointing.Left ? i - ((reach + 1) / 2) : reach - i - (reach / 2);
            Rect bar = pointing is Pointing.Up or Pointing.Down ? new Rect(x - i, y + line, x + i + 1, y + line + 1) : new Rect(x + line, y - i, x + line + 1, y + i + 1);
            Fill(canvas, bar, ink);
        }
    }

    /// <summary>A check three pixels thick, its short stroke down and its long one up.</summary>
    public static void Check(SKCanvas canvas, Rect at, uint ink)
    {
        const int Short = 3, Long = 7, Thick = 3, Box = 16;
        int scale = Math.Max(1, Math.Min(at.Width, at.Height) / Box);
        (int left, int top) = (((at.Left + at.Right) / 2) - (3 * scale), ((at.Top + at.Bottom) / 2) - (4 * scale));
        for (int i = 0; i < Long; i++)
        {
            int down = i < Short ? i + 2 : Long - 1 - i;
            Fill(canvas, new Rect(left + (i * scale), top + (down * scale), left + ((i + 1) * scale), top + ((down + Thick) * scale)), ink);
        }
    }

    /// <summary>A cross of two strokes two pixels thick, as a window's close button has it.</summary>
    public static void Cross(SKCanvas canvas, Rect at, uint ink)
    {
        const int Side = 8, Thick = 2;
        (int scale, int left, int top) = Middle(at, Side);
        for (int i = 0; i < Side; i++)
        {
            // Both strokes, each a pixel wider than it is thick but at its ends.
            (int from, int to) = (Math.Max(0, i - 1) * scale, Math.Min(Side, i + Thick) * scale);
            int row = top + (i * scale);
            Fill(canvas, new Rect(left + from, row, left + to, row + scale), ink);
            Fill(canvas, new Rect(left + (Side * scale) - to, row, left + (Side * scale) - from, row + scale), ink);
        }
    }

    /// <summary>What a title's button is for (DFCS_CAPTION).</summary>
    public const uint Closes = 0, Small = 1, Large = 2, Itself = 3;

    /// <summary>A title's button's sign in the middle of a box: a line at the foot, a window, two of them, or a cross.</summary>
    public static void Caption(SKCanvas canvas, Rect at, uint which, uint ink)
    {
        const int Box = 16;
        (int scale, int left, int top) = Middle(at, Box);
        switch (which)
        {
            case Closes:
                Cross(canvas, at, ink);
                break;
            case Small:
                Part(4, 10, 6, 2);
                break;
            case Large:
                Window(3, 2, 9, 9);
                break;
            case Itself:
                Window(3, 6, 7, 6);
                Part(5, 3, 7, 2);
                Part(5, 5, 1, 1);
                Part(11, 5, 1, 4);
                Part(10, 8, 1, 1);
                break;
        }

        void Window(int x, int y, int width, int height)
        {
            Part(x, y, width, 2);
            Part(x, y, 1, height);
            Part(x + width - 1, y, 1, height);
            Part(x, y + height - 1, width, 1);
        }

        void Part(int x, int y, int width, int height) => Fill(canvas, new Rect(left + (x * scale), top + (y * scale), left + ((x + width) * scale), top + ((y + height) * scale)), ink);
    }

    /// <summary>A radio button: two rings sunken towards the bottom right, its dot where it is chosen.</summary>
    public static void Radio(SKCanvas canvas, Rect at, bool chosen, uint ink)
    {
        int side = Math.Min(at.Width, at.Height);
        side = side * 3 / 4;
        (float x, float y) = (at.Left + ((at.Width - side) / 2) - 1 + (side / 2f), at.Top + ((at.Height - side) / 2) - 1 + (side / 2f));
        Disc(side / 2f, (uint)SystemColors.Of(SystemColor.ButtonShadow), (uint)SystemColors.Of(SystemColor.ButtonHighlight));
        Disc((side / 2f) - 1, (uint)SystemColors.Of(SystemColor.DarkShadow), (uint)SystemColors.Of(SystemColor.Light));
        Disc((side / 2f) - 2, (uint)SystemColors.Of(SystemColor.Window), (uint)SystemColors.Of(SystemColor.Window));
        if (chosen)
        {
            Disc(side / 4f, ink, ink);
        }

        void Disc(float radius, uint lit, uint shaded)
        {
            const float Turned = 135, Half = 180;
            using SKPaint paint = new() { Color = new SKColor(lit), IsAntialias = false };
            SKRect round = new(x - radius, y - radius, x + radius, y + radius);
            canvas.DrawArc(round, Turned, Half, true, paint);
            paint.Color = new SKColor(shaded);
            canvas.DrawArc(round, Turned + Half, Half, true, paint);
        }
    }

    /// <summary>How large a sign is drawn in a box, twice in one of twice sixteen, and where one so many of its own pixels wide begins in the middle.</summary>
    private static (int Scale, int Left, int Top) Middle(Rect at, int side)
    {
        const int Box = 16;
        int scale = Math.Max(1, Math.Min(at.Width, at.Height) / Box);
        return (scale, ((at.Left + at.Right) / 2) - (side / 2 * scale), ((at.Top + at.Bottom) / 2) - (side / 2 * scale));
    }

    private static void Fill(SKCanvas canvas, Rect at, uint ink)
    {
        using SKPaint paint = new() { Color = new SKColor(ink) };
        canvas.DrawRect(at, paint);
    }
}
