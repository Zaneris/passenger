namespace Passenger.App.Database;

/// <summary>What a statement does to its database, from least to most: reads, sets the session's own (or runs a
/// batch's flow), begins or ends a transaction, changes rows (or may: a routine called, a statement of a kind not known),
/// or changes the schema, rights or the server's settings.</summary>
public enum SqlEffect
{
    Reads,
    Session,
    Transaction,
    ChangesData,
    ChangesSchema,
}

/// <summary>A transaction statement a console in manual commit takes as its own.</summary>
public enum SqlTransaction
{
    Begin,
    Commit,
    Rollback,
}

/// <summary>SQL read as each database's lexer reads it, far enough to tell its statements apart: strings, quoted names,
/// comments and PostgreSQL's dollar quotes are passed over whole, so a semicolon inside one ends nothing. A routine's body
/// (CREATE PROCEDURE, FUNCTION or TRIGGER, its BEGIN … END) is one statement, and SQL Server's GO lines end batches.</summary>
public static class SqlText
{
    /// <summary>A word (upper-cased), a symbol or a number outside strings and comments, with where it stands and its brackets'
    /// depth; or a quoted name, its words as written inside its quotes (<see cref="Quoted"/>). One after a string, which is no
    /// token, says so (<see cref="AfterText"/>).</summary>
    public readonly record struct Token(string Word, int Start, int End, int Depth, bool Quoted = false, bool AfterText = false);

    /// <summary>The words and symbols of <paramref name="sql"/>, upper-cased, outside its strings, quoted names and comments;
    /// those inside MySQL's executable comments (<see cref="ExecutableOpener"/>) its own, as MySQL runs them.</summary>
    public static List<Token> Tokens(string sql, DatabaseKind kind)
    {
        List<Token> tokens = [];
        int depth = 0;
        bool executable = false;
        bool text = false;
        for (int i = 0; i < sql.Length;)
        {
            char c = sql[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }
            if (ExecutableOpener(sql, i, kind) is { } inside)
            {
                executable = true;
                i = inside;
                continue;
            }
            if (executable && c == '*' && i + 1 < sql.Length && sql[i + 1] == '/')
            {
                executable = false;
                i += 2;
                continue;
            }
            if (Skipped(sql, i, kind) is { } past)
            {
                if (QuotesName(c, kind) && past - i >= 2)
                {
                    char close = c == '[' ? ']' : c;
                    tokens.Add(new Token(sql[(i + 1)..(past - 1)].Replace($"{close}{close}", close.ToString(), StringComparison.Ordinal), i, past, depth, Quoted: true, AfterText: text));
                    text = false;
                }
                else
                {
                    text |= c is not ('-' or '/' or '#');
                }
                i = past;
                continue;
            }
            if (c == '(')
            {
                depth++;
            }
            int start = i++;
            if (SqlNames.Starts(c))
            {
                while (i < sql.Length && SqlNames.Continues(sql[i]))
                {
                    i++;
                }
            }
            tokens.Add(new Token(sql[start..i].ToUpperInvariant(), start, i, depth, AfterText: text));
            text = false;
            if (c == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
        }
        return tokens;
    }

    /// <summary>The table functions whose first argument, a path or a list of them, DuckDB reads files by.</summary>
    private static readonly HashSet<string> DuckDbFileFunctions =
    [
        "READ_CSV", "READ_CSV_AUTO", "SNIFF_CSV", "READ_PARQUET", "PARQUET_SCAN", "PARQUET_METADATA", "PARQUET_SCHEMA", "PARQUET_FILE_METADATA",
        "PARQUET_KV_METADATA", "READ_JSON", "READ_JSON_AUTO", "READ_JSON_OBJECTS", "READ_JSON_OBJECTS_AUTO", "READ_NDJSON", "READ_NDJSON_AUTO",
        "READ_NDJSON_OBJECTS", "READ_TEXT", "READ_BLOB", "GLOB",
    ];

    /// <summary>A DuckDB statement with each relative path written where DuckDB reads a file by it made the full path in
    /// <paramref name="folder"/>, which DuckDB would otherwise read from Passenger's own working folder: a string standing
    /// as a table (after FROM or JOIN, at a query's own level), the first argument, or a list of them, of a function reading
    /// files (<see cref="DuckDbFileFunctions"/>), and COPY's file, ATTACH's database, EXPORT's and IMPORT's folder. A path rooted, of the
    /// home folder (~), or naming a scheme (s3://, :memory:) is left as written, as is a string anywhere else.</summary>
    public static string Rooted(string statement, string folder)
    {
        // Its words and symbols (a quoted name standing for none) with their brackets' depth, and its strings, each in its place.
        List<(string Word, int Start, int End, int Depth, bool Text)> items = [.. Tokens(statement, DatabaseKind.DuckDb).Select(t => (t.Quoted ? "\"" : t.Word, t.Start, t.End, t.Depth, false))];
        for (int i = 0; i < statement.Length;)
        {
            if (Skipped(statement, i, DatabaseKind.DuckDb) is not { } past)
            {
                i++;
                continue;
            }
            if (statement[i] == '\'' && past - i >= 2)
            {
                items.Add((statement[(i + 1)..(past - 1)].Replace("''", "'", StringComparison.Ordinal), i, past, -1, true));
            }
            i = past;
        }
        items.Sort((one, other) => one.Start.CompareTo(other.Start));
        string first = items.Where(item => !item.Text).Select(item => item.Word).FirstOrDefault() ?? string.Empty;
        System.Text.StringBuilder rooted = new(statement.Length);
        int written = 0;
        bool listed = false;
        for (int at = 0; at < items.Count; at++)
        {
            (string word, int start, int end, _, bool text) = items[at];
            string before = Word(at - 1);
            listed = !text && word == "[" && before == "(" && DuckDbFileFunctions.Contains(Word(at - 2)) || listed && !(!text && word == "]");
            bool path = text && (before is "FROM" or "JOIN" && Queried(at - 1)
                || before == "(" && DuckDbFileFunctions.Contains(Word(at - 2))
                || listed && before is "[" or ","
                || first == "COPY" && before == "TO"
                || first == "ATTACH" && before is "ATTACH" or "DATABASE" or "EXISTS"
                || first is "EXPORT" or "IMPORT" && before == "DATABASE");
            if (path && Relative(word))
            {
                rooted.Append(statement, written, start - written).Append('\'').Append(Path.Join(folder, word).Replace("'", "''", StringComparison.Ordinal)).Append('\'');
                written = end;
            }
        }
        return written == 0 ? statement : rooted.Append(statement, written, statement.Length - written).ToString();

        // A word or symbol at a place, empty for a string or none.
        string Word(int at) => at >= 0 && !items[at].Text ? items[at].Word : string.Empty;

        // A FROM or JOIN of a query, at no bracket or in one a query opens, never a function's (EXTRACT(YEAR FROM …)).
        bool Queried(int at)
        {
            int depth = items[at].Depth;
            int open = items.FindLastIndex(at, item => !item.Text && item.Word == "(" && item.Depth == depth);
            return depth == 0 || open >= 0 && Word(open + 1) is "SELECT" or "WITH" or "FROM" or "VALUES" or "TABLE" or "SUMMARIZE" or "PIVOT" or "UNPIVOT" or "(";
        }

        static bool Relative(string path) => path.Length > 0 && !Path.IsPathRooted(path) && !path.Contains(':', StringComparison.Ordinal) && !path.StartsWith('~');
    }

    /// <summary>Where a string, quoted name or comment starting at <paramref name="at"/> ends, or null where none starts there.</summary>
    public static int? Skipped(string sql, int at, DatabaseKind kind) => kind.Engine.Skipped(sql, at);

    /// <summary>Where SQL's string, quoted name or comment starting at <paramref name="at"/> ends, as <paramref name="engine"/>
    /// reads its quotes and comments, or null where none starts there.</summary>
    internal static int? SkippedSql(string sql, int at, DatabaseEngine engine)
    {
        char c = sql[at];
        char next = at + 1 < sql.Length ? sql[at + 1] : '\0';
        // MySQL's -- begins a comment only before white space or a control character of ASCII's: 10--1 is 10 - -1.
        bool dashes = c == '-' && next == '-' && (!engine.DashCommentsNeedSpace || at + 2 >= sql.Length || sql[at + 2] is <= ' ' or '\x7F');
        if (dashes || c == '#' && engine.HashComments || c == '/' && next == '/' && engine.SlashComments)
        {
            int end = sql.IndexOfAny(['\r', '\n'], at);
            return end < 0 ? sql.Length : end;
        }
        if (c == '/' && next == '*')
        {
            bool nests = engine.NestsComments;
            int open = 1;
            int i = at + 2;
            while (i < sql.Length && open > 0)
            {
                if (nests && sql[i] == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
                {
                    open++;
                    i += 2;
                }
                else if (sql[i] == '*' && i + 1 < sql.Length && sql[i + 1] == '/')
                {
                    open--;
                    i += 2;
                }
                else
                {
                    i++;
                }
            }
            return i;
        }
        if (c == '$' && engine.DollarQuotes && DollarTag(sql, at) is { } tag)
        {
            int end = sql.IndexOf(tag, at + tag.Length, StringComparison.Ordinal);
            return end < 0 ? sql.Length : end + tag.Length;
        }
        if (c is '$' or '@' or ':' && engine.BracketedParameters && BracketedParameter(sql, at) is { } parameter)
        {
            return parameter;
        }
        bool escapes = engine.BackslashEscapes || engine.EscapeStrings && at > 0 && sql[at - 1] is 'E' or 'e'
            && (at < 2 || !SqlNames.Continues(sql[at - 2]));
        return c switch
        {
            '\'' => Quoted(sql, at, '\'', escapes),
            '"' => Quoted(sql, at, '"', engine.DoubleQuoteEscapes),
            '`' when engine.BacktickNames => Quoted(sql, at, '`', engine.BacktickEscapes),
            '[' when engine.BracketNames => Quoted(sql, at, ']', false),
            _ => null,
        };
    }

    /// <summary>Where the SQL inside a MySQL or MariaDB executable comment starting at <paramref name="at"/> begins, past its
    /// /*! or /*M! and the server version it may name, which the server runs whatever the version (a check of what it does
    /// reads it as run); null where none starts there. Its */ closes it.</summary>
    public static int? ExecutableOpener(string sql, int at, DatabaseKind kind)
    {
        if (!kind.Engine.ExecutableComments || string.CompareOrdinal(sql, at, "/*", 0, 2) != 0)
        {
            return null;
        }
        int i = at + 2;
        if (i < sql.Length && sql[i] == 'M')
        {
            i++;
        }
        if (i >= sql.Length || sql[i] != '!')
        {
            return null;
        }
        i++;
        while (i < sql.Length && char.IsAsciiDigit(sql[i]))
        {
            i++;
        }
        return i;
    }

    /// <summary>Where an executable comment's opener ends just before <paramref name="at"/>, white space aside, begins; else
    /// <paramref name="at"/>, so a statement inside one starts at its opener.</summary>
    private static int OpenerBefore(string sql, int at, DatabaseKind kind)
    {
        int end = at;
        while (end > 0 && char.IsWhiteSpace(sql[end - 1]))
        {
            end--;
        }
        int start = end;
        while (start > 0 && char.IsAsciiDigit(sql[start - 1]))
        {
            start--;
        }
        foreach (int length in (int[])[3, 4])
        {
            if (start - length >= 0 && ExecutableOpener(sql, start - length, kind) == end)
            {
                return start - length;
            }
        }
        return at;
    }

    /// <summary>Whether a quote starts a name rather than a string, as the database reads it.</summary>
    private static bool QuotesName(char quote, DatabaseKind kind) => quote switch
    {
        '"' => kind.Engine.DoubleQuotesName,
        '`' => kind.Engine.BacktickNames,
        '[' => kind.Engine.BracketNames,
        _ => false,
    };

    /// <summary>Where a parameter whose name ends in brackets, starting at <paramref name="at"/>, ends, as SQLite reads one: its
    /// name, which :: may part, then the brackets and all in them up to white space, which leaves them unclosed; null where
    /// none starts there, a name going on through the character before it among them.</summary>
    private static int? BracketedParameter(string sql, int at)
    {
        if (at > 0 && Named(sql[at - 1]))
        {
            return null;
        }
        int named = 0;
        for (int i = at + 1; i < sql.Length; i++)
        {
            if (Named(sql[i]))
            {
                named++;
            }
            else if (sql[i] == '(' && named > 0)
            {
                int end = sql.AsSpan(i + 1).IndexOfAny(") \t\n\v\f\r");
                return end < 0 ? sql.Length : i + 1 + end + (sql[i + 1 + end] == ')' ? 1 : 0);
            }
            else if (sql[i] == ':' && i + 1 < sql.Length && sql[i + 1] == ':')
            {
                i++;
            }
            else
            {
                return null;
            }
        }
        return null;

        // SQLite's own characters of a name: ASCII's letters and digits, an underscore, a dollar sign and all beyond ASCII.
        static bool Named(char c) => char.IsAsciiLetterOrDigit(c) || c is '_' or '$' or >= '\x80';
    }

    /// <summary>A dollar quote's tag ($$ or $name$) starting at <paramref name="at"/>; null where a parameter ($1) stands.</summary>
    private static string? DollarTag(string sql, int at)
    {
        int i = at + 1;
        if (i < sql.Length && char.IsDigit(sql[i]))
        {
            return null;
        }
        while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) || sql[i] == '_'))
        {
            i++;
        }
        return i < sql.Length && sql[i] == '$' ? sql[at..(i + 1)] : null;
    }

    /// <summary>Past a run quoted by <paramref name="end"/>, its quote doubled inside it, or after a backslash where those escape.</summary>
    private static int Quoted(string sql, int at, char end, bool backslashes)
    {
        int i = at + 1;
        while (i < sql.Length)
        {
            char c = sql[i++];
            if (backslashes && c == '\\')
            {
                i++;
            }
            else if (c == end)
            {
                if (i < sql.Length && sql[i] == end)
                {
                    i++;
                    continue;
                }
                return i;
            }
        }
        return sql.Length;
    }

    /// <summary>Each statement of <paramref name="sql"/>, from its first word to its semicolon (or its text's end), passing
    /// over what is only white space and comments.</summary>
    public static List<(int Start, int End)> Statements(string sql, DatabaseKind kind)
    {
        if (kind.Engine.OwnStatements(sql) is { } own)
        {
            return own;
        }
        List<(int Start, int End)> statements = [];
        List<Token> tokens = Tokens(sql, kind);
        int first = -1;
        int blocks = 0;
        bool routine = false;
        for (int t = 0; t < tokens.Count; t++)
        {
            Token token = tokens[t];
            if (kind.Engine.TransactSql && token.Word == "GO" && AloneOnLine(sql, token))
            {
                Close(t - 1);
                continue;
            }
            if (first < 0)
            {
                if (token.Word == ";")
                {
                    continue;
                }
                first = t;
                blocks = 0;
                routine = Routine(tokens, t);
            }
            if (routine)
            {
                blocks += Block(tokens, t);
            }
            if (token.Word == ";" && blocks <= 0)
            {
                Close(t);
            }
        }
        Close(tokens.Count - 1);
        return statements;

        void Close(int last)
        {
            if (first >= 0 && last >= first)
            {
                statements.Add((OpenerBefore(sql, tokens[first].Start, kind), Through(tokens[last].End, last + 1 < tokens.Count ? tokens[last + 1].Start : sql.Length)));
            }
            first = -1;
        }

        // The strings after a statement's last word are its own (WHERE a = 'x'), the comments after them not.
        int Through(int end, int before)
        {
            int through = end;
            for (int i = end; i < before;)
            {
                if (char.IsWhiteSpace(sql[i]))
                {
                    i++;
                    continue;
                }
                // Between a statement's words a */ can only close the executable comment its last ones stood in.
                if (kind.Engine.ExecutableComments && sql[i] == '*' && i + 1 < before && sql[i + 1] == '/')
                {
                    through = i + 2;
                    i += 2;
                    continue;
                }
                if (Skipped(sql, i, kind) is not { } past)
                {
                    break;
                }
                through = sql[i] is '-' or '/' or '#' ? through : past;
                i = past;
            }
            return through;
        }
    }

    /// <summary>The statement the caret stands in, or the one it follows on its line, else the next; null where there is none.</summary>
    public static (int Start, int End)? At(string sql, DatabaseKind kind, int caret)
    {
        List<(int Start, int End)> statements = Statements(sql, kind);
        (int Start, int End)? before = null;
        foreach ((int start, int end) in statements)
        {
            if (caret >= start && caret <= end)
            {
                return (start, end);
            }
            if (end < caret)
            {
                before = (start, end);
            }
            else
            {
                bool sameLine = before is { } last && sql.AsSpan(last.End, caret - last.End).IndexOfAny('\r', '\n') < 0;
                return sameLine ? before : (start, end);
            }
        }
        return before;
    }

    /// <summary>What runs as one: SQL Server's batches between GO lines, each whole, as its variables live through a batch;
    /// every other database's statements, one at a time.</summary>
    public static List<string> Runs(string sql, DatabaseKind kind)
    {
        if (!kind.Engine.TransactSql)
        {
            return [.. Statements(sql, kind).Select(s => Trimmed(sql[s.Start..s.End]))];
        }
        List<string> batches = [];
        int from = 0;
        foreach (Token token in Tokens(sql, kind))
        {
            if (token.Word == "GO" && AloneOnLine(sql, token))
            {
                batches.Add(sql[from..token.Start]);
                from = token.End;
            }
        }
        batches.Add(sql[from..]);
        return [.. batches.Where(b => Tokens(b, kind).Any(t => t.Word != ";")).Select(b => b.Trim())];
    }

    /// <summary>The one table or view a plain SELECT reads, its name (a schema's too) as written; null where it reads none, or
    /// more than one (a join, a list, a union's).</summary>
    public static string? OnlyTable(string statement, DatabaseKind kind)
    {
        List<Token> tokens = Tokens(statement, kind);
        int from = tokens.FindIndex(t => t is { Word: "FROM", Quoted: false, Depth: 0 });
        if (tokens is not [{ Word: "SELECT", Quoted: false }, ..] || from < 0 || from + 1 >= tokens.Count
            || tokens[from + 1] is { Quoted: false, Word: var word } && !char.IsLetter(word[0]) && word[0] != '_')
        {
            return null;
        }
        int last = from + 1;
        while (last + 2 < tokens.Count && tokens[last + 1].Word == ".")
        {
            last += 2;
        }
        bool more = tokens.Skip(last + 1).Any(t => t is { Depth: 0, Quoted: false, Word: "JOIN" or "," or "FROM" or "UNION" or "INTERSECT" or "EXCEPT" });
        return more ? null : statement[tokens[from + 1].Start..tokens[last].End];
    }

    /// <summary>A name quoted as the database quotes one: SQL Server's brackets, MySQL's backticks, ClickHouse's backticks
    /// escaped by backslashes, else double quotes.</summary>
    public static string QuotedName(DatabaseKind kind, string name) => kind.Engine.QuotedName(name);

    /// <summary>A statement without its closing semicolon, which some drivers refuse alone.</summary>
    private static string Trimmed(string statement) => statement.TrimEnd().TrimEnd(';').TrimEnd();

    private static bool AloneOnLine(string sql, Token token)
    {
        int start = token.Start;
        while (start > 0 && sql[start - 1] is ' ' or '\t')
        {
            start--;
        }
        int end = token.End;
        while (end < sql.Length && sql[end] is ' ' or '\t')
        {
            end++;
        }
        return (start == 0 || sql[start - 1] is '\n' or '\r') && (end == sql.Length || sql[end] is '\n' or '\r');
    }

    /// <summary>Whether a filter stays inside the WHERE parentheses of one read. The closing token must be ours:
    /// neither one supplied by the condition nor one hidden by a comment. EffectOf checks ReadSurely too.</summary>
    public static bool ReadCondition(string condition, DatabaseKind kind)
    {
        if (!kind.Engine.SpeaksSql || string.IsNullOrWhiteSpace(condition))
        {
            return false;
        }
        string query = $"SELECT 1 WHERE ({condition})";
        if (EffectOf(query, kind) != SqlEffect.Reads)
        {
            return false;
        }
        List<Token> tokens = Tokens(query, kind);
        return tokens[^1] is { Quoted: false, Word: ")", Depth: 1 } last && last.Start == query.Length - 1
            && !tokens.Any(t => !t.Quoted && (t.Word == ";" || t.Word == ")" && t.Depth == 1 && t.Start != last.Start
                || kind.Engine.TransactSql && t.Word == "GO" && AloneOnLine(query, t)));
    }

    /// <summary>What a run (a statement, or SQL Server's batch) does to its database: the most any of its statements does, one of
    /// a kind not known taken as changing data. A word that begins a statement counts wherever one stands (a data-modifying CTE),
    /// but not as a name: after a dot or AS, before a comma, FROM or an operator. EXPLAIN reads unless it ANALYZEs, a PRAGMA where
    /// its engine's of that name reads, and a call counts as what its function does. SQL Server's batch is read by its own rule
    /// (<see cref="BatchEffect"/>), and a run not surely read as its server reads it (<see cref="ReadSurely"/>) changes data.</summary>
    public static SqlEffect EffectOf(string run, DatabaseKind kind, bool usual = false)
    {
        // Cosmos DB's SQL only reads; MongoDB's shell and Redis's commands say what each does; PartiQL and CQL read as SQL.
        if (!kind.Engine.QueriesAsSql)
        {
            return kind.Engine.OwnEffect(run);
        }
        List<Token> tokens = Tokens(run, kind);
        SqlEffect effect = ReadSurely(run, kind, usual) ? SqlEffect.Reads : SqlEffect.ChangesData;
        int first = 0;
        int blocks = 0;
        bool routine = false;
        for (int t = 0; t <= tokens.Count; t++)
        {
            if (t < tokens.Count)
            {
                if (t == first)
                {
                    blocks = 0;
                    routine = Routine(tokens, t);
                }
                if (routine)
                {
                    blocks += Block(tokens, t);
                }
                if (tokens[t].Word != ";" || blocks > 0)
                {
                    continue;
                }
            }
            if (t > first)
            {
                effect = (SqlEffect)Math.Max((int)effect, (int)StatementEffect(tokens, first, t, kind));
            }
            first = t + 1;
        }
        return effect;
    }

    /// <summary>The one transaction statement a run is (BEGIN, COMMIT, ROLLBACK, as each database writes them), which a
    /// console in manual commit takes as its own; null for any other run, a partial ROLLBACK TO among them.</summary>
    public static SqlTransaction? TransactionOf(string run, DatabaseKind kind)
    {
        if (!kind.Engine.SpeaksSql)
        {
            return null;
        }
        List<Token> tokens = Tokens(run, kind);
        while (tokens.Count > 0 && tokens[^1].Word == ";")
        {
            tokens.RemoveAt(tokens.Count - 1);
        }
        if (tokens.Count == 0 || tokens.Any(t => t.Word == ";" || t.Quoted))
        {
            return null;
        }
        string next = tokens.Count > 1 ? tokens[1].Word : string.Empty;
        bool Rest(params string[] words) => tokens.Skip(1).All(t => words.Contains(t.Word));
        return tokens[0].Word switch
        {
            "COMMIT" when Rest("WORK", "TRAN", "TRANSACTION") => SqlTransaction.Commit,
            "END" when kind.Engine.EndCommits && Rest("WORK", "TRANSACTION") => SqlTransaction.Commit,
            "ROLLBACK" when Rest("WORK", "TRAN", "TRANSACTION") => SqlTransaction.Rollback,
            "ABORT" when kind.Engine.AbortRollsBack && Rest("WORK", "TRANSACTION") => SqlTransaction.Rollback,
            "START" when next == "TRANSACTION" => SqlTransaction.Begin,
            // Nothing need part SQL Server's statements: past its name, BEGIN TRAN is followed by another.
            "BEGIN" when !kind.Engine.TransactSql || next is "TRAN" or "TRANSACTION" && tokens.Count <= 3 => SqlTransaction.Begin,
            _ => null,
        };
    }

    /// <summary>What of runs on a connection of their own comes to nothing as it closes after them: Begin where the transaction
    /// they begin is open still, so all it holds is rolled back; Rollback where one has none to take back, as each statement
    /// before it was committed as it ran; null where neither is.</summary>
    public static SqlTransaction? Unheld(IReadOnlyList<string> runs, DatabaseKind kind)
    {
        if (!kind.Engine.HasTransactions)
        {
            return null;
        }
        int open = 0;
        foreach (string run in runs)
        {
            SqlTransaction? alone = TransactionOf(run, kind);
            if (alone == SqlTransaction.Rollback && open == 0)
            {
                return SqlTransaction.Rollback;
            }
            open = kind.Engine.TransactSql ? OpenAfter(Tokens(run, kind), open)
                : alone == SqlTransaction.Begin ? 1
                : alone is not null || Prepares(run, kind) || kind.Engine.SchemaChangesCommit && EffectOf(run, kind) == SqlEffect.ChangesSchema ? 0 : open;
        }
        return open > 0 ? SqlTransaction.Begin : null;
    }

    /// <summary>How many transactions are open once a SQL Server batch ran, <paramref name="open"/> before it: each BEGIN TRAN
    /// opens one in the last, COMMIT ends one and ROLLBACK all. One that makes a routine runs none of its body.</summary>
    private static int OpenAfter(List<Token> tokens, int open)
    {
        if (tokens.Count == 0 || Routine(tokens, 0))
        {
            return open;
        }
        for (int t = 0; t < tokens.Count; t++)
        {
            open = tokens[t] is { Quoted: true } ? open : tokens[t].Word switch
            {
                "BEGIN" when t + 1 < tokens.Count && tokens[t + 1] is { Quoted: false, Word: "TRAN" or "TRANSACTION" or "DISTRIBUTED" } => open + 1,
                "COMMIT" => Math.Max(0, open - 1),
                "ROLLBACK" => 0,
                _ => open,
            };
        }
        return open;
    }

    /// <summary>Whether a run may commit the transaction it stands in without saying so, where its database commits with a change
    /// of schema: every one but a plain read or change of rows, or a savepoint, as LOCK TABLES and a routine called may too.</summary>
    public static bool MayCommit(string run, DatabaseKind kind) => kind.Engine.SchemaChangesCommit && EffectOf(run, kind) != SqlEffect.Reads
        && Tokens(run, kind) is not [{ Quoted: false, Word: "INSERT" or "UPDATE" or "DELETE" or "REPLACE" or "SAVEPOINT" or "RELEASE" }, ..];

    /// <summary>Whether a COMMIT stands among the statements of a SQL Server batch, which its server runs in one go.</summary>
    public static bool HoldsCommit(string run, DatabaseKind kind) => kind.Engine.TransactSql && Tokens(run, kind).Any(t => t is { Quoted: false, Word: "COMMIT" });

    /// <summary>Whether a run prepares PostgreSQL's transaction for a COMMIT PREPARED elsewhere, which leaves none open. It is no
    /// <see cref="TransactionOf"/>, as a console sends it as written: a COMMIT in its place would write for good.</summary>
    public static bool Prepares(string run, DatabaseKind kind) => kind.Engine.SpeaksPostgres
        && Tokens(run, kind) is [{ Quoted: false, Word: "PREPARE" }, { Quoted: false, Word: "TRANSACTION" }, ..];

    /// <summary>Whether a run commits the transaction open as it runs: by a COMMIT, one standing among a SQL Server batch's
    /// statements too, or as it may where the database commits by itself (<see cref="MayCommit"/>).</summary>
    public static bool Commits(string run, DatabaseKind kind) => TransactionOf(run, kind) == SqlTransaction.Commit
        || HoldsCommit(run, kind) || MayCommit(run, kind);

    /// <summary>Whether a run's quotes, comments and numbers are surely read here as its server reads them, so that none hides a
    /// statement: each quote and comment closed, no comment in another or ended by a lone '\r', nothing run by some versions only,
    /// no letters run onto a number in SQL Server's, and no backslash before a string's quote where a mode says whether it escapes
    /// (PostgreSQL's, MySQL's, Netezza's), unless the session is known to be in the <paramref name="usual"/> one.</summary>
    public static bool ReadSurely(string run, DatabaseKind kind, bool usual = false)
    {
        bool modes = !usual && kind.Engine.EscapesByMode;
        for (int i = 0; i < run.Length;)
        {
            if (run[i] == '\0' || ExecutableOpener(run, i, kind) is not null)
            {
                return false;
            }
            if (Skipped(run, i, kind) is not { } past)
            {
                i++;
                continue;
            }
            ReadOnlySpan<char> whole = run.AsSpan(i, past - i);
            char opens = whole[0];
            if (opens is '/' && whole[1] == '*' ? whole.Length < 4 || !whole.EndsWith("*/") || whole[2..].Contains("/*", StringComparison.Ordinal)
                : opens is '-' or '/' or '#' ? whole.Contains('\0') || past < run.Length && run[past] == '\r' && (past + 1 >= run.Length || run[past + 1] != '\n')
                : opens is '$' ? whole.Length < 4 || whole[^1] != '$' || whole.Contains('\0')
                : whole.Length < 2 || whole[^1] != (opens == '[' ? ']' : opens) || whole.Contains('\0') || modes && BackslashBefore(whole, opens)
                    // PostgreSQL's name written by its characters' codes, and a number running into an E string.
                    || kind.Engine.SpeaksPostgres && i > 1 && (opens == '"' && run[i - 1] == '&' && run[i - 2] is 'u' or 'U'
                        || opens == '\'' && run[i - 1] is 'E' or 'e' && char.IsAsciiDigit(run[i - 2])))
            {
                return false;
            }
            i = past;
        }
        if (!kind.Engine.TransactSql)
        {
            return true;
        }
        List<Token> tokens = Tokens(run, kind);
        return !Enumerable.Range(0, tokens.Count).Any(t => RunsOn(tokens, t));

        // Whether a quote in it, its last too, follows an odd run of backslashes.
        static bool BackslashBefore(ReadOnlySpan<char> whole, char quote)
        {
            int slashes = 0;
            foreach (char c in whole[1..])
            {
                if (c == quote && slashes % 2 == 1)
                {
                    return true;
                }
                slashes = c == '\\' ? slashes + 1 : 0;
            }
            return false;
        }
    }

    /// <summary>SQL Server's reserved words that begin a statement or change something, by what each does, which no query
    /// holds outside quotes: reserved, none can be a name there, and a batch's statements need nothing between them. INTO,
    /// FETCH, USE, MERGE and BEGIN do so but where <see cref="Acts"/> says.</summary>
    private static readonly Dictionary<string, SqlEffect> BatchWords = new (SqlEffect Effect, string Words)[]
    {
        (SqlEffect.Session, "SET USE DECLARE PRINT IF WHILE BREAK CONTINUE GOTO RETURN RAISERROR WAITFOR OPEN CLOSE FETCH DEALLOCATE LINENO REVERT SETUSER"),
        (SqlEffect.Transaction, "BEGIN COMMIT ROLLBACK SAVE TRAN TRANSACTION DISTRIBUTED"),
        (SqlEffect.ChangesData, "INSERT UPDATE DELETE MERGE EXEC EXECUTE BULK LOAD READTEXT WRITETEXT UPDATETEXT OPENROWSET OPENQUERY OPENDATASOURCE PROC PROCEDURE"),
        (SqlEffect.ChangesSchema, "CREATE ALTER DROP TRUNCATE ADD GRANT REVOKE DENY BACKUP RESTORE DBCC KILL SHUTDOWN CHECKPOINT RECONFIGURE DISK DUMP TRIGGER INTO STATISTICS"),
    }.SelectMany(row => row.Words.Split(' ').Select(word => (Word: word, row.Effect))).ToDictionary(row => row.Word, row => row.Effect);

    /// <summary>What the statements of a SQL Server batch from token <paramref name="first"/> to <paramref name="end"/> do, which
    /// its server holds to nothing: a read only where it begins as a query and no word standing in it begins anything else
    /// (<see cref="Acts"/>). A batch may begin with a procedure's name, which runs it.</summary>
    private static SqlEffect BatchEffect(List<Token> tokens, int first, int end)
    {
        Token lead = tokens[first];
        SqlEffect effect = lead is { Quoted: false, Word: "SELECT" or "WITH" or "(" } ? SqlEffect.Reads : !lead.Quoted ? Acts(tokens, first, end) ?? SqlEffect.ChangesData : SqlEffect.ChangesData;
        for (int t = first + 1; t < end; t++)
        {
            effect = (SqlEffect)Math.Max((int)effect, (int)(Acts(tokens, t, end) ?? TakesFromSequence(tokens, t, end) ?? SqlEffect.Reads));
        }
        return effect;
    }

    /// <summary>What the word at token <paramref name="t"/> of a SQL Server batch does (<see cref="BatchWords"/>), null for one
    /// that does nothing: a join's MERGE, a page's FETCH NEXT, a hint's USE, an INSERT's INTO.</summary>
    private static SqlEffect? Acts(List<Token> tokens, int t, int end)
    {
        Token token = tokens[t];
        string next = t + 1 < end && !tokens[t + 1].Quoted ? tokens[t + 1].Word : string.Empty;
        return token.Quoted ? null : token.Word switch
        {
            "FETCH" when next is "NEXT" or "FIRST" => null,
            "USE" when next is "HINT" or "PLAN" => null,
            "MERGE" when next is "JOIN" or "UNION" => null,
            "BEGIN" when next is not ("TRAN" or "TRANSACTION" or "DISTRIBUTED") => SqlEffect.Session,
            "INTO" when t > 0 && tokens[t - 1] is { Quoted: false, Word: "INSERT" or "MERGE" } => null,
            string word => BatchWords.TryGetValue(word, out SqlEffect effect) ? effect : null,
        };
    }

    /// <summary>Whether the word at <paramref name="t"/> stands on a number with nothing between, a decimal point's too, and is
    /// neither its exponent nor its hexadecimal digits: SQL Server ends the number where it can, so the rest may be any word
    /// (1eDELETE is 1e, then DELETE).</summary>
    private static bool RunsOn(List<Token> tokens, int t)
    {
        Token token = tokens[t];
        if (token.Quoted || !SqlNames.Starts(token.Word[0]))
        {
            return false;
        }
        int on = t - 1;
        if (on > 0 && tokens[on] is { Quoted: false, Word: "." } && tokens[on].End == tokens[t].Start && tokens[on - 1].End == tokens[on].Start)
        {
            on--;
        }
        bool exponent = token.Word[0] == 'E' && token.Word.AsSpan(1).IndexOfAnyExceptInRange('0', '9') < 0;
        bool hexadecimal = token.Word[0] == 'X' && token.Word.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEF") < 0;
        return !exponent && !hexadecimal && on >= 0 && !tokens[on].Quoted && char.IsAsciiDigit(tokens[on].Word[0])
            && tokens[on].End == (on == t - 1 ? token.Start : tokens[on + 1].Start);
    }

    private static readonly HashSet<string> ReadingWords = ["(", "SELECT", "WITH", "VALUES", "TABLE", "SHOW", "DESCRIBE", "DESC", "EXPLAIN", "HELP"];

    private static readonly HashSet<string> SessionWords =
    [
        "SET", "USE", "RESET", "DECLARE", "PRINT", "DISCARD", "LISTEN", "UNLISTEN", "PREPARE", "DEALLOCATE", "FETCH", "CLOSE", "OPEN",
        "MOVE", "IF", "WHILE", "ELSE", "RETURN", "RAISERROR", "THROW", "WAITFOR", "GOTO", "BREAK", "CONTINUE",
    ];

    private static readonly HashSet<string> TransactionWords = ["BEGIN", "START", "COMMIT", "ROLLBACK", "SAVEPOINT", "RELEASE", "END", "ABORT", "SAVE", "XA"];

    private static readonly HashSet<string> DataWords =
        ["INSERT", "UPDATE", "DELETE", "MERGE", "REPLACE", "UPSERT", "COPY", "LOAD", "IMPORT", "CALL", "EXEC", "EXECUTE", "DO", "HANDLER"];

    private static readonly HashSet<string> SchemaWords =
    [
        "CREATE", "ALTER", "DROP", "TRUNCATE", "RENAME", "GRANT", "REVOKE", "DENY", "COMMENT", "SECURITY", "REINDEX", "CLUSTER", "VACUUM",
        "ANALYZE", "ANALYSE", "OPTIMIZE", "REPAIR", "REFRESH", "ATTACH", "DETACH", "BACKUP", "RESTORE", "DBCC", "KILL", "SHUTDOWN", "FLUSH",
        "PURGE", "INSTALL", "UNINSTALL", "LOCK", "UNLOCK", "CHECKPOINT", "RECONFIGURE",
    ];

    /// <summary>The words that end a name's use rather than follow a statement's first word.</summary>
    private static readonly HashSet<string> AfterAName =
        ["FROM", "AS", "AND", "OR", "IS", "IN", "NOT", "LIKE", "BETWEEN", "THEN", "ELSE", "END", "WHEN", "ASC", "DESC", "OVER", "COLLATE", "ESCAPE"];

    /// <summary>The effect of the statement of tokens <paramref name="first"/> to <paramref name="end"/>, by its first word and
    /// the statements and calls standing inside it.</summary>
    private static SqlEffect StatementEffect(List<Token> tokens, int first, int end, DatabaseKind kind)
    {
        if (kind.Engine.TransactSql)
        {
            return BatchEffect(tokens, first, end);
        }
        Token lead = tokens[first];
        string word = lead.Quoted ? string.Empty : lead.Word;
        string next = first + 1 < end ? tokens[first + 1].Word : string.Empty;
        if (DataWords.Contains(word))
        {
            return SqlEffect.ChangesData;
        }
        if (SchemaWords.Contains(word))
        {
            return SqlEffect.ChangesSchema;
        }
        SqlEffect own;
        switch (word)
        {
            case "EXPLAIN" or "DESCRIBE" or "DESC":
                int inner = first + 1;
                bool runs = false;
                while (inner < end && (tokens[inner].Word is "ANALYZE" or "ANALYSE" or "(" || !ReadingWords.Contains(tokens[inner].Word)
                    && !DataWords.Contains(tokens[inner].Word) && !SchemaWords.Contains(tokens[inner].Word)))
                {
                    runs |= tokens[inner].Word is "ANALYZE" or "ANALYSE";
                    inner++;
                }
                return runs && inner < end ? StatementEffect(tokens, inner, end, kind) : SqlEffect.Reads;
            case "PRAGMA":
                return PragmaEffect(tokens, first, end, kind);
            case "SET" when next is "GLOBAL" or "PERSIST" or "PERSIST_ONLY":
                return SqlEffect.ChangesSchema;
            default:
                own = ReadingWords.Contains(word) || kind.Engine.ReadingWords.Contains(word) ? SqlEffect.Reads
                    : SessionWords.Contains(word) ? SqlEffect.Session
                    : TransactionWords.Contains(word) ? SqlEffect.Transaction : SqlEffect.ChangesData;
                break;
        }
        for (int t = first + 1; t < end; t++)
        {
            SqlEffect? inside = Flows(tokens, t, end, kind) ? SqlEffect.ChangesData : StartsStatement(tokens, t, end, kind) ? SchemaWords.Contains(tokens[t].Word) ? SqlEffect.ChangesSchema : SqlEffect.ChangesData
                : SelectsInto(tokens, t, end) ?? TakesFromSequence(tokens, t, end) ?? Calls(tokens, t, end, kind);
            own = (SqlEffect)Math.Max((int)own, (int)(inside ?? own));
        }
        return own;
    }

    /// <summary>Whether Snowflake's ->> stands at token <paramref name="t"/>, which runs a statement of any kind after the one
    /// before it.</summary>
    private static bool Flows(List<Token> tokens, int t, int end, DatabaseKind kind) =>
        kind.Engine.FlowsByArrow && t + 2 < end && tokens[t] is { Quoted: false, Word: "-" } && tokens[t + 1].Word == ">" && tokens[t + 2].Word == ">";

    /// <summary>What a PRAGMA does, by its name (past its schema's) and the engine's: one given nothing reads where it reads
    /// what it names, one written as a call where it reads what its argument names; any other, one given a value with =
    /// among them, changes what it names.</summary>
    private static SqlEffect PragmaEffect(List<Token> tokens, int first, int end, DatabaseKind kind)
    {
        int at = first + 2 < end && tokens[first + 2].Word == "." ? first + 3 : first + 1;
        string name = at < end ? tokens[at].Word.ToUpperInvariant() : string.Empty;
        string after = at + 1 < end ? tokens[at + 1].Word : string.Empty;
        (IReadOnlySet<string> reading, IReadOnlySet<string> asking) = kind.Engine.Pragmas;
        bool reads = after.Length == 0 ? reading.Contains(name) : after == "(" && asking.Contains(name);
        return reads ? SqlEffect.Reads : SqlEffect.ChangesSchema;
    }

    /// <summary>What a call at token <paramref name="t"/> of a function doing more than reading does, as its engine says
    /// (<see cref="DatabaseEngine.CallEffect"/>), whatever schema names it; null for any other word.</summary>
    private static SqlEffect? Calls(List<Token> tokens, int t, int end, DatabaseKind kind) =>
        t + 1 < end && tokens[t + 1].Word == "(" ? kind.Engine.CallEffect(tokens[t]) : null;

    /// <summary>Whether the words at token <paramref name="t"/> take a sequence's next value or set it (NEXT VALUE FOR, nextval(…),
    /// setval(…), Snowflake's seq.NEXTVAL), which no transaction's rollback gives back: a change of data.</summary>
    private static SqlEffect? TakesFromSequence(List<Token> tokens, int t, int end)
    {
        if (tokens[t].Quoted)
        {
            return null;
        }
        string next = t + 1 < end ? tokens[t + 1].Word : string.Empty;
        bool takes = tokens[t].Word switch
        {
            "NEXT" => next == "VALUE" && t + 2 < end && tokens[t + 2].Word == "FOR",
            "NEXTVAL" => next == "(" || t > 0 && tokens[t - 1].Word == ".",
            "SETVAL" => next == "(",
            _ => false,
        };
        return takes ? SqlEffect.ChangesData : null;
    }

    /// <summary>What a SELECT's INTO at token <paramref name="t"/> makes: a table (SQL Server's and PostgreSQL's), or a file on
    /// the server (MySQL's OUTFILE); data changed where the word before may be an INSERT's (INSERT IGNORE INTO), or a column's
    /// name; null for one into a variable.</summary>
    private static SqlEffect? SelectsInto(List<Token> tokens, int t, int end)
    {
        if (tokens[t] is not { Word: "INTO", Quoted: false })
        {
            return null;
        }
        if (tokens[t - 1] is { Quoted: false, Word: "INSERT" or "MERGE" or "REPLACE" or "UPSERT" or "IGNORE" })
        {
            return SqlEffect.ChangesData;
        }
        string target = t + 1 < end ? tokens[t + 1].Word : string.Empty;
        return target is "@" or ":" ? null : target is "OUTFILE" or "DUMPFILE" ? SqlEffect.ChangesData : SqlEffect.ChangesSchema;
    }

    /// <summary>Whether a word changing data or schema inside a statement begins one of its own rather than names something. CALL
    /// always does but as a column after its table's dot, as does one its engine reserves (<see cref="DatabaseEngine.ReservedActs"/>) but a
    /// row lock's UPDATE or LOCK and MySQL's functions INSERT() and REPLACE(); any other where no AS, comma or row lock's words
    /// stand just before it, and a name follows (a bracket only EXEC's).</summary>
    private static bool StartsStatement(List<Token> tokens, int t, int end, DatabaseKind kind)
    {
        Token token = tokens[t];
        if (token.Quoted || !DataWords.Contains(token.Word) && !SchemaWords.Contains(token.Word))
        {
            return false;
        }
        string before = tokens[t - 1].Quoted || token.AfterText ? string.Empty : tokens[t - 1].Word;
        string next = t + 1 < end && !tokens[t + 1].Quoted ? tokens[t + 1].Word : string.Empty;
        if (before == ".")
        {
            return false;
        }
        if (token.Word == "CALL")
        {
            return true;
        }
        if (token.Word == "UPDATE" && before is "FOR" or "KEY" || token.Word == "LOCK" && next == "IN")
        {
            return false;
        }
        if (kind.Engine.ReservedActs.Contains(token.Word))
        {
            return !(kind.Engine.ActsAsFunctions.Contains(token.Word) && next == "(");
        }
        if (before is "AS" or "," && token.Word is not ("EXEC" or "EXECUTE") || t + 1 >= end)
        {
            return false;
        }
        Token after = tokens[t + 1];
        if (after.Quoted)
        {
            return true;
        }
        if (after.Word == "FROM")
        {
            return token.Word == "DELETE";
        }
        if (after.Word is "(" or "@")
        {
            return token.Word is "EXEC" or "EXECUTE" or "CALL";
        }
        return after.Word.Length > 0 && (char.IsLetter(after.Word[0]) || after.Word[0] == '_') && !AfterAName.Contains(after.Word);
    }

    /// <summary>Whether the statement starting at token <paramref name="t"/> makes a routine, whose body's semicolons end nothing.</summary>
    private static bool Routine(List<Token> tokens, int t)
    {
        if (tokens[t].Word is not ("CREATE" or "ALTER"))
        {
            return false;
        }
        for (int i = t + 1; i < Math.Min(tokens.Count, t + 12); i++)
        {
            if (tokens[i].Word is "PROCEDURE" or "PROC" or "FUNCTION" or "TRIGGER" or "EVENT")
            {
                return true;
            }
            if (tokens[i].Word is "TABLE" or "VIEW" or "INDEX" or "AS" or ";")
            {
                return false;
            }
        }
        return false;
    }

    /// <summary>How a routine's word changes its blocks' depth: BEGIN (not of a transaction) and CASE open one, END closes
    /// one unless it ends an IF, a loop or a WHILE, which opened none.</summary>
    private static int Block(List<Token> tokens, int t)
    {
        string next = t + 1 < tokens.Count ? tokens[t + 1].Word : string.Empty;
        return tokens[t].Word switch
        {
            "BEGIN" => next is "TRAN" or "TRANSACTION" or "WORK" or "DISTRIBUTED" or ";" ? 0 : 1,
            "CASE" when t > 0 && tokens[t - 1].Word == "END" => 0,
            "CASE" => 1,
            "END" => next is "IF" or "LOOP" or "WHILE" or "REPEAT" or "FOR" ? 0 : -1,
            _ => 0,
        };
    }
}
