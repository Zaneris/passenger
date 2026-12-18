namespace Passenger.UnitTests;

/// <summary>What runs after every other class, one class at a time with nothing beside it: a class whose work becomes
/// another thread's allocation, which beside the others could be a test's holding its code to what it allocates. One that
/// unloads a load context: once collected, each unloaded context's loader allocator empties the runtime's cast cache, and
/// the next thread whose cast misses it builds it again at the size it had, 98 KB at its largest. One that listens to an
/// event source in-process: each event any thread writes to it is told to the listener on that thread.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class Alone
{
    public const string Name = "Alone";
}
