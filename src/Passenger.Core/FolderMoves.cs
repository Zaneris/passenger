namespace Passenger.Core;

/// <summary>A folder moved whole, or a file or a link alone: renamed where it lies on the volume it goes to, else carried
/// there as it is, every entry (build output, hidden and system files too), each link made again as a link to where it led,
/// each file's and folder's permissions and last write time kept, and only then deleted where it was.</summary>
public static partial class FolderMoves
{
    /// <summary>How a carry lists a folder: every entry, hidden and system ones too, a folder's own entries alone.</summary>
    private static readonly EnumerationOptions Listing = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };

    /// <summary>Moves a folder, a file or a link itself to a path not there yet: at once on one volume, else carried (<see
    /// cref="Carry"/>).</summary>
    public static void Move(string from, string to)
    {
        if (!Renamed(from, to))
        {
            Carry(from, to);
        }
    }

    /// <summary>Moves a folder (a file or a link too) to a path not there yet by renaming it, at once, where it lies on the
    /// volume it goes to: false, nothing moved, where it must be carried (<see cref="Carry"/>). A rename refused for any other
    /// reason is thrown, nothing moved: Windows refuses one while a file under the folder is open, which a copy beside it
    /// would meet again.</summary>
    public static bool Renamed(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        try
        {
            Directory.Move(from, to);
            return true;
        }
        catch (IOException refused) when (Apart(refused, from, to) && Exists(from) && !Exists(to))
        {
            // A rename moves nothing when it fails, so the folder is carried, as it must be from one volume to another.
            return false;
        }
    }

    /// <summary>Whether a rename was refused for its two ends lying on different volumes: Windows' ERROR_NOT_SAME_DEVICE or
    /// two drives' roots, EXDEV elsewhere. Directory.Move throws an access denied as an IOException too, so the
    /// exception's type alone does not tell.</summary>
    private static bool Apart(IOException refused, string from, string to) => OperatingSystem.IsWindows()
        ? refused.HResult == NotSameDevice || !PathNames.Same(Path.GetPathRoot(Path.GetFullPath(from))!, Path.GetPathRoot(Path.GetFullPath(to))!)
        : refused.HResult == CrossDevice;

    /// <summary>Windows' ERROR_NOT_SAME_DEVICE as an IOException's HResult.</summary>
    private const int NotSameDevice = unchecked((int)0x80070011);

    /// <summary>EXDEV, an IOException's HResult on macOS and Linux alike.</summary>
    private const int CrossDevice = 18;

    /// <summary>Moves a folder, a file or a link by copy, as from one volume to another: renamed beside itself first, which a
    /// folder a process holds a file in or works in refuses with nothing changed, then copied whole, then deleted. A copy or
    /// delete refused puts it back as it was and throws, naming it by its own path: nothing is lost unless all of it moved.
    /// Stopped while it copies, it is put back as it was too, and an OperationCanceledException says so.</summary>
    public static void Carry(string from, string to, CancellationToken stop = default)
    {
        if (Exists(to))
        {
            throw new DiskRefusedException(SystemFailures.Exists(Words.Verbatim(to)));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        string beside = Path.Join(Path.GetDirectoryName(from), $".{Path.GetFileName(from)}.{Guid.NewGuid():N}");
        Directory.Move(from, beside);
        List<Kept> folders = [];
        try
        {
            Copy(Entry(beside), to, there: false, folders, stop);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // Stopped, it is back as it was unless putting it back was refused too.
            IOException back = PutBack(beside, from, to, error);
            throw error is OperationCanceledException && back is not FolderNotCarriedException ? error : back;
        }
        try
        {
            Delete(beside);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw PutBack(beside, from, to, error);
        }
        Give(folders);
    }

    /// <summary>A folder renamed beside itself to be moved put back where it was, once a copy or delete was refused: what
    /// the delete took copied back from the copy made, then the copy deleted. The refusal to throw, naming the folder by
    /// its own path, or, where it could not be put back, where its files are.</summary>
    private static IOException PutBack(string beside, string from, string copy, Exception refused)
    {
        string why = refused.Message.Replace(PathNames.Canonical(beside), from, StringComparison.Ordinal).Replace(beside, from, StringComparison.Ordinal);
        try
        {
            if (Exists(copy))
            {
                Copy(Entry(copy), beside, there: true, []);
            }
            Directory.Move(beside, from);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new FolderNotCarriedException(NotPutBack(why, SystemFailures.Of(error), beside, copy), refused);
        }
        try
        {
            if (Exists(copy))
            {
                Delete(copy);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new FolderNotCarriedException(CopyLeft(why, copy, SystemFailures.Of(error)), refused);
        }
        return new IOException(why, refused);
    }

    /// <summary>Copies an entry to a path, a link as a link to the same place, a file with its permissions and last write time
    /// and a folder with every entry, what it keeps added to <paramref name="folders"/>; with <paramref name="there"/>, only
    /// those not at the path any longer; <paramref name="stop"/> heard before each entry.</summary>
    private static void Copy(FileSystemInfo entry, string to, bool there, List<Kept> folders, CancellationToken stop = default)
    {
        stop.ThrowIfCancellationRequested();
        if (entry is DirectoryInfo folder && folder.LinkTarget is null)
        {
            Make(folder, to, folders);
            foreach (FileSystemInfo inside in folder.EnumerateFileSystemInfos("*", Listing))
            {
                Copy(inside, Path.Join(to, inside.Name), there, folders, stop);
            }
            return;
        }
        if (there && Exists(to))
        {
            return;
        }
        if (entry.LinkTarget is not { } target)
        {
            HeldFiles.Copy(entry.FullName, to);
            File.SetLastWriteTimeUtc(to, LastWritten(entry));
        }
        else if (entry is DirectoryInfo)
        {
            Directory.CreateSymbolicLink(to, target);
        }
        else
        {
            File.CreateSymbolicLink(to, target);
        }
    }

    /// <summary>When an entry was last written, read from the entry itself: Windows lists a folder from an index that NTFS
    /// brings up to date only later, which gives a folder just written in, or a file written through another hard link, an
    /// earlier time.</summary>
    private static DateTime LastWritten(FileSystemInfo entry)
    {
        entry.Refresh();
        return entry.LastWriteTimeUtc;
    }

    /// <summary>What a folder's copy is given once the folder carried is gone: its last write time, which each entry copied
    /// into it moves, and its permissions, which may let no entry be copied into it, or deleted from it again.</summary>
    private readonly record struct Kept(string Folder, DateTime Written, UnixFileMode? Mode);

    /// <summary>A folder's copy made, open to no one its own is closed to, and to its owner until it has its entries.</summary>
    private static void Make(DirectoryInfo folder, string to, List<Kept> folders)
    {
        const UnixFileMode Owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(to);
            folders.Add(new Kept(to, LastWritten(folder), null));
            return;
        }
        Directory.CreateDirectory(to, folder.UnixFileMode | Owner);
        folders.Add(new Kept(to, LastWritten(folder), folder.UnixFileMode));
    }

    /// <summary>Gives each folder carried what it keeps, the innermost first, as a folder's permissions may shut off those
    /// inside it. A volume that holds no permissions (FAT) refuses them, which leaves the folder there all the same.</summary>
    private static void Give(List<Kept> folders)
    {
        for (int i = folders.Count - 1; i >= 0; i--)
        {
            (string folder, DateTime written, UnixFileMode? mode) = folders[i];
            try
            {
                Directory.SetLastWriteTimeUtc(folder, written);
                if (mode is { } exact && !OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(folder, exact);
                }
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                PassengerLog.Write($"{folder} was carried without its permissions or time: {refused.Message}");
            }
        }
    }

    /// <summary>An entry as what it is: a folder, or a link to one, else a file or a link to one or to nothing.</summary>
    private static FileSystemInfo Entry(string path) => Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);

    /// <summary>Deletes an entry, a folder with all it holds, a link alone.</summary>
    private static void Delete(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
        else
        {
            File.Delete(path);
        }
    }

    /// <summary>Whether an entry is there, a link to nothing too.</summary>
    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;
}

/// <summary>A move to another volume refused partway, said with where the files were left.</summary>
public sealed class FolderNotCarriedException(Words why, Exception refused) : IOException(why.English, refused), IWordedFailure
{
    public Words Why { get; } = why;
}
