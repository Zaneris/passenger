using System.Globalization;
using System.Text;

namespace Passenger.Text;

/// <summary>What a JSON value is, as a member of an object or an array holds it.</summary>
public enum JsonKind
{
    Object,
    Array,
    String,
    Number,
    Boolean,
    Null,
}

/// <summary>A member of a JSON object or array, named as a JSON language server names it (a property by its key, an item
/// by its index): where it begins (its key, or an item's value), what its value is, the value's words where it is a
/// scalar or an empty object or array ("{}", "[]"), where it ends (-1 where it was not read so far), and whether its
/// value holds members.</summary>
public readonly record struct JsonMember(string Name, JsonKind Kind, int Start, string? Detail, int End, bool HoldsMembers);

/// <summary>Where a place is among a JSON file's members, read from its own tokens alone, comments as JSON with comments
/// writes them passed over: the members holding the place, outermost first, read in one pass from the file's start to
/// it (<see cref="At"/>), and an object's or an array's own members, read as they are asked for (<see cref="In"/>). It
/// makes nothing of a member it passes over, so a place costs the length of the text before it, whatever it holds.</summary>
public static class JsonPath
{
    /// <summary>The members holding a place, outermost first; none where it is outside the file's top object or array.</summary>
    public static IReadOnlyList<JsonMember> At(TextSnapshot text, int offset)
    {
        Scanner scanner = new();
        int place = Math.Clamp(offset, 0, text.Length);
        text.VisitChunks(0, place, chunk => scanner.Read(chunk.Span));
        // A member beginning at the place is the place's, as a server's symbol holds its first character.
        if (place < text.Length)
        {
            scanner.Peek(text[place], place);
        }
        List<JsonMember> path = [];
        foreach (Frame frame in scanner.Open)
        {
            if (frame.MemberStart < 0)
            {
                break;
            }
            string name = frame.IsArray ? frame.Index.ToString(CultureInfo.InvariantCulture)
                : Key(text, frame.MemberStart, frame.KeyEnd);
            int value = frame.ValueStart >= 0 ? frame.ValueStart : ValueAfter(text, frame.MemberStart, frame.IsArray);
            JsonKind kind = KindOf(value < text.Length && value >= 0 ? text[value] : '\0');
            path.Add(new JsonMember(name, kind, frame.MemberStart, null, -1, kind is JsonKind.Object or JsonKind.Array && Holds(text, value)));
        }
        return path;
    }

    /// <summary>The members of the object or array a member's value is (<paramref name="member"/> its start, as
    /// <see cref="JsonMember.Start"/> gives it), or of the file's top one for null; none for a scalar.</summary>
    public static IReadOnlyList<JsonMember> In(TextSnapshot text, int? member)
    {
        int container = member is { } start ? ValueAfter(text, start, IsItem(text, start)) : Skipped(text, 0);
        List<JsonMember> members = [];
        if (container < 0 || container >= text.Length || text[container] is not ('{' or '['))
        {
            return members;
        }
        Scanner scanner = new() { Watched = members, Text = text };
        text.VisitChunks(container, text.Length - container, chunk => scanner.Read(chunk.Span, container));
        return members;
    }

    /// <summary>Whether the file's top value is an object or array holding anything.</summary>
    public static bool TopHolds(TextSnapshot text)
    {
        int top = Skipped(text, 0);
        return top < text.Length && text[top] is '{' or '[' && Holds(text, top);
    }

    /// <summary>What a value is by its first character.</summary>
    private static JsonKind KindOf(char first) => first switch
    {
        '{' => JsonKind.Object,
        '[' => JsonKind.Array,
        '"' => JsonKind.String,
        't' or 'f' => JsonKind.Boolean,
        'n' => JsonKind.Null,
        _ => JsonKind.Number,
    };

    /// <summary>Whether a member beginning at <paramref name="start"/> is an array's item: anything but a string a colon follows.</summary>
    private static bool IsItem(TextSnapshot text, int start)
    {
        if (start >= text.Length || text[start] != '"')
        {
            return true;
        }
        int after = Skipped(text, StringEnd(text, start));
        return after >= text.Length || text[after] != ':';
    }

    /// <summary>Where a member's value begins: an item's at its start, a property's past its key and colon.</summary>
    private static int ValueAfter(TextSnapshot text, int start, bool isItem)
    {
        if (isItem)
        {
            return start;
        }
        int at = StringEnd(text, start);
        at = Skipped(text, at);
        return at < text.Length && text[at] == ':' ? Skipped(text, at + 1) : at;
    }

    /// <summary>Whether an object or array holds anything, by what follows its bracket.</summary>
    private static bool Holds(TextSnapshot text, int value)
    {
        int next = Skipped(text, value + 1);
        return next < text.Length && text[next] is not ('}' or ']');
    }

    /// <summary>The first place from <paramref name="at"/> that is no white space or comment.</summary>
    private static int Skipped(TextSnapshot text, int at)
    {
        while (at < text.Length)
        {
            char c = text[at];
            if (char.IsWhiteSpace(c))
            {
                at++;
            }
            else if (c == '/' && at + 1 < text.Length && text[at + 1] == '/')
            {
                while (at < text.Length && text[at] != '\n')
                {
                    at++;
                }
            }
            else if (c == '/' && at + 1 < text.Length && text[at + 1] == '*')
            {
                at += 2;
                while (at + 1 < text.Length && !(text[at] == '*' && text[at + 1] == '/'))
                {
                    at++;
                }
                at += 2;
            }
            else
            {
                return at;
            }
        }
        return at;
    }

    /// <summary>Where a string beginning at <paramref name="start"/> ends, past its closing quote.</summary>
    private static int StringEnd(TextSnapshot text, int start)
    {
        int at = start + 1;
        while (at < text.Length && text[at] != '"' && text[at] != '\n')
        {
            at += text[at] == '\\' ? 2 : 1;
        }
        return Math.Min(at + 1, text.Length);
    }

    /// <summary>A key as a JSON server names its property: its value, a line break as ↵, quoted where it is blank.</summary>
    private static string Key(TextSnapshot text, int start, int end) =>
        Named(Unescaped(text.GetText(start + 1, Math.Max(0, (end < 0 ? StringEnd(text, start) : end) - start - 2))));

    private static string Named(string key)
    {
        string name = key.Replace('\n', '↵');
        return name.Trim().Length > 0 ? name : $"\"{name}\"";
    }

    /// <summary>A JSON string's text with its escapes read.</summary>
    private static string Unescaped(string written)
    {
        if (!written.Contains('\\', StringComparison.Ordinal))
        {
            return written;
        }
        StringBuilder read = new(written.Length);
        for (int i = 0; i < written.Length; i++)
        {
            if (written[i] != '\\' || i + 1 == written.Length)
            {
                read.Append(written[i]);
                continue;
            }
            char escaped = written[++i];
            if (escaped == 'u' && i + 4 < written.Length && int.TryParse(written.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
            {
                read.Append((char)code);
                i += 4;
                continue;
            }
            read.Append(escaped switch { 'n' => '\n', 't' => '\t', 'r' => '\r', 'b' => '\b', 'f' => '\f', _ => escaped });
        }
        return read.ToString();
    }

    /// <summary>An object or array open where a read stands: its member so far (its start, -1 before one begins), a
    /// property's key's end, its value's start (-1 before it), and an array's item's index.</summary>
    private struct Frame(bool isArray)
    {
        public readonly bool IsArray = isArray;
        public int MemberStart = -1;
        public int KeyEnd = -1;
        public int ValueStart = -1;
        public bool Colon;
        public int Index;

        /// <summary>Its member ended at a comma: the next begins afresh, an item one further on.</summary>
        public void Next()
        {
            Index += IsArray ? 1 : 0;
            (MemberStart, KeyEnd, ValueStart, Colon) = (-1, -1, -1, false);
        }
    }

    /// <summary>JSON's tokens read a piece of text at a time, as a rope gives it: strings (a property's key among them),
    /// comments, brackets, colons and commas, with the objects and arrays open where it stands. Given members to watch, it
    /// lists those of the one it began at instead, and stops reading once that one closes.</summary>
    private sealed class Scanner
    {
        /// <summary>The objects and arrays open, outermost first, kept as values: opening one makes nothing.</summary>
        private Frame[] frames = new Frame[16];
        private int depth;
        public List<JsonMember>? Watched;
        public TextSnapshot? Text;
        private int read;
        private bool inString;
        private bool escaped;
        private bool lineComment;
        private bool blockComment;
        private bool slash;
        private bool star;
        private bool done;

        /// <summary>The objects and arrays open where the read stands, outermost first.</summary>
        public ReadOnlySpan<Frame> Open => frames.AsSpan(0, depth);

        /// <summary>A token beginning at the place the read stopped before, where it stands outside a string or comment.</summary>
        public void Peek(char c, int at)
        {
            if (!inString && !lineComment && !blockComment && !slash && !char.IsWhiteSpace(c) && c is not (',' or ':' or '}' or ']' or '/'))
            {
                Begin(at);
            }
        }

        private ref Frame Top => ref frames[depth - 1];

        /// <summary>The next piece of the text, from the file's start.</summary>
        public void Read(ReadOnlySpan<char> chunk) => Read(chunk, 0);

        /// <summary>The next piece of the text, <paramref name="from"/> the place reading began at.</summary>
        public void Read(ReadOnlySpan<char> chunk, int from)
        {
            foreach (char c in chunk)
            {
                if (done)
                {
                    return;
                }
                Take(c, from + read);
                read++;
            }
        }

        private void Take(char c, int at)
        {
            if (lineComment)
            {
                lineComment = c != '\n';
                return;
            }
            if (blockComment)
            {
                blockComment = !(star && c == '/');
                star = c == '*';
                return;
            }
            if (inString)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (c == '\\')
                {
                    escaped = true;
                }
                else if (c is '"' or '\n')
                {
                    inString = false;
                    if (depth > 0 && Top is { IsArray: false, ValueStart: < 0, KeyEnd: < 0, MemberStart: >= 0 })
                    {
                        Top.KeyEnd = at + 1;
                    }
                }
                return;
            }
            if (slash)
            {
                slash = false;
                if (c == '/')
                {
                    lineComment = true;
                    return;
                }
                if (c == '*')
                {
                    blockComment = true;
                    star = false;
                    return;
                }
            }
            switch (c)
            {
                case '/':
                    slash = true;
                    break;
                case '"':
                    Begin(at);
                    inString = true;
                    break;
                case '{' or '[':
                    Begin(at);
                    if (depth == frames.Length)
                    {
                        Array.Resize(ref frames, depth * 2);
                    }
                    frames[depth++] = new Frame(c == '[');
                    break;
                case '}' or ']':
                    if (Watched is not null && depth == 1)
                    {
                        // The watched object or array closes, and its last member with it.
                        Ended(at);
                        done = true;
                        return;
                    }
                    depth = Math.Max(0, depth - 1);
                    if (Watched is not null && depth == 1)
                    {
                        Ended(at + 1);
                    }
                    break;
                case ':':
                    if (depth > 0)
                    {
                        Top.Colon = true;
                    }
                    break;
                case ',':
                    if (depth > 0)
                    {
                        if (Watched is not null && depth == 1)
                        {
                            Ended(at);
                        }
                        Top.Next();
                    }
                    break;
                default:
                    if (!char.IsWhiteSpace(c))
                    {
                        Begin(at);
                    }
                    break;
            }
        }

        /// <summary>A token begins: an item's value, a property's key, or its value once its colon came.</summary>
        private void Begin(int at)
        {
            if (depth == 0)
            {
                return;
            }
            ref Frame frame = ref Top;
            if (frame.MemberStart < 0)
            {
                frame.MemberStart = at;
                frame.ValueStart = frame.IsArray ? at : -1;
            }
            else if (!frame.IsArray && frame.Colon && frame.ValueStart < 0)
            {
                frame.ValueStart = at;
            }
        }

        /// <summary>The watched container's member read so far ends at <paramref name="end"/>: listed with its name, kind and words.</summary>
        private void Ended(int end)
        {
            ref Frame frame = ref frames[0];
            if (Watched is null || Text is null || frame.MemberStart < 0 || frame.ValueStart < 0)
            {
                return;
            }
            string name = frame.IsArray ? frame.Index.ToString(CultureInfo.InvariantCulture) : Key(Text, frame.MemberStart, frame.KeyEnd);
            JsonKind kind = KindOf(Text[frame.ValueStart]);
            bool holds = kind is JsonKind.Object or JsonKind.Array && Holds(Text, frame.ValueStart);
            string? detail = kind switch
            {
                JsonKind.Object => holds ? null : "{}",
                JsonKind.Array => holds ? null : "[]",
                JsonKind.String => Unescaped(Text.GetText(frame.ValueStart + 1, Math.Max(0, StringEnd(Text, frame.ValueStart) - frame.ValueStart - 2))),
                _ => Text.GetText(frame.ValueStart, Trimmed(Text, frame.ValueStart, end) - frame.ValueStart),
            };
            Watched.Add(new JsonMember(name, kind, frame.MemberStart, detail, end, holds));
            (frame.MemberStart, frame.KeyEnd, frame.ValueStart) = (-1, -1, -1);
        }

        /// <summary>Where a scalar ends before what follows it (white space, a comment).</summary>
        private static int Trimmed(TextSnapshot text, int start, int end)
        {
            int at = start;
            while (at < end && !char.IsWhiteSpace(text[at]) && text[at] is not (',' or '}' or ']' or '/'))
            {
                at++;
            }
            return at;
        }
    }
}
