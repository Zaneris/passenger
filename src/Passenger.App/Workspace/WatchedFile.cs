using Passenger.Core;

namespace Passenger.App.Workspace;

/// <summary>One file watched alone (settings.json, vimrc), where a folder is watched through <see cref="WatchedTree"/>:
/// its owner is told each time the file is found moved since it was last seen, by its <see cref="FileStamp"/> through
/// its links. It is looked at as its watcher hears it written, made, deleted or renamed onto or from its name; as the
/// watcher fails, since a change it lost is in the file; while the system's watcher is behind (<see cref="WatchLag"/>);
/// and as <see cref="LookAgain"/> asks, as a window comes in front, for a change the system dropped without a word or
/// made to a link's file elsewhere, which no watcher here hears. The first look always tells. One whose folder it may not
/// make (a store of secrets a tool makes as it keeps the first) is watched from the nearest folder over it that is there
/// until its own comes.</summary>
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
        if (asSeen)
        {
            (looked, seen) = (true, FileStamp.Of(path));
        }
        if (followsLag)
        {
            WatchLag.Behind += OnBehind;
        }
        Arm();
    }

    private readonly string owner;

    /// <summary>Whether its folder is made where it is not there, else watched from the nearest over it (<see cref="Nearest"/>).</summary>
    private readonly bool makesFolder;

    /// <summary>What the system's watcher watches and the watcher, under <see cref="arming"/>: the file's folder, or one over
    /// it while that is not there; null for none.</summary>
    private readonly Lock arming = new();
    private string? watching;
    private FileSystemWatcher? watcher;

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

    /// <summary>Has the system watch the folder <see cref="Nearest"/> names, where it watches another or none; one that cannot
    /// be watched said in the log.</summary>
    private void Arm()
    {
        string? folder = null;
        try
        {
            (folder, string name) = Nearest();
            lock (arming)
            {
                if (disposed || string.Equals(folder, watching, StringComparison.Ordinal))
                {
                    return;
                }
                Drop();
                watching = folder;
                if (folder is null)
                {
                    return;
                }
                watcher = new FileSystemWatcher(folder, name)
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.CreationTime,
                };
                watcher.Changed += (_, _) => Heard();
                watcher.Created += (_, _) => Heard();
                watcher.Deleted += (_, _) => Heard();
                // Heard for a rename from the name as well as onto it, by the filter: either moves the file.
                watcher.Renamed += (_, _) => Heard();
                watcher.Error += (_, _) => Heard();
                Interlocked.Increment(ref held);
                watcher.EnableRaisingEvents = true;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or PlatformNotSupportedException)
        {
            IdeErrors.Write($"{owner}: {Path} is not watched for changes ({error.Message}), only looked at as a window comes in front");
            lock (arming)
            {
                Drop();
                watching = folder;
            }
        }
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

    /// <summary>The system's watch of the file failing, as when it lost changes, heard however deaf: for a test.</summary>
    public void Fail() => Look();

    /// <summary>What the system said of the file, unless the watch is deaf: the file looked at, off the watcher's own thread
    /// where the look may watch another folder.</summary>
    private void Heard()
    {
        if (Volatile.Read(ref deaf) == 0)
        {
            if (makesFolder)
            {
                Look();
            }
            else
            {
                IdeErrors.Observe(BackgroundWork.Run(Look));
            }
        }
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
        if (disposed)
        {
            return;
        }
        if (!makesFolder)
        {
            // Its folder may have come or gone since: watched from where it can be now, before the file is looked at.
            Arm();
        }
        FileStamp? now = FileStamp.Of(Path);
        lock (stamped)
        {
            if (looked && now == seen)
            {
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
