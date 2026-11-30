using Passenger.Dap;

namespace Passenger.UnitTests.Dap;

/// <summary>A long run of values opens to ranges nested by powers of a hundred in every debugger, so no level lists more than
/// a hundred rows whatever its length (#1431, #2406): each range is the least power of a hundred that leaves a hundred or
/// fewer of them, from the run's first value, the last holding the rest.</summary>
public class ValueRangesTests
{
    [Fact]
    public void A_run_splits_into_ranges_no_level_listing_more_than_a_hundred() => Cases.All(
        ("each length takes the least power of a hundred that leaves a hundred ranges or fewer", () => Cases.Each(
        [
            (101UL, 100UL), (250UL, 100UL), (10_000UL, 100UL), (10_001UL, 10_000UL), (1_000_000UL, 10_000UL),
            (1_000_001UL, 1_000_000UL), (10_000_000UL, 1_000_000UL), (uint.MaxValue, 100_000_000UL),
        ], row => Assert.Equal(row.Item2, ValueRanges.Size(row.Item1)))),
        ("a range opened splits again until its ranges hold values, no level over a hundred rows", () =>
        {
            foreach (ulong length in (ulong[])[101, 10_001, 10_000_000, uint.MaxValue])
            {
                int levels = 0;
                for (ulong span = length; span > ValueRanges.Most; span = ValueRanges.Size(span), levels++)
                {
                    int rows = ValueRanges.Of(0, span).Count();
                    Assert.True(rows <= ValueRanges.Most, $"A stretch of {span} of a run of {length} lists {rows} ranges");
                }
                Assert.True(levels <= 5, $"A run of {length} takes {levels} levels of ranges");
            }
        }),
        ("a run's ranges begin at its first value and the last holds the rest, a run of a hundred or fewer none", () => Cases.Each(
        [
            (0UL, 250UL, "0+100 100+100 200+50"),
            (200UL, 50UL, string.Empty),
            (0UL, 100UL, string.Empty),
            (1_000UL, 10_001UL, "1000+10000 11000+1"),
        ], row => Assert.Equal(row.Item3, string.Join(' ', ValueRanges.Of(row.Item1, row.Item2).Select(range => $"{range.First}+{range.Count}"))))),
        ("a range is named by its first and last values' indices, an outer dimension's before them", () => Assert.Equal(["[0..99]", "[1, 0..99]"],
            [ValueRanges.Name("0", "99"), ValueRanges.Name("1, 0", "99")])));
}
