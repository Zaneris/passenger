using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>An array opens to ranges nested by powers of a hundred, so no level lists more than a hundred rows whatever its
/// length (#1431): each range is the least power of a hundred that leaves a hundred or fewer of them.</summary>
public class ArrayRangesTests
{
    [Fact]
    public void A_stretch_splits_into_ranges_no_level_listing_more_than_a_hundred() => Cases.All(
        ("each length takes the least power of a hundred that leaves a hundred ranges or fewer", () => Cases.Each(
        [
            (101UL, 100UL), (250UL, 100UL), (10_000UL, 100UL), (10_001UL, 10_000UL), (1_000_000UL, 10_000UL),
            (1_000_001UL, 1_000_000UL), (10_000_000UL, 1_000_000UL), (uint.MaxValue, 100_000_000UL),
        ], row => Assert.Equal(row.Item2, ManagedDebugger.RangeSize(row.Item1)))),
        ("a range opened splits again until its ranges hold elements, no level over a hundred rows", () =>
        {
            foreach (ulong length in (ulong[])[101, 10_001, 10_000_000, uint.MaxValue])
            {
                int levels = 0;
                for (ulong span = length; span > 100; span = ManagedDebugger.RangeSize(span), levels++)
                {
                    ulong rows = (span + ManagedDebugger.RangeSize(span) - 1) / ManagedDebugger.RangeSize(span);
                    Assert.True(rows <= 100, $"A stretch of {span} of an array of {length} lists {rows} ranges");
                }
                Assert.True(levels <= 5, $"An array of {length} takes {levels} levels of ranges");
            }
        }));
}
