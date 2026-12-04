using Passenger.App.Welcome;
using Passenger.TestTables;

namespace Passenger.UnitTests.Theme;

/// <summary>The first start's one layout of picture cards, as each room gives it: two across, the theme's third under them,
/// as large as keeps both questions' cards in the room; one across in a tall narrow room; never past the widest a picture
/// holds sharp; and in a room too small for a card that reads, as many across as the width holds at the least, the page
/// scrolling.</summary>
public sealed class CardFitTests
{
    /// <summary>A card as the first start's are: a picture of 0.625 its width, 20 across round it, 70 above and below.</summary>
    private static readonly CardShape Shape = new(0.625, 20, 70);

    /// <summary>The theme's three cards, and dark or light's two with their small choice under them.</summary>
    private static readonly (int Cards, double Beside)[] Questions = [(3, 144), (2, 192)];

    private const double Gap = 20;
    private const double Widest = 956;
    private const double Least = 180;

    [Fact]
    public void Cards_take_the_largest_size_whose_rows_fit_two_across_at_most_never_past_the_widest_and_scroll_only_below_the_least()
    {
        Cases.Each(new (string Holds, double Width, double Height, int Across, double Card, bool Fits)[]
        {
            ("a landscape room takes two across, the third under them, both questions' rows filling its height", 1336, 776, 2, 397.6, true),
            ("a tall narrow room takes one across, as wide as the room", 576, 1800, 1, 576, true),
            ("a room larger than any card needs draws each at the widest, two across on the tie", 4000, 4000, 2, Widest, true),
            ("a room too short for a card that reads takes as many across as its width holds at the least", 576, 300, 2, 278, false),
        }, row =>
        {
            CardRowsFit fit = CardFit.Of(Questions, row.Width, row.Height, Gap, Shape, Widest, Least);
            Assert.True(fit.Across == row.Across && Math.Abs(fit.Width - row.Card) < 0.1,
                $"A room of {row.Width} by {row.Height} lays {fit.Across} across at {fit.Width:0.0}, where {row.Across} across at {row.Card} is its largest whole");
            Assert.True(fit.RowWidth(Gap) <= row.Width + 0.01, $"A row {fit.RowWidth(Gap):0.0} wide runs past the room's {row.Width}");
            if (row.Fits)
            {
                foreach ((int cards, double beside) in Questions)
                {
                    int rows = (cards + fit.Across - 1) / fit.Across;
                    double tall = (rows * Shape.HeightAt(fit.Width)) + ((rows - 1) * Gap) + beside;
                    Assert.True(tall <= row.Height + 0.01, $"A question of {cards} cards stands {tall:0.0} tall in a room {row.Height} tall, so it scrolls");
                }
            }
        }, row => row.Holds);
    }
}
