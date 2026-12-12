using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>The states a container engine gives a container (<see cref="ContainerInfo.State"/>, inspect's State.Status,
/// Compose's ps), each named once as Docker and Podman write them, and the one reading of them into words that the
/// Containers window, its tips, its Details and an agent's tools share (<see cref="Said"/>).</summary>
[IdentifierHome]
public static class ContainerStates
{
    public const string Created = "created";
    public const string Running = "running";
    public const string Paused = "paused";
    public const string Restarting = "restarting";
    public const string Removing = "removing";
    public const string Exited = "exited";
    public const string Dead = "dead";

    /// <summary>Podman's: made, and its runtime set up to start it.</summary>
    public const string Initialized = "initialized";

    /// <summary>Podman's: its process is being ended.</summary>
    public const string Stopping = "stopping";

    /// <summary>Podman's: its process ended, before Podman cleans up after it (exited then).</summary>
    public const string Stopped = "stopped";

    /// <summary>Podman's, for a state it could not read.</summary>
    public const string Unknown = "unknown";

    /// <summary>A state as a person reads it, in the language in force: each state Docker and Podman name in Passenger's
    /// words, Unknown where the engine gives none, and one a later engine adds, which no word of Passenger's names yet, as
    /// it gives it.</summary>
    [VerbatimWords("a state a later engine adds, which no word of Passenger's names yet")]
    public static Words Said(string? state) => (state ?? string.Empty).ToLowerInvariant() switch
    {
        "" or Unknown => ContainerWords.StateUnknown,
        Created => ContainerWords.StateCreated,
        Running => ContainerWords.StateRunning,
        Paused => ContainerWords.StatePaused,
        Restarting => ContainerWords.StateRestarting,
        Removing => ContainerWords.StateRemoving,
        Exited => ContainerWords.StateExited,
        Dead => ContainerWords.StateDead,
        Initialized => ContainerWords.StateInitialized,
        Stopping => ContainerWords.StateStopping,
        Stopped => ContainerWords.StateStopped,
        _ => Words.Verbatim(state ?? string.Empty),
    };

    /// <summary>A container's state as its row's tips say it: in Passenger's words, then how its last run ended where it
    /// exited or is restarting after a crash, its code as Linux, which runs its program, writes it.</summary>
    public static Words Told(ContainerInfo container) => container.ExitCode is { } code && container.State is Exited or Restarting
        ? ContainerWords.StateWithExitCode(Said(container.State), ExitCodes.Words(code, windows: false))
        : Said(container.State);

    /// <summary>How many of some containers stand in each state, as a Compose project's or an AppHost's row says it after
    /// its name ("Running (2) and Exited (1)"), in the order the states first come.</summary>
    public static Words Counted(IEnumerable<ContainerInfo> containers) =>
        Plural.Listed([.. containers.GroupBy(c => c.State, StringComparer.Ordinal).Select(g => ContainerWords.StateCount(Said(g.Key), g.Count()))]);
}
