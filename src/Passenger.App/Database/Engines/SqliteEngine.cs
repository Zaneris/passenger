using System.Text.RegularExpressions;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>SQLite: a file of its own, opened through Microsoft.Data.Sqlite.</summary>
public sealed partial class SqliteEngine : SqlEngine
{
    public override IReadOnlySet<string> Reserves => ReservedWords.Sqlite;

    public override DatabaseKind Kind => DatabaseKind.Sqlite;

    public override Words Title => Words.Verbatim("SQLite");

    public override string Offered => "SQLite";

    /// <summary>No server: the number the dialog's hidden port field holds, which any port would do as.</summary>
    public override int Port => 3306;

    public override bool IsFile => true;

    public override string? XpoProvider => "SQLite";

    public override bool NamesConnection(string type) => type.Contains("Sqlite", StringComparison.OrdinalIgnoreCase);

    public override bool HoldsTypes => false;

    /// <summary>SQLite's pragmas that, given nothing, read what they name; any other, or one given a value, changes it.</summary>
    private static readonly HashSet<string> ReadingPragmas =
    [
        "ANALYSIS_LIMIT", "APPLICATION_ID", "AUTO_VACUUM", "AUTOMATIC_INDEX", "BUSY_TIMEOUT", "CACHE_SIZE", "CACHE_SPILL", "CELL_SIZE_CHECK",
        "CHECKPOINT_FULLFSYNC", "COLLATION_LIST", "COMPILE_OPTIONS", "DATA_STORE_DIRECTORY", "DATA_VERSION", "DATABASE_LIST", "DEFER_FOREIGN_KEYS",
        "ENCODING", "FOREIGN_KEY_CHECK", "FOREIGN_KEYS", "FREELIST_COUNT", "FULLFSYNC", "FUNCTION_LIST", "HARD_HEAP_LIMIT", "IGNORE_CHECK_CONSTRAINTS",
        "INTEGRITY_CHECK", "JOURNAL_MODE", "JOURNAL_SIZE_LIMIT", "LEGACY_ALTER_TABLE", "LOCKING_MODE", "MAX_PAGE_COUNT", "MMAP_SIZE", "MODULE_LIST",
        "PAGE_COUNT", "PAGE_SIZE", "PRAGMA_LIST", "QUERY_ONLY", "QUICK_CHECK", "READ_UNCOMMITTED", "RECURSIVE_TRIGGERS", "REVERSE_UNORDERED_SELECTS",
        "SCHEMA_VERSION", "SECURE_DELETE", "SOFT_HEAP_LIMIT", "STATS", "SYNCHRONOUS", "TABLE_LIST", "TEMP_STORE", "TEMP_STORE_DIRECTORY", "THREADS",
        "TRUSTED_SCHEMA", "USER_VERSION", "WAL_AUTOCHECKPOINT", "WRITABLE_SCHEMA",
    ];

    /// <summary>SQLite's pragmas that read what their argument names, written as a call: table_info(orders).</summary>
    private static readonly HashSet<string> AskingPragmas =
        ["TABLE_INFO", "TABLE_XINFO", "TABLE_LIST", "INDEX_INFO", "INDEX_XINFO", "INDEX_LIST", "FOREIGN_KEY_LIST", "FOREIGN_KEY_CHECK", "INTEGRITY_CHECK", "QUICK_CHECK"];

    public override bool BacktickNames => true;

    public override bool BracketNames => true;

    public override bool BracketedParameters => true;

    public override bool EndCommits => true;

    public override bool NumbersPlaces => true;

    public override (IReadOnlySet<string> Reading, IReadOnlySet<string> Asking) Pragmas => (ReadingPragmas, AskingPragmas);

    /// <summary>Its functions that load code or read and write files.</summary>
    public override IReadOnlyDictionary<string, SqlEffect> DoingFunctions => Doing;

    private static readonly Dictionary<string, SqlEffect> Doing = new()
    {
        ["LOAD_EXTENSION"] = SqlEffect.ChangesSchema, ["FTS3_TOKENIZER"] = SqlEffect.ChangesSchema, ["READFILE"] = SqlEffect.ChangesData,
        ["WRITEFILE"] = SqlEffect.ChangesData, ["FSDIR"] = SqlEffect.ChangesData, ["EDIT"] = SqlEffect.ChangesData,
    };

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "AUTOINCREMENT", "PRAGMA", "REPLACE INTO", "GLOB", "WITHOUT ROWID", "EXPLAIN QUERY PLAN"];

    public override string TruthLiteral(bool truth) => truth ? "1" : "0";

    public override string IntegerType => "INTEGER";

    public override string DecimalType(int precision, int scale) => "REAL";

    /// <summary>Text, which it takes by its column's affinity; a boolean's as one.</summary>
    public override Type ImportedAs(Type type, string name) => name.Contains("bool", StringComparison.OrdinalIgnoreCase) ? typeof(bool) : typeof(string);

    public override bool MakesKeysWithTable => true;

    public override bool KeepsMakingStatement => true;

    public override IReadOnlyList<string> PrimaryKeyChanged(string table, TableShape now, TableShape was) =>
        [$"-- SQLite cannot change the primary key of a table in place: make the table again with it as the source has it"];

    public override string KeyDropped(string table, ForeignKeyShape key) => $"-- SQLite cannot drop the foreign key {key.Name} from a table: make the table again without it";

    /// <summary>Its whole statement, where it holds more than its columns.</summary>
    public override string IndexMade(string made, IndexShape index) => index.Definition;

    public override string IndexDropped(string table, string schema, IndexShape index) => $"DROP INDEX {QuotedName(index.Name)}";

    /// <summary>Its whole statement, made again under the target's name.</summary>
    public override IReadOnlyList<string> ViewMade(string name, string body, bool exists) =>
        [.. exists ? [$"DROP VIEW {name}"] : Array.Empty<string>(), $"CREATE VIEW {name}{body[SchemaCompare.NameEnd(body, "VIEW")..]}"];

    /// <summary>Dropped and made again.</summary>
    public override IReadOnlyList<string> TriggerMade(string name, string table, string definition, bool exists) =>
        [.. exists ? [TriggerDropped(name, table)] : Array.Empty<string>(), definition];

    /// <summary>A file's database has no schema of a name.</summary>
    public override bool NamesSchemas => false;

    /// <summary>The names its numbers' columns are declared by; a column of a name neither these nor a boolean's (a DATE's, a
    /// STRING's) may well hold text.</summary>
    private static readonly HashSet<string> Numbers = new(StringComparer.OrdinalIgnoreCase)
    {
        "INT", "INTEGER", "TINYINT", "SMALLINT", "MEDIUMINT", "BIGINT", "UNSIGNED BIG INT", "INT2", "INT8", "REAL", "DOUBLE", "DOUBLE PRECISION", "FLOAT", "NUMERIC", "DECIMAL",
    };

    /// <summary>A number of any kind, as an INTEGER's column keeps one with a fraction too; or true or false.</summary>
    public override ColumnTakes? Takes(string type) => Named(type) is var named && Numbers.Contains(named) ? ColumnTakes.Number
        : named.Equals("BOOLEAN", StringComparison.OrdinalIgnoreCase) || named.Equals("BOOL", StringComparison.OrdinalIgnoreCase) ? ColumnTakes.TrueOrFalse : null;

    /// <summary>Digits, a point and an exponent, between spaces: what its affinity makes a number, any other text staying text.</summary>
    public override bool ReadsNumber(string text, bool whole) => NumberText().IsMatch(text);

    [GeneratedRegex(@"^[ \t\n\v\f\r]*[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?[ \t\n\v\f\r]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberText();

    public override bool KeepsUnfitValues => true;
}
