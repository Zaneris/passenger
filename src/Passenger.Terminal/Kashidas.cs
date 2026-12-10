using System.Text;

namespace Passenger.Terminal;

/// <summary>Where an Arabic word may be made wider by kashidas (tatweel, U+0640), the script's own way of lengthening
/// the stroke between two joined letters, and how a number of them is spread over those places. A kashida lengthens a
/// join (W3C's Arabic layout requirements, alreq §7.2.5): it goes after a dual-joining letter and before a letter that
/// joins back to it, the marks between passed over, never beside a letter that joins nothing nor inside a ligature, whose
/// letters are one shape with no stroke between them (<see cref="Ligated"/>). The places share the kashidas evenly, none
/// taking more than <see cref="Longest"/> cells of them; an odd one goes first after a seen or a sad, then before a
/// letter in its final form, then after a kashida the program wrote, the later place first.</summary>
public static class Kashidas
{
    /// <summary>The kashida: Arabic's tatweel, which joins the letters on both its sides.</summary>
    public const char Kashida = 'ـ';

    /// <summary>The least room, in cells, a word is widened for.</summary>
    public const double LeastRoom = 0.25;

    /// <summary>The most cells of kashidas one place takes: a longer stroke stands out of its line, so the room past it is
    /// left beside the word.</summary>
    public const double Longest = 2;

    /// <summary>The most room, in cells, between two runs of a word: a word's pieces stand clearly nearer each other than
    /// words do, a cell's space and more apart, so it never reads as two.</summary>
    public const double Apart = 0.6;

    private const int OnStack = 256;
    private const byte AfterKashida = 1;
    private const byte BeforeFinal = 2;
    private const byte AfterSeen = 3;

    /// <summary>Whether a letter joins the one after it: a dual-joining letter or a kashida before one that joins back.</summary>
    public static bool Joined(int before, int after) =>
        (before == Kashida || CursiveJoining.Of(before) == Joining.Dual) && (after == Kashida || CursiveJoining.Of(after) is Joining.Dual or Joining.Right);

    /// <summary>The letters of a word shaped together where kashidas widen it, from and past the last: those joined to
    /// the letter at a place, each such run over its own cells, a lam with its alef that no letter joins too, its room
    /// shared with its word's other runs (<see cref="Spread"/>).</summary>
    public static (int From, int To) Run(ReadOnlySpan<int> letters, int at)
    {
        int from = at;
        int to = at + 1;
        while (from > 0 && Joined(letters[from - 1], letters[from]))
        {
            from--;
        }
        while (to < letters.Length && Joined(letters[to - 1], letters[to]))
        {
            to++;
        }
        return (from, to);
    }

    /// <summary>How many places of a word a kashida may go at.</summary>
    public static int Places(ReadOnlySpan<char> word)
    {
        Span<int> places = word.Length <= OnStack ? stackalloc int[OnStack] : new int[word.Length];
        Span<byte> ranks = word.Length <= OnStack ? stackalloc byte[OnStack] : new byte[word.Length];
        return Read(word, places, ranks);
    }

    /// <summary>How many kashidas, each <paramref name="each"/> of a cell wide, widen a word with so many places by
    /// <paramref name="room"/> cells: as many as cover the room, the last overshooting it, but never more at a place than
    /// <see cref="Longest"/> cells take, the room past them left.</summary>
    public static int Covering(double room, double each, int places) =>
        Math.Min((int)Math.Ceiling(room / each), places * (int)(Longest / each));

    /// <summary>Where each run of a word so wide begins, from the word's start in the order read, so the room its runs
    /// (<paramref name="widths"/>, in that order) leave stands evenly between them: the only space inside an Arabic word
    /// is beside a letter that joins nothing, as much beside each, half that at the word's ends, but no more than
    /// <see cref="Apart"/> of a <paramref name="cell"/> between two runs, the room past it shared by the word's ends.</summary>
    public static void Spread(double across, double cell, ReadOnlySpan<double> widths, Span<double> starts)
    {
        double room = across;
        foreach (double width in widths)
        {
            room -= width;
        }
        room = Math.Max(0, room);
        double between = Math.Min(room / widths.Length, Apart * cell);
        double at = (room - (between * (widths.Length - 1))) / 2;
        for (int run = 0; run < widths.Length; run++)
        {
            starts[run] = at;
            at += widths[run] + between;
        }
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
        Span<int> letters = word.Length <= OnStack ? stackalloc int[OnStack] : new int[word.Length];
        Span<int> starts = word.Length <= OnStack ? stackalloc int[OnStack] : new int[word.Length];
        int length = 0;
        int index = 0;
        foreach (Rune rune in word.EnumerateRunes())
        {
            if (CursiveJoining.Of(rune.Value) != Joining.Transparent)
            {
                letters[length] = rune.Value;
                starts[length++] = index;
            }
            index += rune.Utf16SequenceLength;
        }
        letters = letters[..length];
        int count = 0;
        for (int letter = 1; letter < length; letter++)
        {
            int before = letters[letter - 1];
            if (!Joined(before, letters[letter]) || Ligated(letters, letter))
            {
                continue;
            }
            bool final = letter + 1 == length || !Joined(letters[letter], letters[letter + 1]);
            places[count] = starts[letter];
            ranks[count++] = Math.Max(CursiveJoining.IsSeen(before) ? AfterSeen : before == Kashida ? AfterKashida : (byte)0, final ? BeforeFinal : (byte)0);
        }
        return count;
    }

    /// <summary>Whether the join before a word's letter, its marks left out, lies inside a ligature, which no kashida may
    /// break: a lam with its alef, obligatory wherever a style draws it (alreq §4.2.6, The Unicode Standard §9.2.3), and
    /// the name of God, a lam, a lam and a heh joined to no other letter, as U+FDF2 writes them after its alef, the one
    /// word ligature Unicode tells as in common use (§9.2.11).</summary>
    private static bool Ligated(ReadOnlySpan<int> letters, int at)
    {
        if (CursiveJoining.IsLam(letters[at - 1]) && CursiveJoining.IsAlef(letters[at]))
        {
            return true;
        }
        int lam = CursiveJoining.IsHeh(letters[at]) ? at - 2 : at - 1;
        return lam >= 0 && lam + 2 < letters.Length
            && CursiveJoining.IsLam(letters[lam]) && CursiveJoining.IsLam(letters[lam + 1]) && CursiveJoining.IsHeh(letters[lam + 2])
            && (lam == 0 || !Joined(letters[lam - 1], letters[lam])) && (lam + 3 == letters.Length || !Joined(letters[lam + 2], letters[lam + 3]));
    }
}
