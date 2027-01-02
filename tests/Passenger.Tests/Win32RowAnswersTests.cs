namespace Passenger.Tests;

/// <summary>Calendars, boxes that drop down, grids and trees, answered as Windows does (<see cref="Win32Asked"/>): a class of their own, as classes are dealt to processes and these take minutes.</summary>
[Collection(Beside.Name)]
public sealed class Win32RowAnswersTests
{
    [Theory]
    [InlineData("dates")]
    [InlineData("paging")]
    [InlineData("calendar-steps")]
    [InlineData("sentences")]
    [InlineData("from-right")]
    [InlineData("datewords")]
    [InlineData("combos")]
    [InlineData("grids")]
    [InlineData("trees")]
    public Task The_answers_windows_forms_runs_on_are_windows_own(string area) => Win32Asked.HoldAsync(area);
}
