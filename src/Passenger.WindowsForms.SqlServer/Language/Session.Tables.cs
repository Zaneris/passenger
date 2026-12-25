using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Statements that make and change tables: each declared to SQLite with what it can hold to by itself, and written down in the
/// catalog as SQL Server has it.</summary>
internal sealed partial class Session
{
    /// <summary>Runs a statement of a table's or an index's own; false for one that isn't.</summary>
    private bool Change(TSqlStatement statement)
    {
        Action? work = statement switch
        {
            CreateTableStatement create => Made(create),
            AlterTableAddTableElementStatement { ExistingRowsCheckEnforcement: _ } add => Added(add),
            AlterTableDropTableElementStatement drop => Dropped(drop),
            DropTableStatement drop => Dropped(drop),
            CreateIndexStatement create => Made(create),
            DropIndexStatement drop => Dropped(drop),
            TruncateTableStatement truncate => Emptied(truncate),
            _ => null,
        };
        if (work is null)
        {
            return false;
        }
        _ = Writing(() =>
        {
            work();
            Catalog.Refresh();
            return 0;
        });
        return true;
    }

    private Action Made(CreateTableStatement create)
    {
        SchemaObjectName name = create.SchemaObjectName;
        string table = name.BaseIdentifier.Value;
        if (!IsPlain(name) || name.DatabaseIdentifier is { } database && !database.Value.Equals(Database, StringComparison.OrdinalIgnoreCase) || table.StartsWith('#') || table.StartsWith(Catalog.Own) || create.Definition is null || create.AsFileTable || create.SelectStatement is not null)
        {
            throw Binder.No(create);
        }
        if (Catalog.Find(table) is not null)
        {
            throw new SqlFault(2714, $"There is already an object named '{table}' in the database.");
        }
        List<Column> columns = [];
        List<(ConstraintDefinition Rule, Column? Of)> rules = [];
        foreach (ColumnDefinition each in create.Definition.ColumnDefinitions)
        {
            Column column = Declared(each, table, columns);
            columns.Add(column);
            rules.AddRange(each.Constraints.Where(rule => rule is not (NullableConstraintDefinition or DefaultConstraintDefinition)).Select(rule => (rule, (Column?)column)));
        }
        rules.AddRange(create.Definition.TableConstraints.Select(rule => (rule, (Column?)null)));
        if (create.Definition.Indexes.Count > 0 || create.Definition.SystemTimePeriod is not null)
        {
            throw Binder.No(create);
        }
        List<Key> keys = [];
        List<string> declared = [], after = [];
        bool isOrdered = false;
        foreach ((ConstraintDefinition rule, Column? of) in rules)
        {
            Key key = Ruled(rule, of, table, columns);
            keys.Add(key);
            isOrdered |= key.Kind == KeyKind.Primary && rule is UniqueConstraintDefinition { Clustered: not false };
            // A key's columns take no NULL, whatever else they say.
            columns = key.Kind == KeyKind.Primary ? [.. columns.Select(each => key.Columns.Contains(each.Name, StringComparer.OrdinalIgnoreCase) ? each with { IsNull = false } : each)] : columns;
        }
        Table made = new(table, columns, keys);
        // One kept in the order of its rows' making is named by SQLite's own number of a row, which the catalog says by its key's own name.
        bool isNumbered = made.RowNumber is not null;
        foreach (Column each in columns)
        {
            declared.Add(isNumbered && ReferenceEquals(each, made.RowNumber) ? $"{Catalog.Quoted(each.Name)} INTEGER PRIMARY KEY" : Declaration(each));
        }
        for (int i = 0; i < keys.Count; i++)
        {
            switch (keys[i].Kind)
            {
                case KeyKind.Primary when isNumbered:
                    break;
                case KeyKind.Primary when isOrdered:
                    declared.Add($"PRIMARY KEY ({Listed(keys[i].Columns)})");
                    break;
                case KeyKind.Primary:
                    after.Add(Indexed(made, keys[i]));
                    keys[i] = keys[i] with { Theirs = [] };
                    break;
                case KeyKind.Unique:
                    after.Add(Indexed(made, keys[i]));
                    break;
                case KeyKind.Foreign:
                    declared.Add(Refers(keys[i], (ForeignKeyConstraintDefinition)rules[i].Rule));
                    break;
                default:
                    declared.Add($"CONSTRAINT {Catalog.Quoted(keys[i].Name)} CHECK ({Tested((CheckConstraintDefinition)rules[i].Rule, made)})");
                    break;
            }
        }
        string sql = $"CREATE TABLE {Catalog.Quoted(table)} ({string.Join(", ", declared)}) STRICT{(isOrdered && !isNumbered ? ", WITHOUT ROWID" : string.Empty)}";
        return () =>
        {
            store.Run(sql);
            after.ForEach(each => store.Run(each));
            Catalog.Keep(made with { Keys = keys });
        };
    }

    private static string Listed(IEnumerable<string> names) => string.Join(',', names.Select(Catalog.Quoted));

    private static string Declaration(Column column) => $"{Catalog.Quoted(column.Name)} {Catalog.Kept(column.Type)}{(column.IsNull ? string.Empty : " NOT NULL")}";

    private Column Declared(ColumnDefinition each, string table, IEnumerable<Column> before)
    {
        string name = each.ColumnIdentifier.Value;
        if (before.Any(other => other.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new SqlFault(2705, $"Column names in each table must be unique. Column name '{name}' in table '{table}' is specified more than once.");
        }
        if (each.ComputedColumnExpression is not null || each.Collation is not null || each.IsRowGuidCol || each.Encryption is not null || each.StorageOptions is not null || each.GeneratedAlways is not null || each.Index is not null)
        {
            throw Binder.No(each);
        }
        SqlType type = Binder.TypeOf(each.DataType, SqlType.Of, bare: 1);
        DefaultConstraintDefinition? preset = each.DefaultConstraint ?? each.Constraints.OfType<DefaultConstraintDefinition>().FirstOrDefault();
        bool isIdentity = each.IdentityOptions is not null;
        if (isIdentity && !type.IsWhole && type is not { Kind: SqlKind.Decimal, Scale: 0 })
        {
            throw new SqlFault(2749, $"Identity column '{name}' must be of data type int, bigint, smallint, tinyint, or decimal or numeric with a scale of 0, unencrypted, and constrained to be nonnullable.");
        }
        Column column = new(name, type, !isIdentity && each.Constraints.OfType<NullableConstraintDefinition>().All(rule => rule.Nullable), isIdentity, Counted(each.IdentityOptions?.IdentitySeed), Counted(each.IdentityOptions?.IdentityIncrement), preset is null ? null : Words(preset.Expression));
        if (column.Default is not null)
        {
            // Refused now, where it can't be answered, and not as the first row is added.
            _ = Preset(column, new Binder(this) { IsInline = true });
        }
        return column;

        static long Counted(ScalarExpression? number) => number switch
        {
            null => 1,
            IntegerLiteral whole => long.Parse(whole.Value, CultureInfo.InvariantCulture),
            UnaryExpression { UnaryExpressionType: UnaryExpressionType.Negative, Expression: IntegerLiteral whole } => -long.Parse(whole.Value, CultureInfo.InvariantCulture),
            _ => throw Binder.No(number),
        };
    }

    /// <summary>A part of a statement in its own words.</summary>
    private static string Words(TSqlFragment part) => string.Concat(Enumerable.Range(part.FirstTokenIndex, part.LastTokenIndex - part.FirstTokenIndex + 1).Select(i => part.ScriptTokenStream[i].Text));

    private Key Ruled(ConstraintDefinition rule, Column? of, string table, IReadOnlyList<Column> columns)
    {
        string? named = rule.ConstraintIdentifier?.Value;
        string Known(string name) => columns.FirstOrDefault(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Name ?? throw new SqlFault(1911, $"Column name '{name}' does not exist in the target table or view.");
        switch (rule)
        {
            case UniqueConstraintDefinition unique:
                KeyKind kind = unique.IsPrimaryKey ? KeyKind.Primary : KeyKind.Unique;
                return new Key(kind, named ?? Catalog.MadeUp(unique.IsPrimaryKey ? "PK" : "UQ", table), [.. unique.Columns.Count == 0 ? [of!.Name] : unique.Columns.Select(each => Known(each.Column.MultiPartIdentifier.Identifiers[^1].Value))]);
            case ForeignKeyConstraintDefinition foreign:
                string other = foreign.ReferenceTableName.BaseIdentifier.Value;
                IReadOnlyList<Column> there = other.Equals(table, StringComparison.OrdinalIgnoreCase) ? columns : Catalog.Find(other)?.Columns ?? throw new SqlFault(1767, $"Foreign key '{named ?? "FK"}' references invalid table '{other}'.");
                IReadOnlyList<string> theirs = foreign.ReferencedTableColumns.Count > 0 ? [.. foreign.ReferencedTableColumns.Select(each => there.FirstOrDefault(column => column.Name.Equals(each.Value, StringComparison.OrdinalIgnoreCase))?.Name ?? throw new SqlFault(1770, $"Foreign key '{named ?? "FK"}' references invalid column '{each.Value}' in referenced table '{other}'."))]
                    : Catalog.Find(other)?.Primary?.Columns ?? throw new SqlFault(1773, $"Foreign key '{named ?? "FK"}' has implicit reference to object '{other}' which does not have a primary key defined on it.");
                return new Key(KeyKind.Foreign, named ?? Catalog.MadeUp("FK", table), [.. foreign.Columns.Count == 0 ? [of!.Name] : foreign.Columns.Select(each => Known(each.Value))], Catalog.Find(other)?.Name ?? table, theirs);
            case CheckConstraintDefinition check:
                Mentioned mentions = new();
                check.CheckCondition.Accept(mentions);
                return new Key(KeyKind.Check, named ?? Catalog.MadeUp("CK", table), mentions.Names.Count == 1 ? [Known(mentions.Names.First())] : []);
            default:
                throw Binder.No(rule);
        }
    }

    private sealed class Mentioned : TSqlFragmentVisitor
    {
        public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

        public override void Visit(ColumnReferenceExpression node) => Names.Add(node.MultiPartIdentifier.Identifiers[^1].Value);
    }

    private string Tested(CheckConstraintDefinition check, Table table)
    {
        Binder binder = new(this) { IsInline = true };
        Scope scope = new();
        scope.Sources.Add((table.Name, table, [.. table.Columns.Select(each => new Field(each.Name, new Bound(Catalog.Quoted(each.Name), each.Type, each.IsNull) { Column = each, Table = table }))]));
        return binder.Test(check.CheckCondition, scope);
    }

    private static string Refers(Key key, ForeignKeyConstraintDefinition foreign)
    {
        return $"CONSTRAINT {Catalog.Quoted(key.Name)} FOREIGN KEY ({Listed(key.Columns)}) REFERENCES {Catalog.Quoted(key.Table!)} ({Listed(key.Theirs!)}){Then("DELETE", foreign.DeleteAction)}{Then("UPDATE", foreign.UpdateAction)}";

        // SET DEFAULT would need the default there, which only this server knows.
        string Then(string of, DeleteUpdateAction action) => action switch { DeleteUpdateAction.Cascade => $" ON {of} CASCADE", DeleteUpdateAction.SetNull => $" ON {of} SET NULL", DeleteUpdateAction.SetDefault => throw Binder.No(foreign), _ => string.Empty };
    }

    /// <summary>An index over a key's columns. SQL Server takes one NULL for a double of another, which SQLite doesn't: there NULL is given a
    /// value of its own that no column holds.</summary>
    private static string Indexed(Table table, Key key, IReadOnlyList<string>? order = null)
    {
        bool isUnique = key.Kind != KeyKind.Index;
        IEnumerable<string> parts = key.Columns.Select((each, i) => (table.Of(each) is { IsNull: true } column && isUnique ? $"ifnull({Catalog.Quoted(each)},{Nothing(column.Type)}){(column.Type.IsText ? $" {Catalog.Order(column.Type)}" : string.Empty)}" : Catalog.Quoted(each)) + (order is null ? string.Empty : order[i]));
        return $"CREATE {(isUnique ? "UNIQUE " : string.Empty)}INDEX {Catalog.Quoted(Physical(table, key))} ON {Catalog.Quoted(table.Name)} ({string.Join(',', parts)})";

        // Of another kind than the column's own, and so none of its values.
        static string Nothing(SqlType type) => type.IsText ? "x'00'" : "''";
    }

    /// <summary>An index's name to SQLite, where two tables can't each have one of the same.</summary>
    private static string Physical(Table table, Key key) => key.Kind is KeyKind.Index or KeyKind.UniqueIndex ? $"{table.Name}.{key.Name}" : key.Name;

    private Action Added(AlterTableAddTableElementStatement add)
    {
        Table table = Altered(add.SchemaObjectName);
        if (add.Definition.Indexes.Count > 0)
        {
            throw Binder.No(add);
        }
        List<Column> columns = [.. table.Columns];
        List<Key> keys = [.. table.Keys];
        List<string> statements = [];
        List<Column> fresh = [];
        foreach (ColumnDefinition each in add.Definition.ColumnDefinitions)
        {
            Column column = Declared(each, table.Name, columns);
            if (column.IsIdentity || each.Constraints.FirstOrDefault(rule => rule is not (NullableConstraintDefinition or DefaultConstraintDefinition or UniqueConstraintDefinition { IsPrimaryKey: false })) is not null)
            {
                throw Binder.No(each);
            }
            columns.Add(column);
            fresh.Add(column);
            keys.AddRange(each.Constraints.OfType<UniqueConstraintDefinition>().Select(rule => Ruled(rule, column, table.Name, columns)));
        }
        foreach (ConstraintDefinition rule in add.Definition.TableConstraints)
        {
            switch (rule)
            {
                case UniqueConstraintDefinition { IsPrimaryKey: false } unique:
                    keys.Add(Ruled(unique, null, table.Name, columns));
                    break;
                case DefaultConstraintDefinition { Column: { } to } preset:
                    int at = columns.FindIndex(each => each.Name.Equals(to.Value, StringComparison.OrdinalIgnoreCase));
                    columns[at] = at < 0 ? throw SqlFault.NoColumn(to.Value) : columns[at] with { Default = Words(preset.Expression) };
                    _ = Preset(columns[at], new Binder(this) { IsInline = true });
                    break;
                default:
                    throw Binder.No(rule);
            }
        }
        Table made = table with { Columns = columns, Keys = keys };
        bool withValues = add.Definition.ColumnDefinitions.Any(each => each.DefaultConstraint is { WithValues: true });
        return () =>
        {
            bool hasRows = store.One($"SELECT 1 FROM {Catalog.Quoted(table.Name)} LIMIT 1") is not null;
            foreach (Column each in fresh)
            {
                string preset = string.Empty;
                if (!each.IsNull || withValues)
                {
                    if (each.Default is null && hasRows)
                    {
                        throw new SqlFault(4901, $"ALTER TABLE only allows columns to be added that can contain nulls, or have a DEFAULT definition specified, or the column being added is an identity or timestamp column, or alternatively if none of the previous conditions are satisfied the table must be empty to allow addition of this column. Column '{each.Name}' cannot be added to non-empty table '{table.Name}' because it does not satisfy these conditions.");
                    }
                    // SQLite wants a value even where there is no row to have it.
                    Binder binder = new(this) { IsInline = true };
                    object? value = each.Default is null ? Empty(each.Type) : store.One($"SELECT {Preset(each, binder).Sql}");
                    preset = $" DEFAULT ({binder.Value(value, each.Type).Sql})";
                }
                store.Run($"ALTER TABLE {Catalog.Quoted(table.Name)} ADD COLUMN {Declaration(each)}{preset}");
            }
            foreach (Key each in keys.Except(table.Keys))
            {
                store.Run(Indexed(made, each));
            }
            Catalog.Keep(made);
        };

        static object Empty(SqlType type) => Catalog.Kept(type) switch { "INTEGER" => 0L, "REAL" => 0d, "BLOB" => Array.Empty<byte>(), _ => string.Empty };
    }

    private Table Altered(SchemaObjectName name) => IsPlain(name) && Catalog.Find(name.BaseIdentifier.Value) is { } table ? table
        : throw new SqlFault(4902, $"Cannot find the object \"{string.Join('.', name.Identifiers.Select(each => each.Value))}\" because it does not exist or you do not have permissions.");

    private Action Dropped(AlterTableDropTableElementStatement drop)
    {
        Table table = Altered(drop.SchemaObjectName);
        List<Column> gone = [];
        foreach (AlterTableDropTableElement each in drop.AlterTableDropTableElements)
        {
            if (each.TableElementType != TableElementType.Column)
            {
                throw Binder.No(each);
            }
            Column? column = table.Of(each.Name.Value);
            if (column is null && !each.IsIfExists)
            {
                throw new SqlFault(4924, $"ALTER TABLE DROP COLUMN failed because column '{each.Name.Value}' does not exist in table '{table.Name}'.");
            }
            if (column is not null)
            {
                gone.Add(column);
            }
        }
        if (table.Keys.FirstOrDefault(key => key.Columns.Any(name => gone.Any(each => each.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))) is { } holds)
        {
            throw new SqlFault(5074, $"The object '{holds.Name}' is dependent on column '{gone[0].Name}'.");
        }
        return () =>
        {
            gone.ForEach(each => store.Run($"ALTER TABLE {Catalog.Quoted(table.Name)} DROP COLUMN {Catalog.Quoted(each.Name)}"));
            Catalog.Keep(table with { Columns = [.. table.Columns.Except(gone)] });
        };
    }

    private Action Dropped(DropTableStatement drop)
    {
        List<Table> gone = [];
        foreach (SchemaObjectName each in drop.Objects)
        {
            string name = each.BaseIdentifier.Value;
            Table? table = IsPlain(each) ? Catalog.Find(name) : null;
            if (table is null)
            {
                if (drop.IsIfExists)
                {
                    continue;
                }
                throw new SqlFault(3701, $"Cannot drop the table '{string.Join('.', each.Identifiers.Select(one => one.Value))}', because it does not exist or you do not have permission.", 11);
            }
            if (Catalog.Tables.Any(other => !gone.Contains(other) && other.Name != table.Name && other.Keys.Any(key => key.Kind == KeyKind.Foreign && table.Name.Equals(key.Table, StringComparison.OrdinalIgnoreCase))))
            {
                throw new SqlFault(3726, $"Could not drop object '{name}' because it is referenced by a FOREIGN KEY constraint.");
            }
            gone.Add(table);
        }
        return () => gone.ForEach(each =>
        {
            store.Run($"DROP TABLE {Catalog.Quoted(each.Name)}");
            Catalog.Forget(each.Name);
            Catalog.ForgetNumber(each.Name);
            numbers.Remove(each.Name);
        });
    }

    private Action Made(CreateIndexStatement create)
    {
        if (create.FilterPredicate is not null || create.Clustered == true || create.IncludeColumns.Count > 0 && create.Unique)
        {
            throw Binder.No(create);
        }
        SchemaObjectName on = create.OnName;
        Table table = IsPlain(on) && Catalog.Find(on.BaseIdentifier.Value) is { } known ? known : throw new SqlFault(1088, $"Cannot find the object \"{string.Join('.', on.Identifiers.Select(each => each.Value))}\" because it does not exist or you do not have permissions.");
        if (table.Keys.Any(each => each.Name.Equals(create.Name.Value, StringComparison.OrdinalIgnoreCase)))
        {
            throw new SqlFault(1913, $"The operation failed because an index or statistics with name '{create.Name.Value}' already exists on table '{table.Name}'.");
        }
        List<string> names = [.. create.Columns.Select(each => each.Column.MultiPartIdentifier.Identifiers[^1].Value).Select(name => table.Of(name)?.Name ?? throw new SqlFault(1911, $"Column name '{name}' does not exist in the target table or view."))];
        Key key = new(create.Unique ? KeyKind.UniqueIndex : KeyKind.Index, create.Name.Value, names);
        string sql = Indexed(table, key, [.. create.Columns.Select(each => each.SortOrder == SortOrder.Descending ? " DESC" : string.Empty)]);
        return () =>
        {
            try
            {
                store.Run(sql);
            }
            catch (SqliteFault fault) when ((fault.Code & 0xFF) == Native.Constraint)
            {
                throw new SqlFault(1505, $"The CREATE UNIQUE INDEX statement terminated because a duplicate key was found for the object name '{table.Shown}' and the index name '{key.Name}'.");
            }
            Catalog.Keep(table with { Keys = [.. table.Keys, key] });
        };
    }

    private Action Dropped(DropIndexStatement drop)
    {
        List<(Table Table, Key Key)> gone = [];
        foreach (DropIndexClauseBase each in drop.DropIndexClauses)
        {
            (string name, SchemaObjectName? on) = each switch { DropIndexClause { Options.Count: 0 } one => (one.Index.Value, one.Object), BackwardsCompatibleDropIndexClause { Index: { } old } => (old.ChildIdentifier.Value, new SchemaObjectName { Identifiers = { old.BaseIdentifier } }), _ => throw Binder.No(each) };
            Table? table = Catalog.Find(on.BaseIdentifier.Value);
            Key? key = table?.Keys.FirstOrDefault(one => one.Kind is KeyKind.Index or KeyKind.UniqueIndex && one.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (table is null || key is null)
            {
                if (drop.IsIfExists)
                {
                    continue;
                }
                throw new SqlFault(3701, $"Cannot drop the index '{on.BaseIdentifier.Value}.{name}', because it does not exist or you do not have permission.", 11);
            }
            gone.Add((table, key));
        }
        return () => gone.ForEach(each =>
        {
            store.Run($"DROP INDEX {Catalog.Quoted($"{each.Table.Name}.{each.Key.Name}")}");
            // As it is now: another index of the same table's may have gone just before.
            Catalog.Refresh();
            Table now = Catalog.Find(each.Table.Name)!;
            Catalog.Keep(now with { Keys = [.. now.Keys.Where(one => one.Name != each.Key.Name)] });
        });
    }

    private Action Emptied(TruncateTableStatement truncate)
    {
        if (truncate.PartitionRanges.Count > 0)
        {
            throw Binder.No(truncate);
        }
        Table table = IsPlain(truncate.TableName) && Catalog.Find(truncate.TableName.BaseIdentifier.Value) is { } known ? known
            : throw new SqlFault(4701, $"Cannot find the object \"{truncate.TableName.BaseIdentifier.Value}\" because it does not exist or you do not have permissions.");
        if (Catalog.Tables.Any(each => each.Keys.Any(key => key.Kind == KeyKind.Foreign && table.Name.Equals(key.Table, StringComparison.OrdinalIgnoreCase) && each.Name != table.Name)))
        {
            throw new SqlFault(4712, $"Cannot truncate table '{table.Name}' because it is being referenced by a FOREIGN KEY constraint.");
        }
        return () =>
        {
            store.Run($"DELETE FROM {Catalog.Quoted(table.Name)}");
            Catalog.ForgetNumber(table.Name);
            numbers.Remove(table.Name);
        };
    }
}
