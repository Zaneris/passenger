using System.Text;
using Avalonia.Media.TextFormatting.Unicode;

namespace Passenger.Terminal;

/// <summary>The order a row's cells are drawn in, left to right, where it holds right-to-left text: the Unicode
/// bidirectional algorithm's (UAX #9) over the row as one left-to-right paragraph, so Hebrew and Arabic read right to
/// left among left-to-right text, the numbers in them left to right. A character's cells stay together, its first on the
/// left, and its marks with it. A mark that only says a direction (LRM, RLM, ALM) counts where a program wrote it;
/// embeddings, overrides and isolates are passed over.</summary>
public sealed class CellOrder
{
    private const int OnStack = 320;
    private const int MostBrackets = 63;

    private readonly byte[] levels;
    private readonly ushort[] places;
    private readonly ushort[] columns;

    private CellOrder(int count)
    {
        levels = new byte[count];
        places = new ushort[count];
        columns = new ushort[count];
    }

    /// <summary>How many cells the row has.</summary>
    public int Count => levels.Length;

    /// <summary>How deep in changes of direction a cell's character lies: odd where it reads right to left.</summary>
    public int Level(int column) => levels[column];

    /// <summary>Whether a cell's character reads right to left.</summary>
    public bool RightToLeft(int column) => (levels[column] & 1) != 0;

    /// <summary>The place a cell is drawn at, counted from the row's left.</summary>
    public int PlaceOf(int column) => places[column];

    /// <summary>The column of the cell drawn at a place counted from the row's left.</summary>
    public int ColumnAt(int place) => columns[place];

    /// <summary>The leftmost place any of the cells from one column to before another is drawn at.</summary>
    public int LeftOf(int from, int to)
    {
        int left = places[from];
        for (int column = from + 1; column < to; column++)
        {
            left = Math.Min(left, places[column]);
        }
        return left;
    }

    /// <summary>The stretches of places the cells from one column to another, both in them, are drawn in, left to right,
    /// added to <paramref name="into"/>, each from its first place to its last.</summary>
    public void Stretches(int from, int to, List<(int From, int To)> into)
    {
        int start = -1;
        for (int place = 0; place <= columns.Length; place++)
        {
            bool held = place < columns.Length && columns[place] >= from && columns[place] <= to;
            if (held && start < 0)
            {
                start = place;
            }
            else if (!held && start >= 0)
            {
                into.Add((start, place - 1));
                start = -1;
            }
        }
    }

    /// <summary>The order of a row's cells; null for a row drawn in the order written, as one with no right-to-left
    /// character is, which is told with nothing made.</summary>
    public static CellOrder? Of(TerminalLine line)
    {
        Cell[] cells = line.Cells;
        int count = Read(line, default, default, default, out bool turns);
        if (!turns || cells.Length > ushort.MaxValue)
        {
            return null;
        }
        Span<Kind> kinds = count <= OnStack ? stackalloc Kind[OnStack] : new Kind[count];
        Span<int> runes = count <= OnStack ? stackalloc int[OnStack] : new int[count];
        Span<int> firsts = count <= OnStack ? stackalloc int[OnStack] : new int[count];
        Span<byte> depths = count <= OnStack ? stackalloc byte[OnStack] : new byte[count];
        Span<int> order = count <= OnStack ? stackalloc int[OnStack] : new int[count];
        kinds = kinds[..count];
        runes = runes[..count];
        firsts = firsts[..count];
        depths = depths[..count];
        order = order[..count];
        Read(line, kinds, runes, firsts, out _);
        Resolve(kinds, runes, depths);
        bool reordered = false;
        for (int i = 0; i < count; i++)
        {
            reordered |= firsts[i] >= 0 && (depths[i] & 1) != 0;
        }
        if (!reordered)
        {
            return null;
        }
        Reorder(depths, order);
        CellOrder made = new(cells.Length);
        int place = 0;
        foreach (int character in order)
        {
            int first = firsts[character];
            if (first < 0)
            {
                continue;
            }
            int width = IsSecondHalf(cells, first + 1) ? 2 : 1;
            for (int i = 0; i < width; i++, place++)
            {
                made.levels[first + i] = depths[character];
                made.places[first + i] = (ushort)place;
                made.columns[place] = (ushort)(first + i);
            }
        }
        return made;
    }

    /// <summary>Whether a column holds the second half of the wide character before it.</summary>
    private static bool IsSecondHalf(Cell[] cells, int column) => column > 0 && column < cells.Length && cells[column].Width == 0 && cells[column - 1].Width == 2;

    /// <summary>The characters the algorithm reads of a row, a cell's and each direction mark written after it, in the
    /// order written: how many, whether any reads right to left or is an Arabic number (which turns what stands between
    /// two of them), and, into spans given room, each one's kind, code point and first cell (-1 for a mark with none).</summary>
    private static int Read(TerminalLine line, Span<Kind> kinds, Span<int> runes, Span<int> firsts, out bool turns)
    {
        Cell[] cells = line.Cells;
        Span<char> scratch = stackalloc char[2];
        bool fills = !kinds.IsEmpty;
        int count = 0;
        turns = false;
        for (int column = 0; column < cells.Length; column++)
        {
            if (IsSecondHalf(cells, column))
            {
                continue;
            }
            Cell cell = cells[column];
            // Nothing before Hebrew's block turns the text, so a count looks none of it up.
            Kind kind = cell.Rune == 0 ? Kind.WS : fills || cell.Rune >= 0x590 ? KindOf(cell.Rune) : Kind.L;
            turns |= kind is Kind.R or Kind.AL or Kind.AN;
            if (fills)
            {
                (kinds[count], runes[count], firsts[count]) = (kind, cell.Rune, column);
            }
            count++;
            if (!cell.IsJoined)
            {
                continue;
            }
            foreach (Rune rune in line.TextOf(column, scratch).EnumerateRunes())
            {
                if (rune.Value is not (0x200E or 0x200F or 0x061C))
                {
                    continue;
                }
                turns |= rune.Value != 0x200E;
                if (fills)
                {
                    (kinds[count], runes[count], firsts[count]) = (KindOf(rune.Value), rune.Value, -1);
                }
                count++;
            }
        }
        return count;
    }

    /// <summary>A character's kind as the algorithm's rules name it: the explicit formatting characters boundary neutrals,
    /// which the rules pass over, and the separators a row never holds white space.</summary>
    private static Kind KindOf(int rune) => rune is >= 0x20 and < 0x7f ? Ascii[rune - 0x20] : new Codepoint((uint)rune).BiDiClass switch
    {
        BidiClass.LeftToRight => Kind.L,
        BidiClass.RightToLeft => Kind.R,
        BidiClass.ArabicLetter => Kind.AL,
        BidiClass.EuropeanNumber => Kind.EN,
        BidiClass.EuropeanSeparator => Kind.ES,
        BidiClass.EuropeanTerminator => Kind.ET,
        BidiClass.ArabicNumber => Kind.AN,
        BidiClass.CommonSeparator => Kind.CS,
        BidiClass.NonspacingMark => Kind.NSM,
        BidiClass.ParagraphSeparator or BidiClass.SegmentSeparator or BidiClass.WhiteSpace => Kind.WS,
        BidiClass.OtherNeutral => Kind.ON,
        _ => Kind.BN,
    };

    /// <summary>The kinds of ASCII's printable characters from the space, read with no look in Unicode's tables.</summary>
    private static readonly Kind[] Ascii = AsciiKinds();

    private static Kind[] AsciiKinds()
    {
        Kind[] kinds = new Kind[0x7f - 0x20];
        for (int i = 0; i < kinds.Length; i++)
        {
            kinds[i] = (i + 0x20) switch
            {
                ' ' => Kind.WS,
                >= '0' and <= '9' => Kind.EN,
                (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') => Kind.L,
                '+' or '-' => Kind.ES,
                '#' or '$' or '%' => Kind.ET,
                ',' or '.' or '/' or ':' => Kind.CS,
                _ => Kind.ON,
            };
        }
        return kinds;
    }

    /// <summary>Each character's level by the algorithm's rules W1 to W7, N0 to N2 and I1, for one run of text at level 0
    /// between left-to-right ends.</summary>
    private static void Resolve(Span<Kind> kinds, ReadOnlySpan<int> runes, Span<byte> depths)
    {
        int count = kinds.Length;
        Kind before = Kind.L;
        Kind strong = Kind.L;
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] == Kind.BN)
            {
                continue;
            }
            if (kinds[i] == Kind.NSM)
            {
                kinds[i] = before;
            }
            before = kinds[i];
            if (kinds[i] is Kind.L or Kind.R or Kind.AL)
            {
                strong = kinds[i];
            }
            else if (kinds[i] == Kind.EN && strong == Kind.AL)
            {
                kinds[i] = Kind.AN;
            }
        }
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] == Kind.AL)
            {
                kinds[i] = Kind.R;
            }
        }
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] is not (Kind.ES or Kind.CS))
            {
                continue;
            }
            Kind number = Beside(kinds, i, -1);
            if (number is (Kind.EN or Kind.AN) && Beside(kinds, i, 1) == number && (kinds[i] == Kind.CS || number == Kind.EN))
            {
                kinds[i] = number;
            }
        }
        for (int i = 0; i < count;)
        {
            if (kinds[i] != Kind.ET)
            {
                i++;
                continue;
            }
            int end = i + 1;
            while (end < count && kinds[end] is Kind.ET or Kind.BN)
            {
                end++;
            }
            if (Beside(kinds, i, -1) == Kind.EN || Beside(kinds, end - 1, 1) == Kind.EN)
            {
                for (int each = i; each < end; each++)
                {
                    kinds[each] = kinds[each] == Kind.BN ? Kind.BN : Kind.EN;
                }
            }
            i = end;
        }
        strong = Kind.L;
        for (int i = 0; i < count; i++)
        {
            if (kinds[i] is Kind.ES or Kind.ET or Kind.CS)
            {
                kinds[i] = Kind.ON;
            }
            else if (kinds[i] is Kind.L or Kind.R)
            {
                strong = kinds[i];
            }
            else if (kinds[i] == Kind.EN && strong == Kind.L)
            {
                kinds[i] = Kind.L;
            }
        }
        Brackets(kinds, runes);
        for (int i = 0; i < count;)
        {
            if (!IsNeutral(kinds[i]))
            {
                i++;
                continue;
            }
            int end = i + 1;
            while (end < count && IsNeutral(kinds[end]))
            {
                end++;
            }
            Kind left = i == 0 ? Kind.L : Way(kinds[i - 1]);
            Kind way = end < count && Way(kinds[end]) == left ? left : Kind.L;
            kinds[i..end].Fill(way);
            i = end;
        }
        for (int i = 0; i < count; i++)
        {
            depths[i] = kinds[i] switch { Kind.R => 1, Kind.AN or Kind.EN => 2, _ => 0 };
        }
    }

    /// <summary>The kind of the character next to one on a side, the boundary neutrals between them passed over; a
    /// boundary neutral where the text ends first.</summary>
    private static Kind Beside(ReadOnlySpan<Kind> kinds, int at, int step)
    {
        for (int i = at + step; i >= 0 && i < kinds.Length; i += step)
        {
            if (kinds[i] != Kind.BN)
            {
                return kinds[i];
            }
        }
        return Kind.BN;
    }

    private static bool IsNeutral(Kind kind) => kind is Kind.WS or Kind.ON or Kind.BN;

    /// <summary>The direction a character gives the neutrals beside it: a number's right to left.</summary>
    private static Kind Way(Kind kind) => kind is Kind.R or Kind.EN or Kind.AN ? Kind.R : Kind.L;

    /// <summary>Rule N0: each pair of brackets takes the direction of the text it holds where that is the text's own (left
    /// to right), else that of the text before it where what it holds goes the other way with it.</summary>
    private static void Brackets(Span<Kind> kinds, ReadOnlySpan<int> runes)
    {
        Span<(int At, int Closing)> open = stackalloc (int, int)[MostBrackets];
        Span<(int Open, int Close)> pairs = stackalloc (int, int)[MostBrackets];
        int opened = 0;
        int paired = 0;
        for (int i = 0; i < kinds.Length && paired < MostBrackets; i++)
        {
            if (kinds[i] != Kind.ON || runes[i] < 0x28)
            {
                continue;
            }
            Codepoint point = new((uint)runes[i]);
            BidiPairedBracketType bracket = point.PairedBracketType;
            if (bracket == BidiPairedBracketType.Open && point.TryGetPairedBracket(out Codepoint closing))
            {
                if (opened == MostBrackets)
                {
                    break;
                }
                open[opened++] = (i, Canonical((int)closing.Value));
            }
            else if (bracket == BidiPairedBracketType.Close)
            {
                for (int each = opened - 1; each >= 0; each--)
                {
                    if (open[each].Closing == Canonical(runes[i]))
                    {
                        pairs[paired++] = (open[each].At, i);
                        opened = each;
                        break;
                    }
                }
            }
        }
        pairs = pairs[..paired];
        pairs.Sort(static (a, b) => a.Open.CompareTo(b.Open));
        foreach ((int from, int to) in pairs)
        {
            bool turned = false;
            bool own = false;
            for (int i = from + 1; i < to && !own; i++)
            {
                own = kinds[i] == Kind.L;
                turned |= kinds[i] is Kind.R or Kind.EN or Kind.AN;
            }
            if (!own && !turned)
            {
                continue;
            }
            Kind way = Kind.L;
            for (int i = from - 1; i >= 0 && !own; i--)
            {
                if (kinds[i] is Kind.L or Kind.R or Kind.EN or Kind.AN)
                {
                    way = Way(kinds[i]);
                    break;
                }
            }
            (kinds[from], kinds[to]) = (way, way);
        }
    }

    /// <summary>A bracket as its canonical equivalent, by which an angle bracket closes either of its two forms.</summary>
    private static int Canonical(int bracket) => bracket switch { 0x2329 => 0x3008, 0x232A => 0x3009, _ => bracket };

    /// <summary>Rule L2: the characters in the order drawn, each run at a level or deeper reversed, from the deepest level
    /// to the first odd one.</summary>
    private static void Reorder(ReadOnlySpan<byte> depths, Span<int> order)
    {
        int deepest = 0;
        int firstOdd = int.MaxValue;
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
            deepest = Math.Max(deepest, depths[i]);
            if ((depths[i] & 1) != 0)
            {
                firstOdd = Math.Min(firstOdd, depths[i]);
            }
        }
        for (int level = deepest; level >= firstOdd; level--)
        {
            for (int i = 0; i < order.Length;)
            {
                if (depths[order[i]] < level)
                {
                    i++;
                    continue;
                }
                int end = i + 1;
                while (end < order.Length && depths[order[end]] >= level)
                {
                    end++;
                }
                order[i..end].Reverse();
                i = end;
            }
        }
    }

    /// <summary>A character's kind in the algorithm's rules, by the names Unicode gives them.</summary>
    private enum Kind : byte
    {
        L,
        R,
        AL,
        EN,
        ES,
        ET,
        AN,
        CS,
        NSM,
        BN,
        WS,
        ON,
    }
}
