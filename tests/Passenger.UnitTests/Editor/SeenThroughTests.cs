using Avalonia.Media;
using Passenger.App;
using Passenger.Editor;

namespace Passenger.UnitTests.Editor;

/// <summary>Shown whitespace's colour (<see cref="SeenThrough"/>) looks as its theme gives it on the editor's background, and
/// is as easy to see on a diff's changed word and on selected text (#3878).</summary>
public class SeenThroughTests
{
    [Fact]
    public void Whitespace_looks_as_given_on_the_background_and_is_seen_on_every_highlight() => Cases.All(
        ("Passenger's dark", () => Seen("#3D4659", "#0F131C", "#21584A", "#2A4785", "#3A4256", "#6A3346", "#22407F")),
        ("Passenger's light", () => Seen("#C9D0DC", "#FFFFFF", "#AEE5CB", "#B8CDFB", "#CDD3DE", "#F4B3BD", "#C9DBFF")),
        ("black on white and white on black", () => { Seen("#000000", "#FFFFFF", "#808080"); Seen("#FFFFFF", "#000000", "#808080"); }));

    [Fact]
    public void A_colour_see_through_already_or_its_grounds_own_is_left_as_it_is()
    {
        Color through = Color.Parse("#40FF0000");
        Assert.Equal(through, SeenThrough.Of(through, Colors.White));
        Assert.Equal(Colors.White, SeenThrough.Of(Colors.White, Colors.White));
    }

    private static void Seen(string whitespace, string background, params string[] highlights)
    {
        Color given = Color.Parse(whitespace);
        Color ground = Color.Parse(background);
        Color drawn = SeenThrough.Of(given, ground);
        Color plain = Color.FromUInt32(ThemeColours.Over(drawn.ToUInt32(), ground.ToUInt32()));
        Assert.True(Math.Max(Math.Abs(plain.R - given.R), Math.Max(Math.Abs(plain.G - given.G), Math.Abs(plain.B - given.B))) <= 1,
            $"Whitespace on the plain background is {plain}, not the theme's {given}");
        foreach (Color highlight in highlights.Select(Color.Parse))
        {
            double contrast = ThemeColours.Ratio(drawn.ToUInt32(), highlight.ToUInt32());
            Assert.True(contrast > 1.4, $"Whitespace over {highlight} has a contrast of {contrast:0.00}, so nobody sees it there");
        }
    }
}
