using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.WindowsForms;

/// <summary>The names in folders on Linux, read once and kept through every change after, as Linux says each one (inotify) before
/// the call that made it is done. So what it told by the time of an ask is all there was.</summary>
[DebuggerNonUserCode]
internal sealed partial class FolderWatches(Func<string, AlikeNames> read)
{
    private const int NonBlocking = 0x800, CloseOnExec = 0x80000;

    private const uint MovedFrom = 0x40, MovedTo = 0x80, Created = 0x100, Deleted = 0x200, LostSome = 0x4000, Ended = 0x8000, FoldersAlone = 0x1000000;

    /// <summary>The most folders kept, as each is a watch of the person's few.</summary>
    private const int Most = 64;

    /// <summary>The file systems of this machine's own disks and memory: ext, Btrfs, XFS, tmpfs, F2FS, ZFS, bcachefs and overlays. On
    /// one that others share, or that a program stands behind, a change made elsewhere is told to nobody here.</summary>
    private static readonly long[] TellAll = [0xEF53, 0x9123683E, 0x58465342, 0x01021994, 0xF2F52010, 0x2FC12FC1, 0xCA451A4E, 0x794C7630];

    private readonly Lock gate = new();

    private readonly int queue = Start(NonBlocking | CloseOnExec);

    private readonly Dictionary<int, AlikeNames> kept = [];

    private readonly byte[] told = new byte[16 * 1024];

    /// <summary>The name in the folder that is like this one, null for none; false where Linux doesn't say what changes there.</summary>
    public bool TryAlike(string folder, string name, out string? alike)
    {
        alike = null;
        lock (gate)
        {
            // The same number again while the path leads to the folder it did.
            int watch = queue < 0 ? -1 : Watch(queue, folder, MovedFrom | MovedTo | Created | Deleted | FoldersAlone);
            if (watch < 0)
            {
                return false;
            }
            Hear();
            if (!kept.TryGetValue(watch, out AlikeNames? names))
            {
                if (!TellsAll(folder))
                {
                    _ = Unwatch(queue, watch);
                    return false;
                }
                if (kept.Count >= Most)
                {
                    foreach (int each in kept.Keys)
                    {
                        _ = Unwatch(queue, each);
                    }
                    kept.Clear();
                }
                kept[watch] = names = read(folder);
            }
            alike = names.Alike(name);
            return true;
        }
    }

    /// <summary>Takes in what was told since the last time: in turn, so a name told of that was read already ends as it is.</summary>
    private void Hear()
    {
        const int Head = 16;
        while (Read(queue, told, (nuint)told.Length) is > 0 and nint length)
        {
            for (int at = 0; at < length;)
            {
                int watch = BitConverter.ToInt32(told, at), named = BitConverter.ToInt32(told, at + 12);
                uint what = BitConverter.ToUInt32(told, at + 4);
                string name = Encoding.UTF8.GetString(told.AsSpan(at + Head, named)).TrimEnd('\0');
                at += Head + named;
                if ((what & LostSome) != 0)
                {
                    kept.Clear();
                }
                else if ((what & Ended) != 0)
                {
                    kept.Remove(watch);
                }
                else if (kept.TryGetValue(watch, out AlikeNames? names))
                {
                    if ((what & (Created | MovedTo)) != 0)
                    {
                        names.Add(name);
                    }
                    else if ((what & (Deleted | MovedFrom)) != 0)
                    {
                        names.Remove(name);
                    }
                }
            }
        }
    }

    private static bool TellsAll(string folder)
    {
        // The kind of file system is the first of what statfs answers, all of it less than this.
        byte[] system = new byte[512];
        return StatFs(folder, system) == 0 && TellAll.Contains(BitConverter.ToInt64(system));
    }

    [LibraryImport("libc", EntryPoint = "inotify_init1")]
    private static partial int Start(int flags);

    [LibraryImport("libc", EntryPoint = "inotify_add_watch", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Watch(int queue, string folder, uint what);

    [LibraryImport("libc", EntryPoint = "inotify_rm_watch")]
    private static partial int Unwatch(int queue, int watch);

    [LibraryImport("libc", EntryPoint = "read")]
    private static partial nint Read(int file, byte[] into, nuint length);

    [LibraryImport("libc", EntryPoint = "statfs", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int StatFs(string path, byte[] answer);
}
