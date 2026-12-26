using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Tables that are a batch's or a procedure's own, in a variable (DECLARE @t TABLE): SQLite's temporary ones, which no other connection
/// sees, each under a name of its own.</summary>
internal sealed partial class Session
{
    private int owned;

    /// <summary>The table a variable is.</summary>
    public Table Own(VariableTableReference variable) => frame.Tables.TryGetValue(variable.Variable.Name, out Table? table) ? table : throw NoTable(variable);

    private static SqlFault NoTable(VariableTableReference variable) => new(1087, $"Must declare the table variable \"{variable.Variable.Name}\".", 15) { Line = variable.StartLine };

    private void Declare(DeclareTableVariableBody declared)
    {
        const string Create = "CREATE TABLE ";
        string name = declared.VariableName.Value;
        (Table table, List<Key> beside) = Shaped(declared.Definition, $"{name}~{(++owned).ToString(CultureInfo.InvariantCulture)}", declared);
        if (table.Keys.Any(each => each.Kind == KeyKind.Foreign))
        {
            throw Binder.No(declared);
        }
        store.Run($"CREATE TEMP TABLE {Composed(table, table.Name)[Create.Length..]}");
        beside.ForEach(each => Prepare(table, each));
        frame.Tables[name] = table;
    }

    /// <summary>Lets go of the tables of a batch or a procedure that has ended.</summary>
    private void Drop(Frame ended)
    {
        foreach (Table table in ended.Tables.Values)
        {
            store.Run($"DROP TABLE IF EXISTS temp.{Catalog.Quoted(table.Name)}");
            _ = numbers.Remove(table.Name);
        }
    }

    /// <summary>Undoes something with a batch's own tables left as they are: they are variables, and no part of a transaction.</summary>
    private void Apart(Action undoes)
    {
        List<(Table Table, List<object?[]> Rows)> kept = [];
        for (Frame? each = frame; each is not null; each = each.Outer)
        {
            kept.AddRange(each.Tables.Values.Select(table => (table, store.Ask($"SELECT {Listed(table.Columns.Select(one => one.Name))} FROM temp.{Catalog.Quoted(table.Name)}").ToList())));
        }
        undoes();
        foreach ((Table table, List<object?[]> rows) in kept)
        {
            const string Create = "CREATE TABLE ";
            store.Run($"DROP TABLE IF EXISTS temp.{Catalog.Quoted(table.Name)}");
            store.Run($"CREATE TEMP TABLE {Composed(table, table.Name)[Create.Length..]}");
            foreach (Key key in table.Keys.Where(each => each.Kind == KeyKind.Unique || each is { Kind: KeyKind.Primary, Theirs: not null }))
            {
                Prepare(table, key);
            }
            string write = $"INSERT INTO temp.{Catalog.Quoted(table.Name)} VALUES ({string.Join(',', table.Columns.Select((_, i) => $"?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))})";
            rows.ForEach(row => store.Run(write, row));
        }
    }
}
