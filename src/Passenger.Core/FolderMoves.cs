namespace Passenger.Core;

/// <summary>A folder moved whole: renamed where it lies on the volume it goes to, else carried there as it is, every entry
/// (build output, hidden and system files too), each link made again as a link to where it led, each file's last write
/// time kept, and only then deleted where it was.</summary>
public static partial class FolderMoves
{
    /// <summary>How a carry lists a folder: every entry, hidden and system ones too, a folder's own entries alone.</summary>
    private static readonly EnumerationOptions Listing = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false };

    /// <summary>Moves a folder to a path not there yet: at once on one volume, else carried (<see cref="Carry"/>).</summary>
    public static void Move(string from, string to)
    {
        if (!Renamed(from, to))
        {
            Carry(from, to);
        }
    }

    /// <summary>Moves a folder to a path not there yet by renaming it, at once, where it lies on the volume it goes to: false,
    /// nothing moved, where it must be carried (<see cref="Carry"/>). A rename refused for any other reason is thrown, nothing
    /// moved: Windows refuses one while a file under the folder is open, which a copy beside it would meet again.</summary>
    public static bool Renamed(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        try
        {
            Directory.Move(from, to);
            return true;
        }
        catch (IOException refused) when (Apart(refused, from, to) && Directory.Exists(from) && !Directory.Exists(to))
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

    /// <summary>Moves a folder by copy, as from one volume to another: renamed beside itself first, which a folder a process
    /// holds a file in or works in refuses with nothing changed, then copied whole, then deleted. A copy or delete refused
    /// puts the folder back as it was and throws, naming the folder by its own path: nothing is lost unless all of it moved.</summary>
    public static void Carry(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        string beside = Path.Join(Path.GetDirectoryName(from), $".{Path.GetFileName(from)}.{Guid.NewGuid():N}");
        Directory.Move(from, beside);
        try
        {
            Copy(beside, to, there: false);
            Directory.Delete(beside, recursive: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw PutBack(beside, from, to, error);
        }
    }

    /// <summary>A folder renamed beside itself to be moved put back where it was, once a copy or delete was refused: what
    /// the delete took copied back from the copy made, then the copy deleted. The refusal to throw, naming the folder by
    /// its own path, or, where it could not be put back, where its files are.</summary>
    private static IOException PutBack(string beside, string from, string copy, Exception refused)
    {
        string why = refused.Message.Replace(PathNames.Canonical(beside), from, StringComparison.Ordinal).Replace(beside, from, StringComparison.Ordinal);
        try
        {
            if (Directory.Exists(copy))
            {
                Copy(copy, beside, there: true);
            }
            Directory.Move(beside, from);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new FolderNotCarriedException(NotPutBack(why, SystemFailures.Of(error), beside, copy), refused);
        }
        try
        {
            if (Directory.Exists(copy))
            {
                Directory.Delete(copy, recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new FolderNotCarriedException(CopyLeft(why, copy, SystemFailures.Of(error)), refused);
        }
        return new IOException(why, refused);
    }

    /// <summary>Copies a folder's entries into another, a link as a link to the same place and a file with its last write
    /// time; with <paramref name="there"/>, only those the other no longer has.</summary>
    private static void Copy(string from, string to, bool there)
    {
        Directory.CreateDirectory(to);
        foreach (FileSystemInfo entry in new DirectoryInfo(from).EnumerateFileSystemInfos("*", Listing))
        {
            string into = Path.Join(to, entry.Name);
            if (entry.LinkTarget is { } target)
            {
                if (there && Exists(into))
                {
                    continue;
                }
                if (entry is DirectoryInfo)
                {
                    Directory.CreateSymbolicLink(into, target);
                }
                else
                {
                    File.CreateSymbolicLink(into, target);
                }
            }
            else if (entry is DirectoryInfo)
            {
                Copy(entry.FullName, into, there);
            }
            else if (!(there && Exists(into)))
            {
                File.Copy(entry.FullName, into);
                File.SetLastWriteTimeUtc(into, entry.LastWriteTimeUtc);
            }
        }
    }

    /// <summary>Whether an entry is there, a link to nothing too.</summary>
    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || new FileInfo(path).LinkTarget is not null;
}

/// <summary>A folder's move to another volume refused partway, said with where its files were left.</summary>
public sealed class FolderNotCarriedException(Words why, Exception refused) : IOException(why.English, refused), IWordedFailure
{
    public Words Why { get; } = why;
}
