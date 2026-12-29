using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>What a database says of itself: SQL Server's own views of the tables, keys and databases there are, and the functions that look
/// one up by its name, as a script asks before it makes or drops something. Each has the columns such scripts name; one it lacks here is
/// refused as such, and so are all of them asked for by a star.</summary>
internal sealed partial class Binder
{
    private static readonly SqlType Two = new(SqlKind.Char, 2), Small = new(SqlKind.SmallInt), Tiny = new(SqlKind.TinyInt), Sixty = new(SqlKind.NVarChar, 60);

    /// <summary>A row of a view, by its columns: each a value, its type and whether the view says it may be NULL.</summary>
    private sealed record Listing(string Name, IReadOnlyList<(string Name, SqlType Type, bool IsNull)> Columns, IReadOnlyList<object?[]> Rows);

    /// <summary>One of a database's own objects by the store's name for it: a table, or a key, a rule or a default of one.</summary>
    private sealed record Listed(string Name, string Kind, string Said, string? Parent);

    private IEnumerable<Listed> Objects() => session.Catalog.Tables.SelectMany(table => (IEnumerable<Listed>)
    [
        new(table.Name, "U ", "USER_TABLE", null),
        .. table.Keys.Where(each => each.Kind is not (KeyKind.Index or KeyKind.UniqueIndex)).Select(each => each.Kind switch
        {
            KeyKind.Primary => new Listed(In(table, each.Name), "PK", "PRIMARY_KEY_CONSTRAINT", table.Name), KeyKind.Unique => new(In(table, each.Name), "UQ", "UNIQUE_CONSTRAINT", table.Name),
            KeyKind.Foreign => new(In(table, each.Name), "F ", "FOREIGN_KEY_CONSTRAINT", table.Name), _ => new(In(table, each.Name), "C ", "CHECK_CONSTRAINT", table.Name),
        }),
        .. table.Columns.Where(each => each.Default is not null).Select(each => new Listed(In(table, each.Called!), "D ", "DEFAULT_CONSTRAINT", table.Name)),
    ]).Concat(session.Catalog.Procedures.Select(each => new Listed(each, "P ", "SQL_STORED_PROCEDURE", null))).Concat(session.Catalog.Triggers.Select(each => new Listed(each.Name, OfTrigger, SaidOfTrigger, each.Table)));

    private static string In(Table table, string name) => InSchema.Of(table.Schema, name);

    /// <summary>The schemas there are, with their numbers: the server's own and the app's.</summary>
    private IEnumerable<(string Name, long Id)> Schemas => Session.Systems.Concat(session.Catalog.Schemas);

    private long SchemaOf(string kept) => Schemas.First(each => each.Name.Equals(InSchema.Schema(kept), StringComparison.OrdinalIgnoreCase)).Id;

    private const string OfTrigger = "TR", SaidOfTrigger = "SQL_TRIGGER";

    /// <summary>An object's number: any will do that is always the same for its name.</summary>
    private static long Id(string? name)
    {
        const uint Start = 2166136261, Times = 16777619;
        return name is null ? 0 : name.ToUpperInvariant().Aggregate(Start, static (id, letter) => unchecked((id ^ letter) * Times)) & int.MaxValue;
    }

    /// <summary>The view a name is of; null for none.</summary>
    private Listing? List(SchemaObjectName name)
    {
        string bare = name.BaseIdentifier.Value.ToUpperInvariant();
        string? schema = name.SchemaIdentifier?.Value.ToUpperInvariant();
        string? view = schema switch
        {
            "SYS" => $"sys.{bare}",
            "INFORMATION_SCHEMA" => $"INFORMATION_SCHEMA.{bare}",
            null or "" or "DBO" when bare is "SYSOBJECTS" or "SYSCOLUMNS" or "SYSDATABASES" && session.Catalog.Find(bare) is null => bare,
            _ => null,
        };
        bool isOfServer = view is "sys.DATABASES" or "SYSDATABASES";
        if (view is null || name.ServerIdentifier is not null || name.DatabaseIdentifier is { } database && !(isOfServer && database.Value.Equals(Instance.First, StringComparison.OrdinalIgnoreCase)) && !database.Value.Equals(session.Database, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        SqlType whole = SqlType.Int, bit = SqlType.Bit;
        IEnumerable<Table> tables = session.Catalog.Tables;
        IEnumerable<(Table Table, Column Column, long At)> columns = tables.SelectMany(table => table.Columns.Select((column, i) => (table, column, i + 1L)));
        return view switch
        {
            "sys.DATABASES" => new(view, [("name", Name, false), ("database_id", whole, false), ("state", Tiny, true), ("state_desc", Sixty, true)], [.. session.Databases.Select((each, i) => (object?[])[each, i + 1L, 0L, "ONLINE"])]),
            "sys.SCHEMAS" => new(view, [("name", Name, false), ("schema_id", whole, false), ("principal_id", whole, true)], [.. Schemas.Select(each => (object?[])[each.Name, each.Id, session.Catalog.Schema(each.Name) is null ? each.Id : 1L])]),
            "sys.IDENTITY_COLUMNS" => new(view, [("object_id", whole, false), ("name", Name, true), ("column_id", whole, false), ("is_nullable", bit, true), ("is_identity", bit, false)],
                [.. columns.Where(each => each.Column.IsIdentity).Select(each => (object?[])[Id(each.Table.Name), each.Column.Name, each.At, 0L, 1L])]),
            "sys.DEFAULT_CONSTRAINTS" => new(view, [("name", Name, false), ("object_id", whole, false), ("schema_id", whole, false), ("parent_object_id", whole, false), ("parent_column_id", whole, false), ("is_ms_shipped", bit, false)],
                [.. columns.Where(each => each.Column.Default is not null).Select(each => (object?[])[each.Column.Called, Id(In(each.Table, each.Column.Called!)), SchemaOf(each.Table.Name), Id(each.Table.Name), each.At, 0L])]),
            // Notes for a person's tools, none of which is kept.
            "sys.EXTENDED_PROPERTIES" => new(view, [("class", Tiny, false), ("major_id", whole, false), ("minor_id", whole, false), ("name", Name, false)], []),
            "SYSDATABASES" => new(view, [("name", Name, false), ("dbid", Small, true)], [.. session.Databases.Select((each, i) => (object?[])[each, i + 1L])]),
            "sys.TABLES" => new(view, [("name", Name, false), ("object_id", whole, false), ("schema_id", whole, false), ("type", Two, true), ("type_desc", Sixty, true)], [.. tables.Select(each => (object?[])[each.Bare, Id(each.Name), SchemaOf(each.Name), "U ", "USER_TABLE"])]),
            "sys.OBJECTS" => new(view, [("name", Name, false), ("object_id", whole, false), ("schema_id", whole, false), ("parent_object_id", whole, false), ("type", Two, true), ("type_desc", Sixty, true), ("is_ms_shipped", bit, false)], [.. Objects().Select(each => (object?[])[InSchema.Bare(each.Name), Id(each.Name), SchemaOf(each.Name), Id(each.Parent), each.Kind, each.Said, 0L])]),
            "sys.PROCEDURES" => new(view, [("name", Name, false), ("object_id", whole, false), ("schema_id", whole, false), ("type", Two, true), ("type_desc", Sixty, true)], [.. session.Catalog.Procedures.Select(each => (object?[])[InSchema.Bare(each), Id(each), SchemaOf(each), "P ", "SQL_STORED_PROCEDURE"])]),
            "sys.TRIGGERS" => new(view, [("name", Name, false), ("object_id", whole, false), ("parent_id", whole, false), ("type", Two, false), ("type_desc", Sixty, true), ("is_ms_shipped", bit, false), ("is_disabled", bit, false), ("is_instead_of_trigger", bit, false)],
                [.. session.Catalog.Triggers.Select(each => (object?[])[InSchema.Bare(each.Name), Id(each.Name), Id(each.Table), OfTrigger, SaidOfTrigger, 0L, each.IsOff ? 1L : 0L, each.IsInstead ? 1L : 0L])]),
            "INFORMATION_SCHEMA.ROUTINES" => new(view, [("ROUTINE_CATALOG", Name, true), ("ROUTINE_SCHEMA", Name, true), ("ROUTINE_NAME", Name, false), ("ROUTINE_TYPE", new(SqlKind.NVarChar, 20), true)], [.. session.Catalog.Procedures.Select(each => (object?[])[session.Database, InSchema.Schema(each), InSchema.Bare(each), "PROCEDURE"])]),
            "SYSOBJECTS" => new(view, [("name", Name, false), ("id", whole, false), ("xtype", Two, false), ("type", Two, true), ("uid", Small, true), ("parent_obj", whole, false)], [.. Objects().Select(each => (object?[])[InSchema.Bare(each.Name), Id(each.Name), each.Kind, each.Kind is "PK" or "UQ" ? "K " : each.Kind, SchemaOf(each.Name), Id(each.Parent)])]),
            "sys.COLUMNS" => new(view, [("object_id", whole, false), ("name", Name, true), ("column_id", whole, false), ("max_length", Small, false), ("precision", Tiny, false), ("scale", Tiny, false), ("is_nullable", bit, true), ("is_identity", bit, false), ("default_object_id", whole, false)],
                [.. columns.Select(each => (object?[])[Id(each.Table.Name), each.Column.Name, each.At, Size(each.Column.Type), Digits(each.Column.Type).Precision, Digits(each.Column.Type).Scale, each.Column.IsNull ? 1L : 0L, each.Column.IsIdentity ? 1L : 0L, each.Column.Called is { } called ? Id(In(each.Table, called)) : 0L])]),
            "SYSCOLUMNS" => new(view, [("id", whole, false), ("name", Name, true), ("colid", Small, true), ("length", Small, false), ("isnullable", whole, true)], [.. columns.Select(each => (object?[])[Id(each.Table.Name), each.Column.Name, each.At, Size(each.Column.Type), each.Column.IsNull ? 1L : 0L])]),
            "sys.INDEXES" => new(view, [("object_id", whole, false), ("name", Name, true), ("is_unique", bit, true), ("is_primary_key", bit, true), ("is_unique_constraint", bit, true)], [.. tables.SelectMany(Indexes)]),
            "sys.FOREIGN_KEYS" => new(view, [("name", Name, false), ("object_id", whole, false), ("schema_id", whole, false), ("parent_object_id", whole, false), ("referenced_object_id", whole, true)],
                [.. tables.SelectMany(table => table.Keys.Where(each => each.Kind == KeyKind.Foreign).Select(each => (object?[])[each.Name, Id(In(table, each.Name)), SchemaOf(table.Name), Id(table.Name), Id(each.Table)]))]),
            "INFORMATION_SCHEMA.TABLES" => new(view, [("TABLE_CATALOG", Name, true), ("TABLE_SCHEMA", Name, true), ("TABLE_NAME", Name, false), ("TABLE_TYPE", new(SqlKind.VarChar, 10), true)], [.. tables.Select(each => (object?[])[session.Database, each.Schema, each.Bare, "BASE TABLE"])]),
            "INFORMATION_SCHEMA.COLUMNS" => new(view, [("TABLE_CATALOG", Name, true), ("TABLE_SCHEMA", Name, true), ("TABLE_NAME", Name, false), ("COLUMN_NAME", Name, true), ("ORDINAL_POSITION", whole, true), ("IS_NULLABLE", new(SqlKind.VarChar, 3), true), ("DATA_TYPE", Name, true), ("CHARACTER_MAXIMUM_LENGTH", whole, true), ("NUMERIC_PRECISION", Tiny, true), ("NUMERIC_SCALE", whole, true)],
                [.. columns.Select(each => (object?[])[session.Database, each.Table.Schema, each.Table.Bare, each.Column.Name, each.At, each.Column.IsNull ? "YES" : "NO", each.Column.Type.Name, Letters(each.Column.Type), .. Exactly(each.Column.Type)])]),
            _ => null,
        };

        static IEnumerable<object?[]> Indexes(Table table)
        {
            IEnumerable<object?[]> all = table.Keys.Where(each => each.Kind is not (KeyKind.Foreign or KeyKind.Check))
                .Select(each => (object?[])[Id(table.Name), each.Name, each.Kind == KeyKind.Index ? 0L : 1L, each.Kind == KeyKind.Primary ? 1L : 0L, each.Kind == KeyKind.Unique ? 1L : 0L]);
            // Rows in no order of a key's are listed too, as an index without a name.
            return table.Primary is { Theirs: null } ? all : all.Prepend([Id(table.Name), null, 0L, 0L, 0L]);
        }

        static object? Letters(SqlType type) => type switch { { IsOld: true, IsWide: true } => (long)int.MaxValue / 2, { IsOld: true } => (long)int.MaxValue, { IsText: true } or { IsBinary: true } => (long)type.Length, _ => null };

        static object?[] Exactly(SqlType type) => type.IsFloat ? [Digits(type).Precision, null] : type.IsNumber && type.Kind != SqlKind.Bit ? [Digits(type).Precision, Digits(type).Scale] : [null, null];
    }

    /// <summary>How many digits a type's values have, and how many after the point, as its columns are listed.</summary>
    private static (long Precision, long Scale) Digits(SqlType type) => type.Kind switch
    {
        SqlKind.Bit => (1, 0), SqlKind.Float => (53, 0), SqlKind.Real => (24, 0), SqlKind.DateTime => (23, 3), SqlKind.SmallDateTime => (16, 0), SqlKind.Date => (10, 0),
        SqlKind.Time => (type.Scale == 0 ? 8 : 9 + type.Scale, type.Scale), SqlKind.DateTime2 => (type.Scale == 0 ? 19 : 20 + type.Scale, type.Scale),
        _ when type.IsNumber => (type.AsDecimal().Precision, type.AsDecimal().Scale), _ => (0, 0),
    };

    /// <summary>How many bytes a column of a type takes at most; -1 for max.</summary>
    private static long Size(SqlType type) => type switch
    {
        { IsOld: true } => 16, { Length: SqlType.Max } => -1, { IsText: true } => type.Length * (type.IsWide ? 2L : 1L), { IsBinary: true } => type.Length,
        { Kind: SqlKind.Bit or SqlKind.TinyInt } => 1, { Kind: SqlKind.SmallInt } => 2, { Kind: SqlKind.Int or SqlKind.Real or SqlKind.SmallMoney or SqlKind.SmallDateTime } => 4,
        { Kind: SqlKind.BigInt or SqlKind.Float or SqlKind.Money or SqlKind.DateTime } => 8, { Kind: SqlKind.Date } => 3, { Kind: SqlKind.UniqueIdentifier } => 16,
        { Kind: SqlKind.Time } => Clock(type.Scale), { Kind: SqlKind.DateTime2 } => 3 + Clock(type.Scale),
        _ => type.Precision switch { <= 9 => 5, <= 19 => 9, <= 28 => 13, _ => 17 },
    };

    private static long Clock(byte scale) => scale switch { <= 2 => 3, <= 4 => 4, _ => 5 };

    /// <summary>A view as a query's source.</summary>
    private string From(Listing listing, string name, Scope scope)
    {
        scope.Listings.Add(name);
        scope.Sources.Add((name, null, [.. listing.Columns.Select((each, i) => new Field(each.Name, new Bound($"{Catalog.Quoted(name)}.{Numbered(i)}", each.Type, each.IsNull)))]));
        string columns = string.Join(',', listing.Columns.Select((_, i) => $"column{(i + 1).ToString(CultureInfo.InvariantCulture)} AS {Numbered(i)}"));
        // One row of NULLs that is taken out again: a list of rows can't be empty to SQLite.
        IEnumerable<object?[]> rows = listing.Rows.Count == 0 ? [new object?[listing.Columns.Count]] : listing.Rows;
        string values = string.Join(',', rows.Select(row => $"({string.Join(',', row.Select((each, i) => Value(each, listing.Columns[i].Type).Sql))})"));
        return $"(SELECT {columns} FROM (VALUES {values}){(listing.Rows.Count == 0 ? " WHERE 0" : string.Empty)}) AS {Catalog.Quoted(name)}";
    }

    /// <summary>A text that is known before the statement runs, as the name of something looked up has to be.</summary>
    private string? Known(ScalarExpression given) => given switch
    {
        NullLiteral => null,
        StringLiteral text => text.Value,
        VariableReference variable when session.Variable(variable.Name) is { Value: null or string } known => (string?)known.Value,
        ParenthesisExpression inside => Known(inside.Expression),
        _ => throw No(given),
    };

    /// <summary>The object a text names, in brackets or not; null for one of another schema or none that is there.</summary>
    private Listed? Object(string? text, TSqlFragment call)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }
        SchemaObjectName? name = new TSql160Parser(initialQuotedIdentifiers: true).ParseSchemaObjectName(new StringReader(text), out IList<ParseError> errors);
        if (errors.Count > 0 || name is null || name.BaseIdentifier.Value.StartsWith('#'))
        {
            return null;
        }
        if (name.DatabaseIdentifier is { } database && !database.Value.Equals(session.Database, StringComparison.OrdinalIgnoreCase) || name.ServerIdentifier is not null)
        {
            throw No(call);
        }
        return session.Kept(name) is { } kept ? Objects().FirstOrDefault(each => each.Name.Equals(kept, StringComparison.OrdinalIgnoreCase)) : null;
    }

    /// <summary>A function that looks something of the database's up; null for another.</summary>
    private Bound? LookUp(string name, TSqlFragment call, IList<ScalarExpression> given, Scope scope)
    {
        switch (name, given.Count)
        {
            case ("OBJECT_ID", 1 or 2):
                Listed? found = Object(Known(given[0]), call);
                string? kind = given.Count == 2 ? Known(given[1]) : found?.Kind;
                return Value(found is not null && kind is not null && kind.Trim().Equals(found.Kind.Trim(), StringComparison.OrdinalIgnoreCase) ? Id(found.Name) : null, SqlType.Int);
            case ("OBJECT_NAME" or "OBJECT_SCHEMA_NAME", 1):
                return Named(Objects().DistinctBy(each => Id(each.Name)).Select(each => (name == "OBJECT_NAME" ? InSchema.Bare(each.Name) : InSchema.Schema(each.Name), Id(each.Name))));
            case ("SCHEMA_NAME", 0):
                return Value(InSchema.Usual, Name);
            case ("SCHEMA_NAME", 1):
                return Named(Schemas);
            case ("SCHEMA_ID", 0 or 1):
                string? schema = given.Count == 0 ? InSchema.Usual : Known(given[0]);
                return Value(Schemas.Where(each => each.Name.Equals(schema, StringComparison.OrdinalIgnoreCase)).Select(each => (long?)each.Id).FirstOrDefault(), SqlType.Int);
            case ("COLUMNS_UPDATED", 0):
                return Value(session.Changed(call), new SqlType(SqlKind.VarBinary, 4000));
            case ("TRIGGER_NESTLEVEL", 0):
                return Value(session.TriggerLevel, SqlType.Int);
            case ("COL_LENGTH", 2):
                Column? column = Object(Known(given[0]), call) is { Kind: "U " } table && Known(given[1]) is { } sought ? session.Catalog.Find(table.Name)!.Of(sought) : null;
                return Value(column is null ? null : Size(column.Type), Small);
            case ("DB_ID", 0 or 1):
                string? database = given.Count == 0 ? session.Database : Known(given[0]);
                int at = session.Databases.ToList().FindIndex(each => each.Equals(database, StringComparison.OrdinalIgnoreCase));
                return Value(at < 0 ? null : at + 1L, Small);
            case ("OBJECTPROPERTY", 2):
                string property = Known(given[1])?.ToUpperInvariant() ?? string.Empty;
                string? has = property switch { "ISTABLE" or "ISUSERTABLE" => "U ", "ISPRIMARYKEY" => "PK", "ISFOREIGNKEY" => "F ", "ISCHECKCNST" => "C ", "ISDEFAULTCNST" => "D ", "ISUNIQUECNST" => "UQ", "ISPROCEDURE" => "P ", "ISTRIGGER" => OfTrigger, "EXECISTRIGGERDISABLED" => null, "ISVIEW" or "ISSCALARFUNCTION" or "ISTABLEFUNCTION" => string.Empty, _ => throw No(call) };
                Bound id = Cast(Of(given[0], scope), SqlType.Int);
                if (has is null)
                {
                    IEnumerable<string> told = session.Catalog.Triggers.Select(each => $"WHEN {Id(each.Name).ToString(CultureInfo.InvariantCulture)} THEN {(each.IsOff ? 1 : 0)}");
                    return new Bound($"CASE {id.Sql} {string.Join(' ', told.DefaultIfEmpty("WHEN 0 THEN NULL"))} END", SqlType.Int);
                }
                ILookup<bool, long> all = Objects().ToLookup(each => each.Kind == has, each => Id(each.Name));
                return new Bound($"CASE WHEN {id.Sql} IN ({string.Join(',', all[true])}) THEN 1 WHEN {id.Sql} IN ({string.Join(',', all[false])}) THEN 0 END", SqlType.Int);
            default:
                return null;
        }

        // What has the number that is asked for.
        Bound Named(IEnumerable<(string Name, long Id)> all)
        {
            IEnumerable<string> named = all.Select(each => $"WHEN {each.Id.ToString(CultureInfo.InvariantCulture)} THEN {Text(each.Name)}");
            return new Bound($"CASE {Cast(Of(given[0], scope), SqlType.Int).Sql} {string.Join(' ', named.DefaultIfEmpty("WHEN 0 THEN NULL"))} END", Name);
        }
    }
}
