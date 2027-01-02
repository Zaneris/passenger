using SkiaSharp;

namespace Passenger.Win32;

/// <summary>uxtheme: the parts of Windows 11's theme, drawn and told of: its light one, and the dark one for a window or a class that
/// asks for it by name.</summary>
[Answers(Failed = ErrorFail)]
internal static unsafe class ThemeCalls
{
    /// <summary>HRESULTs: a failure, a handle that is none, a property the theme doesn't give.</summary>
    private const int ErrorFail = unchecked((int)0x80004005), ErrorHandle = unchecked((int)0x80070006), NotFound = unchecked((int)0x80070490);

    private sealed record Theme(string Class, bool IsDark);

    private static Theme? Of(nint theme) => Handles.Of<Theme>(theme);

    private static PartFacts? FactsOf(nint theme, int part, int state) => Of(theme) is { } held ? PartFacts.Of(held.Class, part, state) : null;

    public static int IsAppThemed() => 1;

    public static int IsThemeActive() => 1;

    /// <summary>Frames and controls alike take the theme.</summary>
    public static uint GetThemeAppProperties() => 3;

    [Same]
    public static void SetThemeAppProperties(uint flags)
    {
    }

    /// <summary>A theme for a window by its name, or by that of the class taken for its own; neither gives it back the system's.</summary>
    public static int SetWindowTheme(nint handle, char* name, char* ids)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return ErrorHandle;
        }
        // What Windows was seen to say with it, each time, the same theme given again too.
        const nint Whole = -1;
        nint given = unchecked((nint)0x80000001);
        window.Theme = name != null ? new string(name) : ids != null ? new string(ids) : null;
        Desk.Send(window, Wm.ThemeChanged, Whole, given);
        return 0;
    }

    /// <summary>The theme's file by its name alone: a program taking the name from a path does so by this system's separator.</summary>
    public static int GetCurrentThemeName(char* file, int fileRoom, char* color, int colorRoom, char* size, int sizeRoom)
    {
        Strings.Put("Aero.msstyles", file, fileRoom);
        Strings.Put("NormalColor", color, colorRoom);
        Strings.Put("NormalSize", size, sizeRoom);
        return 0;
    }

    /// <summary>The first class of a list the theme has.</summary>
    public static nint OpenThemeData(nint window, char* classes)
    {
        string? found = new string(classes).Split(';').Select(PartFacts.ClassOf).FirstOrDefault(name => name is not null);
        bool dark = Desk.Of(window) is { HasDarkTheme: true } || new string(classes).TrimStart().StartsWith("DarkMode", StringComparison.OrdinalIgnoreCase);
        return found is null || Desk.Of(window) is { HasNoTheme: true } ? 0 : Handles.Add(new Theme(found, dark));
    }

    public static nint OpenThemeDataForDpi(nint window, char* classes, uint dpi) => OpenThemeData(window, classes);

    public static int CloseThemeData(nint theme) => Of(theme) is not null && Handles.Remove(theme) ? 0 : ErrorHandle;

    public static int IsThemePartDefined(nint theme, int part, int state) => state == 0 && Of(theme)?.Class is { } held && (ThemeWords.HasStyle(held, part) || PartFacts.Of(held, part, 1) is not null) ? 1 : 0;

    public static int IsThemeBackgroundPartiallyTransparent(nint theme, int part, int state) => FactsOf(theme, part, state) is { ShowsBehind: true } ? 1 : 0;

    /// <summary>What a window's parent draws behind it, drawn on its device context.</summary>
    public static int DrawThemeParentBackground(nint handle, nint context, Rect* area)
    {
        if (Desk.Of(handle) is not { Parent: { } parent } window || DeviceContext.Of(context) is not { } held)
        {
            return ErrorHandle;
        }
        int saved = held.Save();
        held.State.Viewport = new Point(held.State.Viewport.X - window.Bounds.Left - window.Client.Left, held.State.Viewport.Y - window.Bounds.Top - window.Client.Top);
        Desk.Send(parent, Wm.EraseBackground, context);
        Desk.Send(parent, Wm.PrintClient, context, (nint)PrintPart.Client);
        held.Restore(saved);
        return 0;
    }

    public static int GetThemePartSize(nint theme, nint context, int part, int state, Rect* area, int which, Size* size)
    {
        const int Least = 0;
        if (Of(theme) is null)
        {
            return ErrorHandle;
        }
        *size = (which == Least ? FactsOf(theme, part, state)?.Least : FactsOf(theme, part, state)?.Size) ?? default;
        return 0;
    }

    public static int GetThemeBackgroundContentRect(nint theme, nint context, int part, int state, Rect* area, Rect* content)
    {
        if (Of(theme) is null)
        {
            return ErrorHandle;
        }
        Rect room = FactsOf(theme, part, state)?.Room ?? default;
        *content = new Rect(area->Left + room.Left, area->Top + room.Top, area->Right - room.Right, area->Bottom - room.Bottom);
        return 0;
    }

    /// <summary>How large a part is round a content of a size: the content's room taken back.</summary>
    public static int GetThemeBackgroundExtent(nint theme, nint context, int part, int state, Rect* content, Rect* extent)
    {
        if (Of(theme) is null)
        {
            return ErrorHandle;
        }
        Rect room = FactsOf(theme, part, state)?.Room ?? default;
        *extent = new Rect(content->Left - room.Left, content->Top - room.Top, content->Right + room.Right, content->Bottom + room.Bottom);
        return 0;
    }

    /// <summary>A part's text color, and an edit box's edge; the theme gives no other.</summary>
    public static int GetThemeColor(nint theme, int part, int state, int property, uint* color)
    {
        const int BorderColor = 3801, TextColor = 3803;
        const uint EditEdge = 0xFFABADB3, Black = 0xFF000000;
        uint? found = (Of(theme)?.Class, property) switch
        {
            ({ } held, TextColor) => ThemeWords.Of(held, part, state)?.Color ?? FactsOf(theme, part, state)?.TextColor ?? Black,
            ("EDIT", BorderColor) => EditEdge,
            _ => null,
        };
        *color = found is uint argb ? Contexts.ReferenceOf(new SKColor(argb)) : 0;
        return found is null ? NotFound : 0;
    }

    /// <summary>How wide the pieces of a progress bar are, and the room between them, of any of its parts.</summary>
    public static int GetThemeInt(nint theme, int part, int state, int property, int* value)
    {
        const int PieceWidth = 2411, PieceRoom = 2412, Width = 6;
        if (property is not (PieceWidth or PieceRoom) || Of(theme) is not { Class: "PROGRESS" })
        {
            return NotFound;
        }
        *value = property == PieceWidth ? Width : 0;
        return 0;
    }

    /// <summary>The theme gives none of these, as Windows 11's says of the parts Windows Forms asks for.</summary>
    [Same]
    public static int GetThemeBool(nint theme, int part, int state, int property, int* value) => NotFound;

    [Same]
    public static int GetThemeEnumValue(nint theme, int part, int state, int property, int* value) => NotFound;

    /// <summary>The font of a part's words (TMT_FONT), where the theme has one of its own for them.</summary>
    public static int GetThemeFont(nint theme, nint context, int part, int state, int property, FontDescribed* font)
    {
        const int OfWords = 210, Bold = 700, Regular = 400;
        if (property != OfWords || Of(theme) is not { } held || ThemeWords.Of(held.Class, part, state) is not { } words)
        {
            return NotFound;
        }
        *font = FontDescribed.Of("Segoe UI", -words.Pixels, words.IsBold ? Bold : Regular, italic: false) with { Underline = words.IsUnderlined ? (byte)1 : (byte)0 };
        return 0;
    }

    /// <summary>The margins a part is stretched within, or its content kept in: left, right, top and bottom in turn.</summary>
    public static int GetThemeMargins(nint theme, nint context, int part, int state, int property, Rect* area, Rect* margins)
    {
        const int Sizing = 3601, Content = 3602;
        PartFacts? facts = FactsOf(theme, part, state);
        Rect? found = property switch { Sizing => facts?.Sizing, Content => facts?.Content, _ => null };
        *margins = found is { } told ? new Rect(told.Left, told.Right, told.Top, told.Bottom) : default;
        return found is null ? NotFound : 0;
    }

    public static int GetThemeTextExtent(nint theme, nint context, int part, int state, char* text, int count, uint format, Rect* bounds, Rect* extent)
    {
        const int Endless = 100000;
        if (DeviceContext.Of(context) is not { } held)
        {
            return ErrorHandle;
        }
        Rect area = bounds == null ? new Rect(0, 0, Endless, Endless) : *bounds;
        TextCalls.Lay(held, Flat.Text(text, count), ref area, format | TextFormat.CalculateOnly);
        *extent = area;
        return 0;
    }

    public static int DrawThemeText(nint theme, nint context, int part, int state, char* text, int count, uint format, uint more, Rect* area)
    {
        const uint Grayed = 1, Gray = 0xFF838383;
        if (DeviceContext.Of(context) is not { State: { } drawing } held)
        {
            return ErrorHandle;
        }
        (SKColor color, int mode) = (drawing.TextColor, drawing.BackMode);
        (drawing.TextColor, drawing.BackMode) = (new SKColor((more & Grayed) != 0 ? Gray : FactsOf(theme, part, state)?.TextColor ?? 0xFF000000), DeviceContextState.Transparent);
        Rect within = *area;
        TextCalls.Lay(held, Flat.Text(text, count), ref within, format);
        (drawing.TextColor, drawing.BackMode) = (color, mode);
        return 0;
    }

    /// <summary>Two rings around a rectangle, or the sides of them that are asked for (BDR_ and BF_): each raised or sunken, in the theme's own greys; what they leave within is told where asked.</summary>
    public static int DrawThemeEdge(nint theme, nint context, int part, int state, Rect* area, uint edge, uint flags, Rect* within)
    {
        const uint OuterRaised = 0x1, InnerRaised = 0x4, Left = 0x1, Top = 0x2, Right = 0x4, Bottom = 0x8, Fill = 0x800, Soft = 0x1000, Adjust = 0x2000, Flat = 0x4000, Mono = 0x8000;
        const uint Ground = 0xFFB4B4B4, Lit = 0xFFF4F7FC, Shade = 0xFF646464, Within = 0xFFDCDCDC;
        if (Of(theme) is null || DeviceContext.Of(context) is not { } on || area == null)
        {
            return ErrorHandle;
        }
        bool isOut = (edge & OuterRaised) != 0, isIn = (edge & InnerRaised) != 0;
        uint outer = isOut ? Lit : Shade, inner = isIn ? Lit : Shade;
        (uint outerLeft, uint innerLeft, uint innerRight, uint outerRight) = (flags & (Soft | Flat | Mono)) switch
        {
            Mono => (Shade, Lit, Lit, Shade), Flat => (Ground, Within, Within, Ground), Soft => (outer, Ground, Ground, isOut ? Shade : Lit), _ => (Ground, inner, Ground, isOut ? Shade : Lit),
        };
        Rect at = *area;
        bool Has(uint side) => (flags & side) != 0;
        Rect rest = new(at.Left + (Has(Left) ? 2 : 0), at.Top + (Has(Top) ? 2 : 0), at.Right - (Has(Right) ? 2 : 0), at.Bottom - (Has(Bottom) ? 2 : 0));
        on.Draw(canvas =>
        {
            if (Has(Fill))
            {
                Shapes.Box(canvas, rest, Within);
            }
            for (int ring = 0; ring < 2; ring++)
            {
                (uint first, uint last) = ring == 0 ? (outerLeft, outerRight) : (innerLeft, innerRight);
                Rect round = new(at.Left + (Has(Left) ? ring : 0), at.Top + (Has(Top) ? ring : 0), at.Right - (Has(Right) ? ring : 0), at.Bottom - (Has(Bottom) ? ring : 0));
                Side(Left, new Rect(at.Left + ring, round.Top, at.Left + ring + 1, round.Bottom), first);
                Side(Top, new Rect(round.Left, at.Top + ring, round.Right, at.Top + ring + 1), first);
                Side(Right, new Rect(at.Right - ring - 1, round.Top, at.Right - ring, round.Bottom), last);
                Side(Bottom, new Rect(round.Left, at.Bottom - ring - 1, round.Right, at.Bottom - ring), last);
            }

            void Side(uint side, Rect line, uint color)
            {
                if (Has(side))
                {
                    Shapes.Box(canvas, line, color);
                }
            }
        });
        if (within != null && Has(Adjust))
        {
            *within = rest;
        }
        return 0;
    }

    public static int DrawThemeBackground(nint theme, nint context, int part, int state, Rect* area, Rect* clip)
    {
        if (Of(theme) is not { } held || DeviceContext.Of(context) is not { } on)
        {
            return ErrorHandle;
        }
        SKRect at = *area;
        SKRect within = clip == null ? at : *clip;
        on.Draw(canvas =>
        {
            canvas.ClipRect(within);
            PartDrawing.Draw(canvas, held.Class, part, state, at, held.IsDark);
        });
        return 0;
    }
}
