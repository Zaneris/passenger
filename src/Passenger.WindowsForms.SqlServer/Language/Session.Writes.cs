using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Transactions, and the statements that change rows. Rows to be added, changed or deleted are read whole first and written one
/// at a time, so that each error can name its row's values as SQL Server does, and one that is cancelled stops between two.</summary>
internal sealed partial class Session
{
    /// <summary>The numbers identity columns have given since the transaction began: SQL Server never gives one twice, undone or not.</summary>
    private readonly Dictionary<string, long> numbers = new(StringComparer.OrdinalIgnoreCase);

    private const string WholeMark = "\"~all\"", StatementMark = "\"~statement\"";

    /// <summary>The name the outermost transaction was begun by, and those of the points saved in it, the last at the end.</summary>
    private string? named;
    private readonly List<string> saves = [];

    /// <summary>Whether the session's transaction has one of SQLite's, begun as it first wrote.</summary>
    private bool isHeld;

    /// <summary>Whether SQLite has undone the open transaction by itself, as where the disk is full: nothing of it is left to keep.</summary>
    private bool IsLost => Depth > 0 && isHeld && !store.IsInTransaction;

    public void Begin(string? name = null)
    {
        if (Depth == 0)
        {
            if (HoldsReads)
            {
                _ = Running(Hold);
            }
            named = name;
        }
        Depth++;
    }

    /// <summary>Takes the right to write, which one connection has at a time. A transaction asks for it as it first writes: until then it
    /// reads what others have saved, as SQL Server's does, and holds nobody up.</summary>
    private bool Hold()
    {
        if (store.IsInTransaction)
        {
            return false;
        }
        if (IsLost)
        {
            throw Refusals.Undone();
        }
        store.Run("BEGIN IMMEDIATE");
        try
        {
            store.Run($"SAVEPOINT {WholeMark}");
            Catalog.Refresh();
            Catalog.NoteWriting();
        }
        catch
        {
            End();
            throw;
        }
        return isHeld = true;
    }

    public void Commit()
    {
        if (Depth == 0)
        {
            throw new SqlFault(3902, "The COMMIT TRANSACTION request has no corresponding BEGIN TRANSACTION.") { IsRunning = true };
        }
        if (Depth == 1 && isHeld)
        {
            _ = Running(Keep);
        }
        Depth--;
        (ends, isImplicit) = Depth == 0 ? (ends + 1, false) : (ends, isImplicit);
    }

    /// <summary>Saves the transaction. One that can't be is undone whole, and stays <see cref="IsLost"/> until its client is told.</summary>
    private bool Keep()
    {
        if (!store.IsInTransaction)
        {
            throw Refusals.Undone();
        }
        try
        {
            store.Run("COMMIT");
        }
        catch
        {
            End();
            throw;
        }
        isHeld = false;
        numbers.Clear();
        saves.Clear();
        return true;
    }

    /// <summary>Ends SQLite's transaction with nothing of it kept. Where even that fails the connection has to end, and the file with it.</summary>
    private void End()
    {
        if (store.IsInTransaction)
        {
            try
            {
                store.Run("ROLLBACK");
            }
            catch (SqliteFault fault) when (store.IsInTransaction)
            {
                throw new IOException(fault.Message, fault);
            }
        }
    }

    public void Rollback(string? name = null)
    {
        if (Depth == 0)
        {
            throw new SqlFault(3903, "The ROLLBACK TRANSACTION request has no corresponding BEGIN TRANSACTION.") { IsRunning = true };
        }
        int at = name is null ? -1 : saves.FindLastIndex(each => each.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
        {
            if (at < savedOutside)
            {
                throw Refusals.Unanswered($"ROLLBACK TRANSACTION {name}");
            }
            Apart(() => Back(Saved(at)), isWhole: false);
            saves.RemoveRange(at, saves.Count - at);
            if (IsLost)
            {
                throw Refusals.Undone();
            }
            return;
        }
        if (name is not null && name != named)
        {
            throw new SqlFault(6401, $"Cannot roll back {name}. No transaction or savepoint of that name was found.") { IsRunning = true };
        }
        Undo();
    }

    private bool IsSaved(string? name) => name is not null && saves.Exists(each => each.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>A saved point's name to SQLite, which takes two that differ in capitals for one, as SQL Server doesn't its transactions'.</summary>
    private static string Saved(int at) => $"\"~save{at.ToString(CultureInfo.InvariantCulture)}\"";

    public void Save(string name)
    {
        if (Depth == 0)
        {
            throw new SqlFault(628, "Cannot issue SAVE TRANSACTION when there is no active transaction.") { IsRunning = true };
        }
        _ = Running(() =>
        {
            _ = Hold();
            return store.Run($"SAVEPOINT {Saved(saves.Count)}");
        });
        saves.Add(name);
    }

    /// <summary>Undoes the whole transaction, whoever has begun to: this session's word, an error or SQLite itself.</summary>
    private void Undo()
    {
        Depth = 0;
        isDoomed = false;
        named = null;
        saves.Clear();
        (ends, isImplicit) = (ends + 1, false);
        Apart(TakeBack, isWhole: true);
    }

    /// <summary>Takes back all that was written since the transaction began, but for the numbers it gave: those are written down before
    /// another connection has its turn, or where SQLite has ended the transaction already, in one of their own.</summary>
    private void TakeBack()
    {
        try
        {
            if (numbers.Count > 0)
            {
                store.Run(store.IsInTransaction ? $"ROLLBACK TO {WholeMark}" : "BEGIN IMMEDIATE");
                KeepNumbers();
                store.Run("COMMIT");
            }
        }
        catch (SqliteFault)
        {
            // Where there is no room for the numbers either, one may be given again, and to a row for the first time.
        }
        End();
        isHeld = false;
        numbers.Clear();
        Reread();
    }

    /// <summary>Takes back what was written since a point, which is gone with it, but for the numbers given. Where not even that can be done
    /// nothing is left half undone: the whole transaction goes.</summary>
    private void Back(string point)
    {
        try
        {
            store.Run($"ROLLBACK TO {point}");
            store.Run($"RELEASE {point}");
            KeepNumbers();
        }
        catch (SqliteFault)
        {
            End();
        }
        Reread();
    }

    /// <summary>Has the catalog say what the file does now. Where that can't be read, the next statement asks again and tells why.</summary>
    private void Reread()
    {
        try
        {
            Catalog.Refresh();
        }
        catch (SqliteFault)
        {
            // What was undone is undone all the same.
        }
    }

    private void KeepNumbers()
    {
        foreach ((string table, long last) in numbers)
        {
            if ((table == Stamps ? 1L : store.One("SELECT step FROM \"~columns\" WHERE tab=?1 AND isidentity=1", table)) is long step)
            {
                Catalog.KeepNumber(table, last, step);
            }
        }
    }

    /// <summary>Another connection has changed the tables since a statement was bound to them: it is to be bound again.</summary>
    private sealed class StaleException : Exception;

    /// <summary>Runs what writes, and what of the database's own that has run: all of it or, where it fails, nothing.</summary>
    private T Writing<T>(Func<T> work, Action<T>? fire = null, IHears? hears = null) => Running(() =>
    {
        bool isAlone = Depth == 0;
        hasWritten = true;
        int bound = Catalog.Readings, begun = ends;
        _ = Hold();
        try
        {
            store.Run($"SAVEPOINT {StatementMark}");
            T made = Catalog.Readings == bound ? work() : throw new StaleException();
            if (fire is not null)
            {
                // A trigger is always in a transaction, which it may leave open as well as end.
                (isImplicit, Depth) = isAlone ? (true, 1) : (isImplicit, Depth);
                fire(made);
                (isImplicit, Depth) = isAlone ? (false, Depth - 1) : (isImplicit, Depth);
            }
            KeepStamps();
            store.Run($"RELEASE {StatementMark}");
            if (isAlone && Depth == 0)
            {
                _ = Keep();
            }
            Tell(isAlone && Depth > 0, () => hears?.Begun());
            return made;
        }
        catch (Exception e)
        {
            if (isAlone || ends != begun)
            {
                (Depth, isDoomed, isImplicit, named) = (0, false, false, null);
                saves.Clear();
                TakeBack();
            }
            else if (store.IsInTransaction && e is SqlFault { IsOfTrigger: true } && tries > 0)
            {
                // What it wrote is still there to be read, though never to be saved.
                store.Run($"RELEASE {StatementMark}");
            }
            else if (store.IsInTransaction)
            {
                Back(StatementMark);
            }
            throw;
        }
    });

    private Table Target(TableReference target, out string name)
    {
        if (target is VariableTableReference variable)
        {
            Table own = Own(variable);
            name = variable.Alias?.Value ?? variable.Variable.Name;
            return own;
        }
        NamedTableReference named = target as NamedTableReference ?? throw Binder.No(target);
        if (frame.Cause is not null && IsOfTrigger(named.SchemaObject))
        {
            throw new SqlFault(286, "The logical tables INSERTED and DELETED cannot be updated.");
        }
        Table table = Find(named.SchemaObject);
        name = named.Alias?.Value ?? table.Bare;
        return table;
    }

    private Action<IHears> Inserted(InsertSpecification insert)
    {
        if (insert.TopRowFilter is not null || insert.InsertOption == InsertOption.Over)
        {
            throw Binder.No(insert);
        }
        Table table = Target(insert.Target, out _);
        Binder binder = new(this);
        List<Column> to = Written(table, insert.Columns);
        (string sql, IReadOnlyList<Bound> given) = insert.InsertSource switch
        {
            ValuesInsertSource { IsDefaultValues: true } => ("SELECT 1", []),
            ValuesInsertSource values => Binder.Rows([.. values.RowValues.Select(row => Row(row, to, binder, insert.Columns.Count == 0, table))]),
            SelectInsertSource select => binder.Query(select.Select, null) is var asked ? (asked.Sql, [.. asked.Fields.Select(each => each.From)]) : default,
            _ => throw Binder.No(insert.InsertSource),
        };
        bool isPreset = insert.InsertSource is ValuesInsertSource { IsDefaultValues: true };
        if (!isPreset && given.Count != to.Count)
        {
            HoldToWhole(insert.Columns.Count == 0);
            throw given.Count < to.Count ? new SqlFault(120, "The select list for the INSERT statement contains fewer items than the insert list. The number of SELECT values must match the number of INSERT columns.", 15)
                : new SqlFault(121, "The select list for the INSERT statement contains more items than the insert list. The number of SELECT values must match the number of INSERT columns.", 15);
        }
        HoldReturns(insert.OutputClause, table, Happening.Insert);
        Fires? fires = Firing(table, Happening.Insert);
        if (fires is { IsInstead: true } && to.Exists(each => each.IsIdentity))
        {
            throw Binder.No(insert);
        }
        Putter putter = new(this, table, isPreset ? [] : to, isPreset ? [] : given, insert.Columns.Count > 0, "INSERT", fires is { IsInstead: true });
        Returning? returns = Returned(insert.OutputClause, insert.OutputIntoClause, table, isBefore: false, isAfter: true, []);
        Action<object?[]?, object?[]?, object?[]>? notes = Noting(returns, fires);
        return Changing(returns, fires, () =>
        {
            List<object?[]> rows = putter.Read(sql, binder, out List<long> taken);
            putter.Begin();
            Loosely(rows.Count > 1 && Children(table).Any(each => each.Child == table), () =>
            {
                for (int i = 0; i < rows.Count; i++)
                {
                    object?[] row = putter.Put(rows[i], taken[i]);
                    notes?.Invoke(null, row, []);
                }
            }, table, "INSERT", putter.All);
            Numbered(putter, rows.Count);
            return rows.Count;
        });
    }

    /// <summary>Notes the number a statement gave its last row, for whoever asks for it next. A trigger's own rows leave @@IDENTITY as it was, where they
    /// are given none.</summary>
    private void Numbered(Putter putter, long count) => (ScopeIdentity, LastIdentity) = !putter.IsNumbered ? (null, Causing() is null ? null : LastIdentity) : count == 0 ? (ScopeIdentity, LastIdentity) : (putter.Number, putter.Number);

    /// <summary>What is said of too many values and too few where a statement names no columns.</summary>
    private static void HoldToWhole(bool isWhole)
    {
        if (isWhole)
        {
            throw new SqlFault(213, "Column name or number of supplied values does not match table definition.");
        }
    }

    /// <summary>The columns an INSERT names, or all that take a value where it names none.</summary>
    private static List<Column> Written(Table table, IList<ColumnReferenceExpression> named) =>
        [.. named.Count == 0 ? table.Columns.Where(each => !each.IsIdentity) : named.Select(each => table.Of(each.MultiPartIdentifier.Identifiers[^1].Value) ?? throw SqlFault.NoColumn(each.MultiPartIdentifier.Identifiers[^1].Value))];

    /// <summary>Puts rows into a table: what they are given made its columns', what those hold by themselves, and the number and the mark that are
    /// theirs alone.</summary>
    private sealed class Putter
    {
        private readonly Session session;
        private readonly Table table;
        private readonly string statement, write;
        private readonly List<Column> to, presets;
        private readonly IReadOnlyList<Bound> given;
        private readonly List<Bound?> preset;
        private readonly Column? numbered;
        private readonly bool isDry;
        private object?[] fixedOnes = [];

        /// <param name="isDry">Whether the rows are only made, for what is run in the statement's place.</param>
        public Putter(Session session, Table table, List<Column> to, IReadOnlyList<Bound> given, bool isNamed, string statement, bool isDry = false)
        {
            this.isDry = isDry;
            (this.session, this.table, this.given, this.statement) = (session, table, given, statement);
            numbered = table.Columns.FirstOrDefault(each => each.IsIdentity);
            if (to.Exists(each => each.IsIdentity) && isNamed && InSchema.IsOwn(table.Name))
            {
                throw new SqlFault(1077, "INSERT into an identity column not allowed on table variables.");
            }
            if (to.Exists(each => each.IsIdentity) && isNamed && session.insertsNumbers?.Equals(table.Name, StringComparison.OrdinalIgnoreCase) != true)
            {
                throw new SqlFault(Explicit, $"Cannot insert explicit value for identity column in table '{table.Bare}' when IDENTITY_INSERT is set to OFF.") { IsRunning = true };
            }
            for (int i = 0; i < to.Count; i++)
            {
                if (to[i].Type.Kind == SqlKind.RowVersion && !given[i].IsNothing)
                {
                    throw new SqlFault(273, "Cannot insert an explicit value into a timestamp column. Use INSERT with a column list to exclude the timestamp column, or insert a DEFAULT into the timestamp column.");
                }
                _ = Binder.Cast(given[i], to[i].Type);
            }
            this.to = to;
            presets = [.. table.Columns.Where(each => !each.IsIdentity && !to.Contains(each))];
            preset = [.. presets.Select(each => each.Default is null ? null : Preset(each, new Binder(session) { IsInline = true }))];
            All = [.. to, .. presets, .. numbered is null || to.Contains(numbered) ? [] : (Column[])[numbered]];
            write = $"INSERT INTO {Catalog.Quoted(table.Name)} ({string.Join(',', All.Select(each => Catalog.Quoted(each.Name)))}) VALUES ({string.Join(',', All.Select((_, i) => $"?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))})";
        }

        /// <summary>The columns in the order they are written.</summary>
        public List<Column> All { get; }

        public bool IsNumbered => numbered is not null && !isDry;

        /// <summary>The last row's number, as the server tells it.</summary>
        public object? Number { get; private set; }

        public List<object?[]> Read(string sql, Binder binder, out List<long> taken) => session.Read(table, sql, binder, IsNumbered && !to.Contains(numbered!) ? numbered : null, out taken);

        /// <summary>What a column not given a value holds by itself, worked out once for all the rows of a statement.</summary>
        public void Begin() => fixedOnes = [.. preset.Select(each => each is null ? null : session.store.One($"SELECT {each.Sql}"))];

        /// <summary>The next number, for a row that isn't read with the others.</summary>
        public long Next()
        {
            if (numbered is null || to.Contains(numbered))
            {
                return 0;
            }
            long? last = session.LastNumber(table);
            long next = last is null ? numbered.Seed : last.Value + numbered.Step;
            session.Number(table, next, numbered.Step);
            return next;
        }

        /// <summary>Puts a row in; the whole of it, by the table's columns.</summary>
        public object?[] Put(object?[] values, long taken)
        {
            object?[] row = new object?[All.Count];
            for (int c = 0; c < to.Count; c++)
            {
                row[c] = to[c].Type.Kind == SqlKind.RowVersion ? isDry ? null : session.Stamp() : session.Fit(values[c], given[c].Type, Taking(to[c]), table, statement);
            }
            for (int c = 0; c < presets.Count; c++)
            {
                row[to.Count + c] = presets[c].Type.Kind == SqlKind.RowVersion ? isDry ? null : session.Stamp() : session.Fit(fixedOnes[c], presets[c].Type, Taking(presets[c]), table, statement);
            }
            if (numbered is not null)
            {
                int at = All.IndexOf(numbered);
                row[at] = at < to.Count ? row[at] : Kept(taken, numbered);
                long last = (long)Numbers.Whole(row[at]!);
                if (at < to.Count && (session.LastNumber(table) is not { } before || (numbered.Step > 0 ? last > before : last < before)))
                {
                    session.Number(table, last, numbered.Step);
                }
                Number = Numbers.Decimal(last, SqlType.Identity);
            }
            if (!isDry)
            {
                session.Write(write, row, table, All, statement);
            }
            return [.. table.Columns.Select(each => row[All.IndexOf(each)])];
        }

        /// <summary>A column as a value is held to it: a row that is only made may lack what the table's own mustn't.</summary>
        private Column Taking(Column column) => isDry ? column with { IsNull = true } : column;
    }

    /// <summary>The number of what is said where a statement gives an identity column its number itself.</summary>
    private const int Explicit = 544;

    private static object Kept(long number, Column column) => column.Type.Kind == SqlKind.Decimal ? Numbers.Decimal(number, column.Type) ?? throw Full(column) : number >= Numbers.Range(column.Type.Kind).Low && number <= Numbers.Range(column.Type.Kind).High ? number : throw Full(column);

    private static SqlFault Full(Column column) => SqlFault.Overflow("IDENTITY", column.Type.Name);

    private static Bound Preset(Column column, Binder binder)
    {
        ScalarExpression preset = (ScalarExpression)new TSql160Parser(initialQuotedIdentifiers: true).ParseExpression(new StringReader(column.Default!), out _);
        return Binder.Cast(binder.Of(preset, new Scope()), column.Type, isAsked: true);
    }

    private IReadOnlyList<Bound> Row(RowValue row, List<Column> to, Binder binder, bool isWhole, Table table, Scope? scope = null)
    {
        if (row.ColumnValues.Count != to.Count)
        {
            HoldToWhole(isWhole && !(row.ColumnValues.Count == table.Columns.Count && table.Columns.Any(each => each.IsIdentity)));
            throw isWhole ? new SqlFault(8101, $"An explicit value for the identity column in table '{InSchema.Said(table.Name)}' can only be specified when a column list is used and IDENTITY_INSERT is ON.")
                : row.ColumnValues.Count < to.Count ? new SqlFault(109, "There are more columns in the INSERT statement than values specified in the VALUES clause. The number of values in the VALUES clause must match the number of columns specified in the INSERT statement.", 15)
                : new SqlFault(110, "There are fewer columns in the INSERT statement than values specified in the VALUES clause. The number of values in the VALUES clause must match the number of columns specified in the INSERT statement.", 15);
        }
        return [.. row.ColumnValues.Select((each, i) => each is DefaultLiteral ? to[i].Default is null ? new Bound("NULL", to[i].Type) { IsNothing = to[i].Type.Kind == SqlKind.RowVersion } : Preset(to[i], binder) : binder.Of(each, scope ?? new Scope()))];
    }

    /// <summary>The rows a query answers with, a number of the identity column's taken for each before it is worked out.</summary>
    private List<object?[]> Read(Table table, string sql, Binder binder, Column? numbered, out List<long> taken)
    {
        (List<object?[]> rows, taken) = ([], []);
        using IEnumerator<object?[]> all = store.Ask(sql, binder.Given).GetEnumerator();
        long? last = numbered is null ? null : LastNumber(table);
        while (true)
        {
            long next = numbered is null ? 0 : last is null ? numbered.Seed : last.Value + numbered.Step;
            try
            {
                if (!all.MoveNext())
                {
                    break;
                }
            }
            catch
            {
                Take(next);
                throw;
            }
            Take(next);
            rows.Add(all.Current);
            taken.Add(next);
        }
        if (last is { } end && taken.Count > 0)
        {
            Number(table, end, numbered!.Step);
        }
        return rows;

        void Take(long number)
        {
            if (numbered is not null)
            {
                Note(table, number);
                last = number;
            }
        }
    }

    /// <summary>A value made a column's, refused where the column can't hold it.</summary>
    private object? Fit(object? value, SqlType type, Column to, Table table, string statement)
    {
        if (value is null)
        {
            return to.IsNull ? null : throw new SqlFault(515, $"Cannot insert the value NULL into column '{to.Name}', table '{(InSchema.IsOwn(table.Name) ? table.Bare : $"{Database}.{table.Shown}")}'; column does not allow nulls. {statement} fails.");
        }
        if (to.Type.IsMax || !(type.IsText && to.Type.IsText || type.IsBinary && to.Type.IsBinary))
        {
            return Conversions.To(value, type, to.Type);
        }
        int length = value is string text ? text.TrimEnd(' ').Length : ((byte[])value).Length;
        if (length > to.Type.Length)
        {
            string cut = value is string whole ? whole[..to.Type.Length] : string.Empty;
            throw new SqlFault(2628, $"String or binary data would be truncated in table '{Database}.{table.Shown}', column '{to.Name}'. Truncated value: '{cut}'.");
        }
        return Conversions.To(value, type, to.Type);
    }

    private void Write(string sql, object?[] values, Table table, IReadOnlyList<Column> columns, string statement)
    {
        store.Heed();
        try
        {
            store.Run(sql, values);
        }
        catch (SqliteFault fault) when ((fault.Code & 0xFF) == Native.Constraint)
        {
            throw Broken(fault, table, statement, name => columns.Select((each, i) => (each, i)).FirstOrDefault(each => each.each.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { each: { } column } found ? (column.Type, values[found.i]) : null);
        }
    }

    /// <summary>What rule of a table a row breaks, in SQL Server's words.</summary>
    private SqlFault Broken(SqliteFault fault, Table table, string statement, Func<string, (SqlType Type, object? Value)?> given)
    {
        const string Unique = "UNIQUE constraint failed: ", Check = "CHECK constraint failed: ";
        if (fault.Message.StartsWith(Unique, StringComparison.Ordinal))
        {
            string what = fault.Message[Unique.Length..];
            Key? key = table.Keys.FirstOrDefault(each => what == $"index '{Physical(table, each)}'") ?? table.Keys.FirstOrDefault(each => each.Kind is KeyKind.Primary or KeyKind.Unique or KeyKind.UniqueIndex && what.Equals(string.Join(", ", each.Columns.Select(column => $"{table.Name}.{column}")), StringComparison.OrdinalIgnoreCase));
            if (key is not null)
            {
                string values = string.Join(", ", key.Columns.Select(each => given(each) is { } one ? one.Value is null ? "<NULL>" : (string)Conversions.To(one.Value, one.Type, SqlType.LongWide)! : "?"));
                return key.Kind == KeyKind.UniqueIndex ? new SqlFault(2601, $"Cannot insert duplicate key row in object '{table.Shown}' with unique index '{key.Name}'. The duplicate key value is ({values}).", 14)
                    : new SqlFault(2627, $"Violation of {(key.Kind == KeyKind.Primary ? "PRIMARY" : "UNIQUE")} KEY constraint '{key.Name}'. Cannot insert duplicate key in object '{table.Shown}'. The duplicate key value is ({values}).", 14);
            }
        }
        if (fault.Message.StartsWith(Check, StringComparison.Ordinal) && table.Keys.FirstOrDefault(each => each.Kind == KeyKind.Check && each.Name == fault.Message[Check.Length..]) is { } rule)
        {
            return Conflict(statement, "CHECK", rule.Name, table.Shown, rule.Columns);
        }
        Key? leads = table.Keys.FirstOrDefault(each => each.Kind == KeyKind.Foreign && each.Columns.All(column => given(column) is { Value: not null }) && !Exists(each.Table!, each.Theirs!, [.. each.Columns.Select(column => given(column)!.Value.Value)]));
        if (leads is not null)
        {
            return Conflict(statement, OfKey(leads, table), leads.Name, InSchema.Shown(Catalog.Find(leads.Table!)?.Name ?? leads.Table!), leads.Theirs!);
        }
        if (statement == "INSERT")
        {
            return new SqlFault(547, fault.Message);
        }
        (Table? child, Key? to) = Catalog.Tables.SelectMany(each => each.Keys, (each, key) => (each, key)).FirstOrDefault(each => each.key.Kind == KeyKind.Foreign && table.Name.Equals(each.key.Table, StringComparison.OrdinalIgnoreCase));
        return to is null ? new SqlFault(547, fault.Message) : Conflict(statement, "REFERENCE", to.Name, child.Shown, to.Columns);
    }

    private static string OfKey(Key key, Table table) => table.Name.Equals(key.Table, StringComparison.OrdinalIgnoreCase) ? "FOREIGN KEY SAME TABLE" : "FOREIGN KEY";

    private SqlFault Conflict(string statement, string kind, string name, string table, IReadOnlyList<string> columns) =>
        new(547, $"The {statement} statement conflicted with the {kind} constraint \"{name}\". The conflict occurred in database \"{Database}\", table \"{table}\"{(columns is [var only] ? $", column '{only}'" : string.Empty)}.");

    private bool Exists(string table, IReadOnlyList<string> columns, object?[] values) =>
        store.One($"SELECT 1 FROM {Catalog.Quoted(table)} WHERE {string.Join(" AND ", columns.Select((each, i) => $"{Catalog.Quoted(each)}=?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))}", values) is not null;

    private Action<IHears> Updated(UpdateSpecification update)
    {
        if (update.TopRowFilter is not null)
        {
            throw Binder.No(update);
        }
        Binder binder = new(this);
        Scope scope = new();
        (Table table, string name, string from) = Aimed(update.Target, update.FromClause, binder, scope);
        List<(Column To, Bound From)> sets = Set(update.SetClauses, table, binder, scope);
        string where = binder.Condition(update.WhereClause, scope);
        IReadOnlyList<string> locator = table.Locator;
        string sql = $"SELECT {string.Join(',', locator.Select(each => $"{Catalog.Quoted(name)}.{Row(each)}"))},{string.Join(',', sets.Select(each => each.From.Sql))} FROM {from}{where}{(update.FromClause is null ? string.Empty : Once(name, locator))}";
        HoldReturns(update.OutputClause, table, Happening.Update);
        Fires? fires = Firing(table, Happening.Update, [.. sets.Select(each => each.To.Name), .. table.Columns.Where(each => each.Type.Kind == SqlKind.RowVersion).Select(each => each.Name)]);
        Changer changer = new(this, table, [.. sets.Select(each => each.To)], [.. sets.Select(each => each.From.Type)], "UPDATE", fires is { IsInstead: true });
        Returning? returns = Returned(update.OutputClause, update.OutputIntoClause, table, isBefore: true, isAfter: true, []);
        Action<object?[]?, object?[]?, object?[]>? notes = Noting(returns, fires);
        return Changing(returns, fires, () =>
        {
            changer.Clear();
            foreach (object?[] each in store.Ask(sql, binder.Given).ToList())
            {
                changer.Add(each[locator.Count..], each[..locator.Count], notes, []);
            }
            Loosely(changer.IsKey, changer.Go, table, "UPDATE", changer.Columns);
            return changer.Count;
        });
    }

    /// <summary>What an UPDATE sets each column to.</summary>
    private List<(Column To, Bound From)> Set(IList<SetClause> clauses, Table table, Binder binder, Scope scope)
    {
        List<(Column To, Bound From)> sets = [];
        foreach (SetClause each in clauses)
        {
            AssignmentSetClause set = each is AssignmentSetClause { Column: not null, Variable: null } plain ? plain : throw Binder.No(each);
            string to = set.Column.MultiPartIdentifier.Identifiers[^1].Value;
            Column column = table.Of(to) ?? throw SqlFault.NoColumn(to);
            if (column.IsIdentity)
            {
                throw new SqlFault(8102, $"Cannot update identity column '{column.Name}'.");
            }
            if (column.Type.Kind == SqlKind.RowVersion)
            {
                throw new SqlFault(272, "Cannot update a timestamp column.");
            }
            Bound value = set.NewValue is DefaultLiteral ? column.Default is null ? new Bound("NULL", column.Type) : Preset(column, binder) : binder.Changed(set, scope);
            _ = Binder.Cast(value, column.Type);
            sets.Add((column, value));
        }
        return sets;
    }

    /// <summary>Changes rows of a table that were found: all of them once each is worked out.</summary>
    private sealed class Changer
    {
        private readonly Session session;
        private readonly Table table;
        private readonly string statement, write;
        private readonly IReadOnlyList<SqlType> given;
        private readonly bool isStamped, isDry;
        private readonly List<object?[]> rows = [];

        public Changer(Session session, Table table, List<Column> to, IReadOnlyList<SqlType> given, string statement, bool isDry = false)
        {
            (this.session, this.table, this.given, this.statement, this.isDry) = (session, table, given, statement, isDry);
            Column? stamp = isDry ? null : table.Columns.FirstOrDefault(each => each.Type.Kind == SqlKind.RowVersion);
            isStamped = stamp is not null;
            Columns = stamp is null ? to : [.. to, stamp];
            write = $"UPDATE {Catalog.Quoted(table.Name)} SET {string.Join(',', Columns.Select((each, i) => $"{Catalog.Quoted(each.Name)}=?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))} WHERE {string.Join(" AND ", table.Locator.Select((each, i) => $"{Row(each)}=?{(Columns.Count + i + 1).ToString(CultureInfo.InvariantCulture)}"))}";
        }

        public List<Column> Columns { get; }

        public int Count => rows.Count;

        public void Clear() => rows.Clear();

        /// <summary>Whether a key others refer to may go to another row, or its row's own reference with it.</summary>
        public bool IsKey => session.Children(table).Any(each => each.Key.Theirs!.Any(theirs => Columns.Exists(set => set.Name.Equals(theirs, StringComparison.OrdinalIgnoreCase))));

        public void Add(object?[] values, object?[] at, Action<object?[]?, object?[]?, object?[]>? notes, object?[] beside)
        {
            object?[] now = [.. given.Select((type, i) => session.Fit(values[i], type, isDry ? Columns[i] with { IsNull = true } : Columns[i], table, statement)), .. isStamped ? [session.Stamp()] : Array.Empty<object?>()];
            rows.Add([.. now, .. at]);
            if (notes is not null)
            {
                object?[] before = session.Whole(table, at), after = [.. before];
                for (int i = 0; i < Columns.Count; i++)
                {
                    after[table.Columns.ToList().IndexOf(Columns[i])] = now[i];
                }
                notes(before, after, beside);
            }
        }

        public void Go()
        {
            if (rows.Count > 0 && !isDry)
            {
                session.Change(write, [.. rows], table, Columns, statement);
            }
        }
    }

    /// <summary>A row by all its columns, found by what names it.</summary>
    private object?[] Whole(Table table, object?[] at) =>
        store.Ask($"SELECT {Listed(table.Columns.Select(each => each.Name))} FROM {Catalog.Quoted(table.Name)} WHERE {string.Join(" AND ", table.Locator.Select((each, i) => $"{Row(each)}=?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))}", at).First();

    /// <summary>Writes changed rows. SQL Server looks for doubles once all are changed, SQLite at each: one that meets a value another is
    /// about to give up waits until that has.</summary>
    private void Change(string write, List<object?[]> rows, Table table, IReadOnlyList<Column> columns, string statement)
    {
        while (rows.Count > 0)
        {
            List<object?[]> left = [];
            foreach (object?[] row in rows)
            {
                try
                {
                    Write(write, row, table, columns, statement);
                }
                catch (SqlFault fault) when (fault.Number is 2627 or 2601 && rows.Count > 1)
                {
                    left.Add(row);
                }
            }
            if (left.Count == rows.Count)
            {
                Exchange(write, left, table, columns, statement);
                return;
            }
            // From the other end next, where those stand that can go first.
            left.Reverse();
            rows = left;
        }
    }

    /// <summary>Rows that wait for each other's values, as where two are exchanged: each is given a key nobody has, and then its own. Those that
    /// refer to them go along both times, as they do with any. A true double is met as the rows take their own.</summary>
    private void Exchange(string write, List<object?[]> rows, Table table, IReadOnlyList<Column> columns, string statement)
    {
        List<int> keys = [.. Enumerable.Range(0, columns.Count).Where(i => table.Keys.Any(each => each.Kind is KeyKind.Primary or KeyKind.Unique or KeyKind.UniqueIndex && each.Columns.Contains(columns[i].Name, StringComparer.OrdinalIgnoreCase)))];
        IReadOnlyList<string> locator = table.Locator;
        string aside = $"UPDATE {Catalog.Quoted(table.Name)} SET {string.Join(',', keys.Select((key, i) => $"{Catalog.Quoted(columns[key].Name)}=?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))} WHERE {string.Join(" AND ", locator.Select((each, i) => $"{Row(each)}=?{(keys.Count + i + 1).ToString(CultureInfo.InvariantCulture)}"))}";
        Loosely(true, () =>
        {
            List<object?[]> waiting = [];
            Unchecked(() => waiting = rows.ConvertAll(Aside));
            waiting.ForEach(each => Write(write, each, table, columns, statement));
        }, table, statement, columns);

        object?[] Aside(object?[] row)
        {
            store.Heed();
            object?[] at = row[columns.Count..], nobodys = [.. keys.Select(key => Nobodys(columns[key].Type))];
            store.Run(aside, [.. nobodys, .. at]);
            for (int i = 0; i < locator.Count; i++)
            {
                string by = locator[i] == "rowid" ? table.RowNumber?.Name ?? locator[i] : locator[i];
                at[i] = keys.FindIndex(key => columns[key].Name.Equals(by, StringComparison.OrdinalIgnoreCase)) is >= 0 and var found ? nobodys[found] : at[i];
            }
            return [.. row[..columns.Count], .. at];
        }

        // Of the column's kind, and too large a number of chances for one that is there.
        static object Nobodys(SqlType type) => Catalog.Kept(type) switch { "INTEGER" => Random.Shared.NextInt64(long.MinValue, int.MinValue), "REAL" => -Random.Shared.NextDouble(), "BLOB" => Guid.NewGuid().ToByteArray(), _ => $"{Guid.NewGuid():N}" };
    }

    private Action<IHears> Deleted(DeleteSpecification delete)
    {
        if (delete.TopRowFilter is not null)
        {
            throw Binder.No(delete);
        }
        Binder binder = new(this);
        Scope scope = new();
        (Table table, string name, string from) = Aimed(delete.Target, delete.FromClause, binder, scope);
        string where = binder.Condition(delete.WhereClause, scope);
        bool isReferred = Children(table).Any();
        Returning? returns = Returned(delete.OutputClause, delete.OutputIntoClause, table, isBefore: true, isAfter: false, []);
        HoldReturns(delete.OutputClause, table, Happening.Delete);
        Fires? fires = Firing(table, Happening.Delete);
        if (where.Length == 0 && delete.FromClause is null && !isReferred && returns is null && fires is null)
        {
            // All at once, which SQLite does by letting go of the table's pages.
            return Changing(null, null, () => store.Run($"DELETE FROM {from}"));
        }
        IReadOnlyList<string> locator = table.Locator;
        string sql = $"SELECT {string.Join(',', locator.Select(each => $"{Catalog.Quoted(name)}.{Row(each)}"))} FROM {from}{where}{(delete.FromClause is null ? string.Empty : Once(name, locator))}";
        Action<object?[]?, object?[]?, object?[]>? notes = Noting(returns, fires);
        return Changing(returns, fires, () =>
        {
            List<object?[]> rows = [.. store.Ask(sql, binder.Given)];
            if (fires is { IsInstead: true })
            {
                rows.ForEach(each => notes!(Whole(table, each), null, []));
                return rows.Count;
            }
            Loosely(isReferred, () => rows.ForEach(each => Remove(table, each, notes, [])), table, "DELETE", []);
            return rows.Count;
        });
    }

    private void Remove(Table table, object?[] at, Action<object?[]?, object?[]?, object?[]>? notes, object?[] beside)
    {
        store.Heed();
        notes?.Invoke(Whole(table, at), null, beside);
        store.Run($"DELETE FROM {Catalog.Quoted(table.Name)} WHERE {string.Join(" AND ", table.Locator.Select((each, i) => $"{Row(each)}=?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))}", at);
    }

    /// <summary>The table whose rows are changed, with what others are joined to it: named there by its alias or itself, else joined to all.</summary>
    private (Table Table, string Name, string From) Aimed(TableReference target, FromClause? joined, Binder binder, Scope scope)
    {
        if (joined is null)
        {
            Table alone = Target(target, out string called);
            return (alone, called, Binder.Named(alone, called, scope));
        }
        SchemaObjectName aimed = (target as NamedTableReference ?? throw Binder.No(target)).SchemaObject;
        string from = string.Join(" CROSS JOIN ", joined.TableReferences.Select(each => binder.From(each, scope)));
        if (aimed.Identifiers.Count == 1 && scope.Sources.Find(each => each.Name.Equals(aimed.BaseIdentifier.Value, StringComparison.OrdinalIgnoreCase)) is { Name: not null } source)
        {
            return (source.Table ?? throw Binder.No(target), source.Name, from);
        }
        Table table = Find(aimed);
        List<(string Name, Table? Table, IReadOnlyList<Field> Fields)> same = scope.Sources.FindAll(each => each.Table == table);
        return same switch
        {
            [] => (table, table.Bare, $"{Binder.Named(table, table.Bare, scope)} CROSS JOIN {from}"),
            [var only] => (table, only.Name, from),
            _ => throw new SqlFault(8154, $"The table '{Whole(aimed)}' is ambiguous."),
        };
    }

    /// <summary>Has each row be found once, however many are joined to it, and none where a join has met no row of its table.</summary>
    private static string Once(string name, IReadOnlyList<string> locator)
    {
        string first = $"{Catalog.Quoted(name)}.{Row(locator[0])}";
        return $" GROUP BY {string.Join(',', locator.Select(each => $"{Catalog.Quoted(name)}.{Row(each)}"))} HAVING {first} IS NOT NULL";
    }

    private static string Row(string column) => column == "rowid" ? column : Catalog.Quoted(column);

    /// <summary>The keys that refer to a table, its own among them.</summary>
    private IEnumerable<(Table Child, Key Key)> Children(Table table) => Catalog.Tables.SelectMany(each => each.Keys, (each, key) => (each, key)).Where(each => each.key.Kind == KeyKind.Foreign && table.Name.Equals(each.key.Table, StringComparison.OrdinalIgnoreCase));

    private bool isLoose;

    /// <summary>Changes rows one at a time that may refer to one another: SQL Server looks for what is missing once all are changed. SQLite
    /// forgets what it has found missing as it is told to look at each again, so it is asked before.</summary>
    private void Loosely(bool isAsked, Action work, Table table, string statement, IReadOnlyList<Column> written)
    {
        if (!isAsked || isLoose)
        {
            work();
            return;
        }
        store.Run("PRAGMA defer_foreign_keys=ON");
        isLoose = true;
        try
        {
            work();
            if (store.HasLoose)
            {
                throw Missing(table, statement, written);
            }
        }
        finally
        {
            isLoose = false;
            store.Run("PRAGMA defer_foreign_keys=OFF");
        }
    }

    /// <summary>Which key now refers to a row that isn't there: one whose columns were written, or another's to this table.</summary>
    private SqlFault Missing(Table table, string statement, IReadOnlyList<Column> written)
    {
        IEnumerable<(Table Child, Key Key)> own = table.Keys.Where(each => each.Kind == KeyKind.Foreign && written.Any(column => each.Columns.Contains(column.Name, StringComparer.OrdinalIgnoreCase))).Select(each => (table, each));
        // One of the table to itself is found last, whichever end of it was written.
        foreach ((Table child, Key key) in own.Concat(Children(table)).OrderBy(each => table.Name.Equals(each.Key.Table, StringComparison.OrdinalIgnoreCase) && each.Child == table))
        {
            if (Catalog.Find(key.Table!) is { } parent && IsMissing(child, key))
            {
                return child == table && statement != "DELETE" ? Conflict(statement, OfKey(key, table), key.Name, parent.Shown, key.Theirs!)
                    : Conflict(statement, child == table ? "SAME TABLE REFERENCE" : "REFERENCE", key.Name, child.Shown, key.Columns);
            }
        }
        return new SqlFault(547, $"The {statement} statement conflicted with a FOREIGN KEY constraint.");

    }

    /// <summary>Whether a table has a row whose key leads to none.</summary>
    private bool IsMissing(Table child, Key key) => store.One($"SELECT 1 FROM {Catalog.Quoted(child.Name)} AS \"~child\" WHERE {string.Join(" AND ", key.Columns.Select(each => $"\"~child\".{Catalog.Quoted(each)} IS NOT NULL"))} AND NOT EXISTS (SELECT 1 FROM {Catalog.Quoted(key.Table!)} AS \"~parent\" WHERE {string.Join(" AND ", key.Columns.Zip(key.Theirs!, (mine, theirs) => $"\"~parent\".{Catalog.Quoted(theirs)}=\"~child\".{Catalog.Quoted(mine)}"))}) LIMIT 1") is not null;
}
