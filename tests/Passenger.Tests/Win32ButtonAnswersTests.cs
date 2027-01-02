namespace Passenger.Tests;

/// <summary>Buttons, tips, links and bars, and all of them read from the right, answered as Windows does (<see cref="Win32Asked"/>): a class of their own, as classes are dealt to processes and these take minutes.</summary>
[Collection(Beside.Name)]
public sealed class Win32ButtonAnswersTests
{
    [Theory]
    [InlineData("theme-edges")]
    [InlineData("buttons")]
    [InlineData("shown-tips")]
    [InlineData("tips")]
    [InlineData("links")]
    [InlineData("turned")]
    [InlineData("blits")]
    [InlineData("patterned")]
    [InlineData("bars")]
    [InlineData("mirrored")]
    [InlineData("tasks")]
    [InlineData("stills")]
    [InlineData("tracks")]
    public Task The_answers_windows_forms_runs_on_are_windows_own(string area) => Win32Asked.HoldAsync(area);
}
