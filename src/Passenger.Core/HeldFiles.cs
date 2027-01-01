using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>The files a database engine inside this process has open. On macOS and Linux an engine's lock on a file is the whole process's, and
/// closing any handle on that file drops it, whoever opened it: another program then writes in the middle of a transaction. So what reads a
/// file that may be one opens it here, and a handle on one is closed only once its last connection is, taken again meanwhile by the next to read it.</summary>
public static class HeldFiles
{
    /// <summary>A database's file and those SQLite keeps beside it, whose locks may be on one of them instead.</summary>
    private static readonly string[] Parts = [string.Empty, "-wal", "-shm", "-journal"];

    private static readonly Lock Changing = new();
    private static readonly Dictionary<string, Held> All = new(PathNames.Comparer);

    /// <summary>How many files are held: none most of the time, when a file's canonical path isn't asked of the disk.</summary>
    private static volatile int holding;

    /// <summary>A file by its connections and readers; the handles on it that wait to be closed until it has neither.</summary>
    private sealed class Held
    {
        public int Connections { get; set; }

        public int Readers { get; set; }

        public List<Kept> Waiting { get; } = [];
    }

    /// <summary>A handle kept open, and the file it is on, by what tells that apart from one put in its place; null where that isn't known, and it is never
    /// taken again.</summary>
    private sealed record Kept(SafeFileHandle Handle, (ulong Volume, ulong Inode, long Made)? File)
    {
        /// <summary>Whether somebody reads through it now.</summary>
        public bool IsTaken { get; set; }
    }

    /// <summary>Says that a connection is about to open a database's file, until what is given back is disposed, once the connection is closed.</summary>
    public static IDisposable Hold(string file)
    {
        string whole = PathNames.Canonical(file);
        string[] paths = OperatingSystem.IsWindows() ? [] : [.. Parts.Select(part => whole + part)];
        lock (Changing)
        {
            foreach (string path in paths)
            {
                if (!All.TryGetValue(path, out Held? held))
                {
                    All[path] = held = new Held();
                }
                held.Connections++;
            }
            holding = All.Count;
        }
        return new Connection(paths);
    }

    /// <summary>A file opened to be read, sharing writes and deletes.</summary>
    /// <exception cref="IOException">It can't be opened, as <see cref="File.OpenHandle"/> says.</exception>
    public static Reading Open(string path)
    {
        if (holding > 0 && PathNames.Canonical(path) is var whole)
        {
            lock (Changing)
            {
                if (All.TryGetValue(whole, out Held? held) && Taken(held, whole) is { } kept)
                {
                    held.Readers++;
                    kept.IsTaken = true;
                    return new Reading(path, kept.Handle, () => Left(held, kept));
                }
            }
        }
        return new Reading(path, File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), null);
    }

    /// <summary>The same as a stream.</summary>
    public static Stream OpenRead(string path) => OperatingSystem.IsWindows()
        ? new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0) : new ReadingStream(Open(path));

    /// <summary>Copies a file as <see cref="File.Copy(string, string, bool)"/> does, one that is held by what it holds and its rights.</summary>
    public static void Copy(string from, string to, bool overwrite = false)
    {
        if (!IsHeld(from))
        {
            File.Copy(from, to, overwrite);
            return;
        }
        using Stream reads = OpenRead(from);
        using FileStream writes = new(to, overwrite ? FileMode.Create : FileMode.CreateNew, FileAccess.Write);
        reads.CopyTo(writes);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(writes.SafeFileHandle, File.GetUnixFileMode(from));
        }
    }

    /// <summary>Whether a connection of this process has a file open.</summary>
    public static bool IsHeld(string path)
    {
        if (holding == 0)
        {
            return false;
        }
        string whole = PathNames.Canonical(path);
        lock (Changing)
        {
            return All.ContainsKey(whole);
        }
    }

    /// <summary>A handle on a held file nobody reads through: one kept that is on the very file there now, else another; null where it can't be opened.</summary>
    private static Kept? Taken(Held held, string path)
    {
        (ulong, ulong, long)? file = UnixFileMetadata.FileOf(path);
        if (file is not null && held.Waiting.Find(each => !each.IsTaken && each.File == file) is { } kept)
        {
            return kept;
        }
        if (Unlocked(path) is not { } handle)
        {
            return null;
        }
        // Another put in its place meanwhile may be the one opened, or not.
        Kept opened = new(handle, UnixFileMetadata.FileOf(path) == file ? file : null);
        held.Waiting.Add(opened);
        return opened;
    }

    /// <summary>How many handles are kept open on a held file.</summary>
    internal static int HandlesOn(string path)
    {
        lock (Changing)
        {
            return All.TryGetValue(PathNames.Canonical(path), out Held? held) ? held.Waiting.Count : 0;
        }
    }

    /// <summary>Opened by the system's own call: .NET locks what it opens, which on macOS fails while the engine writes, and then closes it. Null where it
    /// can't be, no handle on it having been closed.</summary>
    private static unsafe SafeFileHandle? Unlocked(string path)
    {
        fixed (byte* name = System.Text.Encoding.UTF8.GetBytes(path + '\0'))
        {
            return Libc.Open(name, Libc.ReadOnly | Libc.ClosedOnExec) is >= 0 and int opened ? new SafeFileHandle(opened, ownsHandle: true) : null;
        }
    }

    /// <summary>A reader is done with a handle that is kept.</summary>
    private static void Left(Held held, Kept kept)
    {
        lock (Changing)
        {
            kept.IsTaken = false;
            held.Readers--;
            LetGo();
        }
    }

    private static void Close(string path, SafeFileHandle handle)
    {
        lock (Changing)
        {
            if (holding > 0 && All.TryGetValue(PathNames.Canonical(path), out Held? since))
            {
                // Opened before the connection: .NET's own lock on it would be in the engine's way.
                _ = Libc.Lock(handle, Libc.Unlocks);
                since.Waiting.Add(new Kept(handle, null));
                return;
            }
        }
        handle.Dispose();
    }

    /// <summary>Closes what waited for the files that have neither a connection nor a reader any more.</summary>
    private static void LetGo()
    {
        foreach ((string path, Held held) in All.Where(each => each.Value is { Connections: 0, Readers: 0 }).ToList())
        {
            held.Waiting.ForEach(each => each.Handle.Dispose());
            All.Remove(path);
        }
        holding = All.Count;
    }

    private sealed class Connection(string[] paths) : IDisposable
    {
        private bool isOver;

        public void Dispose()
        {
            lock (Changing)
            {
                foreach (string path in isOver ? [] : paths)
                {
                    All[path].Connections--;
                }
                isOver = true;
                LetGo();
            }
        }
    }

    /// <summary>A file open to be read, its handle never to be disposed by itself.</summary>
    public sealed class Reading : IDisposable
    {
        private readonly string path;
        private readonly Action? leaves;
        private bool isOver;

        /// <param name="leaves">What is done with a kept handle in place of closing it.</param>
        internal Reading(string path, SafeFileHandle handle, Action? leaves)
        {
            (this.path, Handle, this.leaves) = (path, handle, leaves);
        }

        public SafeFileHandle Handle { get; }

        public void Dispose()
        {
            if (isOver)
            {
                return;
            }
            isOver = true;
            if (leaves is null)
            {
                Close(path, Handle);
            }
            else
            {
                leaves();
            }
        }
    }

    /// <summary>Begins at the file's start: every read names its own place, and none moves the handle's, which the next reader would take up from.</summary>
    private sealed class ReadingStream(Reading reading) : FileStream(new SafeFileHandle(reading.Handle.DangerousGetHandle(), ownsHandle: false), FileAccess.Read, bufferSize: 0)
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                reading.Dispose();
            }
        }
    }
}
