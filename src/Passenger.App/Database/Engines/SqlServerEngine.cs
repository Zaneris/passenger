using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>SQL Server and Azure SQL, through Microsoft.Data.SqlClient.</summary>
public sealed partial class SqlServerEngine : SqlEngine
{
    public override IReadOnlySet<string> Reserves => ReservedWords.SqlServer;

    public override DatabaseKind Kind => DatabaseKind.SqlServer;

    public override Words Title => Words.Verbatim("SQL Server");

    public override string Offered => "SQL Server";

    public override int Port => 1433;

    public override string? XpoProvider => "MSSqlServer";

    public override bool NamesConnection(string type) => type.Contains("SqlClient", StringComparison.OrdinalIgnoreCase);

    public override bool NamesProvider(string provider) => provider.Contains("SqlServer", StringComparison.OrdinalIgnoreCase);

    public override bool TransactSql => true;

    public override string? NestedCommit => "WHILE @@TRANCOUNT > 1 COMMIT";

    public override bool NestsComments => true;

    public override bool BracketNames => true;

    public override string QuotedName(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    public override SqlVariables Variables => SqlVariables.Declared;

    /// <summary>Its own words beyond those every SQL reads.</summary>
    protected override IReadOnlyList<string> OwnKeywords { get; } = ["TOP", "OFFSET", "FETCH NEXT", "ROWS ONLY", "DECLARE", "EXEC", "OUTPUT", "MERGE", "IDENTITY", "NVARCHAR", "GO"];

    public override string TruthLiteral(bool truth) => truth ? "1" : "0";

    public override string BytesLiteral(byte[] bytes) => "0x" + Convert.ToHexString(bytes);

    public override string StringLiteral(string inside) => "N'" + inside + "'";

    public override string TextType => "nvarchar(max)";

    public override string BooleanType => "bit";

    public override string IntegerType => "bigint";

    public override string DecimalType(int precision, int scale) => $"decimal({precision.ToString(CultureInfo.InvariantCulture)},{scale.ToString(CultureInfo.InvariantCulture)})";

    public override string DateType => "date";

    public override string TimestampType(bool zoned) => zoned ? "datetimeoffset" : "datetime2";

    public override HeldReadWay HeldRead => HeldReadWay.Planned;

    public override string AddsColumn => "ADD";

    public override bool KeepsMakingStatement => true;

    public override bool SetsSequenceAsMade => true;

    public override IReadOnlyList<string> PrimaryKeyChanged(string table, TableShape now, TableShape was)
    {
        string columns = string.Join(", ", now.PrimaryKey.Select(QuotedName));
        string? named = was.PrimaryKeyName is { Length: > 0 } name ? QuotedName(name) : null;
        return [.. was.PrimaryKey.Count > 0 && named is not null ? [$"ALTER TABLE {table} DROP CONSTRAINT {named}"] : Array.Empty<string>(),
            .. now.PrimaryKey.Count > 0 ? [$"ALTER TABLE {table} ADD {(now.PrimaryKeyName is { Length: > 0 } own ? $"CONSTRAINT {QuotedName(own)} " : string.Empty)}PRIMARY KEY ({columns})"] : Array.Empty<string>()];
    }

    /// <summary>A default is a constraint of its own, which holds the column's type: dropped first, made again after.</summary>
    public override IReadOnlyList<string> ColumnChanged(string table, ColumnShape was, ColumnShape now, TableShape there)
    {
        string column = QuotedName(now.Name);
        List<string> statements = [];
        bool typed = was.Type != now.Type || was.Nullable != now.Nullable;
        bool defaulted = typed || was.Default != now.Default;
        if (defaulted && was.Default is not null && there.DefaultNames.TryGetValue(was.Name, out string? constraint))
        {
            statements.Add($"ALTER TABLE {table} DROP CONSTRAINT {QuotedName(constraint)}");
        }
        if (typed)
        {
            statements.Add($"ALTER TABLE {table} ALTER COLUMN {column} {now.Type} {(now.Nullable ? "NULL" : "NOT NULL")}");
        }
        if (defaulted && now.Default is { } given)
        {
            statements.Add($"ALTER TABLE {table} ADD DEFAULT {given} FOR {column}");
        }
        return statements;
    }

    /// <summary>With its INCLUDE and WHERE after its columns.</summary>
    public override string IndexMade(string made, IndexShape index) => $"{made} ({string.Join(", ", index.Columns.Select(QuotedName))}) {index.Definition}";

    /// <summary>Its whole statement, made or altered under the target's name.</summary>
    public override IReadOnlyList<string> ViewMade(string name, string body, bool exists) => [$"CREATE OR ALTER VIEW {name}{body[SchemaCompare.NameEnd(body, "VIEW")..]}"];

    public override IReadOnlyList<string> RoutineMade(string name, RoutineShape routine, string definition, bool exists) =>
        [$"CREATE OR ALTER {routine.Kind} {name}{definition[SchemaCompare.NameEnd(definition, routine.Kind)..]}"];

    public override IReadOnlyList<string> TriggerMade(string name, string table, string definition, bool exists) =>
        [$"CREATE OR ALTER TRIGGER {name}{definition[SchemaCompare.NameEnd(definition, "TRIGGER")..]}"];

    /// <summary>Its types beyond those every SQL names alike, and what each takes.</summary>
    private static readonly Dictionary<string, ColumnTakes> Taking = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tinyint"] = ColumnTakes.WholeNumber,
        ["bit"] = ColumnTakes.TrueOrFalse,
        ["datetime"] = ColumnTakes.DateAndTime, ["datetime2"] = ColumnTakes.DateAndTime, ["smalldatetime"] = ColumnTakes.DateAndTime,
        ["datetimeoffset"] = ColumnTakes.DateAndTime,
        ["time"] = ColumnTakes.Time,
        ["uniqueidentifier"] = ColumnTakes.Guid,
    };

    protected override IReadOnlyDictionary<string, ColumnTakes> OwnTypes => Taking;

    public override bool DropsOffset(string type) => Named(type).Equals("datetime2", StringComparison.OrdinalIgnoreCase);
}
