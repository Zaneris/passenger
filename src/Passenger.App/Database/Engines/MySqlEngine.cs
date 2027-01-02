using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>MySQL and MariaDB, through MySqlConnector: a database is its one schema.</summary>
public sealed partial class MySqlEngine : SqlEngine
{
    public override IReadOnlySet<string> Reserves => ReservedWords.MySql;

    public override DatabaseKind Kind => DatabaseKind.MySql;

    public override Words Title => DatabaseWords.MySqlOrMariaDb;

    public override string Offered => "MySQL / MariaDB";

    public override int Port => 3306;

    public override bool SchemaIsDatabase => true;

    public override string? XpoProvider => "MySql";

    public override bool NamesConnection(string type) => type.Contains("MySql", StringComparison.OrdinalIgnoreCase);

    public override bool DashCommentsNeedSpace => true;

    public override bool HashComments => true;

    public override bool BackslashEscapes => true;

    public override bool DoubleQuotesName => false;

    public override bool DoubleQuoteEscapes => true;

    public override bool BacktickNames => true;

    public override bool ExecutableComments => true;

    public override bool EscapesByMode => true;

    public override string QuotedName(string name) => "`" + name.Replace("`", "``", StringComparison.Ordinal) + "`";

    public override char? PlaceMark => '?';

    public override SqlVariables Variables => SqlVariables.Assigned;

    /// <summary>Its functions that read the server's files, lock or run its programs.</summary>
    public override IReadOnlyDictionary<string, SqlEffect> DoingFunctions => Doing;

    public override IReadOnlySet<string> ReservedActs => Reserved;

    /// <summary>INSERT() and REPLACE(), its functions on strings.</summary>
    public override IReadOnlySet<string> ActsAsFunctions => Functions;

    private static readonly Dictionary<string, SqlEffect> Doing =
        new() { ["LOAD_FILE"] = SqlEffect.ChangesData, ["GET_LOCK"] = SqlEffect.Session, ["SYS_EXEC"] = SqlEffect.ChangesData, ["SYS_EVAL"] = SqlEffect.ChangesData };

    private static readonly HashSet<string> Reserved =
        ["INSERT", "UPDATE", "DELETE", "REPLACE", "LOAD", "ALTER", "CREATE", "DROP", "GRANT", "REVOKE", "RENAME", "KILL", "PURGE", "OPTIMIZE", "LOCK", "UNLOCK"];

    private static readonly HashSet<string> Functions = ["INSERT", "REPLACE"];

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["LIMIT", "OFFSET", "AUTO_INCREMENT", "SHOW TABLES", "DESCRIBE", "REPLACE INTO", "ENGINE", "EXPLAIN"];

    public override string StringLiteral(string inside) => "'" + inside.Replace("\\", "\\\\", StringComparison.Ordinal) + "'";

    public override int MostPrecision => 65;

    public override string TimestampType(bool zoned) => "DATETIME(6)";

    public override HeldReadWay HeldRead => HeldReadWay.Prepared;

    public override bool SchemaChangesCommit => true;

    public override string NoCycle => "NOCYCLE";

    public override IReadOnlyList<string> PrimaryKeyChanged(string table, TableShape now, TableShape was)
    {
        string columns = string.Join(", ", now.PrimaryKey.Select(QuotedName));
        return [$"ALTER TABLE {table} {string.Join(", ", (was.PrimaryKey.Count > 0 ? ["DROP PRIMARY KEY"] : Array.Empty<string>()).Concat(now.PrimaryKey.Count > 0 ? [$"ADD PRIMARY KEY ({columns})"] : []))}"];
    }

    public override IReadOnlyList<string> ColumnChanged(string table, ColumnShape was, ColumnShape now, TableShape there) =>
        [$"ALTER TABLE {table} MODIFY COLUMN {SchemaCompare.Declared(Kind, now)}"];

    public override string KeyDropped(string table, ForeignKeyShape key) => $"ALTER TABLE {table} DROP FOREIGN KEY {QuotedName(key.Name)}";

    public override IReadOnlyList<string> ViewMade(string name, string body, bool exists) => [$"CREATE OR REPLACE VIEW {name} AS {body}"];

    /// <summary>Dropped and made again.</summary>
    public override IReadOnlyList<string> RoutineMade(string name, RoutineShape routine, string definition, bool exists) =>
        [.. exists ? [$"DROP {routine.Kind} {name}"] : Array.Empty<string>(), definition];

    /// <summary>Said again from its parts under the target's names.</summary>
    public override IReadOnlyList<string> TriggerMade(string name, string table, string definition, bool exists) =>
        [.. exists ? [TriggerDropped(name, table)] : Array.Empty<string>(), $"CREATE TRIGGER {name} {definition.Replace(" FOR EACH ROW ", $" ON {table} FOR EACH ROW ", StringComparison.Ordinal)}"];

    /// <summary>Its types beyond those every SQL names alike, and what each takes.</summary>
    private static readonly Dictionary<string, ColumnTakes> Taking = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tinyint"] = ColumnTakes.WholeNumber, ["mediumint"] = ColumnTakes.WholeNumber,
        ["double"] = ColumnTakes.Number,
        ["boolean"] = ColumnTakes.TrueOrFalse, ["bool"] = ColumnTakes.TrueOrFalse,
        ["datetime"] = ColumnTakes.DateAndTime, ["timestamp"] = ColumnTakes.DateAndTime,
        ["time"] = ColumnTakes.Time,
    };

    protected override IReadOnlyDictionary<string, ColumnTakes> OwnTypes => Taking;

    /// <summary>A number's type whatever its sign and width, its tinyint(1) the true or false it is read as.</summary>
    public override ColumnTakes? Takes(string type) => type.StartsWith("tinyint(1)", StringComparison.OrdinalIgnoreCase) ? ColumnTakes.TrueOrFalse
        : base.Takes(type.Replace(" unsigned", string.Empty, StringComparison.OrdinalIgnoreCase).Replace(" zerofill", string.Empty, StringComparison.OrdinalIgnoreCase));
}
