using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Statements that change a table that is there: its columns, its keys and its rules. SQLite adds and drops a column by itself;
/// what else changes is written into its own declaration of the table, as it says a program may (sqlite.org/lang_altertable.html), and
/// only a key its rows are kept by has the table made anew.</summary>
internal sealed partial class Session
{
    private Table Altered(SchemaObjectName name) => IsPlain(name) && Catalog.Find(name.BaseIdentifier.Value) is { } table ? table
        : throw new SqlFault(4902, $"Cannot find the object \"{string.Join('.', name.Identifiers.Select(each => each.Value))}\" because it does not exist or you do not have permissions.");

    private static SqlFault Dependent(string on, string statement, string column) => new(5074, on) { Then = [new(4922, $"ALTER TABLE {statement} COLUMN {column} failed because one or more objects access this column.")] };

    private Action Added(AlterTableAddTableElementStatement add)
    {
        Table table = Altered(add.SchemaObjectName);
        if (add.Definition.Indexes.Count > 0)
        {
            throw Binder.No(add);
        }
        List<Column> columns = [.. table.Columns], fresh = [];
        List<(ConstraintDefinition Rule, Column? Of)> rules = [];
        foreach (ColumnDefinition each in add.Definition.ColumnDefinitions)
        {
            Column column = Declared(each, table.Name, columns);
            if (column.IsIdentity || each.Constraints.Any(rule => rule is UniqueConstraintDefinition { IsPrimaryKey: true }))
            {
                throw Binder.No(each);
            }
            columns.Add(column);
            fresh.Add(column);
            rules.AddRange(each.Constraints.Where(rule => rule is not (NullableConstraintDefinition or DefaultConstraintDefinition)).Select(rule => (rule, (Column?)column)));
        }
        foreach (ConstraintDefinition rule in add.Definition.TableConstraints)
        {
            if (rule is DefaultConstraintDefinition { Column: { } to } preset)
            {
                int at = columns.FindIndex(each => each.Name.Equals(to.Value, StringComparison.OrdinalIgnoreCase));
                Column has = at < 0 ? throw SqlFault.NoColumn(to.Value) : columns[at];
                string called = preset.ConstraintIdentifier?.Value ?? Catalog.MadeUp("DF", table.Name, has.Name);
                columns[at] = has.Default is null && !IsTaken(called) ? has with { Default = Words(preset.Expression), Called = called } : throw (has.Default is null ? Taken(called) : SqlFault.Unmade(1781, "Column already has a DEFAULT bound to it."));
                _ = Preset(columns[at], new Binder(this) { IsInline = true });
                continue;
            }
            rules.Add((rule, null));
        }
        List<Key> keys = [.. table.Keys];
        foreach ((ConstraintDefinition rule, Column? of) in rules)
        {
            Key key = Ruled(rule, of, table with { Columns = columns, Keys = keys });
            // The rows stay in the order they are in: a key that comes later is an index beside them.
            keys.Add(key.Kind == KeyKind.Primary ? key with { Theirs = [] } : key);
        }
        List<Key> made = keys[table.Keys.Count..];
        if (made.Find(each => each.Kind == KeyKind.Primary) is { } primary && primary.Columns.Any(name => columns.Find(each => each.Name == name)!.IsNull))
        {
            throw SqlFault.Unmade(8111, $"Cannot define PRIMARY KEY constraint on nullable column in table '{table.Name}'.");
        }
        Table after = table with { Columns = columns, Keys = keys };
        bool withValues = add.Definition.ColumnDefinitions.Any(each => each.DefaultConstraint is { WithValues: true }), isTrusted = add.ExistingRowsCheckEnforcement != ConstraintEnforcement.NoCheck;
        return () =>
        {
            fresh.ForEach(each => Add(table, each, withValues));
            if (made.Exists(each => each.Clause is not null))
            {
                Redeclare(after);
            }
            made.ForEach(each => Prepare(after, each));
            Catalog.Keep(after);
            Catalog.Refresh();
            fresh.FindAll(each => each.Type.Kind == SqlKind.RowVersion).ForEach(each => MarkAll(after, each));
            Mark(after);
            if (isTrusted)
            {
                made.ForEach(each => Hold(after, each));
            }
        };
    }

    private void Add(Table table, Column column, bool withValues)
    {
        string preset = string.Empty;
        if (!column.IsNull || withValues)
        {
            if (column.Default is null && column.Type.Kind != SqlKind.RowVersion && store.One($"SELECT 1 FROM {Catalog.Quoted(table.Name)} LIMIT 1") is not null)
            {
                throw new SqlFault(4901, $"ALTER TABLE only allows columns to be added that can contain nulls, or have a DEFAULT definition specified, or the column being added is an identity or timestamp column, or alternatively if none of the previous conditions are satisfied the table must be empty to allow addition of this column. Column '{column.Name}' cannot be added to non-empty table '{table.Name}' because it does not satisfy these conditions.");
            }
            // SQLite wants a value even where there is no row to have it.
            Binder binder = new(this) { IsInline = true };
            object? value = column.Default is null ? Empty(column.Type) : store.One($"SELECT {Preset(column, binder).Sql}");
            preset = $" DEFAULT ({binder.Value(value, column.Type).Sql})";
        }
        // SQLite holds every row to every rule again as it adds one that takes no NULL.
        Unchecked(() => store.Run($"ALTER TABLE {Catalog.Quoted(table.Name)} ADD COLUMN {Declaration(column)}{preset}"));

        static object Empty(SqlType type) => Catalog.Kept(type) switch { "INTEGER" => 0L, "REAL" => 0d, "BLOB" => Array.Empty<byte>(), _ => string.Empty };
    }

    /// <summary>Makes what a key needs beside the table: its index, or one over the columns it leads to, as SQLite follows a key to none
    /// whose index has something in NULL's place.</summary>
    private void Prepare(Table table, Key key)
    {
        if (key.Kind is KeyKind.Primary or KeyKind.Unique)
        {
            Unite(table, key, () => store.Run(Indexed(table, key)));
        }
        else if (key.Kind == KeyKind.Foreign && (table.Name == key.Table ? table : Catalog.Find(key.Table!)) is { } to && Candidate(to, key.Theirs!) is { Kind: not KeyKind.Primary } met && met.Columns.Any(name => to!.Of(name)!.IsNull))
        {
            store.Run($"CREATE UNIQUE INDEX IF NOT EXISTS {Catalog.Quoted(Beside(to, met))} ON {Catalog.Quoted(to.Name)} ({Listed(met.Columns)})");
        }
    }

    private static string Beside(Table table, Key key) => $"~{Physical(table, key)}";

    /// <summary>The key of a table that a foreign key's columns can lead to: one of just those, in their order.</summary>
    private static Key? Candidate(Table table, IReadOnlyList<string> columns) =>
        table.Keys.FirstOrDefault(each => each.Kind is KeyKind.Primary or KeyKind.Unique or KeyKind.UniqueIndex && each is not { Kind: KeyKind.UniqueIndex, Clause: not null } && each.Columns.SequenceEqual(columns, StringComparer.OrdinalIgnoreCase));

    /// <summary>Makes an index whose rows must be one of a kind, and names two that aren't where it can't be.</summary>
    private void Unite(Table table, Key key, Action make)
    {
        try
        {
            make();
        }
        catch (SqliteFault fault) when ((fault.Code & 0xFF) == Native.Constraint)
        {
            string columns = string.Join(',', key.Columns.Select(Catalog.Quoted));
            object?[] twice = store.Ask($"SELECT {columns} FROM {Catalog.Quoted(table.Name)} GROUP BY {columns} HAVING COUNT(*)>1 LIMIT 1").First();
            string values = string.Join(", ", twice.Select((each, i) => each is null ? "<NULL>" : (string)Conversions.To(each, table.Of(key.Columns[i])!.Type, SqlType.LongWide)!));
            string message = $"The CREATE UNIQUE INDEX statement terminated because a duplicate key was found for the object name '{table.Shown}' and the index name '{key.Name}'. The duplicate key value is ({values}).";
            throw key.Kind == KeyKind.UniqueIndex ? new SqlFault(1505, message) { IsTerminated = true } : new SqlFault(SqlFault.Unmade(1505, message)) { IsTerminated = true };
        }
    }

    /// <summary>Holds the rows that are there to a rule that came after them.</summary>
    private void Hold(Table table, Key key)
    {
        if (key.Kind == KeyKind.Foreign && IsMissing(table, key))
        {
            throw Conflict("ALTER TABLE", OfKey(key, table), key.Name, $"dbo.{key.Table}", key.Theirs!);
        }
        if (key.Kind == KeyKind.Check && store.One($"SELECT 1 FROM {Catalog.Quoted(table.Name)} WHERE NOT ({key.Clause![(key.Clause!.IndexOf(Checks, StringComparison.Ordinal) + Checks.Length)..]} LIMIT 1") is not null)
        {
            throw Conflict("ALTER TABLE", "CHECK", key.Name, table.Shown, key.Columns);
        }
    }

    /// <summary>Writes a table's declaration anew, its rows as they are. What a column was added with stands in the declaration alone until its
    /// rows are written, so they are first.</summary>
    private void Redeclare(Table table)
    {
        const string Of = "type='table' AND name=?1 COLLATE NOCASE";
        if (store.One($"SELECT sql FROM sqlite_schema WHERE {Of}", table.Name) is string before && before.Contains(" DEFAULT (", StringComparison.Ordinal))
        {
            // Any but a column the rows are kept by, which one that was added never is.
            string some = Catalog.Quoted(table.Columns.First(each => table.Primary is not { Theirs: null } kept || !kept.Columns.Contains(each.Name, StringComparer.OrdinalIgnoreCase)).Name);
            Unchecked(() => store.Run($"UPDATE {Catalog.Quoted(table.Name)} SET {some}={some}"));
        }
        long version = (long)store.One("PRAGMA schema_version")!;
        store.Run("PRAGMA writable_schema=ON");
        try
        {
            store.Run($"UPDATE sqlite_schema SET sql=?2 WHERE {Of}", table.Name, Composed(table, table.Name));
            store.Run($"PRAGMA schema_version={(version + 1).ToString(CultureInfo.InvariantCulture)}");
        }
        finally
        {
            store.Run("PRAGMA writable_schema=RESET");
        }
        // Read once here: a declaration that can't be is taken back with the statement.
        _ = store.One($"SELECT 1 FROM {Catalog.Quoted(table.Name)} LIMIT 1");
    }

    /// <summary>Writes rows as they are, those among them that a rule made WITH NOCHECK let be.</summary>
    private void Unchecked(Action work)
    {
        store.Run("PRAGMA ignore_check_constraints=ON");
        try
        {
            work();
        }
        finally
        {
            store.Run("PRAGMA ignore_check_constraints=OFF");
        }
    }

    /// <summary>Makes a table anew without the key its rows are kept by, and puts them in.</summary>
    private void Rebuild(Table was, Table table)
    {
        const string Meanwhile = "~anew";
        List<string> indexes = [.. store.Ask("SELECT sql FROM sqlite_schema WHERE type='index' AND sql IS NOT NULL AND tbl_name=?1 COLLATE NOCASE", was.Name).Select(row => (string)row[0]!)];
        string columns = Listed(table.Columns.Select(each => each.Name));
        store.Run(Composed(table, Meanwhile));
        Unchecked(() => store.Run($"INSERT INTO {Catalog.Quoted(Meanwhile)} ({columns}) SELECT {columns} FROM {Catalog.Quoted(was.Name)}"));
        store.Run($"DROP TABLE {Catalog.Quoted(was.Name)}");
        store.Run($"ALTER TABLE {Catalog.Quoted(Meanwhile)} RENAME TO {Catalog.Quoted(was.Name)}");
        indexes.ForEach(each => store.Run(each));
    }

    private Action Dropped(AlterTableDropTableElementStatement drop)
    {
        Table was = Altered(drop.SchemaObjectName), table = was;
        List<Column> gone = [];
        TableElementType type = TableElementType.Constraint;
        foreach (AlterTableDropTableElement each in drop.AlterTableDropTableElements)
        {
            type = each.TableElementType == TableElementType.NotSpecified ? type : each.TableElementType;
            string name = each.Name.Value;
            switch (type)
            {
                case TableElementType.Column when table.Of(name) is { } column:
                    if (table.Keys.FirstOrDefault(key => key.Columns.Contains(column.Name, StringComparer.OrdinalIgnoreCase)) is { } holds)
                    {
                        throw Dependent(On(holds, column.Name), "DROP", column.Name);
                    }
                    if (column.Default is not null)
                    {
                        throw Dependent($"The object '{column.Called}' is dependent on column '{column.Name}'.", "DROP", column.Name);
                    }
                    gone.Add(column);
                    table = table with { Columns = [.. table.Columns.Except([column])] };
                    break;
                case TableElementType.Constraint when table.Keys.FirstOrDefault(key => key.Kind is not (KeyKind.Index or KeyKind.UniqueIndex) && key.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } key:
                    if (key.Kind is KeyKind.Primary or KeyKind.Unique && Children(was).FirstOrDefault(child => Candidate(was, child.Key.Theirs!) == key) is { Child: { } child, Key: { } leads })
                    {
                        throw new SqlFault(3725, $"The constraint '{key.Name}' is being referenced by table '{child.Name}', foreign key constraint '{leads.Name}'.") { Then = [Undropped()] };
                    }
                    table = table with { Keys = [.. table.Keys.Except([key])] };
                    break;
                case TableElementType.Constraint when table.Columns.FirstOrDefault(column => name.Equals(column.Called, StringComparison.OrdinalIgnoreCase)) is { } preset:
                    table = table with { Columns = [.. table.Columns.Select(column => column == preset ? column with { Default = null, Called = null } : column)] };
                    break;
                case TableElementType.Column or TableElementType.Constraint when each.IsIfExists:
                    break;
                case TableElementType.Column:
                    throw new SqlFault(4924, $"ALTER TABLE DROP COLUMN failed because column '{name}' does not exist in table '{table.Name}'.");
                case TableElementType.Constraint:
                    throw new SqlFault(3728, $"'{name}' is not a constraint.") { Then = [Undropped()] };
                default:
                    throw Binder.No(each);
            }
        }
        List<Key> lost = [.. was.Keys.Except(table.Keys)];
        bool isKept = lost.Exists(each => each is { Kind: KeyKind.Primary, Theirs: null });
        if (isKept && Children(was).Any())
        {
            throw Binder.No(drop);
        }
        return () =>
        {
            Unmark(table.Name);
            gone.ForEach(each => store.Run($"ALTER TABLE {Catalog.Quoted(table.Name)} DROP COLUMN {Catalog.Quoted(each.Name)}"));
            foreach (Key each in lost.Where(each => each.Kind == KeyKind.Unique || each is { Kind: KeyKind.Primary, Theirs: not null }))
            {
                store.Run($"DROP INDEX {Catalog.Quoted(Physical(was, each))}");
                store.Run($"DROP INDEX IF EXISTS {Catalog.Quoted(Beside(was, each))}");
            }
            if (isKept)
            {
                Rebuild(was, table);
            }
            else if (lost.Exists(each => each.Clause is not null))
            {
                Redeclare(table);
            }
            Mark(table);
            Catalog.Keep(table);
        };

        static SqlFault Undropped() => new(3727, "Could not drop constraint. See previous errors.");
    }

    private static string On(Key key, string column) => $"The {(key.Kind is KeyKind.Index or KeyKind.UniqueIndex ? "index" : "object")} '{key.Name}' is dependent on column '{column}'.";

    private Action Changed(AlterTableAlterColumnStatement alter)
    {
        Table table = Altered(alter.SchemaObjectName);
        string name = alter.ColumnIdentifier.Value;
        Column was = table.Of(name) ?? throw new SqlFault(4924, $"ALTER TABLE ALTER COLUMN failed because column '{name}' does not exist in table '{table.Name}'.");
        if (alter.DataType is null || alter.Collation is not null || alter.Encryption is not null || alter.StorageOptions is not null || alter.GeneratedAlways is not null || alter.AlterTableAlterColumnOption is not (AlterTableAlterColumnOption.NoOptionDefined or AlterTableAlterColumnOption.Null or AlterTableAlterColumnOption.NotNull))
        {
            throw Binder.No(alter);
        }
        SqlType type = Binder.TypeOf(alter.DataType, SqlType.Of, bare: 1);
        Column now = was with { Type = type, IsNull = alter.AlterTableAlterColumnOption != AlterTableAlterColumnOption.NotNull };
        // A text that may only grow is the one change what depends on it lets pass.
        bool isGrown = type.Kind == was.Type.Kind && type.Kind is SqlKind.VarChar or SqlKind.NVarChar or SqlKind.VarBinary && (type.IsMax || !was.Type.IsMax && type.Length >= was.Type.Length);
        if (table.Keys.FirstOrDefault(key => key.Columns.Contains(was.Name, StringComparer.OrdinalIgnoreCase) && (!isGrown || now.IsNull != was.IsNull || key.Kind == KeyKind.Foreign)) is { } holds)
        {
            throw Dependent(On(holds, was.Name), "ALTER", was.Name);
        }
        if (Children(table).FirstOrDefault(child => child.Key.Theirs!.Contains(was.Name, StringComparer.OrdinalIgnoreCase)) is { Key: { } leads })
        {
            throw Dependent(On(leads, was.Name), "ALTER", was.Name);
        }
        if (was.Default is not null && type.Kind != was.Type.Kind)
        {
            throw Dependent($"The object '{was.Called}' is dependent on column '{was.Name}'.", "ALTER", was.Name);
        }
        if (was.IsIdentity && !type.IsWhole && type is not { Kind: SqlKind.Decimal, Scale: 0 })
        {
            throw Binder.No(alter);
        }
        _ = Binder.Cast(new Bound("NULL", was.Type), type);
        Table after = table with { Columns = [.. table.Columns.Select(each => each == was ? now : each)] };
        return () =>
        {
            List<object?[]> rows = isGrown && now.IsNull ? [] : Made(table, was, now);
            if (Declaration(now) != Declaration(was))
            {
                Redeclare(after);
            }
            IReadOnlyList<string> locator = table.Locator;
            string write = $"UPDATE {Catalog.Quoted(table.Name)} SET {Catalog.Quoted(was.Name)}=?1 WHERE {string.Join(" AND ", locator.Select((each, i) => $"{Row(each)}=?{(i + 2).ToString(CultureInfo.InvariantCulture)}"))}";
            Unchecked(() =>
            {
                foreach (object?[] each in type == was.Type || isGrown ? [] : rows)
                {
                    store.Heed();
                    store.Run(write, each);
                }
            });
            Catalog.Keep(after);
        };
    }

    /// <summary>A column's values made another's, each with what names its row: all of them before the first is written.</summary>
    private List<object?[]> Made(Table table, Column was, Column now)
    {
        List<object?[]> rows = [];
        foreach (object?[] row in store.Ask($"SELECT {string.Join(',', table.Locator.Prepend(was.Name).Select(Row))} FROM {Catalog.Quoted(table.Name)}"))
        {
            try
            {
                rows.Add([Fit(row[0], was.Type, now, table, "UPDATE"), .. row[1..]]);
            }
            catch (SqlFault fault)
            {
                const string Cut = "Truncated value: '";
                int at = fault.Message.IndexOf(Cut, StringComparison.Ordinal);
                throw new SqlFault(fault.Number, at < 0 ? fault.Message : $"{fault.Message[..at]}{Cut}'.", fault.Grade) { IsTerminated = true };
            }
        }
        return rows;
    }

    /// <summary>A rule is put in force again, which it is here all along; none can be put out of force.</summary>
    private Action Enforced(AlterTableConstraintModificationStatement enforce)
    {
        Table table = Altered(enforce.SchemaObjectName);
        if (enforce.ConstraintEnforcement != ConstraintEnforcement.Check || !enforce.All && enforce.ConstraintNames.Any(name => !table.Keys.Any(key => key.Name.Equals(name.Value, StringComparison.OrdinalIgnoreCase))))
        {
            throw Binder.No(enforce);
        }
        List<Key> held = enforce.ExistingRowsCheckEnforcement != ConstraintEnforcement.Check ? [] : [.. table.Keys.Where(key => enforce.All || enforce.ConstraintNames.Any(name => key.Name.Equals(name.Value, StringComparison.OrdinalIgnoreCase)))];
        return () => held.ForEach(each => Hold(table, each));
    }
}
