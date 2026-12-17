using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace Passenger.Core;

/// <summary>Whether a file or folder is a link, told one way everywhere: on Windows by the reparse point in its attributes,
/// which a listing carries with each entry (junctions and other reparse points counted with links); elsewhere by asking
/// where it leads, never by its attributes, whose read there costs a question of the directory service for each one another
/// user owns (a walk of the root-owned .NET packs took seconds on macOS). Where a link leads at the end of its links is
/// found one way too (<see cref="End(FileSystemInfo)"/>). Called on any thread.</summary>
public static class FileLinks
{
    /// <summary>How many links <see cref="End(FileSystemInfo)"/> follows before it takes them for links that go round.</summary>
    public const int MostFollowed = 40;

    /// <summary>Whether an entry a listing reached is a link.</summary>
    public static bool Is(ref FileSystemEntry entry) => OperatingSystem.IsWindows()
        ? (entry.Attributes & FileAttributes.ReparsePoint) != 0
        : entry.ToFileSystemInfo().LinkTarget is not null;

    /// <summary>Whether a file or folder is a link, whichever of the two the info was made as: false for one not there, whose
    /// attributes read as every one set.</summary>
    public static bool Is(FileSystemInfo info) => OperatingSystem.IsWindows()
        ? info.Attributes is var attributes && attributes != NotThere && (attributes & FileAttributes.ReparsePoint) != 0
        : info.LinkTarget is not null;

    /// <summary>Whether a file is there at a path once its links are followed: <see cref="File.Exists"/> says yes of a link
    /// that leads nowhere, which opens and starts as nothing.</summary>
    public static bool LeadsToFile(string path) =>
        File.Exists(path) && (new FileInfo(path) is { LinkTarget: null } || (End(path) is { } end && File.Exists(end)));

    /// <summary>The path a path leads to through its links, as <see cref="End(FileSystemInfo)"/> finds it: the path itself,
    /// as given, where it is no link.</summary>
    public static string? End(string path)
    {
        FileInfo entry = new(path);
        return entry.LinkTarget is null ? path : End(entry);
    }

    /// <summary>The path a file or folder leads to through its links, followed one at a time as the system follows them: each
    /// target from its link's folder as the disk names it, one rooted on no drive (Windows' \run) from that folder's volume.
    /// Its full name where it is no link; the last link's target where that is not there. Null where the links go round,
    /// run past <see cref="MostFollowed"/>, or name no path, which no read could open.</summary>
    public static string? End(FileSystemInfo entry)
    {
        string at = entry.FullName;
        string? target = entry.LinkTarget;
        for (int followed = 0; target is not null; followed++)
        {
            if (followed == MostFollowed)
            {
                return null;
            }
            try
            {
                at = Path.GetFullPath(target, PathNames.Canonical(Path.GetDirectoryName(at) ?? at));
            }
            catch (ArgumentException)
            {
                return null;
            }
            target = new FileInfo(at).LinkTarget;
        }
        return at;
    }

    /// <summary>What a path whose links lead nowhere (<see cref="End(FileSystemInfo)"/>) fails with, in the system's own words
    /// for links that go round.</summary>
    public static IOException Unending(string path) =>
        new($"{path}: {Marshal.GetPInvokeErrorMessage(OperatingSystem.IsWindows() ? CannotResolve : OperatingSystem.IsLinux() || OperatingSystem.IsAndroid() ? LinuxLoop : DarwinLoop)}");

    private const FileAttributes NotThere = (FileAttributes)(-1);

    /// <summary>Windows' ERROR_CANT_RESOLVE_FILENAME.</summary>
    private const int CannotResolve = 1921;

    /// <summary>ELOOP on Linux and Android.</summary>
    private const int LinuxLoop = 40;

    /// <summary>ELOOP on macOS, iOS and the BSDs.</summary>
    private const int DarwinLoop = 62;
}
