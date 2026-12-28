using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace Passenger.Core;

/// <summary>The volumes whose files another machine holds behind a path of this one's: a drive mapped to a share on Windows, a
/// share mounted on macOS and Linux. Each is told from what the system keeps of its volumes, never by asking the volume
/// itself, whose host may be away; and kept for a moment, so a file's open costs a lookup and one mapped or mounted since is
/// known at once to a person.</summary>
public static partial class RemoteVolumes
{
    private static readonly TimeSpan Kept = TimeSpan.FromSeconds(1);

    /// <summary>The file systems Linux keeps on another machine, or reaches one through.</summary>
    private static readonly HashSet<string> Remote = new(StringComparer.Ordinal)
    {
        "nfs", "nfs4", "cifs", "smb3", "smbfs", "ncpfs", "afs", "coda", "ceph", "9p", "autofs", "fuse.sshfs", "fuse.rclone", "fuse.davfs2", "fuse.glusterfs",
        "fuse.s3fs", "fuse.curlftpfs", "fuse.gvfsd-fuse",
    };

    /// <summary>Each drive's letter, when it was asked about and the share it is mapped to, null for none.</summary>
    private static readonly ConcurrentDictionary<char, (long At, string? Share)> Drives = new();

    /// <summary>The mounts as last read, the longest path first, each with whether another machine holds it.</summary>
    private static Read? mounts;

    /// <summary>The room the mounts were last read into, kept for the next read, as each read of Git's state asks for them;
    /// null while one is read into it.</summary>
    private static byte[]? room;

    private sealed record Read(long At, IReadOnlyList<(string Point, bool IsRemote)> Points);

    /// <summary>A folder of this machine's taken for a volume of another's, for a test; null for none.</summary>
    public static string? StandIn { get; set; }

    /// <summary>What a person knows the volume of another machine's a path lies on by: a mapped drive with its share
    /// (Z: (\\server\code)), a mount's folder (/Volumes/code). Null for a path on this machine's own.</summary>
    public static string? Of(string path)
    {
        if (StandIn is { } standIn && PathNames.Within(path, standIn))
        {
            return standIn;
        }
        if (OperatingSystem.IsWindows())
        {
            return path is [var letter, ':', ..] && char.IsAsciiLetter(letter) && ShareOf(char.ToUpperInvariant(letter)) is { } share ? $"{char.ToUpperInvariant(letter)}: ({share})" : null;
        }
        return path is ['/', ..] && Mounts().FirstOrDefault(m => PathNames.Within(path, m.Point)) is { IsRemote: true } mount ? mount.Point : null;
    }

    /// <summary>The top folder of the volume of another machine's a path lies on: a share's (\\server\code), a mapped drive's or
    /// a mount's. Null for a path on this machine's own.</summary>
    public static string? RootOf(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Of(path);
        }
        if (Of(path) is not null)
        {
            return StandIn is { } standIn && PathNames.Within(path, standIn) ? standIn : Path.GetPathRoot(path);
        }
        // \\?\ and \\.\ begin this machine's own paths and devices, but for \\?\UNC\.
        return path is ['\\', '\\', not ('?' or '.'), ..] || path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? Path.GetPathRoot(path) : null;
    }

    /// <summary>Whether another machine's volume is mounted at a folder now, asked of the system anew.</summary>
    public static bool IsMounted(string folder)
    {
        Volatile.Write(ref mounts, null);
        return Of(folder) is not null;
    }

    [SupportedOSPlatform("windows")]
    private static string? ShareOf(char letter)
    {
        if (!Drives.TryGetValue(letter, out (long At, string? Share) drive) || Stopwatch.GetElapsedTime(drive.At) > Kept)
        {
            drive = (Stopwatch.GetTimestamp(), MappedTo(Kernel32.DosDevice($"{letter}:"), letter, ShareOf));
            Drives[letter] = drive;
        }
        return drive.Share;
    }

    /// <summary>The share a drive's device names: a redirector's gives it after the drive's own mark
    /// (\Device\LanmanRedirector\;Z:0000000000012345\server\code), a substituted one's after \??\UNC. Null for a disk's, and
    /// for no drive; one substituted for a folder of another drive is on the share <paramref name="other"/> says that one is.</summary>
    internal static string? MappedTo(string? device, char letter, Func<char, string?> other)
    {
        const string unc = @"\??\UNC\";
        if (device is null)
        {
            return null;
        }
        if (device.StartsWith(unc, StringComparison.OrdinalIgnoreCase))
        {
            return Named(device[unc.Length..]);
        }
        if (device is ['\\', '?', '?', '\\', var under, ':', ..] && char.ToUpperInvariant(under) != letter)
        {
            return other(char.ToUpperInvariant(under));
        }
        int mark = device.IndexOf($@"\;{letter}:", StringComparison.OrdinalIgnoreCase);
        return mark < 0 ? null : device.IndexOf('\\', mark + 1) is int share and > 0 ? Named(device[(share + 1)..]) : string.Empty;

        // The host and the share, no folder below it.
        static string Named(string rest) => @"\\" + string.Join('\\', rest.Split('\\').Take(2));
    }

    private static IReadOnlyList<(string Point, bool IsRemote)> Mounts()
    {
        if (Volatile.Read(ref mounts) is { } read && Stopwatch.GetElapsedTime(read.At) <= Kept)
        {
            return read.Points;
        }
        List<(string Point, bool IsRemote)> found = [.. OperatingSystem.IsMacOS() ? OfMacOS() : OfLinux()];
        found.Sort((a, b) => b.Point.Length.CompareTo(a.Point.Length));
        Volatile.Write(ref mounts, new Read(Stopwatch.GetTimestamp(), found));
        return found;
    }

    /// <summary>The room kept, or more where <paramref name="size"/> is.</summary>
    private static byte[] Room(int size) => Interlocked.Exchange(ref room, null) is { } kept && kept.Length >= size ? kept : new byte[size];

    /// <summary>The mounts Linux lists, none where the list can't be read.</summary>
    private static IReadOnlyList<(string Point, bool IsRemote)> OfLinux()
    {
        byte[] text = Room(16 * 1024);
        try
        {
            using FileStream mountInfo = new("/proc/self/mountinfo", FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize: 0);
            int filled = 0;
            while (mountInfo.Read(text, filled, text.Length - filled) is int read and > 0)
            {
                filled += read;
                if (filled == text.Length)
                {
                    Array.Resize(ref text, 2 * text.Length);
                }
            }
            return OfLinux(text.AsSpan(0, filled));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return [];
        }
        finally
        {
            Volatile.Write(ref room, text);
        }
    }

    /// <summary>The mounts /proc/self/mountinfo lists, a line each: the fifth word its folder, the one after the lone dash its
    /// file system, a space or a tab in a name written in octal.</summary>
    internal static IReadOnlyList<(string Point, bool IsRemote)> OfLinux(ReadOnlySpan<byte> text)
    {
        List<(string Point, bool IsRemote)> found = [];
        foreach (Range line in text.Split((byte)'\n'))
        {
            ReadOnlySpan<byte> words = text[line];
            int dash = words.IndexOf(" - "u8);
            if (dash < 0 || Word(words[..dash], 4) is not { Length: > 0 } folder)
            {
                continue;
            }
            string point = Encoding.UTF8.GetString(folder);
            if (point.Contains('\\', StringComparison.Ordinal))
            {
                point = point.Replace(@"\040", " ", StringComparison.Ordinal).Replace(@"\011", "\t", StringComparison.Ordinal)
                    .Replace(@"\012", "\n", StringComparison.Ordinal).Replace(@"\134", @"\", StringComparison.Ordinal);
            }
            found.Add((point, Remote.Contains(Encoding.UTF8.GetString(Word(words[(dash + 3)..], 0)))));
        }
        return found;

        // The word at a place among those a space parts, empty where there are fewer.
        static ReadOnlySpan<byte> Word(ReadOnlySpan<byte> words, int at)
        {
            foreach (Range word in words.Split((byte)' '))
            {
                if (at-- == 0)
                {
                    return words[word];
                }
            }
            return default;
        }
    }

    /// <summary>macOS's struct statfs with 64-bit inodes: its size, where its flags are and where its folder's path is.</summary>
    private const int StatSize = 2168, FlagsAt = 64, PointAt = 88, PointSize = 1024;

    /// <summary>getfsstat's word to answer from what the kernel holds, asking no file system.</summary>
    private const int NoWait = 2;

    /// <summary>The flag of a mount this machine's own file system holds (MNT_LOCAL).</summary>
    private const uint Local = 0x1000;

    private static List<(string Point, bool IsRemote)> OfMacOS()
    {
        List<(string Point, bool IsRemote)> found = [];
        int count = Mounted(null, 0);
        // Room for one mounted between the two questions.
        int size = (Math.Max(count, 0) + 4) * StatSize;
        byte[] answer = Room(size);
        try
        {
            count = Mounted(answer, size);
            for (int i = 0; i < count; i++)
            {
                ReadOnlySpan<byte> one = answer.AsSpan(i * StatSize, StatSize);
                ReadOnlySpan<byte> point = one.Slice(PointAt, PointSize);
                found.Add((Encoding.UTF8.GetString(point[..Math.Max(0, point.IndexOf((byte)0))]), (MemoryMarshal.Read<uint>(one[FlagsAt..]) & Local) == 0));
            }
        }
        finally
        {
            Volatile.Write(ref room, answer);
        }
        return found;
    }

    private static int Mounted(byte[]? into, int size) =>
        RuntimeInformation.ProcessArchitecture == Architecture.X64 ? GetFsStatX64(into, size, NoWait) : GetFsStat(into, size, NoWait);

    [LibraryImport("libc", EntryPoint = "getfsstat")]
    private static partial int GetFsStat([Out] byte[]? into, int size, int flags);

    [LibraryImport("libc", EntryPoint = "getfsstat$INODE64")]
    private static partial int GetFsStatX64([Out] byte[]? into, int size, int flags);
}
