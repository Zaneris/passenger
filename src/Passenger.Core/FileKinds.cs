namespace Passenger.Core;

/// <summary>What a path names: a regular file, a folder, or one of what only looks like a file and may never end being
/// read (a FIFO's open waits for a writer, a terminal's read for a key).</summary>
public enum FileKind
{
    File,
    Folder,
    Fifo,
    Device,
    Socket,
    Other,
}

/// <summary>What a path names on macOS or Linux, read from its status, links followed, without opening it; and what a file's
/// first bytes say it is.</summary>
public static class FileKinds
{
    /// <summary>What <paramref name="path"/> names; null where nothing is there, on Windows (where opening a pipe or a
    /// device never waits, and its stream cannot seek), and on a Linux whose C library has no statx.</summary>
    public static FileKind? Of(string path) => UnixFileMetadata.TypeOf(path) switch
    {
        null => null,
        0x8000 => FileKind.File,
        0x4000 => FileKind.Folder,
        0x1000 => FileKind.Fifo,
        0x2000 or 0x6000 => FileKind.Device,
        0xC000 => FileKind.Socket,
        _ => FileKind.Other,
    };

    /// <summary>Whether a file begins with these bytes; false for one that is not there or cannot be read, and for what only
    /// looks like a file, which is never opened. Asks the disk.</summary>
    public static bool Begins(string file, ReadOnlySpan<byte> with)
    {
        if (Of(file) is not (null or FileKind.File))
        {
            return false;
        }
        try
        {
            using FileStream stream = new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> start = stackalloc byte[with.Length];
            return stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false) == start.Length && start.SequenceEqual(with);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
