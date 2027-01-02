using System.Numerics;

namespace Passenger.Text;

/// <summary>How well a typed query names a file: the file's own name (exact, then prefix, then CamelHumps initials like
/// "CE" for CodeEditor, then anywhere in it, then its letters close together and in order), or its path when the query
/// has a slash ('/' and '\' alike). Higher is better; null is no match. A name is read where it is in its path and a
/// path's slashes made one on the stack, nothing allocated, since this is asked of every file in the folder for every
/// key; a file's letters, read once (<see cref="PathLetters"/>), pass over one missing a query's with one AND.</summary>
public static class FuzzyMatch
{
    /// <summary>The longest query or path whose slashes are made one on the stack; a longer one takes this thread's room.</summary>
    private const int OnStack = 256;

    /// <summary>This thread's room for a query too long for the stack, kept while the thread lives so that scoring allocates
    /// nothing however short of memory the machine is.</summary>
    [ThreadStatic]
    private static char[]? queryRoom;

    /// <summary>This thread's room for a path too long for the stack, kept as <see cref="queryRoom"/> is.</summary>
    [ThreadStatic]
    private static char[]? pathRoom;

    /// <summary>This thread's query room as it stands, so a test holding scoring to no allocation can say whether it was made
    /// again.</summary>
    internal static char[]? QueryRoom => queryRoom;

    public static int? Score(string query, string relativePath)
    {
        if (query.Length == 0)
        {
            return 0;
        }
        if (query.Contains('/') || query.Contains('\\'))
        {
            return Slashed(query, relativePath);
        }
        ReadOnlySpan<char> name = Path.GetFileName(relativePath.AsSpan());
        return Named(query, name, Path.GetFileNameWithoutExtension(name), relativePath.Length / 8);
    }

    /// <summary>How well a typed query names a symbol by its name (Go to Symbol's, Go to Everything's), each way as a file's
    /// name is named (<see cref="Score(string, string)"/>), the name read whole: no extension, no path.</summary>
    public static int? Name(string query, string name) => query.Length == 0 ? 0 : Named(query, name, name, 0);

    /// <summary>A name's score: the name or its stem typed whole, then its start, its humps, anywhere in it, its letters in
    /// order, each way less <paramref name="far"/> for a file deep in the folder.</summary>
    private static int? Named(string query, ReadOnlySpan<char> name, ReadOnlySpan<char> stem, int far)
    {
        // Each way of matching below finds the query's letters in the name in order: most names fail this one look.
        if (!Within(query, name))
        {
            return null;
        }
        if (name.Equals(query, StringComparison.OrdinalIgnoreCase) || stem.Equals(query, StringComparison.OrdinalIgnoreCase))
        {
            return 1000 - far;
        }
        if (name.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return 900 - name.Length - far;
        }
        if (Humps(query, stem))
        {
            return 850 - name.Length - far;
        }
        int at = name.IndexOf(query, StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            return 700 - at - name.Length - far;
        }
        // Letters in order only once there are enough to mean something: two found anywhere match nearly every file.
        if (query.Length >= 3 && InOrder(query, name) is { } nameSpread && nameSpread <= name.Length / 2)
        {
            return 500 - nameSpread - name.Length;
        }
        return null;
    }

    /// <summary>The score of <see cref="Score(string, string)"/>, for a file whose letters were read as the folder was
    /// indexed: null at once when its name, or its path for a query with a slash, lacks one of <paramref name="wanted"/>
    /// (the query's own, <see cref="Wanted"/>).</summary>
    public static int? Score(string query, ulong wanted, string relativePath, PathLetters letters)
    {
        ulong held = query.Contains('/') || query.Contains('\\') ? letters.Path : letters.Name;
        return (wanted & ~held) != 0 ? null : Score(query, relativePath);
    }

    /// <summary>The ASCII letters (either case) and digits of a query, a bit each, of which every file it matches holds
    /// each somewhere (<see cref="Letters"/>).</summary>
    public static ulong Wanted(string query)
    {
        ulong bits = 0;
        foreach (char c in query)
        {
            bits |= Bit(c);
        }
        return bits;
    }

    /// <summary>The ASCII letters and digits a text holds, a bit each: its own, and those another of its characters is
    /// taken for as each way of matching ignores case (the Kelvin sign is a k: its lower case, or its upper case, is the
    /// letter), so a file without one of a query's never matches it.</summary>
    public static ulong Letters(ReadOnlySpan<char> text)
    {
        ulong bits = 0;
        foreach (char c in text)
        {
            bits |= char.IsAscii(c) ? Bit(c) : Bit(char.ToLowerInvariant(c)) | Bit(char.ToUpperInvariant(c));
        }
        return bits;
    }

    /// <summary>An ASCII letter's bit, the same in either case, or a digit's; none for any other character.</summary>
    private static ulong Bit(char c) => c switch
    {
        >= 'a' and <= 'z' => 1UL << (c - 'a'),
        >= 'A' and <= 'Z' => 1UL << (c - 'A'),
        >= '0' and <= '9' => 1UL << (26 + c - '0'),
        _ => 0,
    };

    /// <summary>A query with a slash scored along the whole path, each '\' in either read as '/'.</summary>
    private static int? Slashed(string query, string relativePath)
    {
        // Each of the query's letters takes one of the path's, so a pasted page of text matches nothing and keeps no room.
        if (query.Length > relativePath.Length)
        {
            return null;
        }
        Span<char> asked = query.Length <= OnStack ? stackalloc char[query.Length] : Room(ref queryRoom, query.Length);
        query.AsSpan().Replace(asked, '\\', '/');
        scoped ReadOnlySpan<char> path = relativePath;
        if (relativePath.Contains('\\'))
        {
            Span<char> normalized = relativePath.Length <= OnStack ? stackalloc char[relativePath.Length] : Room(ref pathRoom, relativePath.Length);
            relativePath.AsSpan().Replace(normalized, '\\', '/');
            path = normalized;
        }
        if (path.Contains(asked, StringComparison.OrdinalIgnoreCase))
        {
            return 600 - path.Length;
        }
        return InOrder(asked, path) is { } spread ? 300 - spread - path.Length / 4 : null;
    }

    /// <summary>The first <paramref name="length"/> characters of a thread's room, grown in powers of two so that a folder's
    /// paths, however they lengthen, cost it few arrays.</summary>
    private static Span<char> Room(ref char[]? room, int length)
    {
        if (room is null || room.Length < length)
        {
            room = new char[BitOperations.RoundUpToPowerOf2((uint)length)];
        }
        return room.AsSpan(0, length);
    }

    /// <summary>How well a typed word names a completion item's label, which is no path ('/', '\' and '.' are its own
    /// characters): a prefix in its own case, then in any case, then CamelHumps from its first word ("SB" for
    /// StringBuilder, "gTOD" for GetTypeOrDefault), then from a later one, then two letters or more anywhere in it;
    /// within each band the shorter label first. Higher is better; null is no match. Nothing is copied, as completion
    /// asks this of every item on every key.</summary>
    public static int? Label(string query, string label)
    {
        if (query.Length == 0)
        {
            return 0;
        }
        if (label.StartsWith(query, StringComparison.Ordinal))
        {
            return PrefixInCase - label.Length;
        }
        if (label.StartsWith(query, StringComparison.OrdinalIgnoreCase))
        {
            return PrefixInAnyCase - label.Length;
        }
        if (!Within(query, label))
        {
            return null;
        }
        if (Humps(query, label))
        {
            // The humps take the label's first word whenever its first letter is the query's.
            return (char.ToLowerInvariant(label[0]) == char.ToLowerInvariant(query[0]) ? HumpsFromFirstWord : HumpsFromLaterWord) - label.Length;
        }
        if (query.Length >= 2 && label.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            return Anywhere - label.Length;
        }
        return null;
    }

    /// <summary>What a query leaves of a list to choose from (a choice popup's): those whose label or what it says beside it
    /// holds each word typed, in their order; then those whose label the text typed names as <see cref="Label"/> names one
    /// (its humps, "wapi" for WebApi), the best way first, then in their order. All of them with nothing typed.</summary>
    public static IReadOnlyList<T> Narrowed<T>(IReadOnlyList<T> all, string query, Func<T, string> label, Func<T, string> detail)
    {
        string typed = query.Trim();
        string[] words = typed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return all;
        }
        List<T> found = [];
        List<(T Item, int At, int Way)> named = [];
        for (int at = 0; at < all.Count; at++)
        {
            T item = all[at];
            string shown = label(item);
            if (words.All(w => shown.Contains(w, StringComparison.OrdinalIgnoreCase) || detail(item).Contains(w, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add(item);
            }
            else if (Label(typed, shown) is int score)
            {
                named.Add((item, at, LabelWay(typed, shown, score)));
            }
        }
        found.AddRange(named.OrderByDescending(n => n.Way).ThenBy(n => n.At).Select(n => n.Item));
        return found;
    }

    /// <summary>The characters of a name a query found it by, in the name's order, for its row to show them bold: those of the
    /// first way that names it (its start, its humps, the query or each of its words anywhere in it, case and accents
    /// ignored, its letters in order), a path's query by what stands after its last slash; none where something other than
    /// the name matched.</summary>
    public static IReadOnlyList<TextRange> Places(string query, string name)
    {
        string typed = query.Trim();
        if (typed.Length == 0 || name.Length == 0)
        {
            return [];
        }
        if (name.StartsWith(typed, StringComparison.OrdinalIgnoreCase))
        {
            return [new TextRange(0, typed.Length)];
        }
        string folded = Core.WordsMatch.Folded(name);
        int[] at = new int[typed.Length];
        if (Humps(typed, name, at))
        {
            return Joined(at);
        }
        string asked = Core.WordsMatch.Folded(typed);
        int whole = folded.IndexOf(asked, StringComparison.Ordinal);
        if (whole >= 0)
        {
            return [new TextRange(whole, typed.Length)];
        }
        if (typed.LastIndexOfAny(['/', '\\']) is >= 0 and int slash)
        {
            return Places(typed[(slash + 1)..], name);
        }
        string[] words = asked.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 1)
        {
            return Joined([.. words.Select(word => (Word: word, From: folded.IndexOf(word, StringComparison.Ordinal))).Where(found => found.From >= 0)
                .SelectMany(found => Enumerable.Range(found.From, found.Word.Length)).Distinct().Order()]);
        }
        return typed.Length >= 3 && InOrder(typed, name, at) is { } spread && spread <= name.Length / 2 ? Joined(at) : [];
    }

    /// <summary>Characters' places in their order, those side by side made one range.</summary>
    private static List<TextRange> Joined(ReadOnlySpan<int> places)
    {
        List<TextRange> ranges = [];
        foreach (int place in places)
        {
            if (ranges.Count > 0 && ranges[^1].End == place)
            {
                ranges[^1] = new TextRange(ranges[^1].Start, ranges[^1].Length + 1);
            }
            else
            {
                ranges.Add(new TextRange(place, 1));
            }
        }
        return ranges;
    }

    /// <summary>The way <see cref="Label"/> found a label it scored <paramref name="score"/>, higher the better: the label
    /// typed whole in its own case, then each of its ways in its order; one way for every label when nothing is typed.</summary>
    public static int LabelWay(string query, string label, int score)
    {
        if (query.Length == 0)
        {
            return 0;
        }
        int way = score + label.Length;
        return way == PrefixInCase && label.Length == query.Length ? Whole : way;
    }

    /// <summary>A way of <see cref="LabelWay"/> with a name's start found in its own case counted as one found in any case.</summary>
    internal static int InAnyCase(int way) => way == PrefixInCase ? PrefixInAnyCase : way;

    /// <summary>Whether a way of <see cref="LabelWay"/> found the query within the name, at no word's start.</summary>
    internal static bool IsWithinWord(int way) => way == Anywhere;

    // Label's ways, each a score less the label's length, so a shorter label scores higher within its way.
    private const int Whole = 5000;
    private const int PrefixInCase = 4000;
    private const int PrefixInAnyCase = 3000;
    private const int HumpsFromFirstWord = 2000;
    private const int HumpsFromLaterWord = 1500;
    private const int Anywhere = 1000;

    /// <summary>Whether the query's letters are in the name in order, a letter matching in either case (as each way of
    /// matching above takes it); a query with a surrogate pair, which ignoring case compares whole, always is.</summary>
    private static bool Within(string query, ReadOnlySpan<char> name)
    {
        foreach (char c in query)
        {
            if (char.IsSurrogate(c))
            {
                return true;
            }
        }
        int q = 0;
        for (int i = 0; i < name.Length && q < query.Length; i++)
        {
            char a = name[i];
            char b = query[q];
            bool same = a == b || (char.IsAscii(a) && char.IsAscii(b)
                ? (a | 0x20) == (b | 0x20) && char.IsAsciiLetter(a)
                : char.ToLowerInvariant(a) == char.ToLowerInvariant(b) || char.ToUpperInvariant(a) == char.ToUpperInvariant(b));
            if (same)
            {
                q++;
            }
        }
        return q == query.Length;
    }

    /// <summary>Whether the query's letters are the starts of the name's words in order: "CE" and
    /// "CoEd" for CodeEditor, "fm" for fuzzy_match; each letter's place written into <paramref name="at"/> where it has room.</summary>
    private static bool Humps(string query, ReadOnlySpan<char> name, Span<int> at = default)
    {
        if (query.Length < 2)
        {
            return false;
        }

        int q = 0;
        for (int start = 0; start < name.Length && q < query.Length; start++)
        {
            if (!Starts(name, start))
            {
                continue;
            }
            int i = start;
            if (char.ToLowerInvariant(name[i]) != char.ToLowerInvariant(query[q]))
            {
                continue;
            }
            // A hump may take more than its first letter: "CoEd" is Co + Ed.
            while (q < query.Length && i < name.Length && char.ToLowerInvariant(name[i]) == char.ToLowerInvariant(query[q])
                   && (i == start || !Starts(name, i)))
            {
                if (q < at.Length)
                {
                    at[q] = i;
                }
                q++;
                i++;
            }
        }
        return q == query.Length;
    }

    /// <summary>Whether a letter or digit starts a word: the first character, one after a separator,
    /// or a capital after a non-capital or before lowercase (the A in IPAddress).</summary>
    private static bool Starts(ReadOnlySpan<char> name, int i) =>
        (i == 0 || char.IsUpper(name[i]) && (!char.IsUpper(name[i - 1]) || i + 1 < name.Length && char.IsLower(name[i + 1]))
            || name[i - 1] is '_' or '-' or '.' or ' ') && char.IsLetterOrDigit(name[i]);

    /// <summary>How spread out the query's letters are when found in order, or null if they are not; each letter's place
    /// written into <paramref name="at"/> where it has room.</summary>
    private static int? InOrder(ReadOnlySpan<char> query, ReadOnlySpan<char> text, Span<int> at = default)
    {
        int q = 0;
        int first = -1;
        int last = -1;
        for (int i = 0; i < text.Length && q < query.Length; i++)
        {
            if (char.ToLowerInvariant(text[i]) == char.ToLowerInvariant(query[q]))
            {
                if (first < 0)
                {
                    first = i;
                }
                last = i;
                if (q < at.Length)
                {
                    at[q] = i;
                }
                q++;
            }
        }
        return q == query.Length ? last - first + 1 - query.Length : null;
    }
}

/// <summary>The letters and digits of a file's name and of its whole path (<see cref="FuzzyMatch.Letters"/>), read once as
/// the folder is indexed.</summary>
public readonly record struct PathLetters(ulong Name, ulong Path)
{
    public static PathLetters Of(string relativePath) =>
        new(FuzzyMatch.Letters(System.IO.Path.GetFileName(relativePath.AsSpan())), FuzzyMatch.Letters(relativePath));
}
