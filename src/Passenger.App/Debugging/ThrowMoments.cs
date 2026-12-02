using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>What a stop on an exception offers of the moments that led to it, where its program recorded them: the moment it
/// was thrown and the recorded call it was thrown in, each a step back away (<see cref="Steps"/>), and the words offering
/// them. Whatever shows the stop's exception hosts it, running its steps by their actions.</summary>
/// <param name="Thrown">The moment the exception was thrown in the program's own code.</param>
/// <param name="Call">The recorded call it was thrown in; null where the recording keeps none.</param>
public sealed record ThrowMoments(DapMoment Thrown, DapMoment? Call)
{
    /// <summary>The actions that step back to the moments, the throw's first, and their titles.</summary>
    public static IReadOnlyList<(string Action, Words Title)> Steps { get; } =
    [
        (AppActions.StepBackToThrow, ActionTitles.StepBackToThrow),
        (AppActions.StepBackToThrowingCall, ActionTitles.StepBackToThrowingCall),
    ];

    /// <summary>The words offering the steps: that what led to the throw is recorded, and in which call it was thrown.</summary>
    public Words Said => Call is { } call ? DebuggingWords.ThrowRecordedIn(Words.Verbatim(call.Said.Format)) : DebuggingWords.ThrowRecorded;

    /// <summary>The exception's throw and its call among a stopped thread's moments, oldest first (<see cref="MomentSteps.Throw"/>).</summary>
    public static ThrowMoments? In(IReadOnlyList<DapMoment> moments) =>
        MomentSteps.Throw(moments) is { } found ? new ThrowMoments(moments[found.Thrown], found.Call is int at ? moments[at] : null) : null;
}
