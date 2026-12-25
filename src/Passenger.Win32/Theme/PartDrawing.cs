using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The theme's parts drawn as shapes in the colors Windows 11's light theme has there.</summary>
internal static class PartDrawing
{
    private const uint Accent = 0xFF0078D4, Pressed = 0xFF005FB7, HotFill = 0xFFE5F1FB, PressedFill = 0xFFCCE4F7, White = 0xFFFFFFFF, Ground = 0xFFF0F0F0, Page = 0xFFF9F9F9, Faint = 0xFFE5E5E5,
        Groove = 0xFFE7EAEA, Black = 0xFF000000;

    /// <summary>A part's states, most of its kinds': at rest, under the pointer, pressed, greyed.</summary>
    private const int Rest = 1, Hot = 2, Down = 3, Disabled = 4;

    /// <summary>The last of a list box's parts that are its edge.</summary>
    private const int ListEdges = 4;

    /// <summary>A part as the light theme has it, or as the dark one does where that is another.</summary>
    public static void Draw(SKCanvas canvas, string windowClass, int part, int state, SKRect at, bool dark)
    {
        if (dark && DarkParts.Draws(canvas, windowClass, part, state, at))
        {
            return;
        }
        switch (windowClass)
        {
            case "BUTTON":
                Button(canvas, part, state, at);
                break;
            case "EDIT":
                Edit(canvas, part, state, at);
                break;
            case "LISTBOX" when part <= ListEdges:
                // An edge with scroll bars, or without: the same.
                Shapes.Box(canvas, at, White, state switch { Hot => 0xFF171717, Down => 0xFF0078D7, Disabled => 0xFFCCCCCC, _ => 0xFF7A7A7A });
                break;
            case "LISTBOX":
                // A row chosen.
                Shapes.Box(canvas, at, 0xFF3399FF);
                break;
            case "COMBOBOX":
                ComboBox(canvas, part, state, at);
                break;
            case "HEADER" or "ITEMSVIEW::HEADER" when part == 1:
                Shapes.Box(canvas, at, state switch { Hot => 0xFFD9EBF9, Down => 0xFFBCDCF4, _ => White });
                if (state == Rest)
                {
                    Shapes.Box(canvas, new SKRect(at.Right - 1, at.Top, at.Right, at.Bottom), Faint);
                }
                break;
            case "PROGRESS":
                const int Bar = 1, UprightBar = 2, Trough = 11, UprightTrough = 12;
                const int Filled = 5, UprightFilled = 6;
                bool empty = part is Bar or UprightBar or Trough or UprightTrough;
                // A bar on its way, failed, held up and part done.
                uint filled = part is Filled or UprightFilled ? state switch { 2 => 0xFFC42B1C, 3 => 0xFF9D5D00, 4 => 0xFF0070CB, _ => 0xFF0F7B0F } : 0xFF06B025;
                Shapes.Box(canvas, at, empty ? 0xFFE6E6E6 : filled, empty ? 0xFFBCBCBC : 0);
                break;
            case "TAB":
                const int Pane = 9, Body = 10;
                Shapes.Box(canvas, at, part is Pane or Body || state == Down ? Page : Ground, part == Body ? 0 : Faint);
                break;
            case "SPIN":
                Spin(canvas, part, state, at);
                break;
            case "SCROLLBAR":
                ScrollBar(canvas, part, at, Ground, 0xFF606060, state);
                break;
            case "TRACKBAR":
                const int Track = 1, UprightTrack = 2;
                if (part is Track or UprightTrack)
                {
                    Shapes.Box(canvas, at, Groove, 0xFFD6D6D6);
                }
                else
                {
                    Thumb(canvas, part, state, at);
                }
                break;
            case "TREEVIEW" when part == 2:
                const int Side = 9;
                Glyph(canvas, SKRect.Create(at.Left + MathF.Floor((at.Width - Side) / 2), at.Top + MathF.Floor((at.Height - Side) / 2), Side, Side), closed: state != Hot);
                break;
            case "EXPLORER::TREEVIEW" when part is 2 or 4:
                BarDrawing.Branch(canvas, opened: state == Hot, (state == Hot) != (part == 4) ? 0xFF2B2C2D : 0xFF8B8B8B, at);
                break;
            case "TOOLBAR":
                BarDrawing.Tools(canvas, part, state, at);
                break;
            case "STATUS":
                BarDrawing.Status(canvas, part, state, at);
                break;
            case "REBAR":
                BarDrawing.Band(canvas, part, at);
                break;
            case "MENU":
                BarDrawing.Menu(canvas, part, state, at);
                break;
            case "TOOLTIP":
                BarDrawing.Tip(canvas, part, at);
                break;
            default:
                Failures.Once($"The theme's {windowClass} part {part} is drawn as a plain ground");
                Shapes.Box(canvas, at, Ground);
                break;
        }
    }

    /// <summary>One of two buttons side by side, each a line apart from what is round them but not from the other.</summary>
    private static void Spin(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int Up = 1, Below = 2, Next = 3;
        (float first, float last) = (part is Below or Next ? 0 : 1, part is Below or Next ? 1 : 0);
        SKRect button = part is Up or Below ? new SKRect(at.Left + 1, at.Top + first, at.Right - 1, at.Bottom - last) : new SKRect(at.Left + first, at.Top + 1, at.Right - last, at.Bottom - 1);
        Shapes.Box(canvas, at, Ground);
        (uint fill, uint edge, uint foot) = state switch { Hot => (HotFill, Accent, Accent), Down => (PressedFill, 0xFFD2D2D2, 0xFFBCBCBC), Disabled => (0xFFF3F3F3, 0xFFE5E5E5, 0xFFE5E5E5), _ => (0xFFFAFAFA, 0xFFD2D2D2, 0xFFBCBCBC) };
        Shapes.Box(canvas, button, fill, edge);
        Shapes.Box(canvas, new SKRect(button.Left, button.Bottom - 1, button.Right, button.Bottom), foot);
        Shapes.Arrow(canvas, button, part switch { Up => Pointing.Up, Below => Pointing.Down, Next => Pointing.Right, _ => Pointing.Left }, state == Disabled ? 0xFF9B9B9B : 0xFF1A1A1A);
    }

    private static void Button(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int Push = 1, Radio = 2, Check = 3, Group = 4, Default = 5;
        switch (part)
        {
            case Push:
                (uint fill, uint edge, uint foot) = state switch
                {
                    Hot => (0xFFE0EEF9, Accent, 0xFF006BBE), Down => (PressedFill, 0xFF005499, 0xFF005499), Disabled => (Page, 0xFFE9E9E9, 0xFFE9E9E9), Default or Default + 1 => (0xFFFDFDFD, Accent, 0xFF006BBE),
                    _ => (0xFFFDFDFD, 0xFFD0D0D0, 0xFFBABABA),
                };
                SKRect inner = at;
                inner.Inflate(-1, -1);
                Shapes.Rounded(canvas, inner, 4, fill, edge, foot);
                break;
            case Radio or Check:
                Mark(canvas, part == Radio, state, at, Marks);
                break;
            case Group:
                Shapes.Box(canvas, at, 0, 0xFFDCDCDC);
                break;
        }
    }

    private static readonly MarkColors Marks = new(On: [0xFF005FB8, 0xFF196EBF, 0xFF327EC5, 0xFFC3C3C3], Ring: [0xFF626262, 0xFF626262, 0xFFC3C3C3, 0xFFC3C3C3], Ground: [0xFFF3F3F3, 0xFFEAEAEA, 0xFFE2E2E2, Page], Sign: [White, White, 0xBEFFFFFF, White]);

    /// <summary>A radio button's or a check box's mark: off, on or in between, each with the four states of any part.</summary>
    public static void Mark(SKCanvas canvas, bool round, int kindAndState, SKRect at, MarkColors colors)
    {
        const int Off = 0, On = 1, Side = 13, StatesOfEach = 4;
        (int kind, int state) = Math.DivRem(Math.Max(0, kindAndState - 1), StatesOfEach);
        at = at.Width > Side && at.Height > Side ? SKRect.Create(MathF.Round(at.MidX - (Side / 2f)), MathF.Round(at.MidY - (Side / 2f)), Side, Side) : at;
        uint ring = kind == Off ? colors.Ring[state] : colors.On[state];
        Shapes.Rounded(canvas, at, round ? at.Width / 2 : 2.5f, kind == Off ? colors.Ground[state] : ring, ring, ring);
        if (kind == Off)
        {
            return;
        }
        uint white = colors.Sign[state];
        float unit = at.Width / Side;
        if (kind == On && !round)
        {
            Shapes.Line(canvas, white, 0.9f * unit, [new(at.Left + (3.4f * unit), at.Top + (6.9f * unit)), new(at.Left + (5.4f * unit), at.Top + (8.9f * unit)), new(at.Left + (9.6f * unit), at.Top + (4.7f * unit))]);
            return;
        }
        using SKPaint mark = new() { IsAntialias = true, Color = new SKColor(white) };
        if (kind == On)
        {
            canvas.DrawCircle(at.MidX, at.MidY, (state + 1) switch { Hot => 2.9f, Down => 1.9f, _ => 2.5f } * unit, mark);
        }
        else
        {
            canvas.DrawRoundRect(new SKRect(at.Left + (3.5f * unit), at.MidY - (0.5f * unit), at.Right - (3.5f * unit), at.MidY + (0.5f * unit)), 0.5f, 0.5f, mark);
        }
    }

    private static void Edit(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int Text = 1;
        if (part == Text)
        {
            Shapes.Box(canvas, at, state == Disabled ? 0xFFB1CEED : White, 0xFFABADB3);
            return;
        }
        (uint ground, uint line) = state switch { Hot => (0xFFFAFAFA, 0xFF838383), Down => (White, 0xFF0067C0), Disabled => (0xFFFBFBFB, 0xFFEDEDED), _ => (0xFFFEFEFE, 0xFF838383) };
        Shapes.Box(canvas, at, ground, 0xFFECECEC);
        Shapes.Box(canvas, new SKRect(at.Left, at.Bottom - (state == Down ? 2 : 1), at.Right, at.Bottom), line);
    }

    private static void ComboBox(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int Arrow = 1, Border = 4, ReadOnly = 5, ArrowRight = 6, ArrowLeft = 7;
        const float Radius = 1.5f;
        switch (part)
        {
            case Arrow or ReadOnly:
                (uint face, uint rim, uint under) = state switch { Hot => (HotFill, Accent, Accent), Down => (PressedFill, Pressed, Pressed), Disabled => (0xFFFAFAFA, 0xFFEAEAEA, 0xFFEAEAEA), _ => (0xFFFDFDFD, 0xFFD2D2D2, 0xFFBCBCBC) };
                Shapes.Rounded(canvas, at, Radius, face, rim, under);
                if (part == Arrow)
                {
                    Shapes.Chevron(canvas, Middle(at), 0xFF6E6E6E, 1.2f);
                }
                break;
            case ArrowRight or ArrowLeft:
                if (state is Hot or Down)
                {
                    uint edge = state == Hot ? Accent : Pressed;
                    Shapes.Rounded(canvas, at, Radius, state == Hot ? HotFill : PressedFill, edge, edge);
                }
                Shapes.Chevron(canvas, Middle(at), state == Disabled ? 0xFFBFBFBF : 0xFF323232, 1.6f);
                break;
            case Border:
                Shapes.Box(canvas, at, state switch { Hot => 0xFFFCFCFC, Disabled => 0xFFFEFEFE, _ => White }, state switch { Down => Accent, Disabled => 0xFFC8C8C8, _ => 0xFF8D8D8D });
                break;
            default:
                Shapes.Box(canvas, at, White);
                break;
        }
    }

    /// <summary>The middle of a box as wide as a drop-down's button, where its arrow stands.</summary>
    public static SKRect Middle(SKRect at)
    {
        const int Button = 17;
        return SKRect.Create(at.Left + MathF.Floor((at.Width - Button) / 2), at.Top, Button, at.Height);
    }

    /// <summary>A track bar's thumb: a plain one fills its box, one that points is eleven pixels by nineteen in its middle.</summary>
    private static void Thumb(SKCanvas canvas, int part, int state, SKRect at)
    {
        const int PointsDown = 4, PointsUp = 5, PointsLeft = 7, PointsRight = 8, Short = 11, Long = 19, Point = 5;
        uint color = state switch { Hot => 0xFF171717, Down or 5 => 0xFFCCCCCC, _ => 0xFF0078D7 };
        if (part is not (PointsDown or PointsUp or PointsLeft or PointsRight))
        {
            Shapes.Box(canvas, at, color);
            return;
        }
        bool upright = part is PointsDown or PointsUp;
        (int width, int height) = upright ? (Short, Long) : (Long, Short);
        SKRect box = SKRect.Create(at.Left + MathF.Floor((at.Width - width) / 2), at.Top + MathF.Floor((at.Height - height) / 2), width, height);
        SKPoint[] corners = part switch
        {
            PointsDown => [new(box.Left, box.Top), new(box.Right, box.Top), new(box.Right, box.Bottom - Point), new(box.MidX, box.Bottom), new(box.Left, box.Bottom - Point)],
            PointsUp => [new(box.MidX, box.Top), new(box.Right, box.Top + Point), new(box.Right, box.Bottom), new(box.Left, box.Bottom), new(box.Left, box.Top + Point)],
            PointsLeft => [new(box.Left, box.MidY), new(box.Left + Point, box.Top), new(box.Right, box.Top), new(box.Right, box.Bottom), new(box.Left + Point, box.Bottom)],
            _ => [new(box.Left, box.Top), new(box.Right - Point, box.Top), new(box.Right, box.MidY), new(box.Right - Point, box.Bottom), new(box.Left, box.Bottom)],
        };
        Shapes.Polygon(canvas, color, corners);
    }

    public static void ScrollBar(SKCanvas canvas, int part, SKRect at, uint ground, uint arrow, int state)
    {
        const int ArrowButton = 1, Thumb = 2, UprightThumb = 3;
        Shapes.Box(canvas, at, ground);
        if (part == ArrowButton)
        {
            // Four states for each way it points, up first.
            const int EachWay = 4, Ways = 16;
            if (state <= Ways)
            {
                Shapes.Arrow(canvas, at, (Pointing)((state - 1) / EachWay), arrow);
            }
        }
        else if (part is Thumb or UprightThumb)
        {
            DrawThumb(canvas, at, upright: part == UprightThumb);
        }
    }

    /// <summary>A scroll bar's thumb as one no pointer is over shows it: thin, in the middle of its bar.</summary>
    public static void DrawThumb(SKCanvas canvas, SKRect at, bool upright)
    {
        using SKPaint thumb = new() { Color = new SKColor(0xFF858585), IsAntialias = true };
        canvas.DrawRoundRect(upright ? new SKRect(at.MidX - 1, at.Top, at.MidX + 1, at.Bottom) : new SKRect(at.Left, at.MidY - 1, at.Right, at.MidY + 1), 1, 1, thumb);
    }

    /// <summary>A tree's button: a box with a line across, and one down where what it holds is closed.</summary>
    public static void Glyph(SKCanvas canvas, SKRect at, bool closed)
    {
        const uint Upper = 0xFFFAFBFB, Middle = 0xFFEDEDEC, Lower = 0xFFE3E3E3, Edge = 0xFF919191, Sign = 0xFF4B63A7;
        Shapes.Box(canvas, at, Upper);
        Shapes.Box(canvas, new SKRect(at.Left, at.MidY - 0.5f, at.Right, at.Bottom), Middle);
        Shapes.Box(canvas, new SKRect(at.Left, at.MidY + 1.5f, at.Right, at.Bottom), Lower);
        Shapes.Box(canvas, at, 0, Edge);
        Shapes.Box(canvas, new SKRect(at.Left + 2, at.MidY - 0.5f, at.Right - 2, at.MidY + 0.5f), Sign);
        if (closed)
        {
            Shapes.Box(canvas, new SKRect(at.MidX - 0.5f, at.Top + 2, at.MidX + 0.5f, at.Bottom - 2), Sign);
        }
    }
}
