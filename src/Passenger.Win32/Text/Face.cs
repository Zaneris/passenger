using System.Collections.Concurrent;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A face at a size in whole pixels, as GDI makes one of a LOGFONT: each advance and height as Windows measured it where
/// it did, else the typeface's own, rounded; its glyphs Skia's.</summary>
internal sealed class Face
{
    /// <summary>The weight from which a face is bold.</summary>
    public const int Bold = 600;

    /// <summary>What a password's characters are shown as.</summary>
    public const char Dot = '●';

    private const int Normal = 400, DefaultPixels = 12;

    /// <summary>How far a slant made of an upright face leans.</summary>
    private const float Slant = -0.21f;

    private static readonly ConcurrentDictionary<(string Name, int Pixels, int Weight, bool Italic), Face> Made = new();

    private readonly Dictionary<(char, char), int> kerning = [];
    private readonly ConcurrentDictionary<char, int> advances = new();
    private readonly ConcurrentDictionary<(char Letter, string? Language), Shaped> lent = new();
    private readonly Measured? measured;
    private readonly Metrics? metrics;
    private readonly Signs? signs;

    private Face(string name, int pixels, int weight, bool italic)
    {
        Name = name;
        Pixels = pixels;
        IsBold = weight >= Bold;
        IsItalic = italic;
        Font = FontOf(Typefaces.Of(name, weight, italic), pixels, IsBold || Typefaces.IsHeavy(name), italic, hinted: true);
        signs = Signs.Of(name, Font.Typeface);
        string style = IsBold && italic ? "Bold, Italic" : IsBold ? "Bold" : italic ? "Italic" : "Regular";
        measured = MeasuredText.Carried.Faces.FirstOrDefault(face => face.Face.Equals(name, StringComparison.OrdinalIgnoreCase) && face.Pixels == pixels && face.Style == style);
        foreach (int[] pair in measured?.Kerning ?? [])
        {
            kerning[((char)pair[0], (char)pair[1])] = pair[2];
        }
        metrics = Metrics.Of(name, IsBold, italic);
        if (metrics?.At(pixels) is [var ascent, var descent, var inside, var outside, var average])
        {
            (Ascent, Descent, Height, InternalLeading, ExternalLeading, AverageWidth) = (ascent, descent, ascent + descent, inside, outside, average);
            return;
        }
        DesignMetrics design = metrics?.Design ?? Typefaces.MetricsOf(Font.Typeface);
        (Ascent, Descent) = (Scaled(design.Ascent), Scaled(design.Descent));
        Height = Ascent + Descent;
        InternalLeading = Math.Max(0, Height - pixels);
        ExternalLeading = Scaled(Math.Max(0, design.LineSpacing - design.Ascent - design.Descent));
        AverageWidth = (int)MathF.Round(Font.Metrics.AverageCharacterWidth is > 0 and var mean ? mean : Font.MeasureText("x"));

        int Scaled(int units) => (int)MathF.Round(units * pixels / (float)design.Em);
    }

    public string Name { get; }
    public int Pixels { get; }
    public bool IsBold { get; }
    public bool IsItalic { get; }
    public SKFont Font { get; }
    public int Ascent { get; }
    public int Descent { get; }
    public int Height { get; }
    public int InternalLeading { get; }
    public int ExternalLeading { get; }
    public int AverageWidth { get; }

    /// <summary>A letter's middle width as Windows reckons a dialog's units: over the alphabet, large and small.</summary>
    public int MiddleWidth
    {
        get
        {
            const string Letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
            const int Half = 26;
            return Math.Max(1, ((Width(Letters, kerned: false) / Half) + 1) / 2);
        }
    }

    /// <summary>What a text box of several lines leaves free beside them in it, as Windows was asked at eight sizes: by its em alone, and less where all its letters are as wide.</summary>
    public (int Left, int Right) Margins
    {
        get
        {
            const float Any = 0.265f, FixedLeft = 0.12f, FixedRight = 0.086f;
            bool isFixed = Width("i", kerned: false) == Width("W", kerned: false);
            return ((int)MathF.Round(Pixels * (isFixed ? FixedLeft : Any)), (int)MathF.Round(Pixels * (isFixed ? FixedRight : Any)));
        }
    }

    public int MostWidth => (int)MathF.Ceiling(Font.Metrics.MaxCharacterWidth);

    /// <summary>The height of a combo box of it: one only chosen from, or one typed in.</summary>
    public int ComboHeight(bool onlyChosen)
    {
        const int Edges = 8;
        return (onlyChosen ? measured?.ComboListHeight : measured?.ComboHeight) is int told and > 0 ? told : Height + Edges;
    }

    /// <summary>The face a name, a height as LOGFONT gives it (its em negative, its cell positive) and a style come to.</summary>
    public static Face Of(string name, int height, int weight, bool italic)
    {
        name = name.ToUpperInvariant() switch { "" or "MS SHELL DLG 2" => "Tahoma", "MS SHELL DLG" or "SYSTEM" => "Microsoft Sans Serif", _ => name };
        weight = weight <= 0 ? Normal : weight;
        int pixels = height < 0 ? -height : height == 0 ? DefaultPixels : EmOf(Metrics.Of(name, weight >= Bold, italic)?.Design ?? Typefaces.MetricsOf(Typefaces.Of(name, weight, italic)), height);
        return Made.GetOrAdd((name, Math.Max(1, pixels), weight, italic), key => new Face(key.Name, key.Pixels, key.Weight, key.Italic));
    }

    /// <summary>The em whose cell is so high.</summary>
    private static int EmOf(DesignMetrics design, int cell) => (int)MathF.Round(cell * design.Em / (float)(design.Ascent + design.Descent));

    /// <summary>A font of a typeface as GDI+ draws it, or as GDI does, hinted.</summary>
    public static SKFont FontOf(SKTypeface typeface, float pixels, bool bold, bool italic, bool hinted = false) => new(typeface, pixels)
    {
        Subpixel = true, Edging = SKFontEdging.Antialias, Hinting = hinted ? SKFontHinting.Full : SKFontHinting.None, Embolden = bold && !typeface.IsBold, SkewX = italic && !typeface.IsItalic ? Slant : 0,
    };

    /// <summary>A character's advance in whole pixels.</summary>
    public int Advance(char character)
    {
        if (measured is not null && !char.IsControl(character) && MeasuredText.Carried.PlaceOf(character) is >= 0 and int at)
        {
            return measured.Advances[at];
        }
        if (character == Dot)
        {
            const float DotRoom = 0.604f;
            return (int)MathF.Round(Pixels * DotRoom);
        }
        if (metrics?.Advance(signs is null ? character : Signs.LetterOf(character), Pixels) is int advance)
        {
            return advance;
        }
        return advances.GetOrAdd(character, static (asked, face) => face.signs is not null ? (int)MathF.Round(face.SignOf(asked).Width) : char.IsLowSurrogate(asked) || char.IsControl(asked) ? 0
            : Spaces.Is(asked) && !face.Font.ContainsGlyph(asked) ? (int)MathF.Round(Spaces.Ems(asked, face.Ems) * face.Pixels, MidpointRounding.AwayFromZero)
            : (int)MathF.Round(face.Lacks(asked) ? face.Lent(asked, Shaped.LanguageOf([asked])).Width : face.Font.MeasureText(asked.ToString())), this);
    }

    /// <summary>Whether a text is drawn as it is shaped, or as this face's signs; else letter by letter, each at its own advance.</summary>
    public bool Shapes(ReadOnlySpan<char> text) => signs is not null || Shaped.Needs(text);

    /// <summary>The sign a face of signs has for a character, in the font it is drawn in; null for a face of letters.</summary>
    public (SKFont Font, ushort Glyph, float Width)? SignFor(char character, bool hinted) => signs is null ? null : SignOf(character, hinted);

    private (SKFont Font, ushort Glyph, float Width) SignOf(char character, bool hinted = true)
    {
        (SKTypeface typeface, ushort glyph) = signs![character];
        SKFont font = FontOf(typeface, Pixels, IsBold, IsItalic, hinted);
        return (font, glyph, font.GetGlyphWidths([glyph])[0]);
    }

    private float Ems(char ordinary) => metrics?.WidthOf(ordinary) is int width ? width / (float)metrics.Design.Em : Font.MeasureText(ordinary.ToString()) / Pixels;

    /// <summary>Whether another face has to draw a character for this one, as with Chinese and Japanese in most.</summary>
    private bool Lacks(char character) => !Spaces.Is(character) && !char.IsControl(character) && !Font.ContainsGlyph(character);

    public bool Lacks(ReadOnlySpan<char> text)
    {
        foreach (char character in text)
        {
            if (Lacks(character))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A character this face lacks, as the one that has it draws it in a language.</summary>
    private Shaped Lent(char character, string? language) => lent.GetOrAdd((character, language), static (asked, face) => Shaped.Of([asked.Letter], face, hinted: true, asked.Language), this);

    /// <summary>How much nearer (or further) two characters stand than their advances say.</summary>
    private int Kern(char before, char after) => kerning.GetValueOrDefault((before, after));

    /// <summary>How many letters were measured, which a test holds to how long a text is.</summary>
    internal long Steps { get; set; }

    /// <summary>How wide a run is: with the kerning DrawText applies, or with none, as TextOut lays one out.</summary>
    public int Width(ReadOnlySpan<char> text, bool kerned)
    {
        Steps += text.Length;
        if (Shapes(text))
        {
            return (int)MathF.Round(Shaped.Of(text, this).Width);
        }
        int width = 0;
        for (int i = 0; i < text.Length; i++)
        {
            width += Advance(text[i]) + (kerned && i > 0 ? Kern(text[i - 1], text[i]) : 0);
        }
        return width;
    }

    /// <summary>How many of a run's first characters are no wider than a room, kerned. It goes once along the run: measured anew for each character a long one takes as long as the square of
    /// it, and a cell of a grid is cut short each time it is drawn.</summary>
    public int Fitting(ReadOnlySpan<char> text, int room)
    {
        if (Shapes(text))
        {
            // By ever longer pieces and then by halves, as a line is short beside a paragraph shaped whole for each.
            (int fits, int past) = (0, text.Length + 1);
            for (int step = 32; past - fits > 1; step = fits + step < past ? step * 2 : Math.Max(1, (past - fits) / 2))
            {
                int tried = Math.Min(fits + step, past - 1);
                (fits, past) = Width(text[..tried], kerned: true) <= room ? (tried, past) : (fits, tried);
            }
            return fits;
        }
        int width = 0;
        for (int i = 0; i < text.Length; i++, Steps++)
        {
            width += Advance(text[i]) + (i > 0 ? Kern(text[i - 1], text[i]) : 0);
            if (width > room)
            {
                return i;
            }
        }
        return text.Length;
    }

    /// <summary>The glyphs of a run and where each stands from its start, for one whose characters this face has all.</summary>
    public (ushort[] Glyphs, SKPoint[] Places) Laid(ReadOnlySpan<char> text)
    {
        ushort[] glyphs = new ushort[text.Length];
        SKPoint[] places = new SKPoint[text.Length];
        float x = 0;
        for (int i = 0; i < text.Length; i++)
        {
            x += i > 0 ? Kern(text[i - 1], text[i]) : 0;
            // A space it has no glyph for is as empty as its own.
            (glyphs[i], places[i]) = (Font.GetGlyph(Spaces.Is(text[i]) || char.IsControl(text[i]) ? ' ' : text[i]), new SKPoint(x, 0));
            x += Advance(text[i]);
        }
        return (glyphs, places);
    }

    /// <summary>A run drawn from its baseline's start, each glyph at its advance.</summary>
    public void Draw(SKCanvas canvas, ReadOnlySpan<char> text, float x, float baseline, SKPaint paint, bool kerned, SKFontEdging edging, bool fromRight = false)
    {
        if (Shapes(text) || ReadingOrder.Turns(text, fromRight))
        {
            Shaped.Of(text, this, fromRight: fromRight).Draw(canvas, x, baseline, paint, edging);
            return;
        }
        SKPoint[] places = new SKPoint[text.Length];
        ushort[] glyphs = new ushort[text.Length];
        int count = 0;
        for (int i = 0; i < text.Length; i++)
        {
            x += kerned && i > 0 ? Kern(text[i - 1], text[i]) : 0;
            if (text[i] == Dot)
            {
                const float DotSize = 0.23f, DotUp = 0.29f;
                canvas.DrawCircle(x + (Advance(Dot) / 2f), baseline - (Pixels * DotUp), Pixels * DotSize, paint);
            }
            else if (!Spaces.Is(text[i]) && !char.IsControl(text[i]))
            {
                if (Font.GetGlyph(text[i]) is not 0 and ushort glyph)
                {
                    (glyphs[count], places[count]) = (glyph, new SKPoint(x, baseline));
                    count++;
                }
                else
                {
                    Lent(text[i], Shaped.LanguageOf(text)).Draw(canvas, x, baseline, paint, edging);
                }
            }
            x += Advance(text[i]);
        }
        Glyphs.Draw(canvas, Font, glyphs.AsSpan(0, count), places.AsSpan(0, count), paint, edging);
    }
}
