using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>What a stop on an exception offers of the moments that led to it, where its program recorded them: the moment it
/// was thrown and the recorded call it was thrown in, each a step back away (<see cref="Steps"/>), which the exception's
/// card offers first (<see cref="ExceptionCard.Offers"/>), running them by their actions. A throw where the program stopped
/// (<see cref="AtStop"/>) is the stop itself, which shows more of it than its moment kept: the card at the stop offers no
/// step back to it.</summary>
/// <param name="Thrown">The moment the exception was thrown in the program's own code.</param>
/// <param name="Call">The recorded call it was thrown in; null where the recording keeps none.</param>
public sealed record ThrowMoments(DapMoment Thrown, DapMoment? Call)
{
    /// <summary>Whether the exception was thrown where the program stopped, in the stop's frame at its statement, so the stop
    /// stands at the throw with the frame's values as it was thrown.</summary>
    public bool AtStop { get; init; }

    /// <summary>The actions that step back to the moments, the throw's first, and their titles.</summary>
    public static IReadOnlyList<(string Action, Words Title)> Steps { get; } =
    [
        (AppActions.StepBackToThrow, ActionTitles.StepBackToThrow),
        (AppActions.StepBackToThrowingCall, ActionTitles.StepBackToThrowingCall),
    ];

    /// <summary>Whether it offers the step back of <paramref name="action"/>: the throw's only where it is not the stop, the
    /// call's only where the recording keeps it.</summary>
    public bool Offers(string action) => action == AppActions.StepBackToThrowingCall ? Call is not null : !AtStop;

    /// <summary>The same moments, where the program stopped at <paramref name="stop"/> (its top frame of the program's own
    /// code): the throw at the stop where it stands at the stop's statement, in its file, line and column.</summary>
    public ThrowMoments At(DapStackFrame? stop) => this with
    {
        AtStop = stop is { Source.Path: { } path } && Thrown.Place.Source?.Path is { } thrownIn && PathNames.Same(path, thrownIn)
            && (Thrown.Place.Line, Thrown.Place.Column) == (stop.Line, stop.Column),
    };

    /// <summary>The exception's throw and its call among a stopped thread's moments, oldest first (<see cref="MomentSteps.Throw"/>).</summary>
    public static ThrowMoments? In(IReadOnlyList<DapMoment> moments) =>
        MomentSteps.Throw(moments) is { } found ? new ThrowMoments(moments[found.Thrown], found.Call is int at ? moments[at] : null) : null;
}
