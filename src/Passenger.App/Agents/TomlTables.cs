using System.Text;
using System.Text.Json;

namespace Passenger.App.Agents;

/// <summary>One table of a TOML file read as text where it stands (Codex's and Grok Build's
/// <c>[mcp_servers.passenger]</c>, a registry's login of Unity's): the table's lines with those of the tables under it, and a string or a list of strings
/// one of its keys holds. Only a table written under a header of its own is read; one written inline or by dotted keys is
/// said as <see cref="WrittenOtherwise"/>, so nothing is changed around an entry this does not read.</summary>
public static class TomlTables
{
    /// <summary>Where the table a path of keys names stands, from its header's line to its own last line, those of the tables and arrays under it
    /// with it: what stands above the next header (a comment, an empty line) is that one's. Null where the text has no such header.</summary>
    public static (int Start, int End)? Find(string text, params string[] path)
    {
        int? start = null;
        int next = text.Length;
        foreach ((int at, IReadOnlyList<string> keys, bool array) in Headers(text))
        {
            bool under = keys.Count >= path.Length && keys.Take(path.Length).SequenceEqual(path, StringComparer.Ordinal);
            if (start is null && under && keys.Count == path.Length && !array)
            {
                start = at;
            }
            else if (start is not null && !under)
            {
                next = at;
                break;
            }
        }
        return start is { } found ? (found, found + OwnLength(text[found..next])) : null;
    }

    /// <summary>How much of a table's text is its own, up to the last line that holds something.</summary>
    private static int OwnLength(string table)
    {
        int at = 0, own = 0;
        foreach (string line in Lines(table))
        {
            at = Math.Min(at + line.Length + 1, table.Length);
            own = line.Trim() is { Length: > 0 } said && said[0] != '#' ? at : own;
        }
        return own;
    }

    /// <summary>The tables whose headers stand one key under <paramref name="parent"/>, each that key with its lines, those of
    /// the tables under it too, in the text's order.</summary>
    public static IEnumerable<(string Key, string Table)> Under(string text, string parent) =>
        Headers(text).Where(header => !header.Array && header.Keys is [{ } first, _] && first == parent)
            .Select(header => (header.Keys[1], Find(text, parent, header.Keys[1]) is { } at ? text[at.Start..at.End] : string.Empty));

    /// <summary>Whether the text names the path's last key under its parent in a form <see cref="Find"/> does not read: a
    /// key of the parent's own table (an inline table), or dotted keys at the text's top.</summary>
    public static bool WrittenOtherwise(string text, params string[] path)
    {
        string name = path[^1];
        if (Find(text, path[..^1]) is { } parent
            && Lines(text[parent.Start..parent.End]).TakeWhile((line, index) => index == 0 || !line.TrimStart().StartsWith('['))
                .Any(line => KeysBefore(line, '=') is [{ } first, ..] && first == name))
        {
            return true;
        }
        return Lines(text).TakeWhile(line => !line.TrimStart().StartsWith('['))
            .Any(line => KeysBefore(line, '=') is { Count: > 0 } keys && keys.Count > path.Length - 1 && keys.Take(path.Length).SequenceEqual(path, StringComparer.Ordinal));
    }

    /// <summary>The string a key of the table holds, a basic string's escapes read; null where it holds none.</summary>
    public static string? Text(string table, string key) =>
        ValueOf(table, key) is { } value && Strings(value) is [{ } only] && value.TrimStart()[0] is '"' or '\'' ? only : null;

    /// <summary>The strings a key of the table holds in a list, which may run over lines; null where it holds no list.</summary>
    public static IReadOnlyList<string>? Texts(string table, string key) =>
        ValueOf(table, key) is { } value && value.TrimStart().StartsWith('[') ? Strings(value) : null;

    /// <summary>A table's lines with the strings of a key's list as <paramref name="changed"/> says, each where it stands (none: taken
    /// out with its comma), and <paramref name="added"/> after its last; everything else as it was.</summary>
    public static string WithTexts(string table, string key, IReadOnlyDictionary<string, string?> changed, IReadOnlyList<string> added)
    {
        if (Held(table, key) is not (int from, string value))
        {
            return table;
        }
        StringBuilder made = new();
        int kept = 0;
        int last = -1;
        foreach ((int start, int end, string text) in Spans(value))
        {
            if (!changed.TryGetValue(text, out string? now))
            {
                last = made.Length + end - kept;
                continue;
            }
            made.Append(value, kept, start - kept);
            kept = end;
            if (now is not null)
            {
                made.Append(Quoted(now));
                last = made.Length;
                continue;
            }
            // The comma after it goes with it, and the space up to the next; of the last, the one before stays, as TOML lets it.
            int comma = end;
            while (comma < value.Length && value[comma] is ' ' or '\t')
            {
                comma++;
            }
            if (comma < value.Length && value[comma] == ',')
            {
                kept = comma + 1;
                while (kept < value.Length && value[kept] is ' ' or '\t')
                {
                    kept++;
                }
            }
        }
        made.Append(value, kept, value.Length - kept);
        if (added.Count > 0 && last >= 0)
        {
            made.Insert(last, string.Concat(added.Select(text => $", {Quoted(text)}")));
        }
        return table[..from] + made + table[(from + value.Length)..];

        static string Quoted(string text) => JsonSerializer.Serialize(text, JsonSerializerOptions.Web);
    }

    /// <summary>What follows a key's <c>=</c> in the table's own lines, before any table under it: to its line's end, or
    /// to the closing bracket of a list.</summary>
    private static string? ValueOf(string table, string key) => Held(table, key)?.Value;

    /// <summary>As <see cref="ValueOf"/>, with where it begins.</summary>
    private static (int At, string Value)? Held(string table, string key)
    {
        string[] lines = [.. Lines(table)];
        int start = lines[0].Length + 1;
        for (int i = 1; i < lines.Length && !lines[i].TrimStart().StartsWith('['); i++)
        {
            if (KeysBefore(lines[i], '=') is [{ } only] && only == key)
            {
                int after = lines[i].IndexOf('=') + 1;
                string value = lines[i][after..];
                for (int more = i + 1; value.TrimStart().StartsWith('[') && !Closed(value) && more < lines.Length; more++)
                {
                    value += "\n" + lines[more];
                }
                return (start + after, value);
            }
            start += lines[i].Length + 1;
        }
        return null;
    }

    /// <summary>Whether a list's text has reached its closing bracket, brackets inside strings passed over.</summary>
    private static bool Closed(string list)
    {
        int depth = 0;
        for (int i = 0; i < list.Length; i++)
        {
            char c = list[i];
            if (c is '"' or '\'')
            {
                i = StringEnd(list, i);
            }
            else if (c == '#')
            {
                i = list.IndexOf('\n', i) is int end and >= 0 ? end : list.Length;
            }
            else if (c == '[')
            {
                depth++;
            }
            else if (c == ']' && --depth == 0)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Every string of a value's text, in turn: basic ones with their escapes read, literal ones as written.</summary>
    private static List<string> Strings(string value) => [.. Spans(value).Select(text => text.Text)];

    /// <summary>As <see cref="Strings"/>, each with where it stands, its quotes too.</summary>
    private static List<(int Start, int End, string Text)> Spans(string value)
    {
        List<(int, int, string)> found = [];
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (c == '#')
            {
                i = value.IndexOf('\n', i) is int end and >= 0 ? end : value.Length;
            }
            else if (c is '"' or '\'')
            {
                int end = StringEnd(value, i);
                string written = value[i..Math.Min(end + 1, value.Length)];
                found.Add((i, i + written.Length, c == '\'' ? written.Trim('\'') : Unescaped(written)));
                i = end;
            }
        }
        return found;
    }

    /// <summary>The index of the quote that closes the string opening at <paramref name="start"/>, or the text's end.</summary>
    private static int StringEnd(string text, int start)
    {
        char quote = text[start];
        for (int i = start + 1; i < text.Length; i++)
        {
            if (quote == '"' && text[i] == '\\')
            {
                i++;
            }
            else if (text[i] == quote)
            {
                return i;
            }
        }
        return text.Length;
    }

    /// <summary>A basic string's value, its escapes those JSON writes; the text between its quotes where it reads as none.</summary>
    private static string Unescaped(string quoted)
    {
        try
        {
            return JsonSerializer.Deserialize<string>(quoted) ?? string.Empty;
        }
        catch (JsonException)
        {
            return quoted.Trim('"');
        }
    }

    /// <summary>Each table header of the text with where its line starts, and whether it is one of an array of tables.</summary>
    private static IEnumerable<(int At, IReadOnlyList<string> Keys, bool Array)> Headers(string text)
    {
        int at = 0;
        foreach (string line in Lines(text))
        {
            string trimmed = line.Trim();
            bool array = trimmed.StartsWith("[[", StringComparison.Ordinal);
            if (trimmed.StartsWith('[') && trimmed.IndexOf(']') is int close and > 0)
            {
                yield return (at, Keys(trimmed[(array ? 2 : 1)..close]), array);
            }
            at += line.Length + 1;
        }
    }

    /// <summary>The dotted keys a line writes before <paramref name="end"/>; none where the line is a comment, a header
    /// or has no such character.</summary>
    private static IReadOnlyList<string> KeysBefore(string line, char end)
    {
        string trimmed = line.TrimStart();
        return trimmed.Length == 0 || trimmed[0] is '#' or '[' || trimmed.IndexOf(end) is not (int at and > 0) ? [] : Keys(trimmed[..at]);
    }

    /// <summary>Dotted keys apart, each bare or in quotes.</summary>
    private static List<string> Keys(string dotted)
    {
        List<string> keys = [];
        int from = 0;
        for (int i = 0; i <= dotted.Length; i++)
        {
            if (i < dotted.Length && dotted[i] is '"' or '\'')
            {
                i = StringEnd(dotted, i);
            }
            else if (i == dotted.Length || dotted[i] == '.')
            {
                keys.Add(dotted[from..Math.Min(i, dotted.Length)].Trim().Trim('"', '\''));
                from = i + 1;
            }
        }
        return keys;
    }

    /// <summary>The text's lines without their breaks; a line's start is the one before's plus its length and one, so a
    /// text of CRLF keeps each line's carriage return.</summary>
    private static IEnumerable<string> Lines(string text) => text.Split('\n');
}
