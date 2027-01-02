using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.History;

/// <summary>What Local History kept of a path: its content as first seen, a change to it, its making, its deletion, its
/// move, a label (the person's own, or the IDE's at an event such as a test run), the text typed in it and not saved, the
/// person's answer for such a text, its return after another program deleted it, as it was, or its first showing.</summary>
public enum HistoryKind
{
    Seen,
    Changed,
    Created,
    Deleted,
    Moved,
    Label,
    Unsaved,
    Answered,
    Returned,
    Opened,
}

/// <summary>One thing Local History kept, in a change set (what happened together: a save, the changes made elsewhere
/// seen at once, a revert, a Git checkout): when, to which path (and where a move took it), its content before and after
/// by hash (null for none: not made yet, or deleted), and the set's name when it has one. A text not saved is what was typed
/// after, over what the file was read with before; its answer names it before.</summary>
public sealed record HistoryEvent(long Set, DateTimeOffset Time, HistoryKind Kind, string? Path, string? To, string? Before, string? After,
    [VerbatimWords("a change set's name, kept as what named it said it then; one changes.log keeps as a key (External change) is said where shown")] string? Name,
    bool System = false)
{
    /// <summary>The Passenger that kept a text not saved, by its process.</summary>
    public string? By { get; init; }
}

/// <summary>How long and how much Local History keeps: 5 days of activity (a pause of 12 hours or more counts for
/// nothing, so a holiday keeps what came before it), and no more content than a size; and its clock.</summary>
public sealed record HistoryKeeping(int Days = 5, long Bytes = 256L * 1024 * 1024)
{
    public Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.Now;
}

/// <summary>What a delete took, read before it went, so Local History can bring it back.</summary>
public sealed record HistoryDeletion(string Path, IReadOnlyList<(string Path, byte[] Bytes)> Files);

/// <summary>The Local History of an open folder, under <c>workspaces/&lt;name&gt;-&lt;hash&gt;/localHistory/</c>: each
/// version of its text files saved, changed elsewhere, deleted or moved, once per hash, compressed, in <c>blobs/</c>, and
/// what happened a line each in <c>changes.log</c>, labels too. Recording is queued and done in order off the UI thread as
/// background work, so a save only reads the file it writes over; it is pruned to <see cref="HistoryKeeping"/> as it opens
/// and once a day. Another Passenger keeping it in the same state (an agent's, over --mcp) appends to the same log, whose
/// lines this one takes in before it keeps what it heard, so a change is kept once, under the name of what made it.
/// Thread-safe; <see cref="Changed"/> comes on the UI thread.</summary>
public sealed partial class LocalHistory
{
    /// <summary>The name changes.log keeps for changes made by another program, said in each reader's language where it is
    /// shown (<see cref="HistoryRows"/>).</summary>
    public const string ExternalChange = "External change";

    /// <summary>The most files of a folder made or deleted the history looks at at once.</summary>
    private const int WalkLimit = 5000;

    /// <summary>The pause between activities past which the time between counts for nothing.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromHours(12);

    /// <summary>How long after a named activity ends the changes seen elsewhere still take its name: what a Git checkout
    /// wrote is heard a moment after it ended.</summary>
    private static readonly TimeSpan Lingering = TimeSpan.FromSeconds(2);

    /// <summary>A blob none of the history names is deleted only once it is this old, since another Passenger on the
    /// same folder may have written it for a line it is about to add.</summary>
    private static readonly TimeSpan Orphaned = TimeSpan.FromMinutes(10);

    /// <summary>How long a prune waits for another Passenger keeping the history in the same state to let go of it before it
    /// leaves it for its next turn, and how often a change, which waits on however long that takes, says it is waiting.</summary>
    private static readonly TimeSpan HeldFor = TimeSpan.FromSeconds(10);

    /// <summary>How long after a change another Passenger on the same state may hear it and keep it as an external change
    /// before the record of the one that made it comes: a record coming later is of a change of its own.</summary>
    private static readonly TimeSpan HeardWithin = TimeSpan.FromMinutes(1);

    /// <summary>How long after a change made elsewhere to a file was kept it waits to be read for the next: a program
    /// writing a file without pause (a log, a database in the open folder) has it read, hashed and kept whole this often
    /// at most, its last write kept this long after it at most, where each of its writes was.</summary>
    private static readonly TimeSpan ReadAgainAfter = TimeSpan.FromSeconds(10);

    private static readonly Dictionary<string, LocalHistory> Stores = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Compact = new() { WriteIndented = false };

    private readonly object gate = new();
    private readonly List<HistoryEvent> events = [];
    private readonly Dictionary<string, string?> known = new(PathNames.Comparer);

    /// <summary>Each path's last change kept (made, changed, deleted or moved), by which a second record of that same change
    /// is told (<see cref="Twice"/>).</summary>
    private readonly Dictionary<string, HistoryEvent> lastChange = new(PathNames.Comparer);

    /// <summary>How far the log has been taken in, on the queue: the byte after the last line read, and that line with its
    /// break, which a log written again since (pruned) no longer holds there.</summary>
    private long readTo;
    private byte[] readLine = [];

    /// <summary>The lines this store appended where the log could not be read first, on the queue: passed over when a read
    /// of the log meets them.</summary>
    private readonly HashSet<string> unread = new(StringComparer.Ordinal);

    /// <summary>The saves of each path queued and not yet recorded, whose new content the disk may already hold.</summary>
    private readonly Dictionary<string, int> writing = new(PathNames.Comparer);

    /// <summary>When a change made elsewhere to each file was last kept (<see cref="ReadAgainAfter"/>), a timestamp of
    /// <see cref="Stopwatch.GetTimestamp"/>'s, and the files changed since that wait for their turn; on the gate.</summary>
    private readonly Dictionary<string, long> readForElsewhere = new(PathNames.Comparer);
    private readonly HashSet<string> waitingTurn = new(PathNames.Comparer);
    private bool turnComing;

    /// <summary>Which of the files made or changed elsewhere that it does not know are read, on the queue.</summary>
    private readonly BulkArrivals arrivals = new();

    private readonly Queue<Action> jobs = new();
    private readonly string log;
    /// <summary>What the history's lock file is named after (<see cref="Hold"/>), so it is changes.lock beside the log.</summary>
    private readonly string held;
    private readonly string blobs;
    private readonly string stateFolder;
    private bool draining;
    private volatile bool heldElsewhere;
    private bool changed;
    private int users;
    private long lastSet;
    private DateOnly prunedOn;
    private int sincePrune;
    private (long Set, string Name)? activity;
    private int activityDepth;
    private (long Set, string Name, Deadline Until)? lingering;

    /// <summary>When each named activity's moment ended (its end, and <see cref="Lingering"/> after), by its set: a change
    /// written to a file after it is no longer that activity's, however early the watcher heard the file.</summary>
    private readonly Dictionary<long, DateTime> endedAt = [];

    /// <summary>The activities over files alone (<see cref="Over"/>), under way or just ended, on the gate.</summary>
    private readonly List<Claim> claims = [];

    /// <summary>The change set the saves made on this flow are kept under, whatever activity is under way (<see cref="Activity.Own"/>).</summary>
    private readonly AsyncLocal<(long Set, string Name)?> own = new();

    private LocalHistory(string folder, string stateFolder, HistoryKeeping keeping)
    {
        Folder = folder;
        this.stateFolder = stateFolder;
        Keeping = keeping;
        Root = Path.Combine(State.ProjectState.FolderOf(stateFolder, folder), "localHistory");
        log = Path.Combine(Root, "changes.log");
        held = Path.Combine(Root, "changes");
        blobs = Path.Combine(Root, "blobs");
        lastSet = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000;
        // Read first: what is recorded from now on follows what was kept.
        Enqueue(Load);
        FileText.Wrote += OnWrote;
    }

    /// <summary>The open folder whose files it keeps.</summary>
    public string Folder { get; }

    /// <summary>Whether it keeps what happens from now on (Settings' Keep Local History): off, it keeps nothing new, a label
    /// included, and what it kept is read and put back as ever.</summary>
    public bool KeepsNew
    {
        get => keepsNew;
        set => keepsNew = value;
    }

    private volatile bool keepsNew = true;

    /// <summary>Which files Git ignores: what another program does to one of them the person never opened nor changed here
    /// (a build's generated file) is kept out. Null where nobody can say, and every file is kept.</summary>
    public Vcs.IgnoredFiles? Ignored { get; set; }

    /// <summary>Where it is kept.</summary>
    public string Root { get; }

    public HistoryKeeping Keeping { get; }

    /// <summary>What it kept changed: a change recorded, or old ones pruned. On the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>A file it is about to read for what the folder watcher saw, on the queue's thread: for a test of what it
    /// reads.</summary>
    public event Action<string>? Reading;

    /// <summary>A folder's history, shared by every window of this process that has the folder open with the same state
    /// folder, however each names it; let go with <see cref="Release"/>. The state folder is made canonical, as the paths
    /// noticed are, so the history keeps nothing written there: its own writes, heard where the state folder lies inside
    /// the open folder, would each be kept by another.</summary>
    public static LocalHistory Open(string folder, string stateFolder, HistoryKeeping keeping)
    {
        stateFolder = PathNames.Canonical(stateFolder);
        string key = State.ProjectState.FolderOf(stateFolder, folder);
        lock (Stores)
        {
            if (!Stores.TryGetValue(key, out LocalHistory? history))
            {
                history = new LocalHistory(folder, stateFolder, keeping);
                Stores[key] = history;
            }
            history.users++;
            return history;
        }
    }

    /// <summary>A window no longer has the folder open; the last to let go stops recording (what is queued is still
    /// written).</summary>
    public void Release()
    {
        lock (Stores)
        {
            if (--users > 0)
            {
                return;
            }
            Stores.Remove(State.ProjectState.FolderOf(stateFolder, Folder));
            FileText.Wrote -= OnWrote;
        }
    }

    /// <summary>Names what is recorded until disposed, one change set (an activity: a revert, a Git checkout, a
    /// refactoring): the saves made meanwhile, and what the folder watcher sees changed meanwhile and a moment after.
    /// Nested, the outermost names them.</summary>
    public Activity During(string name)
    {
        lock (gate)
        {
            if (activityDepth++ == 0)
            {
                if (lingering is { } previous)
                {
                    if (!previous.Until.Passed)
                    {
                        endedAt[previous.Set] = DateTime.UtcNow;
                    }
                    lingering = null;
                }
                activity = (NewSet(), name);
            }
            return new Activity(this, activity!.Value);
        }
    }

    private void End()
    {
        lock (gate)
        {
            if (--activityDepth == 0 && activity is { } ended)
            {
                lingering = (ended.Set, ended.Name, Deadline.In(Lingering));
                activity = null;
                foreach (long old in endedAt.Where(e => e.Value < DateTime.UtcNow - HeardWithin).Select(e => e.Key).ToList())
                {
                    endedAt.Remove(old);
                }
                endedAt[ended.Set] = DateTime.UtcNow + Lingering;
            }
        }
    }

    /// <summary>Names one change set until disposed, and a moment after, as <see cref="During"/> does, but of
    /// <paramref name="files"/> alone: what the folder watcher sees written to them by then, however late it hears it,
    /// and the saves made within its <see cref="Activity.Own"/>. The person's saves meanwhile, and every other file's
    /// changes, stay their own (a package change, which another program writes for a while). One <paramref name="joining"/>
    /// an earlier activity names its files in that one's set, so a change made in steps is one set.</summary>
    public Activity Over(string name, IEnumerable<string> files, Activity? joining = null)
    {
        lock (gate)
        {
            Claim claim = new(joining?.Named ?? (NewSet(), name), new HashSet<string>(files.Select(PathNames.Canonical), PathNames.Comparer));
            claims.Add(claim);
            return new Activity(this, claim.Named, claim);
        }
    }

    /// <summary>An activity <see cref="Over"/> files alone that the calling flow does whole, so its own saves until disposed are named too.</summary>
    public IDisposable OverOwn(string name, IEnumerable<string> files)
    {
        Activity over = Over(name, files);
        return new Whole(over, over.Own());
    }

    private sealed class Whole(Activity over, IDisposable own) : IDisposable
    {
        public void Dispose()
        {
            own.Dispose();
            over.Dispose();
        }
    }

    /// <summary>An activity over files alone ended: what the watcher sees of them a moment after is still its.</summary>
    private void End(Claim claim)
    {
        lock (gate)
        {
            DateTime until = DateTime.UtcNow + Lingering;
            claim.Until = until;
            endedAt[claim.Named.Set] = endedAt.TryGetValue(claim.Named.Set, out DateTime later) && later > until ? later : until;
            claims.RemoveAll(c => c.Until < DateTime.UtcNow - HeardWithin);
        }
    }

    /// <summary>The activity over files that names what the watcher saw of a file now, if any: one ended a while ago still
    /// does, heard late, unless another activity names what is seen now, its notice taking only what was written before its
    /// moment ended (<see cref="NamedUntil"/>).</summary>
    private (long Set, string Name)? Claimed(string path)
    {
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            bool another = activity is not null || (lingering is { } after && !after.Until.Passed);
            return claims.LastOrDefault(c => c.Files.Contains(path) && (c.Until == DateTime.MaxValue || (!another && now - HeardWithin < c.Until)))?.Named;
        }
    }

    /// <summary>An activity under way until disposed (<see cref="During"/>, or <see cref="Over"/> its files alone), whose
    /// change set also names the saves made within <see cref="Own"/> on any thread, before it ends or after.</summary>
    public sealed class Activity : IDisposable
    {
        private readonly LocalHistory history;
        private readonly Claim? over;
        private int ended;

        internal Activity(LocalHistory history, (long Set, string Name) named, Claim? over = null)
        {
            this.history = history;
            this.over = over;
            Named = named;
        }

        /// <summary>The change set it names and its name.</summary>
        internal (long Set, string Name) Named { get; }

        /// <summary>Names the saves made on the calling flow until disposed, and nothing else: a change's own writes made
        /// off the window's thread while the person saves other files.</summary>
        public IDisposable Own()
        {
            (long Set, string Name)? outer = history.own.Value;
            history.own.Value = Named;
            return new Owning(history, outer);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0)
            {
                if (over is null)
                {
                    history.End();
                }
                else
                {
                    history.End(over);
                }
            }
        }
    }

    /// <summary>The files an activity over files alone names, until when (none while it is under way).</summary>
    internal sealed class Claim((long Set, string Name) named, HashSet<string> files)
    {
        public (long Set, string Name) Named { get; } = named;

        public HashSet<string> Files { get; } = files;

        public DateTime Until { get; set; } = DateTime.MaxValue;
    }

    private sealed class Owning(LocalHistory history, (long Set, string Name)? outer) : IDisposable
    {
        public void Dispose() => history.own.Value = outer;
    }

    /// <summary>A file the editor opened, with the bytes it read: its content is known from now on, so a change made
    /// elsewhere has something to compare with; one changed since the history last saw it is an external change.</summary>
    public void Looked(string path, byte[] bytes)
    {
        if (Records(path))
        {
            DateTimeOffset time = Keeping.Clock();
            Enqueue(() => RecordLook(path, bytes, time));
        }
    }

    /// <summary>Paths the folder watcher saw change, with those that <paramref name="came"/> (made, moved in): a file the
    /// history knows is read and compared with what it knew, kept under the activity over that file (<see cref="Over"/>),
    /// else the activity under way, else as an external change; one it does not know is kept only as <see cref="BulkArrivals"/>
    /// says, as made where it came (in a folder that came too), else as first seen. A folder that came is looked in for its
    /// files, one deleted takes what the history knew under it, and a file gone whose content another just made has is a move.</summary>
    public void Noticed(IReadOnlyCollection<string> paths, IReadOnlyCollection<string> came)
    {
        List<string> kept = [.. paths.Where(Records)];
        if (kept.Count == 0)
        {
            return;
        }
        DateTimeOffset time = Keeping.Clock();
        DateTime heard = DateTime.UtcNow;
        HashSet<string> come = new(came.Where(c => kept.Contains(c, PathNames.Comparer)), PathNames.Comparer);
        foreach (IGrouping<(long Set, string Name)?, string> named in kept.GroupBy(Claimed))
        {
            (long set, string name) = named.Key ?? Seen();
            List<string> these = name == ExternalChange ? InTurn(named, come) : [.. named];
            if (these.Count == 0)
            {
                continue;
            }
            if (name == ExternalChange && Ignored is { } ignored)
            {
                AskFirst(ignored, these, come, leftOut => RecordNotice(these, come, set, name, time, heard, leftOut));
            }
            else
            {
                Enqueue(() => RecordNotice(these, come, set, name, time, heard, None));
            }
        }
    }

    /// <summary>The files of a change made elsewhere to read now: each but one known (come again too, as a program saving by
    /// putting a new file in its place makes it) whose last such change was kept less than <see cref="ReadAgainAfter"/>
    /// ago, which waits for its turn and is noticed again then, as it stands.</summary>
    private List<string> InTurn(IEnumerable<string> files, IReadOnlySet<string> come)
    {
        long now = Stopwatch.GetTimestamp();
        List<string> read = [];
        TimeSpan? turn = null;
        lock (gate)
        {
            foreach (string file in files)
            {
                if ((!come.Contains(file) || known.ContainsKey(file)) && readForElsewhere.TryGetValue(file, out long last) && Stopwatch.GetElapsedTime(last, now) < ReadAgainAfter)
                {
                    waitingTurn.Add(file);
                    if (!turnComing)
                    {
                        turnComing = true;
                        turn = ReadAgainAfter - Stopwatch.GetElapsedTime(last, now);
                    }
                    continue;
                }
                read.Add(file);
            }
            if (readForElsewhere.Count > WalkLimit)
            {
                foreach (string old in readForElsewhere.Where(r => Stopwatch.GetElapsedTime(r.Value, now) >= ReadAgainAfter).Select(r => r.Key).ToList())
                {
                    readForElsewhere.Remove(old);
                }
            }
        }
        if (turn is { } wait)
        {
            // Unheld: a program that never stops writing would keep the window from ever being quiet.
            IdeErrors.Observe(Task.Delay(wait).ContinueWith(_ => TakeTurn(), TaskScheduler.Default));
        }
        return read;
    }

    /// <summary>The files waiting their turn are noticed again, as they stand now; one whose turn has yet to come waits on.</summary>
    private void TakeTurn()
    {
        List<string> turn;
        lock (gate)
        {
            turnComing = false;
            turn = [.. waitingTurn];
            waitingTurn.Clear();
        }
        Noticed(turn, []);
    }

    /// <summary>Reads what a delete is about to take, off the UI thread: the file, or every text file under the folder.</summary>
    public Task<HistoryDeletion?> CaptureAsync(string path)
    {
        if (!Records(path))
        {
            return Task.FromResult<HistoryDeletion?>(null);
        }
        return BackgroundWork.Run<HistoryDeletion?>(() =>
        {
            List<(string, byte[])> files = [];
            foreach (string file in Directory.Exists(path) ? Walk(path) : [path])
            {
                if (ReadKept(file) is { } bytes)
                {
                    files.Add((file, bytes));
                }
            }
            return new HistoryDeletion(path, files);
        });
    }

    /// <summary>Reads, off the UI thread, files another program is about to write or delete for an action of the IDE's (a
    /// Git checkout, update, stash or resolution), and knows each as it stands: what the action does to it is then kept as
    /// a change from that under the action's name, whether the history had seen the file or not. More than a few it has not
    /// seen are a bulk arrival's, none of which it reads (<see cref="BulkArrivals"/>). Whether it holds each of them that is
    /// there as it stands now: none there, or one it keeps nothing of (its size, its place, Local History off), is a no.</summary>
    public async Task<bool> LookBeforeAsync(IReadOnlyList<string> paths)
    {
        (List<(string Path, byte[] Bytes)> read, int there) = await BackgroundWork.Run(() =>
        {
            List<string> named = [.. paths.Select(PathNames.Canonical).Distinct(PathNames.Comparer)];
            List<string> kept = [.. named.Where(Records)];
            HashSet<string> unseen;
            lock (gate)
            {
                unseen = new(kept.Where(path => !known.ContainsKey(path)), PathNames.Comparer);
            }
            List<(string, byte[])> files = [];
            foreach (string path in unseen.Count > BulkArrivals.AtOnce ? kept.Where(path => !unseen.Contains(path)) : kept)
            {
                if (ReadKept(path) is { } bytes)
                {
                    files.Add((path, bytes));
                }
            }
            return (files, named.Count(Path.Exists));
        });
        DateTimeOffset time = Keeping.Clock();
        foreach ((string path, byte[] bytes) in read)
        {
            Enqueue(() => RecordLook(path, bytes, time));
        }
        return there > 0 && read.Count == there;
    }

    /// <summary>What a delete takes, with the files named read again from disk as saved since it was taken.</summary>
    public HistoryDeletion Retaken(HistoryDeletion taken, IReadOnlyCollection<string> saved) => taken with
    {
        Files = [.. taken.Files.Where(f => !saved.Contains(f.Path, PathNames.Comparer)),
            .. saved.Where(Records).Select(file => (file, ReadKept(file))).Where(f => f.Item2 is not null).Select(f => (f.file, f.Item2!))],
    };

    /// <summary>A delete made here went through: what it took is kept, deleted.</summary>
    public void Deleted(HistoryDeletion deletion)
    {
        if (!keepsNew)
        {
            return;
        }
        (long set, string? name) = Named();
        DateTimeOffset time = Keeping.Clock();
        Enqueue(() => RecordDeletion(deletion, set, name, time));
    }

    /// <summary>A file or folder moved here (a rename in the Explorer, a code fix): its history follows it.</summary>
    public void Moved(string from, string to)
    {
        if (!Records(from) && !Records(to))
        {
            return;
        }
        (long set, string? name) = Named();
        DateTimeOffset time = Keeping.Clock();
        Enqueue(() => Append([new HistoryEvent(set, time, HistoryKind.Moved, from, to, null, null, name)]));
    }

    /// <summary>Put Label: a label across the folder's history, now; a system label is the IDE's own (Tests
    /// Passed).</summary>
    public void Label(string name, bool system = false)
    {
        if (!keepsNew)
        {
            return;
        }
        long set = NewSet();
        DateTimeOffset time = Keeping.Clock();
        Enqueue(() => Append([new HistoryEvent(set, time, HistoryKind.Label, null, null, null, null, name, system)]));
    }

    /// <summary>Someone looks at the history (a window comes in front, a file's history or Recent Changes is shown, an agent
    /// reads it): the files changed elsewhere that wait for their turn (<see cref="ReadAgainAfter"/>) are read now, as they
    /// stand, and what another Passenger keeping the history in the same state (an agent's, over --mcp) has kept since the
    /// log was last read is taken in. Done once both are, on the queue.</summary>
    public Task LookAgainAsync()
    {
        List<string> turn;
        lock (gate)
        {
            turn = [.. waitingTurn];
            waitingTurn.Clear();
            foreach (string file in turn)
            {
                readForElsewhere.Remove(file);
            }
        }
        Noticed(turn, []);
        TaskCompletionSource taken = new(TaskCreationOptions.RunContinuationsAsynchronously);
        AfterAsks(() =>
        {
            try
            {
                CatchUp();
            }
            finally
            {
                taken.SetResult();
            }
        });
        return taken.Task;
    }

    /// <summary>Whether what has happened is still being recorded: an agent's look at the history waits for its own saves.</summary>
    public bool IsRecording
    {
        get
        {
            lock (gate)
            {
                return draining || jobs.Count > 0 || !asking.IsCompleted;
            }
        }
    }

    /// <summary>Whether a change waits for another Passenger on the same state to let go of the history
    /// (<see cref="HoldToChange"/>).</summary>
    public bool WaitsForAnother => heldElsewhere;

    /// <summary>Everything kept so far, oldest first, and the content each path is known to have now (null for deleted).</summary>
    public (IReadOnlyList<HistoryEvent> Events, IReadOnlyDictionary<string, string?> Known) Snapshot()
    {
        lock (gate)
        {
            return (Shown(), new Dictionary<string, string?>(known, (StringComparer)known.Comparer));
        }
    }

    /// <summary>A version's bytes, or null when they are no longer kept.</summary>
    public byte[]? Content(string hash)
    {
        try
        {
            using FileStream stream = new(BlobPath(hash), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using BrotliStream brotli = new(stream, CompressionMode.Decompress);
            using MemoryStream bytes = new();
            brotli.CopyTo(bytes);
            return bytes.ToArray();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>The version of any file whose bytes have a SHA-256, in hex; null where none is kept.</summary>
    public byte[]? ContentHashed(string sha256) => Content(sha256.ToLowerInvariant()[..HashLength]);

    /// <summary>The content hash Local History names bytes by.</summary>
    public static string Hash(ReadOnlySpan<byte> bytes) => FileNames.Hash(bytes, HashLength);

    private const int HashLength = 32;

    /// <summary>Whether the history keeps a path: a file under the folder, outside the folders every walk passes over and
    /// outside the state store, and neither what is there for a moment alone (a save's temporary file, a build's) nor the
    /// system's own.</summary>
    public bool Keeps(string path) =>
        PathNames.IsUnder(path, Folder) && !PathNames.Within(path, stateFolder) && !FolderWalk.IsMomentary(path) && !PathNames.IsSystemFile(Path.GetFileName(path.AsSpan()))
        && !IgnoredFolders.AnyIn(Folder, PathNames.Below(path, Folder));

    /// <summary>Whether text typed in a file and not saved is kept here: a file the history keeps, and a DB Deck console and a file
    /// on a share, whose saves it keeps nothing of; a share's save may never land.</summary>
    public bool KeepsUnsaved(string path) => Keeps(path) || IsConsole(path) || FoundPaths.IsRemote(path);

    /// <summary>Whether a file is a DB Deck console of the folder's (<see cref="Database.DatabaseState.IsConsole"/>).</summary>
    public bool IsConsole(string path) => Database.DatabaseState.IsConsole(path, Folder, Path.GetDirectoryName(Root)!);

    /// <summary>Whether what happens to a path is kept now: one the history keeps, while it keeps anything new.</summary>
    private bool Records(string path) => keepsNew && Keeps(path);

    /// <summary>The set and name a save is kept under: the activity under way, else a set of its own.</summary>
    private (long Set, string? Name) Named()
    {
        if (own.Value is { } mine)
        {
            return (mine.Set, mine.Name);
        }
        lock (gate)
        {
            return activity is { } named ? (named.Set, named.Name) : (NewSet(), null);
        }
    }

    /// <summary>The set and name what the folder watcher saw is kept under: the activity under way or just ended, else an
    /// external change.</summary>
    private (long Set, string Name) Seen()
    {
        lock (gate)
        {
            if (activity is { } named)
            {
                return named;
            }
            if (lingering is { } after && !after.Until.Passed)
            {
                return (after.Set, after.Name);
            }
            return (NewSet(), ExternalChange);
        }
    }

    private long NewSet() => Interlocked.Increment(ref lastSet);

    private void OnWrote(string path, byte[]? before, byte[]? after)
    {
        // A file written too large to keep is kept no more than a save of one is.
        if (after is null)
        {
            return;
        }
        try
        {
            string full = PathNames.Canonical(path);
            if (!Records(full))
            {
                return;
            }
            (long set, string? name) = Named();
            DateTimeOffset time = Keeping.Clock();
            lock (gate)
            {
                writing[full] = writing.GetValueOrDefault(full) + 1;
            }
            Enqueue(() =>
            {
                try
                {
                    RecordWrite(full, before, after, set, name, time);
                }
                finally
                {
                    lock (gate)
                    {
                        if (--writing[full] == 0)
                        {
                            writing.Remove(full);
                        }
                    }
                }
            });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            IdeErrors.Write($"Local History: a save of {path} was not kept: {error.Message}");
        }
    }

    // What follows runs on the queue, one job at a time, in the order they were asked for.

    private void Enqueue(Action job)
    {
        lock (gate)
        {
            jobs.Enqueue(job);
            if (draining)
            {
                return;
            }
            draining = true;
        }
        // Ended by the queue itself: the process waits for it with no window's loop left for the work's own task to go on in.
        TaskCompletionSource written = new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (Writing)
        {
            Writing.RemoveWhere(w => w.IsCompleted);
            Writing.Add(written.Task);
        }
        IdeErrors.Observe(BackgroundWork.Run(() =>
        {
            try
            {
                Drain();
            }
            finally
            {
                written.SetResult();
            }
        }));
    }

    private void Drain()
    {
        while (true)
        {
            Action job;
            lock (gate)
            {
                if (jobs.Count == 0)
                {
                    draining = false;
                    break;
                }
                job = jobs.Dequeue();
            }
            try
            {
                job();
                if (sincePrune > 1000 || DateOnly.FromDateTime(Keeping.Clock().LocalDateTime) != prunedOn)
                {
                    Prune();
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                IdeErrors.Write($"Local History of {Folder}: {error.Message}");
            }
            catch (Exception error)
            {
                // A fault in one job is the IDE's to report; the queue goes on, so the history never stops recording.
                IdeErrors.Report(error);
            }
        }
        bool raise;
        lock (gate)
        {
            raise = changed;
            changed = false;
        }
        if (raise)
        {
            UiThread.Post(() => Changed?.Invoke(this, EventArgs.Empty));
        }
    }

    private void Load()
    {
        try
        {
            // Its copies of the folder's files (a .env, appsettings) are the person's alone, a store an earlier Passenger made put right.
            Containers.OwnFiles.Made(Root);
            Containers.OwnFiles.Tree(Root);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Local History of {Folder} could not be made the person's alone: {error.Message}");
        }
        using (Hold())
        {
            TakeLog();
        }
        lock (gate)
        {
            foreach (HistoryEvent kept in events)
            {
                lastSet = Math.Max(lastSet, kept.Set);
            }
        }
        Prune();
        TakeBack();
    }

    /// <summary>Takes in what another Passenger on the same state has kept since the log was last read, when the log's
    /// length says it has changed since.</summary>
    private void CatchUp()
    {
        FileInfo file = new(log);
        if ((file.Exists ? file.Length : 0) != readTo)
        {
            using (Hold())
            {
                TryTakeLog();
            }
        }
    }

    /// <summary>Takes in what the log gained (<see cref="TakeLog"/>); a log the disk refuses is read at the next look, what
    /// is kept meanwhile kept all the same. Whether it was read.</summary>
    private bool TryTakeLog()
    {
        try
        {
            TakeLog();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            IdeErrors.Write($"Local History of {Folder}: {error.Message}");
            return false;
        }
    }

    /// <summary>Takes in the log's complete lines past what was read, held against other Passengers on the same state when
    /// the caller has the hold: all of them as the store opens, or when the log was written again since (pruned), passing
    /// over what is held already. A line this build does not read is passed over and said.</summary>
    private void TakeLog()
    {
        if (!File.Exists(log))
        {
            (readTo, readLine) = (0, []);
            return;
        }
        long from;
        byte[] bytes;
        using (FileStream stream = new(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            from = readTo > 0 && stream.Length >= readTo && Holds(stream, readTo - readLine.Length, readLine) ? readTo : 0;
            stream.Position = from;
            using MemoryStream rest = new();
            stream.CopyTo(rest);
            bytes = rest.ToArray();
        }
        HashSet<string>? held = null;
        HashSet<string> logged = new(StringComparer.Ordinal);
        if (from == 0 && readTo > 0)
        {
            lock (gate)
            {
                held = [.. events.Select(Key)];
            }
            unread.Clear();
        }
        int end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
        List<HistoryEvent> read = [];
        int bad = 0;
        int last = 0;
        for (int start = 0; start < end;)
        {
            int stop = Array.IndexOf(bytes, (byte)'\n', start);
            if (stop > start)
            {
                if (Parse(Encoding.UTF8.GetString(bytes, start, stop - start)) is not { } kept)
                {
                    bad++;
                }
                else
                {
                    string key = Key(kept);
                    logged.Add(key);
                    if (!unread.Remove(key) && held?.Contains(key) != true)
                    {
                        read.Add(kept);
                    }
                }
                last = start;
            }
            start = stop + 1;
        }
        if (end > 0 || from == 0)
        {
            (readTo, readLine) = (from + end, bytes[last..end]);
        }
        if (bad > 0)
        {
            IdeErrors.Write($"Local History: {Numbers.Said(bad)} lines of {log} did not read and were passed over");
        }
        lock (gate)
        {
            if (held is not null)
            {
                ForgetUnsaved(logged);
            }
            foreach (HistoryEvent kept in read)
            {
                TakeIn(kept, logged: true);
            }
        }
    }

    /// <summary>Whether a file holds bytes at a place.</summary>
    private static bool Holds(FileStream stream, long at, byte[] expected)
    {
        if (at < 0)
        {
            return false;
        }
        byte[] there = new byte[expected.Length];
        stream.Position = at;
        stream.ReadExactly(there);
        return there.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Takes an event into what is held, under the gate: false for what is no news, a first look at a file already
    /// seen or a second record of a change held (<see cref="Twice"/>), but where the change held is an external change the
    /// record of what made it takes its place. A look logged by another Passenger before a change kept since is no news.</summary>
    private bool TakeIn(HistoryEvent kept, bool logged)
    {
        switch (kept.Kind)
        {
            case HistoryKind.Unsaved or HistoryKind.Answered:
                return TakeUnsaved(kept);
            case HistoryKind.Returned:
                return TakeReturned(kept);
            case HistoryKind.Opened:
                return TakeOpened(kept);
        }
        if (kept.Kind == HistoryKind.Seen && known.TryGetValue(kept.Path!, out string? now)
            && (now == kept.After || logged && lastChange.TryGetValue(kept.Path!, out HistoryEvent? since) && since.Time >= kept.Time))
        {
            return false;
        }
        if (Twice(kept) is { } held)
        {
            if (held.Name != ExternalChange || kept.Name == ExternalChange)
            {
                return false;
            }
            // In its place: what the paths hold since is as it was.
            events[events.FindLastIndex(e => ReferenceEquals(e, held))] = kept;
            foreach (string path in new[] { held.Path, held.To }.OfType<string>())
            {
                if (lastChange.TryGetValue(path, out HistoryEvent? was) && ReferenceEquals(was, held))
                {
                    lastChange[path] = kept;
                }
            }
        }
        else
        {
            events.Add(kept);
            Know(kept);
        }
        changed = true;
        return true;
    }

    /// <summary>The change held that an event records a second time, one Passenger on the same state having heard what
    /// another made: its path's last change, made the same way; or, for one that does not follow what its path is known to
    /// hold, an external change the same way heard since a moment before it.</summary>
    private HistoryEvent? Twice(HistoryEvent kept)
    {
        if (kept.Kind is HistoryKind.Seen or HistoryKind.Label || !lastChange.TryGetValue(kept.Path!, out HistoryEvent? last))
        {
            return null;
        }
        if (Alike(last, kept))
        {
            return last;
        }
        if (kept.Kind == HistoryKind.Moved || known.TryGetValue(kept.Path!, out string? now) && now == kept.Before)
        {
            return null;
        }
        for (int i = events.Count - 1; i >= 0 && events[i].Time >= kept.Time - HeardWithin; i--)
        {
            if (events[i].Name == ExternalChange && Alike(events[i], kept))
            {
                return events[i];
            }
        }
        return null;
    }

    private static bool Alike(HistoryEvent held, HistoryEvent kept) =>
        held.Kind == kept.Kind && held.Before == kept.Before && held.After == kept.After && PathNames.Same(held.Path!, kept.Path!)
        && (held.To is null ? kept.To is null : kept.To is not null && PathNames.Same(held.To, kept.To));

    /// <summary>The log's lines as they are on disk, each with its event, or null for one this build does not read (a
    /// later build's kind, a line cut short by a crash); read sharing writes, as another Passenger may be appending.</summary>
    private List<(string Line, HistoryEvent? Event)> Logged()
    {
        List<(string Line, HistoryEvent? Event)> logged = [];
        if (!File.Exists(log))
        {
            return logged;
        }
        using FileStream stream = new(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length > 0)
            {
                logged.Add((line, Parse(line)));
            }
        }
        return logged;
    }

    /// <summary>Keeps a save: its change, after an external change where the disk held what the history did not know. A
    /// save whose bytes a notice read before this record came (the watcher's word of an earlier change or of this save
    /// itself, read as this save wrote) is held already from the same bytes to the same (as an external change whose place
    /// it takes in <see cref="TakeIn"/>, or already under the active change set), so it is kept once, with no external
    /// change back to what it wrote over.</summary>
    private void RecordWrite(string path, byte[]? before, byte[] after, long set, string? name, DateTimeOffset time)
    {
        if (!IsText(after))
        {
            return;
        }
        string afterHash = Hash(after);
        if (before is not null && !IsText(before))
        {
            Store(after);
            Append([new HistoryEvent(set, time, HistoryKind.Seen, path, null, null, afterHash, null)]);
            return;
        }
        string? beforeHash = before is null ? null : Hash(before);
        HistoryEvent? change = beforeHash == afterHash ? null
            : new HistoryEvent(set, time, before is null ? HistoryKind.Created : HistoryKind.Changed, path, null, beforeHash, afterHash, name);
        List<HistoryEvent> made = [];
        bool isKnown;
        string? was;
        bool heard;
        lock (gate)
        {
            isKnown = known.TryGetValue(path, out was);
            heard = change is not null && Twice(change) is not null;
        }
        if (isKnown && was != beforeHash && !heard)
        {
            // The disk held something else than the history knew: changed elsewhere, and not seen yet.
            if (before is not null)
            {
                Store(before);
            }
            made.Add(External(path, was, beforeHash, time));
        }
        else if (before is not null)
        {
            Store(before);
        }
        if (change is not null)
        {
            Store(after);
            made.Add(change);
        }
        Append(made);
    }

    private void RecordLook(string path, byte[] bytes, DateTimeOffset time)
    {
        if (!IsText(bytes))
        {
            return;
        }
        string hash = Hash(bytes);
        bool isKnown;
        string? was;
        lock (gate)
        {
            isKnown = known.TryGetValue(path, out was);
        }
        if (isKnown && was == hash)
        {
            return;
        }
        Store(bytes);
        Append([isKnown ? External(path, was, hash, time) : new HistoryEvent(NewSet(), time, HistoryKind.Seen, path, null, null, hash, null)]);
    }

    /// <summary>A change made elsewhere, found by comparing what the disk holds with what the history knew.</summary>
    private HistoryEvent External(string path, string? was, string? now, DateTimeOffset time) =>
        Returned(path, was, now, time) ?? new(NewSet(), time, was is null ? HistoryKind.Created : now is null ? HistoryKind.Deleted : HistoryKind.Changed, path, null, was, now, ExternalChange);

    private void RecordNotice(IReadOnlyList<string> paths, IReadOnlySet<string> came, long set, string name, DateTimeOffset time, DateTime heard, IReadOnlySet<string> leftOut)
    {
        // What another Passenger on the same state made and kept is known, not a change made elsewhere.
        CatchUp();
        DateTime? until = NamedUntil(set, name);
        // A file written after the activity that named the notice is over holds what someone else wrote since: external, now.
        long? laterSet = null;
        List<(string Path, string Hash, byte[] Bytes, bool Made)> found = [];
        List<(string Path, string Hash)> gone = [];
        List<string> later = [];
        List<(string File, bool Come)> unknown = [];
        List<string> folders = [];
        HashSet<string> looked = new(PathNames.Comparer);
        foreach (string path in paths)
        {
            lock (gate)
            {
                if (writing.Keys.Any(w => PathNames.Within(w, path)))
                {
                    // A save here is queued behind this, and the disk may hold what it wrote: looked at once it is kept.
                    later.Add(path);
                    continue;
                }
            }
            if (Directory.Exists(path))
            {
                // A folder whose files it knows has their changes; a link, or one Windows names as a file in it is first read, nothing new.
                bool knownUnder;
                lock (gate)
                {
                    knownUnder = known.Keys.Any(k => PathNames.IsUnder(k, path));
                }
                if (!knownUnder && came.Contains(path) && new DirectoryInfo(path).LinkTarget is null)
                {
                    folders.Add(path);
                }
            }
            else if (File.Exists(path))
            {
                Sort(path, came.Contains(path));
            }
            else
            {
                lock (gate)
                {
                    gone.AddRange(known.Where(k => k.Value is not null && PathNames.Within(k.Key, path) && !leftOut.Contains(k.Key) && !File.Exists(k.Key)).Select(k => (k.Key, k.Value!)));
                }
            }
        }
        // A file of a bulk arrival named as one gone is read all the same: it may be that file moved.
        HashSet<string> goneNames = new(gone.Select(g => Path.GetFileName(g.Path)), PathNames.Comparer);
        int room = arrivals.Room(heard);
        foreach (string file in Full() ? [] : folders.SelectMany(Walk))
        {
            // Come with its folder.
            Sort(file, come: true);
            if (Full())
            {
                break;
            }
        }
        bool bulk = arrivals.Came(unknown.Count, heard);
        foreach ((string file, bool come) in bulk ? unknown.Where(f => goneNames.Contains(Path.GetFileName(f.File))) : unknown)
        {
            // A bulk arrival's file read is first seen, never made, so reverting a later change never deletes it.
            Look(file, isNew: come && !bulk);
        }
        List<HistoryEvent> made = [];
        HashSet<string> paired = new(PathNames.Comparer);
        foreach ((string path, string hash, byte[] bytes, bool isNew) in found)
        {
            string? was;
            bool isKnown;
            lock (gate)
            {
                isKnown = known.TryGetValue(path, out was);
            }
            // A file gone whose content one made just now has is the same file moved.
            if (!isKnown && gone.FirstOrDefault(g => g.Hash == hash && !paired.Contains(g.Path)) is { Path: not null } from)
            {
                paired.Add(from.Path);
                made.Add(new HistoryEvent(set, time, HistoryKind.Moved, from.Path, path, null, null, name));
                continue;
            }
            Store(bytes);
            bool late = until is { } limit && FileStamp.WrittenAt(path) > limit;
            (long Set, DateTimeOffset Time, string Name) named = late ? (laterSet ??= NewSet(), Keeping.Clock(), ExternalChange) : (set, time, name);
            // A file first seen tells only what it holds: its first change is read as it comes.
            if (named.Name == ExternalChange && (isKnown || isNew))
            {
                lock (gate)
                {
                    readForElsewhere[path] = Stopwatch.GetTimestamp();
                }
            }
            if (named.Name == ExternalChange && isKnown && Returned(path, was, hash, named.Time) is { } back)
            {
                made.Add(back);
                continue;
            }
            made.Add(!isKnown
                ? new HistoryEvent(isNew ? named.Set : NewSet(), named.Time, isNew ? HistoryKind.Created : HistoryKind.Seen, path, null, null, hash, isNew ? named.Name : null)
                : new HistoryEvent(named.Set, named.Time, was is null ? HistoryKind.Created : HistoryKind.Changed, path, null, was, hash, named.Name));
        }
        foreach ((string path, string hash) in gone.Where(g => !paired.Contains(g.Path)))
        {
            made.Add(new HistoryEvent(set, time, HistoryKind.Deleted, path, null, hash, null, name));
        }
        Append(made);
        if (later.Count > 0)
        {
            Enqueue(() => RecordNotice(later, came, set, name, time, heard, leftOut));
        }

        // Whether the files it does not know are already a bulk arrival's, so the folders come need no more looking in.
        bool Full() => unknown.Count > room && goneNames.Count == 0;

        // A file it knows is read at once; one it does not, once the notice is known to be no bulk arrival.
        void Sort(string file, bool come)
        {
            if (!Keeps(file) || leftOut.Contains(file) || !looked.Add(file))
            {
                return;
            }
            bool isKnown;
            lock (gate)
            {
                isKnown = known.ContainsKey(file);
            }
            if (isKnown)
            {
                Look(file, isNew: false);
            }
            else
            {
                unknown.Add((file, come));
            }
        }

        void Look(string file, bool isNew)
        {
            Reading?.Invoke(file);
            if (ReadKept(file) is not { } bytes)
            {
                return;
            }
            string hash = Hash(bytes);
            lock (gate)
            {
                if (known.TryGetValue(file, out string? was) && was == hash)
                {
                    return;
                }
            }
            found.Add((file, hash, bytes, isNew));
        }
    }

    /// <summary>Until when a notice's set names what it reads: an activity's while it is under way (no end), one ended until
    /// its moment did; null for an external change's, which names whatever it reads.</summary>
    private DateTime? NamedUntil(long set, string name)
    {
        lock (gate)
        {
            return name == ExternalChange ? null
                : activity?.Set == set || claims.Any(c => c.Named.Set == set && c.Until == DateTime.MaxValue) ? DateTime.MaxValue
                : endedAt.TryGetValue(set, out DateTime until) ? until : null;
        }
    }

    private void RecordDeletion(HistoryDeletion deletion, long set, string? name, DateTimeOffset time)
    {
        List<HistoryEvent> made = [];
        HashSet<string> taken = new(PathNames.Comparer);
        foreach ((string path, byte[] bytes) in deletion.Files)
        {
            if (!IsText(bytes))
            {
                continue;
            }
            taken.Add(path);
            made.Add(new HistoryEvent(set, time, HistoryKind.Deleted, path, null, Store(bytes), null, name));
        }
        lock (gate)
        {
            made.AddRange(known.Where(k => k.Value is not null && PathNames.Within(k.Key, deletion.Path) && !taken.Contains(k.Key))
                .Select(k => new HistoryEvent(set, time, HistoryKind.Deleted, k.Key, null, k.Value, null, name)));
        }
        Append(made);
    }

    /// <summary>Keeps events: in memory, in what each path is known to hold, and as lines of the log, after what another
    /// Passenger on the same state kept meanwhile, so a change it kept already is not kept again (<see cref="TakeIn"/>).</summary>
    private void Append(IReadOnlyList<HistoryEvent> made)
    {
        if (made.Count == 0)
        {
            return;
        }
        Containers.OwnFiles.Made(Root);
        using FileStream holding = HoldToChange();
        bool caughtUp = TryTakeLog();
        List<HistoryEvent> taken = [];
        lock (gate)
        {
            foreach (HistoryEvent kept in made)
            {
                if (TakeIn(kept, logged: false))
                {
                    taken.Add(kept);
                }
            }
        }
        if (taken.Count == 0)
        {
            return;
        }
        StringBuilder lines = new();
        foreach (HistoryEvent kept in taken)
        {
            lines.Append(Line(kept)).Append('\n');
        }
        using (FileStream appending = Containers.OwnFiles.Append(log, FileShare.Read))
        {
            appending.Write(Encoding.UTF8.GetBytes(lines.ToString()));
            if (caughtUp)
            {
                // Nothing else was appended since the log was read, held all along: these lines are read.
                (readTo, readLine) = (appending.Position, Encoding.UTF8.GetBytes(Line(taken[^1]) + "\n"));
            }
            else
            {
                unread.UnionWith(taken.Select(Key));
            }
            if (taken.Any(kept => kept.Kind == HistoryKind.Unsaved))
            {
                // Nothing else has this text: on the disk itself, a power cut a moment later loses none of it.
                appending.Flush(flushToDisk: true);
            }
        }
        if (outdated.Count > 0)
        {
            LetGoOfOutdated();
        }
        sincePrune += taken.Count;
    }

    /// <summary>What a path holds after an event, and the last change of the paths it changed, held under the gate.</summary>
    private void Know(HistoryEvent kept)
    {
        if (IsChangedHere(kept))
        {
            edited.Add(kept.Path!);
        }
        switch (kept.Kind)
        {
            case HistoryKind.Seen:
                known[kept.Path!] = kept.After;
                break;
            case HistoryKind.Changed or HistoryKind.Created:
                known[kept.Path!] = kept.After;
                lastChange[kept.Path!] = kept;
                break;
            case HistoryKind.Deleted:
                known[kept.Path!] = null;
                lastChange[kept.Path!] = kept;
                break;
            case HistoryKind.Moved:
                PathNames.MoveKeys(known, kept.Path!, kept.To!);
                MoveUnsaved(kept.Path!, kept.To!);
                MoveOwn(kept.Path!, kept.To!);
                lastChange[kept.Path!] = kept;
                lastChange[kept.To!] = kept;
                break;
        }
    }

    /// <summary>The purge, as the store opens and once a day: the change sets older than <see cref="HistoryKeeping.Days"/>
    /// of activity go, counting back from the newest, a pause of 12 hours or more counted as nothing, then the oldest until the
    /// rest needs no more content than <see cref="HistoryKeeping.Bytes"/>; the log is written again without them and content
    /// nothing names is deleted. It weighs the log on disk, which another Passenger on the same state (an agent's, over --mcp)
    /// appends to too, held against that one's appends from its read to its last delete (<see cref="Hold"/>).</summary>
    private void Prune()
    {
        DateTimeOffset now = Keeping.Clock();
        prunedOn = DateOnly.FromDateTime(now.LocalDateTime);
        sincePrune = 0;
        using FileStream? holding = Hold();
        if (holding is null)
        {
            // Held past the wait: the next day's prune, or the next thousand changes', tries again.
            return;
        }
        TakeLog();
        List<(string Line, HistoryEvent? Event)> logged = Logged();
        List<HistoryEvent> all = [.. logged.Select(l => l.Event).OfType<HistoryEvent>()];
        HashSet<string> onDisk = new(all.Select(Key), PathNames.Comparer);
        List<HistoryEvent> unlogged;
        HashSet<string> outlived;
        lock (gate)
        {
            // What this store recorded that the log lacks (an append the disk refused) is weighed and written too.
            unlogged = [.. events.Where(e => !onDisk.Contains(Key(e)))];
            // An unsaved text a later one or a save took the place of is no activity, nor is a deletion its file came back from as it was.
            HashSet<string> standing = new(events.Where(MayBeOutlived).Select(Key), StringComparer.Ordinal);
            outlived = new(all.Where(e => MayBeOutlived(e) && !standing.Contains(Key(e))).Select(Key), StringComparer.Ordinal);
        }
        all.RemoveAll(e => outlived.Contains(Key(e)));
        all.AddRange(unlogged);
        List<(long Set, DateTimeOffset Time, bool Active)> sets = [.. all.GroupBy(e => e.Set)
            .Select(g => (g.Key, g.Min(e => e.Time), g.Any(e => e.Kind is not (HistoryKind.Seen or HistoryKind.Opened)))).OrderByDescending(s => s.Item2)];
        // Only changes are activity: a file opened is not, though what was seen of it goes with the changes around it.
        DateTimeOffset? cutoff = null;
        TimeSpan period = TimeSpan.FromDays(Keeping.Days);
        TimeSpan active = TimeSpan.Zero;
        DateTimeOffset? newer = null;
        foreach ((_, DateTimeOffset time, _) in sets.Where(s => s.Active))
        {
            if (newer is { } after)
            {
                TimeSpan delta = after - time;
                active += delta < Pause ? delta : TimeSpan.FromMilliseconds(1);
            }
            newer = time;
            if (active >= period)
            {
                cutoff = time;
                break;
            }
        }
        HashSet<long> dropped = cutoff is { } last ? [.. sets.Where(s => s.Time <= last).Select(s => s.Set)] : [];
        Dictionary<string, long> sizes = BlobSizes();
        Dictionary<string, int> references = [];
        foreach (HistoryEvent kept in all.Where(e => !dropped.Contains(e.Set)))
        {
            Refer(references, kept, 1);
        }
        long total = references.Keys.Sum(h => sizes.GetValueOrDefault(h));
        // The newest set always stays, whatever its size.
        foreach ((long set, _, _) in Enumerable.Reverse(sets).Where(s => !dropped.Contains(s.Set)).SkipLast(1))
        {
            if (total <= Keeping.Bytes)
            {
                break;
            }
            dropped.Add(set);
            foreach (HistoryEvent kept in all.Where(e => e.Set == set))
            {
                foreach (string gone in Refer(references, kept, -1))
                {
                    total -= sizes.GetValueOrDefault(gone);
                }
            }
        }
        if (dropped.Count > 0 || outlived.Count > 0)
        {
            // Each line kept as it was read, one this build does not read too (a later build's).
            IEnumerable<string> left = logged.Where(l => l.Event is not { } read || !dropped.Contains(read.Set) && !outlived.Contains(Key(read))).Select(l => l.Line)
                .Concat(unlogged.Where(e => !dropped.Contains(e.Set)).Select(Line));
            lock (gate)
            {
                events.RemoveAll(e => dropped.Contains(e.Set));
                unsaved.RemoveAll(u => dropped.Contains(u.Kept.Set));
                ForgetOwn();
                foreach (string path in lastChange.Where(l => dropped.Contains(l.Value.Set)).Select(l => l.Key).ToList())
                {
                    lastChange.Remove(path);
                }
                changed = true;
            }
            List<string> lines = [.. left];
            Containers.OwnFiles.Write(log, Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => line + "\n"))));
            readTo = lines.Count == 0 ? 0 : new FileInfo(log).Length;
            readLine = lines.Count == 0 ? [] : Encoding.UTF8.GetBytes(lines[^1] + "\n");
            unread.Clear();
        }
        DateTime old = DateTime.UtcNow - Orphaned;
        foreach (string hash in sizes.Keys.Where(h => !references.ContainsKey(h)))
        {
            string file = BlobPath(hash);
            if (File.GetLastWriteTimeUtc(file) < old)
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>An event as it is told apart from the others whether read from the log or held since it was recorded,
    /// whose times differ in their precision.</summary>
    private static string Key(HistoryEvent kept) => string.Create(CultureInfo.InvariantCulture, $"{kept.Set}|{kept.Kind}|{kept.Before}|{kept.After}|{kept.Path}|{kept.To}");

    /// <summary>Counts an event's content in or out; the hashes no longer named by any.</summary>
    private static List<string> Refer(Dictionary<string, int> references, HistoryEvent kept, int step)
    {
        List<string> unnamed = [];
        foreach (string? hash in new[] { kept.Before, kept.After })
        {
            if (hash is null)
            {
                continue;
            }
            int count = references.GetValueOrDefault(hash) + step;
            if (count <= 0)
            {
                references.Remove(hash);
                unnamed.Add(hash);
            }
            else
            {
                references[hash] = count;
            }
        }
        return unnamed;
    }

    private Dictionary<string, long> BlobSizes()
    {
        Dictionary<string, long> sizes = new(StringComparer.Ordinal);
        if (!Directory.Exists(blobs))
        {
            return sizes;
        }
        foreach (FileInfo blob in new DirectoryInfo(blobs).EnumerateFiles("*", SearchOption.AllDirectories))
        {
            if (blob.Directory is { } shard && blob.Name.Length == 30 && shard.Name.Length == 2)
            {
                sizes[shard.Name + blob.Name] = blob.Length;
            }
        }
        return sizes;
    }

    /// <summary>Keeps bytes once, compressed, by their hash, written whole so a reader never finds half of them; their
    /// hash.</summary>
    private string Store(byte[] bytes)
    {
        string hash = Hash(bytes);
        string file = BlobPath(hash);
        if (File.Exists(file))
        {
            using (HoldToChange())
            {
                try
                {
                    // Named again: its time says so, so no prune, here or in another Passenger, deletes it as long unnamed.
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
                    return hash;
                }
                catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
                {
                    // Pruned as unnamed a moment ago: written again.
                }
            }
        }
        Containers.OwnFiles.Made(Path.GetDirectoryName(file)!);
        using MemoryStream compressed = new();
        using (BrotliStream brotli = new(compressed, CompressionLevel.Fastest, leaveOpen: true))
        {
            brotli.Write(bytes);
        }
        Containers.OwnFiles.Write(file, compressed.GetBuffer().AsSpan(0, (int)compressed.Length));
        return hash;
    }

    private string BlobPath(string hash) => Path.Combine(blobs, hash[..2], hash[2..]);

    /// <summary>The history held against every other Passenger keeping it in the same state (an agent's, over --mcp) while
    /// this one reads its log or writes it again: its lock file (<see cref="State.StateFile.Hold"/>), waited for on the queue
    /// (never the UI thread) up to <see cref="HeldFor"/>; null when not had, a read then going on without it and a prune
    /// waiting for its next turn. A change waits for it however long it is held (<see cref="HoldToChange"/>).</summary>
    private FileStream? Hold()
    {
        try
        {
            return State.StateFile.Hold(held, HeldFor);
        }
        catch (IOException refused)
        {
            IdeErrors.Write($"Local History of {Folder}: another Passenger on the same state held {held}.lock past {Durations.Said(HeldFor)}: {refused.Message}");
            return null;
        }
    }

    /// <summary>The history held for a change to it, a line appended or content named again, however long another Passenger
    /// on the same state holds it (said each <see cref="HeldFor"/>): a line written beside that one's rewrite of the log (its
    /// prune) goes with the log it replaces, and content named beside its clearing of old content may be deleted. On the queue.</summary>
    private FileStream HoldToChange()
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        while (true)
        {
            try
            {
                FileStream holding = State.StateFile.Hold(held, HeldFor);
                heldElsewhere = false;
                return holding;
            }
            catch (IOException refused) when (State.StateFile.HeldElsewhere(refused))
            {
                heldElsewhere = true;
                IdeErrors.Write($"Local History of {Folder}: another Passenger on the same state has held {held}.lock for {Durations.Said(System.Diagnostics.Stopwatch.GetElapsedTime(began))}, and what this one keeps waits for it");
            }
        }
    }

    /// <summary>A file's bytes when the history keeps its content: text, and not too large; else null. A binary file is
    /// read only as far as it takes to tell (<see cref="FileText.BinaryProbe"/>); a FIFO, a device or a socket, whose read may
    /// never end, never (<see cref="FileKinds"/>).</summary>
    private static byte[]? ReadKept(string file)
    {
        try
        {
            if (FileKinds.Of(file) is not (null or FileKind.File) || new FileInfo(file).Length > FileText.KeptLimit)
            {
                return null;
            }
            using Stream stream = FileText.OpenRead(file);
            Span<byte> start = stackalloc byte[FileText.BinaryProbe];
            int probed = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
            if (FileText.LooksBinary(start[..probed]))
            {
                return null;
            }
            byte[] bytes = FileText.ReadRest(stream, start[..probed]);
            return bytes.Length <= FileText.KeptLimit ? bytes : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Text as the editor takes it (<see cref="FileText.LooksBinary"/>), and not too large to keep.</summary>
    private static bool IsText(byte[] bytes) => bytes.Length <= FileText.KeptLimit && !FileText.LooksBinary(bytes);

    /// <summary>The files under a folder the history keeps, as many as it reads at once, found as every walk of the open
    /// folder finds them (<see cref="FolderWalk"/>).</summary>
    private IEnumerable<string> Walk(string top) => FolderWalk.Files(top).Where(Keeps).Take(WalkLimit);

    private string Line(HistoryEvent kept)
    {
        JsonObject line = new()
        {
            ["s"] = kept.Set,
            ["t"] = kept.Time.ToUnixTimeMilliseconds(),
            ["k"] = kept.Kind.ToString().ToLowerInvariant(),
        };
        if (kept.Path is { } path)
        {
            line["p"] = Relative(path);
        }
        if (kept.To is { } to)
        {
            line["o"] = Relative(to);
        }
        if (kept.Before is { } before)
        {
            line["b"] = before;
        }
        if (kept.After is { } after)
        {
            line["a"] = after;
        }
        if (kept.Name is { } name)
        {
            line["n"] = name;
        }
        if (kept.System)
        {
            line["y"] = true;
        }
        if (kept.By is { } by)
        {
            line["w"] = by;
        }
        return line.ToJsonString(Compact);
    }

    /// <summary>A line of the log, or null when it does not read (a later build's kind, a line cut short by a crash).</summary>
    private HistoryEvent? Parse(string text)
    {
        try
        {
            if (JsonNode.Parse(text) is not JsonObject line || line["s"] is not JsonValue set || line["t"] is not JsonValue time
                || !Enum.TryParse(line["k"]?.GetValue<string>(), ignoreCase: true, out HistoryKind kind))
            {
                return null;
            }
            string? path = line["p"]?.GetValue<string>() is { } relative ? Full(relative) : null;
            if (path is null && kind != HistoryKind.Label || kind == HistoryKind.Moved && line["o"] is null)
            {
                return null;
            }
            return new HistoryEvent(set.GetValue<long>(), DateTimeOffset.FromUnixTimeMilliseconds(time.GetValue<long>()).ToLocalTime(), kind, path,
                line["o"]?.GetValue<string>() is { } to ? Full(to) : null, line["b"]?.GetValue<string>(), line["a"]?.GetValue<string>(),
                line["n"]?.GetValue<string>(), line["y"]?.GetValue<bool>() == true)
            {
                By = line["w"]?.GetValue<string>(),
            };
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException or ArgumentException)
        {
            return null;
        }
    }

    private string Relative(string path) => PathNames.Relative(path, Folder) ?? path;

    private string Full(string relative) => Path.Combine(Folder, relative.Replace('/', Path.DirectorySeparatorChar));
}
