using System.Runtime.InteropServices;

namespace Passenger.Core;

/// <summary>A folder's names as the C library lists them, no link among them followed: .NET's own listing asks of every link
/// whether it leads to a folder, which reaches what it leads to.</summary>
public static partial class Libc
{
    /// <summary>readdir's kinds of a name (d_type): not told by the file system, a folder, a link.</summary>
    private const byte KindUntold = 0, KindFolder = 4, KindLink = 10;

    /// <summary>Where an entry says its kind and begins its name: macOS's after a 64-bit number, a place and two lengths,
    /// Linux's after a number, a place and one length.</summary>
    private static readonly int KindAt = OperatingSystem.IsMacOS() ? 20 : 18, NameAt = OperatingSystem.IsMacOS() ? 21 : 19;

    /// <summary>The longest target a link is read with, Linux's PATH_MAX and above macOS's.</summary>
    private const int LongestTarget = 4096;

    /// <summary>The folders and links in a folder, added to the lists given, each by its whole path and a link with the
    /// target written in it, which is not asked of; every name in the bytes the disk keeps, as one that is no UTF-8 is a
    /// name too. A name the file system tells no kind of is a folder where it is no link. Nothing for a folder that can't
    /// be opened.</summary>
    public static unsafe void FoldersAndLinks(byte[] folder, List<byte[]> folders, List<(byte[] Path, byte[] Target)> links)
    {
        nint listing;
        fixed (byte* path = (byte[])[.. folder, 0])
        {
            listing = Mac64 ? OpenFolderMac64(path) : OpenFolder(path);
        }
        if (listing == 0)
        {
            return;
        }
        try
        {
            byte* target = stackalloc byte[LongestTarget];
            while ((Mac64 ? NextNameMac64(listing) : NextName(listing)) is var entry && entry != null)
            {
                byte kind = entry[KindAt];
                byte* name = entry + NameAt;
                ReadOnlySpan<byte> named = MemoryMarshal.CreateReadOnlySpanFromNullTerminated(name);
                if (kind is not (KindUntold or KindFolder or KindLink) || named.SequenceEqual("."u8) || named.SequenceEqual(".."u8))
                {
                    continue;
                }
                byte[] whole = folder is [.., (byte)'/'] ? [.. folder, .. named] : [.. folder, (byte)'/', .. named];
                nint length = kind == KindFolder ? -1 : TargetOf(DescriptorOf(listing), name, target, LongestTarget);
                if (length >= 0)
                {
                    links.Add((whole, new ReadOnlySpan<byte>(target, (int)length).ToArray()));
                }
                else if (kind != KindLink)
                {
                    folders.Add(whole);
                }
            }
        }
        finally
        {
            _ = CloseFolder(listing);
        }
    }

    /// <summary>The target written in a link, neither it nor the path turned into text; null for what is no link, is not there or
    /// can't be read.</summary>
    public static unsafe byte[]? TargetOf(byte[] path)
    {
        byte* target = stackalloc byte[LongestTarget];
        fixed (byte* named = (byte[])[.. path, 0])
        {
            return ReadLink(named, target, LongestTarget) is >= 0 and var length ? new ReadOnlySpan<byte>(target, (int)length).ToArray() : null;
        }
    }

    /// <summary>Whether the C library is macOS's on x64, whose listing with 64-bit numbers has names of its own.</summary>
    private static bool Mac64 => OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.X64;

    [LibraryImport("libc", EntryPoint = "opendir", SetLastError = true)]
    private static unsafe partial nint OpenFolder(byte* path);

    [LibraryImport("libc", EntryPoint = "opendir$INODE64", SetLastError = true)]
    private static unsafe partial nint OpenFolderMac64(byte* path);

    [LibraryImport("libc", EntryPoint = "readdir")]
    private static unsafe partial byte* NextName(nint listing);

    [LibraryImport("libc", EntryPoint = "readdir$INODE64")]
    private static unsafe partial byte* NextNameMac64(nint listing);

    [LibraryImport("libc", EntryPoint = "dirfd")]
    private static partial int DescriptorOf(nint listing);

    [LibraryImport("libc", EntryPoint = "readlinkat")]
    private static unsafe partial nint TargetOf(int folder, byte* name, byte* target, nuint size);

    [LibraryImport("libc", EntryPoint = "readlink")]
    private static unsafe partial nint ReadLink(byte* path, byte* target, nuint size);

    [LibraryImport("libc", EntryPoint = "closedir")]
    private static partial int CloseFolder(nint listing);
}
