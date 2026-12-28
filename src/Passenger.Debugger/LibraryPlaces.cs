namespace Passenger.Debugger;

/// <summary>What the client says a library's file is, which the library's symbols don't name by its path: the document the
/// debugger decompiles of the same type, with the file's own text, or the hashes of the file (by the protocol's names of their
/// algorithms, in hex), one of which a document records that is the file.</summary>
public sealed record LibraryFile(string? Decompiled, string? Text, IReadOnlyList<(string Algorithm, string Hash)> Hashes);

/// <summary>Where a line of one decompile of a type is in another's text of it: the two write the same code, each with its own
/// first lines, indents and blank lines.</summary>
public static class LibraryPlaces
{
    /// <summary>The line (from one) of <paramref name="ours"/> that is a line of <paramref name="theirs"/>: found from the
    /// nearest line above it, or itself, that each text has once, every line between them alike; else as the same one of as many
    /// alike in both. Null where neither tells, or the line is blank.</summary>
    public static int? LineIn(string theirs, int line, string ours)
    {
        List<(int Line, string Code)> from = Coded(theirs);
        List<(int Line, string Code)> to = Coded(ours);
        int at = from.FindIndex(l => l.Line == line);
        if (at < 0)
        {
            return null;
        }
        Dictionary<string, List<int>> placed = [];
        for (int i = 0; i < to.Count; i++)
        {
            (placed.TryGetValue(to[i].Code, out List<int>? places) ? places : placed[to[i].Code] = []).Add(i);
        }
        Dictionary<string, int> counts = from.GroupBy(l => l.Code, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        for (int above = at; above >= 0; above--)
        {
            if (counts[from[above].Code] != 1 || placed.GetValueOrDefault(from[above].Code) is not [int start])
            {
                continue;
            }
            int length = at - above + 1;
            if (start + length <= to.Count && from.GetRange(above, length).Select(l => l.Code).SequenceEqual(to.GetRange(start, length).Select(l => l.Code), StringComparer.Ordinal))
            {
                return to[start + length - 1].Line;
            }
            break;
        }
        string code = from[at].Code;
        return placed.GetValueOrDefault(code) is { } alike && alike.Count == counts[code] ? to[alike[from.Take(at).Count(l => l.Code == code)]].Line : null;
    }

    /// <summary>A text's lines that hold code, without their indents, each with its number (from one).</summary>
    private static List<(int Line, string Code)> Coded(string text) =>
        [.. text.Split('\n').Select((line, i) => (Line: i + 1, Code: line.Trim())).Where(l => l.Code.Length > 0)];
}
