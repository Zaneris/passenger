using System.Diagnostics;
using System.IO.Enumeration;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>A folder, and the kept folders under it, watched for what other programs change in them: changes are gathered
/// for a moment and handed over together, as background work, a folder come or gone with each file in it. A burst of
/// changes may lose some unsaid (macOS's watcher drops the word that it did), so what is in each kept folder is recorded
/// as it was handed over, and after a burst the folders it touched or whose entries changed are listed again against the
/// record; changes lost past finding have the folder walked again, and what the record held that the walk no longer finds
/// is handed over as gone. A file macOS's watcher says made again as it is written soon after it was made is handed over
/// as written. Which folders are kept, which of their entries recorded, what a change is taken for and where a batch goes
/// are the watcher's own.</summary>
public abstract class WatchedTree : IDisposable
{
    private static readonly TimeSpan Gather = TimeSpan.FromMilliseconds(150);

    /// <summary>How many changes heard within <see cref="Burst"/> put them at risk of others lost unsaid: FSEvents drops
    /// what passes its queue of a few hundred, and .NET's watcher passes over its word that it did.</summary>
    private const int AtRisk = 256;

    private static readonly TimeSpan Burst = TimeSpan.FromSeconds(1);

    /// <summary>How long before a burst at risk a file written may have had its change lost, the system's queue having
    /// waited that long for the watcher; a file's change heard since its last write is never handed over again.</summary>
    private static readonly TimeSpan Lag = TimeSpan.FromSeconds(2);

    /// <summary>The most entries the record keeps, and a burst's listing reads; past it, changes at risk are taken for lost.</summary>
    private const int RecordLimit = 200_000;

    /// <summary>How long after a file was handed over as come macOS's watcher may still say each change of it made: until
    /// fseventsd next flushes its history, tens of seconds apart, later while the watcher is behind (<see cref="WatchLag"/>).</summary>
    private static readonly TimeSpan MadeFlagKept = TimeSpan.FromMinutes(2);

    private readonly FolderWatching watching;

    /// <summary>Whether each kept folder is watched on its own rather than the whole tree through one watcher.</summary>
    private readonly bool eachFolder;
    private readonly object gate = new();
    private readonly Dictionary<string, Watch> watches = new(StringComparer.Ordinal);

    /// <summary>The system's watches of the folders above the top (<see cref="HearsAbove"/>), under <see cref="gate"/>.</summary>
    private readonly List<Watch> above = [];

    /// <summary>How many holds on the watcher's hearing nothing are let go of not yet (<see cref="Deaf"/>).</summary>
    private int deaf;

    /// <summary>When each kept path was last heard of, and each kept folder had one of its paths heard, for the last moments
    /// (each path for as long as the system's watcher is behind).</summary>
    private readonly Dictionary<string, DateTime> heardAt = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTime> touched = new(StringComparer.Ordinal);

    /// <summary><see cref="touched"/> by a folder's path as a span of a change's: a folder heard before costs no string.</summary>
    private readonly Dictionary<string, DateTime>.AlternateLookup<ReadOnlySpan<char>> touchedAt;

    /// <summary>The paths come or gone in the batch gathering, which the record follows once it is handed over.</summary>
    private readonly HashSet<string> cameOrWent = new(StringComparer.Ordinal);

    /// <summary>On macOS, each of <see cref="cameOrWent"/> the watcher takes in: what it was taken as, and whether the system
    /// said it made and nothing else of it (<see cref="WrittenThoughMade"/>).</summary>
    private readonly Dictionary<string, (Notice Notice, bool MadeAlone)> coming = new(StringComparer.Ordinal);

    /// <summary>On macOS, the files handed over as come in the last <see cref="MadeFlagKept"/>, each by when, a timestamp of
    /// <see cref="Stopwatch.GetTimestamp"/>'s: read and changed only by the work that keeps the record.</summary>
    private readonly Dictionary<string, long> handedCome = new(StringComparer.Ordinal);

    /// <summary>When the watcher began, on the wall clock, as a file's making is set against it: the system's word that a file
    /// made before then was made is one it kept from before.</summary>
    private DateTime began;

    /// <summary>The paths found changed by listing a folder again in the last moments, each with its last write then (none
    /// for one gone), so its own change heard late is not handed over twice.</summary>
    private readonly Dictionary<string, (DateTime Written, DateTime At)> handed = new(StringComparer.Ordinal);

    /// <summary>The changes heard in each batch handed over in the last <see cref="Burst"/>, and in the one gathering, each by
    /// when it was handed over, a timestamp of <see cref="Stopwatch.GetTimestamp"/>'s.</summary>
    private readonly Queue<(long At, int Heard)> batches = new();
    private int heardInBatch;

    /// <summary>When the last change was heard, which measures the quiet, and the first after a quiet <see cref="Burst"/>
    /// before it, which is set against when the record was made: timestamps of <see cref="Stopwatch.GetTimestamp"/>'s.</summary>
    private long lastHeard;
    private long burstBegan;

    /// <summary>The record, by kept folder: its entries' names and its stamp as last listed. Read and changed only by
    /// the work <see cref="Follow"/> runs in turn.</summary>
    private readonly Dictionary<string, Listed> record = new(StringComparer.Ordinal);
    private int recorded;

    /// <summary>When the record of the whole folder was done, a timestamp of <see cref="Stopwatch.GetTimestamp"/>'s, or null
    /// while it is made or once it passed its limit; and when the walk that made it began, on the wall clock, as files'
    /// writes are set against it, written there by the work that keeps the record.</summary>
    private long? recordedAt;
    private long recordBeganTicks;

    /// <summary>Whether changes were taken for lost since a walk last began, so the next walk to make the record anew reads
    /// what the burst they came in had done by then (<see cref="Record"/>); under <see cref="gate"/>.</summary>
    private bool losing;

    /// <summary>The changes to which folders are watched, made one at a time in the order they were seen.</summary>
    private Task following = Task.CompletedTask;

    /// <summary>How many walks apart (<see cref="WalksApart"/>) are queued or under way: work queued behind one is held as
    /// background work only once it runs.</summary>
    private int walksApart;
    private bool rewalking;

    /// <summary>The look (<see cref="LookAgainAsync"/>) asked for and not yet begun, done once it has run.</summary>
    private TaskCompletionSource? looking;
    private bool lost;
    private bool overflowed;

    /// <summary>Whether the top's own watch ended as the folder went, under <see cref="gate"/>.</summary>
    private bool topWent;

    /// <summary>Whether the system said it overflowed since a batch was last looked at for what a burst lost: one said as a
    /// batch is handed over, after its look, is looked for by a batch of its own.</summary>
    private bool unlooked;

    /// <summary>What the next hand-over runs as it looks at the disk, for a test (<see cref="WhileNextHandOver"/>).</summary>
    private Action? meanwhile;

    /// <summary>A burst at risk is looked at once more when it has been quiet a moment, for what it lost after its last
    /// look: whether that look is due, and asked for now, when the burst was last at risk and when it began (timestamps of
    /// <see cref="Stopwatch.GetTimestamp"/>'s).</summary>
    private bool recheckDue;
    private bool recheck;
    private long lastRisk;
    private long riskBegan;
    private bool pending;
    private bool disposed;

    /// <summary>Whether a look for what the system's watcher, behind, has not handed over is asked for and not yet begun, and
    /// when the last such look began on the wall clock (<see cref="OnBehind"/>).</summary>
    private bool lookingBehind;
    private DateTime? lookedBehind;

    /// <summary>How often a look while the system's watcher is behind lists every recorded folder, for a file written in
    /// place, which moves no folder's stamp; the looks between list only those whose stamp moved. When the last such
    /// listing began, a timestamp of <see cref="Stopwatch.GetTimestamp"/>'s, or 0, and on the wall clock, from which the next
    /// takes in what was written.</summary>
    private static readonly TimeSpan SweepEvery = TimeSpan.FromSeconds(10);
    private long swept;
    private DateTime? sweptAt;

    /// <summary>The tree under <paramref name="folder"/> (canonical), watched the system's way, or each kept folder on its own
    /// (<paramref name="eachFolder"/>); nothing is watched until <see cref="Begin"/>.</summary>
    protected WatchedTree(string folder, FolderWatching watching, bool eachFolder)
    {
        Top = folder;
        this.watching = watching;
        this.eachFolder = eachFolder;
        touchedAt = touched.GetAlternateLookup<ReadOnlySpan<char>>();
        volume = RemoteVolume.Of(folder);
        volume?.Back += OnBack;
    }

    /// <summary>The volume of another machine's the tree lies on, null for this machine's own: while its host is away nothing
    /// is looked at nor handed over, as every file and folder is said gone then, and back, all is read again.</summary>
    private readonly RemoteVolume? volume;

    /// <summary>Whether something heard or found was held back as the volume was away, under <see cref="gate"/>.</summary>
    private bool withheld;

    /// <summary>Whether what the disk has just said of the tree says anything: the volume it lies on has answered after it.
    /// Where it has not, what was found is held back until it does.</summary>
    private bool Answered()
    {
        if (volume is null || volume.Answers())
        {
            return true;
        }
        Withhold();
        return false;
    }

    /// <summary>Whether the volume is known to be away, and what is asked for held back with no question of the disk.</summary>
    private bool IsAway()
    {
        if (volume?.IsAway != true)
        {
            return false;
        }
        Withhold();
        return true;
    }

    private void Withhold()
    {
        bool first;
        lock (gate)
        {
            first = !withheld;
            withheld = true;
        }
        if (first)
        {
            IdeErrors.Write($"{Shown} holds back what it hears: {volume!.Name} isn't answering");
        }
    }

    /// <summary>The volume is back: its watches may have gone unsaid with it, so all in it is read again.</summary>
    private void OnBack()
    {
        lock (gate)
        {
            if (disposed)
            {
                return;
            }
            // The word that the top went was the volume's going.
            withheld = topWent = false;
        }
        IdeErrors.Write($"{Shown} reads everything again: {volume!.Name} is back");
        Returned();
    }

    /// <summary>The folder watched.</summary>
    public string Top { get; }

    /// <summary>How many folders and entries the record holds: as they are in the work that keeps the record (<see
    /// cref="Begin"/>'s walk's), a moment old elsewhere.</summary>
    public (int Folders, int Entries) RecordSize => (record.Count, Volatile.Read(ref recorded));

    /// <summary>The names the record keeps of each folder, for a test to measure what they hold: as they are in the work
    /// that keeps the record, a moment old elsewhere.</summary>
    public IReadOnlyList<IReadOnlyList<string>> RecordedNames => [.. record.Values.Select(listed => listed.Names)];

    /// <summary>Whether the watcher handed over, from its first walk, whatever was written since before it watched, so a burst
    /// begun before its record was made, or made again, is listed against the record rather than taken for lost.</summary>
    protected virtual bool FoundFromStart => false;

    /// <summary>Whether the walks that make the record hold no background work, nor what waits behind them until it runs: a
    /// folder nothing the window shows waits on, whose walk on a cold disk can go on for minutes.</summary>
    protected virtual bool WalksApart => false;

    /// <summary>Whether the top is told gone as a folder above it moves, taking it along: where each folder is watched on its own
    /// the top's watch follows it unsaid (Linux), so those above are watched too; elsewhere the system says so.</summary>
    protected virtual bool HearsAbove => false;

    /// <summary>The watcher as the IDE's log names it.</summary>
    protected virtual string Shown => $"The watcher of {Top}";

    /// <summary>What the watcher's own state is held by, with what it gathers here.</summary>
    protected object Gate => gate;

    /// <summary>Done once the first walk has watched and recorded every kept folder.</summary>
    public Task Ready { get; private set; } = Task.CompletedTask;

    /// <summary>Whether the watcher was disposed, so it watches and hands over nothing more.</summary>
    protected bool IsDisposed
    {
        get
        {
            lock (gate)
            {
                return disposed;
            }
        }
    }

    /// <summary>The folders the system watches: the whole tree's top, or each kept folder.</summary>
    public IReadOnlyCollection<string> Watched
    {
        get
        {
            lock (gate)
            {
                return [.. watches.Keys];
            }
        }
    }

    /// <summary>Has the watcher pass over all the system says (its changes and its watches' failures) until let go of, as
    /// changes the system dropped without a word: for a test of what finds them otherwise.</summary>
    public IDisposable Deaf()
    {
        Interlocked.Increment(ref deaf);
        return new Hearing(this);
    }

    /// <summary>A hold on the watcher's hearing nothing, let go of once.</summary>
    private sealed class Hearing(WatchedTree tree) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                Interlocked.Decrement(ref tree.deaf);
            }
        }
    }

    private bool IsDeaf => Volatile.Read(ref deaf) > 0;

    /// <summary>What the system said while its word is held back (<see cref="HoldBack"/>), in its order, under
    /// <see cref="gate"/>; null while it is not.</summary>
    private List<(Action<WatchedTree, string, bool> Heard, string Path, bool Made)>? heldBack;

    /// <summary>Has all the system says of changes kept back until let go of, and heard then in its order, as a busy machine
    /// tells of them seconds late: for a test of what Passenger knows without it. One at a time.</summary>
    public IDisposable HoldBack()
    {
        lock (gate)
        {
            heldBack ??= [];
        }
        return new WordHeld(this);
    }

    /// <summary>How much of the system's word is held back now, for a test that waits for some.</summary>
    public int HeldBack
    {
        get
        {
            lock (gate)
            {
                return heldBack?.Count ?? 0;
            }
        }
    }

    /// <summary>A hold on the system's word, let go of once, all it said then heard.</summary>
    private sealed class WordHeld(WatchedTree tree) : IDisposable
    {
        public void Dispose()
        {
            List<(Action<WatchedTree, string, bool> Heard, string Path, bool Made)>? said;
            lock (tree.gate)
            {
                (said, tree.heldBack) = (tree.heldBack, null);
            }
            said?.ForEach(each => each.Heard(tree, each.Path, each.Made));
        }
    }

    /// <summary>Whether the system's word of a path is held back, <paramref name="heard"/> then as it is let go of; nothing is
    /// made for it otherwise, as a build's writes come by the thousand.</summary>
    private bool Holds(string path, bool made, Action<WatchedTree, string, bool> heard)
    {
        if (Volatile.Read(ref heldBack) is null)
        {
            return false;
        }
        lock (gate)
        {
            heldBack?.Add((heard, path, made));
            return heldBack is not null;
        }
    }

    /// <summary>The system's watch of <paramref name="at"/> failing with <paramref name="error"/>, as the system fails it
    /// (its watches used up, too many changes at once, its folder gone), heard however deaf: for a test.</summary>
    [VerbatimWords("a call made wrongly, which only a bug reaches and a bug report reads")]
    public void Fail(string at, Exception error)
    {
        Watch? failed;
        lock (gate)
        {
            failed = watches.GetValueOrDefault(at);
        }
        OnError(failed ?? throw new InvalidOperationException($"{at} is not watched"), error);
    }

    /// <summary>Holds the reading of each of macOS's streams of the tree until let go of, as a reader held up by a loaded
    /// system is: what comes meanwhile waits in the system's queue, which may drop it and say so. For a test.</summary>
    public IDisposable HoldReading()
    {
        List<IDisposable> held;
        lock (gate)
        {
            held = [.. watches.Values.Select(w => w.Shared?.HoldReading()).OfType<IDisposable>()];
        }
        return new Held(held);
    }

    /// <summary>Holds let go of together.</summary>
    private sealed class Held(List<IDisposable> holds) : IDisposable
    {
        public void Dispose() => holds.ForEach(h => h.Dispose());
    }

    /// <summary>How far back before the system's word that it dropped changes those changes may reach: a record made since
    /// may hold some never heard, so the changes are taken for lost, the folder read again. For a test, which lets its
    /// record grow older than this first (<see cref="RecordAge"/>).</summary>
    public static TimeSpan DropReach => Burst + Gather + Lag;

    /// <summary>How long ago the record of the whole folder was made; null while it is made, or past its limit. For a test.</summary>
    public TimeSpan? RecordAge
    {
        get
        {
            lock (gate)
            {
                return recordedAt is { } made ? Stopwatch.GetElapsedTime(made) : null;
            }
        }
    }

    /// <summary>How many of the system's watches every tree of the process holds now (<see cref="Watch"/>): back where it
    /// was once the trees made since are disposed. For a test.</summary>
    public static int SystemWatches => Volatile.Read(ref Watch.Held);

    /// <summary>The folder each watcher the process's trees share reads from (<see cref="SharedWatch"/>), on macOS and
    /// Windows; none on Linux, where each folder is watched on its own. For a test.</summary>
    public static IReadOnlyList<string> SharedWatchers => FolderWatching.SharesWatches ? SharedWatch.Watchers : [];

    /// <summary>One of the system's watches of a folder: on macOS and Windows read through a watcher the process shares
    /// (<see cref="SharedWatch"/>), which on macOS says when it dropped changes, on Linux .NET's watcher of the folder alone;
    /// counted among those held (<see cref="SystemWatches"/>) from when it is made until it is disposed.</summary>
    private sealed class Watch : IDisposable
    {
        public static int Held;

        private int disposed;

        public Watch(string path)
        {
            Path = path;
            Interlocked.Increment(ref Held);
        }

        public string Path { get; }

        public FileSystemWatcher? Watcher { get; set; }

        public SharedWatch? Shared { get; set; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 1)
            {
                return;
            }
            Interlocked.Decrement(ref Held);
            Watcher?.Dispose();
            Shared?.Dispose();
        }
    }

    /// <summary>Starts watching, the folders walked off the calling thread (a large tree has thousands to start watching),
    /// once <paramref name="after"/> ends (a test's hold); <paramref name="walked"/> runs once the first walk is done, as the
    /// same work, with each file it found written from <paramref name="since"/> on, whatever its name, read from the same
    /// listings.</summary>
    protected void Begin(DateTime? since = null, Action<List<string>>? walked = null, Task? after = null)
    {
        began = DateTime.UtcNow;
        Start(Top, recursive: !eachFolder);
        FollowWalk(() =>
        {
            HearAbove();
            List<string> written = [];
            Record(() => WatchFrom(Top, written: since is { } from ? (from, written) : null));
            walked?.Invoke(written);
        }, after);
        lock (gate)
        {
            Ready = following;
        }
        WatchLag.Behind += OnBehind;
    }

    /// <summary>Once disposed, done when what it had queued has run: a walk under way stops at the next folder and nothing
    /// is queued after, so nothing of it reads its folders from then on, which Windows would refuse a move or delete of
    /// one above them for.</summary>
    public Task Stopped
    {
        get
        {
            lock (gate)
            {
                return following;
            }
        }
    }

    public virtual void Dispose()
    {
        volume?.Back -= OnBack;
        WatchLag.Behind -= OnBehind;
        List<Watch> stopped;
        lock (gate)
        {
            disposed = true;
            stopped = [.. watches.Values, .. above];
            watches.Clear();
            above.Clear();
        }
        stopped.ForEach(w => w.Dispose());
    }

    /// <summary>Whether a folder, the top or one under it, is watched and recorded, and walked into.</summary>
    protected abstract bool Kept(string path);

    /// <summary>Whether a kept folder's entry, by its folder, name and path, is recorded, and so found come, gone or written
    /// by a listing: every one, unless the watcher wants fewer.</summary>
    protected virtual bool Records(string at, string name, string path, bool folder) => true;

    /// <summary>Whether a folder's entry, by its name, may be one <see cref="Records"/> keeps, asked before a walk makes a
    /// string of it: an entry it says no to is passed over as if not there (a build's output no registration can match).</summary>
    protected virtual bool Passes(ReadOnlySpan<char> name, bool folder) => true;

    /// <summary>What a change seen at a path is to the watcher, asked off the gate.</summary>
    protected abstract Notice Noticed(string path, bool created);

    /// <summary>Takes in a change <see cref="Noticed"/> said it takes, under the gate.</summary>
    protected abstract void Take(string path, bool created, Notice notice);

    /// <summary>A file the batch took in as made that was written (<see cref="WrittenThoughMade"/>), by what it was taken as,
    /// under the gate before the batch is gathered: the watcher hands it over as written, not come.</summary>
    protected virtual void TakeAsWritten(Notice made)
    {
    }

    /// <summary>Whether the top's own watch ended, the folder moved or deleted, since last asked; under the gate, as a batch is
    /// gathered. A folder made again in its place by then is watched by nothing until <see cref="Returned"/>.</summary>
    protected bool TakeTopWent()
    {
        bool went = topWent;
        topWent = false;
        return went;
    }

    /// <summary>The batch gathered, let go of under the gate so the next change gathers another, with whether changes were
    /// lost, or the system said it overflowed, since the last batch; null when it has nothing to hand over.</summary>
    protected abstract FolderChanges? Gathered(bool lost, bool overflowed);

    /// <summary>Hands a batch over, from the thread pool to the thread the watcher chooses, once a burst's lost changes
    /// were looked for and the record follows what came or went in it as it was when let go of.</summary>
    protected abstract void Hand(FolderChanges changes);

    /// <summary>Runs <paramref name="then"/> once every batch handed over before now (<see cref="Hand"/>) was taken in, or
    /// never will be: at once, unless the watcher hands them on to be taken in their turn.</summary>
    protected virtual void OnceTaken(Action then) => then();

    /// <summary>A folder that could not be watched, or no longer is: the system's watches used up, or another failure.</summary>
    protected virtual void Unwatched(string at, Exception error)
    {
    }

    /// <summary>The system's word that its watches ran out, with how to raise the limit; null for any other error.</summary>
    protected string? OutOfWatches(Exception error) => watching.OutOfWatches(error);

    /// <summary>What a change is to the watcher: <see cref="Takes"/> it in (<see cref="Take"/>); it <see cref="Counts"/>
    /// toward a burst, its folder listed again after one; by its <see cref="Canonical"/> path, when it has one, and as a
    /// walk <see cref="Named"/> it, when that differs. Neither taken nor counted is passed over.</summary>
    protected readonly record struct Notice(bool Takes, bool Counts, string? Canonical, string? Named = null);

    /// <summary>Lets go of the batch gathered and hands it over, as the work that keeps the record, after what it asked for
    /// before: a folder come or gone in it brings in each file in it (<see cref="Spread"/>), what came or went is looked at
    /// on disk off the gate, a file said made that was written handed over as written (<see cref="WrittenThoughMade"/>), and
    /// the record takes each as it was then (<see cref="Keep"/>), before anything the batch goes to looks.</summary>
    private void HandOver()
    {
        if (IsAway())
        {
            lock (gate)
            {
                pending = false;
            }
            return;
        }
        List<string> named;
        List<string> madeAlone;
        Action? then;
        lock (gate)
        {
            named = disposed ? [] : [.. cameOrWent];
            madeAlone = disposed || lost ? [] : [.. coming.Where(c => c.Value.MadeAlone).Select(c => c.Key)];
            then = meanwhile;
            meanwhile = null;
        }
        then?.Invoke();
        Dictionary<string, Seen> seen = new(StringComparer.Ordinal);
        foreach (string path in named)
        {
            seen[path] = Seen.Now(path);
        }
        // Read before the batch changes the record.
        List<string> written = WrittenThoughMade(madeAlone, seen);
        Spread(seen);
        FolderChanges? changes;
        List<string> comeOrGone;
        List<string> taken;
        bool watching;
        bool again;
        lock (gate)
        {
            foreach (string path in written)
            {
                // One said gone or moved in since came after all.
                if (!lost && coming.TryGetValue(path, out (Notice Notice, bool MadeAlone) made) && made.MadeAlone)
                {
                    cameOrWent.Remove(path);
                    TakeAsWritten(made.Notice);
                }
            }
            changes = Gathered(lost, overflowed);
            again = unlooked && !disposed;
            lost = overflowed = false;
            pending = again;
            watching = !disposed;
            comeOrGone = watching ? [.. cameOrWent] : [];
            taken = [.. comeOrGone.Where(coming.ContainsKey)];
            cameOrWent.Clear();
            coming.Clear();
        }
        foreach (string path in comeOrGone.Where(path => !seen.ContainsKey(path)))
        {
            seen[path] = Seen.Now(path);
        }
        Keep([.. comeOrGone.Select(path => seen[path])]);
        KeepHandedCome(taken, seen);
        if (changes is not null && watching && Answered())
        {
            Hand(changes);
        }
        if (again)
        {
            DeliverLater();
        }
    }

    /// <summary>What the next change heard at a path it takes runs first (<see cref="WhileNextHeard"/>).</summary>
    private (Func<string, bool> Which, Action What)? onHeard;

    /// <summary>Runs <paramref name="what"/> once, as the watcher takes in the next change heard at a path <paramref
    /// name="which"/> takes, on the thread reading it and before it reads anything more: for a test of what is read meanwhile.</summary>
    public void WhileNextHeard(Func<string, bool> which, Action what)
    {
        lock (gate)
        {
            onHeard = (which, what);
        }
    }

    /// <summary>What a test asked to run as a change at a path is heard (<see cref="WhileNextHeard"/>), let go of once taken.</summary>
    private Action? NextHeard(string path)
    {
        lock (gate)
        {
            if (onHeard is not { } asked || !asked.Which(path))
            {
                return null;
            }
            onHeard = null;
            return asked.What;
        }
    }

    /// <summary>Runs <paramref name="what"/> in the next batch's hand-over, once, as it begins to look at the disk, after the
    /// batch was looked at for a burst at risk: for a test of what the system's watcher says then.</summary>
    public void WhileNextHandOver(Action what)
    {
        lock (gate)
        {
            meanwhile = what;
        }
    }

    /// <summary>Brings into the batch gathering each file of a folder come or gone in it, as found: a folder come that the
    /// record has not is recorded with what is in it, and a recorded folder gone let go of with all it held.</summary>
    private void Spread(Dictionary<string, Seen> named)
    {
        if (recordedAt is null)
        {
            return;
        }
        foreach (Seen seen in named.Values)
        {
            if (!seen.There && record.ContainsKey(seen.Path))
            {
                Forget(seen.Path, Beside);
            }
            else if (seen.Folder && !record.ContainsKey(seen.Path) && Path.GetDirectoryName(seen.Path) is { } parent && record.ContainsKey(parent) && Kept(seen.Path))
            {
                WatchFrom(seen.Path, Beside);
            }
        }

        void Beside(string path)
        {
            if (!named.ContainsKey(path))
            {
                Found(path, created: true);
            }
        }
    }

    /// <summary>A path come or gone as a batch was handed over: a folder, a file, or nothing there.</summary>
    private readonly record struct Seen(string Path, bool Folder, bool There)
    {
        public static Seen Now(string path) => Directory.Exists(path) ? new(path, Folder: true, There: true) : new(path, Folder: false, There: File.Exists(path));
    }

    /// <summary>The files of a batch the system said made, and nothing else of, that were written rather than made: macOS's
    /// watcher keeps a file's made flag on each change of it until fseventsd next flushes its history, tens of seconds on,
    /// so a file written soon after it was made is said made again. Such a file is one the record held, standing as a file,
    /// made before the watcher began or handed over as come in the last moments (<see cref="MadeFlagKept"/>); read before
    /// the batch changes the record.</summary>
    private List<string> WrittenThoughMade(List<string> made, Dictionary<string, Seen> seen)
    {
        List<string> written = [];
        if (made.Count == 0 || recordedAt is null)
        {
            return written;
        }
        long now = Stopwatch.GetTimestamp();
        foreach (string path in made)
        {
            if (seen.GetValueOrDefault(path) is not { There: true, Folder: false } || record.ContainsKey(path)
                || Path.GetDirectoryName(path) is not { } parent || record.GetValueOrDefault(parent)?.Contains(Path.GetFileName(path)) != true)
            {
                continue;
            }
            bool handed = handedCome.TryGetValue(path, out long at) && Stopwatch.GetElapsedTime(at, now) < MadeFlagKept;
            if (handed || MadeBefore(path))
            {
                written.Add(path);
            }
        }
        return written;
    }

    /// <summary>Whether a file was made before the watcher began, by its making's own time.</summary>
    private bool MadeBefore(string path)
    {
        FileInfo file = new(path);
        return file.Exists && file.CreationTimeUtc < began;
    }

    /// <summary>Keeps the files a batch handed over as come, standing as files, for <see cref="MadeFlagKept"/>, and lets go of
    /// those kept longer.</summary>
    private void KeepHandedCome(List<string> taken, Dictionary<string, Seen> seen)
    {
        if (handedCome.Count == 0 && taken.Count == 0)
        {
            return;
        }
        long now = Stopwatch.GetTimestamp();
        foreach ((string path, long at) in handedCome)
        {
            if (Stopwatch.GetElapsedTime(at, now) >= MadeFlagKept)
            {
                handedCome.Remove(path);
            }
        }
        foreach (string path in taken)
        {
            if (seen[path] is { There: true, Folder: false })
            {
                handedCome[path] = now;
            }
        }
    }

    /// <summary>Starts watching a folder, or the whole tree under it; false when it is gone or cannot be watched.</summary>
    private bool Start(string path, bool recursive)
    {
        lock (gate)
        {
            if (disposed)
            {
                return false;
            }
            if (watches.ContainsKey(path))
            {
                return true;
            }
        }
        Watch watch = new(path);
        if (FolderWatching.SharesWatches)
        {
            return StartShared(watch, recursive);
        }
        FileSystemWatcher watcher;
        try
        {
            watcher = new FileSystemWatcher(path)
            {
                IncludeSubdirectories = recursive,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024,
            };
        }
        catch (ArgumentException gone)
        {
            // Deleted since it was seen.
            watch.Dispose();
            Unwatched(path, gone);
            return false;
        }
        watch.Watcher = watcher;
        watcher.Created += (_, e) => OnCreated(e.FullPath, made: true);
        watcher.Deleted += (_, e) => OnDeleted(e.FullPath);
        watcher.Changed += (_, e) => OnChanged(e.FullPath);
        watcher.Renamed += (_, e) =>
        {
            OnDeleted(e.OldFullPath);
            OnCreated(e.FullPath, made: false);
        };
        watcher.Error += (_, e) =>
        {
            if (!IsDeaf)
            {
                OnError(watch, e.GetException());
            }
        };
        if (!Keep(watch))
        {
            return false;
        }
        try
        {
            watcher.EnableRaisingEvents = true;
        }
        catch (ObjectDisposedException)
        {
            // The watcher was disposed meanwhile.
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Stop(watch);
            Unwatched(path, error);
            return false;
        }
        return true;
    }

    /// <summary>Reads a folder, or the whole tree under it, through a shared watcher (<see cref="SharedWatch"/>), its word
    /// that it dropped changes taken as too many at once, its folder moved or deleted as gone, and its failure as a watch's.</summary>
    [VerbatimWords("the system's word about a folder's watch, which the watcher acts on and the log names")]
    private bool StartShared(Watch watch, bool recursive)
    {
        if (!Directory.Exists(watch.Path))
        {
            watch.Dispose();
            Unwatched(watch.Path, new DirectoryNotFoundException($"{watch.Path} is not there to watch"));
            return false;
        }
        try
        {
            watch.Shared = new SharedWatch(watch.Path, recursive, heard => OnShared(watch, heard));
        }
        catch (IOException error)
        {
            watch.Dispose();
            Unwatched(watch.Path, error);
            return false;
        }
        return Keep(watch);
    }

    /// <summary>Takes a watch in as its folder's, unless the watcher was disposed meanwhile or another watch of the folder
    /// was taken in first, either letting go of it.</summary>
    private bool Keep(Watch watch)
    {
        bool watching;
        bool taken;
        lock (gate)
        {
            watching = !disposed;
            taken = watching && watches.TryAdd(watch.Path, watch);
        }
        if (!taken)
        {
            watch.Dispose();
        }
        return watching;
    }

    [VerbatimWords("the system's word about a folder's watch, which the watcher acts on and the log names")]
    private void OnShared(Watch watch, FolderEvent heard)
    {
        if (IsDeaf)
        {
            return;
        }
        if (NextHeard(heard.Path) is { } what)
        {
            what();
        }
        switch (heard.Kind)
        {
            case FolderEventKind.Changed:
                OnChanged(heard.Path);
                break;
            case FolderEventKind.Made:
                OnCreated(heard.Path, made: true);
                break;
            case FolderEventKind.MovedIn:
                OnCreated(heard.Path, made: false);
                break;
            case FolderEventKind.Deleted:
                OnDeleted(heard.Path);
                break;
            case FolderEventKind.Dropped:
                OnError(watch, new InternalBufferOverflowException($"The system dropped changes under {watch.Path}, saying so at {heard.Path}"));
                break;
            case FolderEventKind.Gone:
                OnError(watch, new DirectoryNotFoundException($"{watch.Path} was moved or deleted"));
                break;
            case FolderEventKind.Failed:
                OnError(watch, new IOException($"The watch of {heard.Path} failed"));
                break;
        }
    }

    /// <summary>A file or folder come, <paramref name="made"/> there or moved in. Where each folder is watched on its own,
    /// a folder is watched from now on and the files already in it taken in with it: those of one made (with it at once,
    /// as <c>dotnet new -o</c> and an agent write them) as made, as one watch over the tree hears them; those of one moved
    /// in as found.</summary>
    private void OnCreated(string path, bool made)
    {
        if (IsDeaf || IsUnheard(path) || Holds(path, made, static (tree, path, made) => tree.OnCreated(path, made)))
        {
            return;
        }
        if (eachFolder && Kept(path) && Directory.Exists(path))
        {
            Follow(() =>
            {
                if (made)
                {
                    WatchFrom(path, file => Note(file, created: true));
                    return;
                }
                WatchFrom(path, file => Found(file, created: true));
            });
        }
        Note(path, created: true, made: made);
    }

    private void OnDeleted(string path)
    {
        if (IsDeaf || IsUnheard(path) || Holds(path, false, static (tree, path, _) => tree.OnDeleted(path)))
        {
            return;
        }
        if (eachFolder && IsWatched(path))
        {
            Follow(() => Unwatch(path));
        }
        Note(path, created: true);
    }

    private void OnChanged(string path)
    {
        if (!IsDeaf && !IsUnheard(path) && !Holds(path, false, static (tree, path, _) => tree.OnChanged(path)))
        {
            Note(path, created: false);
        }
    }

    /// <summary>The variable naming a file whose changes every watcher passes over as the system drops one without a word,
    /// by its name in whatever folder: a test's hold, for what finds such a change otherwise.</summary>
    [IdentifierHome]
    public const string UnheardVariable = "PASSENGER_UNHEARD";

    /// <summary>The name <see cref="UnheardVariable"/> gives, or null; a value that is more than a file's name is fatal, as a
    /// malformed flag is.</summary>
    [VerbatimWords("a stand-in variable's value refused as Passenger starts, read in English by the developer or test run that set it")]
    private static readonly string? Unheard = Environment.GetEnvironmentVariable(UnheardVariable) switch
    {
        null or "" => null,
        { } name when name.AsSpan().IndexOfAny(PathNames.Separators) < 0 && name is not ("." or "..") => name,
        { } other => throw new FormatException($"{UnheardVariable} is \"{other}\": it must be a file's name, or unset"),
    };

    /// <summary>Whether a change heard is one <see cref="UnheardVariable"/> has passed over.</summary>
    private static bool IsUnheard(string path) => Unheard is { } name && Path.GetFileName(path.AsSpan()).Equals(name, StringComparison.Ordinal);

    private void OnError(Watch source, Exception error)
    {
        if (OutOfWatches(error) is not null)
        {
            // Its folder went unwatched.
            Follow(() => Stop(source));
            Unwatched(source.Path, error);
            return;
        }
        if (source.Path != Top && (error is DirectoryNotFoundException || !Directory.Exists(source.Path)))
        {
            // Deleted or moved with the folders watched under it, which may be heard before the folder above says where it went.
            Follow(() => Unwatch(source.Path, source));
            return;
        }
        if (error is InternalBufferOverflowException)
        {
            // Too many changes at once: those lost are looked for as a burst at risk's are.
            lock (gate)
            {
                overflowed = true;
                unlooked = true;
                if (pending)
                {
                    return;
                }
                pending = true;
            }
            DeliverLater();
            return;
        }
        if (source.Path == Top && error is DirectoryNotFoundException)
        {
            Went();
            return;
        }
        // A watch that failed: what it would have heard is not known.
        Lose(overflow: false);
    }

    /// <summary>The top's own watch ended or followed it away, the folder moved or deleted: all in it is lost.</summary>
    private void Went()
    {
        lock (gate)
        {
            topWent = true;
        }
        Lose(overflow: false);
    }

    /// <summary>Watches each folder above the top for its own move alone (<see cref="HearsAbove"/>), up to the home folder or the
    /// first that is not the person's, which none of their programs moves: a few watches, which wake only as something is made
    /// or deleted right in those folders. One that can't be watched is left to the window's look as it comes in front.</summary>
    private void HearAbove()
    {
        if (!HearsAbove || FolderWatching.SharesWatches)
        {
            return;
        }
        string below = Top;
        foreach (string at in FoldersUp.From(Path.GetDirectoryName(Top) ?? string.Empty).TakeWhile(at => !PathNames.Within(ShellPath.Home, at)))
        {
            Watch watch = new(at);
            bool kept;
            lock (gate)
            {
                kept = !disposed;
                if (kept)
                {
                    above.Add(watch);
                }
            }
            if (!kept)
            {
                watch.Dispose();
                return;
            }
            try
            {
                FileSystemWatcher made = new(at, Path.GetFileName(below)) { NotifyFilter = NotifyFilters.DirectoryName };
                watch.Watcher = made;
                made.Error += (_, _) =>
                {
                    if (!IsDeaf && !Directory.Exists(Top))
                    {
                        Went();
                    }
                };
                made.EnableRaisingEvents = true;
                if (IsDisposed)
                {
                    made.Dispose();
                }
            }
            catch (ObjectDisposedException)
            {
                // The watcher was disposed meanwhile.
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                IdeErrors.Write($"{Shown} does not hear {at} moved: {error.Message}");
            }
            below = at;
        }
    }

    /// <summary>Changes which folders are watched off the thread that saw why, after those already asked for, held as
    /// background work until it is done, since a file made in a folder only watched from then on shows only then; behind
    /// a walk apart, held only once it runs; while the IDE moves a folder the tree touches, once it has (<see
    /// cref="MovingFolders"/>). A change that fails is reported as it fails, and those after it still run. False, nothing
    /// queued, once the watcher is disposed.</summary>
    private bool Follow(Action change)
    {
        lock (gate)
        {
            if (disposed)
            {
                return false;
            }
            bool behind = walksApart > 0;
            IDisposable? held = behind ? null : BackgroundWork.Scope();
            following = following.ContinueWith(async _ =>
            {
                IDisposable? running = behind ? BackgroundWork.Scope() : null;
                try
                {
                    using IDisposable reading = await MovingFolders.BeginAsync(Top);
                    change();
                }
                finally
                {
                    held?.Dispose();
                    running?.Dispose();
                }
            }, TaskScheduler.Default).Unwrap();
            IdeErrors.Observe(following);
        }
        return true;
    }

    /// <summary>Makes the record anew in turn as <see cref="Follow"/> does, once <paramref name="after"/> ends (a test's
    /// hold): held as background work as other changes are, unless the watcher walks apart.</summary>
    private void FollowWalk(Action walk, Task? after = null)
    {
        bool apart = WalksApart;
        lock (gate)
        {
            if (disposed)
            {
                return;
            }
            IDisposable? held = apart ? null : BackgroundWork.Scope();
            walksApart += apart ? 1 : 0;
            Task before = after is null ? following : following.ContinueWith(_ => after.Ended(), TaskScheduler.Default).Unwrap();
            following = before.ContinueWith(async _ =>
            {
                try
                {
                    using IDisposable reading = await MovingFolders.BeginAsync(Top);
                    walk();
                }
                finally
                {
                    held?.Dispose();
                    if (apart)
                    {
                        lock (gate)
                        {
                            walksApart--;
                        }
                    }
                }
            }, TaskScheduler.Default).Unwrap();
            IdeErrors.Observe(following);
        }
    }

    /// <summary>Watches every kept folder not watched yet, lets go of those gone and records them all again: the walk after
    /// events were lost, or after what is kept changed. Asked for once however many watchers lost theirs.</summary>
    protected void Rewalk()
    {
        lock (gate)
        {
            if (rewalking)
            {
                return;
            }
            rewalking = true;
        }
        FollowWalk(() =>
        {
            lock (gate)
            {
                rewalking = false;
            }
            if (!Answered())
            {
                return;
            }
            foreach (string gone in Watched.Where(path => !Directory.Exists(path)))
            {
                Unwatch(gone);
            }
            Record(() => WatchFrom(Top));
        });
    }

    /// <summary>Makes the record of the whole folder anew by a walk, which may stop it at its limit; what a whole record
    /// held before that a whole walk no longer finds there is taken as gone. One begun after changes were taken for lost
    /// reads what their burst had done by then, so the burst, looked at again, is listed against it, not lost once more.</summary>
    private void Record(Action walk)
    {
        if (!Answered())
        {
            return;
        }
        Dictionary<string, Listed>? before = recordedAt is null ? null : new(record, StringComparer.Ordinal);
        record.Clear();
        recorded = 0;
        bool covering;
        lock (gate)
        {
            recordedAt = null;
            covering = losing;
            losing = false;
        }
        Volatile.Write(ref recordBeganTicks, DateTime.UtcNow.Ticks);
        walk();
        if (recorded > RecordLimit)
        {
            record.Clear();
            return;
        }
        lock (gate)
        {
            long made = Stopwatch.GetTimestamp();
            recordedAt = made;
            if (covering)
            {
                // What the burst taken for lost had done by now is in this record, and was handed over as lost.
                burstBegan = Math.Max(burstBegan, made);
                riskBegan = Math.Max(riskBegan, made);
            }
        }
        if (before is null || !Answered())
        {
            return;
        }
        foreach ((string at, Listed listed) in before)
        {
            record.TryGetValue(at, out Listed? now);
            foreach (string name in listed.Names.Where(n => now?.Contains(n) != true))
            {
                string path = Path.Join(at, name);
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    Note(path, created: true, heard: false);
                }
            }
        }
    }

    /// <summary>Watches (where each folder is watched on its own) and records a kept folder and the kept folders under it,
    /// each watched before what is in it is read, so a folder or file made meanwhile is either read here or heard of from
    /// its own folder; each file in them is given to <paramref name="found"/>, and each written from <paramref
    /// name="written"/>'s time on, whatever its name, added to its files. The folder itself is looked at first; one under
    /// it is taken as its parent's listing found it, a folder and no link.</summary>
    private void WatchFrom(string top, Action<string>? found = null, (DateTime From, List<string> Files)? written = null)
    {
        if (IsDisposed || !Directory.Exists(top) || new DirectoryInfo(top).LinkTarget is not null)
        {
            return;
        }
        Stack<string> folders = new([top]);
        while (folders.Count > 0 && !IsDisposed && (eachFolder || recorded <= RecordLimit))
        {
            string at = folders.Pop();
            if (eachFolder && !Start(at, recursive: false) || Listing(at, written: written is not null, since: written?.From) is not { } entries)
            {
                continue;
            }
            string[] paths = Paths(at, entries.Entries);
            Keep(at, entries.Stamp, Recorded(at, entries.Entries, paths));
            for (int i = 0; i < paths.Length; i++)
            {
                Entry entry = entries.Entries[i];
                string path = paths[i];
                // A linked folder is not followed, since it can loop.
                if (entry.Folder && !entry.Link && Kept(path))
                {
                    folders.Push(path);
                }
                else if (!entry.Folder)
                {
                    if (entry.Passed)
                    {
                        found?.Invoke(path);
                    }
                    if (written is { } since && entry.Written >= since.From)
                    {
                        since.Files.Add(path);
                    }
                }
            }
        }
    }

    /// <summary>What is in a folder now, its stamp read first so a change made while it is listed moves it past the one
    /// kept, and each file's last write when <paramref name="written"/> (read with the listing on Windows, a look at each
    /// file's own record elsewhere); the system's own files, what is there for a moment alone (<see cref="FolderWalk.IsMomentary"/>)
    /// and what the watcher never records (<see cref="Passes"/>) passed over, as every walk does, with no string made for
    /// them, but a file written from <paramref name="since"/> on. Null when it is gone.</summary>
    private (DateTime Stamp, List<Entry> Entries)? Listing(string at, bool written, DateTime? since = null)
    {
        DateTime stamp = StampOf(at);
        try
        {
            FileSystemEnumerable<Entry> entries = new(at, (ref FileSystemEntry entry) => new Entry(SharedNames.Of(entry.FileName), entry.IsDirectory,
                entry.IsDirectory && FileLinks.Is(ref entry), written && !entry.IsDirectory ? entry.LastWriteTimeUtc.UtcDateTime : default,
                since is null || Passes(entry.FileName, entry.IsDirectory)), Everything)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) => !PathNames.IsSystemFile(entry.FileName) && !FolderWalk.IsMomentary(entry.FileName)
                    && (Passes(entry.FileName, entry.IsDirectory) || since is { } from && !entry.IsDirectory && entry.LastWriteTimeUtc.UtcDateTime >= from),
            };
            return (stamp, [.. entries]);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The entries of a folder's listing the record keeps, by their paths (<see cref="Paths"/>).</summary>
    private List<Entry> Recorded(string at, List<Entry> entries, string[] paths)
    {
        List<Entry> recorded = new(entries.Count);
        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Passed && Records(at, entries[i].Name, paths[i], entries[i].Folder))
            {
                recorded.Add(entries[i]);
            }
        }
        return recorded;
    }

    /// <summary>Each entry's path in a folder's listing, made once for all that asks of it.</summary>
    private static string[] Paths(string at, List<Entry> entries)
    {
        string[] paths = new string[entries.Count];
        for (int i = 0; i < paths.Length; i++)
        {
            paths[i] = Path.Join(at, entries[i].Name);
        }
        return paths;
    }

    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };

    /// <summary>A folder's entry as listed: its name, whether it is a folder and a link, a file's last write, and whether
    /// it is one the watcher may record (<see cref="Passes"/>), not listed for its time alone.</summary>
    private readonly record struct Entry(string Name, bool Folder, bool Link, DateTime Written, bool Passed);

    /// <summary>A folder as the record last had it: its stamp, and its entries' names in ordinal order, each the string every
    /// listing of that name shares (<see cref="SharedNames"/>), as a build's output repeats its files' names in each
    /// project's folder.</summary>
    private sealed class Listed(string[] names, DateTime stamp)
    {
        public string[] Names { get; private set; } = names;

        public DateTime Stamp { get; } = stamp;

        public int Count => Names.Length;

        public static Listed Of(IEnumerable<string> names, DateTime stamp)
        {
            string[] sorted = [.. names];
            Array.Sort(sorted, StringComparer.Ordinal);
            return new(sorted, stamp);
        }

        public bool Contains(string name) => Array.BinarySearch(Names, name, StringComparer.Ordinal) >= 0;

        /// <summary>Takes in names come and lets go of names gone, in one array made anew: how many more it holds.</summary>
        public int Change(List<string> came, List<string> went)
        {
            string[] now = [.. Names.Except(went, StringComparer.Ordinal).Union(came, StringComparer.Ordinal)];
            Array.Sort(now, StringComparer.Ordinal);
            int more = now.Length - Names.Length;
            Names = now;
            return more;
        }
    }

    /// <summary>Records a folder as listed, unless the record is past its limit.</summary>
    private void Keep(string at, DateTime stamp, List<Entry> entries)
    {
        if (recorded > RecordLimit)
        {
            return;
        }
        recorded += entries.Count - (record.TryGetValue(at, out Listed? was) ? was.Count : 0);
        record[at] = Listed.Of(entries.Select(e => e.Name), stamp);
    }

    /// <summary>Keeps the record of what a batch handed over came or went: each name in or out of its folder's record as it
    /// was when handed, so a change since, which what it was handed to may not have seen, still differs from the record
    /// and is found if it goes unheard; a folder come recorded with what is in it, what the batch did not hand found, and
    /// one gone let go of with every folder recorded under it. The folders' stamps stay as they were, so a change lost
    /// beside these still shows. Each folder's names change once for the batch, however many of them it changed.</summary>
    private void Keep(List<Seen> batch)
    {
        if (recordedAt is null)
        {
            return;
        }
        HashSet<string> handedOver = new(batch.Select(seen => seen.Path), StringComparer.Ordinal);
        Dictionary<string, (Listed Listed, List<string> Came, List<string> Went)> changed = new(StringComparer.Ordinal);
        // A folder before what is in it, so its files are kept as handed once it is recorded.
        foreach (Seen seen in batch.OrderBy(seen => seen.Path.Length))
        {
            if (Path.GetDirectoryName(seen.Path) is not { } parent || !record.TryGetValue(parent, out Listed? listed))
            {
                continue;
            }
            string name = SharedNames.Of(Path.GetFileName(seen.Path.AsSpan()));
            if (!changed.TryGetValue(parent, out (Listed Listed, List<string> Came, List<string> Went) changes) || !ReferenceEquals(changes.Listed, listed))
            {
                changed[parent] = changes = (listed, [], []);
            }
            if (seen.There && Records(parent, name, seen.Path, seen.Folder))
            {
                changes.Came.Add(name);
                if (seen.Folder && !record.ContainsKey(seen.Path) && Kept(seen.Path))
                {
                    WatchFrom(seen.Path, file =>
                    {
                        if (!handedOver.Contains(file))
                        {
                            Found(file, created: true);
                        }
                    });
                }
            }
            else if (!seen.There)
            {
                changes.Went.Add(name);
                Forget(seen.Path);
            }
        }
        foreach ((string at, (Listed listed, List<string> came, List<string> went)) in changed)
        {
            // A folder let go of since its names changed keeps none of them.
            if (record.TryGetValue(at, out Listed? now) && ReferenceEquals(now, listed))
            {
                recorded += listed.Change(came, went);
            }
        }
    }

    /// <summary>Lets go of a folder's record and of every folder's under it, if it was one; the paths recorded in them, given
    /// to <paramref name="gone"/>.</summary>
    private void Forget(string path, Action<string>? gone = null)
    {
        if (!record.ContainsKey(path))
        {
            return;
        }
        foreach (string under in record.Keys.Where(k => PathNames.Within(k, path)).ToList())
        {
            foreach (string name in record[under].Names)
            {
                gone?.Invoke(Path.Join(under, name));
            }
            recorded -= record[under].Count;
            record.Remove(under);
        }
    }

    /// <summary>Finds what a burst at risk may have lost unsaid: the folders it touched, and those whose stamp moved since
    /// listed, are listed again against the record, and each name come or gone and each file written <paramref
    /// name="since"/> and not heard of after it is taken in as heard; the top gone, all it held. Past the record's limit,
    /// or for a burst <paramref name="began"/> before the record was made, the changes are taken for lost.</summary>
    private void Recover(long began, DateTime since, IReadOnlyCollection<string> folders, Dictionary<string, DateTime> heard)
    {
        if (IsAway())
        {
            return;
        }
        if (recordedAt is not { } made || (made > began && !FoundFromStart))
        {
            Lose();
            return;
        }
        HashSet<string> listing = StampsMoved();
        listing.UnionWith(folders.Where(record.ContainsKey));
        if (ListAgain(listing, since, heard) is not { } found)
        {
            Lose();
            return;
        }
        // A burst that left no folder to list again is no news: a build or a restore makes thousands.
        if (listing.Count == 0 && found.Found == 0)
        {
            return;
        }
        IdeErrors.Write($"{Shown} listed {Plural.Of(listing.Count, "folder")} again after a burst of changes at risk of some lost unsaid: "
            + $"{Plural.Of(found.Found, "change")} found, {Numbers.Said(found.Unheard)} at a path neither heard nor found in its last moments ({Plural.Of(heard.Count, "path")})");
    }

    /// <summary>Lists again, after the changes already asked for, each recorded folder whose stamp moved since it was listed:
    /// a name come or gone that the system dropped without a word (macOS's watcher passes over its word that it did) is
    /// found against the record and handed over. A file written in place, which moves no folder's stamp, is left to its own
    /// change. Asked again before a look begins, it adds none.</summary>
    public void LookAgain() => IdeErrors.Observe(LookAgainAsync());

    /// <summary><see cref="LookAgain"/>, done once the look has run and what was handed over by then (<see cref="Hand"/>), what
    /// it found among it, was taken in (<see cref="OnceTaken"/>).
    /// While the first walk, or a walk apart, is under way none is asked: the walk reads what is there itself, and one
    /// apart can go on for minutes.</summary>
    public Task LookAgainAsync()
    {
        TaskCompletionSource asked;
        lock (gate)
        {
            if (disposed || !Ready.IsCompleted || walksApart > 0)
            {
                return Task.CompletedTask;
            }
            if (looking is { } waiting)
            {
                return waiting.Task;
            }
            asked = looking = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        if (!Follow(() => Look(asked)))
        {
            // Disposed meanwhile: there is nothing to look at.
            asked.TrySetResult();
        }
        return asked.Task;
    }

    /// <summary>The look <see cref="LookAgainAsync"/> asks for, in turn: what it found handed over at once rather than
    /// gathered a moment, so the caller waiting on it reads it next.</summary>
    private void Look(TaskCompletionSource asked)
    {
        lock (gate)
        {
            looking = null;
        }
        try
        {
            if (recordedAt is null || IsDisposed || !Answered() || StampsMoved() is not { Count: > 0 } listing)
            {
                return;
            }
            if (ListAgain(listing, since: null, new Dictionary<string, DateTime>(StringComparer.Ordinal)) is not { } found)
            {
                Lose();
            }
            else if (found.Found > 0)
            {
                IdeErrors.Write($"{Shown} found {Plural.Of(found.Found, "change")} it never heard, looking again at {Plural.Of(listing.Count, "folder")} whose stamp moved");
            }
            else
            {
                return;
            }
            HandOver();
        }
        finally
        {
            OnceTaken(() => asked.TrySetResult());
        }
    }

    /// <summary>The system's watcher is behind (<see cref="WatchLag"/>): the folders whose stamp moved, and every recorded
    /// folder at each <see cref="SweepEvery"/>, are listed again against the record, each file there written since the last
    /// such look (from <paramref name="since"/>, or the record's walk, at first) and not heard of after it taken in too, in
    /// turn, one look asked at a time. Not while the first walk, or a walk apart, is under way, which reads what is there.</summary>
    private void OnBehind(DateTime since)
    {
        DateTime from;
        lock (gate)
        {
            if (disposed || lookingBehind || !Ready.IsCompleted || walksApart > 0)
            {
                return;
            }
            lookingBehind = true;
            // Nothing written before the record's walk began went unheard of it.
            DateTime recorded = new(Volatile.Read(ref recordBeganTicks), DateTimeKind.Utc);
            from = recorded > since ? recorded : since;
        }
        Follow(() => LookBehind(from));
    }

    /// <summary>The look <see cref="OnBehind"/> asks for, in turn: what it found handed over at once.</summary>
    private void LookBehind(DateTime first)
    {
        Dictionary<string, DateTime> heard;
        DateTime? last;
        DateTime began = DateTime.UtcNow;
        long now = Stopwatch.GetTimestamp();
        bool sweep = swept == 0 || Stopwatch.GetElapsedTime(swept, now) >= SweepEvery;
        lock (gate)
        {
            lookingBehind = false;
            // From a moment before the last look of the kind began, for a write its listing just missed.
            last = sweep ? sweptAt : lookedBehind;
            lookedBehind = began;
            sweptAt = sweep ? began : sweptAt;
            heard = new Dictionary<string, DateTime>(heardAt, StringComparer.Ordinal);
        }
        if (recordedAt is null || IsDisposed || !Answered())
        {
            return;
        }
        swept = sweep ? now : swept;
        DateTime since = last is { } previous && previous - Lag > first ? previous - Lag : first;
        HashSet<string> listing = sweep ? new(record.Keys, StringComparer.Ordinal) : StampsMoved();
        if (listing.Count == 0)
        {
            return;
        }
        if (ListAgain(listing, since, heard) is not { } found)
        {
            Lose();
        }
        else if (found.Found > 0)
        {
            IdeErrors.Write($"{Shown} found {Plural.Of(found.Found, "change")} the system's watcher, behind, had not handed over, looking at {Plural.Of(listing.Count, "folder")}");
        }
        else
        {
            return;
        }
        HandOver();
    }

    /// <summary>The recorded folders whose stamp moved since they were listed.</summary>
    private HashSet<string> StampsMoved()
    {
        HashSet<string> moved = new(StringComparer.Ordinal);
        foreach ((string at, Listed listed) in record)
        {
            if (StampOf(at) != listed.Stamp)
            {
                moved.Add(at);
            }
        }
        return moved;
    }

    /// <summary>A folder's stamp, the time of one not there where it can't be asked (a share's host going).</summary>
    private static DateTime StampOf(string folder)
    {
        try
        {
            return Directory.GetLastWriteTimeUtc(folder);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return default;
        }
    }

    /// <summary>Lists recorded folders again against the record, taking in each name come or gone and, from <paramref
    /// name="since"/> when given, each file written then and not heard of after it: how many changes were found, and how many
    /// of those at a path not heard; null past the record's limit, where changes are taken for lost.</summary>
    private (int Found, int Unheard)? ListAgain(HashSet<string> listing, DateTime? since, Dictionary<string, DateTime> heard)
    {
        int read = 0;
        int found = 0;
        int unheard = 0;
        // Each folder after those above it, so one gone is let go of with its parent's listing.
        foreach (string at in listing.OrderBy(f => f.Length))
        {
            if (!record.TryGetValue(at, out Listed? was))
            {
                continue;
            }
            if (Listing(at, written: since is not null) is not { } now)
            {
                if (at == Top && !Directory.Exists(at))
                {
                    Forget(at, file => Find(file, created: true));
                }
                continue;
            }
            read += now.Entries.Count;
            if (read > RecordLimit)
            {
                return null;
            }
            List<Entry> entries = Recorded(at, now.Entries, Paths(at, now.Entries));
            HashSet<string> names = new(entries.Select(e => e.Name), StringComparer.Ordinal);
            foreach (string name in was.Names.Where(n => !names.Contains(n)))
            {
                string path = Path.Join(at, name);
                Forget(path, file => Find(file, created: true));
                Find(path, created: true);
            }
            Keep(at, now.Stamp, entries);
            foreach (Entry entry in entries)
            {
                string path = Path.Join(at, entry.Name);
                if (!was.Contains(entry.Name) || entry.Folder && !entry.Link && Kept(path) && !record.ContainsKey(path))
                {
                    // Come, or a folder now where a file was: what is in it comes with it.
                    Find(path, created: true);
                    if (entry.Folder && !entry.Link && Kept(path))
                    {
                        WatchFrom(path, file => Find(file, created: true));
                    }
                }
                else if (!entry.Folder && record.ContainsKey(path))
                {
                    // A file now where a folder was: what was in it is gone.
                    Forget(path, file => Find(file, created: true));
                    Find(path, created: true);
                }
                else if (!entry.Folder && since is { } from && entry.Written >= from && !(heard.TryGetValue(PathNames.Canonical(path), out DateTime last) && last >= entry.Written))
                {
                    Find(path, created: false);
                }
            }
        }
        return (found, unheard);

        void Find(string path, bool created)
        {
            string canonical = PathNames.Canonical(path);
            found++;
            unheard += heard.ContainsKey(canonical) ? 0 : 1;
            Found(path, canonical, created);
        }
    }

    /// <summary>Takes in a change found by listing or walking rather than heard, marked handed over, so its own change heard
    /// later is not handed over twice.</summary>
    private void Found(string path, bool created) => Found(path, PathNames.Canonical(path), created);

    /// <summary>Takes in a file written as it stands, as one found rather than heard: one the watcher knows of before the
    /// system's watcher says so (a save of the IDE's own), which may be minutes behind.</summary>
    protected void TakeWritten(string path) => Found(path, created: false);

    /// <inheritdoc cref="Found(string, bool)"/>
    private void Found(string path, string canonical, bool created)
    {
        lock (gate)
        {
            handed[canonical] = (Written(path), DateTime.UtcNow);
        }
        Note(path, created, heard: false);
    }

    /// <summary>The folder watched, gone a while (moved, deleted, its drive away), is there again: watched and recorded anew,
    /// its watches having gone with it, and all in it read again, as changes lost are.</summary>
    public void Returned()
    {
        Follow(() =>
        {
            Unwatch(Top);
            Start(Top, recursive: !eachFolder);
            List<Watch> followed;
            lock (gate)
            {
                followed = [.. above];
                above.Clear();
            }
            followed.ForEach(w => w.Dispose());
            HearAbove();
        });
        Lose(overflow: false);
    }

    /// <summary>Changes lost (too many at once) or a watch that failed: everything is read again and recorded anew, and
    /// walked again if lost.</summary>
    private void Lose(bool overflow = true)
    {
        lock (gate)
        {
            lost = true;
            losing = true;
        }
        IdeErrors.Write($"{Shown} took changes for lost{(overflow ? string.Empty : ", a watch having failed")}: everything in it is read again");
        Note(Top, created: true, heard: false);
        if (eachFolder && overflow)
        {
            Rewalk();
        }
        else
        {
            FollowWalk(() => Record(() => WatchFrom(Top)));
        }
    }

    /// <summary>Lets go of a folder deleted or moved away and every folder watched under it, whose watches went with it
    /// or now follow it under another name; one made again in its place is watched anew after. Given the folder's own
    /// watch, said gone (<paramref name="gone"/>), only while that watch still holds the folder's place.</summary>
    private void Unwatch(string path, Watch? gone = null)
    {
        List<Watch> stopped = [];
        lock (gate)
        {
            if (gone is null || watches.GetValueOrDefault(path) == gone)
            {
                foreach (string watched in watches.Keys.Where(w => PathNames.Within(w, path)).ToList())
                {
                    stopped.Add(watches[watched]);
                    watches.Remove(watched);
                }
            }
        }
        stopped.ForEach(w => w.Dispose());
        gone?.Dispose();
    }

    private bool IsWatched(string path)
    {
        lock (gate)
        {
            return watches.ContainsKey(path);
        }
    }

    /// <summary>Lets go of one watch whose folder could not be watched or is gone, unless another has its place.</summary>
    private void Stop(Watch watch)
    {
        lock (gate)
        {
            if (watches.TryGetValue(watch.Path, out Watch? held) && held == watch)
            {
                watches.Remove(watch.Path);
            }
        }
        watch.Dispose();
    }

    /// <summary>Takes in what the system saw at a path, as the watcher takes it (<see cref="Noticed"/>). One not
    /// <paramref name="heard"/> was found by listing a folder again, and counts toward no burst; one the system said
    /// <paramref name="made"/> may have been written (<see cref="WrittenThoughMade"/>).</summary>
    protected void Note(string path, bool created, bool heard = true, bool made = false)
    {
        Notice notice = Noticed(path, created);
        if (!notice.Takes && !notice.Counts)
        {
            return;
        }
        if (heard && notice.Canonical is { } canonical && WasHanded(canonical, path))
        {
            return;
        }
        lock (gate)
        {
            if (disposed)
            {
                return;
            }
            if (notice.Takes)
            {
                Take(path, created, notice);
            }
            if (notice.Counts)
            {
                DateTime now = DateTime.UtcNow;
                if (notice.Canonical is { } at)
                {
                    heardAt[at] = now;
                }
                if (heard)
                {
                    long ticks = Stopwatch.GetTimestamp();
                    if (Stopwatch.GetElapsedTime(lastHeard, ticks) > Burst)
                    {
                        burstBegan = ticks;
                    }
                    lastHeard = ticks;
                    heardInBatch++;
                    if (Path.GetDirectoryName((notice.Canonical ?? path).AsSpan()) is { IsEmpty: false } holder)
                    {
                        touchedAt[holder] = now;
                    }
                }
                if (created)
                {
                    string key = notice.Named ?? path;
                    cameOrWent.Add(key);
                    if (FolderWatching.ReadsMacEvents && notice.Takes && notice.Canonical is not null)
                    {
                        coming[key] = (notice, made && (!coming.TryGetValue(key, out (Notice Notice, bool MadeAlone) was) || was.MadeAlone));
                    }
                }
            }
            if (pending)
            {
                return;
            }
            pending = true;
        }
        DeliverLater();
    }

    /// <summary>Hands the changes over once they have gathered, after looking for those lost when they come in a burst at
    /// risk; held while they gather, then by the crossing, which lets go of what it can never deliver; a method of its own,
    /// so its closure is made only as a batch begins.</summary>
    private void DeliverLater()
    {
        IDisposable held = BackgroundWork.Scope();
        IdeErrors.Observe(Task.Delay(Gather).ContinueWith(_ =>
        {
            if (Risked() is { } burst)
            {
                Follow(() =>
                {
                    try
                    {
                        Recover(burst.Began, burst.Since, burst.Folders, burst.Heard);
                    }
                    finally
                    {
                        // What was heard goes over even if the look failed, or no batch after it would.
                        HandOver();
                    }
                });
                if (burst.Again)
                {
                    RecheckLater();
                }
            }
            else
            {
                Follow(HandOver);
            }
            held.Dispose();
        }, TaskScheduler.Default));
    }

    /// <summary>Asks for one more look at a burst at risk once it has been quiet for <see cref="Burst"/>, as background work.</summary>
    private void RecheckLater()
    {
        IDisposable held = BackgroundWork.Scope();
        IdeErrors.Observe(Task.Delay(Burst).ContinueWith(_ =>
        {
            bool again;
            bool begin = false;
            lock (gate)
            {
                again = Stopwatch.GetElapsedTime(lastRisk) < Burst && !disposed;
                if (!again)
                {
                    recheckDue = false;
                    recheck = true;
                    begin = !pending;
                    pending = true;
                }
            }
            if (again)
            {
                RecheckLater();
            }
            else if (begin)
            {
                DeliverLater();
            }
            held.Dispose();
        }, TaskScheduler.Default));
    }

    /// <summary>Whether the batch gathered comes in a burst at risk, or is the look at one once quiet, with the folders
    /// touched and the paths heard in its last moments, and whether one more look is to follow; what is older than they
    /// are let go of.</summary>
    private (long Began, DateTime Since, List<string> Folders, Dictionary<string, DateTime> Heard, bool Again)? Risked()
    {
        lock (gate)
        {
            DateTime now = DateTime.UtcNow;
            long ticks = Stopwatch.GetTimestamp();
            batches.Enqueue((ticks, heardInBatch));
            heardInBatch = 0;
            while (Stopwatch.GetElapsedTime(batches.Peek().At, ticks) > Burst)
            {
                batches.Dequeue();
            }
            DateTime since = now - Burst - Gather - Lag;
            // Kept while the system's watcher is behind, whose looks pass over what was heard after it was written.
            if (!WatchLag.IsBehind)
            {
                Prune(heardAt, since);
            }
            Prune(touched, since);
            foreach ((string path, (DateTime _, DateTime at)) in handed)
            {
                if (at < since)
                {
                    handed.Remove(path);
                }
            }
            bool risky = batches.Sum(b => b.Heard) >= AtRisk || unlooked;
            bool looking = recheck;
            recheck = false;
            if (!risky && !looking)
            {
                return null;
            }
            bool again = risky && !recheckDue;
            if (risky)
            {
                // Said overflowed, it began as far back as a file written since may have been lost.
                riskBegan = unlooked ? ticks - (long)((Burst + Gather + Lag).TotalSeconds * Stopwatch.Frequency) : burstBegan;
                lastRisk = ticks;
                recheckDue = true;
            }
            unlooked = false;
            return (riskBegan, since, [.. touched.Keys], new Dictionary<string, DateTime>(heardAt, StringComparer.Ordinal), again);
        }
    }

    /// <summary>Whether a path's change heard now was handed over already, found by listing its folder again: the file as
    /// it was then, or still gone. Asked once, as the change it was found for is heard once.</summary>
    private bool WasHanded(string canonical, string path)
    {
        (DateTime Written, DateTime At) found;
        lock (gate)
        {
            if (handed.Count == 0 || !handed.Remove(canonical, out found))
            {
                return false;
            }
        }
        return found.Written == Written(path);
    }

    /// <summary>A file's last write, or none for a path that is not a file.</summary>
    protected static DateTime Written(string path) => File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;

    private static void Prune(Dictionary<string, DateTime> times, DateTime before)
    {
        foreach ((string path, DateTime at) in times)
        {
            if (at < before)
            {
                times.Remove(path);
            }
        }
    }
}
