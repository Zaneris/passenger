namespace Passenger.Tests;

/// <summary>What is typed: in boxes, by programs and as it is completed, answered as Windows does (<see cref="Win32Asked"/>): a class of their own, as classes are dealt to processes and these take minutes.</summary>
[Collection(Beside.Name)]
public sealed class Win32TypingAnswersTests
{
    [Theory]
    [InlineData("completes")]
    [InlineData("typing")]
    [InlineData("steps")]
    [InlineData("rich")]
    [InlineData("rich-changes")]
    [InlineData("rich-breaks")]
    [InlineData("rich-fields")]
    [InlineData("rich-raised")]
    [InlineData("rich-heard")]
    [InlineData("rich-options")]
    [InlineData("rich-drags")]
    [InlineData("sendkeys")]
    public Task The_answers_windows_forms_runs_on_are_windows_own(string area) => Win32Asked.HoldAsync(area);
}
