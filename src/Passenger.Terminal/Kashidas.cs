using System.Text;

namespace Passenger.Terminal;

/// <summary>Where an Arabic word may be made wider by kashidas (tatweel, U+0640), the script's own way of lengthening
/// the stroke between two joined letters, and how a number of them is spread over those places. A kashida may go after a
/// dual-joining letter and before a letter that joins back to it, the marks between passed over, never between a lam
/// and its alef, which join as one ligature, nor beside a letter that joins nothing. The places share the kashidas
/// evenly; an odd one goes first after a seen or a sad, then before a letter in its final form, then after a kashida
/// the program wrote, the later place first.</summary>
public static class Kashidas
{
    /// <summary>The kashida: Arabic's tatweel, which joins the letters on both its sides.</summary>
    public const char Kashida = 'ـ';

    /// <summary>The least room, in cells, a word is widened for.</summary>
    public const double LeastRoom = 0.25;

    private const int OnStack = 256;
    private const byte AfterKashida = 1;
    private const byte BeforeFinal = 2;
    private const byte AfterSeen = 3;

    /// <summary>How many places of a word a kashida may go at.</summary>
    public static int Places(ReadOnlySpan<char> word)
    {
        Span<int> places = word.Length <= OnStack ? stackalloc int[OnStack] : new int[word.Length];
        Span<byte> ranks = word.Length <= OnStack ? stackalloc byte[OnStack] : new byte[word.Length];
        return Read(word, places, ranks);
    }

    /// <summary>A word that has places with so many kashidas, one at least, spread over them, and where in it the one to
    /// cut short stands when they make it too wide: the last at the place that takes them first.</summary>
    public static string Widened(ReadOnlySpan<char> word, int kashidas, out int trimmed)
    {
        Span<int> places = word.Length <= OnStack ? stackalloc int[OnStack] : new int[word.Length];
        Span<byte> ranks = word.Length <= OnStack ? stackalloc byte[OnStack] : new byte[word.Length];
        int count = Read(word, places, ranks);
        Span<int> takes = places[..count];
        Span<bool> odd = count <= OnStack ? stackalloc bool[OnStack] : new bool[count];
        odd.Clear();
        int first = Best(ranks[..count], odd);
        for (int left = kashidas % count; left > 0; left--)
        {
            odd[Best(ranks[..count], odd)] = true;
        }
        int length = word.Length + kashidas;
        Span<char> wider = length <= OnStack * 2 ? stackalloc char[OnStack * 2] : new char[length];
        int written = 0;
        int from = 0;
        trimmed = -1;
        for (int place = 0; place < count; place++)
        {
            word[from..takes[place]].CopyTo(wider[written..]);
            written += takes[place] - from;
            from = takes[place];
            int here = (kashidas / count) + (odd[place] ? 1 : 0);
            wider.Slice(written, here).Fill(Kashida);
            written += here;
            if (place == first)
            {
                trimmed = written - 1;
            }
        }
        word[from..].CopyTo(wider[written..]);
        return new string(wider[..length]);
    }

    /// <summary>The place that takes the next odd kashida: the best ranked of those not marked, the later of two alike.</summary>
    private static int Best(ReadOnlySpan<byte> ranks, ReadOnlySpan<bool> taken)
    {
        int best = -1;
        for (int place = ranks.Length - 1; place >= 0; place--)
        {
            if (!taken[place] && (best < 0 || ranks[place] > ranks[best]))
            {
                best = place;
            }
        }
        return best;
    }

    /// <summary>A word's places, each the index of the letter a kashida goes before, and each one's rank for an odd kashida.</summary>
    private static int Read(ReadOnlySpan<char> word, Span<int> places, Span<byte> ranks)
    {
        int count = 0;
        int before = 0;
        Joining beforeType = Joining.None;
        bool open = false;
        int index = 0;
        foreach (Rune rune in word.EnumerateRunes())
        {
            int at = index;
            index += rune.Utf16SequenceLength;
            Joining type = CursiveJoining.Of(rune.Value);
            if (type == Joining.Transparent)
            {
                continue;
            }
            bool joined = (beforeType == Joining.Dual || before == Kashida) && (type is Joining.Dual or Joining.Right || rune.Value == Kashida);
            if (open && !joined)
            {
                ranks[count - 1] = Math.Max(ranks[count - 1], BeforeFinal);
            }
            open = false;
            if (joined && !(CursiveJoining.IsLam(before) && CursiveJoining.IsAlef(rune.Value)))
            {
                places[count] = at;
                ranks[count++] = CursiveJoining.IsSeen(before) ? AfterSeen : before == Kashida ? AfterKashida : (byte)0;
                open = true;
            }
            before = rune.Value;
            beforeType = type;
        }
        if (open)
        {
            ranks[count - 1] = Math.Max(ranks[count - 1], BeforeFinal);
        }
        return count;
    }
}
