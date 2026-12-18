using System.Collections.Concurrent;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>What Find in Files keeps of a file's bytes between searches, so a file that cannot hold a query's run is passed
/// over unread (<see cref="MatchFilter.MayHold"/>): whether they are binary (<see cref="FileText.LooksBinary"/>), which no
/// query matches; whether they are UTF-8 as <see cref="MatchFilter.MayMatch"/> reads them (after a UTF-8 BOM, or with none
/// and every byte UTF-8); and a set of <see cref="Bits"/> bits, one for each hash of three bytes in a row, an ASCII
/// letter's taken in lower case. A run of three bytes or more whose every three are not all set is in none of the file's
/// bytes, in either case; a set bit may stand for another three, so a file it lets through is read.</summary>
public sealed class FileSummary
{
    /// <summary>The bits in a summary: 512 bytes a file.</summary>
    public const int Bits = 4096;

    /// <summary>What a summary holds, in bytes: its bits.</summary>
    public const int Size = Bits / 8;

    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    private const int KelvinSign = 0xE284AA;

    private readonly ulong[] bits;

    private FileSummary(ulong[] bits, bool binary, bool utf8, bool kelvin)
    {
        this.bits = bits;
        Binary = binary;
        Utf8 = utf8;
        Kelvin = kelvin;
    }

    /// <summary>Whether the bytes are binary, as every reader of the folder's files takes them (<see cref="FileText.LooksBinary"/>):
    /// Find in Files reads none of them as text, so a file whose summary says so is passed over whatever the query.</summary>
    public bool Binary { get; }

    /// <summary>Whether a run missing from the bytes means the file holds no match: false for UTF-16, UTF-32 and 8-bit
    /// text, which <see cref="MatchFilter.MayMatch"/> always reads.</summary>
    public bool Utf8 { get; }

    /// <summary>Whether the bytes hold a Kelvin sign's UTF-8, which a regex ignoring case takes for a k.</summary>
    public bool Kelvin { get; }

    /// <summary>The summary of a file's bytes.</summary>
    public static FileSummary Of(ReadOnlySpan<byte> file)
    {
        if (FileText.LooksBinary(file))
        {
            return new FileSummary(new ulong[Bits / 64], binary: true, utf8: false, kelvin: false);
        }
        bool utf8 = file.StartsWith(Utf8Bom) || (FileText.Bom(file) is null && System.Text.Unicode.Utf8.IsValid(file));
        ulong[] bits = new ulong[Bits / 64];
        bool kelvin = false;
        if (file.Length >= 3)
        {
            int hash = (Folded(file[0]) << 8) | Folded(file[1]);
            for (int i = 2; i < file.Length; i++)
            {
                hash = ((hash << 8) | Folded(file[i])) & 0xFFFFFF;
                kelvin |= hash == KelvinSign;
                int bit = Place(hash);
                bits[bit >> 6] |= 1UL << bit;
            }
        }
        return new FileSummary(bits, binary: false, utf8, kelvin);
    }

    /// <summary>Whether every three bytes in a row of a run (its ASCII letters in either case) may be in the file's bytes;
    /// true for a run shorter than three, which the bits say nothing of.</summary>
    public bool MayHold(ReadOnlySpan<byte> run)
    {
        if (run.Length < 3)
        {
            return true;
        }
        int hash = (Folded(run[0]) << 8) | Folded(run[1]);
        for (int i = 2; i < run.Length; i++)
        {
            hash = ((hash << 8) | Folded(run[i])) & 0xFFFFFF;
            int bit = Place(hash);
            if ((bits[bit >> 6] & (1UL << bit)) == 0)
            {
                return false;
            }
        }
        return true;
    }

    private static int Folded(byte b) => b is >= (byte)'A' and <= (byte)'Z' ? b | 0x20 : b;

    private static int Place(int three) => (int)(((uint)three * 2654435761u) >> 20);
}

/// <summary>The files' summaries kept between searches (<see cref="FileSummary"/>), each with the stamp of the file it was
/// made from, so one written since is read again; no more than <paramref name="most"/> bytes of them are held, and where
/// there is no room for a file's, those no search has asked of since the one before it are dropped (a folder's no longer
/// searched), never one by its age; a file with still no room is read as it was before. A stamp tells a later write only
/// once the file has rested (<see cref="Rested"/>), so none is kept of a file written a moment ago, as
/// <paramref name="now"/> has it (the system's clock where none is given). Shared by a search's workers.</summary>
public sealed class FileSummaries(long most, Func<DateTime>? now = null)
{
    /// <summary>The summaries Find in Files keeps: 32 MB of them, 65,536 files.</summary>
    public static readonly FileSummaries Kept = new(32 * 1024 * 1024);

    /// <summary>How long a file has stood as written before a summary of it is kept: a write of the same length within the
    /// grain of a file system's last-write times (a clock's tick, two seconds at the coarsest) leaves its stamp as it was.</summary>
    public static readonly TimeSpan Rested = TimeSpan.FromSeconds(2);

    private readonly ConcurrentDictionary<string, Entry> kept = new(PathNames.Comparer);
    private long held;

    /// <summary>The searches begun, and the one in which room was last made.</summary>
    private int searches;
    private int trimmed = -1;

    /// <summary>The bytes the summaries hold.</summary>
    public long Held => Interlocked.Read(ref held);

    /// <summary>How many files have one.</summary>
    public int Count => kept.Count;

    /// <summary>A search begins: the files it asks of are told from those no search has asked of since the one before it.</summary>
    public void Searching() => Interlocked.Increment(ref searches);

    /// <summary>Whether a summary is kept for a file, as it stood when it was made.</summary>
    public bool Knows(string path) => kept.ContainsKey(path);

    /// <summary>Whether the summary kept for a file, as it stood when it was made, says it is binary.</summary>
    public bool KnowsBinary(string path) => kept.TryGetValue(path, out Entry? each) && each.Summary.Binary;

    /// <summary>A file's summary, if one is kept for it as it stands (<paramref name="stamp"/>).</summary>
    public FileSummary? Of(string path, FileStamp stamp)
    {
        if (!kept.TryGetValue(path, out Entry? each))
        {
            return null;
        }
        each.Asked = Volatile.Read(ref searches);
        return each.Stamp == stamp ? each.Summary : null;
    }

    /// <summary>Whether a summary of a file as it stands would be kept, so none is made for nothing: it has rested, and
    /// either one of it as it stood before is kept, or there is room for one more.</summary>
    public bool Wants(string path, FileStamp stamp)
    {
        if (kept.TryGetValue(path, out Entry? each))
        {
            each.Asked = Volatile.Read(ref searches);
            return each.Stamp != stamp && HasRested(stamp);
        }
        return HasRested(stamp) && HasRoom();
    }

    /// <summary>Whether a file last written as <paramref name="stamp"/> says has rested; false for one written by a clock
    /// ahead of this one, whose next write that clock may stamp the same.</summary>
    private bool HasRested(FileStamp stamp) => (now?.Invoke() ?? DateTime.UtcNow) - stamp.Written > Rested;

    /// <summary>Whether one more summary fits; where none does, those no search has asked of since the one before this are
    /// dropped first, once a search.</summary>
    private bool HasRoom()
    {
        if (Held + FileSummary.Size <= most)
        {
            return true;
        }
        int search = Volatile.Read(ref searches);
        if (Interlocked.Exchange(ref trimmed, search) == search)
        {
            return false;
        }
        foreach (KeyValuePair<string, Entry> each in kept)
        {
            if (each.Value.Asked < search - 1 && kept.TryRemove(each))
            {
                Interlocked.Add(ref held, -FileSummary.Size);
            }
        }
        return Held + FileSummary.Size <= most;
    }

    /// <summary>Keeps a file's summary, made from its bytes as of <paramref name="stamp"/>, in place of the one before; a
    /// file new to them is kept only while there is room, and none of a file that has not rested.</summary>
    public void Keep(string path, FileStamp stamp, FileSummary summary)
    {
        if (!HasRested(stamp))
        {
            return;
        }
        Entry entry = new(stamp, summary) { Asked = Volatile.Read(ref searches) };
        if (kept.TryGetValue(path, out Entry? before))
        {
            kept.TryUpdate(path, entry, before);
            return;
        }
        if (!HasRoom())
        {
            return;
        }
        if (Interlocked.Add(ref held, FileSummary.Size) > most || !kept.TryAdd(path, entry))
        {
            Interlocked.Add(ref held, -FileSummary.Size);
        }
    }

    /// <summary>Every summary dropped, as a test begins from none.</summary>
    public void Clear()
    {
        kept.Clear();
        Interlocked.Exchange(ref held, 0);
    }

    /// <summary>A file's summary with the stamp of the file it was made from, and the search that last asked of it.</summary>
    private sealed class Entry(FileStamp stamp, FileSummary summary)
    {
        public FileStamp Stamp { get; } = stamp;

        public FileSummary Summary { get; } = summary;

        public int Asked { get; set; }
    }
}
