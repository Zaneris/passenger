namespace Passenger.Text;

/// <summary>How the level of a line of code shows, for text put in it.</summary>
public enum LevelReading
{
    /// <summary>By brackets: a line goes a level in after an opener.</summary>
    Brackets,

    /// <summary>By elements, and brackets in the code between them: markup, Razor.</summary>
    Elements,

    /// <summary>By the indentation alone, which is the code's meaning (Python, YAML), so only where the caret stands says it.</summary>
    Indentation,
}

/// <summary>A pasted block moved to the level it lands on: its lines go in or out as one, keeping their places among each other,
/// so the block's own level stands where the line it was pasted at does. That is the caret's column on a blank line; on a line
/// with code, that line's; at the left edge of a blank line, or before a closer, what Enter would give after the line above.</summary>
public static class PastedBlock
{
    private const string Openers = "([{";
    private const string Closers = ")]}";

    /// <summary>The most lines moved: one pasted larger stands as it came.</summary>
    public const int MostLines = 5000;

    /// <summary>What a line begins with that goes on from the line before.</summary>
    private static readonly string[] GoesOn = [".", "?", ":", "&&", "||", "=>", "+ ", "| "];

    /// <summary>What a statement holding one with no braces begins with.</summary>
    private static readonly HashSet<string> Holding = new(StringComparer.Ordinal) { "if", "else", "for", "foreach", "while", "using", "lock", "fixed" };

    private static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr",
    };

    /// <summary>The lines a paste put in, the first and the last with text of its own, by the text it left.</summary>
    public static (int First, int Last) LinesOf(TextSnapshot after, TextEdit put, int start)
    {
        int first = after.GetLineFromOffset(start);
        int last = after.GetLineFromOffset(start + put.Text.Length);
        return (first, last > first && put.Text.EndsWith('\n') ? last - 1 : last);
    }

    /// <summary>The edits, in <paramref name="after"/>, that move what a paste put in <paramref name="before"/>
    /// (<paramref name="pasted"/>, its edits in order) to its level. <paramref name="wholeLines"/> were copied as such, so their
    /// first line's indentation is known, as it is of a block copied in an editor from a line at column <paramref name="copied"/>; a
    /// line of <paramref name="kept"/> (one that begins inside a string) stays.</summary>
    public static List<TextEdit> Moves(TextSnapshot before, IReadOnlyList<TextEdit> pasted, TextSnapshot after, bool wholeLines, IndentOptions indent,
        LevelReading reading, MarkupKind markup, IReadOnlySet<int>? kept, int? copied = null)
    {
        List<TextEdit> moves = [];
        int shift = 0;
        foreach (TextEdit put in pasted)
        {
            int start = put.Start + shift;
            shift += put.Text.Length - put.Length;
            (int first, int last) = LinesOf(after, put, start);
            // A piece of one line stands where it was put: the caret said where.
            if (put.Text.Contains('\n', StringComparison.Ordinal) && last - first < MostLines && !string.IsNullOrWhiteSpace(put.Text) && kept?.Contains(first) != true)
            {
                Move(new Landing(before, put, wholeLines, indent, reading, markup), after, (first, last), kept, copied, moves);
            }
        }
        return moves;
    }

    /// <summary>Whether a paste is a block of several lines with braces and no indentation at all, which its language's own
    /// layout gives it.</summary>
    public static bool IsFlat(string pasted)
    {
        int lines = 0;
        bool braces = false;
        foreach (ReadOnlySpan<char> line in pasted.AsSpan().EnumerateLines())
        {
            if (line.IsWhiteSpace())
            {
                continue;
            }
            if (char.IsWhiteSpace(line[0]))
            {
                return false;
            }
            lines++;
            braces |= line[0] == '{' || line.TrimEnd()[^1] == '{';
        }
        return braces && lines > 2;
    }

    private static void Move(Landing at, TextSnapshot after, (int First, int Last) lines, IReadOnlySet<int>? kept, int? copied, List<TextEdit> moves)
    {
        (int first, int last) = lines;
        bool startsLine = at.StartsLine && !string.IsNullOrWhiteSpace(at.FirstLine);
        List<(int Line, int Column)> rest = [];
        for (int number = first + 1; number <= last; number++)
        {
            LineSpan line = after.GetLine(number);
            if (kept?.Contains(number) != true && TextNavigation.IndentEnd(after, line) is var code && code < line.End)
            {
                rest.Add((number, at.Indent.Columns(after.GetText(line.Start, code - line.Start))));
            }
        }
        int own = at.Indent.Columns(LeadOf(at.FirstLine));
        if ((!startsLine && rest.Count == 0) || at.Level(own) is not { } level)
        {
            return;
        }
        int lead = startsLine ? own : rest.Count > 0 ? rest[0].Column : 0;
        // A first line with no indentation may have been copied from its code on: the lines after it say what it had.
        bool known = startsLine ? own > 0 || at.WholeLines : string.IsNullOrWhiteSpace(at.FirstLine);
        int from = !string.IsNullOrWhiteSpace(at.FirstLine) && copied is { } stood ? stood : known || rest.Count == 0 ? lead : LevelOf(at, after, rest);
        int by = level - from;
        by = Math.Max(by, -rest.Select(r => r.Column).DefaultIfEmpty(int.MaxValue).Min());
        if (startsLine)
        {
            Stand(first, from + by);
        }
        foreach ((int line, int column) in rest)
        {
            Stand(line, column + by);
        }
        // What stood after the caret goes on a line of its own where the block ends one: at the level it had, the caret before it.
        if (at.StartsLine && at.Follows && at.Text.EndsWith('\n'))
        {
            Stand(last + 1, at.LineColumn, back: 1);
        }

        // From the line break before, a caret at the line's start goes with its code.
        void Stand(int number, int column, int back = 0)
        {
            LineSpan line = after.GetLine(number);
            int code = TextNavigation.IndentEnd(after, line);
            if (at.Indent.Columns(after.GetText(line.Start, code - line.Start)) != column)
            {
                moves.Add(new TextEdit(line.Start - back, code - line.Start + back, after.GetText(line.Start - back, back) + at.Indent.Whitespace(column)));
            }
        }
    }

    /// <summary>The level of a block copied from its first line's code on, by its other lines: the least of theirs, or a level
    /// out from it where they all go on from the first line and none closes it.</summary>
    private static int LevelOf(Landing at, TextSnapshot after, List<(int Line, int Column)> rest)
    {
        int least = rest.Min(r => r.Column);
        string second = after.GetLineText(rest[0].Line).Trim();
        string end = after.GetLineText(rest[^1].Line).Trim();
        bool closed = rest[^1].Column == least && (Closers.Contains(end[0]) || end.StartsWith("</", StringComparison.Ordinal));
        return closed || !GoesIn(at.FirstLine.Trim(), second, at.Reading) ? least : Math.Max(0, least - at.Indent.Size);
    }

    /// <summary>Whether the line after <paramref name="line"/> stands a level in from it.</summary>
    private static bool GoesIn(string line, string next, LevelReading reading)
    {
        if (next.StartsWith('{'))
        {
            return false;
        }
        string word = new([.. line.TakeWhile(char.IsAsciiLetter)]);
        return Opens(line, reading) || line.EndsWith('=') || line.EndsWith("=>", StringComparison.Ordinal) || line.EndsWith(':')
            || GoesOn.Any(goes => next.StartsWith(goes, StringComparison.Ordinal))
            || (reading != LevelReading.Indentation && Holding.Contains(word) && !line.EndsWith(';') && !line.EndsWith('}'));
    }

    /// <summary>Whether a line leaves a bracket open, or in markup an element.</summary>
    private static bool Opens(string line, LevelReading reading)
    {
        int depth = 0;
        foreach (char c in line)
        {
            depth = Openers.Contains(c) ? depth + 1 : Closers.Contains(c) ? Math.Max(0, depth - 1) : depth;
        }
        return depth > 0 || (reading == LevelReading.Elements && OpensElement(line));
    }

    private static bool OpensElement(string line)
    {
        int depth = 0;
        for (int at = line.IndexOf('<', StringComparison.Ordinal); at >= 0 && at + 1 < line.Length; at = line.IndexOf('<', at + 1))
        {
            int end = line.IndexOf('>', at);
            if (line[at + 1] == '/')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (char.IsLetter(line[at + 1]))
            {
                string name = new([.. line.Skip(at + 1).TakeWhile(c => char.IsLetterOrDigit(c) || c is '-' or '.' or ':')]);
                depth += (end > 0 && line[end - 1] == '/') || VoidElements.Contains(name) ? 0 : 1;
            }
        }
        return depth > 0;
    }

    private static ReadOnlySpan<char> LeadOf(string line) => line.AsSpan(0, TextNavigation.IndentLength(line));

    /// <summary>Where a paste went in: the line, and what of it stood before and after.</summary>
    private readonly struct Landing
    {
        private readonly TextSnapshot before;
        private readonly LineSpan line;
        private readonly int start;
        private readonly bool replaces;
        private readonly MarkupKind markup;

        public Landing(TextSnapshot before, TextEdit put, bool wholeLines, IndentOptions indent, LevelReading reading, MarkupKind markup)
        {
            this.before = before;
            this.markup = markup;
            start = put.Start;
            replaces = put.Length > 0;
            line = before.GetLine(before.GetLineFromOffset(put.Start));
            Text = put.Text;
            int feed = Text.IndexOf('\n', StringComparison.Ordinal);
            FirstLine = (feed < 0 ? Text : Text[..feed]).TrimEnd('\r');
            WholeLines = wholeLines;
            Indent = indent;
            Reading = reading;
            int code = TextNavigation.IndentEnd(before, line);
            LineColumn = indent.Columns(before.GetText(line.Start, code - line.Start));
            StartsLine = put.Start <= code;
            Follows = code < line.End && !replaces;
        }

        public string Text { get; }
        public string FirstLine { get; }
        public bool WholeLines { get; }
        public IndentOptions Indent { get; }
        public LevelReading Reading { get; }

        /// <summary>The column the line's own code stands at.</summary>
        public int LineColumn { get; }

        /// <summary>Whether only white space stands before it on its line.</summary>
        public bool StartsLine { get; }

        /// <summary>Whether the line's code follows it.</summary>
        public bool Follows { get; }

        /// <summary>The column the block's level goes to, its first line having <paramref name="own"/> of its own; null where
        /// nothing says.</summary>
        public int? Level(int own)
        {
            if (!StartsLine)
            {
                string opening = before.GetText(line.Start, start - line.Start).TrimEnd();
                return LineColumn + (opening.EndsWith('{') || (Reading == LevelReading.Elements && OpensElement(opening)) ? Indent.Size : 0);
            }
            bool blank = TextNavigation.IndentEnd(before, line) == line.End;
            if (Reading == LevelReading.Indentation)
            {
                return !blank ? LineColumn : start == line.Start && (WholeLines || own > 0) ? null : Column(start);
            }
            if (!blank)
            {
                string code = before.GetLineText(line.Line).TrimStart();
                return !replaces && (Closers.Contains(code[0]) || code.StartsWith("</", StringComparison.Ordinal)) ? Above() : LineColumn;
            }
            return start > line.Start ? Column(start) : Above();
        }

        private int Column(int offset) => Indent.Columns(before.GetText(line.Start, offset - line.Start));

        /// <summary>The column a line after the last one with code above goes to, as Enter at that one's end has it.</summary>
        private int Above()
        {
            for (int number = line.Line - 1; number >= 0; number--)
            {
                LineSpan above = before.GetLine(number);
                int code = TextNavigation.IndentEnd(before, above);
                if (code == above.End)
                {
                    continue;
                }
                if (markup != MarkupKind.None && MarkupIndent.ForNewLine(before, above.End, above.End, above.End, markup, Indent) is { } tags)
                {
                    return Indent.Columns(tags.Indent);
                }
                return Indent.Columns(before.GetText(above.Start, code - above.Start)) + (Opens(before.GetText(code, above.End - code), Reading) ? Indent.Size : 0);
            }
            return 0;
        }
    }
}
