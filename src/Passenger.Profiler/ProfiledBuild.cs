using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>What a profiled program's own assembly was built as: the build configuration (Debug), null where its build
/// wrote none into it, and whether the compiler optimized it, as a Debug build is not, so its times are not Release's.</summary>
public sealed record ProfiledBuild(string? Configuration, bool Optimized)
{
    /// <summary>What a program's assembly was built as; null for one named by no full path, or that does not read.</summary>
    public static ProfiledBuild? Of(string assembly) =>
        Path.IsPathFullyQualified(assembly) && AssemblyFacts.Read(assembly) is { } facts ? new ProfiledBuild(facts.Configuration, facts.Optimized) : null;
}
