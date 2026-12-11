using Passenger.App;

namespace Passenger.UnitTests.Docking;

/// <summary>A row of tabs short of room, laid as each overflowing row lays them: six tabs ten wide, room for three and Hidden
/// Tabs, each layout kept as a row keeps it.</summary>
public sealed class TabsInSightTests
{
    private static readonly string[] Six = ["A", "B", "C", "D", "E", "F"];

    /// <summary>The row laid with <paramref name="open"/> open in a room so long, kept for the next: the tabs standing whole,
    /// in their order, and the one cut at its end ("" for none).</summary>
    private static (string Whole, string Cut) Lay(TabsInSight sight, string[] tabs, string? open, double room = 40, bool fills = true, double lead = 4)
    {
        TabsInSight.Fitted fitted = sight.Fit(tabs, [.. tabs.Select(_ => 10.0)], [.. tabs.Select(_ => lead)], open is null ? -1 : Array.IndexOf(tabs, open), room, 5, fills);
        string[] whole = [.. tabs.Where((_, i) => fitted.Standing[i])];
        sight.Saw(tabs, whole);
        return (string.Join("", whole), fitted.Cut < 0 ? "" : tabs[fitted.Cut]);
    }

    [Fact]
    public void A_row_short_of_room_keeps_its_tabs_as_one_is_chosen_and_fills_its_room() => Cases.All(
        ("Choosing among the tabs whole moves none, and one chosen from out of sight comes in for the one opened longest ago", () =>
        {
            TabsInSight sight = new();
            Assert.Equal(("ABC", "D"), Lay(sight, Six, "A"));
            Assert.Equal(("ABC", "D"), Lay(sight, Six, "C"));
            Assert.Equal(("ABC", "D"), Lay(sight, Six, "B"));
            Assert.Equal(("BCF", "A"), Lay(sight, Six, "F"));
            Assert.Equal(("BCF", "A"), Lay(sight, Six, "C"));
        }),
        ("A row that fills no room, an edge's, names only the tabs whole where they last stood, however long it is", () =>
        {
            TabsInSight sight = new();
            Lay(sight, Six, "A");
            Lay(sight, Six, "E");
            Assert.Equal(("ABE", ""), Lay(sight, Six, null, room: 100, fills: false));
            Assert.Equal(("ABE", "C"), Lay(sight, Six, "A"));
        }),
        ("A tab new to the row comes in its order for the last never opened, and all stand where all fit", () =>
        {
            TabsInSight sight = new();
            Lay(sight, Six, "A");
            Assert.Equal(("AGB", "C"), Lay(sight, ["A", "G", .. Six[1..]], "A"));
            Assert.Equal(("AGBCDEF", ""), Lay(sight, ["A", "G", .. Six[1..]], "A", room: 100));
        }),
        ("The next tab stands cut at the row's end only where its icon shows whole, else it goes whole behind Hidden Tabs", () =>
        {
            Assert.Equal(("ABC", "D"), Lay(new TabsInSight(), Six, "A", lead: 5));
            Assert.Equal(("ABC", ""), Lay(new TabsInSight(), Six, "A", lead: 6));
        }));
}
