namespace Passenger.Tests;

/// <summary>A list, in every view, and what is dragged and scrolled in it, answered as Windows does (<see cref="Win32Asked"/>): a class of their own, as classes are dealt to processes and these take minutes.</summary>
[Collection(Beside.Name)]
public sealed class Win32ListAnswersTests
{
    [Theory]
    [InlineData("getters")]
    [InlineData("asked-rows")]
    [InlineData("month-grids")]
    [InlineData("parts")]
    [InlineData("small")]
    [InlineData("nearest")]
    [InlineData("placed")]
    [InlineData("cell-places")]
    [InlineData("combo-heights")]
    [InlineData("making")]
    [InlineData("long-texts")]
    [InlineData("depths")]
    [InlineData("edit-rects")]
    [InlineData("group-folds")]
    [InlineData("group-hands")]
    [InlineData("families")]
    [InlineData("lists")]
    [InlineData("views")]
    [InlineData("view-boxes")]
    [InlineData("framed")]
    [InlineData("changes")]
    [InlineData("timers")]
    [InlineData("shifted")]
    [InlineData("wide")]
    [InlineData("group-keys")]
    [InlineData("scroll-menus")]
    [InlineData("scrolled")]
    [InlineData("settled")]
    [InlineData("drags")]
    [InlineData("sub-pictures")]
    public Task The_answers_windows_forms_runs_on_are_windows_own(string area) => Win32Asked.HoldAsync(area);
}
