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

/// <summary>What strings hold of the white space beginning a paste's lines: by line, how many of its first characters are the
/// code's (none where it begins inside a verbatim string; a raw string's shared indentation), the rest the string's; a line not
/// named has all of it the code's. <paramref name="InText"/> where the paste itself stands in a raw string: all of it is text.</summary>
public sealed record PastedStrings(IReadOnlyDictionary<int, int> Own, bool InText = false)
{
    /// <summary>The lines given each begin inside a string that keeps all their white space.</summary>
    public static PastedStrings Whole(IEnumerable<int> lines) => new(lines.ToDictionary(line => line, _ => 0));
}

/// <summary>A pasted block written in the document's indentation and moved to the level it lands on: its lines go in or out as one, keeping their places among each other,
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

    /// <summary>The edits, in <paramref name="after"/>, that write a paste's lines in the document's indentation
    /// (<paramref name="to"/>), a level of the block's own for each of its, what is left past the last level kept as columns; what
    /// <paramref name="strings"/> hold stays as it was copied. The first line's is the block's only where it starts a line's.</summary>
    public static List<TextEdit> Conversions(TextSnapshot before, IReadOnlyList<TextEdit> pasted, TextSnapshot after, IndentOptions to, PastedStrings? strings)
    {
        List<(int Start, int Length)> leads = [];
        List<TextEdit> emptied = [];
        System.Text.StringBuilder shown = new();
        int shift = 0;
        // One line dealt to each caret stands as it was copied.
        bool dealt = pasted.Count > 1 && pasted.All(put => !put.Text.Contains('\n', StringComparison.Ordinal));
        foreach (TextEdit put in dealt || strings?.InText == true ? [] : pasted)
        {
            int start = put.Start + shift;
            shift += put.Text.Length - put.Length;
            (int first, int last) = LinesOf(after, put, start);
            LineSpan landed = before.GetLine(before.GetLineFromOffset(put.Start));
            for (int number = put.Start <= TextNavigation.IndentEnd(before, landed) ? first : first + 1; number <= last && strings?.Own.GetValueOrDefault(first, 1) != 0; number++)
            {
                LineSpan line = after.GetLine(number);
                int from = number == first ? start : line.Start;
                int own = strings?.Own.TryGetValue(number, out int held) == true ? held : -1;
                // White space past what was pasted is the text's own.
                int code = Math.Min(start + put.Text.Length, own >= 0 ? from + own : TextNavigation.IndentEnd(after, line));
                if (own > 0 && code == line.End)
                {
                    emptied.Add(new TextEdit(from, code - from, string.Empty));
                }
                else if (code > from && (own > 0 || code < line.End))
                {
                    leads.Add((from, code - from));
                }
                // A string's lines say nothing of how the block indents.
                shown.Append(own < 0 ? after.GetText(from, line.End - from) : string.Empty).Append('\n');
            }
        }
        if (leads.Count == 0)
        {
            return [];
        }
        IndentOptions block = Indentation.Detect(shown.ToString(), to.TabWidth, minimumLines: 1) ?? to with { UseTabs = false };
        List<TextEdit> written = block == to ? [] : emptied;
        foreach ((int start, int length) in block == to ? [] : leads)
        {
            string lead = after.GetText(start, length);
            int columns = block.Columns(lead);
            string now = to.Whitespace(columns / block.Size * to.Size + columns % block.Size);
            if (now != lead)
            {
                written.Add(new TextEdit(start, length, now));
            }
        }
        written.Sort((a, b) => a.Start.CompareTo(b.Start));
        return written;
    }

    /// <summary>A paste's edits as they would have been with the edits made since to what they put in, in the text now.</summary>
    public static IReadOnlyList<TextEdit> Rewritten(IReadOnlyList<TextEdit> pasted, IReadOnlyList<TextEdit> since, TextSnapshot now)
    {
        List<TextEdit> puts = [];
        int shift = 0;
        foreach (TextEdit put in pasted)
        {
            int start = TextEditing.MapOffset(put.Start + shift, since, afterInsertions: false);
            int end = TextEditing.MapOffset(put.Start + shift + put.Text.Length, since, afterInsertions: true);
            shift += put.Text.Length - put.Length;
            puts.Add(put with { Text = now.GetText(start, end - start) });
        }
        return puts;
    }

    /// <summary>The edits, in <paramref name="after"/>, that move what a paste put in <paramref name="before"/>
    /// (<paramref name="pasted"/>, its edits in order) to its level. <paramref name="wholeLines"/> were copied as such, so their
    /// first line's indentation is known, as it is of a block copied in an editor from a line at column <paramref name="copied"/>;
    /// what <paramref name="strings"/> hold stays.</summary>
    public static List<TextEdit> Moves(TextSnapshot before, IReadOnlyList<TextEdit> pasted, TextSnapshot after, bool wholeLines, IndentOptions indent,
        LevelReading reading, MarkupKind markup, PastedStrings? strings, int? copied = null)
    {
        List<TextEdit> moves = [];
        int shift = 0;
        int ended = -1;
        for (int i = 0; i < pasted.Count; i++)
        {
            TextEdit put = pasted[i];
            int start = put.Start + shift;
            shift += put.Text.Length - put.Length;
            (int first, int last) = LinesOf(after, put, start);
            // A piece of one line stands where it was put: the caret said where.
            if (put.Text.Contains('\n', StringComparison.Ordinal) && last - first < MostLines && !string.IsNullOrWhiteSpace(put.Text) && strings?.Own.GetValueOrDefault(first, 1) != 0)
            {
                // One put where the one before ended goes on from its last line.
                Landing at = new(before, put, wholeLines, indent, reading, markup, goesOn: first == ended);
                int white = put.Text.Length - put.Text.LastIndexOf('\n') - 1;
                // Of several carets in one line's indentation, the last has the line's code after it.
                bool codeAfter = at.StartsLine && at.Follows && string.IsNullOrWhiteSpace(put.Text[^white..]) && strings?.Own.ContainsKey(white > 0 ? last : last + 1) != true
                    && (i + 1 == pasted.Count || before.GetLineFromOffset(pasted[i + 1].Start) != before.GetLineFromOffset(put.Start));
                int ends = codeAfter && white > 0 ? last - 1 : last;
                Move(at, after, (first, ends), strings, copied, moves);
                if (codeAfter && after.GetLine(ends) is var end && after.GetText(end.EndIncludingBreak, white) != at.Before)
                {
                    // The code keeps its line and the caret its column: with the whole break, as a caret goes after what replaces text ending at it.
                    moves.Add(new TextEdit(end.End, end.BreakLength + white, after.GetText(end.End, end.BreakLength) + at.Before));
                }
            }
            ended = last;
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

    private static void Move(Landing at, TextSnapshot after, (int First, int Last) lines, PastedStrings? strings, int? copied, List<TextEdit> moves)
    {
        (int first, int last) = lines;
        bool startsLine = at.StartsLine && !string.IsNullOrWhiteSpace(at.FirstLine);
        List<(int Line, int Column)> rest = [];
        List<TextEdit> emptied = [];
        for (int number = first + 1; number <= last; number++)
        {
            LineSpan line = after.GetLine(number);
            bool holds = strings?.Own.ContainsKey(number) == true;
            int length = LeadLength(number);
            if (holds && length > 0 && line.Start + length == line.End)
            {
                // A raw string's line of its shared white space alone holds nothing, and holds nothing with none.
                emptied.Add(new TextEdit(line.Start, length, string.Empty));
            }
            else if (holds ? length > 0 && line.Start + length < line.End : !IsBlank(after, line))
            {
                rest.Add((number, at.Indent.Columns(after.GetText(line.Start, length))));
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
        int made = moves.Count;
        if (startsLine)
        {
            Stand(first, from + by);
        }
        foreach ((int line, int column) in rest)
        {
            Stand(line, column + by, goes: true);
        }
        if (by != 0)
        {
            moves.AddRange(emptied);
            moves.Sort(made, moves.Count - made, Comparer<TextEdit>.Create((a, b) => a.Start.CompareTo(b.Start)));
        }

        void Stand(int number, int column, bool goes = false)
        {
            LineSpan line = after.GetLine(number);
            string stands = after.GetText(line.Start, LeadLength(number));
            if (at.Indent.Columns(stands) != column)
            {
                moves.Add(new TextEdit(line.Start, stands.Length, goes ? Lead(stands, column) : at.Indent.Whitespace(column)));
            }
        }

        int LeadLength(int number) => strings?.Own.TryGetValue(number, out int held) == true ? held : TextNavigation.IndentEnd(after, after.GetLine(number)) - after.GetLine(number).Start;

        // What a line has past the block's level goes with it as it is written, so text in a string holds what it held.
        string Lead(string stands, int column)
        {
            int past = Enumerable.Range(0, stands.Length + 1).FirstOrDefault(length => at.Indent.Columns(stands.AsSpan(0, length)) == from, -1);
            string moved = past < 0 || from + by < 0 ? string.Empty : at.Indent.Whitespace(from + by) + stands[past..];
            return past >= 0 && (strings?.InText == true || at.Indent.Columns(moved) == column) ? moved : at.Indent.Whitespace(column);
        }
    }

    /// <summary>The level of a block copied from its first line's code on, by its other lines: the least of theirs, or a level
    /// out from it where they all go on from the first line and none closes it.</summary>
    private static int LevelOf(Landing at, TextSnapshot after, List<(int Line, int Column)> rest)
    {
        int least = rest.Min(r => r.Column);
        string second = after.GetLineText(rest[0].Line).Trim();
        string end = after.GetLineText(rest[^1].Line).Trim();
        bool closed = rest[^1].Column == least && (Closes(end) || end.StartsWith("</", StringComparison.Ordinal));
        return closed || !GoesIn(at.FirstLine.Trim(), second, at.Reading) ? least : Math.Max(0, least - at.Indent.Size);
    }

    /// <summary>Whether a line holds white space alone, of any kind: code copied from a web page has non-breaking spaces.</summary>
    private static bool IsBlank(TextSnapshot text, LineSpan line) => string.IsNullOrWhiteSpace(text.GetText(line.Start, line.End - line.Start));

    private static bool Closes(string code) => code.Length > 0 && Closers.Contains(code[0]);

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

        public Landing(TextSnapshot before, TextEdit put, bool wholeLines, IndentOptions indent, LevelReading reading, MarkupKind markup, bool goesOn)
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
            StartsLine = put.Start <= code && !goesOn;
            Follows = code < line.End && !replaces;
        }

        public string Text { get; }
        public string FirstLine { get; }
        public bool WholeLines { get; }
        public IndentOptions Indent { get; }
        public LevelReading Reading { get; }

        /// <summary>What stands before it on its line.</summary>
        public string Before => before.GetText(line.Start, start - line.Start);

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
                string opening = Before.TrimEnd();
                return LineColumn + (opening.EndsWith('{') || (Reading == LevelReading.Elements && OpensElement(opening)) ? Indent.Size : 0);
            }
            bool blank = IsBlank(before, line);
            if (Reading == LevelReading.Indentation)
            {
                return !blank ? LineColumn : start == line.Start && (WholeLines || own > 0) ? null : Column(start);
            }
            if (!blank)
            {
                string code = before.GetLineText(line.Line).TrimStart();
                return !replaces && (Closes(code) || code.StartsWith("</", StringComparison.Ordinal)) ? Above() : LineColumn;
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
                if (IsBlank(before, above))
                {
                    continue;
                }
                int code = TextNavigation.IndentEnd(before, above);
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
