using SkiaSharp;

namespace Passenger.Win32;

/// <summary>Text as GDI+ lays it out in a rectangle (DrawString, MeasureString): its lines wrapped, trimmed and placed as its
/// format asks. Unless the format is typographic, a sixth of its em is kept clear at each side, an eighth below, and its
/// letters stand a little further apart.</summary>
internal sealed class Words
{
    private const float Margin = 1 / 6f, Below = 1 / 8f, Apart = 1.03f;

    /// <summary>What a width may pass its room by before it breaks.</summary>
    private const float Slack = 0.01f;

    private const string Ellipsis = "…";

    private readonly Face shaped;
    private readonly SKFont font;
    private readonly Metrics? metrics;
    private readonly GpFormat format;
    private readonly RectF area;
    private readonly int style;
    private readonly float margin;
    private readonly float ascent;
    private readonly float spacing;
    private readonly float below;
    private readonly float apart;
    private readonly List<Line> lines = [];

    /// <summary>A line's text as drawn, how wide it is, and where in the whole text it begins.</summary>
    private readonly record struct Line(string Text, float Width, int Start);

    public Words(GpFont given, string text, RectF area, GpFormat format, float em)
    {
        this.format = format;
        this.area = area;
        style = given.Style;
        font = Face.FontOf(Typefaces.Of(given.Family.Name, given.IsBold ? 700 : 400, given.IsItalic), em, given.IsBold || Typefaces.IsHeavy(given.Family.Name), given.IsItalic);
        metrics = Metrics.Of(given.Family.Name, given.IsBold, given.IsItalic);
        shaped = Face.Of(given.Family.Name, -Math.Max(1, (int)MathF.Round(em)), given.IsBold ? 700 : 400, given.IsItalic);
        DesignMetrics design = given.Family.Metrics(given.Style);
        (ascent, spacing) = (em * design.Ascent / design.Em, em * design.LineSpacing / design.Em);
        (margin, below, apart) = format.IsTypographic ? (0, 0, 1) : (em * Margin, em * Below, Apart);
        float room = area.Width <= 0 ? float.MaxValue : area.Width - (2 * margin);
        int start = 0;
        foreach (string each in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            Add(format.Hotkey == 0 ? each : WithoutMarks(each), start, room, wraps: !format.Has(GpFormat.NoWrap) && room < float.MaxValue);
            start += each.Length + 1;
        }
        Fitted = text.Length;
        if (area.Height > 0)
        {
            Fitted = Shorten(text, room);
        }
    }

    /// <summary>Leaves the lines that begin in the height there is, or that fit it whole where the format asks, the last cut where its
    /// trimming says so for those after it; how many characters are in them.</summary>
    private int Shorten(string text, float room)
    {
        const float Hair = 0.01f;
        int most = Math.Max(1, (int)(format.Has(GpFormat.LineLimit) ? MathF.Floor((area.Height / spacing) + Hair) : MathF.Ceiling((area.Height / spacing) - Hair)));
        if (lines.Count <= most)
        {
            return text.Length;
        }
        int next = lines[most].Start;
        Line last = lines[most - 1];
        if (format.Trimming >= GpFormat.EllipsisCharacter && room < float.MaxValue)
        {
            string cut = Trimmed(text[last.Start..].Split('\n')[0], room);
            lines[most - 1] = new Line(cut, Width(cut), last.Start);
        }
        lines.RemoveRange(most, lines.Count - most);
        return next;
    }

    public int Fitted { get; }

    public int Count => lines.Count;

    private static string WithoutMarks(string text)
    {
        const char Kept = '\u0001';
        return text.Replace("&&", Kept.ToString(), StringComparison.Ordinal).Replace("&", string.Empty, StringComparison.Ordinal).Replace(Kept, '&');
    }

    /// <summary>How wide a line's text is, the spaces it ends with left out unless the format counts them.</summary>
    private float Width(string text)
    {
        (string last, float at) = Pieces(format.Has(GpFormat.MeasureTrailingSpaces) ? text : text.TrimEnd(' ')).Last();
        return at + Plain(last);
    }

    /// <summary>Whether a text is shaped: its letters join, or another face has to draw one of them.</summary>
    private bool IsShaped(string text) => shaped.Shapes(text) || shaped.Lacks(text);

    /// <summary>Whether its lines are read from the right: they begin there, and near is that side.</summary>
    private bool FromRight => format.Has(GpFormat.RightToLeft);

    private int Align => FromRight && format.Align != GpFormat.Center ? GpFormat.Far - format.Align : format.Align;

    /// <summary>A text as it is seen from the left, where that is another order than it is read in; its signs with a side turned over where they read from the right.
    /// One whose letters are shaped is put in order as they are.</summary>
    private string Seen(string text)
    {
        if (IsShaped(text) || !ReadingOrder.Turns(text, FromRight, pairs: false))
        {
            return text;
        }
        byte[] levels = ReadingOrder.Levels(text, FromRight, pairs: false);
        return string.Concat(ReadingOrder.FromLeft(levels).Select(at => (levels[at] & 1) == 0 ? text[at] : ReadingOrder.TurnedOver(text[at])));
    }

    private Shaped ShapedOf(string text) => Shaped.Of(text, shaped, hinted: false, FromRight);

    private float Plain(string text) => (IsShaped(text) ? ShapedOf(text).Width : IsPlain(text) ? font.MeasureText(text) : text.Sum(Advance)) * apart;

    /// <summary>A character's width in pixels, as Windows has it where it was asked of the face.</summary>
    private float Advance(char character) => metrics?.WidthOf(character) is int width ? width * font.Size / metrics.Design.Em : HasNoGlyph(character) ? Spaces.Ems(character, each => Advance(each) / font.Size) * font.Size : font.MeasureText(character.ToString());

    /// <summary>Whether a character is a space the face has none for, whose place stays empty.</summary>
    private bool HasNoGlyph(char character) => character != ' ' && Spaces.Is(character) && !char.IsControl(character) && !font.ContainsGlyph(character);

    /// <summary>Whether a text's characters are all as wide as the face says itself.</summary>
    private bool IsPlain(string text) => metrics is null && !text.Any(HasNoGlyph);

    /// <summary>Where each of a text's characters stands on its line.</summary>
    private SKPoint[] Places(string text, SKPoint from)
    {
        if (IsPlain(text))
        {
            return font.GetGlyphPositions(text, from);
        }
        SKPoint[] places = new SKPoint[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            places[i] = from;
            from.X += Advance(text[i]);
        }
        return places;
    }

    /// <summary>A line's text between its tabs, each piece with where it stands: at the next of the format's stops, or of those four
    /// ems apart, which a typographic format has none of.</summary>
    private IEnumerable<(string Text, float At)> Pieces(string text)
    {
        const int Apart = 4;
        float at = 0;
        string[] pieces = text.Split('\t');
        yield return (pieces[0], at);
        for (int i = 1; i < pieces.Length; i++)
        {
            at += Plain(pieces[i - 1]);
            float every = font.Size * Apart;
            float stop = format.FirstTab;
            foreach (float tab in format.Tabs)
            {
                stop = stop <= at ? stop + tab : stop;
            }
            at = stop > at ? stop : format.IsTypographic || format.Tabs.Length > 0 ? at : (MathF.Floor(at / every) + 1) * every;
            yield return (pieces[i], at);
        }
    }

    private void Add(string text, int start, float room, bool wraps)
    {
        if (!wraps)
        {
            string shown = room < float.MaxValue && format.Trimming >= GpFormat.EllipsisCharacter && Width(text) > room + Slack ? Trimmed(text, room) : text;
            lines.Add(new Line(shown, Width(shown), start));
            return;
        }
        int from = 0;
        do
        {
            int end = from + Fitting(text, from, room, string.Empty);
            int space = end > from ? text.LastIndexOf(' ', end - 1, end - from) : -1;
            if (end >= text.Length)
            {
                lines.Add(new Line(text[from..], Width(text[from..]), start + from));
                return;
            }
            int cut = text[end] == ' ' ? end : space >= 0 ? space : Math.Max(end, from + 1);
            lines.Add(new Line(text[from..cut], Width(text[from..cut]), start + from));
            from = cut < text.Length && text[cut] == ' ' ? cut + 1 : cut;
        }
        while (from < text.Length);
    }

    /// <summary>How many of a text's characters from one on there is room for, with what comes after them: by ever longer pieces and then by halves, as measuring one more at a time takes as
    /// long as the square of a long text.</summary>
    private int Fitting(string text, int from, float room, string after)
    {
        (int fits, int past) = (0, text.Length - from + 1);
        for (int step = 32; past - fits > 1; step = fits + step < past ? step * 2 : Math.Max(1, (past - fits) / 2))
        {
            int tried = Math.Min(fits + step, past - 1);
            (fits, past) = Width(string.Concat(text.AsSpan(from, tried), after)) <= room + Slack ? (tried, past) : (fits, tried);
        }
        return fits;
    }

    private string Trimmed(string text, float room)
    {
        int length = Fitting(text, 0, room, Ellipsis);
        int word = format.Trimming == GpFormat.EllipsisWord ? text.LastIndexOf(' ', Math.Max(0, length - 1)) : -1;
        return string.Concat(text.AsSpan(0, word > 0 ? word : length), Ellipsis);
    }

    private float Height => (lines.Count * spacing) + below;

    private float Top => Placed(format.LineAlign, area.Y, area.Height, Height);

    private float LeftOf(float width) => Placed(Align, area.X, area.Width, width + (2 * margin)) + margin;

    /// <summary>Where a length begins in a room: at its near side, its middle or its far one; at a point where there is no room.</summary>
    private static float Placed(int align, float from, float room, float length) => align switch
    {
        GpFormat.Center => from + (((room > 0 ? room : 0) - length) / 2),
        GpFormat.Far => from + (room > 0 ? room : 0) - length,
        _ => from,
    };

    public RectF Bounds
    {
        get
        {
            float width = lines.Count == 0 ? 0 : lines.Max(line => line.Width) + (2 * margin);
            width = area.Width > 0 ? Math.Min(width, area.Width) : width;
            return new RectF(Placed(Align, area.X, area.Width, width), Top, width, area.Height > 0 ? Math.Min(Height, area.Height) : Height);
        }
    }

    /// <summary>Where characters of the text lie: a rectangle for each line some of them are on.</summary>
    public IEnumerable<SKRect> Places(int first, int count)
    {
        float y = Top;
        foreach (Line line in lines)
        {
            int from = Math.Clamp(first - line.Start, 0, line.Text.Length);
            int to = Math.Clamp(first + count - line.Start, 0, line.Text.Length);
            if (to > from)
            {
                float left = LeftOf(line.Width);
                if (Seen(line.Text) is var seen && seen != line.Text)
                {
                    int[] order = ReadingOrder.FromLeft(ReadingOrder.Levels(line.Text, FromRight, pairs: false));
                    int[] places = [.. Enumerable.Range(from, to - from).Select(at => Array.IndexOf(order, at))];
                    yield return new SKRect(left + Plain(seen[..places.Min()]), y, left + Plain(seen[..(places.Max() + 1)]), y + spacing);
                }
                else if (IsShaped(line.Text) && !line.Text.Contains('\t', StringComparison.Ordinal))
                {
                    Shaped.Reach[] within = ShapedOf(line.Text).Reaches[from..to];
                    yield return new SKRect(left + (within.Min(each => each.Left) * apart), y, left + (within.Max(each => each.Right) * apart), y + spacing);
                }
                else
                {
                    yield return new SKRect(left + Width(line.Text[..from]), y, left + Width(line.Text[..to]), y + spacing);
                }
            }
            y += spacing;
        }
    }

    public void Draw(GpGraphics graphics, SKPaint paint)
    {
        bool turned = graphics.Matrix.SkewX != 0 || graphics.Matrix.SkewY != 0;
        SKFontEdging edging = EdgingOf(graphics, turned);
        paint.IsAntialias = true;
        graphics.DrawAs(paint, canvas =>
        {
            if (area.Width > 0 && area.Height > 0 && !format.Has(GpFormat.NoClip))
            {
                canvas.ClipRect(area);
            }
            float y = Top + ascent;
            foreach (Line line in lines)
            {
                float left = LeftOf(line.Width);
                float baseline = turned || graphics.Printing is not null ? y : MathF.Round(y);
                foreach ((string written, float at) in Pieces(line.Text))
                {
                    string piece = Seen(written);
                    float stands = left + (FromRight ? line.Width - at - Plain(piece) : at);
                    if (IsShaped(piece))
                    {
                        ShapedOf(piece).Draw(canvas, stands, baseline, paint, edging);
                    }
                    else
                    {
                        Glyphs.Draw(canvas, font, font.GetGlyphs(string.Concat(piece.Select(each => HasNoGlyph(each) ? ' ' : each))), Places(piece, new SKPoint(stands, baseline)), paint, edging);
                    }
                }
                Rule(GpFont.UnderlineStyle, baseline + 1);
                Rule(GpFont.StrikeoutStyle, baseline - MathF.Round(ascent / 3));
                y += spacing;

                void Rule(int asked, float at)
                {
                    if ((style & asked) != 0)
                    {
                        canvas.DrawRect(new SKRect(left, at, left + line.Width, at + 1), paint);
                    }
                }
            }
        }, nudged: false);
    }

    /// <summary>TextRenderingHint: one bit a pixel, or the edges smoothed, in subpixels only upright and on what is shown.</summary>
    private static SKFontEdging EdgingOf(GpGraphics graphics, bool turned)
    {
        const int SystemDefault = 0, OneBitFitted = 1, OneBit = 2, ClearType = 5;
        bool subpixels = graphics.State.TextHint is SystemDefault or ClearType && graphics.Surface.IsOpaque && !turned;
        return graphics.State.TextHint is OneBitFitted or OneBit ? SKFontEdging.Alias : subpixels ? SKFontEdging.SubpixelAntialias : SKFontEdging.Antialias;
    }

    /// <summary>Its letters' outlines added to a path.</summary>
    public void Outline(GpPath path)
    {
        float y = Top + ascent;
        foreach (Line line in lines)
        {
            using SKPath outline = font.GetTextPath(line.Text, new SKPoint(LeftOf(line.Width), y));
            path.Add(outline);
            y += spacing;
        }
    }
}
