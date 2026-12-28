using Passenger.App.State;

namespace Passenger.App.Database;

/// <summary>The folder's shared connections followed as others change their file (a pull, a teammate's branch checked out):
/// taken in whole, as a start would, but for one that something works on now, whose change waits until that ends. A changed
/// server is sent no login until the person agrees, as at a start (<see cref="LoginServers"/>).</summary>
public sealed partial class DatabaseController
{
    private FollowedDocument<DatabaseState>? followedFile;

    /// <summary>What the file has of each connection made by hand whose change waits, null for one it has no more; and the
    /// found connections whose settings there wait, by their keys.</summary>
    private readonly Dictionary<Guid, KeptConnection?> waitingMade = [];
    private readonly HashSet<string> waitingFound = new(StringComparer.Ordinal);

    /// <summary>The connections an export or an import works on now.</summary>
    private readonly List<Guid> used = [];

    /// <summary>Whether a connection's table holds changes not written, or something runs in its tab, for the window to say.</summary>
    public Func<Guid, bool> HoldsEdits { get; init; } = _ => false;

    private void FollowFile(FollowedDocument<DatabaseState>? followed)
    {
        if (followedFile is { } before)
        {
            before.Changed -= OnFileChanged;
        }
        waitingMade.Clear();
        waitingFound.Clear();
        heldBack.Clear();
        followedFile = followed;
        if (followed is not null)
        {
            followed.Changed += OnFileChanged;
        }
    }

    private void OnFileChanged(object? sender, EventArgs e) => TakeIn();

    /// <summary>The found connections whose files say otherwise of them now, or no more, held as they were while something
    /// works on them, so a transaction goes on where it began.</summary>
    private readonly HashSet<Guid> heldBack = [];

    /// <summary>Takes what waited of the file's changes, and of the folder's, as what may have held it ends.</summary>
    public void TakeFile()
    {
        if (waitingMade.Count > 0 || waitingFound.Count > 0)
        {
            TakeIn();
        }
        if (heldBack.Any(id => Find(id) is not { } held || !Holds(held)))
        {
            heldBack.Clear();
            Follow();
        }
    }

    /// <summary>Holds a connection as it is while work of its own goes on, taking what waited of the file once it ends.</summary>
    private IDisposable Using(DatabaseSource source)
    {
        used.Add(source.Id);
        return new InUse(this, source.Id);
    }

    private sealed class InUse(DatabaseController controller, Guid connection) : IDisposable
    {
        public void Dispose()
        {
            controller.used.Remove(connection);
            controller.TakeFile();
        }
    }

    /// <summary>Whether something works on a connection now, which a change under it would break: a read of the explorer's, a
    /// console's run or open transaction, an export or import, a table's changes not written.</summary>
    private bool Works(DatabaseSource source) => Busy || Holds(source);

    /// <summary>Whether what works on a connection is more than a read of the explorer's.</summary>
    private bool Holds(DatabaseSource source) => used.Contains(source.Id) || HoldsEdits(source.Id)
        || consoles.Values.Any(c => c.Connection == source.Id && (c.Running || c.InTransaction));

    /// <summary>Takes in the connections as their file has them now, in its order.</summary>
    private void TakeIn()
    {
        UiThread.Check();
        if (session?.Folder is not { } folder)
        {
            return;
        }
        DatabaseState now = State;
        waitingMade.Clear();
        waitingFound.Clear();
        List<DatabaseSource> before = [.. made];
        List<Guid> moved = [];
        made.Clear();
        foreach (KeptConnection written in now.Connections)
        {
            DatabaseSource taken = AsMade(written, folder);
            DatabaseSource? had = before.FirstOrDefault(m => m.Id == written.Id);
            if (had is not null && had != taken && Works(had))
            {
                waitingMade[written.Id] = written;
                made.Add(had);
                continue;
            }
            made.Add(had == taken ? had : taken);
            if (had is not null && !had.GoesAs(taken))
            {
                moved.Add(had.Id);
            }
        }
        foreach (DatabaseSource gone in before.Where(b => now.Connections.All(c => c.Id != b.Id)))
        {
            if (Works(gone))
            {
                waitingMade[gone.Id] = null;
                made.Add(gone);
            }
            else
            {
                moved.Add(gone.Id);
            }
        }
        found = GiveWay([.. found.Select(had =>
        {
            DatabaseSource taken = Marked(had);
            if (taken != had && Works(had))
            {
                waitingFound.Add(had.FoundKey);
                return had;
            }
            if (!had.GoesAs(taken))
            {
                moved.Add(had.Id);
            }
            return taken;
        })]);
        foreach ((string path, Guid id) in now.Consoles)
        {
            consoles.TryAdd(path, new SqlConsole(path) { Connection = id });
        }
        foreach (Guid id in moved)
        {
            connected.Remove(id);
            databaseLists.Remove(id);
            ForgetCatalogs(id);
        }
        LetGoOf(moved);
        SeeMarks();
        IdeErrors.Observe(JudgeAsync());
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
