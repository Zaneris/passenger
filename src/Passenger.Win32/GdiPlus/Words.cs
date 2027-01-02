using System.Text;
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

    /// <summary>How much of a line there has to be room for, for it to be shown.</summary>
    private const float Least = 1 / 4f;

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
    private readonly float high;
    private readonly float tall;
    private readonly bool isPlain;
    private readonly float apart;
    private readonly List<Line> lines = [];

    /// <summary>A line's text as drawn, how wide it is, which part it is of, where it begins there, how many of that part's letters it shows, which may have dots behind them, and where
    /// the next goes on.</summary>
    private readonly record struct Line(string Text, float Width, Part Of, int From, int Letters, int Until)
    {
        /// <summary>How many of the program's characters it stands for, those that aren't drawn among them.</summary>
        public int Counted => (Until == Of.Text.Length ? Of.Next : Of.PlaceOf(Until)) - Of.PlaceOf(From);

        /// <summary>How wide it is measured: one cut behind a word as wide as what there was room for.</summary>
        public float Measured { get; init; } = Width;
    }

    /// <summary>What lies between two line breaks: its letters as they are drawn, the place of each in the program's own text, and where that goes on behind its break.</summary>
    private sealed record Part(string Text, int[] Places, int Start, int Next)
    {
        /// <summary>Where a letter begins: behind the one before it, as what isn't drawn between the two goes with it.</summary>
        public int PlaceOf(int letter) => letter == 0 ? Start : Places[letter - 1] + 1;
    }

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
        foreach (Part part in PartsOf(text))
        {
            Add(part, room, wraps: !format.Has(GpFormat.NoWrap) && room < float.MaxValue);
        }
        // A line alone that needs no laying out is as high as its letters, whatever lies between lines, and there in any height.
        isPlain = lines.Count == 1 && lines[0].Letters == lines[0].Of.Text.Length && text.AsSpan().IndexOfAny("\r\n\t") < 0 && !IsShaped(text);
        tall = em * (design.Ascent + design.Descent) / design.Em;
        high = isPlain ? tall : spacing;
        // Cut by nothing, all of it is laid out below the rectangle too, unless whole lines are asked for.
        if (area.Height > 0 && !isPlain && (format.Trimming != GpFormat.NoTrimming || format.Has(GpFormat.LineLimit)))
        {
            Shorten(room);
        }
        Fitted = lines.Sum(line => line.Counted);
    }

    /// <summary>A text's parts between its breaks (LF, one behind a CR too): none follows a break at its end. A CR alone is no break and takes no room, nor does a mark of the letter that
    /// Alt goes by.</summary>
    private IEnumerable<Part> PartsOf(string text)
    {
        StringBuilder letters = new();
        List<int> places = [];
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                yield return Taken(i + 1);
                continue;
            }
            // Of two marks the second is a letter.
            bool isMark = format.Hotkey != 0 && text[i] == '&' && !(++i < text.Length && text[i] == '&');
            i -= isMark ? 1 : 0;
            if (!isMark && text[i] != '\r')
            {
                letters.Append(text[i]);
                places.Add(i);
            }
        }
        if (start < text.Length || text.Length == 0)
        {
            yield return Taken(text.Length);
        }

        Part Taken(int next)
        {
            Part part = new(letters.ToString(), [.. places], start, next);
            letters.Clear();
            places.Clear();
            start = next;
            return part;
        }
    }

    /// <summary>Leaves the lines there is a quarter of the height for, or all of it where the format asks for whole ones, the last with as much as its trimming says where more would
    /// follow.</summary>
    private void Shorten(float room)
    {
        const float Hair = 0.01f;
        int most = Math.Max(0, (int)MathF.Floor((area.Height / spacing) + Hair + (format.Has(GpFormat.LineLimit) ? 0 : 1 - Least)));
        if (lines.Count <= most)
        {
            return;
        }
        if (most > 0 && format.Trimming != GpFormat.NoTrimming && room < float.MaxValue)
        {
            lines[most - 1] = Cut(lines[most - 1].Of, lines[most - 1].From, room);
        }
        lines.RemoveRange(most, lines.Count - most);
    }

    public int Fitted { get; }

    public int Count => lines.Count;

    /// <summary>How wide a line's text is, the spaces it ends with left out unless the format counts them.</summary>
    private float Width(string text)
    {
        (string last, float at) = Pieces(format.Has(GpFormat.MeasureTrailingSpaces) ? text : text.TrimEnd(' ')).Last();
        return at + Plain(last);
    }

    /// <summary>How wide a text cut short is with its dots, which stand no further apart than the face has them.</summary>
    private float WidthCut(string text) => Width(text) - (Plain(Ellipsis) * (1 - (1 / apart)));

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
    /// ems apart where there is no format.</summary>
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
            at = stop > at ? stop : !format.IsNone ? at : (MathF.Floor(at / every) + 1) * every;
            yield return (pieces[i], at);
        }
    }

    private void Add(Part part, float room, bool wraps)
    {
        string text = part.Text;
        if (!wraps)
        {
            lines.Add(room < float.MaxValue && format.Trimming != GpFormat.NoTrimming && Width(text) > room + Slack ? Cut(part, 0, room) : Of(0, text.Length, text.Length));
            return;
        }
        int from = 0;
        do
        {
            int end = from + Fitting(text, from, room, string.Empty);
            int space = end > from ? text.LastIndexOf(' ', end - 1, end - from) : -1;
            if (end >= text.Length)
            {
                lines.Add(Of(from, text.Length, text.Length));
                return;
            }
            // At a tab too, which the next line begins with.
            int tab = end > from ? text.LastIndexOf('\t', end - 1, end - from) : -1;
            int cut = text[end] == ' ' || (text[end] == '\t' && end > from) ? end : Math.Max(space, tab > from ? tab : -1) is >= 0 and int last ? last : Math.Max(end, from + 1);
            int next = cut < text.Length && text[cut] == ' ' ? cut + 1 : cut;
            lines.Add(Of(from, cut, next));
            from = next;
        }
        while (from < text.Length);

        Line Of(int first, int end, int until) => new(text[first..end], Width(text[first..end]), part, first, end - first, until);
    }

    /// <summary>How many of a text's characters from one on there is room for, with what comes after them: by ever longer pieces and then by halves, as measuring one more at a time takes as
    /// long as the square of a long text.</summary>
    private int Fitting(string text, int from, float room, string after)
    {
        (int fits, int past) = (0, text.Length - from + 1);
        for (int step = 32; past - fits > 1; step = fits + step < past ? step * 2 : Math.Max(1, (past - fits) / 2))
        {
            int tried = Math.Min(fits + step, past - 1);
            (fits, past) = (after.Length == 0 ? Width(text.Substring(from, tried)) : WidthCut(string.Concat(text.AsSpan(from, tried), after))) <= room + Slack ? (tried, past) : (fits, tried);
        }
        return fits;
    }

    /// <summary>The last of a part's lines that are shown, or one that isn't wrapped: as many letters as there is room for, or whole words, with dots behind them where the format asks.</summary>
    private Line Cut(Part part, int from, float room)
    {
        string rest = part.Text[from..], dots = format.Trimming >= GpFormat.EllipsisCharacter ? Ellipsis : string.Empty;
        int length = Fitting(rest, 0, room, dots);
        if (length == 0 && dots.Length > 0)
        {
            // Where there is no room for a letter with dots behind it, it is cut without them.
            (dots, length) = (string.Empty, Fitting(rest, 0, room, string.Empty));
        }
        if (length < rest.Length)
        {
            // A word a tab stands behind is whole.
            int word = format.Trimming is not (GpFormat.EllipsisWord or GpFormat.TrimWord) ? -1 : rest[length] == '\t' ? length : rest.AsSpan(0, Math.Max(1, length)).LastIndexOfAny(' ', '\t');
            length = Math.Max(1, word > 0 ? word : length);
            // The space behind a word goes with it, over the room too.
            length += length < rest.Length && rest[length] == ' ' ? 1 : 0;
            // A tab no letter stands behind any more is left to what comes after.
            for (; dots.Length == 0 && length > 1 && length < rest.Length && rest[length - 1] == '\t'; length--)
            {
            }
        }
        string shown = rest[..length] + dots;
        float width = dots.Length == 0 ? Width(shown) : WidthCut(shown);
        return new Line(shown, width, part, from, length, from + length)
        {
            Measured = format.Trimming is GpFormat.EllipsisWord or GpFormat.TrimWord ? Math.Max(width, Width(rest[..Fitting(rest, 0, room, string.Empty)])) : width,
        };
    }

    private float Height => (lines.Count * high) + below;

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
            float width = lines.Count == 0 ? 0 : lines.Max(line => line.Measured) + (2 * margin);
            width = area.Width > 0 ? Math.Min(width, area.Width) : width;
            return new RectF(Placed(Align, area.X, area.Width, width), Top, width, area.Height > 0 && !format.Has(GpFormat.NoClip) ? Math.Min(Height, area.Height) : Height);
        }
    }

    /// <summary>Where characters of the text lie in its rectangle: one for each line some of them are on, as high as letters are. None where not even a line
    /// stands in it.</summary>
    public IEnumerable<SKRect> Places(int first, int count)
    {
        bool isCut = area.Width > 0 && area.Height > 0 && !format.Has(GpFormat.NoClip);
        return LinesOf(first, count).Select(place => isCut ? SKRect.Intersect(place, area) : place).Where(place => !place.IsEmpty && (!isCut || area.Height >= spacing * Least));
    }

    private IEnumerable<SKRect> LinesOf(int first, int count)
    {
        float y = Top;
        foreach (Line line in lines)
        {
            (int from, int to) = (LetterAt(line, first), LetterAt(line, first + count));
            if (to > from)
            {
                float left = LeftOf(line.Width);
                if (Seen(line.Text) is var seen && seen != line.Text)
                {
                    int[] order = ReadingOrder.FromLeft(ReadingOrder.Levels(line.Text, FromRight, pairs: false));
                    int[] places = [.. Enumerable.Range(from, to - from).Select(at => Array.IndexOf(order, at))];
                    yield return new SKRect(left + Plain(seen[..places.Min()]), y, left + Plain(seen[..(places.Max() + 1)]), y + tall);
                }
                else if (IsShaped(line.Text) && !line.Text.Contains('\t', StringComparison.Ordinal))
                {
                    Shaped.Reach[] within = ShapedOf(line.Text).Reaches[from..to];
                    yield return new SKRect(left + (within.Min(each => each.Left) * apart), y, left + (within.Max(each => each.Right) * apart), y + tall);
                }
                else
                {
                    yield return new SKRect(left + Reach(line, from), y, left + Reach(line, to), y + tall);
                }
            }
            y += spacing;
        }
    }

    /// <summary>How far a line's letters reach up to one of them; the spaces it ends with take no room.</summary>
    private float Reach(Line line, int letters)
    {
        (string last, float at) = Pieces(line.Text[..letters]).Last();
        return Math.Min(at + Plain(last), line.Width);
    }

    /// <summary>Which of a line's letters is the first from a place in the program's text on; as many as there are where that lies behind it.</summary>
    private static int LetterAt(Line line, int place)
    {
        int found = Array.BinarySearch(line.Of.Places, place);
        return Math.Clamp((found < 0 ? ~found : found) - line.From, 0, line.Letters);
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
