using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The frame with a title bar round a window that stands in another, which no system draws for it: where its parts are, and how
/// Windows 11 draws one, light in a dark app too.</summary>
internal static class ChildFrame
{
    private const int ButtonWidth = 32, ButtonHeight = 18, ButtonStep = 34, ToolButton = 16, IconSize = 16, TitleSide = 8, Corner = 18, CornerDown = 8;

    /// <summary>A small window's frame is thinner: how much nearer its buttons are to the edge on the right, and to the top.</summary>
    private const int Nearer = 5, Higher = 5;

    /// <summary>How far the title's own pixels are cut at each corner of the top, row by row.</summary>
    private static readonly int[] Cut = [4, 2, 1, 1];

    public static bool Has(Window window) => window.Parent is not null && window.Has(Style.Caption);

    /// <summary>The buttons at the title's right end, none for a window with no menu of its own, only one to close it for a tool window.</summary>
    private static IEnumerable<(int Part, Rect Place)> Buttons(Window window)
    {
        if (!window.Has(Style.SystemMenu))
        {
            yield break;
        }
        bool isSmall = window.Has(Style.Minimize);
        (int right, int top) = (window.Bounds.Width - 10 + (isSmall ? Nearer : 0), 10 - (isSmall ? Higher : 0));
        if (window.HasExtended(ExtendedStyle.ToolWindow))
        {
            yield return (Hit.Close, new Rect(right - 1 - ToolButton, top + 1, right - 1, top + 1 + ToolButton));
            yield break;
        }
        yield return (Hit.Close, new Rect(right - ButtonWidth, top, right, top + ButtonHeight));
        if (window.Has(Style.MinimizeBox) || window.Has(Style.MaximizeBox))
        {
            yield return (Hit.Largest, new Rect(right - ButtonStep - ButtonWidth, top, right - ButtonStep, top + ButtonHeight));
            yield return (Hit.Smallest, new Rect(right - (2 * ButtonStep) - ButtonWidth, top, right - (2 * ButtonStep), top + ButtonHeight));
        }
    }

    /// <summary>Its icon's place; none for a dialog's or a tool window's frame.</summary>
    private static Rect? IconAt(Window window)
    {
        if (!window.Has(Style.SystemMenu) || window.HasExtended(ExtendedStyle.DialogFrame) || window.HasExtended(ExtendedStyle.ToolWindow))
        {
            return null;
        }
        (int left, int top) = window.Has(Style.Minimize) ? (5, 6) : (10, 11);
        return new Rect(left, top, left + IconSize, top + IconSize);
    }

    /// <summary>Whether a button of a title does what it is for: one of the two beside the one that closes may be there for the other's sake alone.</summary>
    public static bool IsOn(Window window, int part) => part switch
    {
        Hit.Close => MenuCalls.MayClose(window), Hit.Smallest => window.Has(Style.MinimizeBox) || window.Has(Style.Minimize), Hit.Largest => window.Has(Style.MaximizeBox), _ => true,
    };

    /// <summary>The part of the frame a point of the window is on (HT), its client area aside; none where it is on none of these.</summary>
    public static int? PartAt(Window window, Point at)
    {
        const int Around = 1;
        bool isSmall = window.Has(Style.Minimize);
        if (window.Has(Style.SizeFrame) && !isSmall && !window.Has(Style.Maximize) && EdgeAt(window, at) is { } edge)
        {
            return edge;
        }
        if ((!Has(window) && !isSmall) || at.Y < 0 || at.Y >= (isSmall ? window.Bounds.Height : TitleFoot(window)))
        {
            return null;
        }
        foreach ((int part, Rect place) in Buttons(window))
        {
            // Each takes a little more than it shows, the one that closes the most.
            (int before, int after) = part switch { Hit.Close => window.HasExtended(ExtendedStyle.ToolWindow) ? (2, 3) : (Around, 2), Hit.Largest => (0, Around), _ => (Around, 0) };
            if (at.X >= place.Left - before && at.X < place.Right + after && at.Y >= place.Top - Around && at.Y < place.Bottom + Around)
            {
                return part;
            }
        }
        if (IconAt(window) is { } icon && at.X >= icon.Left - 2 && at.X < icon.Right + Around && at.Y >= icon.Top - Around && at.Y < icon.Bottom + Around)
        {
            return Hit.OwnMenu;
        }
        // Beside what stands in the title, an edge reaches as far in as a corner does.
        bool reaches = window.Has(Style.SizeFrame) && !isSmall && !window.Has(Style.Maximize) && !window.HasExtended(ExtendedStyle.ToolWindow);
        return reaches && at.X <= Corner ? Hit.Left : reaches && at.X >= window.Bounds.Width - Corner ? Hit.Right : Hit.Title;
    }

    /// <summary>Where a title bar ends, above what is sunken.</summary>
    private static int TitleFoot(Window window) => Frames.Around(window.Style, 0).Top;

    /// <summary>The edge or corner a window is sized by at a point of its frame; a corner reaches further along the sides of one with no title, and
    /// a tool window's title is thinner edged.</summary>
    private static int? EdgeAt(Window window, Point at)
    {
        const int Untitled = 29, ToolSide = 3, ToolDown = 17, ToolAcross = 15;
        (int width, int height, int side) = (window.Bounds.Width, window.Bounds.Height, Frames.Around(window.Style & ~Style.Border, 0).Left);
        bool titled = Has(window), tool = titled && window.HasExtended(ExtendedStyle.ToolWindow) && at.Y < window.Client.Top;
        side = tool ? ToolSide : titled ? CornerDown : side;
        (int across, int down) = tool ? (ToolAcross, ToolDown) : titled ? (Corner, side) : (Untitled, Untitled);
        bool upper = at.Y < side + (titled && !tool ? 1 : 0), lower = at.Y >= height - side, before = at.X < side, after = at.X >= width - side;
        if (!upper && !lower && !before && !after)
        {
            return null;
        }
        bool left = before || ((upper || lower) && at.X < across + (upper && titled && !tool ? 1 : 0)), right = after || ((upper || lower) && at.X >= width - across + (titled && (lower || tool) ? 1 : 0));
        upper |= at.Y < down && (before || after);
        lower |= at.Y >= height - down && (before || after);
        return upper ? left ? Hit.TopLeft : right ? Hit.TopRight : Hit.Top : lower ? left ? Hit.FootLeft : right ? Hit.FootRight : Hit.Foot : left ? Hit.Left : Hit.Right;
    }

    /// <summary>What a window shows of its whole: all but the corners its title is rounded at; null where it has no such frame, or square ones as a tool window.</summary>
    public static SKRegion? Outline(Window window)
    {
        if (!Has(window) || window.Has(Style.Maximize) || window.HasExtended(ExtendedStyle.ToolWindow))
        {
            return null;
        }
        SKRegion whole = new(new SKRectI(0, 0, window.Bounds.Width, window.Bounds.Height));
        for (int row = 0; row < Cut.Length; row++)
        {
            whole.Op(new SKRectI(0, row, Cut[row], row + 1), SKRegionOperation.Difference);
            whole.Op(new SKRectI(window.Bounds.Width - Cut[row], row, window.Bounds.Width, row + 1), SKRegionOperation.Difference);
        }
        return whole;
    }

    /// <summary>A button's colors: its line and the light one within, its upper half and its lower, each from top to foot, and its sign's line and light.</summary>
    private readonly record struct Look(uint Line, uint Light, uint Upper, uint Middle, uint Lower, uint Foot, uint Sign, uint SignTop = 0xFFFFFFFF, uint SignFoot = 0xFFD7D7D7);

    private static readonly Look Lit = new(0xFF61718A, 0xFFDDE7F2, 0xFFC3D4E7, 0xFFBED3E8, 0xFF98B1CC, 0xFFB7D0E9, 0xFF535666), Unlit = new(0xFF858FAA, 0xFFD4DEE8, 0xFFBDCBDA, 0xFFC3D0E0, 0xFFC5D3E3, 0xFFCEDCEB, 0xFF535666),
        Off = new(0xFF879CB6, 0xFFC4D6E9, 0xFFB5CAE1, 0xFFB5CDE4, 0xFFA3BCD7, 0xFFB7D0E9, 0xFF636363, 0xFFD7D7D7), Hot = new(0xFF515E6C, 0xFFCDE6F8, 0xFFAAD5F3, 0xFF81C0EA, 0xFF2D73A3, 0xFF28B0E3, 0xFF535666),
        Pressed = new(0xFF515E6C, 0xFFA2B4C1, 0xFF7F9AAC, 0xFF5D778C, 0xFF203B52, 0xFF29A2A4, 0xFF535666), Closes = new(0xFF431422, 0xFFEEC8C1, 0xFFE9A99C, 0xFFDF9587, 0xFFB8432C, 0xFFD27F6E, 0xFF535666),
        HotCloses = new(0xFF431422, 0xFFFDE0D8, 0xFFFCC8BF, 0xFFFAA89A, 0xFFD22302, 0xFFE5934D, 0xFF535666), PressedCloses = new(0xFF431422, 0xFFDDC7B4, 0xFFC49982, 0xFFB37B63, 0xFF7D1700, 0xFFB98C47, 0xFF535666);

    public static void Draw(Window window, DeviceContext context)
    {
        bool lit = window.IsLit;
        Rect whole = new(0, 0, window.Bounds.Width, window.Bounds.Height), client = window.Client;
        context.Draw(canvas =>
        {
            Ground(canvas, window, whole, lit);
            foreach ((int part, Rect place) in Buttons(window))
            {
                Button(canvas, window, part, place, lit);
            }
            if (IconAt(window) is { } icon)
            {
                DrawIcon(canvas, window, icon);
            }
        });
        int left = IconAt(window)?.Right + 4 ?? TitleSide;
        int right = Buttons(window).Select(button => button.Place.Left - 4).DefaultIfEmpty(whole.Width - TitleSide).Min();
        int foot = window.Has(Style.Minimize) ? whole.Height : client.Top;
        const int FontHeight = -12;
        SKColor before = context.State.TextColor;
        const uint Dimmed = 0xFF999999, Black = 0xFF000000;
        context.State.TextColor = new SKColor(lit ? Black : Dimmed);
        int mode = context.State.BackMode;
        context.State.BackMode = DeviceContextState.Transparent;
        new Lines(Face.Of("Segoe UI", FontHeight, 400, italic: false), window.Text, new Rect(left, window.Has(Style.Minimize) ? 0 : CornerDown, right, foot), TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.EndEllipsis | TextFormat.NoPrefix).Draw(context);
        (context.State.TextColor, context.State.BackMode) = (before, mode);
    }

    public static void DrawIcon(SKCanvas canvas, Window window, Rect at)
    {
        if ((Handles.Of<GdiIcon>(window.SmallIcon) ?? Handles.Of<GdiIcon>(window.LargeIcon)) is { } picture)
        {
            using SKImage image = SKImage.FromBitmap(picture.Picture);
            canvas.DrawImage(image, at, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
    }

    /// <summary>The title's ground and the frame's, darker lines round them, a light one within, which shines at the right and the foot of the active one.</summary>
    private static void Ground(SKCanvas canvas, Window window, Rect whole, bool lit)
    {
        const uint LitSide = 0xFFB9D1EA, UnlitSide = 0xFFD7E4F2, UnlitLight = 0xFFE9ECF3, UnlitLine = 0xFF4D4D4D, TitleLine = 0xFF343434, White = 0xFFFFFFFF, Shine = 0xFF28CFE4, ShineTop = 0xFFC1EEF5;
        int title = window.Has(Style.Minimize) ? whole.Height : window.Client.Top;
        SKRect all = whole;
        Shapes.Box(canvas, all, lit ? LitSide : UnlitSide);
        SKRect top = new(0, 0, whole.Width, title);
        using (SKShader shade = SKShader.CreateLinearGradient(new SKPoint(0, 1), new SKPoint(0, title), lit ? [new SKColor(0xFF98B4D0), new SKColor(0xFFA4BED9), new SKColor(LitSide)] : [new SKColor(0xFFBFCDDB), new SKColor(0xFFC8D6E4), new SKColor(UnlitSide)], [0, 0.42f, 1], SKShaderTileMode.Clamp))
        using (SKPaint paint = new() { Shader = shade })
        {
            canvas.DrawRect(top, paint);
        }
        if (window.Has(Style.Maximize))
        {
            return;
        }
        const float Round = 5.5f, Half = 0.5f;
        float round = window.HasExtended(ExtendedStyle.ToolWindow) ? 0 : Round;
        using SKPaint line = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1, Color = new SKColor(lit ? White : UnlitLight) };
        using SKPath inner = Outlined(1 + Half, Math.Max(0, round - 1)), outer = Outlined(Half, round);
        canvas.DrawPath(inner, line);
        if (lit)
        {
            using SKShader shine = SKShader.CreateLinearGradient(new SKPoint(0, 3), new SKPoint(0, title), [new SKColor(ShineTop), new SKColor(0xFF3FCEF2)], SKShaderTileMode.Clamp);
            using SKPaint bright = new() { Shader = shine };
            canvas.DrawRect(new SKRect(whole.Width - 2, 3, whole.Width - 1, whole.Height - 1), bright);
            Shapes.Box(canvas, new SKRect(2, whole.Height - 2, whole.Width - 1, whole.Height - 1), Shine);
        }
        line.Color = new SKColor(lit ? TitleLine : UnlitLine);
        canvas.DrawPath(outer, line);
        if (lit)
        {
            // Below its title the active one's line is black.
            const uint Black = 0xFF000000;
            Shapes.Box(canvas, new SKRect(0, title, 1, whole.Height), Black);
            Shapes.Box(canvas, new SKRect(whole.Width - 1, title, whole.Width, whole.Height), Black);
            Shapes.Box(canvas, new SKRect(0, whole.Height - 1, whole.Width, whole.Height), Black);
        }

        SKPath Outlined(float within, float radius)
        {
            (float right, float foot) = (whole.Width - within, whole.Height - within);
            using SKPathBuilder path = new();
            path.MoveTo(within, foot);
            path.LineTo(within, within + radius);
            path.QuadTo(within, within, within + radius, within);
            path.LineTo(right - radius, within);
            path.QuadTo(right, within, right, within + radius);
            path.LineTo(right, foot);
            path.Close();
            return path.Detach();
        }
    }

    private static void Button(SKCanvas canvas, Window window, int part, Rect place, bool lit)
    {
        bool isPressed = window.PressedPart == part, isHot = window.HotPart == part && window.PressedPart is null, closes = part == Hit.Close;
        if (window.HasExtended(ExtendedStyle.ToolWindow))
        {
            ToolCross(canvas, place, lit, isHot, isPressed);
            return;
        }
        Look look = !IsOn(window, part) ? Off : isPressed ? closes ? PressedCloses : Pressed : isHot ? closes ? HotCloses : Hot : !lit ? Unlit : closes ? Closes : Lit;
        SKRect all = place;
        const float Round = 2;
        Shapes.Rounded(canvas, all, Round, look.Light, look.Line, look.Line);
        if (!closes || !lit)
        {
            // Its lines at the sides grow a shade lighter towards the foot, as its ground does.
            const uint Lighter = 0x050505;
            foreach ((float at, uint color) in new[] { (all.Left, look.Line), (all.Right - 1, look.Line), (all.Left + 1, look.Light - Lighter), (all.Right - 2, look.Light - Lighter) })
            {
                Shade(new SKRect(at, all.Top + 2, at + 1, all.Bottom - 2), color, color + (color == look.Line ? Lighter : 2 * Lighter));
            }
        }
        float middle = all.Top + 8;
        Shade(new SKRect(all.Left + 2, all.Top + 2, all.Right - 2, middle), look.Upper, look.Middle);
        Shade(new SKRect(all.Left + 2, middle, all.Right - 2, all.Bottom - 2), look.Lower, look.Foot, even: 0.3f);
        if (closes)
        {
            Cross(all.Left + 15.5f, all.Top + 8.5f);
        }
        else if (window.Has(part == Hit.Largest ? Style.Maximize : Style.Minimize))
        {
            Sign(new SKRect(all.Left + 13, all.Top + 3, all.Left + 21, all.Top + 11));
            Sign(new SKRect(all.Left + 9, all.Top + 6, all.Left + 17, all.Top + 14), new SKRect(all.Left + 11, all.Top + 9, all.Left + 15, all.Top + 12));
        }
        else if (part == Hit.Largest)
        {
            Sign(new SKRect(all.Left + 10, all.Top + 4, all.Left + 21, all.Top + 13), new SKRect(all.Left + 13, all.Top + 7, all.Left + 18, all.Top + 10));
        }
        else
        {
            Sign(new SKRect(all.Left + 10, all.Top + 8, all.Left + 21, all.Top + 13));
        }

        // From one color to another, the first kept for a part of the way.
        void Shade(SKRect at, uint from, uint to, float even = 0)
        {
            using SKShader shade = SKShader.CreateLinearGradient(new SKPoint(0, at.Top), new SKPoint(0, at.Bottom), [new SKColor(from), new SKColor(from), new SKColor(to)], [0, even, 1], SKShaderTileMode.Clamp);
            using SKPaint paint = new() { Shader = shade };
            canvas.DrawRect(at, paint);
        }

        void Sign(SKRect at, SKRect? hole = null)
        {
            const float Soft = 1;
            Shapes.Rounded(canvas, at, Soft, look.SignTop, look.Sign, look.Sign);
            Shade(new SKRect(at.Left + 1, at.Top + 1, at.Right - 1, at.Bottom - 1), look.SignTop, look.SignFoot);
            if (hole is { } open)
            {
                Shapes.Box(canvas, open, look.Lower, look.Sign);
            }
        }

        void Cross(float x, float y)
        {
            const float Edge = 4.2f, EdgeReach = 4.1f, Within = 2.2f, Reach = 3.2f;
            foreach ((uint color, float width, float reach) in new[] { (look.Sign, Edge, EdgeReach), (look.SignTop, Within, Reach) })
            {
                Shapes.Line(canvas, color, width, [new(x - reach, y - reach), new(x + reach, y + reach)]);
                Shapes.Line(canvas, color, width, [new(x + reach, y - reach), new(x - reach, y + reach)]);
            }
        }
    }

    private static void ToolCross(SKCanvas canvas, Rect place, bool lit, bool isHot, bool isPressed)
    {
        const uint Shade = 0x40000000, LitGround = 0xFFC75050, HotGround = 0xFFE04343, PressedGround = 0xFF993D3D, White = 0xFFFFFFFF;
        SKRect all = place;
        Shapes.Box(canvas, all, isPressed ? PressedGround : isHot ? HotGround : lit ? LitGround : Shade);
        // Its sign is of whole pixels, two side by side but where its strokes cross.
        const int Within = 5, Side = 5, Thick = 2;
        for (int row = 0; row < Side; row++)
        {
            int before = Math.Min(row, Side - 1 - row), wide = Math.Min(Thick, Side - (2 * before));
            foreach (int at in new[] { before, Side - before - wide })
            {
                Shapes.Box(canvas, SKRect.Create(all.Left + Within + at, all.Top + Within + row, wide, 1), White);
            }
        }
    }
}
