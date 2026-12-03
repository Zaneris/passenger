using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>A file written whole or not at all: its bytes go to a temporary file beside it, made new under a name of its
/// own (on macOS and Linux with its mode from the moment it is made, so a secret is never another user's to read), flushed
/// to disk and renamed over it, so a crash, a full disk or a write cut short leaves the file as it was and no reader finds
/// half of the new one. The file it replaces gives it first what it keeps: on macOS and Linux its owner, attributes and ACL
/// (<see cref="UnixFileMetadata"/>), one another hard link also names written in place once the temporary file holds its
/// bytes, so the link goes on naming it; on Windows its own access control list, owner and label (<see cref="WindowsFileAccess"/>).</summary>
public static partial class AtomicFile
{
    /// <summary>What a temporary file's name ends with unless its writer names its own: one left behind is a write that
    /// never finished.</summary>
    public const string Temporary = ".tmp";

    /// <summary>Why a folder takes no file, as a file made in it and deleted at once is refused; null where it takes one.</summary>
    public static Exception? Unwritable(string folder)
    {
        try
        {
            using FileStream probe = new(Path.Combine(folder, $".{Guid.NewGuid():N}{Temporary}"), FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 1, FileOptions.DeleteOnClose);
            return null;
        }
        catch (Exception refused) when (refused is UnauthorizedAccessException or IOException)
        {
            return refused;
        }
    }

    /// <summary>The file a write to a path goes to: where the path is a symbolic link (a settings or startup file kept in a
    /// dotfiles folder), the file at the end of its links (<see cref="FileLinks.End(FileSystemInfo)"/>), so the link stays
    /// one and that file takes the bytes, where a write to the link itself would put a file of its own in its place; the
    /// path itself where it is no link or not there. An <see cref="IOException"/> where its links go round.</summary>
    public static string Target(string path) => FileLinks.End(path) ?? throw FileLinks.Unending(path);

    /// <summary>Writes a file whole, the folder it goes in already there. <paramref name="mode"/> is its mode on macOS and
    /// Linux from its making (none: the system's default for a new file); Windows has none.</summary>
    public static void Write(string path, ReadOnlySpan<byte> bytes, UnixFileMode? mode = null) =>
        Write(path, bytes, mode, Temporary, Move);

    /// <summary>Writes a file whole, its temporary file's name ending with <paramref name="suffix"/> and put in the file's
    /// place by <paramref name="put"/> (given the temporary file and the file); a temporary file left by a failure is
    /// deleted, and the failure thrown.</summary>
    public static void Write(string path, ReadOnlySpan<byte> bytes, UnixFileMode? mode, string suffix, Action<string, string> put) =>
        Write(path, bytes, static (stream, bytes) => stream.Write(bytes), mode, suffix, put);

    /// <summary>Writes a file whole as its bytes are made, <paramref name="fill"/> writing them into the temporary file's
    /// stream, so a large one is never held whole; a failure of the fill's is thrown, its temporary file deleted.</summary>
    public static void Write(string path, Action<Stream> fill, UnixFileMode? mode, string suffix, Action<string, string> put) =>
        Write(path, fill, static (stream, fill) => fill(stream), mode, suffix, put);

    /// <summary>Writes a file whole as <paramref name="fill"/> makes its bytes, awaiting what it reads them from (a database's
    /// rows), so a large one is never held whole, then has <paramref name="placing"/>, told how many bytes were written, put
    /// it in the file's place by running the put it is given (<paramref name="put"/>'s way) where and within what it chooses
    /// (a command of Undo, on the window's thread). A failure or a cancel of the fill's is thrown; a temporary file not put,
    /// however that came, is deleted, the file as it was.</summary>
    public static async Task WriteAsync(string path, Func<Stream, Task> fill, UnixFileMode? mode, string suffix, Action<string, string> put,
        Func<long, Action, Task> placing)
    {
        (string full, string temporary, Replaced replaced) = Beside(path, suffix);
        bool made = false;
        try
        {
            long written;
            await using (FileStream stream = new(temporary, Options(mode, FileOptions.Asynchronous)))
            {
                made = true;
                Prepare(stream, full, temporary, replaced, mode);
                await fill(stream);
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);
                written = stream.Length;
            }
            await placing(written, () => Place(temporary, path, full, replaced, mode, put));
        }
        finally
        {
            if (made)
            {
                Delete(temporary);
            }
        }
    }

    private delegate void Filling<TState>(FileStream stream, TState state) where TState : allows ref struct;

    /// <summary>What the file a write replaces keeps, read before the write: on macOS and Linux its owner, group and names
    /// (<see cref="UnixFile"/>), on Windows its own access (<see cref="WindowsFileAccess"/>); null where nothing is there.</summary>
    private readonly record struct Replaced(UnixFile? Unix, System.Security.AccessControl.RawSecurityDescriptor? Windows);

    /// <summary>A file's full path, a temporary one of a name of its own made new beside it (one already there by a known
    /// name, a link a cloned repository holds, would take the write wherever it led), and the metadata of the file it replaces.</summary>
    private static (string Full, string Temporary, Replaced Replaced) Beside(string path, string suffix)
    {
        string full = Path.GetFullPath(path);
        Replaced replaced = OperatingSystem.IsWindows() ? new Replaced(null, WindowsFileAccess.Of(full)) : new Replaced(UnixFileMetadata.Of(full), null);
        return (full, Path.Combine(Path.GetDirectoryName(full)!, Guid.NewGuid().ToString("N") + suffix), replaced);
    }

    private static void Write<TState>(string path, TState state, Filling<TState> fill, UnixFileMode? mode, string suffix, Action<string, string> put)
        where TState : allows ref struct
    {
        (string full, string temporary, Replaced replaced) = Beside(path, suffix);
        bool made = false;
        try
        {
            using (FileStream stream = new(temporary, Options(mode, FileOptions.None)))
            {
                made = true;
                Prepare(stream, full, temporary, replaced, mode);
                fill(stream, state);
                stream.Flush(flushToDisk: true);
            }
            Place(temporary, path, full, replaced, mode, put);
        }
        catch
        {
            if (made)
            {
                Delete(temporary);
            }
            throw;
        }
    }

    /// <summary>How a temporary file is made: new, written alone, with its mode from its making on macOS and Linux.</summary>
    private static FileStreamOptions Options(UnixFileMode? mode, FileOptions options)
    {
        FileStreamOptions made = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, Options = options };
        if (mode is { } given && !OperatingSystem.IsWindows())
        {
            made.UnixCreateMode = given;
        }
        return made;
    }

    /// <summary>A temporary file just made given what the file it replaces keeps, and its mode exactly, before any byte is in.</summary>
    private static void Prepare(FileStream stream, string full, string temporary, Replaced replaced, UnixFileMode? mode)
    {
        if (replaced.Unix is { Links: 1 } kept)
        {
            UnixFileMetadata.Give(full, kept, stream.SafeFileHandle, temporary);
        }
        if (OperatingSystem.IsWindows() && replaced.Windows is { } access)
        {
            WindowsFileAccess.Give(access, temporary);
        }
        if (mode is { } exact && !OperatingSystem.IsWindows())
        {
            // The umask, an ACL given or an owner changed may have taken bits the file is to have: its mode exactly, before any byte is in.
            File.SetUnixFileMode(stream.SafeFileHandle, exact);
        }
    }

    /// <summary>Whether a write of a file goes into the file itself, as another hard link names it (macOS and Linux), where
    /// a write puts a new file in its place. Reads the disk.</summary>
    public static bool WritesInPlace(string path) => !OperatingSystem.IsWindows() && UnixFileMetadata.Of(Path.GetFullPath(path)) is { Links: > 1 };

    /// <summary>A temporary file written whole put in its file's place, or written into it where another hard link names it.</summary>
    private static void Place(string temporary, string path, string full, Replaced replaced, UnixFileMode? mode, Action<string, string> put)
    {
        if (replaced.Unix is { Links: > 1 })
        {
            InPlace(temporary, full, mode);
            Delete(temporary);
        }
        else
        {
            put(temporary, path);
        }
    }

    /// <summary>The temporary file's bytes written into the file itself, which another hard link names as well: its mode set
    /// first where it is to have another (a secret's), then its bytes, its length and the disk.</summary>
    private static void InPlace(string temporary, string path, UnixFileMode? mode)
    {
        using FileStream from = new(temporary, FileMode.Open, FileAccess.Read, FileShare.Read);
        using FileStream to = new(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        if (mode is { } exact && !OperatingSystem.IsWindows() && File.GetUnixFileMode(to.SafeFileHandle) != exact)
        {
            File.SetUnixFileMode(to.SafeFileHandle, exact);
        }
        from.CopyTo(to);
        to.SetLength(to.Position);
        to.Flush(flushToDisk: true);
    }

    /// <summary>Puts a written file in another's place. On Windows, where a move is refused while any program has the file
    /// open, it is renamed over it with POSIX semantics, which a program holding the file sharing its deletion (a scanner, an
    /// indexer) lets through, that program reading on in the file it opened; a move where the file system takes no such
    /// rename (FAT, some shares), and the move's refusal thrown where a program holds the file sharing no deletion.</summary>
    public static void Move(string temporary, string target)
    {
        if (!OperatingSystem.IsWindows() || !RenamedOver(temporary, target))
        {
            File.Move(temporary, target, overwrite: true);
        }
    }

    /// <summary>Puts a written file where no file is yet, never over one: false, the written file deleted, where one is there,
    /// however late another program made it.</summary>
    public static bool MoveNew(string temporary, string target)
    {
        try
        {
            File.Move(temporary, target, overwrite: false);
            return true;
        }
        catch (IOException) when (File.Exists(target) || new FileInfo(target).LinkTarget is not null)
        {
            Delete(temporary);
            return false;
        }
    }

    /// <summary>Renames a file over another with POSIX semantics; false, nothing changed, where it did not.</summary>
    [SupportedOSPlatform("windows")]
    private static unsafe bool RenamedOver(string temporary, string target)
    {
        using SafeFileHandle file = Kernel32.CreateFile(PathNames.Openable(Path.GetFullPath(temporary)), DeleteAccess, FileShare.ReadWrite | FileShare.Delete,
            IntPtr.Zero, FileMode.Open, 0, IntPtr.Zero);
        if (file.IsInvalid)
        {
            return false;
        }
        string name = PathNames.Openable(Path.GetFullPath(target));
        // FILE_RENAME_INFO: its flags, a root folder's handle (none), the name's length in bytes, then the name and a null.
        int named = 2 * IntPtr.Size + sizeof(uint);
        byte[] info = new byte[named + (name.Length + 1) * sizeof(char)];
        fixed (byte* start = info)
        {
            *(uint*)start = ReplaceIfExists | PosixSemantics;
            *(uint*)(start + 2 * IntPtr.Size) = (uint)(name.Length * sizeof(char));
            name.CopyTo(new Span<char>(start + named, name.Length));
            return SetFileInformationByHandle(file, RenameInfoEx, start, (uint)info.Length);
        }
    }

    /// <summary>DELETE, the access a rename takes.</summary>
    private const uint DeleteAccess = 0x00010000;

    /// <summary>FileRenameInfoEx, and its FILE_RENAME_FLAG_REPLACE_IF_EXISTS and FILE_RENAME_FLAG_POSIX_SEMANTICS.</summary>
    private const int RenameInfoEx = 22;
    private const uint ReplaceIfExists = 0x1;
    private const uint PosixSemantics = 0x2;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool SetFileInformationByHandle(SafeFileHandle file, int kind, byte* information, uint size);

    private static void Delete(string temporary)
    {
        try
        {
            File.Delete(temporary);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Held a moment (Windows): left beside the file.
        }
    }
}
