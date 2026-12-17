using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Languages;

/// <summary>Unity's text-serialized assets coloured a line at a time, as Unity writes them: a document's header (its class
/// and its object's file id), its type, each key, a value's numbers, text with its escapes, and a reference's parts and
/// guid, and a comment. A line's colours hang only on whether it goes on with a value Unity wrapped
/// from the line before (<see cref="Within"/>), read back no further than the line beginning that value, so only the lines
/// drawn are read, however many megabytes the scene holds; an edit has the lines after it drawn again as far as a value it
/// opened may reach.</summary>
public sealed class UnityAssetColours : IHighlighter, IDisposable
{
    /// <summary>How many lines back a line's quote is looked for, past any value Unity wraps.</summary>
    private const int Reach = 400;

    private readonly TextDocument document;

    public UnityAssetColours(TextDocument document)
    {
        this.document = document;
        document.Changed += OnChanged;
    }

    public event EventHandler? Changed;

    /// <summary>While <see cref="Changed"/> is raised, the lines after an edit a quoted value it opened or closed may reach.</summary>
    public TextRange? ChangedWithin { get; private set; }

    public IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot text, int start, int length)
    {
        List<SyntaxSpan> spans = [];
        int first = text.GetLineFromOffset(Math.Min(start, text.Length));
        int last = text.GetLineFromOffset(Math.Min(start + length, text.Length));
        Within within = WithinAt(text, first);
        for (int line = first; line <= last; line++)
        {
            LineSpan read = text.GetLine(line);
            within = Line(text.GetText(read.Start, read.Length), read.Start, spans, within);
        }
        return spans;
    }

    public void Dispose() => document.Changed -= OnChanged;

    /// <summary>An edit: the lines after it drawn again up to the next a value can't go on into.</summary>
    private void OnChanged(object? sender, DocumentChangedEventArgs e)
    {
        if (e.Edits.Count == 0)
        {
            return;
        }
        TextSnapshot text = e.After;
        (int reached, int to, int grown) = TextEdit.Reach(e.Edits);
        int from = text.GetLineFromOffset(Math.Clamp(reached, 0, text.Length));
        int line = text.GetLineFromOffset(Math.Clamp(to + grown, 0, text.Length)) + 1;
        for (int seen = 0; line < text.LineCount && seen < Reach && !Begins(text.GetLineText(line)); line++, seen++)
        {
        }
        ChangedWithin = TextRange.FromBounds(text.GetLineStart(from), line < text.LineCount ? text.GetLineStart(line) : text.Length);
        Changed?.Invoke(this, EventArgs.Empty);
        ChangedWithin = null;
    }

    /// <summary>What a line goes on with: a quoted value (by its quote) or a plain one (by its key's column) wrapped from the
    /// line before, or nothing.</summary>
    internal readonly record struct Within(char Quote, int Plain)
    {
        public static readonly Within Nothing = new('\0', -1);
    }

    /// <summary>What a line goes on with, read from the nearest line before it that begins afresh.</summary>
    internal static Within WithinAt(TextSnapshot text, int line)
    {
        int from = line - 1;
        for (int seen = 0; from > 0 && seen < Reach && !Begins(text.GetLineText(from)); from--, seen++)
        {
        }
        Within within = Within.Nothing;
        for (int at = Math.Max(0, from); at < line; at++)
        {
            within = Line(text.GetLineText(at), 0, null, within);
        }
        return within;
    }

    /// <summary>Whether a line begins afresh, inside no value of a line before: a header, a directive, or one at a
    /// property's indent or less, which a wrapped value's lines are always deeper than.</summary>
    private static bool Begins(string line) =>
        line.StartsWith("---", StringComparison.Ordinal) || line.StartsWith('%') || Past(line, 0) is int code && code <= 2 && code < line.Length;

    /// <summary>A line's spans at <paramref name="at"/> in the text, in order (none where <paramref name="spans"/> is null),
    /// given what it goes on with: what the next goes on with.</summary>
    internal static Within Line(string line, int at, List<SyntaxSpan>? spans, Within within)
    {
        // One rule for every way the lines are read: a line at a property's indent or less is no value's going on.
        if (within != Within.Nothing && Begins(line))
        {
            within = Within.Nothing;
        }
        int code = Past(line, 0);
        if (within.Quote != '\0')
        {
            int close = CloseOf(line, code, within.Quote);
            Quoted(line, code, close < 0 ? line.Length : close + 1, at, spans, within.Quote);
            if (close < 0)
            {
                return within;
            }
            Comment(line, close + 1, at, spans);
            return Within.Nothing;
        }
        if (within.Plain >= 0 && code > within.Plain && code < line.Length)
        {
            Plain(line, code, at, spans, TokenKind.String);
            return within;
        }
        if (line.StartsWith('%'))
        {
            Add(spans, at, line.Length, TokenKind.Preprocessor);
            return Within.Nothing;
        }
        if (line.StartsWith("--- ", StringComparison.Ordinal))
        {
            Header(line, at, spans);
            return Within.Nothing;
        }
        int from = code;
        if (from < line.Length && line[from] == '#')
        {
            Add(spans, at + from, line.Length - from, TokenKind.Comment);
            return Within.Nothing;
        }
        if (from < line.Length && line[from] == '-' && (from + 1 == line.Length || line[from + 1] == ' '))
        {
            Add(spans, at + from, 1, TokenKind.Punctuation);
            from = Past(line, from + 1);
        }
        int key = from;
        if (from < line.Length && line[from] is not ('{' or '[' or '\'' or '"') && KeyEnd(line, from) is int colon && colon > from)
        {
            Add(spans, at + from, colon - from, code == 0 ? TokenKind.Class : TokenKind.YamlKey);
            Add(spans, at + colon, 1, TokenKind.Punctuation);
            from = Past(line, colon + 1);
        }
        return Value(line, from, at, spans, key);
    }

    /// <summary>A value's spans from a place in a line whose key (or item) stands at <paramref name="column"/>, and what the
    /// next line goes on with.</summary>
    private static Within Value(string line, int from, int at, List<SyntaxSpan>? spans, int column)
    {
        if (from >= line.Length)
        {
            return Within.Nothing;
        }
        if (line[from] is '\'' or '"')
        {
            char quote = line[from];
            int close = CloseOf(line, from + 1, quote);
            Quoted(line, from, close < 0 ? line.Length : close + 1, at, spans, quote);
            if (close < 0)
            {
                return new Within(quote, -1);
            }
            Comment(line, close + 1, at, spans);
            return Within.Nothing;
        }
        if (line[from] is '{' or '[')
        {
            Flow(line, from, at, spans);
            return Within.Nothing;
        }
        return Plain(line, from, at, spans, null) ? new Within('\0', column) : Within.Nothing;
    }

    /// <summary>A plain value's span (of <paramref name="kind"/>, else as its text reads) and a comment after it: whether the
    /// value may go on onto the next line, which a comment ends.</summary>
    private static bool Plain(string line, int from, int at, List<SyntaxSpan>? spans, TokenKind? kind)
    {
        int comment = CommentAt(line, from);
        int end = comment < 0 ? line.Length : comment;
        while (end > from && line[end - 1] == ' ')
        {
            end--;
        }
        if (end > from)
        {
            Add(spans, at + from, end - from, kind ?? KindOf(line.AsSpan(from, end - from)));
        }
        if (comment >= 0)
        {
            Add(spans, at + comment, line.Length - comment, TokenKind.Comment);
        }
        return comment < 0;
    }

    /// <summary>A document's header, <c>--- !u!114 &amp;655319630 stripped</c>: its marks, its class's number, its object's id.</summary>
    private static void Header(string line, int at, List<SyntaxSpan>? spans)
    {
        Add(spans, at, 3, TokenKind.Punctuation);
        for (int from = Past(line, 3); from < line.Length; from = Past(line, from))
        {
            int end = line.IndexOf(' ', from) is >= 0 and int space ? space : line.Length;
            int number = line[from] == '&' ? from + 1 : line.AsSpan(from, end - from).StartsWith("!u!", StringComparison.Ordinal) ? from + 3 : from;
            if (number > from)
            {
                Add(spans, at + from, number - from, TokenKind.Keyword);
            }
            Add(spans, at + number, end - number, number > from ? TokenKind.Number : TokenKind.Keyword);
            from = end;
        }
    }

    /// <summary>A flow mapping's or sequence's parts (<c>{fileID: 11500000, guid: 17d3…, type: 3}</c>): its brackets and
    /// commas, its keys, and each value; a comment after it.</summary>
    private static void Flow(string line, int from, int at, List<SyntaxSpan>? spans)
    {
        for (int part = from; part < line.Length;)
        {
            if (line[part] is '{' or '}' or '[' or ']' or ',')
            {
                Add(spans, at + part, 1, TokenKind.Punctuation);
                part++;
                continue;
            }
            if (line[part] == ' ')
            {
                part++;
                continue;
            }
            if (line[part] == '#')
            {
                Add(spans, at + part, line.Length - part, TokenKind.Comment);
                return;
            }
            int end = line.IndexOfAny([',', '}', ']'], part) is >= 0 and int stop ? stop : line.Length;
            int colon = line.IndexOf(": ", part, end - part, StringComparison.Ordinal);
            if (colon > part)
            {
                Add(spans, at + part, colon - part, TokenKind.YamlKey);
                Add(spans, at + colon, 1, TokenKind.Punctuation);
                part = Past(line, colon + 1);
            }
            int trimmed = end;
            while (trimmed > part && line[trimmed - 1] == ' ')
            {
                trimmed--;
            }
            if (trimmed > part && line[part] is '\'' or '"')
            {
                Quoted(line, part, trimmed, at, spans, line[part]);
            }
            else if (trimmed > part)
            {
                Add(spans, at + part, trimmed - part, KindOf(line.AsSpan(part, trimmed - part)));
            }
            part = end;
        }
    }

    /// <summary>A quoted value's text from <paramref name="from"/> to <paramref name="end"/>, its escapes set apart: a double
    /// quote's backslash escapes, a single quote's doubled quote.</summary>
    private static void Quoted(string line, int from, int end, int at, List<SyntaxSpan>? spans, char quote)
    {
        int text = from;
        for (int place = from; place < end; place++)
        {
            int escape = quote == '"' && line[place] == '\\' && place + 1 < end ? EscapeLength(line, place, end)
                : quote == '\'' && line[place] == '\'' && place + 1 < end && line[place + 1] == '\'' && place > from ? 2
                : 0;
            if (escape == 0)
            {
                continue;
            }
            if (place > text)
            {
                Add(spans, at + text, place - text, TokenKind.String);
            }
            Add(spans, at + place, escape, TokenKind.StringEscape);
            place += escape - 1;
            text = place + 1;
        }
        if (end > text)
        {
            Add(spans, at + text, end - text, TokenKind.String);
        }
    }

    /// <summary>How long a double quote's escape at a backslash is: two, or a code's digits after it (<c>\x41</c>,
    /// <c>é</c>, <c>\U0001F600</c>).</summary>
    private static int EscapeLength(string line, int place, int end)
    {
        int digits = line[place + 1] switch { 'x' => 2, 'u' => 4, 'U' => 8, _ => 0 };
        return Math.Min(2 + digits, end - place);
    }

    /// <summary>Where a quoted value from a place closes: its quote, not doubled (single) or escaped (double); -1 where the
    /// line ends inside it.</summary>
    private static int CloseOf(string line, int from, char quote)
    {
        for (int place = from; place < line.Length; place++)
        {
            if (quote == '"' && line[place] == '\\')
            {
                place++;
            }
            else if (line[place] == quote)
            {
                if (quote == '\'' && place + 1 < line.Length && line[place + 1] == '\'')
                {
                    place++;
                    continue;
                }
                return place;
            }
        }
        return -1;
    }

    /// <summary>A comment after a value that ends at a place, past its spaces.</summary>
    private static void Comment(string line, int from, int at, List<SyntaxSpan>? spans)
    {
        int place = Past(line, from);
        if (place < line.Length && line[place] == '#')
        {
            Add(spans, at + place, line.Length - place, TokenKind.Comment);
        }
    }

    /// <summary>Where a plain value's comment begins (a <c>#</c> after a space); -1 for none.</summary>
    private static int CommentAt(string line, int from)
    {
        for (int place = line.IndexOf('#', from); place >= 0; place = line.IndexOf('#', place + 1))
        {
            if (place > from && line[place - 1] == ' ')
            {
                return place;
            }
        }
        return -1;
    }

    /// <summary>What a plain value is: true, false or null, drawn as YAML's grammar draws them, plain, so a value reads apart
    /// from its key in every theme; a number, a guid (32 hexadecimal digits, as Unity names an asset), or text.</summary>
    private static TokenKind KindOf(ReadOnlySpan<char> value) =>
        value is "true" or "false" or "null" or "~" ? TokenKind.Text
        : value.Length == 32 && !value.ContainsAnyExcept(Hexadecimal) ? Guid
        : double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _) ? TokenKind.Number
        : TokenKind.String;

    /// <summary>The role a guid is coloured in, apart from keys, text and numbers in every theme's shared tokens.</summary>
    public const TokenKind Guid = TokenKind.Event;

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

    private static void Add(List<SyntaxSpan>? spans, int at, int length, TokenKind kind) => spans?.Add(new SyntaxSpan(at, length, kind));
}
