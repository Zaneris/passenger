using System.Globalization;

namespace Passenger.Win32;

/// <summary>Which way each character of a line reads, and so where it stands: Unicode's bidirectional algorithm (UAX #9) by its rules' names, over a line read from the
/// left or from the right as a whole. Windows lays Hebrew and Arabic out by it.</summary>
internal static class ReadingOrder
{
    private const int Deepest = 125, MostBrackets = 63;

    /// <summary>A character's kind (Bidi_Class).</summary>
    internal enum Kind : byte
    {
        L, R, AL, EN, ES, ET, AN, CS, NSM, BN, B, S, WS, ON, LRE, RLE, LRO, RLO, PDF, LRI, RLI, FSI, PDI,
    }

    /// <summary>Whether anything in a text could stand elsewhere than where it is written: what reads from the right, and in a line read from there all.</summary>
    public static bool Matters(ReadOnlySpan<char> text, bool fromRight) => text.Length > 0 && (fromRight || text.ContainsAnyInRange('\u0590', '\u08FF') || text.ContainsAnyInRange('\uFB1D', '\uFEFC')
        || text.ContainsAnyInRange('\uD802', '\uD83B') || text.ContainsAny("\u200F\u202B\u202E\u2067\u2068"));

    /// <summary>Whether something in a line does stand elsewhere than where it is written, or reads from the right.</summary>
    public static bool Turns(ReadOnlySpan<char> text, bool fromRight, bool pairs = true) => Matters(text, fromRight) && Levels(text, fromRight, pairs).AsSpan().ContainsAnyExcept((byte)(fromRight ? 2 : 0));

    /// <summary>How deep in changes of direction each character lies: odd where it reads from the right.</summary>
    /// <param name="pairs">Whether two brackets go one way, which GDI has them do and GDI+ does not.</param>
    public static byte[] Levels(ReadOnlySpan<char> text, bool fromRight, bool pairs = true)
    {
        Kind[] kinds = new Kind[text.Length];
        int[] points = new int[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            points[i] = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? char.ConvertToUtf32(text[i], text[i + 1]) : text[i];
            kinds[i] = KindOf(points[i]);
            if (points[i] > char.MaxValue)
            {
                // The second half goes with the first and has no part of its own.
                (points[i + 1], kinds[i + 1]) = (0, Kind.BN);
                i++;
            }
        }
        byte[] levels = new byte[text.Length];
        byte line = (byte)(fromRight ? 1 : 0);
        Kind[] first = [.. kinds];
        Explicit(kinds, levels, line);
        foreach (List<int> run in Runs(first, kinds, levels))
        {
            Resolve(run, kinds, levels, points, line, pairs);
        }
        Rest(first, levels, line);
        return levels;
    }

    /// <summary>A sign with a side as it is seen in what reads from the right: a bracket that opens there looks like one that closes.</summary>
    public static char TurnedOver(char sign) => (char)HarfBuzzSharp.UnicodeFunctions.Default.GetMirroring(sign);

    /// <summary>The characters' places from the left (L2): each run of a level turned round, the deepest first.</summary>
    public static int[] FromLeft(ReadOnlySpan<byte> levels)
    {
        int[] order = [.. Enumerable.Range(0, levels.Length)];
        int deepest = 0;
        foreach (byte level in levels)
        {
            deepest = Math.Max(deepest, level);
        }
        for (int level = deepest; level > 0; level--)
        {
            for (int from = 0; from < levels.Length; from++)
            {
                int to = from;
                while (to < levels.Length && levels[order[to]] >= level)
                {
                    to++;
                }
                if (to > from)
                {
                    Array.Reverse(order, from, to - from);
                    from = to;
                }
            }
        }
        return order;
    }

    /// <summary>X1 to X8: what the marks of embeddings, overrides and isolates say, and the level each character begins with; X9 leaves the marks out by having them of no
    /// kind (BN).</summary>
    private static void Explicit(Kind[] kinds, byte[] levels, byte line)
    {
        Stack<(byte Level, Kind? Override, bool Isolates)> open = new([(line, null, false)]);
        int isolatesPast = 0, embeddingsPast = 0, isolates = 0;
        for (int i = 0; i < kinds.Length; i++)
        {
            Kind kind = kinds[i];
            (byte level, Kind? forced, _) = open.Peek();
            levels[i] = level;
            switch (kind)
            {
                case Kind.RLE or Kind.LRE or Kind.RLO or Kind.LRO:
                    int next = Next(level, kind is Kind.RLE or Kind.RLO);
                    if (next <= Deepest && isolatesPast == 0 && embeddingsPast == 0)
                    {
                        open.Push(((byte)next, kind == Kind.RLO ? Kind.R : kind == Kind.LRO ? Kind.L : null, false));
                    }
                    else if (isolatesPast == 0)
                    {
                        embeddingsPast++;
                    }
                    kinds[i] = Kind.BN;
                    break;
                case Kind.RLI or Kind.LRI or Kind.FSI:
                    bool turned = kind == Kind.RLI || (kind == Kind.FSI && FirstStrong(kinds, i + 1));
                    kinds[i] = forced ?? (turned ? Kind.RLI : Kind.LRI);
                    int inside = Next(level, turned);
                    if (inside <= Deepest && isolatesPast == 0 && embeddingsPast == 0)
                    {
                        isolates++;
                        open.Push(((byte)inside, null, true));
                    }
                    else
                    {
                        isolatesPast++;
                    }
                    break;
                case Kind.PDI:
                    if (isolatesPast > 0)
                    {
                        isolatesPast--;
                    }
                    else if (isolates > 0)
                    {
                        embeddingsPast = 0;
                        while (!open.Pop().Isolates)
                        {
                        }
                        isolates--;
                    }
                    levels[i] = open.Peek().Level;
                    kinds[i] = open.Peek().Override ?? kind;
                    break;
                case Kind.PDF:
                    if (isolatesPast == 0 && embeddingsPast > 0)
                    {
                        embeddingsPast--;
                    }
                    else if (isolatesPast == 0 && !open.Peek().Isolates && open.Count > 1)
                    {
                        open.Pop();
                    }
                    kinds[i] = Kind.BN;
                    break;
                case Kind.B:
                    levels[i] = line;
                    break;
                case Kind.BN:
                    break;
                default:
                    kinds[i] = forced ?? kind;
                    break;
            }
        }

        static int Next(int level, bool turned) => turned ? (level + 1) | 1 : (level + 2) & ~1;
    }

    /// <summary>P2 and P3 for what an isolate that says no direction holds: whether its first strong character reads from the right.</summary>
    private static bool FirstStrong(Kind[] kinds, int from)
    {
        int inside = 0;
        for (int i = from; i < kinds.Length; i++)
        {
            switch (kinds[i])
            {
                case Kind.LRI or Kind.RLI or Kind.FSI:
                    inside++;
                    break;
                case Kind.PDI when inside == 0:
                    return false;
                case Kind.PDI:
                    inside--;
                    break;
                case Kind.L when inside == 0:
                    return false;
                case Kind.R or Kind.AL when inside == 0:
                    return true;
            }
        }
        return false;
    }

    /// <summary>X10: the runs of one level, each that ends in an isolate's begin going on after its end.</summary>
    private static List<List<int>> Runs(Kind[] first, Kind[] kinds, byte[] levels)
    {
        List<List<int>> runs = [];
        Stack<(List<int> Run, byte Level)> waiting = new();
        List<int>? now = null;
        int before = -1;
        for (int i = 0; i < kinds.Length; i++)
        {
            if (kinds[i] == Kind.BN)
            {
                continue;
            }
            bool ends = first[i] == Kind.PDI && waiting.Count > 0 && waiting.Peek().Level == levels[i] && (before < 0 || !IsBegin(first[before]) || waiting.Count > 0);
            if (ends && Begins(first, kinds, i))
            {
                now = waiting.Pop().Run;
            }
            else if (now is null || before < 0 || levels[before] != levels[i])
            {
                now = [];
                runs.Add(now);
            }
            now.Add(i);
            if (IsBegin(first[i]) && Closes(first, i) is not null)
            {
                waiting.Push((now, levels[i]));
                now = null;
            }
            before = i;
        }
        return runs;
    }

    private static bool IsBegin(Kind kind) => kind is Kind.LRI or Kind.RLI or Kind.FSI;

    /// <summary>Where an isolate ends; null for one that doesn't.</summary>
    private static int? Closes(Kind[] first, int from)
    {
        int inside = 0;
        for (int i = from; i < first.Length; i++)
        {
            inside += IsBegin(first[i]) ? 1 : first[i] == Kind.PDI ? -1 : 0;
            if (inside == 0)
            {
                return i;
            }
        }
        return null;
    }

    /// <summary>Whether an isolate's end has a begin.</summary>
    private static bool Begins(Kind[] first, Kind[] kinds, int end)
    {
        int inside = 0;
        for (int i = end; i >= 0; i--)
        {
            inside += first[i] == Kind.PDI ? 1 : IsBegin(first[i]) ? -1 : 0;
            if (inside == 0)
            {
                return kinds[i] != Kind.BN;
            }
        }
        return false;
    }

    /// <summary>W1 to W7, N0 to N2, and I1 and I2 over one run.</summary>
    private static void Resolve(List<int> run, Kind[] kinds, byte[] levels, int[] points, byte line, bool pairs)
    {
        byte level = levels[run[0]];
        Kind own = Side(level);
        int before = run[0] - 1, after = run[^1] + 1;
        while (before >= 0 && kinds[before] == Kind.BN)
        {
            before--;
        }
        while (after < kinds.Length && kinds[after] == Kind.BN)
        {
            after++;
        }
        bool isOpen = kinds[run[^1]] is Kind.LRI or Kind.RLI;
        Kind begins = Side(Math.Max(level, before < 0 ? line : levels[before])), ends = Side(Math.Max(level, isOpen || after >= kinds.Length ? line : levels[after]));
        Kind[] here = [.. run.Select(i => kinds[i])];
        Weak(here, begins);
        if (pairs)
        {
            Brackets(run, here, points, own, kinds);
        }
        Neutral(here, own, begins, ends);
        for (int i = 0; i < here.Length; i++)
        {
            levels[run[i]] = (byte)(level + ((level & 1) == 0 ? here[i] == Kind.R ? 1 : here[i] is Kind.AN or Kind.EN ? 2 : 0 : here[i] == Kind.R ? 0 : 1));
        }
    }

    private static Kind Side(int level) => (level & 1) == 0 ? Kind.L : Kind.R;

    private static void Weak(Kind[] here, Kind begins)
    {
        Kind before = begins;
        for (int i = 0; i < here.Length; i++)
        {
            // W1: a mark goes with what it is on.
            here[i] = here[i] != Kind.NSM ? here[i] : i == 0 ? begins : here[i - 1] is Kind.LRI or Kind.RLI or Kind.PDI ? Kind.ON : here[i - 1];
        }
        for (int i = 0; i < here.Length; i++)
        {
            // W2: a number after Arabic is Arabic's.
            before = here[i] is Kind.L or Kind.R or Kind.AL ? here[i] : before;
            here[i] = here[i] == Kind.EN && before == Kind.AL ? Kind.AN : here[i];
        }
        for (int i = 0; i < here.Length; i++)
        {
            here[i] = here[i] == Kind.AL ? Kind.R : here[i];
        }
        for (int i = 1; i + 1 < here.Length; i++)
        {
            // W4: one sign between two numbers of a kind.
            here[i] = here[i] is Kind.ES or Kind.CS && here[i - 1] == Kind.EN && here[i + 1] == Kind.EN ? Kind.EN : here[i] == Kind.CS && here[i - 1] == Kind.AN && here[i + 1] == Kind.AN ? Kind.AN : here[i];
        }
        for (int i = 0; i < here.Length; i++)
        {
            // W5: what stands at a number, a currency's sign or a percentage's.
            int to = i;
            while (to < here.Length && here[to] == Kind.ET)
            {
                to++;
            }
            if (to > i)
            {
                bool isNumbers = (i > 0 && here[i - 1] == Kind.EN) || (to < here.Length && here[to] == Kind.EN);
                Array.Fill(here, isNumbers ? Kind.EN : Kind.ON, i, to - i);
                i = to - 1;
            }
        }
        before = begins;
        for (int i = 0; i < here.Length; i++)
        {
            here[i] = here[i] is Kind.ES or Kind.CS or Kind.ET ? Kind.ON : here[i];
            // W7: a number after what reads from the left reads so too.
            before = here[i] is Kind.L or Kind.R ? here[i] : before;
            here[i] = here[i] == Kind.EN && before == Kind.L ? Kind.L : here[i];
        }
    }

    /// <summary>N0 as Windows has it: two brackets go the way of what they hold, the line's where that goes both. In a line read from the right a number counts for that side,
    /// whatever is before it; the standard would have brackets after a word of the other way go with the line.</summary>
    private static void Brackets(List<int> run, Kind[] here, int[] points, Kind own, Kind[] kinds)
    {
        Stack<(int At, int Closes)> open = new();
        List<(int Open, int Close)> pairs = [];
        for (int i = 0; i < here.Length; i++)
        {
            if (here[i] != Kind.ON)
            {
                continue;
            }
            int point = points[run[i]];
            if (ClosingOf(point) is not 0 and int closes)
            {
                if (open.Count == MostBrackets)
                {
                    break;
                }
                open.Push((i, closes));
            }
            else if (open.Any(each => each.Closes == point))
            {
                (int At, int Closes) met;
                do
                {
                    met = open.Pop();
                }
                while (met.Closes != point);
                pairs.Add((met.At, i));
            }
        }
        foreach ((int from, int to) in pairs.OrderBy(pair => pair.Open))
        {
            bool holdsOwn = false, holdsOther = false;
            for (int i = from + 1; i < to; i++)
            {
                Kind? strong = own == Kind.R && kinds[run[i]] == Kind.EN ? Kind.R : Strong(here[i]);
                (holdsOwn, holdsOther) = (holdsOwn || strong == own, holdsOther || (strong is not null && strong != own));
            }
            Kind? goes = holdsOwn ? own : holdsOther ? own == Kind.R ? Kind.L : Kind.R : null;
            foreach (int bracket in new[] { from, to })
            {
                here[bracket] = goes ?? here[bracket];
                for (int i = bracket + 1; goes is { } way && i < here.Length && kinds[run[i]] == Kind.NSM; i++)
                {
                    here[i] = way;
                }
            }
        }
    }

    private static Kind? Strong(Kind kind) => kind switch { Kind.L => Kind.L, Kind.R or Kind.EN or Kind.AN => Kind.R, _ => null };

    /// <summary>N1 and N2: what has no direction goes as both its sides do, else as the line's.</summary>
    private static void Neutral(Kind[] here, Kind own, Kind begins, Kind ends)
    {
        for (int i = 0; i < here.Length; i++)
        {
            int to = i;
            while (to < here.Length && Strong(here[to]) is null)
            {
                to++;
            }
            if (to > i)
            {
                Kind before = i == 0 ? begins : Strong(here[i - 1])!.Value, after = to == here.Length ? ends : Strong(here[to])!.Value;
                Array.Fill(here, before == after ? before : own, i, to - i);
                i = to - 1;
            }
        }
    }

    /// <summary>L1: tabs, and the spaces before one and at the line's end, stand as the line reads; and what was left out stands with what is before it.</summary>
    private static void Rest(Kind[] first, byte[] levels, byte line)
    {
        bool isAtEnd = true;
        for (int i = first.Length - 1; i >= 0; i--)
        {
            bool isEmpty = first[i] is Kind.WS or Kind.BN or Kind.FSI or Kind.LRI or Kind.RLI or Kind.PDI or Kind.LRE or Kind.RLE or Kind.LRO or Kind.RLO or Kind.PDF;
            isAtEnd = first[i] is Kind.S or Kind.B || (isAtEnd && isEmpty);
            levels[i] = isAtEnd ? line : levels[i];
        }
        for (int i = 0; i < first.Length; i++)
        {
            bool isLeftOut = first[i] is Kind.BN or Kind.LRE or Kind.RLE or Kind.LRO or Kind.RLO or Kind.PDF;
            levels[i] = isLeftOut && i > 0 ? levels[i - 1] : levels[i];
        }
    }

    /// <summary>What closes a bracket; 0 for what is none.</summary>
    private static int ClosingOf(int point) => point switch
    {
        '(' => ')', '[' => ']', '{' => '}', 0xFF3B => 0xFF3D, 0xFF5B => 0xFF5D,
        0x201A or 0x201E or 0xFD3F => 0,
        _ when point > 0x7F && point <= char.MaxValue && char.GetUnicodeCategory((char)point) == UnicodeCategory.OpenPunctuation => point + 1,
        _ => 0,
    };

    internal static Kind KindOf(int point) => point switch
    {
        >= 'a' and <= 'z' or >= 'A' and <= 'Z' => Kind.L,
        >= '0' and <= '9' or 0xB2 or 0xB3 or 0xB9 or >= 0x6F0 and <= 0x6F9 or 0x2070 or >= 0x2074 and <= 0x2079 or >= 0x2080 and <= 0x2089 or >= 0x2488 and <= 0x249B or >= 0xFF10 and <= 0xFF19 => Kind.EN,
        '\n' or '\r' or 0x1C or 0x1D or 0x1E or 0x85 or 0x2029 => Kind.B,
        '\t' or 0xB or 0x1F => Kind.S,
        ' ' or 0xC or 0x1680 or >= 0x2000 and <= 0x200A or 0x2028 or 0x205F or 0x3000 => Kind.WS,
        '+' or '-' or 0x207A or 0x207B or 0x208A or 0x208B or 0x2212 or 0xFB29 or 0xFE62 or 0xFE63 or 0xFF0B or 0xFF0D => Kind.ES,
        ',' or '.' or '/' or ':' or 0xA0 or 0x60C or 0x202F or 0x2044 or 0xFE50 or 0xFE52 or 0xFE55 or 0xFF0C or 0xFF0E or 0xFF0F or 0xFF1A => Kind.CS,
        '#' or '$' or '%' or >= 0xA2 and <= 0xA5 or 0xB0 or 0xB1 or 0x609 or 0x60A or 0x66A or >= 0x2030 and <= 0x2034 or >= 0x20A0 and <= 0x20CF or 0x212E or 0x2213 or 0xFE5F or 0xFE69 or 0xFE6A or >= 0xFF03 and <= 0xFF05
            or 0xFFE0 or 0xFFE1 or 0xFFE5 or 0xFFE6 => Kind.ET,
        >= 0x600 and <= 0x605 or >= 0x660 and <= 0x669 or 0x66B or 0x66C or 0x6DD or 0x890 or 0x891 or 0x8E2 => Kind.AN,
        0x200E => Kind.L, 0x200F => Kind.R, 0x61C => Kind.AL,
        0x202A => Kind.LRE, 0x202B => Kind.RLE, 0x202C => Kind.PDF, 0x202D => Kind.LRO, 0x202E => Kind.RLO, 0x2066 => Kind.LRI, 0x2067 => Kind.RLI, 0x2068 => Kind.FSI, 0x2069 => Kind.PDI,
        < ' ' or >= 0x7F and <= 0x9F or 0xAD or >= 0x200B and <= 0x200D or >= 0x2060 and <= 0x2064 or >= 0x206A and <= 0x206F or 0xFEFF => Kind.BN,
        _ => ByCategory(point),
    };

    private static Kind ByCategory(int point)
    {
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(point);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark)
        {
            return Kind.NSM;
        }
        bool isNeutral = category is UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation
            or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation or UnicodeCategory.MathSymbol or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol;
        return point switch
        {
            0x606 or 0x607 or 0x60E or 0x60F or 0x6DE or 0x6E9 or >= 0x7F6 and <= 0x7F9 or >= 0xFD3E and <= 0xFD4F or 0xFDCF or >= 0xFDFD and <= 0xFDFF or >= 0xBC and <= 0xBE or 0x2B9 or 0x2BA
                or >= 0x2C6 and <= 0x2CF or 0x2EC or 0x374 => Kind.ON,
            0x58F or 0xE3F or 0x17DB => Kind.ET,
            >= 0x590 and <= 0x5FF or >= 0x7C0 and <= 0x85F or >= 0xFB1D and <= 0xFB4F => Kind.R,
            >= 0x600 and <= 0x7BF or >= 0x860 and <= 0x8FF or >= 0xFB50 and <= 0xFDFF or >= 0xFE70 and <= 0xFEFE => Kind.AL,
            >= 0x10D00 and <= 0x10D3F or >= 0x10F30 and <= 0x10F6F or >= 0x1EC70 and <= 0x1ECBF or >= 0x1ED00 and <= 0x1ED4F or >= 0x1EE00 and <= 0x1EEFF => Kind.AL,
            >= 0x10800 and <= 0x10FFF or >= 0x1E800 and <= 0x1EFFF => Kind.R,
            _ => isNeutral ? Kind.ON : Kind.L,
        };
    }
}
