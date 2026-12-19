using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A table or view of a connection's database, with its columns and their types, as completion offers them.</summary>
public sealed record SqlTableInfo(string Schema, string Name, IReadOnlyList<(string Name, string Type)> Columns)
{
    /// <summary>Whether it is a partition, which stands under its table rather than among the tables, as DB Deck's tree lists it:
    /// completion offers it no more, a statement naming it still reading its columns.</summary>
    public bool IsPartition { get; init; }
}

/// <summary>What a connection's database holds for completion: its tables and views with their columns, read once, the
/// schema its session reads a name with no schema in (PostgreSQL's current_schema(), SQL Server's SCHEMA_NAME()), where it
/// said one, the connection's database by name, and that database's default schema (Netezza's DEFSCHEMA, which a
/// DB..TABLE name resolves in), where they were read.</summary>
public sealed record SqlCatalog(IReadOnlyList<SqlTableInfo> Tables, string? Default = null, string? Database = null, string? DatabaseDefaultSchema = null)
{
    /// <summary>The schema a name needs no prefix in: the session's own; where it said none, the one schema every table
    /// stands in, else none, every table's name then written with its schema.</summary>
    public string? Usual => Default ?? (Listed.Select(t => t.Schema).Distinct().Take(2).ToArray() is [string only] ? only : null);

    /// <summary>The tables and views completion offers: every one but a partition.</summary>
    public IEnumerable<SqlTableInfo> Listed => Tables.Where(t => !t.IsPartition);
}

/// <summary>What completion offers at a caret in a console's SQL, from the live schema: after a name and a dot, a table's
/// (or an alias's) columns or a schema's tables; else the columns of the tables the statement names, every table and
/// view, the schemas, and the database's keywords. Each name is written as the database reads it, quoted where it must be.</summary>
public static class SqlCompletions
{
    public enum Kind
    {
        Column,
        Table,
        Schema,
        Keyword,
    }

    public readonly record struct Candidate([VerbatimWords("a name or keyword of the database's language, as a console writes it")] string Label, string Insert, Kind Kind, Words Detail);

    private static readonly string[] Common =
    [
        "SELECT", "FROM", "WHERE", "AND", "OR", "NOT", "NULL", "IS", "IN", "LIKE", "BETWEEN", "EXISTS", "JOIN", "INNER", "LEFT", "RIGHT", "FULL",
        "OUTER", "CROSS", "ON", "AS", "GROUP BY", "HAVING", "ORDER BY", "ASC", "DESC", "DISTINCT", "UNION", "ALL", "EXCEPT", "INTERSECT", "CASE",
        "WHEN", "THEN", "ELSE", "END", "WITH", "INSERT INTO", "VALUES", "UPDATE", "SET", "DELETE FROM", "CREATE TABLE", "CREATE VIEW",
        "CREATE INDEX", "ALTER TABLE", "DROP TABLE", "ADD", "COLUMN", "PRIMARY KEY", "FOREIGN KEY", "REFERENCES", "UNIQUE", "DEFAULT", "CHECK",
        "BEGIN", "COMMIT", "ROLLBACK", "COUNT", "SUM", "AVG", "MIN", "MAX", "CAST", "COALESCE",
    ];

    /// <summary>Cosmos DB's query words and functions, which read and never write.</summary>
    private static readonly string[] Cosmos =
    [
        "SELECT", "VALUE", "TOP", "DISTINCT", "FROM", "WHERE", "AND", "OR", "NOT", "IN", "BETWEEN", "LIKE", "JOIN", "AS", "ORDER BY", "GROUP BY", "ASC",
        "DESC", "OFFSET", "LIMIT", "EXISTS", "ARRAY", "UNDEFINED", "NULL", "true", "false", "COUNT", "SUM", "AVG", "MIN", "MAX", "IS_DEFINED", "IS_NULL",
        "IS_STRING", "IS_NUMBER", "IS_BOOL", "IS_ARRAY", "IS_OBJECT", "ARRAY_CONTAINS", "ARRAY_LENGTH", "CONTAINS", "STARTSWITH", "ENDSWITH", "LOWER",
        "UPPER", "LENGTH", "CONCAT", "SUBSTRING", "ToString", "StringToNumber", "GetCurrentDateTime", "DateTimeAdd",
    ];

    /// <summary>DynamoDB's PartiQL words and functions.</summary>
    private static readonly string[] PartiQl =
    [
        "SELECT", "FROM", "WHERE", "AND", "OR", "NOT", "IN", "BETWEEN", "IS MISSING", "IS NOT MISSING", "IS NULL", "ORDER BY", "ASC", "DESC",
        "INSERT INTO", "VALUE", "UPDATE", "SET", "REMOVE", "DELETE FROM", "RETURNING", "EXISTS", "BEGINS_WITH", "CONTAINS", "SIZE", "ATTRIBUTE_TYPE",
        "MISSING", "NULL", "true", "false",
    ];

    /// <summary>Cassandra's CQL words and functions.</summary>
    private static readonly string[] Cql =
    [
        "SELECT", "FROM", "WHERE", "AND", "IN", "CONTAINS", "CONTAINS KEY", "ORDER BY", "ASC", "DESC", "LIMIT", "PER PARTITION LIMIT", "ALLOW FILTERING",
        "GROUP BY", "DISTINCT", "JSON", "INSERT INTO", "VALUES", "IF NOT EXISTS", "IF EXISTS", "USING TTL", "USING TIMESTAMP", "UPDATE", "SET", "DELETE",
        "BEGIN BATCH", "APPLY BATCH", "CREATE TABLE", "CREATE KEYSPACE", "CREATE INDEX", "CREATE MATERIALIZED VIEW", "ALTER TABLE", "DROP TABLE",
        "TRUNCATE", "PRIMARY KEY", "WITH CLUSTERING ORDER BY", "USE", "TOKEN", "TTL", "WRITETIME", "COUNT", "MIN", "MAX", "SUM", "AVG", "now()", "uuid()",
        "toTimestamp", "text", "int", "bigint", "uuid", "timeuuid", "timestamp", "boolean", "double", "decimal", "list", "set", "map", "frozen",
    ];

    /// <summary>Each database's own words beyond those all of them read; Cosmos DB's, DynamoDB's and Cassandra's their own alone.</summary>
    public static IReadOnlyList<string> Keywords(DatabaseKind kind) => kind switch { DatabaseKind.CosmosDb => Cosmos, DatabaseKind.DynamoDb => PartiQl, DatabaseKind.Cassandra => Cql, _ => null } ?? [.. Common, .. kind switch
    {
        DatabaseKind.SqlServer => (string[])["TOP", "OFFSET", "FETCH NEXT", "ROWS ONLY", "DECLARE", "EXEC", "OUTPUT", "MERGE", "IDENTITY", "NVARCHAR", "GO"],
        DatabaseKind.Postgres => ["LIMIT", "OFFSET", "RETURNING", "ILIKE", "ON CONFLICT", "DO NOTHING", "SERIAL", "JSONB", "EXPLAIN", "ANALYZE"],
        DatabaseKind.Redshift => ["LIMIT", "OFFSET", "ILIKE", "QUALIFY", "DISTKEY", "SORTKEY", "DISTSTYLE", "INTERLEAVED", "ENCODE", "COPY", "UNLOAD",
            "VACUUM", "ANALYZE COMPRESSION", "SUPER", "VARBYTE", "LISTAGG", "APPROXIMATE COUNT", "EXPLAIN", "SHOW TABLE"],
        DatabaseKind.MySql => ["LIMIT", "OFFSET", "AUTO_INCREMENT", "SHOW TABLES", "DESCRIBE", "REPLACE INTO", "ENGINE", "EXPLAIN"],
        DatabaseKind.DuckDb => ["LIMIT", "OFFSET", "QUALIFY", "PIVOT", "UNPIVOT", "EXCLUDE", "REPLACE", "SUMMARIZE", "DESCRIBE", "ATTACH", "COPY", "EXPLAIN",
            "read_parquet", "read_csv", "read_json", "GROUP BY ALL", "ORDER BY ALL", "ASOF JOIN"],
        DatabaseKind.ClickHouse => ["LIMIT", "OFFSET", "FINAL", "SAMPLE", "PREWHERE", "ARRAY JOIN", "LIMIT BY", "WITH TOTALS", "SETTINGS", "FORMAT",
            "ENGINE", "MergeTree", "PARTITION BY", "TTL", "SHOW TABLES", "DESCRIBE", "EXPLAIN", "OPTIMIZE TABLE", "ALTER TABLE"],
        DatabaseKind.Netezza => ["LIMIT", "OFFSET", "ILIKE", "DISTRIBUTE ON", "DISTRIBUTE ON RANDOM", "ORGANIZE ON", "EXPLAIN", "GROOM",
            "CURRENT_SCHEMA", "VERSION()"],
        DatabaseKind.Snowflake => ["LIMIT", "OFFSET", "QUALIFY", "ILIKE", "FLATTEN", "LATERAL", "PIVOT", "UNPIVOT", "MATCH_RECOGNIZE", "SAMPLE",
            "SHOW TABLES", "DESCRIBE", "USE WAREHOUSE", "USE ROLE", "CLONE", "VARIANT", "EXPLAIN"],
        _ => ["LIMIT", "OFFSET", "AUTOINCREMENT", "PRAGMA", "REPLACE INTO", "GLOB", "WITHOUT ROWID", "EXPLAIN QUERY PLAN"],
    }];

    /// <summary>Where the name being typed at <paramref name="caret"/> starts, and what may stand there.</summary>
    public static (int Start, IReadOnlyList<Candidate> Items) At(string text, int caret, DatabaseKind kind, SqlCatalog? catalog)
    {
        int start = caret;
        while (start > 0 && SqlNames.Continues(text[start - 1]))
        {
            start--;
        }
        List<Candidate> items = [];
        if (catalog is null)
        {
            items.AddRange(Keywords(kind).Select(k => new Candidate(k, k, Kind.Keyword, DatabaseWords.CompletionKeyword)));
            return (start, items);
        }
        Dictionary<string, SqlTableInfo> named = Named(text, caret, kind, catalog);
        // Netezza's DB..TABLE: the empty schema between the dots is that database's default schema, read from its catalog.
        if (kind == DatabaseKind.Netezza && start > 1 && text[start - 1] == '.' && text[start - 2] == '.'
            && QualifierBefore(text, start - 2) is { } database)
        {
            if (catalog.Database is { Length: > 0 } known && !string.Equals(known, database, StringComparison.OrdinalIgnoreCase))
            {
                return (start, items);
            }
            IEnumerable<SqlTableInfo> tables = catalog.DatabaseDefaultSchema is string schema
                ? catalog.Listed.Where(t => string.Equals(t.Schema, schema, StringComparison.OrdinalIgnoreCase))
                : catalog.Listed;
            items.AddRange(tables.Select(t => new Candidate(t.Name, Quoted(t.Name, kind), Kind.Table,
                t.Schema.Length > 0 ? Words.Verbatim(t.Schema) : DatabaseWords.CompletionTable)).DistinctBy(i => i.Insert));
            return (start, items);
        }
        if (start > 0 && text[start - 1] == '.' && QualifierBefore(text, start - 1) is { } qualifier)
        {
            if (named.TryGetValue(qualifier, out SqlTableInfo? table) || Find(catalog, qualifier) is { } found && (table = found) is not null)
            {
                items.AddRange(table.Columns.Select(c => new Candidate(c.Name, Quoted(c.Name, kind), Kind.Column, c.Type)));
            }
            else if (kind == DatabaseKind.Netezza && catalog.Database is { Length: > 0 } known
                && string.Equals(known, qualifier, StringComparison.OrdinalIgnoreCase))
            {
                items.AddRange(catalog.Tables.Select(t => t.Schema).Where(s => s.Length > 0).Distinct()
                    .Select(s => new Candidate(s, Quoted(s, kind), Kind.Schema, DatabaseWords.CompletionSchema)));
            }
            else
            {
                items.AddRange(catalog.Listed.Where(t => string.Equals(t.Schema, qualifier, StringComparison.OrdinalIgnoreCase))
                    .Select(t => new Candidate(t.Name, Quoted(t.Name, kind), Kind.Table, t.Schema)));
            }
            return (start, items);
        }
        foreach (SqlTableInfo table in named.Values.Distinct())
        {
            items.AddRange(table.Columns.Select(c => new Candidate(c.Name, Quoted(c.Name, kind), Kind.Column, DatabaseWords.CompletionColumnOf(table.Name, c.Type))));
        }
        string? usual = catalog.Usual;
        items.AddRange(catalog.Listed.Select(t => new Candidate(t.Name, t.Schema == usual ? Quoted(t.Name, kind) : $"{Quoted(t.Schema, kind)}.{Quoted(t.Name, kind)}",
            Kind.Table, t.Schema.Length > 0 ? Words.Verbatim(t.Schema) : DatabaseWords.CompletionTable)));
        items.AddRange(catalog.Tables.Select(t => t.Schema).Where(s => s.Length > 0 && s != usual).Distinct()
            .Select(s => new Candidate(s, Quoted(s, kind), Kind.Schema, DatabaseWords.CompletionSchema)));
        items.AddRange(Keywords(kind).Select(k => new Candidate(k, k, Kind.Keyword, DatabaseWords.CompletionKeyword)));
        // Two schemas' tables of one name are two choices, each written as it reaches its own.
        return (start, [.. items.DistinctBy(i => (i.Label, i.Kind, i.Insert))]);
    }

    /// <summary>A name as the database reads it: as written where it is a plain name (lower case alone for PostgreSQL, which
    /// folds the rest, upper case alone for Snowflake, which folds it the other way), else in the database's quotes.</summary>
    public static string Quoted(string name, DatabaseKind kind)
    {
        // Cosmos DB reads a field after its alias's dot as written.
        if (kind == DatabaseKind.CosmosDb)
        {
            return name;
        }
        bool plain = name.Length > 0 && (char.IsLetter(name[0]) || name[0] == '_') && name.All(c => char.IsLetterOrDigit(c) || c == '_')
            && (!DatabaseKinds.SpeaksPostgres(kind) && kind != DatabaseKind.Cassandra || !name.Any(char.IsUpper))
            && (kind != DatabaseKind.Snowflake || !name.Any(char.IsLower))
            && !Common.Contains(name, StringComparer.OrdinalIgnoreCase);
        return plain ? name : SqlText.QuotedName(kind, name);
    }


    /// <summary>The name before a dot, unquoted: plain, or in any of the databases' quotes.</summary>
    private static string? QualifierBefore(string text, int dot)
    {
        int end = dot;
        if (end > 0 && text[end - 1] is '"' or ']' or '`')
        {
            char close = text[end - 1];
            char open = close == ']' ? '[' : close;
            int begin = text.LastIndexOf(open, end - 2);
            return begin < 0 ? null : text[(begin + 1)..(end - 1)];
        }
        int start = end;
        while (start > 0 && SqlNames.Continues(text[start - 1]))
        {
            start--;
        }
        return start == end ? null : text[start..end];
    }

    private static SqlTableInfo? Find(SqlCatalog catalog, string name) =>
        catalog.Tables.FirstOrDefault(t => t.Name == name) ?? catalog.Tables.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The tables the statement at the caret names after FROM, JOIN, UPDATE or INTO, by their names and aliases.</summary>
    private static Dictionary<string, SqlTableInfo> Named(string text, int caret, DatabaseKind kind, SqlCatalog catalog)
    {
        Dictionary<string, SqlTableInfo> named = new(StringComparer.OrdinalIgnoreCase);
        (int Start, int End) statement = SqlText.At(text, kind, caret) is { } around && caret >= around.Start ? around : (0, text.Length);
        string within = text[statement.Start..Math.Max(statement.Start, Math.Min(text.Length, Math.Max(statement.End, caret)))];
        List<SqlText.Token> tokens = SqlText.Tokens(within, kind);
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Word is not ("FROM" or "JOIN" or "UPDATE" or "INTO" or ","))
            {
                continue;
            }
            int at = i + 1;
            if (at >= tokens.Count || NameOf(within, tokens[at]) is not { } name)
            {
                continue;
            }
            while (at + 1 < tokens.Count && tokens[at + 1].Word == ".")
            {
                // Netezza's DB..TABLE leaves the schema between the dots empty, so the name after both dots is the table.
                if (kind == DatabaseKind.Netezza && at + 3 < tokens.Count && tokens[at + 2].Word == "."
                    && NameOf(within, tokens[at + 3]) is { } dotted)
                {
                    name = dotted;
                    at += 3;
                    continue;
                }
                if (at + 2 >= tokens.Count || NameOf(within, tokens[at + 2]) is not { } part)
                {
                    break;
                }
                name = part;
                at += 2;
            }
            // Cosmos DB's FROM names an alias of the console's container, which a database of one container reads as it.
            if ((Find(catalog, name) ?? (kind == DatabaseKind.CosmosDb && catalog.Tables is [var only] ? only : null)) is not { } table)
            {
                continue;
            }
            named[name] = table;
            int alias = at + 1 < tokens.Count && tokens[at + 1].Word == "AS" ? at + 2 : at + 1;
            if (alias < tokens.Count && NameOf(within, tokens[alias]) is { } given && (tokens[alias].Quoted || !Reserved(tokens[alias].Word)))
            {
                named[given] = table;
            }
        }
        return named;
    }

    /// <summary>Whether a word is the statement's own rather than an alias's: a keyword, or a join's or clause's word.</summary>
    private static bool Reserved(string word) => Common.Any(k => k.Split(' ')[0] == word)
        || word is "LEFT" or "RIGHT" or "INNER" or "OUTER" or "CROSS" or "FULL" or "WHERE" or "ON" or "SET" or "VALUES" or "ORDER" or "GROUP" or "LIMIT";

    /// <summary>A token's name as written, a quoted one's within its quotes; null for a symbol.</summary>
    private static string? NameOf(string text, SqlText.Token token)
    {
        if (token.Quoted)
        {
            return token.Word;
        }
        if (token.Word.Length > 0 && (char.IsLetter(token.Word[0]) || token.Word[0] == '_'))
        {
            return text[token.Start..token.End];
        }
        return null;
    }
}
