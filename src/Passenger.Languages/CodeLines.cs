using System.Text;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>A card's code laid out to its width in columns: a line wider than the width broken only between its tokens,
/// after a '.', '(' or ',' or at its spaces, never inside a name or a quoted string, what follows indented a step past the
/// line's own indent, less where its first token would not fit there; where no such place falls within the width, at the
/// first after it, a token wider than the width standing alone past it.</summary>
public sealed class CodeLines
{
    /// <summary>Where the text breaks: each break's offset in the code as given, how many spaces it takes there, and the
    /// indent of the line after it.</summary>
    private readonly LineBreaks breaks;

    private CodeLines(string code, LineBreaks breaks)
    {
        Text = breaks.Laid(code);
        this.breaks = breaks;
    }

    /// <summary>The code laid out to its width.</summary>
    public string Text { get; }

    /// <summary>The code <paramref name="code"/> laid out to <paramref name="columns"/>; null where every line fits as it is.</summary>
    public static CodeLines? Of(string code, int columns)
    {
        List<(int At, int Spaces, int Indent)> breaks = [];
        for (int start = 0; start <= code.Length;)
        {
            int end = code.IndexOf('\n', start);
            end = end < 0 ? code.Length : end;
            Break(code, start, end, Math.Max(1, columns), breaks);
            start = end + 1;
        }
        return breaks.Count == 0 ? null : new CodeLines(code, new LineBreaks([.. breaks]));
    }

    /// <summary>The breaks of the line from <paramref name="start"/> to <paramref name="end"/>, each piece as long as fits.</summary>
    private static void Break(string code, int start, int end, int columns, List<(int At, int Spaces, int Indent)> breaks)
    {
        int own = 0;
        while (start + own < end && code[start + own] == ' ')
        {
            own++;
        }
        int indent = own + SignatureLines.Indent.Length;
        int from = start;
        int used = 0;
        while (used + Columns(code, from, end) > columns)
        {
            (int At, int Spaces)? fits = null;
            (int At, int Spaces)? past = null;
            char? quote = null;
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
                (int At, int Spaces)? here = null;
                if (c == ' ' && i > Math.Max(from, start + own))
                {
                    here = (i, Spaces(code, i, end));
                }
                else if (c is '"' or '\'')
                {
                    quote = c;
                }
                column += Columns(code, i, i + 1);
                if (here is null && c is '.' or '(' or ',' && i + 1 < end)
                {
                    here = (i + 1, Spaces(code, i + 1, end));
                }
                if (here is not { } place || place.At + place.Spaces >= end)
                {
                    continue;
                }
                if (used + Columns(code, from, place.At) <= columns)
                {
                    fits = place;
                }
                else
                {
                    past = place;
                }
            }
            if ((fits ?? past) is not { } chosen)
            {
                return;
            }
            from = chosen.At + chosen.Spaces;
            // Indented less where the next token would not fit at the step past the line's own.
            used = Math.Clamp(columns - Columns(code, from, FirstToken(code, from, end)), 0, indent);
            breaks.Add((chosen.At, chosen.Spaces, used));
        }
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

    /// <summary>Where the token beginning at <paramref name="from"/> ends: at a space, or after a '.', '(' or ','.</summary>
    private static int FirstToken(string code, int from, int end)
    {
        for (int i = from; i < end; i++)
        {
            if (code[i] == ' ' && i > from)
            {
                return i;
            }
            if (code[i] is '.' or '(' or ',')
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
