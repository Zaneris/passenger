using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>What a statement that writes gives back of each row it wrote (OUTPUT): its columns as they were and as they are, answered with or
/// put into a table.</summary>
internal sealed partial class Session
{
    /// <summary>The rows a statement gives back, each worked out from what it was and is once all are written.</summary>
    private sealed class Returning(Session session, Binder binder, IReadOnlyList<Field> fields, string sql, bool isAfter, bool isBefore, Putter? into)
    {
        private readonly SortedList<int, object?[]> written = [];
        private int at = -1;

        /// <summary>The columns it is answered with; null where its rows go into a table.</summary>
        public IReadOnlyList<Field>? Fields => into is null ? fields : null;

        private string did = string.Empty;

        public void Clear()
        {
            written.Clear();
            at = -1;
        }

        /// <summary>Says which row is noted next of those a statement does different things with, and what it does, as MERGE tells it.</summary>
        public void At(int row, string what) => (at, did) = (row - 1, what);

        /// <summary>Notes a row that was written, with what stood beside it in the statement's source.</summary>
        public void Add(object?[]? before, object?[]? after, object?[] beside)
        {
            // Of a row that is new what it was is nothing, and of one that is gone what it is.
            object?[] none = new object?[(before ?? after)!.Length];
            written.Add(++at, [did, .. isAfter ? after ?? none : [], .. isBefore ? before ?? none : [], .. beside]);
        }

        public IEnumerable<object?[]> Rows() => written.Values.Select(each => session.store.Ask(sql, [.. binder.Given, .. each]).First());

        /// <summary>Puts them where they are to go.</summary>
        public void Keep()
        {
            if (into is null)
            {
                return;
            }
            into.Begin();
            foreach (object?[] row in Rows())
            {
                _ = into.Put(row, into.Next());
            }
        }
    }

    /// <param name="beside">What else of the statement may be named: a MERGE's source.</param>
    private Returning? Returned(OutputClause? answered, OutputIntoClause? kept, Table table, bool isBefore, bool isAfter, IReadOnlyList<(string Name, Table? Table, IReadOnlyList<Field> Fields)> beside)
    {
        const string Now = "inserted", Was = "deleted", Did = "~did";
        if (answered is null && kept is null)
        {
            return null;
        }
        if (answered is not null && kept is not null)
        {
            throw Binder.No(answered);
        }
        Binder binder = new(this);
        Scope scope = new();
        List<IReadOnlyList<SqlType>> rows = [[new SqlType(SqlKind.NVarChar, 10)]];
        List<string> names = [Did];
        scope.Sources.Add((Did, null, [new Field(Binder.Action, new Bound($"{Catalog.Quoted(Did)}.c0", rows[0][0], false))]));
        foreach ((string name, bool isThere) in ((string, bool)[])[(Now, isAfter), (Was, isBefore)])
        {
            if (isThere)
            {
                (int at, bool isBoth) = (names.Count, isBefore && isAfter && beside.Count > 0);
                names.Add(name);
                rows.Add([.. table.Columns.Select(each => each.Type)]);
                scope.Sources.Add((name, table, [.. table.Columns.Select((each, i) => new Field(each.Name, new Bound($"{Catalog.Quoted(name)}.c{i.ToString(CultureInfo.InvariantCulture)}", each.Type, each.IsNull || isBoth && !isNew(name)) { Column = each, Table = table }))]));
            }
        }
        foreach ((string name, _, IReadOnlyList<Field> fields) in beside)
        {
            names.Add(name);
            rows.Add([.. fields.Select(each => each.Type)]);
            scope.Sources.Add((name, null, [.. fields.Select((each, i) => new Field(each.Name, each.From with { Sql = $"{Catalog.Quoted(name)}.c{i.ToString(CultureInfo.InvariantCulture)}" }))]));
        }
        List<Field> given = binder.Returned(answered?.SelectColumns ?? kept!.SelectColumns, scope);
        int next = binder.Given.Count;
        IEnumerable<string> sources = rows.Select((row, i) => $"(SELECT {string.Join(',', row.Select((type, c) => $"?{(++next).ToString(CultureInfo.InvariantCulture)}{(type.IsText ? $" {Catalog.Order(type)}" : string.Empty)} AS c{c.ToString(CultureInfo.InvariantCulture)}"))}) AS {Catalog.Quoted(names[i])}");
        string sql = $"SELECT {string.Join(',', given.Select(each => each.From.Sql))} FROM {string.Join(" CROSS JOIN ", sources)}";
        Putter? into = null;
        if (kept is not null)
        {
            Table to = kept.IntoTable is VariableTableReference variable ? Own(variable) : Target(kept.IntoTable, out _);
            into = new Putter(this, to, Written(to, kept.IntoTableColumns), [.. given.Select(each => each.From)], kept.IntoTableColumns.Count > 0, "INSERT");
        }
        return new Returning(this, binder, given, sql, isAfter, isBefore, into);

        static bool isNew(string name) => name == Now;
    }

    /// <summary>A statement that writes, as it is run: what it gives back after what it did, or before why it couldn't.</summary>
    private Action<IHears> Changing(Returning? returns, Func<long> work) => hears =>
    {
        returns?.Clear();
        long count;
        try
        {
            count = work();
            if (returns is { Fields: null })
            {
                _ = Writing(() =>
                {
                    returns.Keep();
                    return 0;
                });
            }
        }
        catch (SqlFault) when (returns?.Fields is { } told)
        {
            hears.Fields(told, withKeys: false);
            throw;
        }
        if (returns?.Fields is { } fields)
        {
            hears.Fields(fields, withKeys: false);
            foreach (object?[] row in returns.Rows())
            {
                hears.Row(row);
            }
        }
        LastCount = count;
        hears.Done(isCounted ? count : null);
    };
}
