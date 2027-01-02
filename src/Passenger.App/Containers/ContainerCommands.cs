using Passenger.Core;

namespace Passenger.App.Containers;

/// <summary>The <c>docker</c> words each of the Containers window's actions runs on a row, or why it cannot: a container's
/// own command, Compose's for a project or one of its services, and an image's, volume's or network's. The window's actions
/// and an agent's <c>container_act</c> both take them from here.</summary>
public static class ContainerCommands
{
    /// <summary>The actions an agent may name, and what each runs.</summary>
    public static readonly IReadOnlyList<string> AgentActions = ["start", "stop", "restart", "remove"];

    /// <summary>How long an action's command may take: as long as it does where it downloads or builds images, which only the person
    /// stops; any other is given five minutes.</summary>
    public static TimeSpan LimitOf(string action) => action is "pull" or "scale" ? Timeout.InfiniteTimeSpan : TimeSpan.FromMinutes(5);

    /// <summary>The words for an action on a row, or why it cannot run there, on the engine as it last answered.</summary>
    public static (IReadOnlyList<string>? Words, Words? WhyNot) For(string action, ContainerRow? row, EngineState? engine = null)
    {
        if (row is null || row.Kind == ContainerRowKind.Group)
        {
            return (null, ContainerWords.NothingAtAllChosen);
        }
        if (action == "pause" && engine is { IsWslc: true })
        {
            return (null, Refusals.WslcNoPause);
        }
        // No container yet: its Start goes through the run that left it unstarted, which starts it.
        if (row.LeftUnstarted && action != "start")
        {
            return (null, NotStarted(row));
        }
        if (row.Project is { } project)
        {
            List<string> words = [.. project.Arguments];
            // A service's name is a label's, never read as a flag (a "-v" would have rm remove its volumes).
            string[] services = row.Service is { } service ? ["--", service] : [];
            return action switch
            {
                "start" => ([.. words, "start", .. services], null),
                "stop" => ([.. words, "stop", .. services], null),
                "restart" => ([.. words, "restart", .. services], null),
                "pause" => (row.Containers.All(c => c.IsPaused) ? [.. words, "unpause", .. services] : [.. words, "pause", .. services], null),
                "remove" => services.Length > 0 ? ([.. words, "rm", "-f", "-s", .. services], null) : ([.. words, "down"], null),
                "pull" => project.ConfigFiles.Any(File.Exists) ? ([.. words, "pull", .. services], null) : (null, ContainerWords.ComposeFilesElsewhere(project.Name)),
                _ => (null, null),
            };
        }
        if (row.Container is { } container)
        {
            return action switch
            {
                "start" => (["start", container.Id], null),
                "stop" => (["stop", container.Id], null),
                "restart" => (["restart", container.Id], null),
                "pause" => container.IsPaused ? (["unpause", container.Id], null) : container.IsRunning ? (["pause", container.Id], null) : (null, Refusals.NotRunning(container.Name)),
                "remove" => (["rm", "-f", container.Id], null),
                "pull" => (["pull", container.Image], null),
                _ => (null, null),
            };
        }
        if (row.Object is { } thing)
        {
            return (action, thing.Kind) switch
            {
                ("remove", "image") => (["rmi", thing.Id], null),
                ("remove", "volume") => (["volume", "rm", thing.Name], null),
                ("remove", "network") => (["network", "rm", thing.Id], null),
                ("pull", "image") => thing.Name.Contains(':', StringComparison.Ordinal) || !thing.Name.All(char.IsAsciiHexDigitLower)
                    ? (["pull", thing.Name], null) : (null, ContainerWords.NamelessImage),
                _ => (null, ContainerWords.KindCannot(thing.Kind, action)),
            };
        }
        return (null, null);
    }

    /// <summary>Why an action would change nothing on a row as it was last read, for the window's to grey: a Start with all of it
    /// running, a Stop or a Pause with none; null where it would.</summary>
    public static Words? NothingToDo(string action, ContainerRow? row) => row is { Containers.Count: > 0 } ? action switch
    {
        "start" when row.Containers.All(c => c.IsRunning || c.IsPaused) => ContainerWords.RunsAlready(row.Name),
        "stop" or "pause" when !row.Containers.Any(c => c.IsRunning || c.IsPaused) => Refusals.NotRunning(row.Name),
        _ => null,
    } : null;

    /// <summary>How a service row its run left unstarted says what starts it.</summary>
    public static Words NotStarted(ContainerRow row) => Refusals.NotStarted(row.Name, ContainerRun.StartsService);

    /// <summary>The words a stage of the action says while it runs ("Stopping web…").</summary>
    public static Words Stage(string action, ContainerRow row) => ContainerWords.Doing(
        action == "pause" && row.Containers.All(c => c.IsPaused) ? "unpause" : action, action == "pull" ? row.Container?.Image ?? row.Name : row.Name);

    /// <summary>What the prune of a heading or an object's kind removes, in the question that asks first, and its words.</summary>
    public static (Words What, IReadOnlyList<string> Words) Prune(string kind) => kind switch
    {
        "image" or "Images" => (ContainerWords.PruneWhat("image"), ["image", "prune", "-f"]),
        "volume" or "Volumes" => (ContainerWords.PruneWhat("volume"), ["volume", "prune", "-f"]),
        "network" or "Networks" => (ContainerWords.PruneWhat("network"), ["network", "prune", "-f"]),
        _ => (ContainerWords.PruneWhat("container"), ["container", "prune", "-f"]),
    };
}
