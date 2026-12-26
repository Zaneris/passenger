using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>MERGE: rows of a source, each met with a table's, and what is done with those that meet one and those that don't. All is worked out
/// in one query first, and then written.</summary>
internal sealed partial class Session
{
    /// <summary>One of its clauses: whether it is for rows that meet one, its place in the query's answer, and what writes for it.</summary>
    private sealed record Turn(string Did, int At, int Count, Putter? Puts, Changer? Changes);

    /// <summary>The number of what is said where two rows of the source meet the same one.</summary>
    private const int Twice = 8672;

    private Action<IHears> Merged(MergeSpecification merge)
    {
        if (merge.TopRowFilter is not null)
        {
            throw Binder.No(merge);
        }
        Table table = Target(merge.Target, out string name);
        name = merge.TableAlias?.Value ?? name;
        Binder binder = new(this);
        Scope scope = new();
        string source = binder.From(merge.TableReference, scope);
        List<(string Name, Table? Table, IReadOnlyList<Field> Fields)> beside = [.. scope.Sources];
        string target = Binder.Named(table, name, scope), on = binder.Test(merge.SearchCondition, scope);
        IReadOnlyList<string> locator = table.Locator;
        string met = $"{Catalog.Quoted(name)}.{Row(locator[0])} IS NOT NULL";
        List<string> asked = [.. locator.Select(each => $"{Catalog.Quoted(name)}.{Row(each)}"), .. beside.SelectMany(each => each.Fields).Select(each => each.From.Sql)];
        int besides = asked.Count - locator.Count;
        List<Turn> turns = [];
        List<string> whens = [];
        foreach (MergeActionClause each in merge.ActionClauses)
        {
            string when = each.Condition switch
            {
                MergeCondition.Matched => met,
                MergeCondition.NotMatched or MergeCondition.NotMatchedByTarget => $"NOT ({met})",
                _ => throw Binder.No(each),
            };
            when = each.SearchCondition is null ? when : $"({when}) AND ({binder.Test(each.SearchCondition, scope)})";
            List<Bound> values = [];
            Turn turn;
            switch (each.Action)
            {
                case InsertMergeAction insert:
                    List<Column> to = Written(table, insert.Columns);
                    values = [.. insert.Source.RowValues.Count == 0 ? [] : Row(insert.Source.RowValues[0], to, binder, null, scope)];
                    turn = new Turn("INSERT", asked.Count, values.Count, new Putter(this, table, values.Count == 0 ? [] : to, values, insert.Columns.Count > 0, "MERGE"), null);
                    break;
                case UpdateMergeAction update:
                    List<(Column To, Bound From)> sets = Set(update.SetClauses, table, binder, scope);
                    values = [.. sets.Select(one => one.From)];
                    turn = new Turn("UPDATE", asked.Count, values.Count, null, new Changer(this, table, [.. sets.Select(one => one.To)], [.. values.Select(one => one.Type)], "MERGE"));
                    break;
                default:
                    turn = new Turn("DELETE", asked.Count, 0, null, null);
                    break;
            }
            // Of a row another clause is for nothing is worked out: it may be what it can't be.
            asked.AddRange(values.Select(one => $"CASE WHEN {when} THEN {one.Sql} END"));
            whens.Add($"WHEN {when} THEN {turns.Count.ToString(CultureInfo.InvariantCulture)}");
            turns.Add(turn);
        }
        Returning? returns = Returned(merge.OutputClause, merge.OutputIntoClause, table, isBefore: true, isAfter: true, beside);
        string sql = $"SELECT CASE {string.Join(' ', whens)} END,{string.Join(',', asked)} FROM {source} LEFT JOIN {target} ON {on}";
        return Changing(returns, () =>
        {
            Putter? last = null;
            long count = Writing(() =>
            {
                List<(Turn Turn, object?[] Row)> rows = [.. store.Ask(sql, binder.Given).Where(row => row[0] is long).Select(row => (turns[(int)(long)row[0]!], row[1..]))];
                HashSet<string> once = new(StringComparer.Ordinal);
                if (rows.Any(each => each.Turn.Puts is null && !once.Add(string.Join('|', each.Row[..locator.Count].Select(one => one is byte[] bytes ? Convert.ToHexString(bytes) : one)))))
                {
                    throw new SqlFault(Twice, "The MERGE statement attempted to UPDATE or DELETE the same row more than once. This happens when a target row matches more than one source row. A MERGE statement cannot UPDATE/DELETE the same row of the target table multiple times. Refine the ON clause to ensure a target row matches at most one source row, or use the GROUP BY clause to group the source rows.");
                }
                turns.ForEach(each => each.Puts?.Begin());
                turns.ForEach(each => each.Changes?.Clear());
                Loosely(true, () =>
                {
                    // Those that go make room for those that change, and both for those that come.
                    Go("DELETE", (_, at, row) => Remove(table, at, returns, row));
                    Go("UPDATE", (turn, at, row) => turn.Changes!.Add(Values(turn, rows[current].Row), at, returns, row));
                    turns.ForEach(each => each.Changes?.Go());
                    Go("INSERT", (turn, _, row) =>
                    {
                        last = turn.Puts!;
                        object?[] put = last.Put(Values(turn, rows[current].Row), last.Next());
                        returns?.Add(null, put, row);
                    });
                }, table, "MERGE", table.Columns.ToList());
                return (long)rows.Count;

                static object?[] Values(Turn turn, object?[] row) => row[(turn.At)..(turn.At + turn.Count)];

                void Go(string did, Action<Turn, object?[], object?[]> work)
                {
                    for (current = 0; current < rows.Count; current++)
                    {
                        (Turn turn, object?[] row) = rows[current];
                        if (turn.Did == did)
                        {
                            returns?.At(current, did);
                            work(turn, row[..locator.Count], row[locator.Count..(locator.Count + besides)]);
                        }
                    }
                }
            });
            if (last is not null)
            {
                Numbered(last, count);
            }
            return count;
        });
    }

    /// <summary>Which of a MERGE's rows is written now.</summary>
    private int current;
}
