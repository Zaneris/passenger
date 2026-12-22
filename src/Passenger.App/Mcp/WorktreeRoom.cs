using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>How many Passengers answer agents about other worktrees at once on a machine (<c>WorktreePassengers</c>), how
/// long each stays, and which makes room for another. Pure, but for the variable.</summary>
public static class WorktreeRoom
{
    /// <summary>The variable that gives <see cref="Idle"/> in milliseconds.</summary>
    [IdentifierHome]
    public const string IdleVariable = "PASSENGER_WORKTREE_IDLE_MS";

    /// <summary>How long one stays with no call: longer than a build or a test run an agent waits on between two, as a large
    /// solution's load costs it more than the memory does; a value in <see cref="IdleVariable"/> that is no whole number of
    /// milliseconds above 0 is fatal.</summary>
    public static TimeSpan Idle => EnvironmentValues.Milliseconds(IdleVariable, TimeSpan.FromMinutes(20));

    /// <summary>How long one not called may still be its agent's, thinking between two calls, and makes no room for another.</summary>
    public static readonly TimeSpan Resting = TimeSpan.FromMinutes(2);

    /// <summary>What one takes of a large solution, its language server's and its projects' reading with its own.</summary>
    private const long Each = 5L * 1024 * 1024 * 1024;

    /// <summary>How many run at once on a machine with this much memory, whichever agents' they are: as many as a quarter of
    /// it holds (<see cref="Each"/>), at least two, as two agents on one connection are the least there are, and at most
    /// four.</summary>
    public static int Most(long machine) => (int)Math.Clamp(machine / 4 / Each, 2, 4);

    /// <summary>Which of an agent's own makes room for another, by when each was last called and whether it is being called:
    /// the one unused longest, where it has rested (<see cref="Resting"/>); -1 where none has.</summary>
    public static int MakingRoom(IReadOnlyList<(bool Called, TimeSpan Unused)> running) =>
        Enumerable.Range(0, running.Count).Where(i => !running[i].Called && running[i].Unused >= Resting).OrderByDescending(i => running[i].Unused).FirstOrDefault(-1);
}
