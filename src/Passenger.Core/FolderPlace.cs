using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Passenger.Core;

/// <summary>What tells a folder apart from every other, whatever it is named: its volume, its id there (an inode, a Windows
/// file id) and, on Linux, when it was made.</summary>
public readonly record struct FolderIdentity(ulong Volume, UInt128 Id, long Made)
{
    /// <summary>FILE_FLAG_BACKUP_SEMANTICS, without which a folder cannot be opened, and FILE_FLAG_OPEN_REPARSE_POINT, which
    /// opens a link itself.</summary>
    private const uint AsItIs = 0x02000000 | 0x00200000;

    /// <summary>FileIdInfo, for GetFileInformationByHandleEx.</summary>
    private const int FileIdInfo = 18;

    /// <summary>The identity of the folder at a path; null where there is none, only a link to one, or it can't be read.</summary>
    public static unsafe FolderIdentity? Of(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return UnixFileMetadata.FolderOf(path) is { } read ? new FolderIdentity(read.Volume, read.Inode, read.Made) : null;
        }
        if (!Directory.Exists(path) || FileLinks.Is(new DirectoryInfo(path)))
        {
            return null;
        }
        using SafeFileHandle handle = Kernel32.CreateFile(PathNames.Openable(path), 0, FileShare.ReadWrite | FileShare.Delete, IntPtr.Zero, FileMode.Open, AsItIs, IntPtr.Zero);
        IdInfo info = default;
        return !handle.IsInvalid && Kernel32.GetFileInformationByHandleEx(handle, FileIdInfo, &info, (uint)sizeof(IdInfo)) ? new FolderIdentity(info.Volume, new UInt128(info.High, info.Low), 0) : null;
    }

    /// <summary>FILE_ID_INFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct IdInfo
    {
        public ulong Volume;
        public ulong Low;
        public ulong High;
    }
}

/// <summary>Where a folder is once it, or one above it, was renamed: the folder and each above it as they stood
/// (<see cref="Of"/>), found again by what they are (<see cref="FolderIdentity"/>), never by a like name. One moved to
/// another folder is found only where a place it may be is given (<see cref="AmongTops"/>). Any thread; it reads the disk.</summary>
public sealed class FolderPlace
{
    /// <summary>The folder and each above it, nearest first, that could be read.</summary>
    private readonly List<(string Path, FolderIdentity Identity)> stood = [];

    private readonly string folder;

    private FolderPlace(string folder) => this.folder = folder;

    /// <summary>A folder (canonical) as it stands now: a read of it and of each above it.</summary>
    public static FolderPlace Of(string folder)
    {
        FolderPlace place = new(folder);
        for (string? at = folder; !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
        {
            if (FolderIdentity.Of(at) is { } identity)
            {
                place.stood.Add((at, identity));
            }
        }
        return place;
    }

    /// <summary>Where the folder is now that it is not where it stood, it or one above it renamed where it is: looked for among
    /// the folders beside the lowest that went; null where it is not there, or the folder still stands.</summary>
    public string? Renamed()
    {
        int kept = stood.FindIndex(each => FolderIdentity.Of(each.Path) == each.Identity);
        if (kept <= 0)
        {
            return null;
        }
        (string was, FolderIdentity went) = stood[kept - 1];
        if (!PathNames.Same(Path.GetDirectoryName(was) ?? string.Empty, stood[kept].Path))
        {
            return null;
        }
        try
        {
            return Directory.EnumerateDirectories(stood[kept].Path).FirstOrDefault(beside => FolderIdentity.Of(beside) == went) is { } now ? Below(was, now) : null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Where the folder is now that <paramref name="top"/>, it or one above it, is one of <paramref name="places"/> (a
    /// repository's worktrees), wherever each lies; null where none is.</summary>
    public string? AmongTops(string top, IEnumerable<string> places)
    {
        int at = stood.FindIndex(each => PathNames.Same(each.Path, top));
        return at >= 0 && places.FirstOrDefault(place => !PathNames.Same(place, top) && FolderIdentity.Of(place) == stood[at].Identity) is { } now ? Below(stood[at].Path, now) : null;
    }

    /// <summary>The folder under the new place of one above it, where it is there and is the one that stood.</summary>
    private string? Below(string was, string now)
    {
        string path = PathNames.Moved(folder, was, now);
        return stood is [var own, ..] && own.Path == folder && FolderIdentity.Of(path) == own.Identity ? path : null;
    }
}
