using System.Buffers.Binary;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>What a database is given that is brought over from a file of SQL Server's.</summary>
internal sealed partial class Session
{
    /// <summary>Puts a table's rows in as they are, those a rule made since would not let in among them, and notes the last number it gave.</summary>
    public void Fill(string name, IReadOnlyList<string> columns, IEnumerable<object?[]> rows, (long Last, long Step, long Seed, bool IsUsed)? numbers)
    {
        Table table = Catalog.Find(name)!;
        string write = $"INSERT INTO {Catalog.Quoted(table.Name)}({string.Join(',', columns.Select(Catalog.Quoted))}) VALUES ({string.Join(',', columns.Select((_, i) => $"?{i + 1}"))})";
        store.Run("BEGIN IMMEDIATE");
        try
        {
            Unchecked(() =>
            {
                foreach (object?[] row in rows)
                {
                    store.Run(write, row);
                }
            });
            if (table.Columns.FirstOrDefault(each => each.Type.Kind == SqlKind.RowVersion) is { } marked && store.One($"SELECT max({Catalog.Quoted(marked.Name)}) FROM {Catalog.Quoted(table.Name)}") is byte[] last)
            {
                // Those of rows to come go on from the furthest there is.
                Catalog.KeepNumber(Stamps, BinaryPrimitives.ReadInt64BigEndian(last), 1);
            }
            if (numbers is { IsUsed: true } given)
            {
                Catalog.KeepNumber(table.Name, given.Last, given.Step);
            }
            store.Run("COMMIT");
        }
        catch
        {
            if (store.IsInTransaction)
            {
                store.Run("ROLLBACK");
            }
            throw;
        }
    }

    /// <summary>Keeps a procedure by its text and the name it has now, which the text doesn't know where it was given another.</summary>
    public void KeepProcedure(string name, string text)
    {
        Catalog.Keep(name, text);
        ProcedureStatementBody made = Written<ProcedureStatementBody>(text);
        Tell(HeldFrom(() => Held(new Frame(name), made.StatementList.Statements, Parameters(made.Parameters), isProcedure: true)), ToldOfProcedure(name));
    }

    /// <summary>Keeps a trigger as it is, in force or out of it.</summary>
    public void KeepTrigger(Trigger trigger)
    {
        Catalog.Keep(trigger);
        Catalog.Refresh();
        Table table = Catalog.Find(trigger.Table)!;
        Tell(HeldFrom(() => Held(Framed(new Cause(trigger, table, trigger.On, new HashSet<string>()), null), Body(trigger).StatementList.Statements, [], isProcedure: false)), ToldOfTrigger(trigger));
    }

    /// <summary>What of one is refused; what is wrong with it was so on its own server too, and is said where it is run.</summary>
    private static SqlFault? HeldFrom(Func<SqlFault?> held)
    {
        try
        {
            return held();
        }
        catch (SqlFault)
        {
            return null;
        }
    }

    /// <summary>Keeps a view or a function by its text, which nothing here stands for: whoever names it is told so by its name.</summary>
    public void KeepOther(string name, string text)
    {
        store.Run("CREATE TABLE IF NOT EXISTS \"~others\"(name TEXT COLLATE NOCASE PRIMARY KEY, text TEXT) STRICT, WITHOUT ROWID");
        store.Run("INSERT INTO \"~others\" VALUES (?1,?2)", name, text);
        ConnectionText.Tell($"{InSchema.Said(name)} is kept, and refused where the app asks for it: views and functions of a database aren't answered yet");
    }
}
