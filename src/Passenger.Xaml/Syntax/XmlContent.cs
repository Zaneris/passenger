using System.Text;

namespace Passenger.Xaml.Syntax;

/// <summary>What an XML text holds beside its layout: each tag's name and attributes (each name, and value with its quotes,
/// in order), its comments, CDATA, processing instructions and declarations, and its text, all as written; and where
/// whitespace alone stands between markup inside the root, every character of it under <c>xml:space="preserve"</c>. Read
/// in a pass of its own, apart from <see cref="XmlTree"/>'s, so a layout made from that reader's tree is held to what the
/// text says rather than to what that reader took it to say.</summary>
public static class XmlContent
{
    /// <summary>Where in <paramref name="was"/> what it holds first differs from what <paramref name="now"/> holds: the
    /// offset of the piece that differs, or where either stops reading; null where they hold the same.</summary>
    public static int? FirstChange(string was, string now)
    {
        List<Piece> before = Read(was);
        List<Piece> after = Read(now);
        for (int i = 0; ; i++)
        {
            if (i == before.Count || i == after.Count)
            {
                return before.Count == after.Count ? null : i < before.Count ? before[i].Start : was.Length;
            }
            if (before[i].Kind == Kind.Unread || before[i].Kind != after[i].Kind || before[i].Key != after[i].Key)
            {
                return before[i].Start;
            }
        }
    }

    private enum Kind
    {
        Tag,
        Markup,
        Text,
        Space,
        Unread,
    }

    /// <summary>One piece of the text where it starts, and what it holds as it is compared: a tag's names and values, the
    /// text of markup or text as written, nothing for whitespace whose presence alone counts.</summary>
    private readonly record struct Piece(Kind Kind, int Start, string Key);

    /// <summary>The text's pieces in order, whitespace alone outside the root passed over; the last one Unread where a
    /// piece does not read.</summary>
    private static List<Piece> Read(string text)
    {
        List<Piece> pieces = [];
        // Whether each open element keeps its whitespace, innermost last.
        List<bool> preserving = [];
        int at = 0;
        while (at < text.Length)
        {
            if (text[at] != '<')
            {
                int lt = text.IndexOf('<', at);
                int end = lt < 0 ? text.Length : lt;
                string run = text[at..end];
                bool blank = run.AsSpan().TrimStart(Blanks).IsEmpty;
                if (!blank || preserving.Count > 0)
                {
                    pieces.Add(blank && !preserving[^1] ? new Piece(Kind.Space, at, string.Empty) : new Piece(Kind.Text, at, run));
                }
                at = end;
                continue;
            }
            int next = Starts(text, at, "<!--") ? Closed(text, at, "<!--", "-->")
                : Starts(text, at, "<![CDATA[") ? Closed(text, at, "<![CDATA[", "]]>")
                : Starts(text, at, "<?") ? Closed(text, at, "<?", "?>")
                : Starts(text, at, "<!") ? DeclarationEnd(text, at)
                : Tagged;
            ReadTag? tag = next == Tagged ? Tag(text, at, out next) : null;
            if (next < 0)
            {
                pieces.Add(new Piece(Kind.Unread, at, string.Empty));
                return pieces;
            }
            if (tag is not null)
            {
                Follow(preserving, tag);
            }
            pieces.Add(tag is null ? new Piece(Kind.Markup, at, text[at..next]) : new Piece(Kind.Tag, at, tag.Key));
            at = next;
        }
        return pieces;
    }

    /// <summary>The characters XML takes for whitespace.</summary>
    private static ReadOnlySpan<char> Blanks => " \t\r\n";

    private static bool Starts(string text, int at, string what) => string.CompareOrdinal(text, at, what, 0, what.Length) == 0;

    /// <summary>What <see cref="Read"/>'s next end is while the markup at hand is a tag, not yet read.</summary>
    private const int Tagged = int.MinValue;

    /// <summary>Where markup opened at <paramref name="at"/> by <paramref name="open"/> ends, just past its
    /// <paramref name="close"/>; -1 where it is not closed.</summary>
    private static int Closed(string text, int at, string open, string close)
    {
        int found = text.IndexOf(close, at + open.Length, StringComparison.Ordinal);
        return found < 0 ? -1 : found + close.Length;
    }

    /// <summary>Where a declaration ends, past its '&gt;' outside quotes, an internal subset's brackets and its comments;
    /// -1 where it does not.</summary>
    private static int DeclarationEnd(string text, int at)
    {
        int depth = 0;
        char quote = '\0';
        for (int i = at + 2; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                quote = c == quote ? '\0' : quote;
            }
            else if (c is '"' or '\'')
            {
                quote = c;
            }
            else if (depth > 0 && Starts(text, i, "<!--"))
            {
                int closed = Closed(text, i, "<!--", "-->");
                if (closed < 0)
                {
                    return -1;
                }
                i = closed - 1;
            }
            else if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                depth--;
            }
            else if (c == '>' && depth <= 0)
            {
                return i + 1;
            }
        }
        return -1;
    }

    /// <summary>A start, empty or end tag read at <paramref name="at"/>: what it holds, the value of its <c>xml:space</c>,
    /// and which it is, <paramref name="end"/> just past it; null, and -1, where it does not read as one.</summary>
    private static ReadTag? Tag(string text, int at, out int end)
    {
        end = -1;
        bool closing = at + 1 < text.Length && text[at + 1] == '/';
        int i = at + (closing ? 2 : 1);
        string name = Name(text, ref i);
        if (name.Length == 0)
        {
            return null;
        }
        StringBuilder key = new(closing ? "</" : "<");
        key.Append(name);
        string? space = null;
        while (true)
        {
            i = Skipped(text, i);
            if (i >= text.Length)
            {
                return null;
            }
            if (text[i] == '>' || (!closing && Starts(text, i, "/>")))
            {
                bool empty = text[i] == '/';
                end = i + (empty ? 2 : 1);
                key.Append(empty ? "/>" : ">");
                return new ReadTag(key.ToString(), closing ? TagKind.End : empty ? TagKind.Empty : TagKind.Start, space);
            }
            string attribute = closing ? string.Empty : Name(text, ref i);
            if (attribute.Length == 0)
            {
                return null;
            }
            i = Skipped(text, i);
            if (i >= text.Length || text[i] != '=')
            {
                return null;
            }
            i = Skipped(text, i + 1);
            if (i >= text.Length || text[i] is not ('"' or '\''))
            {
                return null;
            }
            int close = text.IndexOf(text[i], i + 1);
            if (close < 0)
            {
                return null;
            }
            key.Append(' ').Append(attribute).Append('=').Append(text, i, close - i + 1);
            if (attribute == "xml:space")
            {
                space = text[(i + 1)..close];
            }
            i = close + 1;
        }
    }

    private enum TagKind
    {
        Start,
        Empty,
        End,
    }

    private sealed record ReadTag(string Key, TagKind Kind, string? Space);

    /// <summary>An element's start keeps whitespace where its <c>xml:space</c> is <c>preserve</c>, and as the element it is
    /// in does where it has none; its end takes that back.</summary>
    private static void Follow(List<bool> preserving, ReadTag tag)
    {
        if (tag.Kind == TagKind.Start)
        {
            preserving.Add(tag.Space is { } space ? space.Trim() == "preserve" : preserving.Count > 0 && preserving[^1]);
        }
        else if (tag.Kind == TagKind.End && preserving.Count > 0)
        {
            preserving.RemoveAt(preserving.Count - 1);
        }
    }

    /// <summary>A name read from <paramref name="i"/>, up to whitespace or what ends a name in a tag.</summary>
    private static string Name(string text, ref int i)
    {
        int start = i;
        while (i < text.Length && !Blanks.Contains(text[i]) && text[i] is not ('=' or '/' or '>' or '<' or '"' or '\''))
        {
            i++;
        }
        return text[start..i];
    }

    private static int Skipped(string text, int i)
    {
        while (i < text.Length && Blanks.Contains(text[i]))
        {
            i++;
        }
        return i;
    }
}
