using System.Globalization;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>Triggers: what a database runs by itself as a table's rows change. One runs once for a statement, whatever number of rows it wrote,
/// as part of it: what fails in the one undoes the other. It finds the rows as they were and are in two tables of its own.</summary>
internal sealed partial class Session
{
    private const string After = "inserted", Before = "deleted";

    /// <summary>The numbers of what is said where a transaction ends inside a trigger, and where one caught an error itself.</summary>
    private const int EndedInside = 3609, FailedInside = 3616;

    /// <summary>What a trigger that is run is run for: what was done to its table, and to which columns.</summary>
    private sealed record Cause(Trigger Trigger, Table Table, Happening What, IReadOnlySet<string> Changed);

    /// <summary>How many transactions have ended, by which a statement sees that one did under it.</summary>
    private int ends;

    /// <summary>Whether the open transaction is a single statement's own, which its triggers see and its client is told nothing of.</summary>
    private bool isImplicit;

    /// <summary>How many points were saved before the trigger that is run: it can't go back to those.</summary>
    private int savedOutside;

    /// <summary>The trigger that is run, or that called what is; null for none.</summary>
    private Cause? Causing()
    {
        for (Frame? each = frame; each is not null; each = each.Outer)
        {
            if (each.Cause is { } cause)
            {
                return cause;
            }
        }
        return null;
    }

    public long TriggerLevel
    {
        get
        {
            long level = 0;
            for (Frame? each = frame; each is not null; each = each.Outer)
            {
                level += each.Cause is null ? 0 : 1;
            }
            return level;
        }
    }

    /// <summary>The name of the procedure or the trigger that is run; null for a batch.</summary>
    public string? Module => frame.Kept;

    /// <summary>UPDATE(column): whether the statement gave the column a value, another or the same; an INSERT gives every one.</summary>
    public bool IsChanged(string column, TSqlFragment asked)
    {
        Cause cause = frame.Cause ?? throw Binder.No(asked);
        string name = cause.Table.Of(column)?.Name ?? throw SqlFault.NoColumn(column);
        return cause.What == Happening.Insert || cause.What == Happening.Update && cause.Changed.Contains(name);
    }

    /// <summary>COLUMNS_UPDATED(): a bit for each column, the first the lowest of the first byte.</summary>
    public byte[] Changed(TSqlFragment asked)
    {
        const int Bits = 8;
        Cause cause = frame.Cause ?? throw Binder.No(asked);
        byte[] bits = new byte[cause.What == Happening.Delete ? 0 : (cause.Table.Columns.Count + Bits - 1) / Bits];
        foreach ((int i, Column each) in cause.Table.Columns.Index().Where(_ => bits.Length > 0))
        {
            bits[i / Bits] |= (byte)(IsChanged(each.Name, asked) ? 1 << (i % Bits) : 0);
        }
        return bits;
    }

    /// <summary>What a statement has run by itself: the rows it wrote, and the triggers those are for.</summary>
    private sealed class Fires(Session session, Table table, IReadOnlyList<(Happening What, Trigger Trigger)> due, IReadOnlySet<string> changed, IReadOnlyList<Led> led)
    {
        private readonly List<(object?[]? Before, object?[]? After)> rows = [];

        /// <summary>Whether a trigger runs in the statement's place, which then writes nothing itself.</summary>
        public bool IsInstead => due is [{ Trigger.IsInstead: true }];

        public void Clear()
        {
            rows.Clear();
            foreach (Led each in led)
            {
                each.Fires.Clear();
            }
        }

        /// <summary>Notes a row that was written, and before it goes those of other tables that go or change with it.</summary>
        public void Add(object?[]? before, object?[]? after, object?[] beside)
        {
            rows.Add((before, after));
            if (before is not null && after is null)
            {
                foreach (Led each in led)
                {
                    session.Follow(table, before, each);
                }
            }
        }

        public void Go(long count, IHears hears)
        {
            // Those of the rows that went along are first, from the last table to the first.
            foreach (Led each in led.Reverse())
            {
                each.Fires.GoAlong(hears);
            }
            foreach ((Happening what, Trigger trigger) in due)
            {
                IEnumerable<(object?[]? Before, object?[]? After)> own = rows.Where(each => what == (each.Before is null ? Happening.Insert : each.After is null ? Happening.Delete : Happening.Update));
                // A server that was asked gives them from the last to the first, but for one that is run in the statement's place.
                session.Fire(new Cause(trigger, table, what, changed), [.. trigger.IsInstead ? own : own.Reverse()], count, hears);
            }
        }

        private void GoAlong(IHears hears)
        {
            if (rows.Count > 0)
            {
                Go(rows.Count, hears);
            }
        }
    }

    /// <summary>A table whose rows go, or lose what they refer by, with those of another.</summary>
    private sealed record Led(Table Child, Key Key, bool Goes, Fires Fires);

    private const string GoesToo = " ON DELETE CASCADE", LosesIt = " ON DELETE SET NULL", ChangesToo = " ON UPDATE ";

    /// <summary>What a statement is to run of a table's triggers; null for nothing. One that is run isn't by what itself does, straight or by way of
    /// a procedure, as every database has it at first (RECURSIVE_TRIGGERS OFF).</summary>
    private Fires? Firing(Table table, Happening on, IEnumerable<string>? changed = null)
    {
        Trigger? running = Causing()?.Trigger;
        // What a trigger itself does to its own table nothing is run in place of.
        List<Trigger> own = [.. Catalog.TriggersOf(table.Name).Where(each => (each.On & on) != 0 && (each.IsInstead ? frame.Cause?.Table.Name != table.Name : each.Name != running?.Name))];
        HashSet<string> columns = new(changed ?? [], StringComparer.OrdinalIgnoreCase);
        List<Led> led = on.HasFlag(Happening.Delete) && !own.Exists(each => each.IsInstead) ? Leads(table) : [];
        if (on.HasFlag(Happening.Update) && Children(table).Any(each => each.Key.Clause!.Contains(ChangesToo, StringComparison.Ordinal) && each.Key.Theirs!.Any(columns.Contains) && Catalog.TriggersOf(each.Child.Name).Any(one => one.On.HasFlag(Happening.Update))))
        {
            throw Refusals.Unanswered($"UPDATE {table.Bare}");
        }
        if (own.Find(each => each.IsInstead) is { } instead)
        {
            for (Frame? each = frame; each is not null; each = each.Outer)
            {
                _ = each.Cause?.Trigger.Name == instead.Name ? throw new SqlFault(570, "INSTEAD OF triggers do not support direct recursion. The trigger execution failed.") { IsRunning = true, IsLast = true } : 0;
            }
            own = [instead];
        }
        own.ForEach(each => Foresee(each, table, on));
        return own.Count == 0 && led.Count == 0 ? null
            : new Fires(this, table, [.. ((Happening[])[Happening.Insert, Happening.Update, Happening.Delete]).Where(each => (each & on) != 0).SelectMany(what => own.Where(each => each.On.HasFlag(what)).Select(each => (what, each)))], columns, led);
    }

    /// <summary>The tables whose rows go or change with those of one, where that has a trigger run, there or further on.</summary>
    private List<Led> Leads(Table table)
    {
        List<Led> all = [];
        foreach ((Table child, Key key) in Children(table).Where(each => each.Key.Follows && each.Child.Name != table.Name))
        {
            bool goes = key.Clause!.Contains(GoesToo, StringComparison.Ordinal);
            if ((goes || key.Clause.Contains(LosesIt, StringComparison.Ordinal)) && Firing(child, goes ? Happening.Delete : Happening.Update, key.Columns) is { } fires)
            {
                all.Add(new Led(child, key, goes, fires));
            }
        }
        return all;
    }

    private void Follow(Table table, object?[] gone, Led led)
    {
        List<Column> columns = [.. table.Columns];
        object?[] by = [.. led.Key.Theirs!.Select(each => gone[columns.FindIndex(column => column.Name.Equals(each, StringComparison.OrdinalIgnoreCase))])];
        string sql = $"SELECT {Listed(led.Child.Columns.Select(each => each.Name))} FROM {Catalog.Quoted(led.Child.Name)} WHERE {string.Join(" AND ", led.Key.Columns.Select((each, i) => $"{Catalog.Quoted(each)}=?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))}";
        foreach (object?[] row in store.Ask(sql, by).ToList())
        {
            led.Fires.Add(row, led.Goes ? null : [.. led.Child.Columns.Select((each, i) => led.Key.Columns.Contains(each.Name, StringComparer.OrdinalIgnoreCase) ? null : row[i])], []);
        }
    }

    /// <summary>What of the rows a statement writes is noted: by what it gives back, and by its triggers.</summary>
    private static Action<object?[]?, object?[]?, object?[]>? Noting(Returning? returns, Fires? fires)
    {
        Action<object?[]?, object?[]?, object?[]>? notes = returns is null ? null : returns.Add;
        return fires is null ? notes : notes + fires.Add;
    }

    private readonly Dictionary<string, int> foreseenAt = new(StringComparer.Ordinal);

    /// <summary>Has what a trigger is refused for refuse the statement that would run it, before anything is done. Once for the tables as they are.</summary>
    private void Foresee(Trigger trigger, Table table, Happening on)
    {
        if (foreseenAt.TryGetValue(trigger.Text, out int at) && at == Catalog.Readings || !foreseen.Add(trigger.Text))
        {
            return;
        }
        Frame outer = frame;
        frame = Framed(new Cause(trigger, table, on, new HashSet<string>()), outer);
        try
        {
            IList<TSqlStatement> statements = Body(trigger).StatementList.Statements;
            Declare(statements, [], isProcedure: false);
            _ = Foresee(statements);
            foreseenAt[trigger.Text] = Catalog.Readings;
        }
        catch (SqlFault fault) when (!fault.IsRefusal)
        {
            // Said as its turn comes.
        }
        finally
        {
            Drop(frame);
            frame = outer;
            _ = foreseen.Remove(trigger.Text);
        }
    }

    private TriggerStatementBody Body(Trigger trigger) => Written<TriggerStatementBody>(trigger.Text);

    /// <summary>A trigger's frame, with its two tables by their columns alone.</summary>
    private Frame Framed(Cause cause, Frame? outer)
    {
        Frame made = new(cause.Trigger.Name, outer) { Cause = cause };
        foreach (string each in (string[])[After, Before])
        {
            // What takes a statement's place finds rows no rule has been asked about yet.
            made.Tables[each] = new Table($"{each}~{(++owned).ToString(CultureInfo.InvariantCulture)}", [.. cause.Table.Columns.Select(column => column with { IsNull = column.IsNull || cause.Trigger.IsInstead })], []);
        }
        return made;
    }

    private void Fire(Cause cause, IReadOnlyList<(object?[]? Before, object?[]? After)> rows, long count, IHears hears)
    {
        int begun = ends;
        (int saved, savedOutside) = (savedOutside, saves.Count);
        Frame inner = Framed(cause, null);
        try
        {
            _ = Within(inner, () =>
            {
                Fill(inner.Tables[After], rows.Select(each => each.After));
                Fill(inner.Tables[Before], rows.Select(each => each.Before));
                IList<TSqlStatement> statements = Body(cause.Trigger).StatementList.Statements;
                Declare(statements, [], isProcedure: false);
                (LastCount, LastError) = (count, 0);
                return statements;
            }, hears);
        }
        finally
        {
            savedOutside = saved;
        }
        if (ends != begun)
        {
            throw new SqlFault(EndedInside, "The transaction ended in the trigger. The batch has been aborted.") { IsLast = true };
        }
        if (isDoomed)
        {
            throw new SqlFault(FailedInside, "An error was raised during trigger execution. The batch has been aborted and the user transaction, if any, has been rolled back.") { IsLast = true, IsOfTrigger = true };
        }
    }

    private void Fill(Table table, IEnumerable<object?[]?> rows)
    {
        MakeOwn(table);
        string write = $"INSERT INTO temp.{Catalog.Quoted(table.Name)} VALUES ({string.Join(',', table.Columns.Select((_, i) => $"?{(i + 1).ToString(CultureInfo.InvariantCulture)}"))})";
        foreach (object?[] each in rows.OfType<object?[]>())
        {
            store.Heed();
            store.Run(write, each);
        }
    }

    /// <summary>Refuses a statement that gives rows back where a trigger may give some too, as the server does.</summary>
    private void HoldReturns(OutputClause? answered, Table table, Happening on)
    {
        if (answered is not null && Catalog.TriggersOf(table.Name).Any(each => (each.On & on) != 0))
        {
            throw new SqlFault(334, $"The target table '{InSchema.Said(table.Name)}' of the DML statement cannot have any enabled triggers if the statement contains an OUTPUT clause without INTO clause.");
        }
    }

    private static string ToldOfTrigger(Trigger trigger) => $"the trigger {InSchema.Said(trigger.Name)} is kept, and {InSchema.Said(trigger.Table)}'s rows can't be changed where it would run";

    private Action Made(TriggerStatementBody create)
    {
        SchemaObjectName called = create.Name;
        string name = called.BaseIdentifier.Value;
        if (create.TriggerObject.TriggerScope != TriggerScope.Normal || !IsHere(called) || create.WithAppend || create.MethodSpecifier is not null || create.Options.Any(each => each.OptionKind is not (TriggerOptionKind.Encryption or TriggerOptionKind.ExecuteAsClause)))
        {
            throw Binder.No(create.TriggerObject);
        }
        SchemaObjectName on = create.TriggerObject.Name;
        Table table = Known(on) ?? throw new SqlFault(8197, $"The object '{Whole(on)}' does not exist or is invalid for this operation.");
        if (called.SchemaIdentifier is { Value.Length: > 0 } said && !Is(said.Value, table.Schema))
        {
            throw new SqlFault(2103, $"Cannot create trigger '{Whole(called)}' because its schema is different from the schema of the target table or view.", 15);
        }
        // One made without a schema is in its table's.
        string kept = InSchema.Of(table.Schema, name);
        Trigger? before = Catalog.Trigger(kept);
        if (before is null && create is AlterTriggerStatement)
        {
            throw SqlFault.NoObject(Whole(called));
        }
        if (IsNamed(kept) && (before is null || create is CreateTriggerStatement))
        {
            throw IsThere(name);
        }
        if (before is not null && !before.Table.Equals(table.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw new SqlFault(2110, $"Cannot alter trigger '{Whole(called)}' on '{Whole(on)}' because this trigger does not belong to this object. Specify the correct trigger name or the correct target object name.", 15);
        }
        Happening what = create.TriggerActions.Aggregate(Happening.None, (all, each) => all | each.TriggerActionType switch { TriggerActionType.Insert => Happening.Insert, TriggerActionType.Update => Happening.Update, TriggerActionType.Delete => Happening.Delete, _ => throw Binder.No(create) });
        bool isInstead = create.TriggerType == TriggerType.InsteadOf;
        if (isInstead && Catalog.Triggers.FirstOrDefault(each => each != before && each.IsInstead && (each.On & what) != 0 && each.Table.Equals(table.Name, StringComparison.OrdinalIgnoreCase)) is { } other)
        {
            Happening both = ((Happening[])[Happening.Insert, Happening.Update, Happening.Delete]).First(each => (each & what & other.On) != 0);
            throw new SqlFault(2111, $"Cannot create trigger '{name}' on table '{Whole(on)}' because an INSTEAD OF {both.ToString().ToUpperInvariant()} trigger already exists on this object.");
        }
        if (isInstead && what != Happening.Insert && table.Keys.Any(each => each.Follows))
        {
            throw new SqlFault(2113, $"Cannot create INSTEAD OF DELETE or INSTEAD OF UPDATE TRIGGER '{name}' on table '{table.Bare}'. This is  because the table has a FOREIGN KEY with cascading DELETE or UPDATE.");
        }
        Trigger made = new(before?.Name ?? kept, table.Name, string.Concat(create.ScriptTokenStream.Select(each => each.Text)), what, isInstead, before?.IsOff ?? false);
        SqlFault? refused = Held(Framed(new Cause(made, table, what, new HashSet<string>()), null), create.StatementList.Statements, [], isProcedure: false);
        return () =>
        {
            Catalog.Keep(made);
            Tell(refused, ToldOfTrigger(made));
        };
    }

    /// <summary>Puts triggers in force or out of it: those named, or all of a table's.</summary>
    private Action Enforced(Table table, IList<Identifier> names, bool isAll, TriggerEnforcement how, Func<string, SqlFault> none)
    {
        List<Trigger> those = [.. isAll ? Catalog.Triggers.Where(each => each.Table.Equals(table.Name, StringComparison.OrdinalIgnoreCase))
            : names.Select(each => Catalog.Trigger(InSchema.Of(table.Schema, each.Value)) is { } one && one.Table.Equals(table.Name, StringComparison.OrdinalIgnoreCase) ? one : throw none(each.Value))];
        return () => those.ForEach(each => Catalog.Keep(each with { IsOff = how == TriggerEnforcement.Disable }));
    }

    private Action Enforced(EnableDisableTriggerStatement enforce)
    {
        if (enforce.TriggerObject.TriggerScope != TriggerScope.Normal || enforce.TriggerNames.Any(each => !IsHere(each)))
        {
            throw Binder.No(enforce);
        }
        SchemaObjectName on = enforce.TriggerObject.Name;
        Table table = Known(on) ?? throw None(Whole(on));
        return Enforced(table, [.. enforce.TriggerNames.Select(each => each.BaseIdentifier)], enforce.All, enforce.TriggerEnforcement, None);

        static SqlFault None(string name) => new(1088, $"Cannot find the object \"{name}\" because it does not exist or you do not have permissions.");
    }

    private Action Enforced(AlterTableTriggerModificationStatement enforce)
    {
        Table table = Altered(enforce.SchemaObjectName);
        return Enforced(table, enforce.TriggerNames, enforce.All, enforce.TriggerEnforcement, name => new SqlFault(4920, $"ALTER TABLE failed because trigger '{name}' on table '{table.Bare}' does not exist."));
    }
}
