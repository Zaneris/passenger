using System.Runtime.CompilerServices;
using Microsoft.Build.Framework;

namespace Passenger.Host;

/// <summary>What only MSBuild 17 (the .NET SDK 6's) and later say of a build as it goes: why a target was skipped, and the
/// place of a task. Each is read where the MSBuild loaded has it, else as nothing said, in a method of its own that is
/// never inlined: the runtime refuses a whole method that names a member its MSBuild lacks. The host names those members
/// nowhere else (HostMSBuildTests).</summary>
internal static class SaidByNewer
{
    /// <summary>Whether the MSBuild loaded is one of these, 17 or later.</summary>
    public static readonly bool Loaded = typeof(TaskStartedEventArgs).GetProperty(nameof(TaskStartedEventArgs.LineNumber)) is not null;

    /// <summary>The line and column a task stands at in its file; 0 and 0 where MSBuild does not say.</summary>
    public static (int Line, int Column) PlaceOf(TaskStartedEventArgs task) => Loaded ? Place(task) : (0, 0);

    /// <summary>The build a target skipped as failed before failed in; null for one skipped for another reason, and where
    /// MSBuild does not say.</summary>
    public static BuildEventContext? FailedIn(TargetSkippedEventArgs skipped) => Loaded ? FailedBefore(skipped) : null;

    /// <summary>The condition a target was skipped by, being false, as written and as evaluated; null for one skipped for
    /// another reason, and where MSBuild does not say.</summary>
    public static (string? Written, string? Evaluated)? FalseCondition(TargetSkippedEventArgs skipped) => Loaded ? Condition(skipped) : null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (int Line, int Column) Place(TaskStartedEventArgs task) => (task.LineNumber, task.ColumnNumber);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static BuildEventContext? FailedBefore(TargetSkippedEventArgs skipped) =>
        skipped.SkipReason == TargetSkipReason.PreviouslyBuiltUnsuccessfully ? skipped.OriginalBuildEventContext : null;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (string? Written, string? Evaluated)? Condition(TargetSkippedEventArgs skipped) =>
        skipped.SkipReason == TargetSkipReason.ConditionWasFalse ? (skipped.Condition, skipped.EvaluatedCondition) : null;
}
