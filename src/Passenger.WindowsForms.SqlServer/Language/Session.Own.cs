using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Tables that are a batch's or a procedure's own, in a variable (DECLARE @t TABLE): SQLite's temporary ones, which no other connection
/// sees, each under a name of its own.</summary>
internal sealed partial class Session
{
    private int owned;

    /// <summary>The last number each of these tables has given, null before its first: known here alone, as the next table begins anew.</summary>
    private readonly Dictionary<string, long?> ownNumbers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The last number a table's identity column was given; null before the first.</summary>
    private long? LastNumber(Table table) => ownNumbers.TryGetValue(table.Name, out long? own) ? own : numbers.TryGetValue(table.Name, out long used) ? used : Catalog.LastNumber(table.Name);

    /// <summary>Notes a number as given, whatever becomes of its row.</summary>
    private void Note(Table table, long number)
    {
        if (ownNumbers.ContainsKey(table.Name))
        {
            ownNumbers[table.Name] = number;
            return;
        }
        numbers[table.Name] = number;
    }

    private void Number(Table table, long last, long step)
    {
        Note(table, last);
        if (!ownNumbers.ContainsKey(table.Name))
        {
            Catalog.KeepNumber(table.Name, last, step);
        }
    }

    /// <summary>The table a variable is.</summary>
    public Table Own(VariableTableReference variable) => frame.Tables.TryGetValue(variable.Variable.Name, out Table? table) ? table : throw NoTable(variable);

    private static SqlFault NoTable(VariableTableReference variable) => new(1087, $"Must declare the table variable \"{variable.Variable.Name}\".", 15) { Line = variable.StartLine };

    private void Declare(DeclareTableVariableBody declared)
    {
        string name = declared.VariableName.Value;
        (Table table, List<Key> beside) = Shaped(declared.Definition, InSchema.Own(name, ++owned), declared);
        if (table.Keys.Any(each => each.Kind == KeyKind.Foreign))
        {
            throw Binder.No(declared);
        }
        MakeOwn(table);
        beside.ForEach(each => Prepare(table, each));
        ownNumbers[table.Name] = null;
        frame.Tables[name] = table;
    }

    private void MakeOwn(Table table)
    {
        const string Create = "CREATE TABLE ";
        store.Run($"DROP TABLE IF EXISTS temp.{Catalog.Quoted(table.Name)}");
        store.Run($"CREATE TEMP TABLE {Composed(table, table.Name)[Create.Length..]}");
    }

    /// <summary>Lets go of the tables of a batch or a procedure that has ended.</summary>
    private void Drop(Frame ended)
    {
        foreach (Table table in ended.Tables.Values)
        {
            store.Run($"DROP TABLE IF EXISTS temp.{Catalog.Quoted(table.Name)}");
            _ = ownNumbers.Remove(table.Name);
        }
        // A transaction may be undone once the batch is over, and has nothing to keep then.
        ended.Tables.Clear();
    }

    /// <summary>Undoes something with a batch's own tables left as they are: they are variables, and no part of a transaction. A trigger's two are
    /// one, and have nothing left once all of it is undone.</summary>
    private void Apart(Action undoes, bool isWhole)
    {
        List<(Table Table, List<object?[]> Rows)> kept = [];
        for (Frame? each = frame; each is not null; each = each.Outer)
        {
            foreach ((string name, Table table) in each.Tables)
            {
                kept.Add((table, isWhole && name is After or Before ? [] : [.. store.Ask($"SELECT {Listed(table.Columns.Select(one => one.Name))} FROM temp.{Catalog.Quoted(table.Name)}")]));
            }
        }
        undoes();
        foreach ((Table table, List<object?[]> rows) in kept)
        {
            Fill(table, rows);
            foreach (Key key in table.Keys.Where(each => each.Kind == KeyKind.Unique || each is { Kind: KeyKind.Primary, Theirs: not null }))
            {
                Prepare(table, key);
            }
        }
    }
}
