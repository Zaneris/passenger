using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>The editor's sorted lists searched by halving: each search answers what a scan from the start answers, over
/// keys that repeat, in spans, lists, keys read at a place (of a span too) and a test of each place alike.</summary>
public class SortedTests
{
    [Fact]
    public void A_search_by_halving_answers_as_a_scan_does() => Cases.All(
        ("Every search finds the first place a scan from the start finds", Every_search_finds_the_first_place_a_scan_from_the_start_finds),
        ("Nothing to search answers none before and keys of another kind compare as their own", Nothing_to_search_answers_none_before_and_keys_of_another_kind_compare_as_their_own),
        ("The longest rising run is one, as long as the longest a count of every place finds", The_longest_rising_run_is_one_as_long_as_the_longest_a_count_of_every_place_finds));

    private void The_longest_rising_run_is_one_as_long_as_the_longest_a_count_of_every_place_finds()
    {
        Random random = new(2823);
        for (int run = 0; run < 200; run++)
        {
            int[] values = [.. Enumerable.Range(0, random.Next(0, 12)).Select(_ => random.Next(0, 8))];
            // Each place's longest run ending there, counted from every place before it.
            int[] ending = new int[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                ending[i] = 1 + Enumerable.Range(0, i).Where(j => values[j] < values[i]).Select(j => ending[j]).DefaultIfEmpty(0).Max();
            }
            List<int> kept = [.. Sorted.LongestRising(values).Order()];
            string said = $"[{string.Join(", ", values)}] kept [{string.Join(", ", kept)}]";
            Assert.True(kept.Count == ending.DefaultIfEmpty(0).Max(), $"The run is not the longest in {said}, so more fields than needed are declared again");
            Assert.True(kept.Zip(kept.Skip(1)).All(p => values[p.First] < values[p.Second]), $"The run does not rise in {said}, so fields are left out of order");
        }
    }

    private void Every_search_finds_the_first_place_a_scan_from_the_start_finds()
    {
        Random random = new(1028);
        for (int run = 0; run < 200; run++)
        {
            int[] keys = new int[random.Next(0, 40)];
            for (int i = 1; i < keys.Length; i++)
            {
                keys[i] = keys[i - 1] + random.Next(0, 3);
            }
            (int Key, string Name)[] items = [.. keys.Select(k => (k, $"item {k}"))];
            List<(int Key, string Name)> list = [.. items];
            for (int value = -2; value <= (keys.Length > 0 ? keys[^1] : 0) + 2; value++)
            {
                int atOrAfter = Scan(keys, k => k >= value);
                int after = Scan(keys, k => k > value);
                string where = $"for {value} in [{string.Join(", ", keys)}]";
                Assert.True(atOrAfter == Sorted.FirstAtOrAfter(keys, value), $"The first value at or after {where} is wrong, so a caret or a hint there is passed over");
                Assert.True(after == Sorted.FirstAfter(keys, value), $"The first value after {where} is wrong, so a row or a run is taken for its neighbour's");
                Assert.True(atOrAfter == Sorted.FirstAtOrAfter(items, static i => i.Key, value), $"The first item at or after {where} in a span is wrong");
                Assert.True(after == Sorted.FirstAfter(items, static i => i.Key, value), $"The first item after {where} in a span is wrong");
                Assert.True(atOrAfter == Sorted.FirstAtOrAfter(list, static i => i.Key, value), $"The first item at or after {where} in a list is wrong");
                Assert.True(after == Sorted.FirstAfter(list, static i => i.Key, value), $"The first item after {where} in a list is wrong");
                Assert.True(atOrAfter == Sorted.FirstAtOrAfter(keys.Length, keys, static (all, at) => all[at], value), $"The first place at or after {where} by its key is wrong, so a comment on screen is passed over");
                Assert.True(after == Sorted.FirstAfter(keys.Length, keys, static (all, at) => all[at], value), $"The first place after {where} by its key is wrong");
                ReadOnlySpan<int> span = keys;
                Assert.True(atOrAfter == Sorted.FirstAtOrAfter(span.Length, span, static (all, at) => all[at], value), $"The first place at or after {where} by its key in a span is wrong, so a wide character is drawn one column wide");
                Assert.True(after == Sorted.FirstAfter(span.Length, span, static (all, at) => all[at], value), $"The first place after {where} by its key in a span is wrong");
                Assert.True(atOrAfter == Sorted.FirstNotBefore(keys.Length, (keys, value), static (state, at) => state.keys[at] < state.value), $"The first place a test puts at or after {where} is wrong, so a folder's files are looked for in the wrong place");
                Assert.True(after == Sorted.FirstNotBefore(keys.Length, (keys, value), static (state, at) => state.keys[at] <= state.value), $"The first place a test puts after {where} is wrong");
            }
        }
    }

    private void Nothing_to_search_answers_none_before_and_keys_of_another_kind_compare_as_their_own()
    {
        Assert.Equal(0, Sorted.FirstAtOrAfter<int>([], 5));
        Assert.Equal(0, Sorted.FirstAfter(new List<int>(), static k => k, 5));
        Assert.Equal(0, Sorted.FirstNotBefore(0, 0, static (_, _) => true));
        Int128[] wide = [0, Int128.MaxValue / 2, Int128.MaxValue];
        Assert.Equal(1, Sorted.FirstAfter<Int128>(wide, 0));
        Assert.Equal(2, Sorted.FirstAfter<Int128>(wide, Int128.MaxValue / 2));
        Assert.Equal(3, Sorted.FirstAfter<Int128>(wide, Int128.MaxValue));
    }

    private static int Scan(int[] keys, Func<int, bool> reached)
    {
        int at = 0;
        while (at < keys.Length && !reached(keys[at]))
        {
            at++;
        }
        return at;
    }
}
