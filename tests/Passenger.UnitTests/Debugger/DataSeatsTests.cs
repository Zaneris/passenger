using Passenger.Debugger;

namespace Passenger.UnitTests.Debugger;

/// <summary>Which data breakpoints are watched where more places are asked for than the processor watches (#4183).</summary>
public sealed class DataSeatsTests
{
    /// <summary>Places asked for in turn, a capital one watched already: of five, the one new is left out wherever it stands, and none watched is.</summary>
    [Theory]
    [InlineData("aBCDE", "BCDE")]
    [InlineData("BCaDE", "BCDE")]
    [InlineData("BCDEa", "BCDE")]
    [InlineData("abCDE", "CDEa")]
    [InlineData("abcde", "abcd")]
    [InlineData("aaBBCCDD", "BCDa")]
    [InlineData("aBC", "BCa")]
    public void Those_watched_keep_their_seats_and_the_rest_are_given_in_turn(string asked, string given) =>
        Assert.Equal(given, string.Concat(DataSeats.Given([.. asked.Select(place => (place, char.IsUpper(place)))], 4).Order()));
}
