using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>DuckDB: a file of its own, or a database in memory, through DuckDB.NET and the engine Passenger downloads.</summary>
public sealed partial class DuckDbEngine : SqlEngine
{
    public override DatabaseKind Kind => DatabaseKind.DuckDb;

    public override Words Title => Words.Verbatim("DuckDB");

    public override string Offered => "DuckDB";

    /// <summary>No server: the number the dialog's hidden port field holds, which any port would do as.</summary>
    public override int Port => 3306;

    public override bool IsFile => true;

    public override bool ReadsFolderFiles => true;

    public override bool NamesConnection(string type) => type.Contains("DuckDB", StringComparison.OrdinalIgnoreCase);

    /// <summary>DuckDB's own reads: SUMMARIZE, a query written from its FROM, PIVOT and UNPIVOT.</summary>
    private static readonly HashSet<string> OwnReadingWords = ["SUMMARIZE", "FROM", "PIVOT", "UNPIVOT"];

    /// <summary>DuckDB's pragmas that, given nothing, read; every other changes a setting or the database.</summary>
    private static readonly HashSet<string> ReadingPragmas =
        ["DATABASE_LIST", "SHOW_TABLES", "SHOW_TABLES_EXPANDED", "SHOW_DATABASES", "VERSION", "PLATFORM", "DATABASE_SIZE", "FUNCTIONS", "COLLATIONS", "USER_AGENT", "METADATA_INFO"];

    /// <summary>DuckDB's pragmas that read what their argument names, written as a call: table_info('orders').</summary>
    private static readonly HashSet<string> AskingPragmas = ["TABLE_INFO", "SHOW", "STORAGE_INFO", "METADATA_INFO"];

    public override bool NestsComments => true;

    public override bool DollarQuotes => true;

    public override bool EscapeStrings => true;

    public override bool PostgresOperators => true;

    /// <summary>Its statements run as written, its own placeholders its own to read.</summary>
    public override bool BindsParameters => false;

    public override IReadOnlySet<string> ReadingWords => OwnReadingWords;

    public override (IReadOnlySet<string> Reading, IReadOnlySet<string> Asking) Pragmas => (ReadingPragmas, AskingPragmas);

    /// <summary>Its functions that set its logging, profiling or parser, checkpoint, write its log, run SQL or plans the
    /// statement does not show, or read memory by its address.</summary>
    public override IReadOnlyDictionary<string, SqlEffect> DoingFunctions => Doing;

    private static readonly Dictionary<string, SqlEffect> Doing = new()
    {
        ["ENABLE_LOGGING"] = SqlEffect.ChangesSchema, ["DISABLE_LOGGING"] = SqlEffect.ChangesSchema, ["ENABLE_PROFILING"] = SqlEffect.ChangesSchema,
        ["DISABLE_PROFILING"] = SqlEffect.ChangesSchema, ["ENABLE_PEG_PARSER"] = SqlEffect.ChangesSchema, ["DISABLE_PEG_PARSER"] = SqlEffect.ChangesSchema,
        ["CHECKPOINT"] = SqlEffect.ChangesSchema, ["FORCE_CHECKPOINT"] = SqlEffect.ChangesSchema, ["TRUNCATE_DUCKDB_LOGS"] = SqlEffect.ChangesData,
        ["WRITE_LOG"] = SqlEffect.ChangesData, ["SETSEED"] = SqlEffect.Session, ["QUERY"] = SqlEffect.ChangesData,
        ["JSON_EXECUTE_SERIALIZED_SQL"] = SqlEffect.ChangesData, ["ARROW_SCAN"] = SqlEffect.ChangesData, ["ARROW_SCAN_DUMB"] = SqlEffect.ChangesData,
    };

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "QUALIFY", "PIVOT", "UNPIVOT", "EXCLUDE", "REPLACE", "SUMMARIZE", "DESCRIBE", "ATTACH", "COPY", "EXPLAIN",
            "read_parquet", "read_csv", "read_json", "GROUP BY ALL", "ORDER BY ALL", "ASOF JOIN"];

    public override string BytesLiteral(byte[] bytes) => $"unhex('{Convert.ToHexString(bytes)}')";
}
