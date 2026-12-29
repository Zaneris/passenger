using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Statements that make and change tables: each declared to SQLite with what it can hold to by itself, and written down in the
/// catalog as SQL Server has it.</summary>
internal sealed partial class Session
{
    /// <summary>What a statement of a table's or an index's own is to do; null for one that isn't.</summary>
    private Action? Planned(TSqlStatement statement) => statement switch
    {
        CreateTableStatement create => Made(create),
        AlterTableAddTableElementStatement add => Added(add),
        AlterTableDropTableElementStatement drop => Dropped(drop),
        AlterTableAlterColumnStatement alter => Changed(alter),
        AlterTableConstraintModificationStatement enforce => Enforced(enforce),
        DropTableStatement drop => Dropped(drop),
        CreateIndexStatement create => Made(create),
        DropIndexStatement drop => Dropped(drop),
        TruncateTableStatement truncate => Emptied(truncate),
        CreateSchemaStatement create => Made(create),
        DropSchemaStatement drop => Dropped(drop),
        AlterSchemaStatement alter => Moved(alter),
        ProcedureStatementBody create => Made(create),
        DropProcedureStatement drop => Dropped(drop, "procedure", Catalog.ForgetProcedure),
        TriggerStatementBody create => Made(create),
        DropTriggerStatement { TriggerScope: TriggerScope.Normal } drop => Dropped(drop, "trigger", Catalog.ForgetTrigger),
        EnableDisableTriggerStatement enforce => Enforced(enforce),
        AlterTableTriggerModificationStatement enforce => Enforced(enforce),
        _ => null,
    };

    /// <summary>Runs a statement of a table's or an index's own; false for one that isn't.</summary>
    private bool Change(TSqlStatement statement)
    {
        if (Planned(statement) is not { } work)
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
        string bare = name.BaseIdentifier.Value;
        if (!IsHere(name) || bare.StartsWith('#') || bare.StartsWith(Catalog.Own) || create.Definition is null || create.AsFileTable || create.SelectStatement is not null)
        {
            throw Binder.No(create);
        }
        string table = Placed(name);
        if (IsNamed(table))
        {
            throw IsThere(bare);
        }
        (Table made, List<Key> beside) = Shaped(create.Definition, table, create);
        return () =>
        {
            store.Run(Composed(made, table));
            beside.ForEach(each => Prepare(made, each));
            Mark(made);
            Catalog.Keep(made);
        };
    }

    /// <summary>A table as it is defined, and those of its keys that need something beside it.</summary>
    private (Table Made, List<Key> Beside) Shaped(TableDefinition definition, string table, TSqlFragment whole)
    {
        List<Column> columns = [];
        List<(ConstraintDefinition Rule, Column? Of)> rules = [];
        foreach (ColumnDefinition each in definition.ColumnDefinitions)
        {
            Column column = Declared(each, table, columns);
            columns.Add(column);
            rules.AddRange(each.Constraints.Where(rule => rule is not (NullableConstraintDefinition or DefaultConstraintDefinition)).Select(rule => (rule, (Column?)column)));
        }
        rules.AddRange(definition.TableConstraints.Select(rule => (rule, (Column?)null)));
        if (definition.Indexes.Count > 0 || definition.SystemTimePeriod is not null)
        {
            throw Binder.No(whole);
        }
        List<Key> keys = [];
        foreach ((ConstraintDefinition rule, Column? of) in rules)
        {
            // A key's columns take no NULL, whatever else they say.
            columns = rule is UniqueConstraintDefinition { IsPrimaryKey: true } primary ? [.. columns.Select(each => each.Name == of?.Name || primary.Columns.Any(one => each.Name.Equals(one.Column.MultiPartIdentifier.Identifiers[^1].Value, StringComparison.OrdinalIgnoreCase)) ? each with { IsNull = false } : each)] : columns;
            Key key = Ruled(rule, of, new Table(table, columns, keys));
            // One kept in the order of its rows' making has its key in an index beside them, unless that is the number SQLite gives each.
            keys.Add(key.Kind == KeyKind.Primary && rule is UniqueConstraintDefinition { Clustered: false } && new Table(table, columns, [key]).RowNumber is null ? key with { Theirs = [] } : key);
        }
        Table made = new(table, columns, keys);
        return (made, [.. keys.Where(each => each.Kind is KeyKind.Unique or KeyKind.Foreign || each is { Kind: KeyKind.Primary, Theirs: not null }).OrderBy(each => each.Kind == KeyKind.Foreign)]);
    }

    /// <summary>A table's declaration to SQLite, under a name.</summary>
    private static string Composed(Table table, string name)
    {
        List<string> declared = [.. table.Columns.Select(each => each == table.RowNumber ? $"{Catalog.Quoted(each.Name)} INTEGER PRIMARY KEY" : Declaration(each))];
        bool isOrdered = table.Primary is { Theirs: null } && table.RowNumber is null;
        declared.AddRange(isOrdered ? [$"PRIMARY KEY ({Listed(table.Primary!.Columns)})"] : []);
        declared.AddRange(table.Keys.Where(each => each.Kind is not (KeyKind.Index or KeyKind.UniqueIndex)).Select(each => each.Clause).OfType<string>());
        return $"CREATE TABLE {Catalog.Quoted(name)} ({string.Join(", ", declared)}) STRICT{(isOrdered ? ", WITHOUT ROWID" : string.Empty)}";
    }

    private static string Listed(IEnumerable<string> names) => string.Join(',', names.Select(Catalog.Quoted));

    private static string Declaration(Column column) => $"{Catalog.Quoted(column.Name)} {Catalog.Kept(column.Type)}{(column.IsNull ? string.Empty : " NOT NULL")}";

    private Column Declared(ColumnDefinition each, string table, IEnumerable<Column> before)
    {
        string name = each.ColumnIdentifier.Value;
        if (before.Any(other => other.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new SqlFault(2705, $"Column names in each table must be unique. Column name '{name}' in table '{(Catalog.Find(table) is null ? InSchema.Bare(table) : InSchema.Said(table))}' is specified more than once.");
        }
        if (each.ComputedColumnExpression is not null || each.Collation is not null || each.IsRowGuidCol || each.Encryption is not null || each.StorageOptions is not null || each.GeneratedAlways is not null || each.Index is not null)
        {
            throw Binder.No(each);
        }
        // A column may be called timestamp and be one, with no type said.
        SqlType type = each.DataType is null && name.Equals("timestamp", StringComparison.OrdinalIgnoreCase) ? SqlType.RowVersion : Binder.TypeOf(each.DataType ?? throw Binder.No(each), SqlType.Of, bare: 1);
        if (type.Kind == SqlKind.RowVersion && before.Any(other => other.Type.Kind == SqlKind.RowVersion))
        {
            throw new SqlFault(2738, $"A table can only have one timestamp column. Because table '{InSchema.Bare(table)}' already has one, the column '{name}' cannot be added.");
        }
        if (!isPadded && type.Kind is SqlKind.VarChar or SqlKind.Char or SqlKind.VarBinary or SqlKind.Binary)
        {
            // Made after SET ANSI_PADDING OFF it would lose the spaces at the end of what it is given, for good.
            throw Binder.No(each);
        }
        DefaultConstraintDefinition? preset = each.DefaultConstraint ?? each.Constraints.OfType<DefaultConstraintDefinition>().FirstOrDefault();
        bool isIdentity = each.IdentityOptions is not null;
        if (isIdentity && !type.IsWhole && type is not { Kind: SqlKind.Decimal, Scale: 0 })
        {
            throw new SqlFault(2749, $"Identity column '{name}' must be of data type int, bigint, smallint, tinyint, or decimal or numeric with a scale of 0, unencrypted, and constrained to be nonnullable.");
        }
        Column column = new(name, type, !isIdentity && each.Constraints.OfType<NullableConstraintDefinition>().All(rule => rule.Nullable), isIdentity, Counted(each.IdentityOptions?.IdentitySeed), Counted(each.IdentityOptions?.IdentityIncrement), preset is null ? null : Words(preset.Expression)) { Called = preset is null ? null : preset.ConstraintIdentifier?.Value ?? Catalog.MadeUp("DF", table, name) };
        if (preset?.ConstraintIdentifier is { } named && IsTaken(InSchema.Of(InSchema.Schema(table), named.Value)))
        {
            throw Taken(named.Value);
        }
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

    /// <summary>What stands before a check's condition in its words to SQLite.</summary>
    private const string Checks = " CHECK (";

    private bool IsTaken(string kept) => Catalog.Tables.Any(each => Is(each.Name, kept) || Is(each.Schema, InSchema.Schema(kept)) && Rules(each).Any(rule => Is(rule, InSchema.Bare(kept))));

    private static SqlFault Taken(string name) => SqlFault.Unmade(2714, $"There is already an object named '{name}' in the database.");

    /// <summary>A key or a rule as a statement has it, of a table that has those before it already.</summary>
    private Key Ruled(ConstraintDefinition rule, Column? of, Table table)
    {
        string? named = rule.ConstraintIdentifier?.Value;
        if (named is not null && (IsTaken(InSchema.Of(table.Schema, named)) || table.Keys.Any(each => each.Name.Equals(named, StringComparison.OrdinalIgnoreCase))))
        {
            throw Taken(named);
        }
        string Known(string name, Func<string, SqlFault> none) => table.Of(name)?.Name ?? throw none(name);
        switch (rule)
        {
            case UniqueConstraintDefinition unique:
                if (unique.IndexOptions.OfType<IndexStateOption>().Any(each => each.OptionKind == IndexOptionKind.IgnoreDupKey && each.OptionState == OptionState.On))
                {
                    throw Binder.No(unique);
                }
                if (unique.IsPrimaryKey && table.Primary is not null)
                {
                    throw Catalog.Find(table.Name) is null ? new SqlFault(8110, $"Cannot add multiple PRIMARY KEY constraints to table '{InSchema.Said(table.Name)}'.") : SqlFault.Unmade(1779, $"Table '{table.Bare}' already has a primary key defined on it.");
                }
                return new Key(unique.IsPrimaryKey ? KeyKind.Primary : KeyKind.Unique, named ?? Catalog.MadeUp(unique.IsPrimaryKey ? "PK" : "UQ", table.Bare),
                    [.. unique.Columns.Count == 0 ? [of!.Name] : unique.Columns.Select(each => Known(each.Column.MultiPartIdentifier.Identifiers[^1].Value, static name => new SqlFault(1911, $"Column name '{name}' does not exist in the target table or view.")))]);
            case ForeignKeyConstraintDefinition foreign:
                return Leading(foreign, named, foreign.Columns.Count == 0 ? [of!.Name] : [.. foreign.Columns.Select(each => Known(each.Value, name => SqlFault.Unmade(1769, $"Foreign key '{named ?? "FK"}' references invalid column '{name}' in referencing table '{table.Bare}'.")))], table);
            case CheckConstraintDefinition check:
                Mentioned mentions = new();
                check.CheckCondition.Accept(mentions);
                string called = named ?? Catalog.MadeUp("CK", table.Bare, of?.Name);
                List<string> mentioned = [.. mentions.Names.Select(each => Known(each, static name => SqlFault.NoColumn(name)))];
                if (of is not null && mentioned.Exists(each => each != of.Name))
                {
                    throw SqlFault.Unmade(8141, $"Column CHECK constraint for column '{of.Name}' references another column, table '{table.Bare}'.");
                }
                return new Key(KeyKind.Check, called, mentioned) { Clause = $"CONSTRAINT {Catalog.Quoted(called)}{Checks}{Tested(check.CheckCondition, table)})" };
            default:
                throw Binder.No(rule);
        }
    }

    /// <summary>A foreign key, held to what it leads to: a key of just those columns, of the same types, and by no two ways whose rows would go together.</summary>
    private Key Leading(ForeignKeyConstraintDefinition foreign, string? named, IReadOnlyList<string> columns, Table table)
    {
        string name = named ?? Catalog.MadeUp("FK", table.Bare, columns[0]), other = Whole(foreign.ReferenceTableName);
        string? kept = Kept(foreign.ReferenceTableName);
        Table there = table.Name.Equals(kept, StringComparison.OrdinalIgnoreCase) ? table : (kept is null ? null : Catalog.Find(kept)) ?? throw SqlFault.Unmade(1767, $"Foreign key '{name}' references invalid table '{other}'.");
        IReadOnlyList<string> theirs = foreign.ReferencedTableColumns.Count > 0 ? [.. foreign.ReferencedTableColumns.Select(each => there.Of(each.Value)?.Name ?? throw SqlFault.Unmade(1770, $"Foreign key '{name}' references invalid column '{each.Value}' in referenced table '{other}'."))]
            : there.Primary?.Columns ?? throw SqlFault.Unmade(1773, $"Foreign key '{name}' has implicit reference to object '{other}' which does not have a primary key defined on it.");
        if (theirs.Count != columns.Count)
        {
            throw new SqlFault(8139, $"Number of referencing columns in foreign key differs from number of referenced columns, table '{InSchema.Said(table.Name)}'.");
        }
        if (Candidate(there, theirs) is null)
        {
            throw SqlFault.Unmade(1776, $"There are no primary or candidate keys in the referenced table '{other}' that match the referencing column list in the foreign key '{name}'.");
        }
        if (columns.Zip(theirs).FirstOrDefault(each => table.Of(each.First)!.Type.Kind != there.Of(each.Second)!.Type.Kind) is { First: { } mine, Second: { } its })
        {
            throw SqlFault.Unmade(1778, $"Column '{other}.{its}' is not the same data type as referencing column '{table.Bare}.{mine}' in foreign key '{name}'.");
        }
        bool follows = foreign.DeleteAction is not (DeleteUpdateAction.NotSpecified or DeleteUpdateAction.NoAction) || foreign.UpdateAction is not (DeleteUpdateAction.NotSpecified or DeleteUpdateAction.NoAction);
        if (follows && Catalog.TriggersOf(table.Name).Any(each => each.IsInstead && each.On != Happening.Insert))
        {
            throw Binder.No(foreign);
        }
        if (follows)
        {
            HashSet<string> above = Above(there.Name, table);
            if (above.Contains(table.Name) || above.Overlaps(Above(table.Name, table).Where(each => !each.Equals(table.Name, StringComparison.OrdinalIgnoreCase))))
            {
                throw SqlFault.Unmade(1785, $"Introducing FOREIGN KEY constraint '{name}' on table '{table.Bare}' may cause cycles or multiple cascade paths. Specify ON DELETE NO ACTION or ON UPDATE NO ACTION, or modify other FOREIGN KEY constraints.");
            }
        }
        Key key = new(KeyKind.Foreign, name, columns, there.Name, theirs) { Follows = follows };
        return key with { Clause = Refers(key, foreign) };
    }

    /// <summary>A table and all those whose rows take some of its own with them as they go.</summary>
    private HashSet<string> Above(string name, Table changing)
    {
        HashSet<string> all = new(StringComparer.OrdinalIgnoreCase);
        Stack<string> left = new([name]);
        while (left.TryPop(out string? next))
        {
            Table? table = next.Equals(changing.Name, StringComparison.OrdinalIgnoreCase) ? changing : Catalog.Find(next);
            if (all.Add(next) && table is not null)
            {
                foreach (Key each in table.Keys.Where(each => each.Follows))
                {
                    left.Push(each.Table!);
                }
            }
        }
        return all;
    }

    private sealed class Mentioned : TSqlFragmentVisitor
    {
        public HashSet<string> Names { get; } = new(StringComparer.OrdinalIgnoreCase);

        public override void Visit(ColumnReferenceExpression node) => Names.Add(node.MultiPartIdentifier.Identifiers[^1].Value);
    }

    private string Tested(BooleanExpression condition, Table table)
    {
        Binder binder = new(this) { IsInline = true };
        Scope scope = new();
        scope.Sources.Add((table.Name, table, [.. table.Columns.Select(each => new Field(each.Name, new Bound(Catalog.Quoted(each.Name), each.Type, each.IsNull) { Column = each, Table = table }))]));
        return binder.Test(condition, scope);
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
        return $"CREATE {(isUnique ? "UNIQUE " : string.Empty)}INDEX {Catalog.Quoted(Physical(table, key))} ON {Catalog.Quoted(table.Name)} ({string.Join(',', parts)}){key.Clause}";

        // Of another kind than the column's own, and so none of its values.
        static string Nothing(SqlType type) => type.IsText ? "x'00'" : "''";
    }

    /// <summary>An index's name to SQLite, where two tables can't each have one of the same.</summary>
    private static string Physical(Table table, Key key) => key.Kind is KeyKind.Index or KeyKind.UniqueIndex ? $"{table.Name}.{key.Name}" : InSchema.Of(table.Schema, key.Name);

    private Action Dropped(DropTableStatement drop)
    {
        List<Table> gone = [];
        foreach (SchemaObjectName each in drop.Objects)
        {
            string name = Whole(each);
            Table? table = Known(each);
            if (table is null && Kept(each) is { } kept && Kind(kept) is { } other)
            {
                throw OfAnother(name, "table", other);
            }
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
            Catalog.ForgetTriggers(each.Name);
            Catalog.ForgetNumber(each.Name);
            numbers.Remove(each.Name);
        });
    }

    private Action Made(CreateIndexStatement create)
    {
        if (create.Clustered == true || create.IncludeColumns.Count > 0 && create.Unique)
        {
            throw Binder.No(create);
        }
        SchemaObjectName on = create.OnName;
        Table table = Known(on) ?? throw new SqlFault(1088, $"Cannot find the object \"{string.Join('.', on.Identifiers.Select(each => each.Value))}\" because it does not exist or you do not have permissions.");
        if (table.Keys.Any(each => each.Name.Equals(create.Name.Value, StringComparison.OrdinalIgnoreCase)))
        {
            throw new SqlFault(1913, $"The operation failed because an index or statistics with name '{create.Name.Value}' already exists on table '{Whole(on)}'.");
        }
        List<string> names = [.. create.Columns.Select(each => each.Column.MultiPartIdentifier.Identifiers[^1].Value).Select(name => table.Of(name)?.Name ?? throw new SqlFault(1911, $"Column name '{name}' does not exist in the target table or view."))];
        Key key = new(create.Unique ? KeyKind.UniqueIndex : KeyKind.Index, create.Name.Value, names) { Clause = create.FilterPredicate is null ? null : $" WHERE {Tested(create.FilterPredicate, table)}" };
        string sql = Indexed(table, key, [.. create.Columns.Select(each => each.SortOrder == SortOrder.Descending ? " DESC" : string.Empty)]);
        return () =>
        {
            Unite(table, key, () => store.Run(sql));
            Catalog.Keep(table with { Keys = [.. table.Keys, key] });
        };
    }

    private Action Dropped(DropIndexStatement drop)
    {
        List<(Table Table, Key Key)> gone = [];
        foreach (DropIndexClauseBase each in drop.DropIndexClauses)
        {
            (string name, SchemaObjectName? on) = each switch { DropIndexClause { Options.Count: 0 } one => (one.Index.Value, one.Object), BackwardsCompatibleDropIndexClause { Index: { } old } => (old.ChildIdentifier.Value, Over(old)), _ => throw Binder.No(each) };
            Table? table = Known(on);
            Key? key = table?.Keys.FirstOrDefault(one => one.Kind is KeyKind.Index or KeyKind.UniqueIndex && one.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (table is null || key is null)
            {
                if (drop.IsIfExists)
                {
                    continue;
                }
                throw new SqlFault(3701, $"Cannot drop the index '{Whole(on)}.{name}', because it does not exist or you do not have permission.", 11);
            }
            if (Children(table).Any(each => Candidate(table, each.Key.Theirs!) == key))
            {
                throw Binder.No(each);
            }
            gone.Add((table, key));
        }
        return () => gone.ForEach(each =>
        {
            store.Run($"DROP INDEX {Catalog.Quoted(Physical(each.Table, each.Key))}");
            store.Run($"DROP INDEX IF EXISTS {Catalog.Quoted(Beside(each.Table, each.Key))}");
            // As it is now: another index of the same table's may have gone just before.
            Catalog.Refresh();
            Table now = Catalog.Find(each.Table.Name)!;
            Catalog.Keep(now with { Keys = [.. now.Keys.Where(one => one.Name != each.Key.Name)] });
        });
    }

    /// <summary>The table an index is of, as the old way to name one has it.</summary>
    private static SchemaObjectName Over(ChildObjectName old)
    {
        SchemaObjectName on = new();
        foreach (Identifier each in ((Identifier?[])[old.SchemaIdentifier, old.BaseIdentifier]).OfType<Identifier>())
        {
            on.Identifiers.Add(each);
        }
        return on;
    }

    private Action Emptied(TruncateTableStatement truncate)
    {
        if (truncate.PartitionRanges.Count > 0)
        {
            throw Binder.No(truncate);
        }
        Table table = Known(truncate.TableName)
            ?? throw new SqlFault(4701, $"Cannot find the object \"{truncate.TableName.BaseIdentifier.Value}\" because it does not exist or you do not have permissions.");
        if (Catalog.Tables.Any(each => each.Keys.Any(key => key.Kind == KeyKind.Foreign && table.Name.Equals(key.Table, StringComparison.OrdinalIgnoreCase) && each.Name != table.Name)))
        {
            throw new SqlFault(4712, $"Cannot truncate table '{Whole(truncate.TableName)}' because it is being referenced by a FOREIGN KEY constraint.");
        }
        return () =>
        {
            store.Run($"DELETE FROM {Catalog.Quoted(table.Name)}");
            Catalog.ForgetNumber(table.Name);
            numbers.Remove(table.Name);
        };
    }
}
