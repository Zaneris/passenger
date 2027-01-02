using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What stands round a window's client area, as Windows 11 frames one at 96 dots an inch: a title bar, an edge, scroll
/// bars; how much room each takes, and how it is drawn.</summary>
internal static class Frames
{
    public const int ScrollBar = 17;

    private const int Side = 8, TitleBar = 31, SizingSide = 7, DialogSide = 3, Menu = 20, ButtonWidth = 46;

    /// <summary>The room a frame takes at each side, scroll bars aside.</summary>
    public static Rect Around(uint style, uint extended)
    {
        bool titled = (style & Style.Caption) == Style.Caption;
        bool dialog = (style & Style.DialogFrame) != 0 || (extended & ExtendedStyle.DialogFrame) != 0;
        int plain = (style & Style.SizeFrame) != 0 ? SizingSide + ((style & Style.Border) != 0 ? 1 : 0) : dialog ? DialogSide : (style & Style.Border) != 0 ? 1 : 0;
        (int side, int top) = titled ? (Side, TitleBar) : (plain, plain);
        int edge = ((extended & ExtendedStyle.ClientEdge) != 0 ? 2 : 0) + ((extended & ExtendedStyle.StaticEdge) != 0 ? 1 : 0);
        return new Rect(side + edge, top + edge, side + edge, side + edge);
    }

    /// <summary>Which of the scroll bars its style gives it a window has room for: one down the side where it is as wide, and one across where it is higher.</summary>
    private static (bool Down, bool Across) BarsOf(Rect outer, uint style, uint extended)
    {
        Rect around = Around(style, extended);
        return ((style & Style.VerticalScroll) != 0 && outer.Width - around.Left - around.Right >= ScrollBar, (style & Style.HorizontalScroll) != 0 && outer.Height - around.Top - around.Bottom > ScrollBar);
    }

    /// <summary>The client area within a window's whole, its scroll bars' room taken.</summary>
    public static Rect Inner(Rect outer, uint style, uint extended)
    {
        Rect around = Around(style, extended);
        (bool down, bool across) = BarsOf(outer, style, extended);
        (int beside, bool atLeft) = (down ? ScrollBar : 0, (extended & ExtendedStyle.BarAtLeft) != 0);
        (int left, int top) = (outer.Left + around.Left + (atLeft ? beside : 0), outer.Top + around.Top);
        int right = outer.Right - around.Right - (atLeft ? 0 : beside);
        int bottom = outer.Bottom - around.Bottom - (across ? ScrollBar : 0);
        return new Rect(left, top, Math.Max(left, right), Math.Max(top, bottom));
    }

    /// <summary>A client area grown to the window it needs (AdjustWindowRectEx), which takes no scroll bars into account.</summary>
    public static Rect Outer(Rect client, uint style, bool menu, uint extended)
    {
        Rect around = Around(style, extended);
        return new Rect(client.Left - around.Left, client.Top - around.Top - (menu ? Menu : 0), client.Right + around.Right, client.Bottom + around.Bottom);
    }

    /// <summary>Where a window's bar that goes down begins: beside its client area at the right, or at the left in one read from the right.</summary>
    private static int DownBar(Window window) => window.HasExtended(ExtendedStyle.BarAtLeft) ? window.Client.Left - ScrollBar : window.Client.Right;

    /// <summary>Where on a window a point of the screen is (WM_NCHITTEST).</summary>
    public static int HitAt(Window window, Point at)
    {
        (int x, int y) = (at.X - window.Corner.X, at.Y - window.Corner.Y);
        // How far in from its foot and sides the frame of one that can't be sized counts as its client area.
        const int Within = 3;
        Rect client = window.Client;
        if (client.Holds(new Point(x, y)))
        {
            return Hit.Client;
        }
        if (window.Parent is not null && ChildFrame.PartAt(window, new Point(x, y)) is { } part)
        {
            return part;
        }
        if (ChildMenuBar.Of(window) is not null && y >= client.Top - ChildMenuBar.Height && y < client.Top)
        {
            return Hit.MenuBar;
        }
        bool besideRows = y >= client.Top && y < client.Bottom;
        bool belowColumns = x >= client.Left && x < client.Right;
        return window.Has(Style.VerticalScroll) && besideRows && x >= DownBar(window) && x < DownBar(window) + ScrollBar ? Hit.Down
            : window.Has(Style.HorizontalScroll) && belowColumns && y >= client.Bottom && y < client.Bottom + ScrollBar ? Hit.Across
            : ChildFrame.Has(window) && x >= Within && y <= window.Bounds.Height - Within && x <= window.Bounds.Width - Within ? Hit.Client : Hit.Border;
    }

    /// <summary>Draws a window's frame on its own pixels, its client area left alone, a themed control's lines round it where it has some.</summary>
    public static void Draw(Window window, ControlEdge? edge = null)
    {
        Point corner = window.PixelCorner;
        SKRegion visible = Painter.Showing(window, whole: true, clipChildren: false);
        visible.Op(window.Client.Offset(corner.X, corner.Y), SKRegionOperation.Difference);
        Draw(window, new DeviceContext(Painter.PixelsOf(window), corner.X, corner.Y, visible), edge);
    }

    public static void Draw(Window window, DeviceContext context, ControlEdge? edge = null)
    {
        bool titled = ChildFrame.Has(window);
        if (titled)
        {
            ChildFrame.Draw(window, context);
        }
        context.Draw(canvas => DrawEdge(canvas, window, edge, titled));
    }

    private static void DrawEdge(SKCanvas canvas, Window window, ControlEdge? edge, bool titled)
    {
        Rect whole = new(0, 0, window.Bounds.Width, window.Bounds.Height);
        if (titled)
        {
            // Its title bar's frame is drawn; what is sunken lies within that.
            if (window.HasExtended(ExtendedStyle.ClientEdge))
            {
                const int Edge = 2;
                Rect client = window.Client;
                ClassicEdge.Window(canvas, new Rect(client.Left - Edge, client.Top - Edge, client.Right + Edge + (window.Has(Style.VerticalScroll) ? ScrollBar : 0), client.Bottom + Edge + (window.Has(Style.HorizontalScroll) ? ScrollBar : 0)));
            }
        }
        else if (window.Has(Style.Caption))
        {
            DrawTitleBar(canvas, window, whole);
        }
        else if (window.HasExtended(ExtendedStyle.ClientEdge))
        {
            if (edge is { } themed)
            {
                Shapes.Box(canvas, whole, 0, themed.Line);
                Shapes.Box(canvas, new SKRect(1, 1, whole.Width - 1, whole.Height - 1), 0, themed.Inner);
                Shapes.Box(canvas, new SKRect(0, whole.Height - themed.FootHeight, whole.Width, whole.Height), themed.Foot);
            }
            else
            {
                ClassicEdge.Window(canvas, whole);
            }
        }
        else if (window.HasExtended(ExtendedStyle.StaticEdge))
        {
            ClassicEdge.Thin(canvas, whole);
        }
        else if (window.Parent is null && window.Has(Style.SizeFrame))
        {
            DrawSizedEdge(canvas, window.Client, whole);
        }
        else if (window.Parent is null && window.HasExtended(ExtendedStyle.DialogFrame))
        {
            ClassicEdge.Dialog(canvas, whole);
        }
        else if (window.Has(Style.Border))
        {
            Shapes.Box(canvas, whole, 0, (uint)SystemColors.Of(window.Class.Name == ListBox.OfCombo ? SystemColor.Highlight : SystemColor.WindowFrame));
        }
        if (ChildMenuBar.Of(window) is { } filling)
        {
            ChildMenuBar.Draw(canvas, window, filling);
        }
        DrawBars(canvas, window);
    }

    /// <summary>What Windows 11 shows of the border a form with no title bar is sized by: a light strip along the top and a thin line round that and the client area, which is seen through
    /// a little there and is of one color here. The rest is seen through, though it is there to be pressed.</summary>
    private static void DrawSizedEdge(SKCanvas canvas, Rect client, Rect whole)
    {
        const uint Light = 0xFFF3F3F3, Line = 0xFFACACAC;
        Shapes.Box(canvas, new SKRect(client.Left, 1, client.Right, client.Top), Light);
        Shapes.Box(canvas, new SKRect(client.Left - 1, 0, client.Right + 1, client.Bottom + 1), 0, Line);
    }

    private static void DrawTitleBar(SKCanvas canvas, Window window, SKRect whole)
    {
        const uint White = 0xFFFFFFFF, Ground = 0xFFF0F0F0;
        const int TextAt = 32, TextDown = 8, FontHeight = -12;
        Shapes.Box(canvas, new SKRect(0, 0, whole.Width, window.Client.Top), White);
        Shapes.Box(canvas, new SKRect(0, window.Client.Top, window.Client.Left, whole.Height), Ground);
        Shapes.Box(canvas, new SKRect(window.Client.Right, window.Client.Top, whole.Width, whole.Height), Ground);
        Shapes.Box(canvas, new SKRect(0, window.Client.Bottom, whole.Width, whole.Height), Ground);
        Face face = Face.Of("Segoe UI", FontHeight, 400, italic: false);
        using SKPaint ink = new() { IsAntialias = true, Color = SKColors.Black };
        face.Draw(canvas, window.Text, TextAt, TextDown + face.Ascent, ink, kerned: true, SKFontEdging.SubpixelAntialias);
        // Minimize, maximize and close, from the right.
        for (int i = 0; i < 3; i++)
        {
            const uint Black = 0xFF000000;
            float x = whole.Width - Side - (ButtonWidth * (3 - i)) + 18.5f;
            switch (i)
            {
                case 0 when window.Has(Style.MinimizeBox) || window.Has(Style.MaximizeBox):
                    Shapes.Box(canvas, new SKRect(x, 15, x + 10, 16), Black);
                    break;
                case 1 when window.Has(Style.MinimizeBox) || window.Has(Style.MaximizeBox):
                    Shapes.Box(canvas, new SKRect(x - 0.5f, 11, x + 9.5f, 21), 0, Black);
                    break;
                case 2 when window.Has(Style.SystemMenu):
                    Shapes.Line(canvas, Black, 1, [new(x, 11), new(x + 9, 20)]);
                    Shapes.Line(canvas, Black, 1, [new(x + 9, 11), new(x, 20)]);
                    break;
            }
        }
    }

    /// <summary>Where on the screen a scroll bar of a window is.</summary>
    public static Rect BarOf(Window window, bool upright)
    {
        Rect client = window.Client;
        return (upright ? new Rect(DownBar(window), client.Top, DownBar(window) + ScrollBar, client.Bottom) : new Rect(client.Left, client.Bottom, client.Right, client.Bottom + ScrollBar)).Offset(window.Corner.X, window.Corner.Y);
    }

    /// <summary>The scroll bars its style gives it, each thumb at its place.</summary>
    private static void DrawBars(SKCanvas canvas, Window window)
    {
        Rect client = window.Client;
        (bool down, bool across) = BarsOf(window.Bounds, window.Style, window.ExtendedStyle);
        if (down)
        {
            SKRect bar = new(DownBar(window), client.Top, DownBar(window) + ScrollBar, client.Bottom);
            DrawBar(canvas, window.Bars[1], bar, upright: true, window.HasDarkTheme);
        }
        if (across)
        {
            SKRect bar = new(client.Left, client.Bottom, client.Right, client.Bottom + ScrollBar);
            DrawBar(canvas, window.Bars[0], bar, upright: false, window.HasDarkTheme);
        }
        if (down && across)
        {
            Shapes.Box(canvas, new SKRect(DownBar(window), client.Bottom, DownBar(window) + ScrollBar, client.Bottom + ScrollBar), window.HasDarkTheme ? DarkParts.ButtonGround : 0xFFF0F0F0);
            if (window.Has(Style.SizeFrame))
            {
                DrawGrip(canvas, DownBar(window), client.Bottom);
            }
        }
    }

    /// <summary>The dots a window is sized by, in the corner its two scroll bars leave.</summary>
    private static void DrawGrip(SKCanvas canvas, int left, int top)
    {
        const uint Dot = 0xFFBFBFBF;
        const int Across = 6, Down = 7, Apart = 3, Size = 2, Rows = 3;
        for (int row = 0; row < Rows; row++)
        {
            for (int at = Rows - 1 - row; at < Rows; at++)
            {
                (int x, int y) = (left + Across + (Apart * at), top + Down + (Apart * row));
                Shapes.Box(canvas, new SKRect(x, y, x + Size, y + Size), Dot);
            }
        }
    }

    /// <summary>A scroll bar as Windows 11 shows one nobody points at: a thin thumb alone, or its two arrows where it has nowhere to
    /// go, a light line along the side its window's client area is on.</summary>
    public static void DrawBar(SKCanvas canvas, ScrollBar held, SKRect bar, bool upright, bool dark)
    {
        const uint Thumb = 0xFF858585;
        (uint ground, uint light, uint arrows) = dark ? (DarkParts.Bar, DarkParts.Bar, DarkParts.OffArrow) : (0xFFF0F0F0, 0xFFFFFFFF, 0xFFA4A4A4);
        const float Thin = 2, Beside = 8, ArrowHalf = 4.5f;
        Shapes.Box(canvas, bar, ground);
        Shapes.Box(canvas, upright ? new SKRect(bar.Left, bar.Top, bar.Left + 1, bar.Bottom) : new SKRect(bar.Left, bar.Top, bar.Right, bar.Top + 1), light);
        float length = upright ? bar.Height : bar.Width;
        if (held.Disabled || held.Page >= held.Span)
        {
            Shapes.Arrow(canvas, upright ? new SKRect(bar.Left, bar.Top, bar.Right, bar.Top + ScrollBar) : new SKRect(bar.Left, bar.Top, bar.Left + ScrollBar, bar.Bottom), upright ? Pointing.Up : Pointing.Left, arrows, ArrowHalf);
            Shapes.Arrow(canvas, upright ? new SKRect(bar.Left, bar.Bottom - ScrollBar, bar.Right, bar.Bottom) : new SKRect(bar.Right - ScrollBar, bar.Top, bar.Right, bar.Bottom), upright ? Pointing.Down : Pointing.Right, arrows, ArrowHalf);
            return;
        }
        if (BarParts.Of(held, (int)length, drawn: true) is not { HasThumb: true } parts)
        {
            return;
        }
        using SKPaint paint = new() { IsAntialias = true, Color = new SKColor(Thumb) };
        canvas.DrawRoundRect(upright ? SKRect.Create(bar.Left + Beside, bar.Top + parts.At, Thin, parts.Thumb) : SKRect.Create(bar.Left + parts.At, bar.Top + Beside, parts.Thumb, Thin), Thin / 2, Thin / 2, paint);
    }
}
