namespace Passenger.App.Agents;

/// <summary>Which of the agents found are to be offered to be connected, by the names the offers before are kept by
/// (<see cref="KeyOf"/>): each once, and once more as the command of one offered by its app's folder alone first comes.</summary>
public static class AgentOffers
{
    /// <summary>What follows the id of an agent named, or looked for since, with only a folder of its there.</summary>
    private const string FolderAlone = "#folder";

    /// <summary>What follows the id of an agent named with its command there.</summary>
    private const string WithCommand = "#command";

    /// <summary>What an offer of an agent is kept by: its id and whether its command was there or only its app's folder, its id
    /// alone for one that has no command, as 0.5.12 and before kept every agent; for one whose settings name a Passenger
    /// that is gone, its id and that path.</summary>
    public static string KeyOf(AgentState state) => state.Stale is [{ } stale, ..] ? $"{state.Surface.Id}:{stale.Program}"
        : state.Surface.Command is null ? state.Surface.Id : state.Surface.Id + (state.Program is null ? FolderAlone : WithCommand);

    /// <summary>Whether an agent is to be offered: it never was as it is found now, or its command has come since. One kept by
    /// its id alone may have been offered with its command, so it is offered again only where a look since found the command
    /// missing (<see cref="Missing"/>).</summary>
    public static bool Asks(IReadOnlyCollection<string> offered, AgentState state)
    {
        string id = state.Surface.Id;
        return !Holds(offered, KeyOf(state)) && (state.Stale.Count > 0
            || (state.Program is null ? !Holds(offered, id) && !Holds(offered, id + WithCommand) : !Holds(offered, id) || Holds(offered, id + FolderAlone)));
    }

    /// <summary>What is to be kept of the agents kept by their id alone whose command is not there now: that they were found
    /// without it, so it can only come after.</summary>
    public static IReadOnlyList<string> Missing(IReadOnlyCollection<string> offered, IEnumerable<AgentState> found) =>
        [.. found.Where(a => a is { Program: null, Surface.Command: not null } && Holds(offered, a.Surface.Id) && !Holds(offered, a.Surface.Id + FolderAlone))
            .Select(a => a.Surface.Id + FolderAlone)];

    private static bool Holds(IReadOnlyCollection<string> offered, string key) => offered.Contains(key, StringComparer.Ordinal);
}
