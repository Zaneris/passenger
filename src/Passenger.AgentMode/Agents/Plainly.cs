namespace Passenger.AgentMode.Agents;

/// <summary>An agent's words as one plain line: Markdown's marks taken out, lines joined, then cut after the first
/// sentence or at <see cref="Most"/> characters, so a timeline reads at a glance and the whole stays a click away.</summary>
public static class Plainly
{
    /// <summary>The most characters a line keeps.</summary>
    public const int Most = 110;

    /// <summary>The words without Markdown's marks, on one line.</summary>
    public static string Unmarked(string words)
    {
        string one = string.Join(' ', words.ReplaceLineEndings("\n").Split('\n').Select(l => l.Trim().TrimStart('#', '-', '*', '>', ' ')).Where(l => l.Length > 0));
        return one.Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal).Replace("__", "", StringComparison.Ordinal).Trim();
    }

    /// <summary>A tool call in plain words: what kind of work it is, then what it names, its marks taken out.</summary>
    public static string Step(string title, string kind)
    {
        string named = Unmarked(title);
        return kind switch
        {
            "execute" => named is "Terminal" or "Bash" or "" ? "Running a command" : "Running " + named,
            "read" => named.StartsWith("Read", StringComparison.Ordinal) ? named.Replace("Read", "Reading", StringComparison.Ordinal) : "Reading " + named,
            "edit" => named.StartsWith("Edit", StringComparison.Ordinal) || named.StartsWith("Write", StringComparison.Ordinal) ? "Editing " + named.Split(' ', 2).ElementAtOrDefault(1) : "Editing " + named,
            "search" => "Searching the code",
            "fetch" => "Reading the web",
            "think" => "Thinking",
            _ => named is "Terminal" ? "Running a command" : named,
        };
    }

    /// <summary>The first sentence of the words, unmarked, at most <see cref="Most"/> characters.</summary>
    public static string Line(string words)
    {
        string one = Unmarked(words);
        int end = -1;
        for (int i = 0; i < one.Length - 1; i++)
        {
            if (one[i] is '.' or '!' or '?' && one[i + 1] == ' ' && i > 12)
            {
                end = i + 1;
                break;
            }
        }
        string first = end > 0 ? one[..end] : one;
        return first.Length <= Most ? first : first[..(Most - 1)].TrimEnd() + "…";
    }
}
