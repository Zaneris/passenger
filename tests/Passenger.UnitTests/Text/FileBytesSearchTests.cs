using System.Text;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>Find in Files' look at a closed file's bytes (#3172) held to reading every file whole as the editor does: over
/// random texts in each encoding a file is read in, random queries, cases, words and regexes, a file it reads as text holds
/// exactly the text and matches the editor's reading and search of it give, and one it passes over, or its summary kept
/// from an earlier search does (#3244), a binary file's for every query (#3285), holds none; its look for an ASCII run
/// in either case held to a byte at a time; and what the summaries hold counted.</summary>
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
        int summed = 0;
        int binaries = 0;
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
            summed += Summed(Bytes(text, encoding, stray), query) ? 0 : 1;
            binaries += !FileSearchProblem(query) && FileSummary.Of(Bytes(text, encoding, stray)) is { Binary: true } ? 1 : 0;
            matched += Whole(Bytes(text, encoding, stray), query, limit).Matches.Count > 0 ? 1 : 0;
            if (why is not null)
            {
                differ.Add(Shrunk(text, encoding, stray, query, limit));
            }
        }
        Assert.True(differ.Count == 0, $"Seed {Seed}: a file's bytes are searched otherwise than reading it whole:\n{string.Join("\n", differ)}");
        Assert.True(passed > Drawn / 10 && matched > Drawn / 10 && summed > Drawn / 20 && binaries > Drawn / 50,
            $"Of {Drawn} files, {passed} were passed over unread, {summed} by their summaries, {binaries} of them binary, and {matched} held a match: too few of any for the cases to tell a look at the bytes from a reading");
    }

    [Fact]
    public void A_files_summary_holds_512_bytes_no_more_are_kept_than_the_bound_and_a_file_written_since_or_a_moment_ago_has_none()
    {
        FileSummary summary = FileSummary.Of("class Needle { }"u8);
        Assert.Equal(512, FileSummary.Size);
        FileStamp stamp = new(16, new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc));
        DateTime now = stamp.Written.AddHours(1);
        FileSummaries kept = new(3 * FileSummary.Size, () => now);
        foreach (string file in new[] { "a.cs", "b.cs", "c.cs", "d.cs" })
        {
            kept.Keep(file, stamp, summary);
        }
        Assert.True(kept.Count == 3 && kept.Held == 3 * FileSummary.Size && kept.Of("d.cs", stamp) is null,
            $"Bound to three summaries, {kept.Count} were kept holding {kept.Held:N0} bytes, the fourth file's {(kept.Of("d.cs", stamp) is null ? "left out" : "kept")}");
        FileStamp written = stamp with { Written = stamp.Written.AddTicks(1) };
        Assert.True(kept.Of("a.cs", written) is null, "A file written since its summary was made is passed over by that summary, where it is read again");
        kept.Keep("a.cs", written, FileSummary.Of("class Other { }"u8));
        Assert.True(kept.Count == 3 && kept.Held == 3 * FileSummary.Size && kept.Of("a.cs", written) is not null && kept.Of("a.cs", stamp) is null,
            "A file summed up again has its new summary in place of its old, holding no more");
        SearchQuery needle = new("needle", false, false, false);
        Assert.True(!MatchFilter.For(needle)!.MayHold(kept.Of("a.cs", written)!) && MatchFilter.For(needle)!.MayHold(summary),
            "A summary of a file without needle let it through, or one with Needle passed it over ignoring case");
        FileStamp moment = new(16, now - FileSummaries.Rested);
        kept.Keep("b.cs", moment, FileSummary.Of("class Other { }"u8));
        Assert.True(!kept.Wants("b.cs", moment) && kept.Of("b.cs", moment) is null && kept.Wants("b.cs", moment with { Written = moment.Written.AddTicks(-1) }),
            "A summary is kept of a file written a moment ago, which a second write of the same length within the grain of its last-write time leaves stamped as it was");
        Assert.True(!kept.Wants("e.cs", written) && !kept.Wants("a.cs", written), "A summary is asked for where there is no room for it, or one is kept of the file as it stands");
        kept.Searching();
        kept.Searching();
        Assert.NotNull(kept.Of("a.cs", written));
        kept.Keep("e.cs", written, summary);
        Assert.True(kept.Count == 2 && kept.Held == 2 * FileSummary.Size && kept.Of("e.cs", written) is not null && kept.Knows("a.cs") && !kept.Knows("b.cs") && !kept.Knows("c.cs"),
            $"With no room for a new file's summary, {kept.Count} are kept, where those no search has asked of since the one before it (b.cs and c.cs, of a folder no longer searched) make room");
    }

    /// <summary>Whether a summary made of the bytes lets the file through to be read, holding it to the reading: one it
    /// passes over must hold no match.</summary>
    private static bool Summed(byte[] bytes, SearchQuery query) =>
        FileSearchProblem(query) || MatchFilter.MayHold(MatchFilter.For(query), FileSummary.Of(bytes));

    /// <summary>#3285: a binary file's summary says so, and passes it over for every query, one no summary's bits can answer
    /// (shorter than three, a regex with no run) included, as reading it would; a UTF-16 file's NULs make it no binary.</summary>
    [Fact]
    public void A_binary_files_summary_passes_it_over_for_every_query_and_a_UTF_16_files_does_not()
    {
        byte[] blob = [.. "\x89PNG needle kelvin"u8, 0, 1, 2, .. "needle"u8];
        byte[] wide = [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("// a needle in UTF-16")];
        FileSummary binary = FileSummary.Of(blob);
        FileSummary text = FileSummary.Of(wide);
        Assert.True(binary.Binary && !text.Binary, $"The summary of a PNG's bytes says binary: {binary.Binary}; of UTF-16 text with its BOM: {text.Binary}");
        SearchQuery[] queries =
        [
            new("needle", false, false, false), new("Needle", true, false, false), new("ne", false, false, false), new("k", false, false, false),
            new("..", false, false, true), new(@"ne+dle\b", false, false, true), new("needle", false, true, false),
        ];
        foreach (SearchQuery query in queries)
        {
            MatchFilter? filter = MatchFilter.For(query);
            Assert.True(!MatchFilter.MayHold(filter, binary) && (filter is null || !filter.MayHold(binary)),
                $"For {query}, a binary file's summary let it through to be read again, where reading it passes it over");
            Assert.True(new FileBytesSearch(SearchPattern.For(query, TextSearch.Apart), filter).Search(blob, () => null, TextSearch.MaxMatches) is null,
                $"For {query}, the binary file's bytes were read as text, so its summary passing it over leaves out a match");
            Assert.True(MatchFilter.MayHold(filter, text), $"For {query}, a UTF-16 file's summary passed it over, where it is always read");
        }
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
        if (!Summed(bytes, query) && whole.Matches.Count > 0)
        {
            return (false, $"passed over by its summary, where read whole it holds {Said(whole.Matches)}");
        }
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
