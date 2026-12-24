using System.Buffers;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Editor;

/// <summary>Rows as the editor draws and measures them (a line, or a row soft wrap made of it): formatted with their colours
/// once for each text and colouring, found again by where they start in each frame, copying and hashing nothing; after a
/// key only the changed row is formatted again. Drawing, a caret's x and a click's column use that one formatted row. A
/// line longer than <see cref="LongLineLength"/> is formatted only for the columns on screen, placed by its
/// <see cref="LongLine"/> measure, so a key on a line of a million characters costs about what one on a short line does.</summary>
public sealed partial class CodeEditor
{
    /// <summary>The longest line formatted whole; longer, a window of its columns.</summary>
    private const int LongLineLength = 2048;

    private readonly LineViews views = new();
    private Advances? advances;
    private int colouring;

    /// <summary>A frame's rows' views and those it formats whole, kept from frame to frame.</summary>
    private LineView[] frameViews = [];
    private readonly List<LineView> frameWhole = [];

    /// <summary>The text whose rows on screen the highlighter was last told of.</summary>
    private TextSnapshot? toldShowing;

    /// <summary>How many characters the editor has given the text formatter: each line, window and label it formatted.
    /// What a key or a frame costs to draw.</summary>
    public long CharactersFormatted { get; private set; }

    /// <summary>How many characters the editor has asked its highlighter to colour.</summary>
    public long CharactersColoured { get; private set; }

    /// <summary>How many runs the lines the editor formatted were laid out in: each a glyph run the frame records, shapes and
    /// draws, with the buffers the formatter splits for it.</summary>
    public long RunsFormatted { get; private set; }

    /// <summary>How many characters the editor has read to place a long line's columns, and every view drawn beside it from the
    /// text (the code map) to draw them: what a key costs to measure. A view reading the text adds what it reads here, held to
    /// a short line's cost in a long one by LongTextTests.</summary>
    public long CharactersMeasured { get; private set; }

    /// <summary>How many frames the editor has drawn: what a key costs to draw.</summary>
    public long Frames { get; private set; }

    /// <summary>The caret's blinks, a frame asked for each, which a count of a key's frames leaves out.</summary>
    public long Blinks { get; private set; }

    /// <summary>How many new looks the editor has taken (a font, a theme, a tab's width, a setting of how text is drawn),
    /// each laying out every line again: what a change of settings costs it.</summary>
    public long Restyles { get; private set; }

    /// <summary>The views of the rows a frame shows: the ones they had while their text and colours (and a long line's
    /// window) still serve, the rest made, their colours asked for a run of neighbouring rows at a time.</summary>
    private LineView[] ViewsOf(TextSnapshot text, List<RowSpan> shown, double viewLeft, double viewWidth)
    {
        views.Use(text, colouring);
        TellShowing(text, shown);
        if (frameViews.Length < shown.Count)
        {
            frameViews = new LineView[Math.Max(shown.Count, frameViews.Length * 2)];
        }
        LineView[] found = frameViews;
        List<LineView> whole = frameWhole;
        whole.Clear();
        for (int i = 0; i < shown.Count; i++)
        {
            LineView view = views[shown[i]] ?? views.Add(NewView(text, shown[i]));
            found[i] = view;
            if (view.Long is { } measure)
            {
                double hints = HintsWidth(GapsOn(view.Span));
                int from = Math.Max(0, measure.ColumnAt(viewLeft - hints) - 1);
                int to = Math.Min(view.Span.Length, measure.ColumnAt(viewLeft + viewWidth) + 1);
                if (!view.Covers(from, to))
                {
                    FormatWindow(text, view, from, to);
                }
            }
            else if (view.Text is null)
            {
                whole.Add(view);
            }
            view.Use(views.Frame);
        }
        FormatWhole(text, whole);
        whole.Clear();
        return found;
    }

    /// <summary>Tells the highlighter each run of neighbouring rows on screen, once for each text: rows carried through an
    /// edit ask it for no colours, yet it reads ahead what the screen shows.</summary>
    private void TellShowing(TextSnapshot text, List<RowSpan> shown)
    {
        if (highlighter is null || ReferenceEquals(toldShowing, text) || shown.Count == 0)
        {
            return;
        }
        toldShowing = text;
        for (int i = 0; i < shown.Count;)
        {
            int j = i;
            while (j + 1 < shown.Count && shown[j + 1].Start == shown[j].EndIncludingBreak)
            {
                j++;
            }
            highlighter.Showing(text, shown[i].Start, shown[j].EndIncludingBreak - shown[i].Start);
            i = j + 1;
        }
    }

    /// <summary>A row's view to measure with: the one drawn, or one made now, which the next frame draws.</summary>
    private LineView ViewOf(TextSnapshot text, RowSpan row)
    {
        views.Use(text, colouring);
        LineView view = views[row] ?? views.Add(NewView(text, row));
        if (view.Long is null && view.Text is null)
        {
            List<LineView> one = frameWhole;
            int from = one.Count;
            one.Add(view);
            FormatWhole(text, one, from);
            one.RemoveAt(from);
        }
        view.Use(views.Frame);
        return view;
    }

    private LineView NewView(TextSnapshot text, RowSpan span)
    {
        if (span.Length <= LongLineLength)
        {
            return new LineView(span, null);
        }
        return new LineView(span, new LongLine(this, text, span.Start, span.Length, Measures()));
    }

    /// <summary>The last of the run of neighbouring rows from the <paramref name="first"/>: each starting where the one before
    /// it ends, its line break included.</summary>
    private static int Neighbours(List<LineView> lines, int first)
    {
        int last = first;
        while (last + 1 < lines.Count && lines[last + 1].Span.Start == lines[last].Span.EndIncludingBreak)
        {
            last++;
        }
        return last;
    }

    /// <summary>Whole rows formatted with their colours, which are asked for once for each run of neighbouring rows: those
    /// of the list from <paramref name="from"/> on.</summary>
    private void FormatWhole(TextSnapshot text, List<LineView> lines, int from = 0)
    {
        for (int i = from; i < lines.Count;)
        {
            int j = Neighbours(lines, i);
            int start = lines[i].Span.Start;
            IReadOnlyList<SyntaxSpan> spans = Colours(text, start, lines[j].Span.EndIncludingBreak - start);
            int index = 0;
            for (int k = i; k <= j; k++)
            {
                RowSpan span = lines[k].Span;
                LineRun[] runs = Runs(spans, ref index, span.Start, span.End);
                string content = text.GetText(span.Start, span.Length);
                FormatKey key = new(content, runs, 0);
                lines[k].Text = views.Formatted(key) ?? views.Add(key, Format(content, runs, null));
                lines[k].Runs = runs;
                lines[k].Use(views.Frame);
            }
            i = j + 1;
        }
    }

    /// <summary>A long line's window: from the kept boundary before the columns on screen to the one after them, so a
    /// little scrolling keeps it, and between graphemes, so it is laid out as the whole line would be there, its tabs
    /// reaching the line's stops from where it starts among them.</summary>
    private void FormatWindow(TextSnapshot text, LineView view, int from, int to)
    {
        RowSpan span = view.Span;
        LongLine measure = view.Long!;
        int start = measure.KeptAtOrBefore(from);
        int end = measure.KeptAtOrAfter(to);
        IReadOnlyList<SyntaxSpan> spans = Colours(text, span.Start + start, end - start);
        int index = 0;
        LineRun[] runs = Runs(spans, ref index, span.Start + start, span.Start + end);
        string content = text.GetText(span.Start + start, end - start);
        Int128 at = measure.UnitsAt(start);
        Int128 phase = content.Contains('\t') ? at % Measures().TabEvery : 0;
        FormatKey key = new(content, runs, phase);
        view.Window(start, end, ToDouble(at), views.Formatted(key) ?? views.Add(key, Format(content, runs, null, phase, window: true)));
        view.Use(views.Frame);
    }

    private IReadOnlyList<SyntaxSpan> Colours(TextSnapshot text, int start, int length)
    {
        if (highlighter is null)
        {
            return [];
        }
        CharactersColoured += length;
        return highlighter.GetSpans(text, start, length);
    }

    /// <summary>The coloured stretches of the text from <paramref name="start"/> to <paramref name="end"/>, in its columns,
    /// read on from <paramref name="index"/> in spans sorted by where they start.</summary>
    private static LineRun[] Runs(IReadOnlyList<SyntaxSpan> spans, ref int index, int start, int end)
    {
        while (index < spans.Count && spans[index].End <= start)
        {
            index++;
        }
        // Counted first, so each line's colours are one array of their size.
        int count = 0;
        for (int i = index; i < spans.Count && spans[i].Start < end; i++)
        {
            if (Math.Min(spans[i].End, end) > Math.Max(spans[i].Start, start) && spans[i].Kind != TokenKind.Text)
            {
                count++;
            }
        }
        if (count == 0)
        {
            return [];
        }
        LineRun[] runs = new LineRun[count];
        int made = 0;
        for (int i = index; made < count; i++)
        {
            SyntaxSpan s = spans[i];
            int from = Math.Max(s.Start, start) - start;
            int to = Math.Min(s.End, end) - start;
            if (to > from && s.Kind != TokenKind.Text)
            {
                runs[made++] = new LineRun(from, to - from, s.Kind);
            }
        }
        return runs;
    }

    /// <summary>Whether the coloured stretches from <paramref name="start"/> to <paramref name="end"/>, read on from
    /// <paramref name="index"/>, are <paramref name="runs"/>, as <see cref="Runs"/> would make them, making nothing.</summary>
    private static bool SameRuns(IReadOnlyList<SyntaxSpan> spans, ref int index, int start, int end, LineRun[] runs)
    {
        while (index < spans.Count && spans[index].End <= start)
        {
            index++;
        }
        int made = 0;
        for (int i = index; i < spans.Count && spans[i].Start < end; i++)
        {
            SyntaxSpan s = spans[i];
            int from = Math.Max(s.Start, start) - start;
            int to = Math.Min(s.End, end) - start;
            if (to > from && s.Kind != TokenKind.Text)
            {
                if (made == runs.Length || runs[made] != new LineRun(from, to - from, s.Kind))
                {
                    return false;
                }
                made++;
            }
        }
        return made == runs.Length;
    }

    /// <summary>A row of text laid out in its colours, its tabs reaching their stops from <paramref name="origin"/> units at
    /// its first character (a long line's window's place among them, its graphemes cut as the line's measure cuts them).</summary>
    private TextLine Format(string content, LineRun[] runs, TextRunProperties? only, Int128 origin = default, bool window = false)
    {
        TextRunProperties plain = only ?? Run(TokenKind.Text);
        controlMarks ??= RunWith(palette.Syntax(TokenKind.Comment));
        TabRuns? tabs = content.Contains('\t') ? new TabRuns(content, Measures(), origin, window) : null;
        ITextSource source = runs.Length == 0 ? new SingleRun(content, plain, controlMarks, tabs) : new ColouredRuns(content, runs, plain, Run, controlMarks, tabs);
        CharactersFormatted += content.Length;
        TextLine line = TextFormatter.Current.FormatLine(source, 0, double.PositiveInfinity, new LineProperties(plain, TabStop))!;
        RunsFormatted += line.TextRuns.Count;
        return line;
    }

    /// <summary>How far apart the tab stops are.</summary>
    private double TabStop => metrics.CharWidth * Math.Max(1, Indent.TabWidth);

    private double Measure(string text)
    {
        using TextLine line = Format(text, [], null);
        return line.WidthIncludingTrailingWhitespace;
    }

    /// <summary>Lets go of every formatted line, as a new text or a new look (font, theme) needs.</summary>
    private void ForgetLines()
    {
        views.Clear();
        shapes.Clear();
        labels.Clear();
        rowGaps.Clear();
        numbers.Clear();
        sticky.Forget();
        advances = null;
    }

    /// <summary>A coloured stretch of one line, in its columns.</summary>
    private readonly record struct LineRun(int Start, int Length, TokenKind Kind);

    /// <summary>What a formatted line shows: its text and colours and where among the tab stops it starts, its hash worked
    /// out once, so finding or dropping it never hashes the text again.</summary>
    private readonly struct FormatKey : IEquatable<FormatKey>
    {
        private readonly int hash;

        public FormatKey(string text, LineRun[] runs, Int128 tabs)
        {
            Text = text;
            Runs = runs;
            Tabs = tabs;
            HashCode combined = new();
            combined.Add(text);
            combined.Add(tabs);
            foreach (LineRun run in runs)
            {
                combined.Add(run);
            }
            hash = combined.ToHashCode();
        }

        public string Text { get; }
        public LineRun[] Runs { get; }

        /// <summary>How far past a stop the text starts, in <see cref="Unit"/>s: none but for a long line's window with a tab.</summary>
        public Int128 Tabs { get; }

        public bool Equals(FormatKey other) =>
            hash == other.hash
            && Tabs == other.Tabs
            && (ReferenceEquals(Text, other.Text) || Text == other.Text)
            && (ReferenceEquals(Runs, other.Runs) || Runs.AsSpan().SequenceEqual(other.Runs));

        public override bool Equals(object? obj) => obj is FormatKey other && Equals(other);
        public override int GetHashCode() => hash;
    }

    /// <summary>A formatted line, the last frame that drew or measured with it, and the x of the last few columns asked of it
    /// (where squiggles, selections and hints stand), which the line's layout allocates to read again in every frame.</summary>
    private sealed class Formatted(TextLine line, FormatKey key)
    {
        private const int KeptDistances = 8;

        private (int Column, double X)[]? distances;
        private int kept;
        private int replaced;
        private Address[]? addresses;
        private Func<string, object?>? addressesBy;
        private bool? reordered;

        public TextLine Line { get; } = line;

        /// <summary>Whether the formatter laid any of the line's characters out of their order, as it lays right-to-left text
        /// and the digits and marks it carries: read from the line's runs the first time it is asked.</summary>
        public bool Reordered => reordered ??= AnyReordered(Line.TextRuns);

        /// <summary>The stretches the line draws the characters from one column to another in, left to right, each moved
        /// right by <paramref name="x"/>, into <paramref name="boxes"/>.</summary>
        public void Bounds(int from, int to, double x, List<(double From, double To)> boxes)
        {
            IReadOnlyList<TextBounds> bounds = Line.GetTextBounds(from, to - from);
            for (int i = 0; i < bounds.Count; i++)
            {
                Rect box = bounds[i].Rectangle;
                boxes.Add((x + box.Left, x + box.Right));
            }
        }

        /// <summary>Where a character from one column to the next ends as the line draws it, moved right by
        /// <paramref name="x"/>: its right edge, or its left where it runs right to left.</summary>
        public double EdgeAfter(int from, int to, double x)
        {
            IReadOnlyList<TextBounds> bounds = Line.GetTextBounds(from, to - from);
            if (bounds.Count == 0)
            {
                return x + DistanceOf(to);
            }
            TextBounds drawn = bounds[0];
            return x + (drawn.FlowDirection == FlowDirection.RightToLeft ? drawn.Rectangle.Left : drawn.Rectangle.Right);
        }

        private static bool AnyReordered(IReadOnlyList<TextRun> runs)
        {
            for (int i = 0; i < runs.Count; i++)
            {
                if (runs[i] is ShapedTextRun { BidiLevel: not 0 })
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The addresses in the line's comments and strings, in its columns, as <paramref name="by"/> takes them:
        /// found the first time they are asked for.</summary>
        public Address[] Addresses(Func<string, object?> by)
        {
            if (addresses is null || !ReferenceEquals(addressesBy, by))
            {
                addresses = FindAddresses(key.Text, key.Runs, by);
                addressesBy = by;
            }
            return addresses;
        }
        public long Frame { get; private set; }
        public bool Disposed { get; private set; }

        public void Touch(long frame) => Frame = frame;

        /// <summary>A column's x on the line, read from its layout the first time it is asked for.</summary>
        public double DistanceOf(int column)
        {
            (int Column, double X)[]? known = distances;
            for (int i = 0; i < kept; i++)
            {
                if (known![i].Column == column)
                {
                    return known[i].X;
                }
            }
            double x = Line.GetDistanceFromCharacterHit(new CharacterHit(column));
            known ??= distances = new (int, double)[KeptDistances];
            if (kept < KeptDistances)
            {
                known[kept++] = (column, x);
            }
            else
            {
                known[replaced] = (column, x);
                replaced = (replaced + 1) % KeptDistances;
            }
            return x;
        }

        public void Dispose()
        {
            Disposed = true;
            Line.Dispose();
        }
    }

    /// <summary>A row as the editor draws and measures it: formatted whole, or for a long line the window of columns
    /// <see cref="From"/> to <see cref="To"/> placed at <see cref="X"/> by its measure, which gives every column outside it.</summary>
    private sealed class LineView(RowSpan span, LongLine? measure)
    {
        public RowSpan Span { get; private set; } = span;
        public LongLine? Long { get; } = measure;
        public Formatted? Text { get; set; }

        /// <summary>The colours a whole line was formatted with.</summary>
        public LineRun[]? Runs { get; set; }

        public int From { get; private set; }
        public int To { get; private set; }
        public double X { get; private set; }

        public double Width => Long?.Width ?? Text!.Line.WidthIncludingTrailingWhitespace;

        /// <summary>The width to the end of the line's last character that is not a space.</summary>
        public double CodeWidth => Long?.CodeWidth ?? Text!.Line.Width;

        public double Height => Text!.Line.Height;

        public double Baseline => Text!.Line.Baseline;

        public bool Covers(int from, int to) => Text is not null && From <= from && To >= to;

        /// <summary>The last frame that drew or measured with this row.</summary>
        public long Used { get; private set; }

        public void Use(long frame)
        {
            Used = frame;
            Text?.Touch(frame);
        }

        public void Window(int from, int to, double x, Formatted text)
        {
            From = from;
            To = to;
            X = x;
            Text = text;
        }

        public double DistanceOf(int column)
        {
            if (Long is null)
            {
                return Text!.DistanceOf(column);
            }
            return Text is not null && column >= From && column <= To
                ? X + Text.DistanceOf(column - From)
                : Long.XOf(column);
        }

        /// <summary>The caret's column nearest an x, and whether the x is on the trailing side of the character before it
        /// (<paramref name="back"/>), where the caret stands against that character.</summary>
        public int ColumnAt(double x, out bool back)
        {
            if (Long is null || (Text is not null && x >= X && x <= X + Text.Line.WidthIncludingTrailingWhitespace))
            {
                CharacterHit hit = Text!.Line.GetCharacterHitFromDistance(x - X);
                back = hit.TrailingLength > 0;
                return From + hit.FirstCharacterIndex + hit.TrailingLength;
            }
            back = false;
            return Long.ColumnAt(x);
        }

        /// <summary>Where the character from one column to the next ends as the row draws it, on its side of a change of
        /// direction; a long line's outside its window by its measure.</summary>
        public double EdgeAfter(int from, int to) =>
            Long is null ? Text!.EdgeAfter(from, to, 0)
            : Text is not null && from >= From && to <= To ? Text.EdgeAfter(from - From, to - From, X)
            : Long.XOf(to);

        /// <summary>Whether the row's formatted text is laid out of its order: right-to-left text in it.</summary>
        public bool Reordered => Text is { Reordered: true };

        /// <summary>The stretches the characters from one column to another are drawn in, left to right, into
        /// <paramref name="boxes"/>: as the formatted row lays them out, a long line's outside its window by its measure.</summary>
        public void Bounds(int from, int to, List<(double From, double To)> boxes)
        {
            if (Long is null)
            {
                Text!.Bounds(from, to, 0, boxes);
                return;
            }
            int start = Math.Clamp(from, From, To);
            int end = Math.Clamp(to, start, To);
            if (from < start)
            {
                boxes.Add((Long.XOf(from), Long.XOf(Math.Min(start, to))));
            }
            if (end > start)
            {
                Text!.Bounds(start - From, end - From, X, boxes);
            }
            if (to > end && to > from)
            {
                boxes.Add((Long.XOf(Math.Max(end, from)), Long.XOf(to)));
            }
        }

        public void Draw(DrawingContext context, double left, double top) => Text!.Line.Draw(context, new Point(left + X, top));

        /// <summary>The same row of the text an edit made, which it did not reach: <paramref name="shift"/> characters and
        /// <paramref name="lines"/> lines on from where it was.</summary>
        public void Follow(TextSnapshot text, int shift, int lines)
        {
            Span = Span with { Start = Span.Start + shift, Line = Span.Line + lines };
            Long?.Follow(text, Span.Start);
        }

        /// <summary>The same line after edits inside it, now <paramref name="span"/>: its measure carried through them, its
        /// window let go.</summary>
        public void Carried(RowSpan span)
        {
            Span = span;
            Text = null;
            Runs = null;
            From = 0;
            To = 0;
            X = 0;
        }
    }

    /// <summary>The rows drawn or measured since the text or its colours last changed, by where they start, and every
    /// formatted row alive, by what it shows. A frame disposes the formatted rows it did not use, so they never outgrow the
    /// screen.</summary>
    private sealed class LineViews
    {
        private Dictionary<int, LineView> byLine = [];
        private Dictionary<int, LineView> spare = [];
        private readonly Dictionary<FormatKey, Formatted> formatted = [];
        private readonly List<LineView> scratch = [];
        private readonly List<FormatKey> stale = [];
        private TextSnapshot? text;
        private int colouring;

        /// <summary>The frame being drawn: what is used before it ends lives through it.</summary>
        public long Frame { get; private set; } = 1;

        /// <summary>A row's view, while it is still that row: soft wrap at another width makes other rows start there.</summary>
        public LineView? this[RowSpan row] => byLine.TryGetValue(row.Start, out LineView? view) && view.Span == row ? view : null;

        /// <summary>Starts using a text and colouring; the views of another are dropped (a long line's measure kept while
        /// its text is), their formatted lines kept for lines that show the same until the frame ends.</summary>
        public void Use(TextSnapshot snapshot, int colours)
        {
            if (!ReferenceEquals(text, snapshot))
            {
                byLine.Clear();
            }
            else if (colouring != colours)
            {
                DropShort(all: true);
            }
            text = snapshot;
            colouring = colours;
        }

        /// <summary>The views carried through an edit: those of the lines it did not reach kept, moved with the text after it,
        /// as the highlighter carries their colours, so the next frame makes again only the rows it changed. Lines ending
        /// where it starts, or starting where it ends, count as reached, as the highlighter counts them; a long line it
        /// reached inside keeps its measure, carried through it, where that measures with <paramref name="measures"/>.</summary>
        public void Follow(DocumentChangedEventArgs change, Advances? measures)
        {
            if (!ReferenceEquals(text, change.Before))
            {
                return;
            }
            IReadOnlyList<TextEdit> edits = change.Edits;
            if (edits.Count == 0 || byLine.Count == 0)
            {
                byLine.Clear();
                text = change.After;
                return;
            }
            TextSnapshot before = change.Before;
            (int first, int last, int shift, int lines) = Reach(change);
            spare.Clear();
            foreach ((int start, LineView view) in byLine)
            {
                LineSpan line = before.GetLine(view.Span.Line);
                if (line.EndIncludingBreak < first)
                {
                    view.Follow(change.After, 0, 0);
                    spare[start] = view;
                }
                else if (line.Start > last)
                {
                    view.Follow(change.After, shift, lines);
                    spare[start + shift] = view;
                }
                else if (view.Long is { } measure && measures is not null && measure.MeasuresWith(measures)
                    && view.Span.Start == line.Start && view.Span.Length == line.Length && Carry(change, line, measure) is { } now)
                {
                    view.Carried(RowSpan.Whole(now));
                    spare[now.Start] = view;
                }
            }
            (byLine, spare) = (spare, byLine);
            spare.Clear();
            text = change.After;
        }

        /// <summary>A long line's measure carried through the edits inside it, which leave it one line, still long: the line it
        /// is now, or null where an edit reaches past it.</summary>
        private static LineSpan? Carry(DocumentChangedEventArgs change, LineSpan line, LongLine measure)
        {
            IReadOnlyList<TextEdit> edits = change.Edits;
            int moved = 0;
            int grown = 0;
            int first = -1;
            int last = -1;
            for (int k = 0; k < edits.Count; k++)
            {
                TextEdit edit = edits[k];
                if (edit.Start >= line.Start && edit.End <= line.End)
                {
                    first = first < 0 ? k : first;
                    last = k;
                    grown += edit.Text.Length - edit.Length;
                }
                else if (edit.End <= line.Start)
                {
                    moved += edit.Text.Length - edit.Length;
                }
                else if (edit.Start >= line.EndIncludingBreak)
                {
                    break;
                }
                else
                {
                    return null;
                }
            }
            TextSnapshot after = change.After;
            int at = line.Start + moved;
            int length = line.Length + grown;
            if (length <= LongLineLength || at > after.Length)
            {
                return null;
            }
            // What came before may have joined it to the line above, and what it took in may have broken it.
            LineSpan now = after.GetLine(after.GetLineFromOffset(at));
            if (now.Start != at || now.Length != length)
            {
                return null;
            }
            if (first < 0)
            {
                measure.Follow(after, at);
            }
            else
            {
                measure.Carry(after, at, length, edits, first, last, line.Start);
            }
            return now;
        }

        /// <summary>Drops the views of rows (all, or those this frame did not use or whose formatted line was disposed), a
        /// long one keeping its measure, which read the whole line, and letting go of its window.</summary>
        private void DropShort(bool all)
        {
            scratch.Clear();
            foreach (LineView view in byLine.Values)
            {
                if (all || view.Used != Frame || view.Text is { Disposed: true })
                {
                    scratch.Add(view);
                }
            }
            foreach (LineView view in scratch)
            {
                if (view.Long is null)
                {
                    byLine.Remove(view.Span.Start);
                }
                else
                {
                    view.Text = null;
                }
            }
            scratch.Clear();
        }

        public LineView Add(LineView view)
        {
            byLine[view.Span.Start] = view;
            return view;
        }

        /// <summary>Drops the views of a text's rows that a range of it reaches, so the next frame makes them again with the
        /// colours they have now (a long one keeping its measure, letting go of its window); whether it dropped any.</summary>
        public bool Drop(TextSnapshot snapshot, TextRange range)
        {
            if (!ReferenceEquals(text, snapshot))
            {
                return false;
            }
            scratch.Clear();
            foreach (LineView view in byLine.Values)
            {
                if (view.Span.Start <= range.End && view.Span.EndIncludingBreak >= range.Start)
                {
                    scratch.Add(view);
                }
            }
            foreach (LineView view in scratch)
            {
                if (view.Long is null)
                {
                    byLine.Remove(view.Span.Start);
                }
                else
                {
                    view.Text = null;
                }
            }
            bool dropped = scratch.Count > 0;
            scratch.Clear();
            return dropped;
        }

        /// <summary>Whether the lines in view of a text would take the colours they have from their highlighter now; if so
        /// they are kept as they are. A long line's window is never kept so.</summary>
        public bool Keep(TextSnapshot snapshot, Func<TextSnapshot, int, int, IReadOnlyList<SyntaxSpan>> colours)
        {
            if (!ReferenceEquals(text, snapshot))
            {
                // Made again for the text in view at the next frame anyway, with the colours as they are by then.
                return true;
            }
            List<LineView> shown = scratch;
            shown.Clear();
            foreach (LineView view in byLine.Values)
            {
                if (view.Long is not null && view.Text is not null)
                {
                    shown.Clear();
                    return false;
                }
                if (view.Runs is not null && view.Text is not null)
                {
                    shown.Add(view);
                }
            }
            shown.Sort(ByStart);
            try
            {
                for (int i = 0; i < shown.Count;)
                {
                    int j = Neighbours(shown, i);
                    int start = shown[i].Span.Start;
                    IReadOnlyList<SyntaxSpan> spans = colours(snapshot, start, shown[j].Span.EndIncludingBreak - start);
                    int index = 0;
                    for (int k = i; k <= j; k++)
                    {
                        if (!SameRuns(spans, ref index, shown[k].Span.Start, shown[k].Span.End, shown[k].Runs!))
                        {
                            return false;
                        }
                    }
                    i = j + 1;
                }
                return true;
            }
            finally
            {
                shown.Clear();
            }
        }

        private static readonly Comparison<LineView> ByStart = (a, b) => a.Span.Start.CompareTo(b.Span.Start);

        /// <summary>The line formatted to show this, kept on for this frame, if there is one.</summary>
        public Formatted? Formatted(FormatKey key)
        {
            if (!formatted.TryGetValue(key, out Formatted? line))
            {
                return null;
            }
            line.Touch(Frame);
            return line;
        }

        public Formatted Add(FormatKey key, TextLine text)
        {
            Formatted line = new(text, key);
            formatted[key] = line;
            line.Touch(Frame);
            return line;
        }

        public void EndFrame()
        {
            stale.Clear();
            foreach ((FormatKey key, Formatted line) in formatted)
            {
                if (line.Frame != Frame)
                {
                    line.Dispose();
                    stale.Add(key);
                }
            }
            foreach (FormatKey key in stale)
            {
                formatted.Remove(key);
            }
            stale.Clear();
            // A row not drawn or measured in this frame is made again when next shown, as it may be hidden or scrolled away.
            DropShort(all: false);
            Frame++;
        }

        public void Clear()
        {
            foreach (Formatted line in formatted.Values)
            {
                line.Dispose();
            }
            formatted.Clear();
            byLine.Clear();
            text = null;
        }
    }

    /// <summary>The parts of a pixel widths are summed in: every bit of a width from a pixel up, so a sum is exact and the
    /// same however it is grouped.</summary>
    private const double Unit = 4503599627370496.0;

    /// <summary>A width in <see cref="Unit"/>s.</summary>
    private static Int128 Fixed(double pixels) => pixels < 2048 ? (long)(pixels * Unit) : (Int128)(pixels * Unit);

    /// <summary>A width in <see cref="Unit"/>s in pixels.</summary>
    private static double ToDouble(Int128 units) => (double)units / Unit;

    /// <summary>The length of the grapheme at a place: one for printable ASCII that no mark follows.</summary>
    private static int Grapheme(ReadOnlySpan<char> chars, int at) =>
        chars[at] is >= ' ' and <= '~' && (at + 1 == chars.Length || chars[at + 1] < '\u0080') ? 1
        : Math.Max(1, StringInfo.GetNextTextElementLength(chars[at..]));

    /// <summary>Where a long line's columns fall, without formatting it: each grapheme's width as the formatter lays it alone
    /// (a tab's to the next stop), summed exactly, and a grapheme boundary kept with its x about every <see cref="Step"/>
    /// columns, so a column's x or an x's column reads a step or so at most. An edit inside the line reads it again only
    /// from the boundary kept before the edit to the first one after it that the graphemes fall on again, and moves those
    /// after by what it changed, up to the first tab, which takes in what is not whole stops, so the measure is the one a
    /// fresh read makes, whatever edits made the line. Printable ASCII in a monospaced font keeps none: a column's x is a
    /// product. Only shaping across graphemes (Arabic's joined letters) lays a line out otherwise.</summary>
    private sealed class LongLine
    {
        public const int Step = 256;

        /// <summary>The longest a grapheme is read: one longer is cut there, wherever it starts.</summary>
        private const int Overrun = 64;

        private readonly CodeEditor editor;
        private readonly Advances advances;

        /// <summary>Printable ASCII's one width, or -1 where they differ.</summary>
        private readonly Int128 uniform;

        private TextSnapshot text;
        private int start;

        /// <summary>The kept boundaries, rising from the line's start, their x, and whether a tab stands between each and the
        /// next (the last, the line's end); null while the line is printable ASCII in one width.</summary>
        private int[]? kept;
        private Int128[] keptX = [];
        private bool[] keptTabs = [];
        private int count;

        /// <summary>What an edit writes the kept boundaries into, swapped with them after it.</summary>
        private int[] nextKept = [];
        private Int128[] nextX = [];
        private bool[] nextTabs = [];
        private int written;

        private Int128 width;
        private int codeEnd;

        public LongLine(CodeEditor editor, TextSnapshot text, int start, int length, Advances advances)
        {
            this.editor = editor;
            this.text = text;
            this.start = start;
            Length = length;
            this.advances = advances;
            uniform = advances.UniformUnits;
            bool plain = uniform >= 0;
            if (plain)
            {
                editor.CharactersMeasured += length;
                text.VisitChunks(start, length, chunk => plain = plain && !chunk.Span.ContainsAnyExceptInRange(' ', '~'));
            }
            if (plain)
            {
                width = length * uniform;
            }
            else
            {
                kept = new int[(length / Step) + 1];
                keptX = new Int128[kept.Length];
                keptTabs = new bool[kept.Length];
                count = kept.Length;
                width = Scan(kept, keptX, keptTabs);
            }
            codeEnd = CodeEnd();
            Settle();
        }

        public int Length { get; private set; }
        public double Width { get; private set; }
        public double CodeWidth { get; private set; }

        /// <summary>Whether it measures with these widths.</summary>
        public bool MeasuresWith(Advances measures) => ReferenceEquals(advances, measures);

        /// <summary>The same characters in a text an edit made, which it did not reach, starting at <paramref name="at"/>.</summary>
        public void Follow(TextSnapshot moved, int at)
        {
            text = moved;
            start = at;
        }

        /// <summary>The line after edits inside it that leave it one line, <paramref name="length"/> long from
        /// <paramref name="at"/> in <paramref name="moved"/>: <paramref name="edits"/> <paramref name="first"/> to
        /// <paramref name="last"/>, their offsets from <paramref name="was"/>, where the line started before them.</summary>
        public void Carry(TextSnapshot moved, int at, int length, IReadOnlyList<TextEdit> edits, int first, int last, int was)
        {
            int before = Length;
            int lastEnd = edits[last].End - was;
            text = moved;
            start = at;
            Length = length;
            if (kept is null && !Plain(edits, first, last))
            {
                KeepSteps(before);
            }
            if (kept is null)
            {
                width = length * uniform;
            }
            else
            {
                Remeasure(edits, first, last, was);
            }
            codeEnd = codeEnd > lastEnd ? codeEnd + length - before : CodeEnd();
            Settle();
        }

        /// <summary>The first grapheme boundary from a step at or before a column: where a window of the line starts, as a
        /// fresh measure puts it.</summary>
        public int KeptAtOrBefore(int column)
        {
            if (kept is null)
            {
                return column / Step * Step;
            }
            int step = Math.Min(column, Length) / Step;
            int at = BoundaryFrom(step * Step);
            return at <= column ? at : BoundaryFrom((step - 1) * Step);
        }

        /// <summary>The first grapheme boundary from a step at or after a column, or the line's end.</summary>
        public int KeptAtOrAfter(int column)
        {
            int step = (column + Step - 1) / Step;
            if (kept is null)
            {
                return Math.Min(Length, step * Step);
            }
            return step <= Length / Step ? BoundaryFrom(step * Step) : Length;
        }

        public double XOf(int column) => ToDouble(UnitsAt(column));

        /// <summary>A column's x in <see cref="Unit"/>s.</summary>
        public Int128 UnitsAt(int column)
        {
            column = Math.Clamp(column, 0, Length);
            if (kept is null)
            {
                return column * uniform;
            }
            int k = Before(column);
            return Walk(kept[k], keptX[k], column, -1).X;
        }

        /// <summary>The caret's column nearest an x: after the grapheme under it when past its middle.</summary>
        public int ColumnAt(double x)
        {
            if (x <= 0)
            {
                return 0;
            }
            if (x >= Width)
            {
                return Length;
            }
            Int128 find = Fixed(x);
            if (kept is null)
            {
                int column = (int)(find / uniform);
                return Math.Min(Length, (find - (column * uniform)) * 2 >= uniform ? column + 1 : column);
            }
            int k = Math.Max(0, Sorted.FirstAfter(keptX.AsSpan(0, count), find) - 1);
            return Walk(kept[k], keptX[k], k + 1 < count ? kept[k + 1] : Length, find).Column;
        }

        private void Settle()
        {
            Width = ToDouble(width);
            CodeWidth = XOf(codeEnd);
        }

        /// <summary>Whether what the edits put in keeps a line of printable ASCII so.</summary>
        private static bool Plain(IReadOnlyList<TextEdit> edits, int first, int last)
        {
            for (int e = first; e <= last; e++)
            {
                if (edits[e].Text.AsSpan().ContainsAnyExceptInRange(' ', '~'))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>Boundaries kept for a line of printable ASCII in one width, as it was <paramref name="before"/> characters
        /// long: each step's column, as every column is one.</summary>
        private void KeepSteps(int before)
        {
            count = (before / Step) + 1;
            kept = new int[count];
            keptX = new Int128[count];
            keptTabs = new bool[count];
            for (int k = 0; k < count; k++)
            {
                kept[k] = k * Step;
                keptX[k] = kept[k] * uniform;
            }
        }

        /// <summary>The kept boundaries carried through edits: those before each edit kept, the line read again from the last of
        /// them to the first old one after the edit that the graphemes fall on again, and the rest moved by what the edits
        /// changed, but for a stretch between two of them with a tab, read again where what they changed is no whole number
        /// of stops, its tab taking in the rest. What is read again keeps a boundary every step, and one left a step or less
        /// from the next is dropped.</summary>
        private void Remeasure(IReadOnlyList<TextEdit> edits, int first, int last, int was)
        {
            int[] cols = kept!;
            Int128[] xs = keptX;
            bool[] tabs = keptTabs;
            int n = count;
            if (nextKept.Length < n + 2)
            {
                nextKept = new int[n + (n / 2) + 2];
                nextX = new Int128[nextKept.Length];
                nextTabs = new bool[nextKept.Length];
            }
            written = 0;
            Put(0, 0, false);
            int i = 1;
            int moved = 0;
            Int128 movedX = 0;
            // The old boundary the last reading met, whose x it gave: the stretch before it is read.
            int met = 0;
            bool ended = false;
            Span<char> chars = stackalloc char[(2 * Step) + Overrun];
            int e = first;
            while (e <= last)
            {
                int editAt = edits[e].Start - was;
                // A boundary rests on the characters before it and the one or two after it.
                while (i < n && cols[i] + 2 <= editAt)
                {
                    Copy(i++);
                }
                int column = nextKept[written - 1];
                Int128 x = nextX[written - 1];
                nextTabs[written - 1] = false;
                int lastKept = column;
                int reach = edits[e].End - was;
                int after = moved + edits[e].Text.Length - edits[e].Length;
                e++;
                int readAt = column;
                int read = 0;
                while (true)
                {
                    while (e <= last && column > edits[e].Start - was + after)
                    {
                        reach = edits[e].End - was;
                        after += edits[e].Text.Length - edits[e].Length;
                        e++;
                    }
                    while (i < n && (cols[i] < reach || cols[i] + after < column))
                    {
                        i++;
                    }
                    if (column == Length)
                    {
                        width = x;
                        ended = true;
                        i = n;
                        e = last + 1;
                        break;
                    }
                    if (i < n && cols[i] + after == column && (e > last || cols[i] <= edits[e].Start - was))
                    {
                        while (written > 1 && column - nextKept[written - 2] <= Step)
                        {
                            nextTabs[written - 2] |= nextTabs[written - 1];
                            written--;
                        }
                        moved = after;
                        movedX = x - xs[i];
                        met = i;
                        break;
                    }
                    if (column - lastKept >= Step)
                    {
                        Put(column, x, false);
                        lastKept = column;
                    }
                    if (column + Overrun > readAt + read && readAt + read < Length)
                    {
                        readAt = column;
                        read = Math.Min(chars.Length, Length - column);
                        text.CopyTo(start + column, chars[..read]);
                        editor.CharactersMeasured += read;
                    }
                    int size = Piece(chars[..read], column - readAt);
                    ReadOnlySpan<char> grapheme = chars.Slice(column - readAt, size);
                    nextTabs[written - 1] |= grapheme is ['\t'];
                    x += Advance(grapheme, x);
                    column += size;
                }
            }
            while (i < n)
            {
                Copy(i++);
            }
            if (!ended)
            {
                width = Stops(movedX) || !nextTabs[written - 1] ? width + movedX : Walk(nextKept[written - 1], nextX[written - 1], Length, -1).X;
            }
            (kept, nextKept) = (nextKept, cols);
            (keptX, nextX) = (nextX, xs);
            (keptTabs, nextTabs) = (nextTabs, tabs);
            count = written;

            // The old boundary k moved, the stretch before it read again where its tab takes in a shift of no whole stops.
            void Copy(int k)
            {
                if (k > met && tabs[k - 1] && !Stops(movedX))
                {
                    movedX = Walk(nextKept[written - 1], nextX[written - 1], cols[k] + moved, -1).X - xs[k];
                }
                Put(cols[k] + moved, xs[k] + movedX, tabs[k]);
            }
        }

        /// <summary>Whether a shift is whole stops, which leaves every tab after it as wide.</summary>
        private bool Stops(Int128 shift) => shift % advances.TabEvery == 0;

        private void Put(int column, Int128 x, bool tabbed)
        {
            if (written == nextKept.Length)
            {
                Array.Resize(ref nextKept, nextKept.Length * 2);
                Array.Resize(ref nextX, nextKept.Length);
                Array.Resize(ref nextTabs, nextKept.Length);
            }
            nextKept[written] = column;
            nextX[written] = x;
            nextTabs[written] = tabbed;
            written++;
        }

        /// <summary>The last kept boundary at or before a column.</summary>
        private int Before(int column) => Math.Max(0, Sorted.FirstAfter(kept!.AsSpan(0, count), column) - 1);

        /// <summary>The first grapheme boundary at or after a column.</summary>
        private int BoundaryFrom(int column)
        {
            int from = kept![Before(column)];
            if (from == column)
            {
                return column;
            }
            Span<char> chars = Read(from, column, stackalloc char[(2 * Step) + (2 * Overrun)]);
            int i = 0;
            while (from + i < column)
            {
                i += Piece(chars, i);
            }
            return from + i;
        }

        /// <summary>The line's characters from a column to another and the overrun after it, in the buffer given where they fit
        /// it, counted as measured.</summary>
        private Span<char> Read(int from, int to, Span<char> buffer)
        {
            int read = Math.Min(Length, to + Overrun) - from;
            Span<char> chars = read <= buffer.Length ? buffer[..read] : new char[read];
            text.CopyTo(start + from, chars);
            editor.CharactersMeasured += read;
            return chars;
        }

        /// <summary>Reads on a grapheme at a time from a kept boundary and its x toward <paramref name="to"/>: the x of the
        /// grapheme that holds it (its own, at a boundary), or, should the x <paramref name="find"/> (unless negative) come
        /// first, the boundary nearest that.</summary>
        private (Int128 X, int Column) Walk(int from, Int128 x, int to, Int128 find)
        {
            Span<char> chars = Read(from, to, stackalloc char[(2 * Step) + (2 * Overrun)]);
            int i = 0;
            while (from + i < to)
            {
                int length = Piece(chars, i);
                Int128 advance = Advance(chars.Slice(i, length), x);
                if (find >= 0 && find < x + advance)
                {
                    return (x, (find - x) * 2 >= advance ? from + i + length : from + i);
                }
                if (from + i + length > to)
                {
                    break;
                }
                x += advance;
                i += length;
            }
            return (x, from + i);
        }

        /// <summary>The whole line read a block at a time, keeping the boundaries and where tabs stand between them; its width.</summary>
        private Int128 Scan(int[] marks, Int128[] xs, bool[] tabbed)
        {
            const int Block = 4096;
            char[] rented = ArrayPool<char>.Shared.Rent(Block + Overrun);
            try
            {
                Span<char> buffer = rented.AsSpan(0, Block + Overrun);
                int column = 0;
                Int128 x = 0;
                int next = 0;
                while (column < Length)
                {
                    int read = Math.Min(buffer.Length, Length - column);
                    text.CopyTo(start + column, buffer[..read]);
                    editor.CharactersMeasured += read;
                    ReadOnlySpan<char> chars = buffer[..read];
                    int limit = Math.Min(Block, read);
                    int i = 0;
                    while (i < limit)
                    {
                        for (; next < marks.Length && next * Step <= column + i; next++)
                        {
                            marks[next] = column + i;
                            xs[next] = x;
                        }
                        if (uniform >= 0)
                        {
                            int run = chars[i..].IndexOfAnyExceptInRange(' ', '~');
                            run = run < 0 ? read - i : run;
                            if (i + run < read || column + read < Length)
                            {
                                // The last may begin a grapheme with what follows it.
                                run--;
                            }
                            run = Math.Min(run, limit - i);
                            if (run > 0)
                            {
                                for (; next < marks.Length && next * Step < column + i + run; next++)
                                {
                                    marks[next] = next * Step;
                                    xs[next] = x + (((next * Step) - column - i) * uniform);
                                }
                                x += run * uniform;
                                i += run;
                                continue;
                            }
                        }
                        int length = Piece(chars, i);
                        ReadOnlySpan<char> grapheme = chars.Slice(i, length);
                        tabbed[next - 1] |= grapheme is ['\t'];
                        x += Advance(grapheme, x);
                        i += length;
                    }
                    column += i;
                }
                for (; next < marks.Length; next++)
                {
                    marks[next] = Length;
                    xs[next] = x;
                }
                return x;
            }
            finally
            {
                ArrayPool<char>.Shared.Return(rented);
            }
        }

        /// <summary>The grapheme at a place, cut at <see cref="Overrun"/> characters: <paramref name="chars"/> reach that far
        /// past it or to the line's end.</summary>
        public static int Piece(ReadOnlySpan<char> chars, int at) => Grapheme(chars[..Math.Min(chars.Length, at + Overrun)], at);

        /// <summary>A grapheme's width where it starts <paramref name="x"/> units along the line.</summary>
        private Int128 Advance(ReadOnlySpan<char> grapheme, Int128 x) =>
            grapheme is ['\t'] ? advances.TabFrom(x)
            : uniform >= 0 && grapheme is [>= ' ' and <= '~'] ? uniform
            : Fixed(advances.Of(grapheme));

        /// <summary>Where the line's code ends, before the spaces after it, read back from its end a block at a time.</summary>
        private int CodeEnd()
        {
            Span<char> block = stackalloc char[Step];
            int end = Length;
            while (end > 0)
            {
                int read = Math.Min(Step, end);
                text.CopyTo(start + end - read, block[..read]);
                editor.CharactersMeasured += read;
                for (int i = read - 1; i >= 0; i--, end--)
                {
                    if (!char.IsWhiteSpace(block[i]))
                    {
                        return end;
                    }
                }
            }
            return 0;
        }
    }

    /// <summary>How wide each grapheme is in the editor's font as the formatter lays it alone, measured the first time it is
    /// met and kept; printable ASCII's one width when they share it (a monospaced font); and how wide a tab is from where it
    /// starts (<see cref="TabFrom"/>). A copy for the thread pool measures nothing: what it has no width for it gathers
    /// (<see cref="Lacking"/>) for the window's thread to measure.</summary>
    private sealed class Advances
    {
        /// <summary>The most graphemes a copy gathers that it has no width for.</summary>
        private const int LackedAtMost = 1024;

        private readonly double[] ascii = new double[128];
        private readonly Dictionary<string, double> measured;
        private readonly Dictionary<string, double>.AlternateLookup<ReadOnlySpan<char>> lookup;
        private readonly Func<string, double>? measure;

        /// <summary>The least a tab is wide: half a character, so one just short of a stop still parts what it stands between.</summary>
        private readonly Int128 tabLeast;

        public Advances(Func<string, double> measure, double tab, double charWidth)
        {
            this.measure = measure;
            measured = new(StringComparer.Ordinal);
            lookup = measured.GetAlternateLookup<ReadOnlySpan<char>>();
            Array.Fill(ascii, double.NaN);
            Tab = tab;
            TabEvery = Int128.Max(1, Fixed(tab));
            tabLeast = Fixed(charWidth / 2);
            double first = Of(" ");
            bool same = true;
            for (char c = '!'; c <= '~'; c++)
            {
                same &= Math.Abs(Of([c]) - first) < 1e-9;
            }
            Uniform = same ? first : double.NaN;
            UniformUnits = same ? Fixed(first) : -1;
        }

        private Advances(Advances from)
        {
            from.ascii.CopyTo(ascii, 0);
            measured = new(from.measured, StringComparer.Ordinal);
            lookup = measured.GetAlternateLookup<ReadOnlySpan<char>>();
            Tab = from.Tab;
            TabEvery = from.TabEvery;
            tabLeast = from.tabLeast;
            Uniform = from.Uniform;
            UniformUnits = from.UniformUnits;
            Widest = from.Widest;
            Lacking = [];
        }

        public double Uniform { get; }

        /// <summary>Printable ASCII's one width in <see cref="Unit"/>s, or -1 where they differ.</summary>
        public Int128 UniformUnits { get; }

        /// <summary>How far apart the tab stops are, in pixels.</summary>
        public double Tab { get; }

        /// <summary>How far apart the tab stops are, in <see cref="Unit"/>s.</summary>
        public Int128 TabEvery { get; }

        /// <summary>The widest a tab is, in <see cref="Unit"/>s.</summary>
        public Int128 TabWidest => TabEvery + tabLeast;

        /// <summary>How wide a tab starting <paramref name="x"/> units into its row is: to the next stop, or the one after
        /// where that is nearer than half a character. A shift of whole stops before it leaves it as wide.</summary>
        public Int128 TabFrom(Int128 x)
        {
            Int128 width = TabEvery - (x % TabEvery);
            return width < tabLeast ? width + TabEvery : width;
        }

        /// <summary>A grapheme's width in <see cref="Unit"/>s (a tab's is <see cref="TabFrom"/>'s).</summary>
        public Int128 UnitsOf(ReadOnlySpan<char> grapheme) =>
            UniformUnits >= 0 && grapheme is [>= ' ' and <= '~'] ? UniformUnits : Fixed(Of(grapheme));

        /// <summary>The widest a character of the graphemes measured is: a grapheme's width over its length.</summary>
        public double Widest { get; private set; }

        /// <summary>The graphemes a copy met that it has no width for; null for the editor's own, which measures them.</summary>
        public HashSet<string>? Lacking { get; }

        /// <summary>Whether a copy has met a grapheme it has no width for.</summary>
        public bool Lacked { get; private set; }

        /// <summary>Whether a copy has gathered as many graphemes it lacks as it takes.</summary>
        public bool Full => Lacking is { Count: >= LackedAtMost };

        /// <summary>The widths measured so far, for wrapping on the thread pool.</summary>
        public Advances Copy() => new(this);

        public double Of(ReadOnlySpan<char> grapheme)
        {
            if (grapheme is [< '\u0080' and var c])
            {
                return !double.IsNaN(ascii[c]) ? ascii[c] : measure is null ? Lack(grapheme) : ascii[c] = Widen(measure(c.ToString()), 1);
            }
            if (!lookup.TryGetValue(grapheme, out double width))
            {
                if (measure is null)
                {
                    return Lack(grapheme);
                }
                string key = grapheme.ToString();
                width = measured[key] = Widen(measure(key), key.Length);
            }
            return width;
        }

        private double Widen(double width, int length)
        {
            Widest = Math.Max(Widest, width / length);
            return width;
        }

        /// <summary>A copy's stand-in for a grapheme it has no width for, which it gathers.</summary>
        private double Lack(ReadOnlySpan<char> grapheme)
        {
            Lacked = true;
            if (!Full)
            {
                Lacking!.Add(grapheme.ToString());
            }
            return Tab;
        }
    }

    /// <summary>A line's text in one look, each control character its mark (<see cref="ControlRun"/>) in <paramref
    /// name="marks"/>' look, and its tabs reaching their stops where <paramref name="tabs"/> are given.</summary>
    private sealed class SingleRun(string text, TextRunProperties props, TextRunProperties? marks = null, TabRuns? tabs = null) : ITextSource
    {
        public TextRun GetTextRun(int textSourceIndex)
        {
            if (textSourceIndex >= text.Length)
            {
                return new TextEndOfParagraph();
            }
            if (ControlRun.At(text, textSourceIndex, marks ?? props) is { } control)
            {
                return control;
            }
            if (tabs?.At(textSourceIndex, text.Length, props) is { } tab)
            {
                return tab;
            }
            int end = ControlRun.Before(text, textSourceIndex, text.Length);
            end = tabs?.Before(textSourceIndex, end) ?? end;
            return new TextCharacters(text.AsMemory(textSourceIndex, end - textSourceIndex), props);
        }
    }

    /// <summary>A row's tabs, each reaching the next stop from where it starts (<see cref="Advances.TabFrom"/>), what comes
    /// before it measured as the line's columns are, from <paramref name="origin"/> units at the row's first character (a
    /// long line's window's place among the stops, its graphemes <paramref name="cut"/> as <see cref="LongLine"/> cuts
    /// them): read along the row as the formatter asks for its runs. A tab starting on a stop is as wide as the formatter
    /// draws one and stays in the text around it; the tabs from one that does not are a run of their own, at the line's own
    /// direction, as a tab is, so they stand between right-to-left runs as the text has them.</summary>
    private sealed class TabRuns(string text, Advances measure, Int128 origin, bool cut)
    {
        private readonly Int128 from = origin;
        private int at;
        private int stepped;
        private Int128 x = origin;
        private Typeface faceOf;
        private GlyphTypeface? face;

        /// <summary>Where the text from a place up to <paramref name="end"/> meets a tab off its stop, else that end.</summary>
        public int Before(int from, int end)
        {
            WalkTo(from);
            while (at < end)
            {
                if (text[at] == '\t' && x % measure.TabEvery != 0)
                {
                    return at;
                }
                Step();
            }
            return end;
        }

        /// <summary>The tabs from a place up to <paramref name="end"/>, as many as follow one another, as a run in a look
        /// where the first starts off its stop; else null.</summary>
        public ShapedTextRun? At(int index, int end, TextRunProperties look)
        {
            if (text[index] != '\t')
            {
                return null;
            }
            WalkTo(index);
            if (x % measure.TabEvery == 0)
            {
                return null;
            }
            int count = 1;
            while (index + count < end && text[index + count] == '\t')
            {
                count++;
            }
            if (face is null || faceOf != look.Typeface)
            {
                faceOf = look.Typeface;
                face = look.Typeface.GlyphTypeface;
            }
            ushort blank = face.CharacterToGlyphMap[' '];
            ShapedBuffer glyphs = new(text.AsMemory(index, count), count, face, look.FontRenderingEmSize, 0);
            for (int i = 0; i < count; i++)
            {
                Int128 width = measure.TabFrom(x);
                glyphs[i] = new GlyphInfo(blank, i, ToDouble(width));
                x += width;
            }
            at = index + count;
            stepped = at;
            return new ShapedTextRun(glyphs, look);
        }

        /// <summary>Reads on to a place: from the row's start again where it lies before the grapheme last read, which a
        /// formatter asking in order never has it do.</summary>
        private void WalkTo(int index)
        {
            if (index <= stepped && index < at)
            {
                at = 0;
                stepped = 0;
                x = from;
            }
            while (at < index)
            {
                Step();
            }
        }

        private void Step()
        {
            stepped = at;
            if (text[at] == '\t')
            {
                x += measure.TabFrom(x);
                at++;
                return;
            }
            int size = cut ? LongLine.Piece(text, at) : Grapheme(text, at);
            x += measure.UnitsOf(text.AsSpan(at, size));
            at += size;
        }
    }

    /// <summary>A control character drawn as its mark (<see cref="ControlCharacters"/>), as wide as the mark's columns: the
    /// line's one character it stands for, where the formatter would break the line at it or draw a box. Its run is the
    /// mark's glyphs as the formatter shapes them (in the face that has them), at the line's own direction, as a tab's is,
    /// so it stands where its character does beside right-to-left text; its one character is the mark's first, which no
    /// formatter takes for a break or a blank.</summary>
    private static class ControlRun
    {
        /// <summary>The run of the control character at a place of a line's text, in a look; null where it is none.</summary>
        public static ShapedTextRun? At(string text, int at, TextRunProperties look)
        {
            if (ControlCharacters.MarkOf(text[at]) is not { } shown)
            {
                return null;
            }
            // A mark is ASCII or one character, so the formatter shapes it as one run in one face.
            using TextLine mark = TextFormatter.Current.FormatLine(new SingleRun(shown, look), 0, double.PositiveInfinity, new LineProperties(look, 0))!;
            ShapedTextRun drawn = mark.TextRuns.OfType<ShapedTextRun>().Single();
            ShapedBuffer from = drawn.ShapedBuffer;
            ShapedBuffer glyphs = new(shown.AsMemory(0, 1), from.Length, from.GlyphTypeface, from.FontRenderingEmSize, 0);
            for (int i = 0; i < from.Length; i++)
            {
                glyphs[i] = new GlyphInfo(from[i].GlyphIndex, 0, from[i].GlyphAdvance, from[i].GlyphOffset);
            }
            return new ShapedTextRun(glyphs, drawn.Properties);
        }

        /// <summary>Where the text from a place up to <paramref name="end"/> meets its first control character, else that end.</summary>
        public static int Before(string text, int at, int end) => ControlCharacters.FirstMarked(text.AsSpan(at, end - at)) is var found && found >= 0 ? at + found : end;
    }

    /// <summary>A line's text in its colours, each stretch of one look (neighbouring runs whose kinds are drawn alike, and
    /// the plain text between them) one run, and plain blanks between them in the look of the run before (indentation in
    /// the look after) where that draws a blank as plain text does, so a line is as few glyph runs as it has looks: what
    /// each frame records, shapes and draws again for every line on screen. The formatter asks for its runs in order, so
    /// the search for the run at a place goes on from the last one found rather than from the first. Its tabs reach their
    /// stops where <paramref name="tabs"/> are given.</summary>
    private sealed class ColouredRuns(string text, LineRun[] runs, TextRunProperties plain, Func<TokenKind, TextRunProperties> colour, TextRunProperties marks,
        TabRuns? tabs) : ITextSource
    {
        private int next;
        private int asked;

        public TextRun GetTextRun(int textSourceIndex)
        {
            if (textSourceIndex >= text.Length)
            {
                return new TextEndOfParagraph();
            }
            if (ControlRun.At(text, textSourceIndex, marks) is { } control)
            {
                return control;
            }
            if (textSourceIndex < asked)
            {
                next = 0;
            }
            asked = textSourceIndex;
            int i = Past(next, textSourceIndex);
            TextRunProperties look = LookAt(i, textSourceIndex);
            int end = EndAt(i, textSourceIndex);
            if (tabs?.At(textSourceIndex, end, look) is { } tab)
            {
                next = i;
                return tab;
            }
            if (ReferenceEquals(look, plain) && end < text.Length && Blank(textSourceIndex, end))
            {
                int after = Past(i, end);
                if (BlanksAlike(LookAt(after, end)))
                {
                    look = LookAt(after, end);
                    i = after;
                    end = EndAt(after, end);
                }
            }
            while (end < text.Length)
            {
                i = Past(i, end);
                TextRunProperties following = LookAt(i, end);
                int stop = EndAt(i, end);
                if (!ReferenceEquals(following, look) && !(ReferenceEquals(following, plain) && Blank(end, stop) && BlanksAlike(look)))
                {
                    break;
                }
                end = stop;
            }
            next = i;
            end = ControlRun.Before(text, textSourceIndex, end);
            end = tabs?.Before(textSourceIndex, end) ?? end;
            return new TextCharacters(text.AsMemory(textSourceIndex, end - textSourceIndex), look);
        }

        /// <summary>Whether the text from one place to another is spaces and tabs alone.</summary>
        private bool Blank(int from, int to)
        {
            for (int at = from; at < to; at++)
            {
                if (text[at] is not (' ' or '\t'))
                {
                    return false;
                }
            }
            return to > from;
        }

        /// <summary>Whether a look draws a blank as plain text does: the same face and size, nothing under or behind it.</summary>
        private bool BlanksAlike(TextRunProperties look) =>
            ReferenceEquals(look, plain)
            || (look.Typeface == plain.Typeface && look.FontRenderingEmSize == plain.FontRenderingEmSize && look.BackgroundBrush is null
                && look.TextDecorations is not { Count: > 0 } && look.BaselineAlignment == plain.BaselineAlignment);

        /// <summary>The first run from <paramref name="from"/> on that ends after a place: the one it is in, or the one after the
        /// plain text it is in.</summary>
        private int Past(int from, int at)
        {
            while (from < runs.Length && runs[from].Start + runs[from].Length <= at)
            {
                from++;
            }
            return from;
        }

        private TextRunProperties LookAt(int run, int at) => run < runs.Length && at >= runs[run].Start ? colour(runs[run].Kind) : plain;

        /// <summary>Where the run or the plain text a place is in ends.</summary>
        private int EndAt(int run, int at) => run >= runs.Length ? text.Length : at < runs[run].Start ? runs[run].Start : runs[run].Start + runs[run].Length;
    }

    /// <summary>One unwrapped line whose tabs are <paramref name="tab"/> pixels wide.</summary>
    private sealed class LineProperties(TextRunProperties props, double tab) : TextParagraphProperties
    {
        public override FlowDirection FlowDirection => FlowDirection.LeftToRight;
        public override TextAlignment TextAlignment => TextAlignment.Left;
        public override double LineHeight => 0;
        public override bool FirstLineInParagraph => true;
        public override TextRunProperties DefaultTextRunProperties => props;
        public override TextWrapping TextWrapping => TextWrapping.NoWrap;
        public override double Indent => 0;
        public override double DefaultIncrementalTab => tab;
    }
}
