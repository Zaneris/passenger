using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>sp_rename: a table, a column, an index, a rule or a procedure given another name, as a migration does. What is written of the old
/// one in procedures stays, as SQL Server leaves it.</summary>
internal sealed partial class Session
{
    private const string RenameName = "sp_rename";

    private static bool IsRename(string procedure) => procedure.Equals(RenameName, StringComparison.OrdinalIgnoreCase);

    private long Rename(IReadOnlyList<Argument> given, IHears hears)
    {
        string? Given(int at, string name) => (given.FirstOrDefault(each => name.Equals(each.Name, StringComparison.OrdinalIgnoreCase)) ?? (given.Count > at && given[at].Name is null ? given[at] : null))?.Value?.ToString();
        string? from = Given(0, "@objname"), to = Given(1, "@newname"), kind = Given(2, "@objtype")?.ToUpperInvariant();
        if (given.Count > 3 || from is null)
        {
            throw Refusals.Unanswered(RenameName);
        }
        if (string.IsNullOrEmpty(to))
        {
            throw to is null ? Said(15223, "Error: The input parameter 'NewName' is not allowed to be null.")
                : new SqlFault(15004, "Name cannot be NULL.") { IsRunning = true, Then = [new(15224, "Error: The value for the @newname parameter contains invalid characters or violates a basic restriction ().", Slight)] };
        }
        if (kind is not (null or "COLUMN" or "INDEX" or "OBJECT"))
        {
            throw kind is "DATABASE" or "STATISTICS" or "USERDATATYPE" ? Refusals.Unanswered($"{RenameName} {kind}") : Said(15249, $"Error: Explicit @objtype '{kind}' is unrecognized.");
        }
        Action? work = new TSql160Parser(initialQuotedIdentifiers: true).ParseSchemaObjectName(new StringReader(from), out IList<ParseError> errors) is { } name && errors.Count == 0 ? Renamed([.. name.Identifiers.Select(each => each.Value)], from, to, kind) : null;
        if (work is null)
        {
            throw kind is null ? Said(15225, $"No item by the name of '{from}' could be found in the current database '{Database}', given that @itemtype was input as '(null)'.")
                : Said(15248, $"Either the parameter @objname is ambiguous or the claimed @objtype ({kind}) is wrong.");
        }
        try
        {
            _ = Writing(() =>
            {
                work();
                Catalog.Refresh();
                return 0;
            });
        }
        catch (SqlFault fault) when (fault.Number == Depended)
        {
            Warn();
            throw;
        }
        Warn();
        return 0;

        void Warn() => hears.Said("Caution: Changing any part of an object name could break scripts and stored procedures.", 15477);
    }

    /// <summary>The number of what is said where an index is over just the rows that a column tells apart.</summary>
    private const int Depended = 5074;

    private const byte Slight = 11;

    private static SqlFault Said(int number, string message, byte grade = Slight) => new(number, message, grade) { IsRunning = true };

    /// <summary>What gives something its new name; null where nothing has the old one.</summary>
    private Action? Renamed(IReadOnlyList<string> parts, string from, string to, string? kind)
    {
        bool isOfTable = kind is "COLUMN" or "INDEX";
        int names = isOfTable ? 2 : 1;
        if (parts.Count < names || parts.Count > names + 1 || Catalog.Schema(parts.Count > names ? parts[0] : InSchema.Usual) is not { } schema)
        {
            return null;
        }
        string old = parts[^1], kept = InSchema.Of(schema, old), now = InSchema.Of(schema, to);
        if (isOfTable)
        {
            Table? table = Catalog.Find(InSchema.Of(schema, parts[^2]));
            return table is null ? null : kind == "COLUMN" ? table.Of(old) is { } column ? Renamed(table, column, from, to) : null
                : table.Keys.FirstOrDefault(each => each.Kind is not (KeyKind.Foreign or KeyKind.Check) && Is(each.Name, old)) is { } key ? Renamed(table, key, to) : null;
        }
        if (!Is(old, to) && IsNamed(now))
        {
            return IsNamed(kept) ? throw InUse(to, "object") : null;
        }
        if (Catalog.Find(kept) is { } whole)
        {
            return () => Renamed(whole, now);
        }
        if (Catalog.Procedure(kept) is { } text)
        {
            return () =>
            {
                Catalog.ForgetProcedure(kept);
                Catalog.Keep(now, text);
            };
        }
        if (Catalog.Trigger(kept) is not null)
        {
            return () => Catalog.RenameTrigger(kept, now);
        }
        foreach (Table each in Catalog.Tables.Where(each => Is(each.Schema, schema)))
        {
            if (each.Keys.FirstOrDefault(key => key.Kind is not (KeyKind.Index or KeyKind.UniqueIndex) && Is(key.Name, old)) is { } key)
            {
                return Renamed(each, key, to);
            }
            if (each.Columns.FirstOrDefault(column => column.Called is { } called && Is(called, old)) is { } preset)
            {
                return () => Catalog.Keep(each with { Columns = [.. each.Columns.Select(column => column == preset ? column with { Called = to } : column)] });
            }
        }
        return null;
    }

    private static SqlFault InUse(string name, string kind) => Said(15335, $"Error: The new name '{name}' is already in use as a {kind} name and would cause a duplicate that is not permitted.");

    /// <summary>A table's new name, in its schema or another, which its indexes begin with and other tables' keys lead to.</summary>
    private void Renamed(Table table, string to)
    {
        const string Meanwhile = "~renamed";
        List<(Table Child, Key Key)> children = [.. Children(table)];
        Table now = table with { Name = to };
        Unmark(table.Name);
        // By way of another, as SQLite takes a name in other capitals for one that is there.
        store.Run($"ALTER TABLE {Catalog.Quoted(table.Name)} RENAME TO {Catalog.Quoted(Meanwhile)}");
        store.Run($"ALTER TABLE {Catalog.Quoted(Meanwhile)} RENAME TO {Catalog.Quoted(to)}");
        foreach (Key each in table.Keys.Where(each => each.Kind is not (KeyKind.Foreign or KeyKind.Check)))
        {
            Called(Physical(table, each), Physical(now, each));
            Called(Beside(table, each), Beside(now, each));
        }
        Mark(now);
        Catalog.Forget(table.Name);
        Catalog.Keep(now with { Keys = [.. table.Keys.Select(each => Leading(each, children, table.Name, to))] });
        foreach (Table child in children.Select(each => each.Child).Distinct().Where(each => each.Name != table.Name))
        {
            Catalog.Keep(child with { Keys = [.. child.Keys.Select(each => Leading(each, children, table.Name, to))] });
        }
        Catalog.RenameNumber(table.Name, to);
        Catalog.MoveTriggers(table.Name, to);
        if (numbers.Remove(table.Name, out long last))
        {
            numbers[to] = last;
        }

        static Key Leading(Key key, List<(Table, Key Key)> children, string from, string to) => children.Exists(each => each.Key == key) && key.Table!.Equals(from, StringComparison.OrdinalIgnoreCase) ? Worded(key, key with { Table = to }) : key;
    }

    /// <summary>A foreign key or a rule in the words of what it has become: what follows a row is said after its last bracket.</summary>
    private static Key Worded(Key was, Key now) => now with
    {
        Clause = was.Kind switch
        {
            KeyKind.Foreign => $"CONSTRAINT {Catalog.Quoted(now.Name)} FOREIGN KEY ({Listed(now.Columns)}) REFERENCES {Catalog.Quoted(now.Table!)} ({Listed(now.Theirs!)}){was.Clause![(was.Clause!.LastIndexOf(')') + 1)..]}",
            KeyKind.Check => $"CONSTRAINT {Catalog.Quoted(now.Name)}{was.Clause![was.Clause!.IndexOf(Checks, StringComparison.Ordinal)..]}",
            _ => was.Clause,
        },
    };

    private Action Renamed(Table table, Column column, string from, string to)
    {
        if (table.Of(to) is { } other && other != column)
        {
            throw InUse(to, "COLUMN");
        }
        if (table.Keys.Any(each => each.Kind == KeyKind.Check && Has(each.Columns)))
        {
            throw Said(15336, $"Object '{from}' cannot be renamed because the object participates in enforced dependencies.", SqlFault.Usual);
        }
        if (table.Keys.FirstOrDefault(each => each.Kind is KeyKind.Index or KeyKind.UniqueIndex && each.Clause?.Contains(Catalog.Quoted(column.Name), StringComparison.OrdinalIgnoreCase) == true) is { } over)
        {
            return () => throw new SqlFault(Depended, On(over, column.Name)) { Then = [new(4922, $"RENAME COLUMN {column.Name} failed because one or more objects access this column.")] };
        }
        List<Table> others = [.. Children(table).Select(each => each.Child).Where(each => each.Name != table.Name).Distinct()];
        return () =>
        {
            store.Run($"ALTER TABLE {Catalog.Quoted(table.Name)} RENAME COLUMN {Catalog.Quoted(column.Name)} TO {Catalog.Quoted(to)}");
            Catalog.Keep(table with { Columns = [.. table.Columns.Select(each => each == column ? each with { Name = to } : each)], Keys = [.. table.Keys.Select(each => Now(each, isOwn: true))] });
            others.ForEach(each => Catalog.Keep(each with { Keys = [.. each.Keys.Select(key => Now(key, isOwn: false))] }));
        };

        bool Has(IReadOnlyList<string> columns) => columns.Contains(column.Name, StringComparer.OrdinalIgnoreCase);

        IReadOnlyList<string> New(IReadOnlyList<string> columns) => [.. columns.Select(each => each.Equals(column.Name, StringComparison.OrdinalIgnoreCase) ? to : each)];

        Key Now(Key key, bool isOwn)
        {
            bool leads = key.Kind == KeyKind.Foreign && table.Name.Equals(key.Table, StringComparison.OrdinalIgnoreCase);
            return Worded(key, key with { Columns = isOwn ? New(key.Columns) : key.Columns, Theirs = leads ? New(key.Theirs!) : key.Theirs });
        }
    }

    private Action Renamed(Table table, Key key, string to)
    {
        if (key.Kind is KeyKind.Index or KeyKind.UniqueIndex && table.Keys.Any(each => each != key && each.Name.Equals(to, StringComparison.OrdinalIgnoreCase)))
        {
            throw InUse(to, "INDEX");
        }
        Key now = Worded(key, key with { Name = to });
        Table after = table with { Keys = [.. table.Keys.Select(each => each == key ? now : each)] };
        return () =>
        {
            if (now.Kind is KeyKind.Foreign or KeyKind.Check)
            {
                Redeclare(after);
            }
            Called(Physical(table, key), Physical(after, now));
            Called(Beside(table, key), Beside(after, now));
            Catalog.Keep(after);
        };
    }

    /// <summary>Gives one of SQLite's indexes another name, which it can only by making it anew; none where there is none.</summary>
    private void Called(string index, string to)
    {
        if (index != to && store.One("SELECT sql FROM sqlite_schema WHERE type='index' AND name=?1 COLLATE NOCASE", index) is string sql)
        {
            store.Run($"DROP INDEX {Catalog.Quoted(index)}");
            string old = Catalog.Quoted(index);
            int at = sql.IndexOf(old, StringComparison.OrdinalIgnoreCase);
            store.Run($"{sql[..at]}{Catalog.Quoted(to)}{sql[(at + old.Length)..]}");
        }
    }
}
