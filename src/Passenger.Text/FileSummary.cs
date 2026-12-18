using System.Collections.Concurrent;
using Passenger.Core;

namespace Passenger.Text;

/// <summary>What Find in Files keeps of a file's bytes between searches, so a file that cannot hold a query's run is passed
/// over unread (<see cref="MatchFilter.MayHold"/>): whether they are UTF-8 as <see cref="MatchFilter.MayMatch"/> reads them
/// (after a UTF-8 BOM, or with none and every byte UTF-8), and a set of <see cref="Bits"/> bits, one for each hash of three
/// bytes in a row, an ASCII letter's taken in lower case. A run of three bytes or more whose every three are not all set is
/// in none of the file's bytes, in either case; a set bit may stand for another three, so a file it lets through is read.</summary>
public sealed class FileSummary
{
    /// <summary>The bits in a summary: 512 bytes a file.</summary>
    public const int Bits = 4096;

    /// <summary>What a summary holds, in bytes: its bits.</summary>
    public const int Size = Bits / 8;

    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    private const int KelvinSign = 0xE284AA;

    private readonly ulong[] bits;

    private FileSummary(ulong[] bits, bool utf8, bool kelvin)
    {
        this.bits = bits;
        Utf8 = utf8;
        Kelvin = kelvin;
    }

    /// <summary>Whether a run missing from the bytes means the file holds no match: false for UTF-16, UTF-32 and 8-bit
    /// text, which <see cref="MatchFilter.MayMatch"/> always reads.</summary>
    public bool Utf8 { get; }

    /// <summary>Whether the bytes hold a Kelvin sign's UTF-8, which a regex ignoring case takes for a k.</summary>
    public bool Kelvin { get; }

    /// <summary>The summary of a file's bytes.</summary>
    public static FileSummary Of(ReadOnlySpan<byte> file)
    {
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
        return new FileSummary(bits, utf8, kelvin);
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
/// made from, so one written since is read again, and dropped only when its file is summed up anew; no more than
/// <paramref name="most"/> bytes of them are held, a file past those read as it was before. Shared by a search's workers.</summary>
public sealed class FileSummaries(long most)
{
    /// <summary>The summaries Find in Files keeps: 32 MB of them, 65,536 files.</summary>
    public static readonly FileSummaries Kept = new(32 * 1024 * 1024);

    private readonly ConcurrentDictionary<string, (FileStamp Stamp, FileSummary Summary)> kept = new(PathNames.Comparer);
    private long held;

    /// <summary>The bytes the summaries hold.</summary>
    public long Held => Interlocked.Read(ref held);

    /// <summary>How many files have one.</summary>
    public int Count => kept.Count;

    /// <summary>Whether a summary is kept for a file, as it stood when it was made.</summary>
    public bool Knows(string path) => kept.ContainsKey(path);

    /// <summary>A file's summary, if one is kept for it as it stands (<paramref name="stamp"/>).</summary>
    public FileSummary? Of(string path, FileStamp stamp) =>
        kept.TryGetValue(path, out (FileStamp Stamp, FileSummary Summary) each) && each.Stamp == stamp ? each.Summary : null;

    /// <summary>Keeps a file's summary, made from its bytes as of <paramref name="stamp"/>, in place of the one before; a
    /// file new to them is kept only while there is room.</summary>
    public void Keep(string path, FileStamp stamp, FileSummary summary)
    {
        if (kept.TryGetValue(path, out (FileStamp, FileSummary) before))
        {
            kept.TryUpdate(path, (stamp, summary), before);
            return;
        }
        if (Interlocked.Add(ref held, FileSummary.Size) > most || !kept.TryAdd(path, (stamp, summary)))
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
}
