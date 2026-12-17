using Passenger.App.Docking;

namespace Passenger.UnitTests.Docking;

/// <summary>A side's two places sharing its height, as the dock shares it: by what each has to show, each least held, a
/// person's split kept within them.</summary>
public sealed class DockSharesTests
{
    /// <summary>A place whose header is 38 high, keeping <paramref name="least"/> in reach and showing at most
    /// <paramref name="most"/>.</summary>
    private static DockShares.Place Place(double least, double most = double.PositiveInfinity) => new(least, 38, most);

    /// <summary>The Live Visual Tree's place over a game: its bars and three rows in reach, its charts and rows at most.</summary>
    private static readonly DockShares.Place Tree = Place(176, 420);

    /// <summary>The Properties window with nothing chosen: its header, and its one line of words at most, whole or not at all.</summary>
    private static readonly DockShares.Place Empty = Place(38, 70) with { Whole = true };

    [Fact]
    public void A_sides_places_share_its_height_by_what_each_shows_holding_each_least() => Cases.All(
        ("An empty state takes its words' height alone, the place with work to show the rest, however tall the side", () =>
        {
            Assert.Equal(900 - 70, DockShares.Halves(900, Tree, Empty, share: null).Top);
            Assert.Equal(400 - 70, DockShares.Halves(400, Tree, Empty, share: null).Top);
        }),
        ("A short list takes its rows' height where that is under half, places with all to show taking half each", () =>
        {
            Assert.Equal(150, DockShares.Halves(600, Place(38, 150), Place(38), share: null).Top);
            Assert.Equal(300, DockShares.Halves(600, Place(38), Place(38), share: null).Top);
        }),
        ("Where the least does not leave the empty state its words whole, they go, never cut, the least taking the room", () =>
        {
            (double top, double leastTop, double leastUnder) = DockShares.Halves(230, Tree, Empty, share: null);
            Assert.Equal((192, 176, 38), (top, leastTop, leastUnder));
            Assert.Equal(176, DockShares.Halves(230, Tree, Empty with { Whole = false }, share: null).Top);
        }),
        ("Words taller than half the side go whole or not at all, the other place taking the rest", () =>
        {
            Assert.Equal(151 - 38, DockShares.Halves(151, Place(38), Place(38, 126) with { Whole = true }, share: null).Top);
            Assert.Equal(38, DockShares.Halves(151, Place(38, 126) with { Whole = true }, Place(38), share: null).Top);
        }),
        ("A person's split stands, held within both leasts, even where it cuts an empty state's words", () =>
        {
            Assert.Equal(180, DockShares.Halves(600, Tree, Empty, share: 0.3).Top);
            Assert.Equal(176, DockShares.Halves(600, Tree, Empty, share: 0.1).Top);
            Assert.Equal(600 - 38, DockShares.Halves(600, Tree, Empty, share: 0.99).Top);
            Assert.Equal(550, DockShares.Halves(600, Tree, Empty, share: 550.0 / 600).Top);
        }),
        ("A side too short for both leasts keeps both headers, what each keeps past its header giving way alike", () =>
        {
            (double top, double leastTop, double leastUnder) = DockShares.Halves(150, Tree, Place(100), share: null);
            Assert.True(leastTop >= 38 && leastUnder >= 38 && Math.Abs(leastTop + leastUnder - 150) < 0.001 && top >= leastTop,
                $"The leasts held at {leastTop:0.#} and {leastUnder:0.#} in 150, the upper {top:0.#}");
        }));
}
