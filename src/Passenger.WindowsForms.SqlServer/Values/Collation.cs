using System.Collections.Frozen;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>How SQL Server compares texts in the letters LocalDB has by itself (SQL_Latin1_General_CP1_CI_AS): case alike, accents not,
/// spaces at the end as if they weren't there. A letter has a weight and an accent's: the first difference of a weight decides,
/// then the first of an accent, to which each mark that follows the letter adds its own. In Unicode a hyphen and an apostrophe count last
/// of all, and an emoji for nothing; a varchar has an order of its own.
/// Every weight is a server's (Letters.gz, tests/SqlServerAsks).</summary>
internal static class Collation
{
    /// <summary>Which order this is: another number wherever Letters.gz or a comparison here comes to answer otherwise. The indexes in a
    /// person's files stand in the order they were written in, and are written anew where theirs is another (Catalog).</summary>
    public const long Version = 1;

    private const int All = char.MaxValue + 1, Bytes = 256, Space = 1;
    private const ushort Joins = ushort.MaxValue;
    private const byte CapitalJoined = 0xC6, Joined = 0xE6, Sharp = 0xDF;
    private static readonly ushort[] Weights = new ushort[All], Accents = new ushort[All], ByteWeights = new ushort[Bytes], ByteAccents = new ushort[Bytes];
    private static readonly FrozenDictionary<char, string> Two = Read();

    /// <summary>The bytes of a varchar: Windows' Western letters, any other as near as those come to it.</summary>
    public static Encoding Western { get; } = Codes();

    private static Encoding Codes()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252);
    }

    private static FrozenDictionary<char, string> Read()
    {
        using GZipStream packed = new(typeof(Collation).Assembly.GetManifestResourceStream("Letters.gz")!, CompressionMode.Decompress);
        using MemoryStream all = new();
        packed.CopyTo(all);
        ReadOnlySpan<ushort> numbers = MemoryMarshal.Cast<byte, ushort>(all.GetBuffer().AsSpan(0, (int)all.Length));
        for (int part = 0; part < 2; part++)
        {
            ushort last = 0;
            for (int i = 0; i < All; i++)
            {
                (part == 0 ? Weights : Accents)[i] = last += numbers[part * All + i];
            }
        }
        numbers[(2 * All)..(2 * All + Bytes)].CopyTo(ByteWeights);
        numbers[(2 * All + Bytes)..(2 * All + 2 * Bytes)].CopyTo(ByteAccents);
        Dictionary<char, string> two = [];
        for (int at = 2 * All + 2 * Bytes + 1; at + 2 < numbers.Length; at += 3)
        {
            two[(char)numbers[at]] = $"{(char)numbers[at + 1]}{(char)numbers[at + 2]}";
        }
        return two.ToFrozenDictionary();
    }

    /// <summary>A text as a varchar holds it.</summary>
    public static string Narrow(string text) => text.AsSpan().ContainsAnyExceptInRange('\0', '\x7F') ? Western.GetString(Western.GetBytes(text)) : text;

    public static int Compare(ReadOnlySpan<char> one, ReadOnlySpan<char> other, bool isWide) => Judge(one.TrimEnd(' '), other.TrimEnd(' '), isWide);

    /// <summary>Compares texts whose spaces at the end count.</summary>
    private static int Judge(ReadOnlySpan<char> one, ReadOnlySpan<char> other, bool isWide)
    {
        if (one.SequenceEqual(other))
        {
            return 0;
        }
        return isWide ? Wide(one).CompareTo(Wide(other)) : Narrow(one).CompareTo(Narrow(other));
    }

    private static Key Wide(ReadOnlySpan<char> text)
    {
        Key key = new(text.Length);
        foreach (char letter in text)
        {
            if (Two.TryGetValue(letter, out string? two))
            {
                key.Add(Weights[two[0]], Accents[two[0]]);
                key.Add(Weights[two[1]], Accents[two[1]]);
            }
            else if (Weights[letter] == Joins)
            {
                key.Join(Accents[letter]);
            }
            else if (Weights[letter] != 0)
            {
                key.Add(Weights[letter], Accents[letter]);
            }
            else if (Accents[letter] != 0)
            {
                key.Mark(Accents[letter]);
            }
        }
        key.TrimEnd(Space, Accents[' ']);
        return key;
    }

    private static Key Narrow(ReadOnlySpan<char> text)
    {
        Span<byte> bytes = text.Length <= 512 ? stackalloc byte[text.Length] : new byte[text.Length];
        Western.GetBytes(text, bytes);
        Key key = new(text.Length) { Fill = ByteWeights[' '] };
        foreach (byte letter in bytes)
        {
            if (letter is CapitalJoined or Joined or Sharp)
            {
                key.Add(ByteWeights[letter == Sharp ? 'S' : 'A'], ByteAccents[letter]);
                key.Add(ByteWeights[letter == Sharp ? 'S' : 'E'], 0);
            }
            else
            {
                key.Add(ByteWeights[letter], ByteAccents[letter]);
            }
        }
        return key;
    }

    private struct Key(int room)
    {
        private ushort[] weights = new ushort[room + 2], accents = new ushort[room + 2];

        private int before;

        public int Count { get; private set; }

        /// <summary>What stands after a varchar's end where the other is longer: a space. A Unicode text's end comes before all.</summary>
        public ushort Fill { get; init; }

        public List<(int At, ushort Accent)>? Marks { get; set; }

        public void Add(ushort weight, ushort accent)
        {
            if (Count == weights.Length)
            {
                Array.Resize(ref weights, Count * 2);
                Array.Resize(ref accents, Count * 2);
            }
            (weights[Count], accents[Count]) = (weight, accent);
            Count++;
        }

        /// <summary>Notes a hyphen or its like, which counts only where all else is alike.</summary>
        public void Mark(ushort accent) => (Marks ??= []).Add((Count, accent));

        /// <summary>Puts a mark on the letter before it, whatever hyphens are between. With none before, it stands for a letter by itself, or after
        /// a hyphen before all the others.</summary>
        public void Join(ushort accent)
        {
            if (Count == 0 && Marks is not null)
            {
                before += accent;
            }
            else if (Count == 0)
            {
                Add(0, accent);
            }
            else
            {
                accents[Count - 1] += accent;
            }
        }

        /// <summary>Takes out the spaces at the end. One with a mark on it has no weight there either, though its mark has.</summary>
        public void TrimEnd(ushort space, ushort accent)
        {
            while (Count > 0 && weights[Count - 1] == space && accents[Count - 1] == accent)
            {
                Count--;
            }
            for (int i = Count - 1; i >= 0 && weights[i] == space; i--)
            {
                weights[i] = 0;
            }
        }

        public readonly int CompareTo(in Key other)
        {
            int most = Math.Max(Count, other.Count);
            for (int i = 0; i < most; i++)
            {
                int by = (i < Count ? weights[i] : Fill) - (i < other.Count ? other.weights[i] : other.Fill);
                if (by != 0)
                {
                    return by;
                }
            }
            if (before != other.before)
            {
                return before - other.before;
            }
            for (int i = 0; i < most; i++)
            {
                int by = (i < Count ? accents[i] : 0) - (i < other.Count ? other.accents[i] : 0);
                if (by != 0)
                {
                    return by;
                }
            }
            for (int i = 0; i < Math.Max(Marks?.Count ?? 0, other.Marks?.Count ?? 0); i++)
            {
                (int At, ushort Accent) mine = Marks?.ElementAtOrDefault(i) ?? default, theirs = other.Marks?.ElementAtOrDefault(i) ?? default;
                if (mine != theirs)
                {
                    return mine.CompareTo(theirs);
                }
            }
            return 0;
        }
    }

    /// <summary>Whether texts have letters alone that are each one unit and count, or are a varchar's, whose bytes all do.</summary>
    private static bool IsPlain(ReadOnlySpan<char> one, ReadOnlySpan<char> other, bool isWide) => !isWide || !one.ContainsAnyExceptInRange(' ', '~') && !other.ContainsAnyExceptInRange(' ', '~');

    /// <summary>Where a text stands in another from a place on, and how long it is there; a length of 0 for nowhere.</summary>
    public static (int At, int Length) Find(string text, string what, int from, bool isWide) => Places(text, what, Math.Clamp(from, 0, text.Length), isWide).FirstOrDefault();

    public static string Replace(string text, string what, string with, bool isWide)
    {
        StringBuilder all = new();
        int from = 0;
        foreach ((int at, int length) in Places(text, what, 0, isWide))
        {
            all.Append(text, from, at - from).Append(with);
            from = at + length;
        }
        return from == 0 ? text : all.Append(text, from, text.Length - from).ToString();
    }

    /// <summary>The places a text stands at in another, each after the end of the one before.</summary>
    private static IEnumerable<(int At, int Length)> Places(string text, string what, int from, bool isWide)
    {
        if (IsPlain(text, what, isWide))
        {
            for (int at = from; what.Length > 0 && at + what.Length <= text.Length; at++)
            {
                if (Judge(text.AsSpan(at, what.Length), what, isWide) == 0)
                {
                    yield return (at, what.Length);
                    at += what.Length - 1;
                }
            }
            yield break;
        }
        List<Unit> all = Units(text, from), sought = Units(what, 0);
        // What counts for nothing at the end of what is looked for goes with a place it stands at just so.
        string tail = sought.Count == 0 ? string.Empty : what[sought[^1].End..];
        for (int i = 0; sought.Count > 0 && i + sought.Count <= all.Count; i++)
        {
            Unit last = all[i + sought.Count - 1];
            if (!all[i].Begins || !last.Ends || !IsAt(all, i, sought))
            {
                continue;
            }
            int end = last.End + (text.AsSpan(last.End).StartsWith(tail, StringComparison.Ordinal) ? tail.Length : 0);
            yield return (all[i].At, end - all[i].At);
            i += sought.Count - 1;
        }

        static bool IsAt(List<Unit> all, int at, List<Unit> sought)
        {
            for (int i = 0; i < sought.Count; i++)
            {
                if (!all[at + i].Is(sought[i]))
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>What a Unicode text is searched by: a letter with the marks that join it, or one half of a letter that is two, which nothing
    /// begins or ends between. Where it stands in the text goes from its first unit to its last mark.</summary>
    private readonly record struct Unit(ushort Weight, int Accent, int At, int End, bool Begins = true, bool Ends = true)
    {
        public bool Is(Unit other) => Weight == other.Weight && Accent == other.Accent;
    }

    private static List<Unit> Units(ReadOnlySpan<char> text, int from)
    {
        List<Unit> all = new(text.Length - from);
        for (int at = from; at < text.Length; at++)
        {
            char letter = text[at];
            (ushort weight, ushort accent) = (Weights[letter], Accents[letter]);
            if (Two.TryGetValue(letter, out string? two))
            {
                all.Add(new Unit(Weights[two[0]], Accents[two[0]], at, at + 1, Ends: false));
                all.Add(new Unit(Weights[two[1]], Accents[two[1]], at, at + 1, Begins: false));
            }
            else if (weight == Joins && all.Count > 0)
            {
                all[^1] = all[^1] with { Accent = all[^1].Accent + accent, End = at + 1 };
            }
            else if (weight != 0 || accent != 0)
            {
                // A hyphen is found as any other letter is; so is a mark with nothing before it.
                all.Add(new Unit(weight == Joins ? (ushort)0 : weight == 0 ? Joins : weight, accent, at, at + 1));
            }
        }
        return all;
    }

    /// <summary>Whether a text is like a pattern of LIKE's. A varchar's spaces at the end don't count, a pattern's always do.</summary>
    public static bool IsLike(string text, string pattern, char? escape, bool isWide)
    {
        if (!IsPlain(text, pattern, isWide))
        {
            return IsLike(text, Units(text, 0), 0, Parts(pattern, escape));
        }
        return Like(text, pattern, escape, isWide) || !isWide && text.EndsWith(' ') && Like(text.AsSpan().TrimEnd(' '), pattern, escape, isWide);
    }

    /// <summary>The first place a text is like a pattern from, counted from 1; 0 for none. One that doesn't begin with % is held to all of it.</summary>
    public static int Place(string text, string pattern, bool isWide)
    {
        if (!pattern.StartsWith('%'))
        {
            return IsLike(text, pattern, null, isWide) ? 1 : 0;
        }
        string rest = pattern[1..];
        if (IsPlain(text, pattern, isWide))
        {
            if (rest.All(each => each == '%'))
            {
                return 1;
            }
            for (int at = 0; at < text.Length; at++)
            {
                if (IsLike(text[at..], rest, null, isWide))
                {
                    return at + 1;
                }
            }
            return 0;
        }
        List<Unit> all = Units(text, 0);
        List<Part> parts = Parts(rest, null);
        return parts.All(each => each.Kind == PartKind.Any) ? 1 : Enumerable.Range(0, all.Count).Where(i => all[i].Begins && IsLike(text, all, i, parts)).Select(i => all[i].At + 1).FirstOrDefault();
    }

    private enum PartKind
    {
        Letter, One, Any, Set,
    }

    private readonly record struct Part(PartKind Kind, Unit Letter = default, string Set = "");

    private static List<Part> Parts(string pattern, char? escape)
    {
        List<Part> all = [];
        StringBuilder letters = new();
        for (int at = 0; at < pattern.Length; at++)
        {
            char letter = pattern[at];
            if (letter == escape && at + 1 < pattern.Length)
            {
                letters.Append(pattern[++at]);
                continue;
            }
            int end = letter == '[' ? pattern.IndexOf(']', at + 1) : at;
            if (letter is not ('%' or '_' or '[') || letter == escape)
            {
                letters.Append(letter);
                continue;
            }
            Flush();
            // A set nobody closes is like nothing.
            all.Add(letter == '%' ? new Part(PartKind.Any) : letter == '_' ? new Part(PartKind.One) : new Part(PartKind.Set, Set: end < 0 ? string.Empty : pattern[(at + 1)..end]));
            at = end < 0 ? pattern.Length : end;
        }
        Flush();
        return all;

        void Flush()
        {
            all.AddRange(Units(letters.ToString(), 0).Select(each => new Part(PartKind.Letter, each)));
            letters.Clear();
        }
    }

    private static bool IsLike(string text, List<Unit> all, int from, List<Part> parts)
    {
        int t = from, p = 0, star = -1, taken = 0;
        while (true)
        {
            bool isWhole = t == all.Count || all[t].Begins;
            if (isWhole && p < parts.Count && parts[p].Kind == PartKind.Any)
            {
                (star, taken) = (++p, t);
                continue;
            }
            if (t == all.Count)
            {
                return p == parts.Count;
            }
            if (p < parts.Count && parts[p].Kind == PartKind.Letter && all[t].Is(parts[p].Letter))
            {
                (t, p) = (t + 1, p + 1);
            }
            else if (isWhole && p < parts.Count && parts[p].Kind != PartKind.Letter && (parts[p].Kind == PartKind.One || IsIn(text.AsSpan(all[t].At, all[End(t) - 1].End - all[t].At), parts[p].Set)))
            {
                (t, p) = (End(t), p + 1);
            }
            else if (star >= 0)
            {
                (p, t) = (star, taken = End(taken));
            }
            else
            {
                return false;
            }
        }

        int End(int at)
        {
            do
            {
                at++;
            }
            while (at < all.Count && !all[at].Begins);
            return at;
        }
    }

    private static bool IsIn(ReadOnlySpan<char> letter, string set)
    {
        bool isNot = set.StartsWith('^'), isFound = false;
        string these = isNot ? set[1..] : set;
        List<Unit> all = Units(these, 0);
        List<string> letters = [];
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i].Ends)
            {
                letters.Add(these[all[i].At..all[i].End]);
            }
        }
        for (int i = 0; i < letters.Count; i++)
        {
            if (i + 2 < letters.Count && letters[i + 1] == "-")
            {
                isFound |= Judge(letter, letters[i], isWide: true) >= 0 && Judge(letter, letters[i + 2], isWide: true) <= 0;
                i += 2;
            }
            else
            {
                isFound |= Is(letter, letters[i], isWide: true);
            }
        }
        return isFound != isNot;
    }

    private static bool Like(ReadOnlySpan<char> text, ReadOnlySpan<char> pattern, char? escape, bool isWide)
    {
        // Where the last % stood and what it has taken so far: only the last one is ever tried again.
        int t = 0, p = 0, star = -1, taken = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length && pattern[p] == '%' && pattern[p] != escape)
            {
                (star, taken) = (++p, t);
            }
            else if (p < pattern.Length && Takes(text[t], pattern, p, escape, isWide, out int next))
            {
                (t, p) = (t + 1, next);
            }
            else if (star >= 0)
            {
                (p, t) = (star, ++taken);
            }
            else
            {
                return false;
            }
        }
        while (p < pattern.Length && pattern[p] == '%')
        {
            p++;
        }
        return p == pattern.Length;
    }

    private static bool Takes(char letter, ReadOnlySpan<char> pattern, int at, char? escape, bool isWide, out int next)
    {
        next = at + 1;
        if (pattern[at] == escape && next < pattern.Length)
        {
            next++;
            return Is([letter], pattern.Slice(at + 1, 1), isWide);
        }
        if (pattern[at] == '_')
        {
            return true;
        }
        if (pattern[at] != '[')
        {
            return Is([letter], pattern.Slice(at, 1), isWide);
        }
        int end = pattern[next..].IndexOf(']') is var close && close < 0 ? -1 : next + close;
        if (end < 0)
        {
            return false;
        }
        ReadOnlySpan<char> set = pattern[next..end];
        next = end + 1;
        bool isNot = set.Length > 0 && set[0] == '^', found = false;
        set = isNot ? set[1..] : set;
        for (int i = 0; i < set.Length; i++)
        {
            if (i + 2 < set.Length && set[i + 1] == '-')
            {
                found |= Judge([letter], set.Slice(i, 1), isWide) >= 0 && Judge([letter], set.Slice(i + 2, 1), isWide) <= 0;
                i += 2;
            }
            else
            {
                found |= Is([letter], set.Slice(i, 1), isWide);
            }
        }
        return found != isNot;
    }

    private static bool Is(ReadOnlySpan<char> one, ReadOnlySpan<char> other, bool isWide) => one.SequenceEqual(other) || Judge(one, other, isWide) == 0 && !one.SequenceEqual(" ") && !other.SequenceEqual(" ");

    /// <summary>In capitals, as SQL Server has them: the two i's of Turkish are plain ones.</summary>
    public static string Upper(string text) => text.ToUpperInvariant().Replace('ı', 'I');

    public static string Lower(string text) => text.ToLowerInvariant().Replace('İ', 'i');
}
