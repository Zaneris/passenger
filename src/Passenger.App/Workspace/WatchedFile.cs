using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>One file watched alone (settings.json, vimrc), where a folder is watched through <see cref="WatchedTree"/>:
/// its owner is told each time the file is found moved since it was last seen, by its <see cref="FileStamp"/> through
/// its links. It is looked at as its watcher hears it written, made, deleted or renamed onto or from its name; as the
/// watcher fails, since a change it lost is in the file, a watcher that ended (its folder gone) armed again; while the
/// system's watcher is behind (<see cref="WatchLag"/>); and as <see cref="LookAgain"/> asks, as a window comes in front,
/// for a change the system dropped without a word or made to a link's file elsewhere, which no watcher here hears. The
/// first look always tells. One whose folder it may not make (a store of secrets a tool makes as it keeps the first) is
/// watched from the nearest folder over it that is there until its own comes.</summary>
public sealed class WatchedFile : IDisposable
{
    private readonly Lock stamped = new();
    private bool disposed;

    /// <summary>How many of the system's watches of a file every <see cref="WatchedFile"/> holds now.</summary>
    private static int held;

    /// <summary>Whether the file was seen once, under <see cref="stamped"/>.</summary>
    private bool looked;

    /// <summary>The file's stamp as last seen, under <see cref="stamped"/>; null for a file not there.</summary>
    private FileStamp? seen;

    /// <summary>The stamp of a file its owner is about to put in its place (<see cref="Writing"/>), under <see cref="stamped"/>,
    /// until a look finds it there.</summary>
    private FileStamp? coming;

    /// <summary>Watches a file, its folder made where it is not there unless it may not be (<paramref name="makesFolder"/>),
    /// <paramref name="moved"/> told from the first look on (the file as it stands now taken for seen where
    /// <paramref name="asSeen"/>), on the thread that looked; false from it has the next look tell it again. It is looked at
    /// while the system's watcher is behind but where it is the beat that says so (<paramref name="followsLag"/>). One that
    /// cannot be watched is said in the log, as <paramref name="owner"/>'s.</summary>
    public WatchedFile(string path, string owner, Func<FileStamp?, bool> moved, bool asSeen = false, bool followsLag = true, bool makesFolder = true)
    {
        Path = path;
        this.owner = owner;
        this.moved = moved;
        this.followsLag = followsLag;
        this.makesFolder = makesFolder;
        volume = RemoteVolume.Of(path);
        if (asSeen && volume?.IsAway != true)
        {
            (looked, seen) = (true, FileStamp.Of(path));
        }
        volume?.Back += OnBack;
        if (followsLag)
        {
            WatchLag.Behind += OnBehind;
        }
        Arm();
    }

    /// <summary>The volume of another machine's the file lies on, whose host away says the file is gone when nothing is known of
    /// it (<see cref="RemoteVolume"/>); null for this machine's own.</summary>
    private readonly RemoteVolume? volume;

    /// <summary>The volume is back: its watch, which went with it, armed again, and the file looked at.</summary>
    private void OnBack() => Failed(null, lost: false, deafToo: false);

    private readonly string owner;

    /// <summary>Whether its folder is made where it is not there, else watched from the nearest over it (<see cref="Nearest"/>).</summary>
    private readonly bool makesFolder;

    /// <summary>What the system's watcher watches and the watcher, under <see cref="arming"/>: the file's folder, or one over
    /// it while that is not there; null for none.</summary>
    private readonly Lock arming = new();
    private string? watching;
    private IDisposable? watcher;

    /// <summary>Whether the watcher failed, under <see cref="arming"/>: its folder deleted or moved ends it on every system, so
    /// the look its failure asks for arms another, even where a folder of that name is there again by then.</summary>
    private bool failed;

    /// <summary>Whether the watcher was armed in place of one that failed on the same folder and has heard nothing since, under
    /// <see cref="arming"/>: its own failure then says the folder cannot be watched, and asks only for a look.</summary>
    private bool retrying;

    /// <summary>How many folders over its own one whose folder it may not make is watched from, at most: as far as a store of
    /// secrets' own folder (a project's id, the store, the folder it is in).</summary>
    private const int Over = 2;

    /// <summary>The folder the system watches for the file and the name there that leads to it: its own folder, made where
    /// it may be, else the nearest of those over it that is there (<see cref="Over"/>), for the name below it; none past them.</summary>
    private (string? Folder, string Name) Nearest()
    {
        string name = System.IO.Path.GetFileName(Path);
        string? folder = System.IO.Path.GetDirectoryName(Path) ?? string.Empty;
        if (makesFolder)
        {
            Directory.CreateDirectory(folder);
            return (folder, name);
        }
        for (int up = 0; folder is not null && !Directory.Exists(folder); up++)
        {
            if (up == Over)
            {
                return (null, name);
            }
            name = System.IO.Path.GetFileName(folder);
            folder = System.IO.Path.GetDirectoryName(folder);
        }
        return (folder, name);
    }

    /// <summary>Has the system watch the folder <see cref="Nearest"/> names, where it watches another or none, or its watcher
    /// failed; one that cannot be watched said in the log. The disk is read under <see cref="arming"/>, so a look that read
    /// it before a folder came or went never arms over what a later look armed, and read again once a watcher is armed, as a
    /// folder that came or went while it was armed is no word to it.</summary>
    private void Arm()
    {
        lock (arming)
        {
            // Each pass after the first answers a folder come or gone on the way from the file to the farthest over it.
            for (int pass = 0; pass <= Over + 1; pass++)
            {
                if (!ArmedAgain())
                {
                    return;
                }
            }
        }
    }

    /// <summary>A pass of <see cref="Arm"/>, under <see cref="arming"/>: whether it armed a watcher, or found the folder it
    /// was arming gone, so the disk is read again.</summary>
    private bool ArmedAgain()
    {
        if (volume?.IsAway == true)
        {
            // Armed as it is back.
            return false;
        }
        string? folder = null;
        try
        {
            (folder, string name) = Nearest();
            if (disposed || string.Equals(folder, watching, StringComparison.Ordinal) && !failed)
            {
                return false;
            }
            retrying = failed && string.Equals(folder, watching, StringComparison.Ordinal);
            failed = false;
            Drop();
            watching = folder;
            if (folder is null)
            {
                return false;
            }
            if (OperatingSystem.IsWindows())
            {
                watcher = Shared(folder, name);
                Interlocked.Increment(ref held);
                return true;
            }
            FileSystemWatcher made = new(folder, name)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.CreationTime,
            };
            watcher = made;
            made.Changed += (_, _) => Heard(made);
            made.Created += (_, _) => Heard(made);
            made.Deleted += (_, _) => Heard(made);
            // Heard for a rename from the name as well as onto it, by the filter: either moves the file.
            made.Renamed += (_, _) => Heard(made);
            made.Error += (_, e) => Failed(made, lost: e.GetException() is InternalBufferOverflowException, deafToo: false);
            Interlocked.Increment(ref held);
            made.EnableRaisingEvents = true;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            Drop();
            watching = folder;
            if (!makesFolder && folder is not null && !Directory.Exists(folder))
            {
                return true;
            }
            IdeErrors.Write($"{owner}: {Path} is not watched for changes ({error.Message}), only looked at as a window comes in front");
            return false;
        }
    }

    /// <summary>The file watched on Windows, through a watcher the process shares (<see cref="SharedWatch"/>): one of its own on a
    /// folder inside the open one (a .passenger) would be a handle there, for which Windows refuses every program the open
    /// folder's rename or move.</summary>
    private SharedWatch Shared(string folder, string name)
    {
        SharedWatch? made = null;
        made = new SharedWatch(folder, recursive: false, heard =>
        {
            if (heard.Kind is FolderEventKind.Dropped or FolderEventKind.Gone or FolderEventKind.Failed)
            {
                Failed(made, lost: heard.Kind == FolderEventKind.Dropped, deafToo: false);
            }
            else if (System.IO.Path.GetFileName(heard.Path.AsSpan()).Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                Heard(made);
            }
        });
        return made;
    }

    /// <summary>Lets go of the system's watcher, under <see cref="arming"/>.</summary>
    private void Drop()
    {
        if (watcher is not null)
        {
            Interlocked.Decrement(ref held);
            watcher.Dispose();
            watcher = null;
        }
    }

    /// <summary>How many of the system's watches every file watched alone holds now: back where it was once those made since
    /// are disposed. For a test.</summary>
    public static int SystemWatches => Volatile.Read(ref held);

    public string Path { get; }

    /// <summary>How many holds on the watch's hearing nothing are let go of not yet (<see cref="Deaf"/>).</summary>
    private int deaf;

    /// <summary>Has the watch pass over all the system says of the file (its changes and its watch's failure) until let go
    /// of, as a change the system dropped without a word: for a test of what finds it otherwise.</summary>
    public IDisposable Deaf()
    {
        Interlocked.Increment(ref deaf);
        return new Hearing(this);
    }

    /// <summary>A hold on the watch's hearing nothing, let go of once.</summary>
    private sealed class Hearing(WatchedFile file) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                Interlocked.Decrement(ref file.deaf);
            }
        }
    }

    /// <summary>The system's watch of the file failing, as when its folder went, heard however deaf (as its word comes late on a
    /// loaded machine): for a test.</summary>
    public void Fail() => Failed(null, lost: false, deafToo: true);

    /// <summary>What a watcher said of the file, unless the watch is deaf: the file looked at, off the watcher's own thread
    /// where the look may watch another folder.</summary>
    private void Heard(IDisposable? from)
    {
        if (Volatile.Read(ref deaf) != 0)
        {
            return;
        }
        lock (arming)
        {
            if (ReferenceEquals(from, watcher))
            {
                retrying = false;
            }
        }
        if (makesFolder)
        {
            Look();
        }
        else
        {
            IdeErrors.Observe(BackgroundWork.Run(Look));
        }
    }

    /// <summary>A watcher's failure (the current one's where <paramref name="from"/> is null), unless the watch is deaf: the
    /// file looked at off the watcher's thread, the look arming another watcher where this one is the watch's and ended,
    /// which a word that it only <paramref name="lost"/> changes does not say.</summary>
    private void Failed(IDisposable? from, bool lost, bool deafToo)
    {
        if (!deafToo && Volatile.Read(ref deaf) != 0)
        {
            return;
        }
        lock (arming)
        {
            if (!lost && !retrying && (from is null || ReferenceEquals(from, watcher)))
            {
                failed = true;
            }
        }
        IdeErrors.Observe(BackgroundWork.Run(Look));
    }

    /// <summary>What is told the file found moved since it was last seen, with its stamp now (null: not there): whether it
    /// took the file as it stands.</summary>
    private readonly Func<FileStamp?, bool> moved;

    /// <summary>Whether the file is looked at while the system's watcher is behind (<see cref="WatchLag"/>).</summary>
    private readonly bool followsLag;

    /// <summary>The file as its owner has just read or written it, so a look finding it so tells nothing; any thread.</summary>
    public void Saw(FileStamp? stamp)
    {
        lock (stamped)
        {
            (looked, seen) = (true, stamp);
        }
    }

    /// <summary>How long after a read its owner was refused the file is looked at again, a time each; then as it next moves or a
    /// window comes in front.</summary>
    private static readonly TimeSpan[] Waits = [TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30)];

    /// <summary>How many reads in a row were refused, under <see cref="stamped"/>.</summary>
    private int refused;

    /// <summary>What came of its owner's read of the file it was told moved: <paramref name="read"/>, or refused it, as Windows
    /// refuses one another program holds, which moves nothing as it lets go. Refused, it is told again (<see cref="Waits"/>);
    /// any thread.</summary>
    public void Taken(bool read)
    {
        TimeSpan? wait = null;
        lock (stamped)
        {
            if (read)
            {
                refused = 0;
                return;
            }
            looked = false;
            if (refused < Waits.Length)
            {
                wait = Waits[refused++];
            }
        }
        if (wait is { } after)
        {
            IdeErrors.Observe(LookAfterAsync(after));
        }
    }

    private async Task LookAfterAsync(TimeSpan wait)
    {
        await Task.Delay(wait).ConfigureAwait(false);
        Look();
    }

    /// <summary>A file its owner is about to put in this one's place, which holds nothing its owner has not read: a look tells
    /// nothing of it, however late, nor of the file as it stands until then; any thread.</summary>
    public void Writing(FileStamp stamp)
    {
        lock (stamped)
        {
            if (!looked)
            {
                (looked, seen) = (true, FileStamp.Of(Path));
            }
            coming = stamp;
        }
    }

    /// <summary>Looks off the UI thread whether the file moved since it was last seen.</summary>
    public void LookAgain()
    {
        UiThread.Check();
        if (!disposed)
        {
            IdeErrors.Observe(BackgroundWork.Run(Look));
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        volume?.Back -= OnBack;
        if (followsLag)
        {
            WatchLag.Behind -= OnBehind;
        }
        lock (arming)
        {
            Drop();
        }
    }

    /// <summary>The system's watcher is behind: the file is looked at, as what it would have heard may be minutes late.</summary>
    private void OnBehind(DateTime since) => Look();

    private void Look()
    {
        if (disposed || volume?.IsAway == true)
        {
            return;
        }
        if (!makesFolder || Volatile.Read(ref failed))
        {
            // Its folder may have come or gone, or its watcher ended: watched from where it can be now, before the file is looked at.
            Arm();
        }
        FileStamp? now = FileStamp.Of(Path);
        if (now is null && volume?.Answers() == false)
        {
            return;
        }
        lock (stamped)
        {
            if (looked && now == seen)
            {
                return;
            }
            if (now is not null && now == coming)
            {
                (seen, coming) = (now, null);
                return;
            }
            (looked, seen) = (true, now);
        }
        if (!moved(now))
        {
            lock (stamped)
            {
                looked = false;
            }
        }
    }
}
