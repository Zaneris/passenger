using System.Buffers.Binary;
using System.Globalization;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>The marks of rows (rowversion), by which an app sees that another has changed one since: each greater than any before it in the
/// database, those of what was undone among them.</summary>
internal sealed partial class Session
{
    private const string Stamps = "~stamp", MarkFunction = "s_mark";

    private bool isStampDue;

    private byte[] Stamp()
    {
        const long First = 2000;
        long next = (numbers.TryGetValue(Stamps, out long used) ? used : Catalog.LastNumber(Stamps) ?? First) + 1;
        numbers[Stamps] = next;
        // Written down once the statement has done its work, as one may be asked for in the midst of SQLite's own.
        isStampDue = true;
        byte[] mark = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(mark, next);
        return mark;
    }

    private void KeepStamps()
    {
        if (isStampDue && numbers.TryGetValue(Stamps, out long last))
        {
            Catalog.KeepNumber(Stamps, last, 1);
        }
        isStampDue = false;
    }

    private static Column? Marked(Table table) => table.Columns.FirstOrDefault(each => each.Type.Kind == SqlKind.RowVersion);

    private static string Marking(string table) => Catalog.Quoted($"~marks.{table}");

    /// <summary>Has SQLite give a row another mark where it changes it by itself, with one the row refers to: a row changed by a statement has its
    /// own already.</summary>
    private void Mark(Table table)
    {
        Unmark(table.Name);
        if (Marked(table) is { } mark && table.Keys.Any(each => each.Follows && (each.Clause!.Contains(LosesIt, StringComparison.Ordinal) || each.Clause.Contains(ChangesToo, StringComparison.Ordinal))))
        {
            string name = Catalog.Quoted(mark.Name);
            store.Run($"CREATE TRIGGER {Marking(table.Name)} AFTER UPDATE ON {Catalog.Quoted(table.Name)} WHEN NEW.{name} IS OLD.{name} BEGIN UPDATE {Catalog.Quoted(table.Name)} SET {name}={MarkFunction}() WHERE {string.Join(" AND ", table.Locator.Select(each => $"{Row(each)}=NEW.{Row(each)}"))}; END");
        }
    }

    private void Unmark(string table) => store.Run($"DROP TRIGGER IF EXISTS {Marking(table)}");

    /// <summary>Gives every row there is a mark, in a column that has just come.</summary>
    private void MarkAll(Table table, Column mark)
    {
        string where = string.Join(" AND ", table.Locator.Select((each, i) => $"{Row(each)}=?{(i + 2).ToString(CultureInfo.InvariantCulture)}")), write = $"UPDATE {Catalog.Quoted(table.Name)} SET {Catalog.Quoted(mark.Name)}=?1 WHERE {where}";
        Unchecked(() =>
        {
            foreach (object?[] each in store.Ask($"SELECT {string.Join(',', table.Locator.Select(Row))} FROM {Catalog.Quoted(table.Name)}").ToList())
            {
                store.Heed();
                store.Run(write, [Stamp(), .. each]);
            }
        });
    }
}
