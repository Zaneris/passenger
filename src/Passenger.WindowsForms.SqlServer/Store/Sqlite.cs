using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Passenger.WindowsForms.SqlServer.Store;

/// <summary>What SQLite answers where it refuses: its own code and words.</summary>
internal sealed class SqliteFault(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

/// <summary>One connection to an SQLite file, used by one thread at a time. A value is a long, a double, a string, bytes or null. What a
/// function of ours throws inside a statement ends it and comes out as it was thrown.</summary>
internal sealed unsafe class Sqlite : IDisposable
{
    /// <summary>How many statements are kept ready to run again.</summary>
    private const int MostKept = 64;

    /// <summary>How often a long statement asks whether it is still wanted, in SQLite's own steps.</summary>
    private const int StepsApart = 20_000;

    private readonly nint database;
    private readonly GCHandle own;
    private readonly List<GCHandle> held = [];
    private readonly Dictionary<string, nint> ready = new(StringComparer.Ordinal);
    private readonly HashSet<nint> running = [];
    private Exception? thrown;
    private bool isClosed;

    public Sqlite(string file)
    {
        File = file;
        int code = Native.sqlite3_open_v2(file, out database, Native.ReadWrite | Native.Create | Native.NoMutex, 0);
        if (code != Native.Ok)
        {
            SqliteFault fault = new(code, Said());
            _ = Native.sqlite3_close_v2(database);
            throw fault;
        }
        own = GCHandle.Alloc(this, GCHandleType.Weak);
        _ = Native.sqlite3_extended_result_codes(database, 1);
        _ = Native.sqlite3_busy_handler(database, &Wait, GCHandle.ToIntPtr(own));
        Native.sqlite3_progress_handler(database, StepsApart, &Asked, GCHandle.ToIntPtr(own));
        try
        {
            // What a commit has answered is on the disk, past a crash and a power cut, whichever connection moves it into the one file.
            Run("PRAGMA synchronous=FULL");
            Run("PRAGMA fullfsync=ON");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public string File { get; }

    /// <summary>Has the file to itself until this is disposed of: whoever else opens it waits. False where somebody has it open.</summary>
    public bool IsAlone()
    {
        try
        {
            _ = One("PRAGMA locking_mode=EXCLUSIVE");
            if (One("PRAGMA journal_mode=DELETE") is not "delete")
            {
                return false;
            }
            Run("BEGIN EXCLUSIVE");
            Run("COMMIT");
            return true;
        }
        catch (SqliteFault fault) when ((fault.Code & 0xFF) == Native.Busy)
        {
            return false;
        }
    }

    /// <summary>Puts all that is in another database in the place of what is in this one, whole or not at all, in the same file: whoever waits
    /// for it reads the new one, where a file moved over it would leave them with one that is nowhere any more.</summary>
    public void TakeIn(Sqlite other)
    {
        nint backup = Native.sqlite3_backup_init(database, "main", other.database, "main");
        if (backup == 0)
        {
            throw new SqliteFault(Native.Failed, Said());
        }
        int step = Native.sqlite3_backup_step(backup, -1), finished = Native.sqlite3_backup_finish(backup);
        if (step != Native.Done)
        {
            throw new SqliteFault(finished == Native.Ok ? step : finished, Said());
        }
    }

    /// <summary>Whether the statement running is no longer wanted: asked now and then as it reads and as it waits for another's write. One that
    /// writes is never stopped within SQLite, which would undo the whole transaction with it: <see cref="Heed"/> does between its rows.</summary>
    public Func<bool>? IsStopped { get; set; }

    private static readonly TimeSpan Apart = TimeSpan.FromMilliseconds(50);
    private long asked;
    private bool isReading;

    /// <summary>Stops here where the statement is no longer wanted: asked before each row that is written, and looked up now and then.</summary>
    public void Heed()
    {
        if (IsStopped is { } isStopped && Stopwatch.GetElapsedTime(asked) >= Apart)
        {
            asked = Stopwatch.GetTimestamp();
            if (isStopped())
            {
                throw Stopped();
            }
        }
    }

    private static SqliteFault Stopped() => new(Native.Interrupted, "interrupted");

    /// <summary>When waiting for another connection's write is given up.</summary>
    public TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Whether a transaction is open. SQLite may have ended it by itself, all of it undone: where the disk is full, or can't be read.</summary>
    public bool IsInTransaction => Native.sqlite3_get_autocommit(database) == 0;

    /// <summary>Whether the file is no longer where it was opened: what is written then is in no file a person has.</summary>
    public bool IsGone => Native.sqlite3_file_control(database, 0, Native.HasMoved, out int moved) == Native.Ok && moved != 0;

    /// <summary>Whether rows are missing, so far, that others refer to, where that is looked at only at the end (defer_foreign_keys).</summary>
    public bool HasLoose => Native.sqlite3_db_status(database, Native.Deferred, out int loose, out _, 0) == Native.Ok && loose != 0;

    private string Said() => Marshal.PtrToStringUTF8(Native.sqlite3_errmsg(database)) ?? string.Empty;

    /// <summary>Runs a statement, or several with nothing given; how many rows the last changed.</summary>
    public long Run(string sql, params IReadOnlyList<object?> given)
    {
        foreach (object?[] _ in Ask(sql, given))
        {
        }
        return Native.sqlite3_changes64(database);
    }

    public object? One(string sql, params IReadOnlyList<object?> given)
    {
        foreach (object?[] row in Ask(sql, given))
        {
            return row[0];
        }
        return null;
    }

    /// <summary>The rows a statement answers with, read as they are asked for.</summary>
    public IEnumerable<object?[]> Ask(string sql, params IReadOnlyList<object?> given)
    {
        nint statement = Ready(sql);
        running.Add(statement);
        try
        {
            for (int i = 0; i < given.Count; i++)
            {
                Bind(statement, i + 1, given[i]);
            }
            int code;
            while ((code = Step(statement)) == Native.Row)
            {
                yield return Row(statement);
            }
            if (code != Native.Done)
            {
                throw Fault(code);
            }
        }
        finally
        {
            _ = Native.sqlite3_reset(statement);
            _ = Native.sqlite3_clear_bindings(statement);
            running.Remove(statement);
        }
    }

    private int Step(nint statement)
    {
        thrown = null;
        // BEGIN, COMMIT and their like change nothing by themselves to SQLite, but give no rows either.
        isReading = Native.sqlite3_stmt_readonly(statement) != 0 && Native.sqlite3_column_count(statement) > 0;
        return Native.sqlite3_step(statement);
    }

    private Exception Fault(int code) => thrown is { } own ? own : (code & 0xFF) == Native.Busy && IsStopped?.Invoke() == true ? Stopped() : new SqliteFault(code, Said());

    private nint Ready(string sql)
    {
        ObjectDisposedException.ThrowIf(isClosed, this);
        if (ready.TryGetValue(sql, out nint kept) && !running.Contains(kept))
        {
            return kept;
        }
        byte[] text = Units.Stored(sql);
        nint statement;
        fixed (byte* first = text)
        {
            int code = Native.sqlite3_prepare_v2(database, first, text.Length, out statement, out _);
            if (code != Native.Ok)
            {
                throw Fault(code);
            }
        }
        if (ready.Count >= MostKept)
        {
            foreach ((string old, nint idle) in ready.Where(each => !running.Contains(each.Value)).ToList())
            {
                _ = Native.sqlite3_finalize(idle);
                ready.Remove(old);
            }
        }
        if (!ready.TryAdd(sql, statement))
        {
            // The same statement inside itself: as a name of its own, so that both are let go of.
            ready.Add($"{sql} --{statement}", statement);
        }
        return statement;
    }

    private static void Bind(nint statement, int at, object? value)
    {
        switch (value)
        {
            case null:
                _ = Native.sqlite3_bind_null(statement, at);
                break;
            case long number:
                _ = Native.sqlite3_bind_int64(statement, at, number);
                break;
            case double number:
                _ = Native.sqlite3_bind_double(statement, at, number);
                break;
            case string text:
                byte[] letters = Units.Stored(text);
                fixed (byte* first = letters)
                {
                    byte none = 0;
                    _ = Native.sqlite3_bind_text(statement, at, letters.Length == 0 ? &none : first, letters.Length, Native.Copied);
                }
                break;
            case byte[] bytes:
                fixed (byte* first = bytes)
                {
                    byte none = 0;
                    _ = Native.sqlite3_bind_blob(statement, at, bytes.Length == 0 ? &none : first, bytes.Length, Native.Copied);
                }
                break;
            default:
                throw new InvalidDataException(value.GetType().Name);
        }
    }

    private static object?[] Row(nint statement)
    {
        object?[] row = new object?[Native.sqlite3_column_count(statement)];
        for (int i = 0; i < row.Length; i++)
        {
            row[i] = Value(Native.sqlite3_column_value(statement, i));
        }
        return row;
    }

    private static object? Value(nint value)
    {
        switch (Native.sqlite3_value_type(value))
        {
            case Native.Integer:
                return Native.sqlite3_value_int64(value);
            case Native.Real:
                return Native.sqlite3_value_double(value);
            case Native.Text:
                byte* text = Native.sqlite3_value_text(value);
                return Units.Stored(new ReadOnlySpan<byte>(text, Native.sqlite3_value_bytes(value)));
            case Native.Blob:
                byte* bytes = Native.sqlite3_value_blob(value);
                return new ReadOnlySpan<byte>(bytes, Native.sqlite3_value_bytes(value)).ToArray();
            default:
                return null;
        }
    }

    private nint Hold(object kept)
    {
        GCHandle handle = GCHandle.Alloc(kept);
        held.Add(handle);
        return GCHandle.ToIntPtr(handle);
    }

    /// <summary>Gives statements a function; one that always answers the same may stand in a table's check too.</summary>
    public void Add(string name, Func<object?[], object?> function, bool isSteady = true)
    {
        Check(Native.sqlite3_create_function_v2(database, name, -1, Native.Utf8 | (isSteady ? Native.Deterministic : 0), Hold(new Called(this, function)), &Call, null, null, null));
    }

    /// <summary>Gives statements a function of a whole group: what is made for each group takes each row's values and ends in an answer.</summary>
    public void AddOfGroup(string name, Func<IOfGroup> made)
    {
        Check(Native.sqlite3_create_function_v2(database, name, -1, Native.Utf8, Hold(new Grouped(this, made)), null, &Take, &End, null));
    }

    public void AddOrder(string name, Func<string, string, int> compares)
    {
        Check(Native.sqlite3_create_collation_v2(database, name, Native.Utf8, Hold(compares), &Compare, null));
    }

    private void Check(int code)
    {
        if (code != Native.Ok)
        {
            throw new SqliteFault(code, Said());
        }
    }

    private sealed record Called(Sqlite Owner, Func<object?[], object?> Function);

    private sealed record Grouped(Sqlite Owner, Func<IOfGroup> Made);

    private static T Held<T>(nint handle) where T : class => (T)GCHandle.FromIntPtr(handle).Target!;

    [UnmanagedCallersOnly]
    private static void Call(nint context, int count, nint* values)
    {
        Called called = Held<Called>(Native.sqlite3_user_data(context));
        try
        {
            Answer(context, called.Function(Given(count, values)));
        }
        catch (Exception e)
        {
            called.Owner.Fail(context, e);
        }
    }

    [UnmanagedCallersOnly]
    private static void Take(nint context, int count, nint* values)
    {
        Grouped grouped = Held<Grouped>(Native.sqlite3_user_data(context));
        try
        {
            nint* kept = (nint*)Native.sqlite3_aggregate_context(context, sizeof(nint));
            if (*kept == 0)
            {
                *kept = GCHandle.ToIntPtr(GCHandle.Alloc(grouped.Made()));
            }
            Held<IOfGroup>(*kept).Take(Given(count, values));
        }
        catch (Exception e)
        {
            grouped.Owner.Fail(context, e);
        }
    }

    [UnmanagedCallersOnly]
    private static void End(nint context)
    {
        Grouped grouped = Held<Grouped>(Native.sqlite3_user_data(context));
        nint* kept = (nint*)Native.sqlite3_aggregate_context(context, 0);
        try
        {
            Answer(context, (kept is null || *kept == 0 ? grouped.Made() : Held<IOfGroup>(*kept)).Answer());
        }
        catch (Exception e)
        {
            grouped.Owner.Fail(context, e);
        }
        finally
        {
            if (kept is not null && *kept != 0)
            {
                GCHandle.FromIntPtr(*kept).Free();
                *kept = 0;
            }
        }
    }

    /// <summary>Nothing may be thrown through SQLite's own frames: it is kept, and thrown again as the statement has ended.</summary>
    private void Fail(nint context, Exception e)
    {
        thrown ??= e;
        byte none = 0;
        Native.sqlite3_result_error(context, &none, 0);
    }

    private static object?[] Given(int count, nint* values)
    {
        object?[] given = new object?[count];
        for (int i = 0; i < count; i++)
        {
            given[i] = Value(values[i]);
        }
        return given;
    }

    private static void Answer(nint context, object? value)
    {
        byte none = 0;
        switch (value)
        {
            case null:
                Native.sqlite3_result_null(context);
                break;
            case long number:
                Native.sqlite3_result_int64(context, number);
                break;
            case double number:
                Native.sqlite3_result_double(context, number);
                break;
            case string text:
                byte[] letters = Units.Stored(text);
                fixed (byte* first = letters)
                {
                    Native.sqlite3_result_text(context, letters.Length == 0 ? &none : first, letters.Length, Native.Copied);
                }
                break;
            case byte[] bytes:
                fixed (byte* first = bytes)
                {
                    Native.sqlite3_result_blob(context, bytes.Length == 0 ? &none : first, bytes.Length, Native.Copied);
                }
                break;
            default:
                throw new InvalidDataException(value.GetType().Name);
        }
    }

    [UnmanagedCallersOnly]
    private static int Compare(nint handle, int length, byte* one, int otherLength, byte* other)
    {
        ReadOnlySpan<byte> a = new(one, length), b = new(other, otherLength);
        return a.SequenceEqual(b) ? 0 : Held<Func<string, string, int>>(handle)(Units.Stored(a), Units.Stored(b));
    }

    /// <summary>Another connection is writing: waits a little longer each time, until it is no longer worth it.</summary>
    [UnmanagedCallersOnly]
    private static int Wait(nint handle, int times)
    {
        if (GCHandle.FromIntPtr(handle).Target is not Sqlite owner || owner.IsStopped?.Invoke() == true)
        {
            return 0;
        }
        const int Longest = 25;
        // The first ones are 1 to 25 ms, 325 ms together; each after them the longest.
        double waited = times < Longest ? times * (times + 1) / 2d : Longest * (Longest + 1) / 2d + (times - Longest) * (double)Longest;
        if (waited > owner.Patience.TotalMilliseconds)
        {
            return 0;
        }
        Thread.Sleep(Math.Min(times + 1, Longest));
        return 1;
    }

    [UnmanagedCallersOnly]
    private static int Asked(nint handle) => GCHandle.FromIntPtr(handle).Target is Sqlite { isReading: true } owner && owner.IsStopped?.Invoke() == true ? 1 : 0;

    public void Dispose()
    {
        if (isClosed)
        {
            return;
        }
        isClosed = true;
        foreach (nint statement in ready.Values)
        {
            _ = Native.sqlite3_finalize(statement);
        }
        ready.Clear();
        _ = Native.sqlite3_close_v2(database);
        held.ForEach(each => each.Free());
        held.Clear();
        own.Free();
    }
}

/// <summary>What is kept of a group's rows until its answer.</summary>
internal interface IOfGroup
{
    void Take(object?[] values);

    object? Answer();
}
