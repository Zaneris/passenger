using Passenger.Text;

namespace Passenger.UnitTests.Text;

/// <summary>Completion's ranking as a name is typed: the same rows in the same order as scoring the whole list afresh at
/// every key, while a key that lengthens the name scores only what the last one matched, and a key costs the same however
/// long the list; in a list saying how well its items fit, the one that fits better first among those matched the same
/// way.</summary>
public class CompletionRankingTests
{
    private const int MostShown = 200;

    /// <summary>Seeded random lists narrowed, filtered and sent in parts, key by key, each against the whole list scored
    /// afresh; and a list saying how well its items fit, or of more than 10,000, in the order the server meant.</summary>
    [Fact]
    public void Each_key_shows_the_rows_in_the_order_scoring_the_whole_list_afresh_shows() => Cases.All(
        ("narrowing key by key shows the rows in the order scoring the whole list afresh shows", () => Cases.Each([1, 2, 3, 4, 5, 6, 7, 8], Narrowing_key_by_key_shows_the_rows_in_the_order_scoring_the_whole_list_afresh_shows)),
        ("filtered key by key the rows are the whole list's less those the filter leaves out", () => Cases.Each([1, 2, 3, 4], Filtered_key_by_key_the_rows_are_the_whole_lists_less_those_the_filter_leaves_out)),
        ("a list whose later part is added as it comes ranks as the whole list sent as one", () => Cases.Each([1, 2, 3, 4], A_list_whose_later_part_is_added_as_it_comes_ranks_as_the_whole_list_sent_as_one)),
        ("items found alike in a list of more than ten thousand rank in the list's order", Items_found_alike_in_a_list_of_more_than_ten_thousand_rank_in_the_lists_order),
        ("a member every object has goes after the type's own, and a postfix template after those, until a name is typed", () =>
        {
            string[] labels = ["Add", "Equals", "GetHashCode", "GetLines", "Total", "ToString", "await"];
            CompletionRanking ranking = new([.. labels.Select(l => new CompletionRanking.Entry(l, false, false, l, l == "Total" ? 5 : 0) { Behind = l is "await" ? 2 : l is "Equals" or "GetHashCode" or "ToString" ? 1 : 0 })]);
            Assert.Equal(["Total", "Add", "GetLines", "Equals", "GetHashCode", "ToString", "await"], ranking.Shown(string.Empty, string.Empty, 1, MostShown).Select(i => labels[i]));
            Assert.Equal(["ToString", "Total"], ranking.Shown("To", "To", 1, MostShown).Select(i => labels[i]).Order(StringComparer.Ordinal));
            Assert.Equal("GetHashCode", labels[ranking.Shown("GetH", "GetH", 1, MostShown)[0]]);
        }),
        ("an item found by its words alone is passed over where the name typed is within one", () =>
        {
            string[] labels = ["button", "ActionButton", "Attributes", "distribute"];
            CompletionRanking ranking = new([.. labels.Select((l, i) => new CompletionRanking.Entry(l, false, false, l) { ByWords = i < 3 })]);
            Assert.Equal(["button", "ActionButton", "distribute"], ranking.Shown("bu", "bu", 1, MostShown).Select(i => labels[i]));
        }),
        ("a type that needs a using goes after those that don't found the same way, and before those found a worse way", () =>
        {
            string[] labels = ["ZstandardCompressedContent", "ZipFile", "Enlist", "List", "static", "Stack"];
            CompletionRanking ranking = new([.. labels.Select((l, i) => new CompletionRanking.Entry(l, false, false, l) { NeedsUsing = i is 1 or 3 or 5 })]);
            Assert.Equal(["ZstandardCompressedContent", "ZipFile"], ranking.Shown("z", "z", 1, MostShown).Select(i => labels[i]));
            Assert.Equal(["List", "Enlist"], ranking.Shown("Lis", "Lis", 1, MostShown).Select(i => labels[i]));
            Assert.Equal(["static", "Stack"], ranking.Shown("St", "St", 1, MostShown).Where(i => i > 3).Select(i => labels[i]));
            Assert.Equal("Stack", labels[ranking.Shown("Stack", "Stack", 1, MostShown)[0]]);
        }));

    /// <summary>A key costs what it matched, not the list: it scores only what the last key matched, passes over what lacks
    /// a letter typed, and allocates the same however long the list.</summary>
    [Fact]
    public void A_key_costs_what_the_last_key_matched_not_the_lists_length() => Cases.All(
        ("a key that lengthens the name scores only the items the last key matched", A_key_that_lengthens_the_name_scores_only_the_items_the_last_key_matched),
        ("ranking a key allocates the same for fifty thousand items as for five hundred", Ranking_a_key_allocates_the_same_for_fifty_thousand_items_as_for_five_hundred));

    /// <summary>The letters names are made of: words' capitals, runs of them, separators, digits, and characters that match
    /// an ASCII letter ignoring case (the Kelvin sign, the dotless i, the long s, the dotted capital I).</summary>
    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_-.Kıſİé";

    private static readonly string[] Words =
    [
        "String", "Builder", "Str", "Get", "Type", "Or", "Default", "IP", "Address", "Code", "Editor", "Async", "Task", "Value",
        "_field", "count", "Kelvin", "Kelvin", "ıtem", "ſize", "İndex", "S", "s", "url", "URL", "Xml", "HTML",
    ];

    private static void Narrowing_key_by_key_shows_the_rows_in_the_order_scoring_the_whole_list_afresh_shows(int seed)
    {
        Random random = new(seed);
        for (int list = 0; list < 12; list++)
        {
            CompletionRanking.Entry[] entries = RandomList(random, random.Next(0, 3) == 0 ? random.Next(0, 40) : random.Next(200, 3000), prioritized: random.Next(3) == 0);
            int alike = random.Next(3) == 0 ? 100 : 1;
            int most = random.Next(4) == 0 ? random.Next(1, 20) : MostShown;
            string lead = random.Next(4) == 0 ? "." : string.Empty;
            CompletionRanking ranking = new(entries);
            string typed = lead;
            for (int key = 0; key < 60; key++)
            {
                typed = NextTyped(random, entries, typed, lead);
                string bare = typed.StartsWith(lead, StringComparison.Ordinal) ? typed[lead.Length..] : typed;
                int[] expected = Reference(entries, typed, bare, alike, most);
                int[] shown = ranking.Shown(typed, bare, alike, most);
                Assert.True(expected.SequenceEqual(shown),
                    $"Seed {seed}, list {list}, key {key}: '{typed}' showed [{string.Join(", ", shown.Take(8).Select(i => entries[i].Matched))}…] where the whole list "
                    + $"scored afresh shows [{string.Join(", ", expected.Take(8).Select(i => entries[i].Matched))}…]: narrowing would hide or reorder what the person types for");
            }
        }
    }

    /// <summary>A list filtered to some of its items (members of one kind), the filter changed between keys as a person
    /// turns one on and off: the rows are those the whole list shows, less those the filter leaves out, in its order.</summary>
    private static void Filtered_key_by_key_the_rows_are_the_whole_lists_less_those_the_filter_leaves_out(int seed)
    {
        Random random = new(seed);
        for (int list = 0; list < 8; list++)
        {
            CompletionRanking.Entry[] entries = RandomList(random, random.Next(200, 2000), prioritized: random.Next(3) == 0);
            int[] kindOf = [.. entries.Select(_ => random.Next(4))];
            CompletionRanking ranking = new(entries);
            int kept = 0;
            string typed = string.Empty;
            for (int key = 0; key < 40; key++)
            {
                if (random.Next(3) == 0)
                {
                    kept = random.Next(16);
                }
                else
                {
                    typed = NextTyped(random, entries, typed, string.Empty);
                }
                int[] expected = [.. Reference(entries, typed, typed, 1, int.MaxValue).Where(i => kept == 0 || (kept & (1 << kindOf[i])) != 0).Take(MostShown)];
                int[] shown = ranking.Shown(typed, typed, 1, MostShown, kept == 0 ? null : i => (kept & (1 << kindOf[i])) != 0);
                Assert.True(expected.SequenceEqual(shown),
                    $"Seed {seed}, list {list}, key {key}: '{typed}' kept by {kept} showed [{string.Join(", ", shown.Take(8).Select(i => entries[i].Matched))}…] where "
                    + $"the whole list less what the filter leaves out shows [{string.Join(", ", expected.Take(8).Select(i => entries[i].Matched))}…]: a filter would hide or reorder what it keeps");
            }
        }
    }

    /// <summary>A list of more than 10,000 items as Passenger's extension sends a C# list, each sort text its place widened:
    /// the items the name finds alike rank in the list's order, those past its 10,000th after those before them.</summary>
    private static void Items_found_alike_in_a_list_of_more_than_ten_thousand_rank_in_the_lists_order()
    {
        string[] labels = [.. Enumerable.Range(0, 3_000).Select(i => $"Other{i:0000}"), .. Enumerable.Range(0, 12_000).Select(i => $"Lot{i:00000}")];
        string[] written = [.. labels.Select((label, i) => i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + label)];
        string[] sent = Passenger.Roslyn.Extension.CompletionOrder.Widened(written)!;
        CompletionRanking ranking = new([.. labels.Select((label, i) => new CompletionRanking.Entry(label, false, false, sent[i]))]);
        Assert.Equal(Enumerable.Range(3_000, MostShown), ranking.Shown("Lot", "Lot", 1, MostShown));
        Assert.Equal(Enumerable.Range(14_000, MostShown), ranking.Shown("Lot11", "Lot11", 1, MostShown));

        CompletionRanking unwidened = new([.. labels.Select((label, i) => new CompletionRanking.Entry(label, false, false, written[i]))]);
        Assert.NotEqual(Enumerable.Range(3_000, MostShown), unwidened.Shown("Lot", "Lot", 1, MostShown));
    }

    /// <summary>A C# list asked in parts: what is in scope first, ranked alone, then the items of namespaces not imported
    /// added after it, each part's sort texts as Passenger's extension sends them, with the live and postfix templates last
    /// as completion lists them. Each key shows the rows the whole list, sent as one, shows.</summary>
    private static void A_list_whose_later_part_is_added_as_it_comes_ranks_as_the_whole_list_sent_as_one(int seed)
    {
        Random random = new(seed);
        for (int list = 0; list < 6; list++)
        {
            int inScope = random.Next(4) == 0 ? random.Next(10_000, 11_000) : random.Next(1, 2500);
            int notImported = random.Next(4) == 0 ? random.Next(10_000, 11_000) : random.Next(1, 3000);
            CompletionRanking.Entry[] first = RandomList(random, inScope, prioritized: true);
            CompletionRanking.Entry[] later = RandomList(random, notImported);
            CompletionRanking.Entry[] templates = [.. RandomList(random, 6).Select((e, i) => e with { Sort = (i % 2 == 0 ? "!" : "~") + e.Matched })];
            string[] wholePlaces = Sent(first.Length + later.Length, laterPart: false);
            CompletionRanking whole = new([.. Placed(first, wholePlaces), .. Placed(later, wholePlaces[first.Length..]), .. templates]);
            CompletionRanking firstAlone = new([.. Placed(first, Sent(first.Length, laterPart: false)), .. templates]);
            CompletionRanking parted = new([.. Placed(first, Sent(first.Length, laterPart: false)), .. Placed(later, Sent(later.Length, laterPart: true)), .. templates]);
            string typed = string.Empty;
            for (int key = 0; key < 30; key++)
            {
                typed = NextTyped(random, first.Length > 0 && random.Next(2) == 0 ? first : later, typed, string.Empty);
                int[] expected = whole.Shown(typed, typed, 1, MostShown);
                int[] shown = parted.Shown(typed, typed, 1, MostShown);
                Assert.True(expected.SequenceEqual(shown),
                    $"Seed {seed}, list {list}, key {key}: '{typed}' showed {shown.Length} rows, [{string.Join(", ", shown.Take(6))}…], where the whole list "
                    + $"shows {expected.Length}, [{string.Join(", ", expected.Take(6))}…]: the items added later would sit out of the server's order");
                int[] alone = firstAlone.Shown(typed, typed, 1, MostShown);
                int[] wholeOfFirst = [.. expected.Where(i => i < first.Length || i >= first.Length + later.Length).Select(i => i < first.Length ? i : i - later.Length)];
                Assert.True(wholeOfFirst.Take(alone.Length).SequenceEqual(alone.Take(wholeOfFirst.Length)),
                    $"Seed {seed}, list {list}, key {key}: '{typed}' showed what is in scope as [{string.Join(", ", alone.Take(6))}…] before the rest came, "
                    + $"where the whole list orders it [{string.Join(", ", wholeOfFirst.Take(6))}…]");
            }
        }
    }

    /// <summary>A part's entries given the sort texts sent for its items, in order.</summary>
    private static IEnumerable<CompletionRanking.Entry> Placed(CompletionRanking.Entry[] part, string[] sent) => part.Select((e, i) => e with { Sort = sent[i] });

    /// <summary>The sort texts Passenger's extension sends for a list, or a list's later part, of <paramref name="count"/>
    /// items: the server's, each its place in four digits and its own sort text, widened or marked.</summary>
    private static string[] Sent(int count, bool laterPart)
    {
        string[] written = [.. Enumerable.Range(0, count).Select(i => i.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + (i % 3 == 0 ? string.Empty : "Name"))];
        return Passenger.Roslyn.Extension.CompletionOrder.Widened(written, laterPart) ?? written;
    }

    private static void A_key_that_lengthens_the_name_scores_only_the_items_the_last_key_matched()
    {
        Random random = new(1560);
        CompletionRanking.Entry[] entries = RandomList(random, 5000);
        CompletionRanking ranking = new(entries);
        ranking.Shown("St", "St", 1, MostShown);
        int matchedSt = entries.Count(e => FuzzyMatch.Label("St", e.Matched) is not null);
        long before = ranking.Scored;
        ranking.Shown("Str", "Str", 1, MostShown);
        long scored = ranking.Scored - before;
        Assert.True(scored <= matchedSt,
            $"Typing 'r' after 'St' scored {scored} items where 'St' matched {matchedSt}: each key would score the whole list of {entries.Length}");
        before = ranking.Scored;
        ranking.Shown("Sx", "Sx", 1, MostShown);
        Assert.True(ranking.Scored - before > 0, "A key that is no lengthening of the name scored nothing: its rows would be the last key's");
    }

    private static void Ranking_a_key_allocates_the_same_for_fifty_thousand_items_as_for_five_hundred()
    {
        Random random = new(11);
        long small = KeyBytes(RandomList(random, 500, prefix: "Str"));
        long large = KeyBytes(RandomList(random, 50_000, prefix: "Str"));
        Assert.True(large == small,
            $"A key allocated {large:N0} bytes over 50,000 items and {small:N0} over 500: completion's garbage would grow with the list, not the rows shown");
    }

    /// <summary>What ranking a key allocates once the list has been ranked for a first key, every key keeping more than a
    /// list's rows.</summary>
    private static long KeyBytes(CompletionRanking.Entry[] entries)
    {
        CompletionRanking ranking = new(entries);
        ranking.Shown("St", "St", 1, MostShown);
        ranking.Shown("S", "S", 1, MostShown);
        long before = GC.GetAllocatedBytesForCurrentThread();
        int[] shown = ranking.Shown("Str", "Str", 1, MostShown);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(MostShown, shown.Length);
        return allocated;
    }

    /// <summary>The ranking as the whole list scored afresh gives it: every item scored by <see cref="FuzzyMatch.Label"/>,
    /// the best kept; where any item says how well it fits, the way each was matched first, then how well it fits.</summary>
    private static int[] Reference(CompletionRanking.Entry[] entries, string typed, string bare, int alike, int most)
    {
        bool prioritized = entries.Any(e => e.Priority != 0);
        List<(int Way, int Score, int Index)> matches = [];
        for (int i = 0; i < entries.Length; i++)
        {
            string query = entries[i].ByTyped ? typed : bare;
            if (FuzzyMatch.Label(query, entries[i].Matched) is { } score)
            {
                matches.Add((prioritized ? FuzzyMatch.LabelWay(query, entries[i].Matched, score) : 0, score / alike, i));
            }
        }
        matches.Sort((x, y) =>
        {
            int byWay = y.Way.CompareTo(x.Way);
            if (byWay != 0)
            {
                return byWay;
            }
            int byPriority = entries[y.Index].Priority.CompareTo(entries[x.Index].Priority);
            if (byPriority != 0)
            {
                return byPriority;
            }
            int byScore = y.Score.CompareTo(x.Score);
            if (byScore != 0)
            {
                return byScore;
            }
            int byPreselect = entries[y.Index].Preselected.CompareTo(entries[x.Index].Preselected);
            if (byPreselect != 0)
            {
                return byPreselect;
            }
            int bySort = string.CompareOrdinal(entries[x.Index].Sort, entries[y.Index].Sort);
            return bySort != 0 ? bySort : x.Index.CompareTo(y.Index);
        });
        return [.. matches.Take(most).Select(m => m.Index)];
    }

    /// <summary>What is typed after a key: mostly a letter some item holds, sometimes another character, a backspace, or
    /// the name begun again.</summary>
    private static string NextTyped(Random random, CompletionRanking.Entry[] entries, string typed, string lead)
    {
        int roll = random.Next(20);
        if (roll == 0)
        {
            return lead;
        }
        if (roll <= 3 && typed.Length > lead.Length)
        {
            return typed[..^1];
        }
        if (roll == 4 || entries.Length == 0)
        {
            return typed + Letters[random.Next(Letters.Length)];
        }
        string from = entries[random.Next(entries.Length)].Matched;
        return typed + from[random.Next(from.Length)];
    }

    /// <summary>Priorities as Roslyn's matching gives them: mostly none, then a symbol's kind's, a keyword's, preselected
    /// and set back.</summary>
    private static readonly int[] Priorities = [0, 0, 0, 0, 0, 0, 100, 200, 400, 500, 600, int.MaxValue / 2, int.MinValue / 2];

    private static CompletionRanking.Entry[] RandomList(Random random, int count, string prefix = "", bool prioritized = false)
    {
        CompletionRanking.Entry[] entries = new CompletionRanking.Entry[count];
        for (int i = 0; i < count; i++)
        {
            string label = prefix + string.Concat(Enumerable.Range(0, random.Next(1, 4)).Select(_ => random.Next(6) == 0
                ? new string(Letters[random.Next(Letters.Length)], 1)
                : Words[random.Next(Words.Length)]));
            bool filtered = random.Next(8) == 0;
            string matched = filtered ? "." + label : label;
            string sort = random.Next(3) switch
            {
                0 => label,
                1 => random.Next(5).ToString("0000", System.Globalization.CultureInfo.InvariantCulture),
                _ => "!" + label[..Math.Min(2, label.Length)],
            };
            entries[i] = new CompletionRanking.Entry(matched, filtered, random.Next(30) == 0, sort, prioritized ? Priorities[random.Next(Priorities.Length)] : 0);
        }
        return entries;
    }

    private static CompletionRanking.Entry Entry(string label, int priority = 0) => new(label, false, false, label, priority);
}
