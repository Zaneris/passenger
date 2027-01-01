namespace Passenger.Win32;

internal sealed record GpFamily(string Name)
{
    /// <summary>Its em, ascent, descent and line spacing in design units, its typeface's own: Segoe UI's as Windows tells them, whatever
    /// face stands in for it.</summary>
    public DesignMetrics Metrics(int style) =>
        Win32.Metrics.Of(Name, (style & GpFont.BoldStyle) != 0, (style & GpFont.ItalicStyle) != 0)?.Design ?? Typefaces.MetricsOf(Typefaces.Of(Name, (style & GpFont.BoldStyle) != 0 ? 700 : 400, (style & GpFont.ItalicStyle) != 0));
}

/// <summary>The families of a collection a program reads: those installed, or those it added itself.</summary>
internal sealed class GpCollection
{
    public List<string> Families { get; init; } = [];

    public bool IsInstalled { get; init; }

    public bool Holds(string family) => IsInstalled ? Typefaces.IsKnown(family) : Families.Contains(family, StringComparer.OrdinalIgnoreCase);
}

internal sealed record GpFont(GpFamily Family, float Size, int Style, int Unit)
{
    /// <summary>FontStyle.</summary>
    public const int BoldStyle = 1, ItalicStyle = 2, UnderlineStyle = 4, StrikeoutStyle = 8;

    public bool IsBold => (Style & BoldStyle) != 0;

    public bool IsItalic => (Style & ItalicStyle) != 0;

    /// <summary>Its em in pixels at so many dots an inch.</summary>
    public float Pixels(float dpi) => Size * GpGraphics.UnitPixels(Unit, dpi);

    /// <summary>How far apart its lines are where its em is so large.</summary>
    public float LineSpacing(float em) => Family.Metrics(Style) is var design ? em * design.LineSpacing / design.Em : 0;
}

/// <summary>How text is laid out and drawn (StringFormat).</summary>
internal sealed record GpFormat
{
    /// <summary>StringFormatFlags.</summary>
    public const int RightToLeft = 0x1, FitBlackBox = 0x4, MeasureTrailingSpaces = 0x800, NoWrap = 0x1000, LineLimit = 0x2000, NoClip = 0x4000;

    /// <summary>StringAlignment.</summary>
    public const int Near = 0, Center = 1, Far = 2;

    /// <summary>The flags of the format text is set in with nothing added.</summary>
    public const int TypographicFlags = FitBlackBox | LineLimit | NoClip;

    /// <summary>StringTrimming.</summary>
    public const int NoTrimming = 0, TrimCharacter = 1, TrimWord = 2, EllipsisCharacter = 3, EllipsisWord = 4, EllipsisPath = 5;

    public int Flags { get; set; }
    public int Align { get; set; }
    public int LineAlign { get; set; }
    public int Trimming { get; set; } = TrimCharacter;

    /// <summary>How an ampersand is taken (HotkeyPrefix): as it is, as marking the letter after it, or the mark left out.</summary>
    public int Hotkey { get; set; }

    public bool IsTypographic { get; init; }

    /// <summary>Whether tabs go on at stops of four ems with none given: only where a text is drawn by no format at all, as a tab takes no room in any other.</summary>
    public bool IsNone { get; init; }

    public float FirstTab { get; set; }
    public float[] Tabs { get; set; } = [];

    /// <summary>The characters whose places are asked for, each range its first and how many.</summary>
    public (int First, int Length)[] Ranges { get; set; } = [];

    public bool Has(int flag) => (Flags & flag) != 0;
}
