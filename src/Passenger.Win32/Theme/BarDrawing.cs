using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The theme's parts of bars, menus, tips and trees, in the colors Windows 11's light theme has there.</summary>
internal static class BarDrawing
{
    private const uint Ink = 0xFF282828, Greyed = 0xFF7F7F7F, Surface = 0xFFF9F9F9, SurfaceEdge = 0xFFE5E5E5;

    /// <summary>A part's states: under the pointer, pressed, greyed, checked, and what is beside one under the pointer.</summary>
    private const int Hot = 2, Down = 3, Disabled = 4, Checked = 5, HotChecked = 6, BesideHot = 8;

    /// <summary>A tool bar's buttons, their arrows and the lines between them.</summary>
    public static void Tools(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int Split = 3, SplitArrow = 4, Across = 5, Upright = 6, Arrow = 7;
        const uint Line = 0xFF848484, Beside = 0xFFF5F5F5;
        switch (part)
        {
            case Across:
                Shapes.Box(canvas, SKRect.Create(at.Left + 2, at.Top + 2, 1, at.Height - 4), Line);
                Shapes.Box(canvas, SKRect.Create(at.Left + 3, at.Top + 2, 1, at.Height - 4), Beside);
                break;
            case Upright:
                Shapes.Box(canvas, SKRect.Create(at.Left + 2, at.Top + 2, at.Width - 4, 1), Line);
                Shapes.Box(canvas, SKRect.Create(at.Left + 2, at.Top + 3, at.Width - 4, 1), Beside);
                break;
            case <= SplitArrow:
                if (state is Hot or BesideHot)
                {
                    Shapes.Rounded(canvas, at, part < Split ? 1.5f : 0, 0xFFE5F3FF, 0xFFCCE8FF, 0xFFCCE8FF);
                }
                else if (state is Down or Checked or HotChecked)
                {
                    Shapes.Rounded(canvas, at, part < Split ? 1.5f : 0, 0xFFCCE8FF, part < Split ? 0xFF99D1FF : 0xFF0078D4, part < Split ? 0xFF99D1FF : 0xFF0078D4);
                }
                break;
        }
        if (part is SplitArrow or Arrow)
        {
            Triangle(canvas, at, state == Disabled ? Greyed : Ink);
        }
    }

    /// <summary>A drop-down's arrow, seven pixels wide and four deep, in a box's middle.</summary>
    private static void Triangle(SKCanvas canvas, SKRect at, uint color)
    {
        const int Deep = 4;
        (float x, float y) = (MathF.Floor(at.MidX), MathF.Floor(at.MidY));
        for (int i = 0; i < Deep; i++)
        {
            Shapes.Box(canvas, new SKRect(x - Deep + i, y - 1 + i, x + Deep - 1 - i, y + i), color);
        }
    }

    /// <summary>A status bar's panes, each lined at its right, and the corner a window is sized by.</summary>
    public static void Status(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int Pane = 1, Grip = 3;
        if (part == Pane)
        {
            Shapes.Box(canvas, new SKRect(at.Right - 1, at.Top, at.Right, at.Bottom), 0xFFD7D7D7);
        }
        else if (part == Grip)
        {
            const int Dots = 3, Dot = 2, Apart = 3, From = 4;
            // The bottom right corner's, the bottom left's, the top right's and the top left's.
            (bool left, bool top) = (state is 2 or 4, state is 3 or 4);
            for (int row = 0; row < Dots; row++)
            {
                for (int i = 0; i <= row; i++)
                {
                    float x = left ? at.Left + From + (i * Apart) : at.Right - From - (i * Apart);
                    float y = top ? at.Top + From + ((Dots - 1 - row) * Apart) : at.Bottom - From - ((Dots - 1 - row) * Apart);
                    Shapes.Box(canvas, new SKRect(x - 1, y - 1, x - 1 + Dot, y - 1 + Dot), 0xFFBFBFBF);
                }
            }
        }
    }

    /// <summary>What a bar is dragged by, and the marks of what it has no room for.</summary>
    public static void Band(SKCanvas canvas, int part, SKRect at)
    {
        const int Grip = 1, UprightGrip = 2, Chevron = 4, UprightChevron = 5, Short = 4, Long = 5;
        if (part is Grip or UprightGrip)
        {
            (int across, int down) = part == Grip ? (Long, Short) : (Short, Long);
            for (float y = at.Top; y + Short <= at.Bottom + 1; y += down)
            {
                for (float x = at.Left; x + Short <= at.Right + 1; x += across)
                {
                    Shapes.Box(canvas, new SKRect(x + 1, y + 1, x + 3, y + 3), 0xFFB8B8B8);
                    Shapes.Box(canvas, new SKRect(x, y, x + 2, y + 2), 0xFFFAFAFA);
                    Shapes.Box(canvas, new SKRect(x + 1, y + 1, x + 2, y + 2), 0xFFE1E1E1);
                }
            }
        }
        else if (part is Chevron or UprightChevron)
        {
            const uint Mark = 0xFF7B7CAB;
            const int Rows = 5, Second = 4;
            (float x, float y) = (MathF.Floor(at.MidX) - 4, at.Top + 4);
            for (int row = 0; row < Rows; row++)
            {
                int lean = Math.Min(row, Rows - 1 - row);
                Shapes.Box(canvas, SKRect.Create(x + lean, y + row, 2, 1), Mark);
                Shapes.Box(canvas, SKRect.Create(x + Second + lean, y + row, 2, 1), Mark);
            }
        }
    }

    /// <summary>A menu's bar, its drop-down, and what its items show.</summary>
    public static void Menu(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int BarGround = 7, BarItem = 8, Ground = 9, Edge = 10, Check = 11, Gutter = 13, Item = 14, Separator = 15, SubMenu = 16, Bullet = 3;
        switch (part)
        {
            case BarGround:
                Shapes.Box(canvas, at, 0xFFFFFFFF);
                break;
            case Ground or Gutter:
                Shapes.Box(canvas, at, Surface);
                break;
            case Edge:
                Shapes.Box(canvas, at, Surface, SurfaceEdge);
                break;
            case BarItem or Item when state is Hot or Down or HotChecked:
                Shapes.Rounded(canvas, at, part == BarItem ? 2 : 0, 0xFFE5F3FF, 0xFFCCE8FF, 0xFFCCE8FF);
                break;
            case Separator:
                Shapes.Box(canvas, new SKRect(at.Left, at.Top + 3, at.Right, at.Top + 4), 0xFFD7D7D7);
                break;
            case SubMenu:
                Shapes.Line(canvas, Ink, 1.4f, [new(at.MidX - 2, at.MidY - 3.5f), new(at.MidX + 1.5f, at.MidY), new(at.MidX - 2, at.MidY + 3.5f)]);
                break;
            case Check when state < Bullet:
                Shapes.Line(canvas, Ink, 1.4f, [new(at.MidX - 4, at.MidY), new(at.MidX - 1, at.MidY + 3), new(at.MidX + 4.5f, at.MidY - 2.5f)]);
                break;
            case Check:
                Shapes.Box(canvas, SKRect.Create(MathF.Floor(at.MidX) - 2, MathF.Floor(at.MidY) - 2, 4, 4), Ink);
                break;
        }
    }

    /// <summary>A tip's ground, or a balloon's.</summary>
    public static void Tip(SKCanvas canvas, int part, SKRect at)
    {
        const int Plain = 1, Balloons = 4;
        if (part == Plain)
        {
            Shapes.Rounded(canvas, at, 3, Surface, SurfaceEdge, SurfaceEdge);
        }
        else if (part <= Balloons)
        {
            Shapes.Box(canvas, at, 0xFFFFFFFF, part == 3 ? 0xFF767676 : 0xFF000000);
        }
    }

    /// <summary>The small arrow over the title of the column a list is sorted by.</summary>
    public static void Sorted(SKCanvas canvas, bool up, uint color, SKRect at)
    {
        const float Half = 3.5f, Tall = 1.75f;
        float far = up ? Tall : -Tall;
        Shapes.Line(canvas, color, 1, [new(at.MidX - Half, at.MidY - 0.5f + far), new(at.MidX, at.MidY - 0.5f - far), new(at.MidX + Half, at.MidY - 0.5f + far)]);
    }

    /// <summary>Explorer's mark of a tree's row: right where what it holds is closed, down where it is open.</summary>
    public static void Branch(SKCanvas canvas, bool opened, uint color, SKRect at)
    {
        const float Wide = 1.6f;
        (float x, float y) = (MathF.Floor(at.MidX), MathF.Floor(at.MidY));
        Shapes.Line(canvas, color, Wide, opened ? [new(x - 3.5f, y - 1.5f), new(x + 0.5f, y + 2.5f), new(x + 4.5f, y - 1.5f)] : [new(x - 1.5f, y - 3.5f), new(x + 2.5f, y + 0.5f), new(x - 1.5f, y + 4.5f)]);
    }
}
