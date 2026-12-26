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

    /// <summary>Keeps a view or a function by its text, which nothing here stands for: whoever names it is told so by its name.</summary>
    public void KeepOther(string name, string text)
    {
        store.Run("CREATE TABLE IF NOT EXISTS \"~others\"(name TEXT COLLATE NOCASE PRIMARY KEY, text TEXT) STRICT, WITHOUT ROWID");
        store.Run("INSERT INTO \"~others\" VALUES (?1,?2)", name, text);
        ConnectionText.Tell($"{name} is kept, and refused where the app asks for it: views and functions of a database aren't answered yet");
    }
}
