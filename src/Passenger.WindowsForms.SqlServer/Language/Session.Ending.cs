using System.Diagnostics;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>ALTER DATABASE … SET SINGLE_USER WITH ROLLBACK IMMEDIATE and its like: the others that have the database open are ended, each with its
/// transaction undone, and let go of its file. It is how an app or its script gets a database to itself, to drop it or to make it anew.</summary>
internal sealed partial class Session
{
    /// <summary>The number of what is said to a connection that another has ended, and its grade, by which its client lets go of it.</summary>
    private const int Killed = 596;
    private const byte Grave = 21;

    /// <summary>Held by whoever works with the session: its own connection's thread as it answers, or another's as that ends it.</summary>
    public Lock Work { get; } = new();

    /// <summary>Ends the connection where it waits for its client, who reads no further.</summary>
    public Action? Cut { get; set; }

    private volatile bool isLetGo;

    /// <summary>Whether another connection has ended this one: its file is closed, until its client's pool gives it to somebody new.</summary>
    public bool IsLetGo => isLetGo;

    public static SqlFault IsKilled() => new(Killed, "Cannot continue the execution because the session is in the kill state.", Grave) { IsRunning = true, IsLast = true };

    private static bool IsFirst(string database) => database.Equals(Instance.First, StringComparison.OrdinalIgnoreCase);

    /// <summary>The option of a statement, in its own words, by which a database is asked for from those that have it open; null for any other.</summary>
    private static string? Whose(AlterDatabaseSetStatement set) => set.Options.Select(each => each.OptionKind switch
    {
        DatabaseOptionKind.SingleUser => "SINGLE_USER",
        DatabaseOptionKind.RestrictedUser => "RESTRICTED_USER",
        DatabaseOptionKind.ReadCommittedSnapshot => "READ_COMMITTED_SNAPSHOT",
        _ => null,
    }).FirstOrDefault(each => each is not null);

    /// <summary>The file of a database by its name: of the one the session is in its own, whatever else has the name.</summary>
    private string? FileOf(string name) => name.Equals(Database, StringComparison.OrdinalIgnoreCase) ? store.File : instance.Find(name)?.File;

    private static SqlFault Unaltered(string name) =>
        new(5011, $"User does not have permission to alter database '{name}', the database does not exist, or the database is not in a state that allows access checks.", 14) { IsRunning = true, Then = [new(5069, "ALTER DATABASE statement failed.")] };

    private void EndOthers(AlterDatabaseSetStatement set, AlterDatabaseTermination how, IHears hears)
    {
        string name = set.UseCurrent ? Database : set.DatabaseName.Value;
        string file = FileOf(name) ?? throw Unaltered(name);
        int wait = how.RollbackAfter is { } after ? int.Parse(after.Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
        for (long begun = Stopwatch.GetTimestamp(); Others().Count > 0 && Stopwatch.GetElapsedTime(begun).TotalSeconds < wait;)
        {
            Rest();
        }
        if (how.NoWait && !IsLeft(file))
        {
            throw InUse(name);
        }
        List<Session> others = Others();
        if (others.Count > 0)
        {
            Progress(0);
            instance.Alone(Rest, () => others.ForEach(End));
            Progress(100);
        }
        // Another program's can't be ended from here.
        if (!IsLeft(file))
        {
            throw InUse(name);
        }

        List<Session> Others() => instance.Inside(file, this);

        void Progress(int part) => hears.Said($"Nonqualified transactions are being rolled back. Estimated rollback completion: {part.ToString(System.Globalization.CultureInfo.InvariantCulture)}%.", 5060);
    }

    private static SqlFault InUse(string name) =>
        new(5070, $"Database state cannot be changed while other users are using the database '{name}'") { IsRunning = true, Then = [new(5069, "ALTER DATABASE statement failed.")] };

    /// <summary>Waits until nobody else has a database's file open, in this program or another (<see cref="Instance.LeavesWithin"/>); whether they have all left.</summary>
    private bool IsLeft(string file)
    {
        for (long begun = Stopwatch.GetTimestamp(); instance.Inside(file, this).Count > 0 || !IsOf(file) && Instance.IsInUse(file); Rest())
        {
            if (Stopwatch.GetElapsedTime(begun) >= instance.LeavesWithin)
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Waits a little, unless the statement is no longer wanted or this session itself is ended meanwhile.</summary>
    private void Rest()
    {
        const int Moment = 10;
        if (isLetGo)
        {
            throw IsKilled();
        }
        store.Heed();
        Thread.Sleep(Moment);
    }

    /// <summary>Ends another session once its thread is through with the statement it runs, which stops for it, or with an answer nobody reads.</summary>
    private void End(Session other)
    {
        TimeSpan patience = TimeSpan.FromSeconds(1);
        other.isLetGo = true;
        long begun = Stopwatch.GetTimestamp();
        while (!other.Work.TryEnter())
        {
            if (Stopwatch.GetElapsedTime(begun) > patience)
            {
                other.Cut?.Invoke();
            }
            Rest();
        }
        try
        {
            other.Close();
        }
        finally
        {
            other.Work.Exit();
        }
    }

    public bool IsOf(string file) => !isLetGo && store.File == file;
}
