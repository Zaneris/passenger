using Cassandra;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Each Cassandra connection's cluster, as the driver is meant to be used: made at the connection's first piece of
/// work and held for every one after (a cluster is heavy to make: its control connection, the nodes it reads, a pool for
/// each session), shut down only as the connection is let go (closed, changed, forgotten, its window ending) or where it
/// failed to connect or reached no node, so the next piece of work makes it anew. Its sessions are kept by where their work
/// starts: the explorer's reads, which name their keyspace, in none; a console's runs, one at a time, in the keyspace they
/// run in, a session a run's USE moved to another keyspace let go after that run.</summary>
public static class CassandraClusters
{
    private static readonly Dictionary<Guid, Held> Open = [];

    private static int made;

    /// <summary>How many clusters this process has made: one for each connection held, and one more each time it was let go.</summary>
    public static int Made => Volatile.Read(ref made);

    /// <summary>Whether a connection's cluster is held.</summary>
    public static bool Holds(Guid connection)
    {
        lock (Open)
        {
            return Open.ContainsKey(connection);
        }
    }

    /// <summary>Runs work on a session of a connection's cluster, one made by <paramref name="build"/> where none is held or
    /// the one held reaches otherwise (<paramref name="reach"/>: its contact points, port and sign-in): a console's run in
    /// <paramref name="keyspace"/> (none where empty), each in turn; with no keyspace given, a read.</summary>
    internal static async Task<T> WorkAsync<T>(Guid connection, string reach, Func<Cluster> build, string? keyspace, Func<ISession, Task<T>> work, CancellationToken cancel)
    {
        (bool Run, string Keyspace) key = (keyspace is not null, keyspace ?? string.Empty);
        while (true)
        {
            Held held = HeldFor(connection, reach, build);
            Started started = held.Start(key);
            await started.Session.Ended().WaitAsync(cancel);
            if (!started.Session.IsCompletedSuccessfully)
            {
                // A connect that failed leaves no cluster behind: the next piece of work tries afresh.
                LetGo(connection, held);
            }
            ISession session = await started.Session;
            if (!key.Run)
            {
                return await Reached(connection, held, () => work(session));
            }
            await started.Turn.WaitAsync(cancel);
            try
            {
                if (held.Current(key, started))
                {
                    return await Reached(connection, held, () => work(session));
                }
            }
            finally
            {
                if ((session.Keyspace ?? string.Empty) != key.Keyspace && held.Drop(key, started))
                {
                    UnawaitedWork.Dismiss(BackgroundWork.Run(() => session.ShutdownAsync()));
                }
                started.Turn.Release();
            }
        }
    }

    /// <summary>Work's answer, the cluster let go where it reached no node, so the next piece of work connects afresh rather
    /// than wait out the driver's own reconnecting.</summary>
    private static async Task<T> Reached<T>(Guid connection, Held held, Func<Task<T>> work)
    {
        try
        {
            return await work();
        }
        catch (NoHostAvailableException)
        {
            LetGo(connection, held);
            throw;
        }
    }

    /// <summary>Lets go of connections' clusters, each shut down off the window's thread once the sessions it was making
    /// have connected or failed: as a connection is closed, changed or forgotten, or its window lets it go.</summary>
    public static void Close(IReadOnlyCollection<Guid> connections)
    {
        List<Held> closing = [];
        lock (Open)
        {
            foreach (Guid connection in Open.Keys.Where(c => connections.Contains(c)).ToList())
            {
                closing.Add(Open[connection]);
                Open.Remove(connection);
            }
        }
        closing.ForEach(Shut);
    }

    /// <summary>The cluster held for a connection, made where none is or the one held reaches otherwise, which is let go.</summary>
    private static Held HeldFor(Guid connection, string reach, Func<Cluster> build)
    {
        Held? replaced;
        Held held;
        lock (Open)
        {
            if (Open.TryGetValue(connection, out replaced) && replaced.Reach == reach)
            {
                return replaced;
            }
            held = new Held(reach, build());
            Open[connection] = held;
            Interlocked.Increment(ref made);
        }
        if (replaced is not null)
        {
            Shut(replaced);
        }
        return held;
    }

    /// <summary>Lets go of a connection's cluster where it is still the one held.</summary>
    private static void LetGo(Guid connection, Held held)
    {
        lock (Open)
        {
            if (!Open.TryGetValue(connection, out Held? kept) || kept != held)
            {
                return;
            }
            Open.Remove(connection);
        }
        Shut(held);
    }

    /// <summary>Shuts a cluster down off the window's thread; the driver's own faults as it shuts are no one's to hear.</summary>
    private static void Shut(Held held) => UnawaitedWork.Dismiss(BackgroundWork.Run(() => held.ShutAsync()));

    /// <summary>A connection's cluster, what it reaches, and its sessions by where their work starts.</summary>
    private sealed class Held(string reach, Cluster cluster)
    {
        private readonly Dictionary<(bool Run, string Keyspace), Started> sessions = [];

        public string Reach => reach;

        /// <summary>The session work starting at <paramref name="key"/> runs on, begun connecting where there is none.</summary>
        public Started Start((bool Run, string Keyspace) key)
        {
            lock (sessions)
            {
                if (!sessions.TryGetValue(key, out Started? started))
                {
                    sessions[key] = started = new Started(key.Keyspace.Length > 0 ? cluster.ConnectAsync(key.Keyspace) : cluster.ConnectAsync());
                }
                return started;
            }
        }

        /// <summary>Whether a session is still the one work starting at <paramref name="key"/> runs on.</summary>
        public bool Current((bool Run, string Keyspace) key, Started started)
        {
            lock (sessions)
            {
                return sessions.TryGetValue(key, out Started? now) && now == started;
            }
        }

        /// <summary>Takes a session out of those work runs on; false where it already was.</summary>
        public bool Drop((bool Run, string Keyspace) key, Started started)
        {
            lock (sessions)
            {
                return Current(key, started) && sessions.Remove(key);
            }
        }

        /// <summary>Shuts the cluster down, and its sessions with it, once those it was making have connected or failed.</summary>
        public async Task ShutAsync()
        {
            Task[] connecting;
            lock (sessions)
            {
                connecting = [.. sessions.Values.Select(s => s.Session.Ended())];
            }
            await Task.WhenAll(connecting);
            await cluster.ShutdownAsync();
        }
    }

    /// <summary>A session as it connects, and the turn a console's runs on it take one at a time.</summary>
    private sealed class Started(Task<ISession> session)
    {
        public Task<ISession> Session => session;

        public SemaphoreSlim Turn { get; } = new(1, 1);
    }
}
