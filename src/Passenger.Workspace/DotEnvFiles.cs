using System.Text;
using System.Text.RegularExpressions;

namespace Passenger.Workspace;

/// <summary>A .env file, whose variables Compose and the loaders a program calls (DotNetEnv and its like) read: each line
/// <c>NAME=value</c>, after an <c>export</c> or not, the value in quotes, over several lines too, or up to a <c> #</c>.
/// Read as <c>docker compose config</c> reads them.</summary>
public static partial class DotEnvFiles
{
    /// <summary>The endings of a .env kept in the repository to be copied, which nothing loads.</summary>
    private static readonly string[] Examples = [".example", ".sample", ".template", ".dist"];

    /// <summary>Whether a file is one by its name: .env, or one of an environment's (.env.local, .env.Development), never the
    /// example a repository keeps for people to copy.</summary>
    public static bool Is(string path)
    {
        string name = Path.GetFileName(path);
        return name.Equals(".env", StringComparison.Ordinal)
            || name.StartsWith(".env.", StringComparison.Ordinal) && !Examples.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The file's variables in its order, each where its name stands, as Compose reads them.</summary>
    public static IEnumerable<FileKey> Of(string? text) => Read(text).Select(v => v.Variable);

    /// <summary>What a loader may take for each variable's value, by its name, for what masks them in a program's words: as
    /// Compose reads it, as it is written, with each backslash of an escape taken out as others read one, each line of one
    /// written over several, as an output prints them one by one, and each line of the file read by itself.</summary>
    public static IEnumerable<(string Key, string Value)> Readings(string? text)
    {
        foreach ((FileKey variable, string written, _) in Read(text))
        {
            string[] readings = [variable.Value, written, Unescaped(written, unknown: false)];
            foreach (string reading in readings.Distinct(StringComparer.Ordinal))
            {
                yield return (variable.Key, reading);
                if (reading.Contains('\n', StringComparison.Ordinal))
                {
                    foreach (string line in reading.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        yield return (variable.Key, line);
                    }
                }
            }
        }
        foreach (Match line in Line().Matches(text ?? string.Empty))
        {
            yield return (line.Groups["name"].Value, Unquoted(line.Groups["value"].Value.Trim()));
        }
    }

    /// <summary>A file a tool makes anew (<paramref name="made"/>) over the one <paramref name="there"/>, which a person fills in: theirs as it
    /// is, with the variables it lacks after it, each with the comment over it. A value of the one there gives way only where
    /// it is blank, or stands as the tool last made it (<paramref name="before"/>, null where that isn't known).</summary>
    public static string Filled(string there, string made, string? before)
    {
        Dictionary<string, string> news = Values(made), was = Values(before);
        StringBuilder filled = new(there);
        HashSet<string> held = new(StringComparer.Ordinal);
        foreach ((FileKey variable, _, (int Start, int End) after) in Read(there).Reverse())
        {
            held.Add(variable.Key);
            string value = there[after.Start..after.End].Trim();
            if (news.TryGetValue(variable.Key, out string? now) && now != value && (value.Length == 0 || was.GetValueOrDefault(variable.Key) == value))
            {
                filled.Remove(after.Start, after.End - after.Start).Insert(after.Start, now);
            }
        }
        foreach ((FileKey variable, _, (int Start, int End) after) in Read(made))
        {
            if (held.Add(variable.Key))
            {
                int from = Over(made, variable.Start);
                filled.Append(filled.Length > 0 && filled[^1] != '\n' ? "\n" : string.Empty).Append(made, from, after.End - from).Append('\n');
            }
        }
        return filled.ToString();

        static Dictionary<string, string> Values(string? text)
        {
            Dictionary<string, string> values = new(StringComparer.Ordinal);
            foreach ((FileKey variable, _, (int Start, int End) after) in Read(text))
            {
                values[variable.Key] = text![after.Start..after.End].Trim();
            }
            return values;
        }

        // Where the comment right over a place's line begins, else the line.
        static int Over(string text, int at)
        {
            int line = text.LastIndexOf('\n', Math.Max(0, at - 1)) + 1;
            while (line > 0 && text.LastIndexOf('\n', Math.Max(0, line - 2)) + 1 is int above && above < line && text.AsSpan(above, line - above).TrimStart() is ['#', ..])
            {
                line = above;
            }
            return line;
        }
    }

    /// <summary>Each variable with its value as written, without the quotes round it: one in quotes up to the quote that
    /// closes it, on a later line too, whatever follows; any other, or one nothing closes, up to its line's end or a comment;
    /// and where all after its '=' stands.</summary>
    private static IEnumerable<(FileKey Variable, string Written, (int Start, int End) After)> Read(string? text)
    {
        text ??= string.Empty;
        int next = 0;
        while (Line().Match(text, next) is { Success: true } line)
        {
            Group name = line.Groups["name"], value = line.Groups["value"];
            int from = value.Index + (value.Length - value.Value.TrimStart().Length);
            int end = from < text.Length && text[from] is '"' or '\'' ? End(text, from) : 0;
            string written = end > 0 ? text[(from + 1)..end] : Unquoted(value.Value.Trim());
            string read = end == 0 ? written : text[from] is '"' ? Unescaped(written, unknown: true) : written.Replace("\\'", "'", StringComparison.Ordinal);
            next = end > 0 ? end + 1 : value.Index + value.Length;
            yield return (new FileKey(name.Value, name.Index, name.Index + name.Length, read), written, (value.Index, next));
        }
    }

    /// <summary>A value of one line: one in quotes without them, any other up to a comment.</summary>
    private static string Unquoted(string value)
    {
        if (value.Length > 1 && value[0] is '"' or '\'' && End(value, 0) is int end and > 0)
        {
            return value[1..end];
        }
        return value.IndexOf(" #", StringComparison.Ordinal) is int comment and >= 0 ? value[..comment].TrimEnd() : value;
    }

    /// <summary>A double-quoted value's escapes read, the backslash of one Compose doesn't know kept, as it keeps it, where
    /// <paramref name="unknown"/> says so.</summary>
    private static string Unescaped(string written, bool unknown)
    {
        if (!written.Contains('\\', StringComparison.Ordinal))
        {
            return written;
        }
        StringBuilder read = new(written.Length);
        for (int i = 0; i < written.Length; i++)
        {
            if (written[i] is not '\\' || i + 1 == written.Length)
            {
                read.Append(written[i]);
                continue;
            }
            char escaped = written[++i];
            char? known = escaped switch { 'n' => '\n', 'r' => '\r', 't' => '\t', 'a' => '\a', 'b' => '\b', 'f' => '\f', 'v' => '\v', '\\' or '"' or '$' => escaped, _ => null };
            read.Append(known is null && unknown ? "\\" : string.Empty).Append(known ?? escaped);
        }
        return read.ToString();
    }

    /// <summary>Where the quote at a place is closed, past the escaped ones; where nothing else closes a single one, the next on
    /// its line, escaped or not, as other loaders end it; 0 where nothing does.</summary>
    private static int End(string text, int quote)
    {
        for (int i = quote + 1; i < text.Length; i++)
        {
            if (text[i] == text[quote])
            {
                return i;
            }
            i += text[i] is '\\' ? 1 : 0;
        }
        int next = text[quote] is '\'' ? text.IndexOfAny(['\'', '\n'], quote + 1) : -1;
        return next > 0 && text[next] is '\'' ? next : 0;
    }

    [GeneratedRegex(@"^[ \t]*(?:export[ \t]+)?(?<name>[A-Za-z_][A-Za-z0-9_.\-]*)[ \t]*=(?<value>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex Line();
}
