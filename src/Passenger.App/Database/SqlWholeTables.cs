namespace Passenger.App.Database;

/// <summary>An UPDATE or DELETE that reaches every row of a table: where its word stands to its table's name's end, the table as
/// written, and whether it reads no other table beside it.</summary>
public sealed record SqlWholeTable(int Start, int End, bool Deletes, string Named, bool Alone)
{
    /// <summary>Whether its table's rows may be counted before it runs: it reads no other table, its name leads to no other
    /// server, and nothing of its text stands before it that may make the name mean another table or change its rows (a USE,
    /// an EXEC, an INSERT).</summary>
    public bool Counts { get; init; }
}

/// <summary>The statements that change every row of a table: an UPDATE or DELETE with no WHERE of its own, one in a string, a
/// comment, a subquery or a CTE being none of its. One held to some rows otherwise (a LIMIT, TOP, a join, a partition, a
/// target that is itself a query) is none, nor is one that doesn't run as written: a routine's, a trigger's, a MERGE's.</summary>
public static partial class SqlWholeTables
{
    private static readonly HashSet<string> Holding = ["WHERE", "LIMIT", "TOP", "JOIN", "PARTITION", "APPLY"];

    /// <summary>The words that may stand between UPDATE or DELETE and its table's name.</summary>
    private static readonly HashSet<string> BeforeName = ["LOW_PRIORITY", "QUICK", "IGNORE", "ONLY", "FROM", "OR", "REPLACE", "ROLLBACK", "ABORT", "FAIL"];

    /// <summary>The words that begin a SQL Server batch's next statement, which nothing need end.</summary>
    private static readonly HashSet<string> Begins =
    [
        "SELECT", "INSERT", "UPDATE", "DELETE", "MERGE", "EXEC", "EXECUTE", "DECLARE", "PRINT", "IF", "ELSE", "WHILE", "BEGIN", "END", "COMMIT", "ROLLBACK", "RETURN",
        "TRUNCATE", "CREATE", "ALTER", "DROP",
    ];

    /// <summary>The words an UPDATE or DELETE stands after where it begins no statement: a row lock, a key's or a trigger's
    /// action, a MERGE's branch.</summary>
    private static readonly HashSet<string> NoneAfter = ["FOR", "ON", "THEN", "AFTER", "OF", "KEY", ",", "."];

    /// <summary>Those of a text, in their order; none of a statement whose quotes may hide a WHERE.</summary>
    public static IReadOnlyList<SqlWholeTable> Of(string sql, DatabaseKind kind)
    {
        List<SqlWholeTable> found = [];
        if (!kind.Engine.SpeaksSql)
        {
            return found;
        }
        List<SqlText.Token> tokens = SqlText.Tokens(sql, kind);
        int first = 0;
        foreach ((int start, int end) in SqlText.Statements(sql, kind))
        {
            first = Past(first, start);
            int last = Past(first, end);
            if (last > first && SqlText.ReadSurely(sql[start..end], kind, usual: true))
            {
                found.AddRange(Starts(tokens, first, last, kind).Select(t => Reaching(sql, tokens, first, t, last, kind)).OfType<SqlWholeTable>());
            }
            first = last;
        }
        return found;

        int Past(int from, int offset)
        {
            while (from < tokens.Count && tokens[from].Start < offset)
            {
                from++;
            }
            return from;
        }
    }

    /// <summary>The tokens at which an UPDATE or DELETE that runs begins, in the statement (SQL Server's batch) from
    /// <paramref name="first"/> to <paramref name="end"/>.</summary>
    private static IEnumerable<int> Starts(List<SqlText.Token> tokens, int first, int end, DatabaseKind kind)
    {
        int lead = first;
        if (tokens[lead] is { Quoted: false, Word: "EXPLAIN" })
        {
            // Explained, it runs only where it is analyzed.
            while (lead < end && tokens[lead].Word is not ("UPDATE" or "DELETE" or "WITH"))
            {
                lead++;
            }
            if (!Enumerable.Range(first, lead - first).Any(t => tokens[t] is { Quoted: false, Word: "ANALYZE" or "ANALYSE" }))
            {
                yield break;
            }
        }
        for (int t = lead; t < end; t++)
        {
            if (tokens[t] is not { Quoted: false, Word: "UPDATE" or "DELETE" })
            {
                continue;
            }
            SqlText.Token before = t > lead ? tokens[t - 1] : default;
            bool begins = t == lead
                || (kind.Engine.TransactSql
                    ? tokens[first] is { Quoted: false, Word: not ("CREATE" or "ALTER" or "GRANT" or "DENY" or "REVOKE") } && (before.Quoted || !NoneAfter.Contains(before.Word))
                        && (t + 1 >= end || tokens[t + 1].Word is not ("(" or "STATISTICS"))
                    : tokens[lead] is { Quoted: false, Word: "WITH" } && !before.Quoted
                        && (before.Word == ")" && tokens[t].Depth == tokens[lead].Depth || before.Word == "(" && tokens[t - 2] is { Quoted: false, Word: "AS" or "MATERIALIZED" }));
            if (begins)
            {
                yield return t;
            }
        }
    }

    /// <summary>The UPDATE or DELETE at token <paramref name="t"/> where it reaches every row of its table, else null.</summary>
    private static SqlWholeTable? Reaching(string sql, List<SqlText.Token> tokens, int first, int t, int last, DatabaseKind kind)
    {
        int depth = tokens[t].Depth;
        int end = EndOf(tokens, t, last, kind);
        SqlText.Token[] own = [.. tokens[(t + 1)..end].Where(token => token.Depth == depth && !token.Quoted)];
        bool deletes = tokens[t].Word == "DELETE";
        if (own.Any(token => Holding.Contains(token.Word)) || !deletes && !own.Any(token => token.Word == "SET"))
        {
            return null;
        }
        int name = t + 1;
        while (name < end && !tokens[name].Quoted && BeforeName.Contains(tokens[name].Word))
        {
            name++;
        }
        if (name >= end || !tokens[name].Quoted && !char.IsLetter(tokens[name].Word[0]) && tokens[name].Word[0] != '_')
        {
            return null;
        }
        int through = name;
        while (through + 2 < end && tokens[through + 1] is { Quoted: false, Word: "." })
        {
            // A part left out leaves its dot: archive..orders, or a linked server's far...orders.
            through += 2;
            while (through + 1 < end && tokens[through] is { Quoted: false, Word: "." })
            {
                through++;
            }
        }
        bool query = through + 1 < end && tokens[through + 1].Word == "(" || through == name && NamesQuery(tokens, first, t, tokens[name].Word);
        if (query)
        {
            return null;
        }
        IEnumerable<SqlText.Token> after = own.Where(token => token.Start > tokens[through].Start);
        bool alone = !after.Any(token => token.Word is "FROM" or "USING") && !after.TakeWhile(token => token.Word != "SET").Any(token => token.Word == ",");
        // server.database.schema.table has three dots, however many of its parts are left out.
        bool linked = tokens[name..through].Count(token => token is { Quoted: false, Word: "." }) > 2;
        return new SqlWholeTable(tokens[t].Start, tokens[through].End, deletes, sql[tokens[name].Start..tokens[through].End], alone) { Counts = alone && t == 0 && !linked };
    }

    /// <summary>Where the statement at token <paramref name="t"/> ends: at the bracket of the CTE it stands in, or in a SQL
    /// Server batch before the word that begins the next.</summary>
    private static int EndOf(List<SqlText.Token> tokens, int t, int last, DatabaseKind kind)
    {
        int depth = tokens[t].Depth;
        int cases = 0;
        bool set = false;
        for (int i = t + 1; i < last; i++)
        {
            SqlText.Token token = tokens[i];
            if (token.Depth < depth || token is { Quoted: false, Word: ")" } && token.Depth == depth && depth > 0)
            {
                return i;
            }
            if (!kind.Engine.TransactSql || token.Quoted || token.Depth != depth)
            {
                continue;
            }
            if (token.Word == "CASE")
            {
                cases++;
            }
            else if (cases > 0)
            {
                cases -= token.Word == "END" ? 1 : 0;
            }
            else if (token.Word == "SET" ? set : Begins.Contains(token.Word))
            {
                return i;
            }
            set |= token.Word == "SET";
        }
        return last;
    }

    /// <summary>Whether a name is a CTE's of the statement, made before token <paramref name="t"/>.</summary>
    private static bool NamesQuery(List<SqlText.Token> tokens, int first, int t, string name) =>
        Enumerable.Range(first + 1, Math.Max(0, t - first - 1)).Any(i => tokens[i].Word.Equals(name, StringComparison.OrdinalIgnoreCase)
            && tokens[i - 1] is { Quoted: false, Word: "WITH" or "RECURSIVE" or "," } && tokens[i].Depth == tokens[t].Depth
            && tokens[i + 1] is { Quoted: false, Word: "AS" or "(" });
}
