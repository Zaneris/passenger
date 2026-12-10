using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.TextFormatting.Unicode;

namespace Passenger.Terminal;

/// <summary>Rows as the view draws them: each line's runs shaped once and kept with where they go from the row's top,
/// for as long as the line shows the cells they were shaped from (unwritten, or written again alike), the columns chosen
/// and linked on it are the same and the look stands, so a frame shapes only the lines whose cells changed since it last
/// drew them and draws the rest as kept. A log scrolling up the screen shapes the line it brings and no other. A line a
/// frame did not draw lets its runs go.</summary>
public sealed partial class TerminalView
{
    private readonly Drawings drawings = new();
    private readonly Dictionary<IBrush, Pen> pens = new(ReferenceEqualityComparer.Instance);

    /// <summary>The columns links cover on the row being drawn, from the frame's links.</summary>
    private readonly List<(int From, int To)> rowLinks = [];

    /// <summary>The links drawn as links in this frame, and those found around one line.</summary>
    private readonly List<TerminalLink> shownLinks = [];
    private readonly List<TerminalLink> foundLinks = [];

    /// <summary>Links found before, given again while they are where they were rather than made anew.</summary>
    private readonly List<TerminalLink> knownLinks = [];

    /// <summary>What the host said each address a program linked opens (<see cref="LinkTo"/>), asked once for each.</summary>
    private readonly Dictionary<string, object?> programTargets = new(StringComparer.Ordinal);

    /// <summary>A line's text as its links are looked for in it, and the row (from the line's first) and column of
    /// the cell each of its characters came from.</summary>
    private char[] linkText = new char[512];
    private int[] linkRows = new int[512];
    private int[] linkColumns = new int[512];

    private CursorText? cursorText;

    /// <summary>The stretches last asked for (<see cref="Stretches"/>).</summary>
    private readonly List<(int From, int To)> stretches = [];

    /// <summary>Where in a row's parts the runs of the Arabic word being shaped stand, to share its room (<see cref="Spread"/>).</summary>
    private readonly List<int> spread = [];

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(background, new Rect(Bounds.Size));
        if (session is null)
        {
            return;
        }
        TerminalScreen screen = session.Screen;
        Typeface plain = new(FontFamily);
        long first = TopLine;
        ((long Line, int Column) Start, (long Line, int Column) End)? range = Ordered();
        FindShownLinks(screen, first);
        for (int row = 0; row < screen.Rows; row++)
        {
            long line = first + row;
            if (line >= screen.ScreenTop + screen.Rows)
            {
                break;
            }
            double y = Pad + (row * cellHeight);
            TerminalLine shown = screen.LineAt(line);
            DrawMatches(context, shown, line, y);
            DrawLine(context, shown, line, y, plain, range, screen.Columns);
            DrawHiddenLink(context, shown, line, y);
        }
        drawings.EndFrame();
        if (first != screen.ScreenTop)
        {
            return;
        }
        if (Composing)
        {
            DrawComposition(context, screen);
        }
        else if (screen.CursorVisible)
        {
            DrawCursor(context, screen, plain);
        }
    }

    /// <summary>Lets go of every row's runs, for a new look or font.</summary>
    private void ForgetDrawings()
    {
        drawings.Clear();
        kashidas.Clear();
        widensArabic = null;
        cursorText?.Text?.Dispose();
        cursorText = null;
        ForgetComposed();
    }

    private void DrawLine(DrawingContext context, TerminalLine line, long index, double y, Typeface plain,
        ((long Line, int Column) Start, (long Line, int Column) End)? range, int columns)
    {
        (int chosenFrom, int chosenTo) = Chosen(range, index, line.Cells.Length);
        LinkedOn(index, columns);
        Drawn drawn = drawings.Of(line);
        if (!drawn.Shows(line, chosenFrom, chosenTo, rowLinks))
        {
            drawn.Reset(line, chosenFrom, chosenTo, rowLinks);
            Shape(drawn, line, plain);
        }
        foreach (Part part in drawn.Parts)
        {
            if (part.Fill is { } fill)
            {
                context.FillRectangle(fill, new Rect(part.Area.X, y + part.Area.Y, part.Area.Width, part.Area.Height));
            }
            if (part.Text is null)
            {
                continue;
            }
            if (part.Dim)
            {
                using (context.PushOpacity(TerminalColours.Faint))
                {
                    DrawInk(context, part, y);
                }
            }
            else
            {
                DrawInk(context, part, y);
            }
        }
    }

    /// <summary>A run's text and the lines over it.</summary>
    private void DrawInk(DrawingContext context, Part part, double y)
    {
        Point at = new(part.At.X, y + part.At.Y);
        if (part.Fitted)
        {
            using (context.PushClip(new Rect(part.Ink.X, y, part.Ink.Width, part.Ink.Height)))
            {
                DrawNarrowed(context, part.Text!, at, part.Narrowed, part.Cut);
            }
        }
        else
        {
            part.Text!.Draw(context, at);
        }
        if (part.Under is { } under)
        {
            double line = y + cellHeight - part.UnderBy;
            context.DrawLine(under, new Point(part.Area.X, line), new Point(part.Area.Right, line));
        }
        if (part.Strike is { } strike)
        {
            context.DrawLine(strike, new Point(part.Area.X, y + (cellHeight / 2)), new Point(part.Area.Right, y + (cellHeight / 2)));
        }
    }

    /// <summary>Shaped text drawn at a point, as narrow as <paramref name="narrowed"/> of its width (none at 0 or 1), or
    /// with a kashida of it cut short (<see cref="Cut"/>).</summary>
    private static void DrawNarrowed(DrawingContext context, TextLine text, Point at, double narrowed, Cut cut)
    {
        if (cut.By > 0)
        {
            DrawCut(context, text, at, cut);
            return;
        }
        if (narrowed is <= 0 or >= 1)
        {
            text.Draw(context, at);
            return;
        }
        using (context.PushTransform(Matrix.CreateScale(narrowed, 1) * Matrix.CreateTranslation(at.X, at.Y)))
        {
            text.Draw(context, default);
        }
    }

    /// <summary>The columns of a line a selection covers, from and to; from past to when it covers none.</summary>
    private static (int From, int To) Chosen(((long Line, int Column) Start, (long Line, int Column) End)? range, long line, int length)
    {
        if (range is not { } r || line < r.Start.Line || line > r.End.Line)
        {
            return (0, -1);
        }
        int from = Math.Max(0, line == r.Start.Line ? r.Start.Column : 0);
        int to = Math.Min(length - 1, line == r.End.Line ? r.End.Column : int.MaxValue);
        return from <= to ? (from, to) : (0, -1);
    }

    /// <summary>A line cut into runs, each shaped: cells drawn alike in the terminal's font, every glyph of which is a
    /// column wide so it stays on the grid; a word of a script the terminal's font lacks shaped whole across its cells, so
    /// its letters join as they are written; a wide character, a letter with its marks or one another font draws alone,
    /// fitted to its cells, an emoji with its skin tone or the emoji joined to it over theirs too. A run holds cells read
    /// one way only, so it is drawn whole where the row's order (<see cref="TerminalLine.Order"/>) puts them.</summary>
    private void Shape(Drawn drawn, TerminalLine line, Typeface plain)
    {
        Cell[] cells = line.Cells;
        CellOrder? order = line.Order;
        int column = 0;
        (int From, int To) spreading = default;
        while (column < cells.Length)
        {
            if (column >= spreading.To)
            {
                Spread(drawn, line, spreading);
            }
            Cell head = cells[column];
            bool chosen = drawn.IsChosen(column);
            bool isLink = Linked(column);
            int end = column + 1;
            if (IsBlock(line, column))
            {
                // A run of one element filling its cells' width is one rectangle, with no seam between them.
                while (BlockElements.Spans(head.Rune) && end < cells.Length && cells[end].Rune == head.Rune && IsBlock(line, end) && cells[end].Style == head.Style
                    && drawn.IsChosen(end) == chosen && SameWay(order, column, end))
                {
                    end++;
                }
                ShapeBlocks(drawn, line, column, end, chosen);
                column = end;
                continue;
            }
            if (Across(line, column, out (int From, int To) word) is { } across)
            {
                while (end < across.To && Linked(end) == isLink)
                {
                    end++;
                }
                int made = drawn.Parts.Count;
                ShapeAcross(drawn, line, column, end, plain, isLink);
                if (word.To > word.From && drawn.Parts.Count > made && drawn.Parts[^1] is { Text: not null, Fitted: true })
                {
                    spreading = word;
                    spread.Add(drawn.Parts.Count - 1);
                }
                column = end;
                continue;
            }
            bool alone = !InRun(line, column);
            if (!alone)
            {
                while (end < cells.Length && InRun(line, end) && !IsBlock(line, end) && cells[end].Style == head.Style && drawn.IsChosen(end) == chosen
                    && Linked(end) == isLink && SameWay(order, column, end))
                {
                    end++;
                }
            }
            else
            {
                if (head.Width == 2 && end < cells.Length)
                {
                    end++;
                }
                // A spacing mark (a Devanagari vowel sign) has a column of its own, but is shaped with the letter before it.
                while (end < cells.Length && cells[end].Width == 1 && CharUnicodeInfo.GetUnicodeCategory(cells[end].Rune) == UnicodeCategory.SpacingCombiningMark
                    && cells[end].Style == head.Style && drawn.IsChosen(end) == chosen && SameWay(order, column, end))
                {
                    end++;
                }
                // A skin tone or a joined emoji has the columns the shell counts, but is one glyph with the emoji before it.
                for (int last = column; end < cells.Length && cells[end].Style == head.Style && drawn.IsChosen(end) == chosen && SameWay(order, column, end)
                    && GoesOnEmoji(line, last, end);)
                {
                    last = end;
                    end = Math.Min(cells.Length, end + Math.Max(1, (int)cells[end].Width));
                }
            }
            ShapeRun(drawn, line, column, end, plain, chosen, alone ? Fitting.Alone : Fitting.OnGrid, isLink);
            column = end;
        }
        Spread(drawn, line, spreading);
    }

    /// <summary>The runs of an Arabic word shaped a run at a time (<see cref="Kashidas.Run"/>), the parts
    /// <see cref="spread"/> holds, placed from its right, where it is read from, so the room their ink leaves in the
    /// word's cells stands evenly between them, at most <see cref="Kashidas.Apart"/> of a cell, the rest at the word's
    /// ends (<see cref="Kashidas.Spread"/>), each drawn within those cells.</summary>
    private void Spread(Drawn drawn, TerminalLine line, (int From, int To) word)
    {
        int count = spread.Count;
        if (count > 0 && line.Order?.RightToLeft(word.From) == true)
        {
            Span<double> widths = count <= 64 ? stackalloc double[64] : new double[count];
            Span<double> starts = count <= 64 ? stackalloc double[64] : new double[count];
            for (int run = 0; run < count; run++)
            {
                (double left, double right) = InkOf(drawn.Parts[spread[run]]);
                widths[run] = right - left;
            }
            Rect area = Area(line, word.From, word.To);
            Kashidas.Spread(area.Width, cellWidth, widths[..count], starts[..count]);
            for (int run = 0; run < count; run++)
            {
                Part part = drawn.Parts[spread[run]];
                drawn.Parts[spread[run]] = part with { At = new Point(area.Right - starts[run] - InkOf(part).Right, part.At.Y), Ink = area };
            }
        }
        spread.Clear();
    }

    /// <summary>Where a fitted part's ink begins and ends across it as it is drawn (<see cref="DrawNarrowed"/>), by its
    /// glyphs' outlines: a letter's own room beside it, an alef's most of all, is room its word shares. Its advance where
    /// the face tells no outline.</summary>
    private static (double Left, double Right) InkOf(Part part)
    {
        TextLine text = part.Text!;
        double left = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double x = 0;
        foreach (TextRun run in text.TextRuns)
        {
            if (run is not ShapedTextRun shaped)
            {
                continue;
            }
            GlyphRun glyphs = shaped.GlyphRun;
            double scale = glyphs.FontRenderingEmSize / glyphs.GlyphTypeface.Metrics.DesignEmHeight;
            foreach (GlyphInfo glyph in glyphs.GlyphInfos)
            {
                if (glyphs.GlyphTypeface.TryGetGlyphMetrics(glyph.GlyphIndex, out GlyphMetrics outline) && outline.Width > 0)
                {
                    double from = x + glyph.GlyphOffset.X + (outline.XBearing * scale);
                    left = Math.Min(left, from);
                    right = Math.Max(right, from + (outline.Width * scale));
                }
                x += glyph.GlyphAdvance;
            }
        }
        if (left > right)
        {
            (left, right) = (0, text.WidthIncludingTrailingWhitespace);
        }
        double narrowed = part.Narrowed is > 0 and < 1 ? part.Narrowed : 1;
        return (left * narrowed, (right - part.Cut.By) * narrowed);
    }

    /// <summary>Whether two of a row's cells are read the same way, as cells drawn in one run are.</summary>
    private static bool SameWay(CellOrder? order, int one, int other) => order is null || order.Level(one) == order.Level(other);

    /// <summary>Whether the cell at a column goes on the emoji whose last part is at <paramref name="last"/> as one glyph: a
    /// skin tone after an emoji, or any character after a joiner the emoji's grapheme ends with (a woman, a laptop).</summary>
    private static bool GoesOnEmoji(TerminalLine line, int last, int column)
    {
        Cell cell = line.Cells[column];
        if (cell.Width == 0 || cell.Rune == 0)
        {
            return false;
        }
        Span<char> scratch = stackalloc char[2];
        ReadOnlySpan<char> before = line.TextOf(last, scratch);
        return before is [.., '\u200D'] || (cell.Rune is >= 0x1F3FB and <= 0x1F3FF && new Avalonia.Media.TextFormatting.Unicode.Codepoint((uint)line.Cells[last].Rune).IsEmoji);
    }

    /// <summary>The cells, from and past the last, of the run holding a line's cell that is shaped whole across them: one
    /// script's letters the terminal's font lacks, in one style and read one way (<see cref="ScriptAcross"/>), which join
    /// and reorder across the cells a program counts them in (Devanagari's conjuncts, Arabic's joining forms); of Arabic
    /// that kashidas widen (<see cref="WidensArabic"/>) the letters <see cref="Kashidas.Run"/> shapes together, and a
    /// Hebrew letter's own cell alone, as a letter that joins nothing keeps its cell; null for a cell of no such run.</summary>
    private (int From, int To)? Across(TerminalLine line, int column) => Across(line, column, out _);

    /// <summary>The run holding a line's cell that is shaped whole across its cells (<see cref="Across(TerminalLine, int)"/>),
    /// and the word it is a run of where its room is shared with the word's other runs (<see cref="Kashidas.Spread"/>):
    /// empty for any other.</summary>
    private (int From, int To)? Across(TerminalLine line, int column, out (int From, int To) word)
    {
        word = default;
        if (ScriptAcross(line, column) is not { } script)
        {
            return null;
        }
        if (script == Script.Hebrew)
        {
            return (column, column + 1);
        }
        Cell[] cells = line.Cells;
        CellOrder? order = line.Order;
        int from = column;
        int to = column + 1;
        while (from > 0 && cells[from - 1].Style == cells[column].Style && ScriptAcross(line, from - 1) == script && SameWay(order, column, from - 1))
        {
            from--;
        }
        while (to < cells.Length && cells[to].Style == cells[column].Style && ScriptAcross(line, to) == script && SameWay(order, column, to))
        {
            to++;
        }
        if (script != Script.Arabic || !WidensArabic())
        {
            return (from, to);
        }
        Span<int> letters = to - from <= 256 ? stackalloc int[256] : new int[to - from];
        for (int letter = from; letter < to; letter++)
        {
            letters[letter - from] = cells[letter].Rune;
        }
        (int first, int past) = Kashidas.Run(letters[..(to - from)], column - from);
        word = (from, to);
        return (from + first, from + past);
    }

    /// <summary>The script a line's cell is shaped in with its neighbours of that script: that of a column-wide letter
    /// (its marks with it) the terminal's font lacks, Arabic for a kashida a program wrote between two; null for any
    /// other cell, which stays on its own cells.</summary>
    private Script? ScriptAcross(TerminalLine line, int column)
    {
        Cell cell = line.Cells[column];
        if (cell.Width != 1 || cell.Rune == 0 || InRun(line, column) || IsBlock(line, column))
        {
            return null;
        }
        Script script = cell.Rune == Kashidas.Kashida ? Script.Arabic : new Codepoint((uint)cell.Rune).Script;
        return script is Script.Common or Script.Inherited or Script.Unknown ? null : script;
    }

    /// <summary>A word shaped whole across its cells (<see cref="Across"/>) and fitted to them, over its cells' fill
    /// chosen or not cell by cell, so a selection over part of it never breaks its letters' joins.</summary>
    private void ShapeAcross(Drawn drawn, TerminalLine line, int from, int to, Typeface plain, bool isLink)
    {
        CellStyle style = line.Cells[from].Style;
        for (int start = from; start < to;)
        {
            bool chosen = drawn.IsChosen(start);
            int stop = start + 1;
            while (stop < to && drawn.IsChosen(stop) == chosen)
            {
                stop++;
            }
            if (Painted(line, style, start, stop, chosen, isLink) is (_, Rect area, { } fill))
            {
                drawn.Parts.Add(new Part(area, fill));
            }
            start = stop;
        }
        ShapeRun(drawn, line, from, to, plain, chosen: false, Fitting.Across, isLink, filled: true);
    }

    /// <summary>Whether a line's cell is a block element alone, drawn as the share of its cell it fills.</summary>
    private static bool IsBlock(TerminalLine line, int column) =>
        line.Cells[column] is { Width: 1 } cell && BlockElements.Of(cell.Rune).Length > 0 && line.IsOneCodePoint(column);

    /// <summary>A run of one block element, a cell long unless the element spans its cell's width: its share filled in the
    /// text's colour over the cells' background.</summary>
    private void ShapeBlocks(Drawn drawn, TerminalLine line, int from, int to, bool chosen)
    {
        Cell head = line.Cells[from];
        CellStyle style = head.Style;
        (IBrush fore, Rect area, IBrush? fill) = Painted(line, style, from, to, chosen, isLink: false);
        double x = area.X;
        if (fill is not null)
        {
            drawn.Parts.Add(new Part(area, fill));
        }
        if (style.Flags.HasFlag(CellFlags.Hidden))
        {
            return;
        }
        foreach (Rect share in BlockElements.Of(head.Rune))
        {
            drawn.Parts.Add(new Part(new Rect(x + (share.X * area.Width), share.Y * cellHeight, share.Width * area.Width, share.Height * cellHeight), fore));
        }
    }

    /// <summary>A run of cells' text colour, place and fill: its style's colours, swapped where it is inverse, a link's colour
    /// for its text, and its background filled where chosen, inverse or given one.</summary>
    private (IBrush Fore, Rect Area, IBrush? Fill) Painted(TerminalLine line, CellStyle style, int from, int to, bool chosen, bool isLink)
    {
        bool inverse = style.Flags.HasFlag(CellFlags.Inverse);
        IBrush fore = isLink && !inverse ? link : Colour(style.Fore, foreground);
        IBrush back = Colour(style.Back, background);
        if (inverse)
        {
            (fore, back) = (back, fore);
        }
        return (fore, Area(line, from, to), chosen ? selection : style.Back != CellStyle.Default || inverse ? back : null);
    }

    /// <summary>Where a row's cells from one column to before another, read one way, are drawn from the row's top: side
    /// by side from the leftmost's place as the row is ordered (<see cref="TerminalLine.Order"/>).</summary>
    private Rect Area(TerminalLine line, int from, int to) =>
        new(Pad + ((line.Order?.LeftOf(from, to) ?? from) * cellWidth), 0, (to - from) * cellWidth, cellHeight);

    /// <summary>The stretches of places, counted from a row's left, its cells from one column to another (both in them)
    /// are drawn in, left to right: one where the row is drawn in the order written. Read before the next call.</summary>
    private List<(int From, int To)> Stretches(TerminalLine line, int from, int to)
    {
        stretches.Clear();
        if (from > to)
        {
            return stretches;
        }
        if (line.Order is { } order)
        {
            order.Stretches(from, to, stretches);
        }
        else
        {
            stretches.Add((from, to));
        }
        return stretches;
    }

    private bool Linked(int column)
    {
        foreach ((int from, int to) in rowLinks)
        {
            if (from <= column && column <= to)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A run's text shaped, over its cells' fill unless it was <paramref name="filled"/> already, and placed on its
    /// cells as <paramref name="fitting"/> says.</summary>
    private void ShapeRun(Drawn drawn, TerminalLine line, int from, int to, Typeface plain, bool chosen, Fitting fitting, bool isLink, bool filled = false)
    {
        CellStyle style = line.Cells[from].Style;
        (IBrush fore, Rect area, IBrush? fill) = Painted(line, style, from, to, chosen, isLink);
        if (filled)
        {
            fill = null;
        }
        double x = area.X;
        bool back = line.Order?.RightToLeft(from) == true;
        ReadOnlyMemory<char> text = drawn.Write(line, from, to);
        if (style.Flags.HasFlag(CellFlags.Hidden) || text.Span.Trim().IsEmpty)
        {
            if (fill is not null)
            {
                drawn.Parts.Add(new Part(area, fill));
            }
            return;
        }
        Typeface face = new(plain.FontFamily, style.Flags.HasFlag(CellFlags.Italic) ? FontStyle.Italic : FontStyle.Normal,
            style.Flags.HasFlag(CellFlags.Bold) ? FontWeight.Bold : FontWeight.Normal);
        double narrowed = 1;
        Cut cut = default;
        (TextLine? shaped, Point at) = fitting switch
        {
            Fitting.Across => Narrowed(text, area, face, fore, out narrowed, out cut, back),
            Fitting.Alone => Fit(text, area, face, fore, back),
            _ => Placed(Shape(text, face, FontSize, fore, back), x),
        };
        Pen? under = isLink ? PenOf(linkUnderline) : style.Flags.HasFlag(CellFlags.Underline) ? PenOf(fore) : null;
        drawn.Parts.Add(new Part(area, fill)
        {
            Text = shaped,
            At = at,
            Fitted = fitting != Fitting.OnGrid,
            Ink = area,
            Narrowed = narrowed,
            Cut = cut,
            Dim = style.Flags.HasFlag(CellFlags.Dim),
            Under = under,
            UnderBy = isLink ? 2.5 : 2,
            Strike = style.Flags.HasFlag(CellFlags.Strike) ? PenOf(fore) : null,
        });
    }

    /// <summary>A run shaped whole (<see cref="Across"/>) at the terminal's size on its font's baseline, from its first
    /// cell (its rightmost where it reads right to left, <paramref name="back"/>, a lone cell's letter in its middle);
    /// made as narrow as its cells where it is wider (<paramref name="narrowed"/>, of its width), so it never covers
    /// the next, and Arabic as wide as they are where it is narrower, by kashidas at its joins
    /// (<see cref="Widened"/>), the last cut short by <paramref name="cut"/>.</summary>
    private (TextLine? Text, Point At) Narrowed(ReadOnlyMemory<char> text, Rect cells, Typeface face, IBrush brush, out double narrowed, out Cut cut, bool back)
    {
        TextLine? shaped = Shape(text, face, FontSize, brush, back);
        narrowed = 1;
        cut = default;
        if (shaped is null)
        {
            return (null, default);
        }
        double width = shaped.WidthIncludingTrailingWhitespace;
        if (width > cells.Width + 0.5)
        {
            narrowed = cells.Width / width;
        }
        else if (Widened(text, shaped, cells.Width, face, brush, back) is (TextLine wider, Cut trimmed))
        {
            shaped.Dispose();
            shaped = wider;
            cut = trimmed;
            width = wider.WidthIncludingTrailingWhitespace - trimmed.By;
        }
        double room = Math.Max(0, cells.Width - width);
        double x = !back ? cells.X : cells.Width > cellWidth * 1.5 ? cells.X + room : cells.X + (room / 2);
        return (shaped, new Point(x, cells.Y + baseline - shaped.Baseline));
    }

    /// <summary>A run shaped at its column, centred in the row's height.</summary>
    private (TextLine? Text, Point At) Placed(TextLine? shaped, double x) => (shaped, new Point(x, shaped is null ? 0 : (cellHeight - shaped.Height) / 2));

    /// <summary>A grapheme shaped to be drawn within its cells: another font's glyph (an emoji's, a Han character's)
    /// made smaller when it is wider than they are, so it never covers the next, and centred in them.</summary>
    private (TextLine? Text, Point At) Fit(ReadOnlyMemory<char> text, Rect cells, Typeface face, IBrush brush, bool back = false)
    {
        TextLine? shaped = Shape(text, face, FontSize, brush, back);
        if (shaped is null)
        {
            return (null, default);
        }
        double width = shaped.WidthIncludingTrailingWhitespace;
        if (width > cells.Width + 0.5 || shaped.Height > cells.Height * 1.4)
        {
            double scale = Math.Min(cells.Width / width, cells.Height * 1.25 / shaped.Height);
            shaped.Dispose();
            shaped = Shape(text, face, FontSize * scale, brush, back);
            if (shaped is null)
            {
                return (null, default);
            }
            width = shaped.WidthIncludingTrailingWhitespace;
        }
        return (shaped, new Point(cells.X + Math.Max(0, (cells.Width - width) / 2), cells.Y + ((cells.Height - shaped.Height) / 2)));
    }

    /// <summary>A run's text shaped as one line, laid right to left where it is read so (<paramref name="back"/>), which
    /// turns its marks and brackets with it.</summary>
    private static TextLine? Shape(ReadOnlyMemory<char> text, Typeface face, double size, IBrush brush, bool back = false)
    {
        GenericTextRunProperties run = new(face, size, foregroundBrush: brush, cultureInfo: CultureInfo.InvariantCulture);
        return TextFormatter.Current.FormatLine(new RunText(text, run), 0, double.PositiveInfinity, back ? new BackParagraph(run) : new RowParagraph(run));
    }

    private Pen PenOf(IBrush brush)
    {
        if (!pens.TryGetValue(brush, out Pen? pen))
        {
            pens[brush] = pen = new Pen(brush, 1);
        }
        return pen;
    }

    /// <summary>A hidden link under the pointer with no key held: underlined faintly in the text's colour, so a file
    /// path shows that a Cmd+click opens it.</summary>
    private void DrawHiddenLink(DrawingContext context, TerminalLine shown, long line, double y)
    {
        if (HoveredLink is not { Hidden: true } hovered || held.HasFlag(LinkKey) || line < hovered.FromLine || line > hovered.ToLine)
        {
            return;
        }
        int from = line == hovered.FromLine ? hovered.FromColumn : 0;
        int to = line == hovered.ToLine ? hovered.ToColumn : shown.Cells.Length - 1;
        double under = y + cellHeight - 2.5;
        using (context.PushOpacity(ActualThemeVariant == Avalonia.Styling.ThemeVariant.Light ? 0.4 : 0.5))
        {
            foreach ((int first, int last) in Stretches(shown, from, to))
            {
                context.DrawLine(PenOf(foreground), new Point(Pad + (first * cellWidth), under), new Point(Pad + ((last + 1) * cellWidth), under));
            }
        }
    }

    private void DrawCursor(DrawingContext context, TerminalScreen screen, Typeface plain)
    {
        int column = Math.Min(screen.CursorColumn, screen.Columns - 1);
        TerminalLine line = screen.Lines[screen.CursorRow];
        Cell cell = line.Cells[column];
        double x = Area(line, column, Math.Min(column + Math.Max(1, (int)cell.Width), line.Cells.Length)).X;
        double y = Pad + (screen.CursorRow * cellHeight);
        double width = cellWidth * Math.Max(1, (int)cell.Width);
        if (!IsFocused)
        {
            context.DrawRectangle(null, PenOf(cursor), new Rect(x + 0.5, y + 0.5, width - 1, cellHeight - 1));
            return;
        }
        if (!cursorOn)
        {
            return;
        }
        switch (screen.RequestedCursorShape ?? CursorStyle)
        {
            case CursorShape.Bar:
                // On a whole unit, as the editor's caret is, so the line is as broad as set and as sharp; before its character as it is read.
                double bar = Math.Min(CursorWidth, width);
                context.FillRectangle(cursor, new Rect(line.Order?.RightToLeft(column) == true ? Math.Round(x + width) - bar : Math.Round(x), y, bar, cellHeight));
                break;
            case CursorShape.Underline:
                double thickness = Math.Min(CursorWidth, cellHeight);
                context.FillRectangle(cursor, new Rect(x, y + cellHeight - thickness, width, thickness));
                break;
            default:
                context.FillRectangle(cursor, new Rect(x, y, width, cellHeight));
                if (cell.Rune != 0)
                {
                    CursorText shown = CursorTextOf(line, column, new Rect(x, 0, width, cellHeight), plain);
                    if (shown.Text is { } text)
                    {
                        using (context.PushClip(new Rect(x, y, width, cellHeight)))
                        {
                            DrawNarrowed(context, text, new Point(shown.At.X, y + shown.At.Y), shown.Narrowed, shown.Cut);
                        }
                    }
                }
                break;
        }
    }

    /// <summary>The character under the block cursor shaped in the background's colour: the one kept while its cell is.</summary>
    private CursorText CursorTextOf(TerminalLine line, int column, Rect cells, Typeface plain)
    {
        if (cursorText is { } kept && ReferenceEquals(kept.Line, line) && kept.Writes == line.Writes && kept.Column == column && kept.Width == cells.Width)
        {
            return kept;
        }
        cursorText?.Text?.Dispose();
        // A letter of a word shaped whole is drawn where its row drew the word, its part in the cursor's cell shown.
        double narrowed = 1;
        Cut cut = default;
        bool back = line.Order?.RightToLeft(column) == true;
        TextLine? text;
        Point at;
        if (Across(line, column) is (int from, int to))
        {
            Rect run = Area(line, from, to);
            (text, at) = Narrowed(line.Text(from, to).AsMemory(), run, plain, background, out narrowed, out cut, back);
            at = new Point(DrawnAt(line, run) ?? at.X, at.Y);
        }
        else
        {
            (text, at) = Fit(line.TextOf(column).AsMemory(), cells, plain, background, back);
        }
        return cursorText = new CursorText(line, line.Writes, column, cells.Width, text, at, narrowed, cut);
    }

    /// <summary>Where the row drawn for a line in this frame placed the text over a run's cells: null where it drew none.</summary>
    private double? DrawnAt(TerminalLine line, Rect run)
    {
        if (drawings.Shown(line) is { } drawn)
        {
            foreach (Part part in drawn.Parts)
            {
                if (part is { Text: not null, Fitted: true } && part.Area == run)
                {
                    return part.At.X;
                }
            }
        }
        return null;
    }

    /// <summary>The links drawn as links on the rows shown, into <see cref="shownLinks"/>: every one not hidden, and the
    /// hidden one under the pointer while Cmd or Ctrl is held.</summary>
    private void FindShownLinks(TerminalScreen screen, long first)
    {
        shownLinks.Clear();
        if (Links is null && LinkTo is null)
        {
            return;
        }
        long last = Math.Min(first + screen.Rows, screen.ScreenTop + screen.Rows) - 1;
        for (long line = first; line <= last; line++)
        {
            LinksAround(screen, line, out long end);
            foreach (TerminalLink found in foundLinks)
            {
                if (!found.Hidden || (found == HoveredLink && held.HasFlag(LinkKey)))
                {
                    shownLinks.Add(found);
                }
            }
            line = end;
        }
    }

    /// <summary>The columns of a row that the frame's links cover, into <see cref="rowLinks"/>.</summary>
    private void LinkedOn(long line, int columns)
    {
        rowLinks.Clear();
        foreach (TerminalLink each in shownLinks)
        {
            if (line >= each.FromLine && line <= each.ToLine)
            {
                rowLinks.Add((line == each.FromLine ? each.FromColumn : 0, line == each.ToLine ? each.ToColumn : columns - 1));
            }
        }
    }

    /// <summary>The links on the line a row is part of, into <see cref="foundLinks"/>: its text is read with the rows it
    /// wrapped from and onto (sixteen at most each way), so a long address wrapped across them is one link.
    /// <paramref name="end"/> is that line's last row.</summary>
    private void LinksAround(TerminalScreen screen, long line, out long end)
    {
        const int Rows = 16;
        foundLinks.Clear();
        long last = screen.ScreenTop + screen.Rows - 1;
        long first = line;
        while (first > screen.FirstLine && line - first < Rows && screen.LineAt(first - 1).Wrapped)
        {
            first--;
        }
        end = line;
        while (end < last && end - line < Rows && screen.LineAt(end).Wrapped)
        {
            end++;
        }
        Span<char> scratch = stackalloc char[2];
        int length = 0;
        for (long each = first; each <= end; each++)
        {
            TerminalLine shown = screen.LineAt(each);
            int count = each == end ? shown.Length : shown.Cells.Length;
            for (int c = 0; c < count; c++)
            {
                if (shown.Cells[c].Width == 0)
                {
                    continue;
                }
                ReadOnlySpan<char> text = shown.TextOf(c, scratch);
                if (length + text.Length > linkText.Length)
                {
                    int grown = Math.Max(linkText.Length * 2, length + text.Length);
                    Array.Resize(ref linkText, grown);
                    Array.Resize(ref linkRows, grown);
                    Array.Resize(ref linkColumns, grown);
                }
                text.CopyTo(linkText.AsSpan(length));
                linkRows.AsSpan(length, text.Length).Fill((int)(each - first));
                linkColumns.AsSpan(length, text.Length).Fill(c);
                length += text.Length;
            }
        }
        if (length == 0)
        {
            return;
        }
        ProgramLinks(screen, first, end);
        if (Links is null)
        {
            return;
        }
        IReadOnlyList<(int Start, int Length, object Target, bool Hidden)> found = Links(linkText.AsSpan(0, length));
        for (int i = 0; i < found.Count; i++)
        {
            (int start, int count, object target, bool hidden) = found[i];
            if (count > 0 && start + count <= length)
            {
                int stop = start + count - 1;
                long toLine = first + linkRows[stop];
                Cell[] cells = screen.LineAt(toLine).Cells;
                int toColumn = Math.Min(linkColumns[stop] + cells[linkColumns[stop]].Width - 1, cells.Length - 1);
                foundLinks.Add(Known(first + linkRows[start], linkColumns[start], toLine, toColumn, target, hidden));
            }
        }
    }

    /// <summary>The links a program made on the rows of one line (OSC 8), into <see cref="foundLinks"/>: each run of cells
    /// linked to one address, across the rows it wraps over, that the host opens something for.</summary>
    private void ProgramLinks(TerminalScreen screen, long first, long end)
    {
        if (LinkTo is null)
        {
            return;
        }
        string? open = null;
        (long Line, int Column) from = default;
        (long Line, int Column) to = default;
        for (long each = first; each <= end; each++)
        {
            TerminalLine shown = screen.LineAt(each);
            if (!shown.Linked)
            {
                Close();
                continue;
            }
            Cell[] cells = shown.Cells;
            for (int c = 0; c < cells.Length; c++)
            {
                if (cells[c].Width == 0)
                {
                    continue;
                }
                string? link = shown.LinkOf(c);
                if (link != open)
                {
                    Close();
                    open = link;
                    from = (each, c);
                }
                to = (each, Math.Min(c + cells[c].Width - 1, cells.Length - 1));
            }
        }
        Close();

        void Close()
        {
            if (open is not null && TargetOf(open) is { } target)
            {
                foundLinks.Add(Known(from.Line, from.Column, to.Line, to.Column, target, hidden: false));
            }
            open = null;
        }
    }

    /// <summary>What a program's link opens, as the host said the first time it was asked.</summary>
    private object? TargetOf(string address)
    {
        if (!programTargets.TryGetValue(address, out object? target))
        {
            if (programTargets.Count >= 256)
            {
                programTargets.Clear();
            }
            target = LinkTo!(address);
            programTargets[address] = target;
        }
        return target;
    }

    /// <summary>A link found where one was before: that one, so finding it again in every frame makes nothing.</summary>
    private TerminalLink Known(long fromLine, int fromColumn, long toLine, int toColumn, object target, bool hidden)
    {
        foreach (TerminalLink known in knownLinks)
        {
            if (known.FromLine == fromLine && known.FromColumn == fromColumn && known.ToLine == toLine && known.ToColumn == toColumn
                && known.Hidden == hidden && Equals(known.Target, target))
            {
                return known;
            }
        }
        if (knownLinks.Count >= 256)
        {
            knownLinks.Clear();
        }
        TerminalLink made = new(fromLine, fromColumn, toLine, toColumn, target, hidden);
        knownLinks.Add(made);
        return made;
    }

    /// <summary>A run of a row: its background, and its text shaped (null for blank or hidden text) with where it goes
    /// from the row's top and the lines drawn over it.</summary>
    private readonly record struct Part(Rect Area, IBrush? Fill)
    {
        public TextLine? Text { get; init; }
        public Point At { get; init; }

        /// <summary>Whether the text is a grapheme or a word fitted to its cells, clipped to them.</summary>
        public bool Fitted { get; init; }

        /// <summary>The cells fitted text is clipped to: its own, or its word's where it shares the word's room (<see cref="Spread"/>).</summary>
        public Rect Ink { get; init; }

        /// <summary>How much narrower than shaped the text is drawn, to fit its cells (<see cref="Narrowed"/>): 1 for not.</summary>
        public double Narrowed { get; init; }

        /// <summary>The slice left out of the text's last kashida, so it fills its cells (<see cref="Widened"/>): none by default.</summary>
        public Cut Cut { get; init; }

        public bool Dim { get; init; }
        public Pen? Under { get; init; }

        /// <summary>How far above the row's foot the underline goes.</summary>
        public double UnderBy { get; init; }

        public Pen? Strike { get; init; }
    }

    private sealed record CursorText(TerminalLine Line, long Writes, int Column, double Width, TextLine? Text, Point At, double Narrowed, Cut Cut);

    /// <summary>How a run's text is placed on its cells: in the terminal's font on the grid, a grapheme fitted to its cells
    /// alone, or a word shaped whole across them (<see cref="Across"/>).</summary>
    private enum Fitting
    {
        OnGrid,
        Alone,
        Across,
    }

    /// <summary>A line's runs as the view shaped them, and what they were shaped from: the line's writes and cells, the
    /// columns chosen on it and those links covered.</summary>
    private sealed class Drawn
    {
        private (int From, int To)[] links = [];
        private char[] text = new char[256];
        private int length;
        private long writes = -1;
        private Cell[] cells = [];
        private int count = -1;
        private int chosenFrom;
        private int chosenTo = -1;

        public List<Part> Parts { get; } = [];

        public bool IsChosen(int column) => chosenFrom <= column && column <= chosenTo;

        /// <summary>Whether the runs show the line as it is, chosen and linked so: unwritten since, or written with what
        /// its cells showed (a program drawing its screen again).</summary>
        public bool Shows(TerminalLine line, int from, int to, List<(int From, int To)> linked)
        {
            if (from != chosenFrom || to != chosenTo || linked.Count != links.Length)
            {
                return false;
            }
            for (int i = 0; i < links.Length; i++)
            {
                if (links[i] != linked[i])
                {
                    return false;
                }
            }
            if (line.Writes == writes)
            {
                return true;
            }
            Cell[] now = line.Cells;
            if (now.Length != count)
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                if (!now[i].Shows(cells[i]))
                {
                    return false;
                }
            }
            writes = line.Writes;
            return true;
        }

        /// <summary>Lets the runs go, to be shaped again for the line as it is now.</summary>
        public void Reset(TerminalLine line, int from, int to, List<(int From, int To)> linked)
        {
            Forget();
            writes = line.Writes;
            if (cells.Length < line.Cells.Length)
            {
                cells = new Cell[line.Cells.Length];
            }
            line.Cells.CopyTo(cells, 0);
            count = line.Cells.Length;
            chosenFrom = from;
            chosenTo = to;
            links = linked.Count == 0 ? [] : [.. linked];
        }

        public void Forget()
        {
            foreach (Part part in Parts)
            {
                part.Text?.Dispose();
            }
            Parts.Clear();
            length = 0;
            writes = -1;
            count = -1;
        }

        /// <summary>The text of a run's cells, written after the runs' before it: what its shaped text reads.</summary>
        public ReadOnlyMemory<char> Write(TerminalLine line, int from, int to)
        {
            Span<char> scratch = stackalloc char[2];
            int start = length;
            for (int i = from; i < to; i++)
            {
                if (line.Cells[i].Width == 0)
                {
                    continue;
                }
                ReadOnlySpan<char> shown = line.TextOf(i, scratch);
                if (length + shown.Length > text.Length)
                {
                    // Runs shaped before keep the array they read.
                    char[] grown = new char[Math.Max(text.Length * 2, length + shown.Length)];
                    text.AsSpan(start, length - start).CopyTo(grown.AsSpan(start));
                    text = grown;
                }
                shown.CopyTo(text.AsSpan(length));
                length += shown.Length;
            }
            return text.AsMemory(start, length - start);
        }
    }

    /// <summary>The rows drawn in the last frame and in this one, by their lines: a frame keeps those it draws again and
    /// lets the rest go, keeping their room for lines to come.</summary>
    private sealed class Drawings
    {
        private readonly Stack<Drawn> spare = new();
        private Dictionary<TerminalLine, Drawn> previous = [];
        private Dictionary<TerminalLine, Drawn> current = [];

        public Drawn Of(TerminalLine line)
        {
            if (current.TryGetValue(line, out Drawn? drawn))
            {
                return drawn;
            }
            if (!previous.Remove(line, out drawn))
            {
                drawn = spare.Count > 0 ? spare.Pop() : new Drawn();
            }
            current[line] = drawn;
            return drawn;
        }

        /// <summary>The runs this frame drew for a line: null for a line it has not drawn.</summary>
        public Drawn? Shown(TerminalLine line) => current.GetValueOrDefault(line);

        public void EndFrame()
        {
            foreach (Drawn stale in previous.Values)
            {
                stale.Forget();
                spare.Push(stale);
            }
            previous.Clear();
            (previous, current) = (current, previous);
        }

        public void Clear()
        {
            EndFrame();
            EndFrame();
        }
    }

    /// <summary>One run's text in one style.</summary>
    private sealed class RunText(ReadOnlyMemory<char> text, TextRunProperties run) : ITextSource
    {
        public TextRun GetTextRun(int textSourceIndex) =>
            textSourceIndex >= text.Length ? new TextEndOfParagraph() : new TextCharacters(text[textSourceIndex..], run);
    }

    /// <summary>A row's run: one line, left to right, unwrapped.</summary>
    private class RowParagraph(TextRunProperties run) : TextParagraphProperties
    {
        public override FlowDirection FlowDirection => FlowDirection.LeftToRight;
        public override TextAlignment TextAlignment => TextAlignment.Left;
        public override double LineHeight => 0;
        public override bool FirstLineInParagraph => true;
        public override TextRunProperties DefaultTextRunProperties => run;
        public override TextWrapping TextWrapping => TextWrapping.NoWrap;
        public override double Indent => 0;
    }

    /// <summary>A run read right to left: a class of its own, so a left-to-right run's paragraph holds no more than its run.</summary>
    private sealed class BackParagraph(TextRunProperties run) : RowParagraph(run)
    {
        public override FlowDirection FlowDirection => FlowDirection.RightToLeft;
    }
}
