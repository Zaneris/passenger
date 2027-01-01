using System.Text;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>A card's code laid out to its width in columns: a line wider than the width broken only between its tokens,
/// after a '.', '(' or ',' or at its spaces, never inside a name or a quoted string: at a space outside every bracket
/// first, where what stands up to the next one then fits whole (after a return type, before a parameter's name). What
/// follows is indented a step past the line's own indent, and a signature's parameters a step past the line they follow;
/// one step for the whole code, the widest at which every token fits where it is put. Where a token fits at none it breaks
/// after a '<', else at the first place past the width, standing alone.</summary>
public sealed class CodeLines
{
    /// <summary>Where the text breaks: each break's offset in the code as given, how many spaces it takes there, and the
    /// indent of the line after it.</summary>
    private readonly LineBreaks breaks;

    private CodeLines(string code, LineBreaks breaks, int inside)
    {
        Inside = inside;
        Text = breaks.Laid(code);
        this.breaks = breaks;
    }

    /// <summary>The code laid out to its width.</summary>
    public string Text { get; }

    /// <summary>How many of its breaks fall inside a part (among a type's arguments, in a dotted name), which read worse than
    /// one between two parts, at a space outside every bracket.</summary>
    public int Inside { get; }

    /// <summary>The code <paramref name="code"/> laid out to <paramref name="columns"/>; null where every line fits as it is.</summary>
    public static CodeLines? Of(string code, int columns)
    {
        columns = Math.Max(1, columns);
        List<(int Start, int End)> lines = [];
        for (int start = 0; start <= code.Length;)
        {
            int end = code.IndexOf('\n', start);
            end = end < 0 ? code.Length : end;
            lines.Add((start, end));
            start = end + 1;
        }
        List<(int At, int Spaces, int Indent)> breaks = [];
        int inside;
        int steps = SignatureLines.Indent.Length;
        for (int tried = 0; ; tried++)
        {
            // Each step, the widest first, then each again with a name's type arguments put on a line of their own.
            int step = steps - (tried % steps);
            bool apart = tried >= steps;
            breaks.Clear();
            inside = 0;
            bool room = true;
            // How much further in than given the lines under a signature's head stand, as the head's own last line does.
            (int Head, int By) shift = (-1, 0);
            for (int i = 0; i < lines.Count; i++)
            {
                (int start, int end) = lines[i];
                int own = Spaces(code, start, end);
                int by = own > shift.Head ? shift.By : 0;
                if (by > 0)
                {
                    breaks.Add((start - 1, own + 1, own + by));
                    room &= by + Columns(code, start, FirstToken(code, start + own, end, apart)) <= columns;
                }
                bool isHead = end > start && code[end - 1] is '(' or '[' && i + 1 < lines.Count && Spaces(code, lines[i + 1].Start, lines[i + 1].End) > own;
                int given = breaks.Count;
                room &= Break(code, (start, end), by, own + by + step, columns, apart, breaks, ref inside);
                shift = isHead ? (own, breaks.Count > given ? by + step : by) : by > 0 ? shift : (-1, 0);
            }
            if (room || tried == (2 * steps) - 1)
            {
                break;
            }
        }
        return breaks.Count == 0 ? null : new CodeLines(code, new LineBreaks([.. breaks]), inside);
    }

    /// <summary>The breaks of a line that stands <paramref name="by"/> further in than given: each piece up to the last
    /// space outside every bracket after which a whole part fits, else as long as fits, each after the first at
    /// <paramref name="indent"/>, those not at such a space counted in <paramref name="inside"/>; whether every piece's first
    /// token fits where it stands.</summary>
    private static bool Break(string code, (int Start, int End) line, int by, int indent, int columns, bool typesApart, List<(int At, int Spaces, int Indent)> breaks,
        ref int inside)
    {
        (int start, int end) = line;
        int own = Spaces(code, start, end);
        bool room = true;
        int from = start;
        int used = by;
        while (used + Columns(code, from, end) > columns)
        {
            (int At, int Spaces, bool Between)? fits = null;
            (int At, int Spaces, bool Between)? past = null;
            (int At, int Spaces, bool Between)? apart = null;
            (int At, int Spaces, bool Between)? typed = null;
            char? quote = null;
            int depth = 0;
            int column = used;
            for (int i = from; i < end && past is null; i++)
            {
                char c = code[i];
                if (quote is { } closing)
                {
                    quote = c == closing && code[i - 1] != '\\' ? null : quote;
                    column += Columns(code, i, i + 1);
                    continue;
                }
                (int At, int Spaces, bool Between)? here = null;
                depth = Depth(code, i, depth);
                if (c == ' ' && i > Math.Max(from, start + own))
                {
                    here = (i, Spaces(code, i, end), depth == 0);
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                column += Columns(code, i, i + 1);
                if (here is null && c is '.' or '(' or ',' or '<' && i + 1 < end)
                {
                    here = (i + 1, Spaces(code, i + 1, end), false);
                }
                if (here is not { } place || place.At + place.Spaces >= end)
                {
                    continue;
                }
                if (used + Columns(code, from, place.At) > columns)
                {
                    past = place;
                }
                else if (c == '<')
                {
                    typed = place;
                }
                else
                {
                    fits = place;
                    if (place.Between && indent + Columns(code, place.At + place.Spaces, NextApart(code, place.At + place.Spaces, end)) <= columns)
                    {
                        apart = place;
                    }
                }
            }
            if ((apart ?? fits ?? typed ?? past) is not { } chosen)
            {
                return room;
            }
            inside += chosen.Between ? 0 : 1;
            from = chosen.At + chosen.Spaces;
            used = indent;
            room &= used + Columns(code, from, FirstToken(code, from, end, typesApart)) <= columns;
            breaks.Add((chosen.At, chosen.Spaces, used));
        }
        return room;
    }

    /// <summary>How many brackets are open after the character at <paramref name="at"/>, with <paramref name="depth"/> open
    /// before it; an arrow's '>' closes none.</summary>
    private static int Depth(string code, int at, int depth) => code[at] switch
    {
        '(' or '[' or '{' or '<' => depth + 1,
        '>' when at > 0 && code[at - 1] is '=' or '-' => depth,
        ')' or ']' or '}' or '>' => Math.Max(0, depth - 1),
        _ => depth,
    };

    /// <summary>Where the part of a line beginning at <paramref name="from"/> ends: at the next space outside every bracket
    /// and quoted string, else at the line's end.</summary>
    private static int NextApart(string code, int from, int end)
    {
        int depth = 0;
        char? quote = null;
        for (int i = from; i < end; i++)
        {
            if (quote is { } closing)
            {
                quote = code[i] == closing && code[i - 1] != '\\' ? null : quote;
                continue;
            }
            quote = code[i] is '"' or '\'' ? code[i] : null;
            depth = Depth(code, i, depth);
            if (code[i] == ' ' && depth == 0)
            {
                return i;
            }
        }
        return end;
    }

    /// <summary>How many columns the widest line of <paramref name="code"/> takes.</summary>
    public static int Widest(string code)
    {
        int widest = 0;
        for (int start = 0; start <= code.Length;)
        {
            int end = code.IndexOf('\n', start);
            end = end < 0 ? code.Length : end;
            widest = Math.Max(widest, Columns(code, start, end));
            start = end + 1;
        }
        return widest;
    }

    /// <summary>Where the token beginning at <paramref name="from"/> ends: at a space, or after a '.', '(' or ',', and
    /// where a name's type arguments may stand apart from it after a '<'.</summary>
    private static int FirstToken(string code, int from, int end, bool typesApart)
    {
        for (int i = from; i < end; i++)
        {
            if (code[i] == ' ' && i > from)
            {
                return i;
            }
            if (code[i] is '.' or '(' or ',' || (typesApart && code[i] == '<'))
            {
                return i + 1;
            }
        }
        return end;
    }

    private static int Spaces(string code, int at, int end)
    {
        int spaces = 0;
        while (at + spaces < end && code[at + spaces] == ' ')
        {
            spaces++;
        }
        return spaces;
    }

    /// <summary>How many columns a stretch of code takes, a wide character two.</summary>
    private static int Columns(string code, int from, int to)
    {
        int columns = 0;
        foreach (Rune rune in code.AsSpan(from, to - from).EnumerateRunes())
        {
            columns += WideCharacters.Cells(rune.Value);
        }
        return columns;
    }

    /// <summary>Spans of the code as given moved to where their text stands once it is laid out.</summary>
    public SyntaxSpan[] Map(IReadOnlyList<SyntaxSpan> spans) => breaks.Map(spans);
}
