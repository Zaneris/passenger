namespace Passenger.App.Database;

/// <summary>What connections keep open between pieces of work, their SSH tunnels (<see cref="SshTunnels"/>) and Cassandra
/// clusters (<see cref="CassandraClusters"/>), held for each window whose work uses them: two windows on one folder list its
/// connections made by hand by one id, and share what each keeps open. A window lets go of a connection as it closes,
/// changes or forgets it, or ends; what the connection keeps open is let go once no other window holds it.</summary>
internal static class HeldConnections
{
    private static readonly Dictionary<Guid, HashSet<object>> Holders = [];

    /// <summary>Holds a connection for a window's work on it, from the work's start until the window lets it go.</summary>
    public static void Hold(object window, Guid connection)
    {
        lock (Holders)
        {
            if (!Holders.TryGetValue(connection, out HashSet<object>? by))
            {
                Holders[connection] = by = [];
            }
            by.Add(window);
        }
    }

    /// <summary>Lets go of connections for a window, every one it holds too where <paramref name="every"/> (the window's end):
    /// the tunnels and clusters of each no other window holds are let go, those no window held among them.</summary>
    public static void LetGo(object window, IEnumerable<Guid> connections, bool every = false)
    {
        List<Guid> unheld = [];
        lock (Holders)
        {
            IEnumerable<Guid> letting = every ? connections.Concat(Holders.Where(h => h.Value.Contains(window)).Select(h => h.Key)) : connections;
            foreach (Guid connection in letting.Distinct().ToList())
            {
                if (Holders.TryGetValue(connection, out HashSet<object>? by))
                {
                    by.Remove(window);
                    if (by.Count > 0)
                    {
                        continue;
                    }
                    Holders.Remove(connection);
                }
                unheld.Add(connection);
            }
        }
        SshTunnels.Close(unheld);
        CassandraClusters.Close(unheld);
    }
}
