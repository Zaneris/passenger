namespace Passenger.App.Migrations;

/// <summary>A script of all a context's migrations, as <c>dotnet ef migrations script 0 --no-transactions</c> writes it, read
/// into each migration's own SQL: what stands before the row EF Core's history takes for it, that row and the history
/// table's making left out, being EF Core's own.</summary>
public static class EfScript
{
    /// <summary>What begins the statement that writes a migration into the history.</summary>
    private const string Insert = "INSERT INTO ";

    /// <summary>What SQL Server's scripts end each batch with, on a line of its own.</summary>
    private const string Batch = "GO";

    /// <summary>Each migration's SQL by its id, oldest first as <paramref name="ids"/> gives them; one the script doesn't hold
    /// is left out, and one that changes nothing is empty.</summary>
    public static IReadOnlyDictionary<string, string> Split(string script, IReadOnlyList<string> ids)
    {
        string[] lines = script.ReplaceLineEndings("\n").Split('\n');
        Dictionary<string, string> found = new(StringComparer.Ordinal);
        int from = 0;
        foreach (string id in ids)
        {
            int row = Array.FindIndex(lines, from, l => l.Contains($"'{id}'", StringComparison.Ordinal));
            int insert = row < 0 ? -1 : Array.FindLastIndex(lines, row, row - from + 1, l => l.TrimStart().StartsWith(Insert, StringComparison.OrdinalIgnoreCase));
            if (insert < 0)
            {
                continue;
            }
            int start = found.Count == 0 ? PastHistory(lines, from, insert) : from;
            found[id] = string.Join('\n', lines[start..insert]).Trim();
            from = row + 1;
            while (from < lines.Length && (lines[from].Trim() is "" or Batch))
            {
                from++;
            }
        }
        return found;
    }

    /// <summary>Where the first migration's SQL starts: past the statement making the history table that its row goes into.</summary>
    private static int PastHistory(string[] lines, int from, int insert)
    {
        string table = lines[insert].TrimStart()[Insert.Length..].Split(' ', '(')[0].Split('.')[^1].Trim('"', '[', ']', '`');
        int end = Array.FindIndex(lines, from, insert - from, l => l.Trim().Length == 0);
        return end >= 0 && lines[from..end].Any(l => l.Contains(table, StringComparison.Ordinal)) ? end + 1 : from;
    }
}
