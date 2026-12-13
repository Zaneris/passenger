using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>Unity's text-serialized assets coloured a line at a time, as Unity writes them: a document's header (its class
/// and its object's file id), its type, each key, and a value's numbers, text, and a reference's parts and guid. No line's
/// colours hang on another's, so only the lines drawn are read, however many megabytes the scene holds.</summary>
public sealed class UnityAssetColours : IHighlighter
{
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot text, int start, int length)
    {
        List<SyntaxSpan> spans = [];
        int last = text.GetLineFromOffset(Math.Min(start + length, text.Length));
        for (int line = text.GetLineFromOffset(Math.Min(start, text.Length)); line <= last; line++)
        {
            LineSpan read = text.GetLine(line);
            Line(text.GetText(read.Start, read.Length), read.Start, spans);
        }
        return spans;
    }

    /// <summary>A line's spans, at <paramref name="at"/> in the text, in order.</summary>
    internal static void Line(string line, int at, List<SyntaxSpan> spans)
    {
        if (line.StartsWith('%'))
        {
            spans.Add(new SyntaxSpan(at, line.Length, TokenKind.Preprocessor));
            return;
        }
        if (line.StartsWith("--- ", StringComparison.Ordinal))
        {
            Header(line, at, spans);
            return;
        }
        int from = 0;
        while (from < line.Length && line[from] == ' ')
        {
            from++;
        }
        int indent = from;
        if (from < line.Length && line[from] == '-' && (from + 1 == line.Length || line[from + 1] == ' '))
        {
            spans.Add(new SyntaxSpan(at + from, 1, TokenKind.Punctuation));
            from = Past(line, from + 1);
        }
        if (from < line.Length && line[from] is not ('{' or '[' or '\'' or '"') && KeyEnd(line, from) is int colon && colon > from)
        {
            spans.Add(new SyntaxSpan(at + from, colon - from, indent == 0 ? TokenKind.Class : TokenKind.YamlKey));
            spans.Add(new SyntaxSpan(at + colon, 1, TokenKind.Punctuation));
            from = Past(line, colon + 1);
        }
        if (from >= line.Length)
        {
            return;
        }
        if (line[from] is '{' or '[')
        {
            Flow(line, from, at, spans);
        }
        else
        {
            spans.Add(new SyntaxSpan(at + from, line.Length - from, line[from] is '\'' or '"' ? TokenKind.String : KindOf(line.AsSpan(from))));
        }
    }

    /// <summary>A document's header, <c>--- !u!114 &amp;655319630 stripped</c>: its marks, its class's number, its object's id.</summary>
    private static void Header(string line, int at, List<SyntaxSpan> spans)
    {
        spans.Add(new SyntaxSpan(at, 3, TokenKind.Punctuation));
        for (int from = Past(line, 3); from < line.Length; from = Past(line, from))
        {
            int end = line.IndexOf(' ', from) is >= 0 and int space ? space : line.Length;
            int number = line[from] == '&' ? from + 1 : line.AsSpan(from, end - from).StartsWith("!u!", StringComparison.Ordinal) ? from + 3 : from;
            if (number > from)
            {
                spans.Add(new SyntaxSpan(at + from, number - from, TokenKind.Keyword));
            }
            spans.Add(new SyntaxSpan(at + number, end - number, number > from ? TokenKind.Number : TokenKind.Keyword));
            from = end;
        }
    }

    /// <summary>A flow mapping's or sequence's parts (<c>{fileID: 11500000, guid: 17d3…, type: 3}</c>): its brackets and
    /// commas, its keys, and each value.</summary>
    private static void Flow(string line, int from, int at, List<SyntaxSpan> spans)
    {
        for (int part = from; part < line.Length;)
        {
            if (line[part] is '{' or '}' or '[' or ']' or ',')
            {
                spans.Add(new SyntaxSpan(at + part, 1, TokenKind.Punctuation));
                part++;
                continue;
            }
            if (line[part] == ' ')
            {
                part++;
                continue;
            }
            int end = line.IndexOfAny([',', '}', ']'], part) is >= 0 and int stop ? stop : line.Length;
            int colon = line.IndexOf(": ", part, end - part, StringComparison.Ordinal);
            if (colon > part)
            {
                spans.Add(new SyntaxSpan(at + part, colon - part, TokenKind.YamlKey));
                spans.Add(new SyntaxSpan(at + colon, 1, TokenKind.Punctuation));
                part = Past(line, colon + 1);
            }
            int trimmed = end;
            while (trimmed > part && line[trimmed - 1] == ' ')
            {
                trimmed--;
            }
            if (trimmed > part)
            {
                spans.Add(new SyntaxSpan(at + part, trimmed - part, line[part] is '\'' or '"' ? TokenKind.String : KindOf(line.AsSpan(part, trimmed - part))));
            }
            part = end;
        }
    }

    /// <summary>What a plain value is: a number, a guid (32 hexadecimal digits, as Unity names an asset), or text.</summary>
    private static TokenKind KindOf(ReadOnlySpan<char> value) =>
        value.Length == 32 && !value.ContainsAnyExcept(Hexadecimal) ? TokenKind.Constant
        : double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? TokenKind.Number
        : TokenKind.String;

    private static readonly System.Buffers.SearchValues<char> Hexadecimal = System.Buffers.SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>Where a key's colon is (one ending the line or followed by a space); -1 for a line with none.</summary>
    private static int KeyEnd(string line, int from)
    {
        for (int at = line.IndexOf(':', from); at >= 0; at = line.IndexOf(':', at + 1))
        {
            if (at + 1 == line.Length || line[at + 1] == ' ')
            {
                return at;
            }
        }
        return -1;
    }

    /// <summary>The first place from <paramref name="from"/> past its spaces.</summary>
    private static int Past(string line, int from)
    {
        while (from < line.Length && line[from] == ' ')
        {
            from++;
        }
        return from;
    }
}
