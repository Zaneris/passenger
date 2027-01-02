using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Passenger.WindowsForms.Build;

/// <summary>What a .sql script says, as far as a build is to know: the databases it makes, how many rows it puts in, and whether it names a
/// password or makes a login, which its author may not want to hand to others.</summary>
internal sealed partial record ScriptText(IReadOnlyList<string> Made, int Rows, bool HasPassword, bool HasLogin)
{
    /// <summary>A script longer than this isn't looked into: it holds data, and a build is not to wait for it.</summary>
    public const long Longest = 50_000_000;

    /// <summary>What a script holds that is more than tables, in words; empty for nothing.</summary>
    public string Holds
    {
        get
        {
            string[] all = [.. Rows == 0 ? [] : (string[])[Rows == 1 ? "1 row" : $"{Rows.ToString(CultureInfo.InvariantCulture)} rows"], .. HasLogin ? (string[])["a login"] : [], .. HasPassword ? (string[])["the word password"] : []];
            return all.Length == 0 ? string.Empty : $" (it holds {string.Join(" and ", all)})";
        }
    }

    /// <summary>Reads a script; null for one that is too long, or can't be read.</summary>
    public static ScriptText? Read(FileInfo file)
    {
        try
        {
            // In UTF-8, or whichever its first bytes tell: the words looked for are the same in every Western letters.
            return file.Length > Longest ? null : Of(File.ReadAllText(file.FullName));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static ScriptText Of(string script)
    {
        (string bare, List<string> names) = Bare(script);
        int rows = 0;
        foreach (Match values in Values().Matches(bare))
        {
            rows += Groups(bare, values.Index + values.Length);
        }
        IEnumerable<string> made = CreateDatabase().Matches(bare).Select(each => each.Groups["name"] is { Success: true } plain ? plain.Value : names[int.Parse(each.Groups["at"].Value, CultureInfo.InvariantCulture)]);
        return new ScriptText([.. made.Distinct(StringComparer.OrdinalIgnoreCase)], rows, Password().IsMatch(bare) || names.Exists(Password().IsMatch), CreateLogin().IsMatch(bare));
    }

    /// <summary>A script without its comments and what its texts say, and the names written in brackets or double quotes, of which it has only
    /// the place among them ([0], [1]): one may hold any character, an apostrophe or a bracket too.</summary>
    private static (string Text, List<string> Names) Bare(string script)
    {
        StringBuilder bare = new(script.Length);
        List<string> names = [];
        Dictionary<string, int> places = new(StringComparer.Ordinal);
        for (int at = 0; at < script.Length; at++)
        {
            char letter = script[at], next = at + 1 < script.Length ? script[at + 1] : '\0';
            if (letter == '-' && next == '-')
            {
                at = script.IndexOf('\n', at) is >= 0 and var end ? end : script.Length;
                bare.Append('\n');
            }
            else if (letter == '/' && next == '*')
            {
                int depth = 1;
                for (at += 2; at < script.Length && depth > 0; at++)
                {
                    int by = script[at] == '/' && at + 1 < script.Length && script[at + 1] == '*' ? 1 : script[at] == '*' && at + 1 < script.Length && script[at + 1] == '/' ? -1 : 0;
                    depth += by;
                    at += by == 0 ? 0 : 1;
                }
                at--;
                bare.Append(' ');
            }
            else if (letter is '\'' or '[' or '"')
            {
                char end = letter == '[' ? ']' : letter;
                int from = at + 1;
                for (at++; at < script.Length && (script[at] != end || at + 1 < script.Length && script[at + 1] == end); at++)
                {
                    at += script[at] == end ? 1 : 0;
                }
                if (letter == '\'')
                {
                    bare.Append("''");
                    continue;
                }
                string name = script[from..Math.Min(at, script.Length)].Replace($"{end}{end}", $"{end}", StringComparison.Ordinal);
                if (places.TryAdd(name, names.Count))
                {
                    names.Add(name);
                }
                bare.Append(CultureInfo.InvariantCulture, $"[{places[name]}]");
            }
            else
            {
                bare.Append(letter);
            }
        }
        return (bare.ToString(), names);
    }

    /// <summary>How many groups in brackets stand one after another from a place on.</summary>
    private static int Groups(string bare, int at)
    {
        int groups = 0, depth = 0;
        for (; at < bare.Length; at++)
        {
            char letter = bare[at];
            if (letter == '(')
            {
                groups += depth++ == 0 ? 1 : 0;
            }
            else if (letter == ')')
            {
                depth--;
            }
            else if (depth == 0 && letter != ',' && !char.IsWhiteSpace(letter))
            {
                break;
            }
        }
        return groups;
    }

    [GeneratedRegex(@"\bcreate\s+database(?:\s*\[(?<at>[0-9]+)\]|\s+(?!scoped\b)(?<name>[\w@#$]+))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateDatabase();

    [GeneratedRegex(@"\bvalues\s*(?=\()", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Values();

    [GeneratedRegex(@"password", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Password();

    [GeneratedRegex(@"\bcreate\s+login\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateLogin();
}
