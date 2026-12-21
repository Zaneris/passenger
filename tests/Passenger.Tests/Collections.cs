// Window tests run one at a time on Avalonia's one session thread whatever xunit does; as the assembly's one collection
// they also run one class after another, so no class's restores and projects are made beside another class's test.
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]

namespace Passenger.Tests;

/// <summary>What runs beside nothing: a class with a test that holds what it tests to a wall-clock time or CPU sampling
/// rate (a key's, a frame's, a diff's, how soon the window answered, a profile's samples, an unscaled evaluation timeout)
/// or touches host-wide state that cannot share the machine. These run after the rest, one class at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class Alone
{
    public const string Name = "Alone";
}

/// <summary>What runs alone inside its own test process (nothing beside it in the same CLR, so thread allocations, GC
/// state, thread-pool bounds, process environment variables and window debug sessions stay its own), while other OS test
/// processes may run concurrently locally (treated as <see cref="Alone"/> on CI).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ProcessAlone
{
    public const string Name = "ProcessAlone";
}

/// <summary>What runs beside the window tests, one class after another: a class that opens no window and waits on
/// nothing of the headless session's, changes nothing the process shares (its PATH, its environment, a setting), and
/// holds nothing to a time, a call's included, so a machine busy with the window tests only lengthens it; its time then
/// hides beside theirs.</summary>
[CollectionDefinition(Name)]
public sealed class Beside
{
    public const string Name = "Beside";
}
