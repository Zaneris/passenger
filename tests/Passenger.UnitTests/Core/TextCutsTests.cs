using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>A text cut short where it runs long keeps to its length, mark and all, and is cut at a whole character.</summary>
public sealed class TextCutsTests
{
    [Fact]
    public void A_long_text_is_cut_to_its_length_with_its_mark_at_a_whole_character() => Cases.Each(
    [
        ("short enough", 12, "…", "short enough"),
        ("one too long", 11, "…", "one too lo…"),
        ("one too long", 11, "...", "one too ..."),
        ("ab\U0001F600cd", 4, "…", "ab…"),
        ("abe\u0301x", 4, "…", "ab…"),
        ("abe\u0301x", 5, "…", "abe\u0301x"),
    ], row =>
    {
        string cut = TextCuts.To(row.Item1, row.Item2, row.Item3);
        Assert.True(cut == row.Item4, $"'{row.Item1}' cut to {row.Item2} reads '{cut}', where '{row.Item4}' keeps every character whole within the length");
    });
}
