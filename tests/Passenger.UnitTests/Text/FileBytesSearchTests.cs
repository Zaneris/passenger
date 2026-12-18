using System.Text;
using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>Find in Files' look at a closed file's bytes (#3172) held to reading every file whole as the editor does: over
/// random texts in each encoding a file is read in, random queries, cases, words and regexes, a file it reads as text holds
/// exactly the text and matches the editor's reading and search of it give, and one it passes over holds none; and its
/// look for an ASCII run in either case held to a byte at a time.</summary>
public sealed class FileBytesSearchTests
{
    private const int Seed = 3172;
    private const int Drawn = 6000;

    /// <summary>What a text is made of: a query's words in each case, the characters a regex ignoring case takes for an
    /// ASCII letter (the Kelvin sign, the long s) or not, accents written whole and as marks, line breaks of each kind,
    /// what a regex reads apart, a NUL, and an emoji.</summary>
    private static readonly string[] Pieces =
    [
        "needle", "Needle", "NEEDLE", "nee", "dle", "kelvin", "Kelvin", "k", "K", "K", "s", "S", "ſ", "ß", "SS", "i", "I", "İ",
        "ı", "é", "É", "é", "ä", "Ä", "\U0001F600", "_", " ", "  ", "\t", "\n", "\r\n", "\r", "(", ")", "[", ".", "+", "*",
        "\\", "x1", "count", "Count", "ab", "AB", " ", "�", "\u0000",
    ];

    /// <summary>Regexes a query may be, beside a piece's text escaped: each with a run of plain characters to look for, or
    /// none, or one only a reading of its own finds.</summary>
    private static readonly string[] Regexes =
    [
        @"ne+dle\b", @"k\w+", @"\bcount\b", @"nee(dle)?", @"c[o0]unt", @"^\s*count", @"count$", @"\r?\n", @"a|b", @"..", @"[^a]le", @"K",
        @"(?i)needle", @"needle\s+needle", @"é", @"\x41B", @"s+", @"\p{Lu}+", @"(ab)\1",
    ];

    /// <summary>The encodings a file is written in: UTF-8 with and without a BOM, UTF-16 and UTF-32 with theirs, and
    /// Latin-1, an 8-bit text that is not UTF-8 where it holds more than ASCII.</summary>
    private static readonly Encoding[] Encodings =
        [new UTF8Encoding(false), new UTF8Encoding(true), new UnicodeEncoding(false, true), new UnicodeEncoding(true, true), new UTF32Encoding(false, true), Encoding.Latin1];

    [Fact]
    public void A_file_read_as_text_only_where_its_bytes_may_hold_a_match_finds_what_reading_every_file_whole_finds()
    {
        Random random = new(Seed);
        List<string> differ = [];
        int passed = 0;
        int matched = 0;
        for (int i = 0; i < Drawn && differ.Count < 3; i++)
        {
            List<string> text = [.. Enumerable.Range(0, random.Next(0, 24)).Select(_ => Pieces[random.Next(Pieces.Length)])];
            Encoding encoding = Encodings[random.Next(Encodings.Length)];
            int stray = random.Next(6) == 0 ? random.Next(0x80, 0x100) : -1;
            SearchQuery query = Query(random);
            int limit = random.Next(4) == 0 ? random.Next(1, 4) : TextSearch.MaxMatches;
            (bool searched, string? why) = Differs(text, encoding, stray, query, limit);
            passed += searched ? 0 : 1;
            matched += Whole(Bytes(text, encoding, stray), query, limit).Matches.Count > 0 ? 1 : 0;
            if (why is not null)
            {
                differ.Add(Shrunk(text, encoding, stray, query, limit));
            }
        }
        Assert.True(differ.Count == 0, $"Seed {Seed}: a file's bytes are searched otherwise than reading it whole:\n{string.Join("\n", differ)}");
        Assert.True(passed > Drawn / 10 && matched > Drawn / 10,
            $"Of {Drawn} files, {passed} were passed over unread and {matched} held a match: too few of either for the cases to tell a look at the bytes from a reading");
    }

    [Fact]
    public void An_ASCII_run_is_found_in_bytes_in_either_case_a_vector_at_a_time_where_a_byte_at_a_time_finds_it()
    {
        byte[] alphabet = [(byte)'a', (byte)'A', (byte)'b', (byte)'B', (byte)'k', (byte)'K', (byte)'@', (byte)'`', (byte)'[', (byte)'{', (byte)'0', (byte)' ', 0x80, 0xC3, 0xE1];
        Random random = new(Seed);
        List<string> differ = [];
        for (int i = 0; i < Drawn && differ.Count < 3; i++)
        {
            byte[] bytes = [.. Enumerable.Range(0, random.Next(0, 120)).Select(_ => alphabet[random.Next(alphabet.Length)])];
            byte[] run = CaselessBytes.Lowered([.. Enumerable.Range(0, random.Next(1, 6)).Select(_ => alphabet[random.Next(12)])]);
            int expected = -1;
            for (int at = 0; at <= bytes.Length - run.Length && expected < 0; at++)
            {
                expected = Ascii.EqualsIgnoreCase(bytes.AsSpan(at, run.Length), run) ? at : -1;
            }
            int from = 0;
            int vectored = CaselessBytes.Vectored(bytes, run, ref from);
            for (int at = from; vectored < 0 && at <= bytes.Length - run.Length; at++)
            {
                vectored = Ascii.EqualsIgnoreCase(bytes.AsSpan(at, run.Length), run) ? at : -1;
            }
            foreach ((string how, int at) in new[] { ("as a search finds it", CaselessBytes.IndexOf(bytes, run)), ("a vector at a time", vectored) }.Where(f => f.Item2 != expected))
            {
                differ.Add($"'{Encoding.Latin1.GetString(run)}' in [{Convert.ToHexString(bytes)}] {how}: found at {at}, where a byte at a time finds it at {expected}");
            }
        }
        Assert.True(differ.Count == 0, $"Seed {Seed}:\n{string.Join("\n", differ)}");
    }

    private static SearchQuery Query(Random random)
    {
        bool regex = random.Next(3) == 0;
        bool written = regex && random.Next(2) == 0;
        string text = written ? Regexes[random.Next(Regexes.Length)] : string.Concat(Enumerable.Range(0, random.Next(1, 3)).Select(_ => Pieces[random.Next(Pieces.Length)]));
        return new SearchQuery(regex && !written ? System.Text.RegularExpressions.Regex.Escape(text) : text, random.Next(2) == 0, random.Next(4) == 0, regex);
    }

    /// <summary>A text's bytes in an encoding, a byte that is no character of it put in where <paramref name="stray"/> is one.</summary>
    private static byte[] Bytes(List<string> text, Encoding encoding, int stray)
    {
        byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(string.Concat(text))];
        return stray < 0 ? bytes : [.. bytes[..(bytes.Length / 2)], (byte)stray, .. bytes[(bytes.Length / 2)..]];
    }

    /// <summary>Whether the bytes were read as text, and how their search differs from reading them whole; null where it does not.</summary>
    private static (bool Searched, string? Why) Differs(List<string> text, Encoding encoding, int stray, SearchQuery query, int limit)
    {
        byte[] bytes = Bytes(text, encoding, stray);
        if (FileSearchProblem(query))
        {
            return (true, null);
        }
        (string? Text, IReadOnlyList<TextRange> Matches) whole = Whole(bytes, query, limit);
        (string Text, SearchResult Found)? looked = new FileBytesSearch(SearchPattern.For(query, TextSearch.Apart), MatchFilter.For(query)).Search(bytes, () => null, limit);
        if (looked is null)
        {
            return (false, whole.Matches.Count == 0 ? null : $"passed over, where read whole it holds {Said(whole.Matches)}");
        }
        if (looked.Value.Text != whole.Text || !looked.Value.Found.Matches.SequenceEqual(whole.Matches))
        {
            return (true, $"found {Said(looked.Value.Found.Matches)}, where read whole it holds {Said(whole.Matches)}{(looked.Value.Text == whole.Text ? string.Empty : " in another text")}");
        }
        return (true, null);
    }

    private static bool FileSearchProblem(SearchQuery query)
    {
        try
        {
            _ = SearchPattern.For(query, TextSearch.Apart);
            return false;
        }
        catch (ArgumentException)
        {
            return true;
        }
    }

    /// <summary>The text and matches of bytes read whole as the editor reads a file, and searched.</summary>
    private static (string? Text, IReadOnlyList<TextRange> Matches) Whole(byte[] bytes, SearchQuery query, int limit)
    {
        if (FileSearchProblem(query) || FileText.FromBytes(bytes, null, () => null) is not { } file)
        {
            return (null, []);
        }
        return (file.Text, TextSearch.FindAll(file.Text, SearchPattern.For(query, TextSearch.Apart), limit).Matches);
    }

    private static string Said(IReadOnlyList<TextRange> matches) => $"[{string.Join(", ", matches.Select(m => $"{m.Start}+{m.Length}"))}]";

    /// <summary>A difference with each piece of its text that it does without taken out, and what it is.</summary>
    private static string Shrunk(List<string> text, Encoding encoding, int stray, SearchQuery query, int limit)
    {
        for (int i = text.Count - 1; i >= 0; i--)
        {
            List<string> less = [.. text[..i], .. text[(i + 1)..]];
            if (Differs(less, encoding, stray, query, limit).Why is not null)
            {
                text = less;
            }
        }
        string escaped = string.Concat(string.Concat(text).Select(c => c is >= ' ' and <= '~' ? c.ToString() : "\\u" + ((int)c).ToString("X4", System.Globalization.CultureInfo.InvariantCulture)));
        return $"'{escaped}' in {encoding.WebName}{(encoding.GetPreamble().Length > 0 ? " with its BOM" : string.Empty)}"
            + $"{(stray < 0 ? string.Empty : $", byte {stray.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)} in its middle")}, for {query} at most {limit}: {Differs(text, encoding, stray, query, limit).Why}";
    }
}
