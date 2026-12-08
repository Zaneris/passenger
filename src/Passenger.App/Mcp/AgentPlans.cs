using Passenger.Core;

namespace Passenger.App.Mcp;

/// <summary>Where an agent is connected: for every folder it works in, or for the open project alone, by a file in its
/// folder that everyone working there shares.</summary>
public enum AgentScope
{
    Everywhere,
    Project,
}

/// <summary>What connecting or disconnecting an agent does, made before anything is done so it can be shown whole: the
/// agent's own commands, each a program with its arguments, run in <see cref="Folder"/> in turn; or one file with the text
/// it will hold as it was read, <see cref="Shown"/> being Passenger's entry in it and <see cref="Change"/> the same change
/// of whatever text the file holds as it is written (none: a file to make), which answers why not where that reads no more.</summary>
public sealed record AgentPlan(AgentSurface Surface, AgentScope Scope)
{
    public IReadOnlyList<IReadOnlyList<string>> Commands { get; init; } = [];

    public string? Folder { get; init; }

    public string? File { get; init; }

    /// <summary>The file as the person is shown it (<see cref="AgentMachine.Shown"/>).</summary>
    public string? FileShown { get; init; }

    public string? Text { get; init; }

    public string? Shown { get; init; }

    public Func<string?, (string? Text, Words? Problem)>? Change { get; init; }

    /// <summary>Whether the file is one of the open project's, written as the window writes its files.</summary>
    public bool InProject => Scope == AgentScope.Project && File is not null;
}

/// <summary>The plans that connect an agent to this copy of Passenger and disconnect it (<see cref="AgentPlan"/>), from what
/// was found of it (<see cref="AgentState"/>): its own add command where it has one that writes the entry Settings › Agents
/// gives and its command is there, else its file changed in place, Passenger's entry alone; refused, saying why, where a
/// file does not read or what to write cannot be told. Reads the files it would change, so off the window's thread.</summary>
public static class AgentPlans
{
    /// <summary>Whether the agent can be connected for every folder at all, by its command or its file.</summary>
    public static bool Everywhere(AgentSurface surface) => surface.Adds is not null || surface.Everywhere.Any(file => file.Entry is not null);

    /// <summary>Whether the agent reads a file of a project's that Passenger writes.</summary>
    public static bool Project(AgentSurface surface) => surface.Project.Any(file => file.Entry is not null);

    /// <summary>The plan that connects an agent, over a stale entry too; null with why where it is refused, and with
    /// neither where the agent has no such way in (<see cref="Everywhere"/>, <see cref="Project"/>).</summary>
    public static (AgentPlan? Plan, Words? Refused) Connect(AgentState state, AgentMachine machine, AgentSetup setup, AgentScope scope, string? folder)
    {
        AgentSurface surface = state.Surface;
        if (scope == AgentScope.Project)
        {
            return folder is null ? (null, null)
                : InPlace(surface, scope, [.. surface.Project.Where(f => f.Entry is not null).Select(f => new Written(f.Shape, AgentStates.InFolder(folder, f), f.Entry!, f.Later))], machine, setup, folder);
        }
        if (surface.NamesFolder && setup.Folder is null)
        {
            return (null, McpWords.AgentNeedsFolder(surface.Name));
        }
        if (surface.Adds is { } adds && state.Program is { } program)
        {
            List<IReadOnlyList<string>> commands = [];
            if (state.Everywhere is { } link && PathNames.Same(link.File, surface.Everywhere[0].Path(machine)) && surface.Removes is { } removes)
            {
                commands.Add([program, .. removes]);
            }
            commands.Add([program, .. adds(setup)]);
            AgentPlan runs = new(surface, scope) { Commands = commands, Folder = machine.Home };
            return (runs, null);
        }
        Written[] files = [.. surface.Everywhere.Where(f => f.Entry is not null).Select(f => new Written(f.Shape, f.Path(machine), f.Entry!, f.Later))];
        return files.Length == 0 && surface.Command is { } command ? (null, McpWords.AgentNeedsCommand(surface.Name, command)) : InPlace(surface, scope, files, machine, setup, null);
    }

    /// <summary>The plan that takes Passenger's entry out where <paramref name="scope"/> has one; null with why where it is
    /// refused, and with neither where there is none to take out.</summary>
    public static (AgentPlan? Plan, Words? Refused) Disconnect(AgentState state, AgentMachine machine, AgentScope scope, string? folder)
    {
        AgentSurface surface = state.Surface;
        if ((scope == AgentScope.Everywhere ? state.Everywhere : state.Project) is not { } link)
        {
            return (null, null);
        }
        bool own = surface.Everywhere is [{ } first, ..] && PathNames.Same(link.File, first.Path(machine));
        if (own && surface.Adds is not null && surface.Removes is { } removes && state.Program is { } program)
        {
            AgentPlan runs = new(surface, scope) { Commands = [[program, .. removes]], Folder = scope == AgentScope.Project ? folder : machine.Home };
            return (runs, null);
        }
        EntryShape shape = surface.Everywhere.Where(f => PathNames.Same(f.Path(machine), link.File)).Select(f => f.Shape)
            .Concat(surface.Project.Where(f => folder is not null && PathNames.Same(AgentStates.InFolder(folder, f), link.File)).Select(f => f.Shape)).First();
        if (shape == EntryShape.ClaudeJson)
        {
            return (null, McpWords.AgentNeedsCommand(surface.Name, surface.Command ?? string.Empty));
        }
        (string? text, bool unread) = Read(link.File);
        if (text is null)
        {
            return (null, unread ? McpWords.AgentFileUnread(machine.Shown(link.File, folder), McpWords.FileNotRead) : null);
        }
        (string? changed, Words? problem) = AgentConfigs.Without(text, shape);
        if (changed is null)
        {
            return (null, McpWords.AgentFileUnread(machine.Shown(link.File, folder), problem ?? McpWords.FileNotRead));
        }
        AgentPlan plan = new(surface, scope)
        {
            File = link.File, FileShown = machine.Shown(link.File, folder), Text = changed, Change = now => now is null ? (null, null) : AgentConfigs.Without(now, shape),
        };
        return (plan, null);
    }

    /// <summary>A file Passenger's entry is written in: its shape, its path, and the setups its entry comes from.</summary>
    private sealed record Written(EntryShape Shape, string Path, Func<AgentSetup, string> Entry, Func<AgentSetup, string>? Later);

    /// <summary>A file changed in place: the first of <paramref name="files"/> that is there, else the first, which is made
    /// only in a project's <paramref name="folder"/>, an agent's own folder being the agent's to make first.</summary>
    private static (AgentPlan? Plan, Words? Refused) InPlace(AgentSurface surface, AgentScope scope, Written[] files, AgentMachine machine, AgentSetup setup, string? folder)
    {
        if (files.Length == 0)
        {
            return (null, null);
        }
        Written file = files.FirstOrDefault(f => File.Exists(f.Path), files[0]);
        if (folder is null && !Directory.Exists(Path.GetDirectoryName(file.Path)))
        {
            return (null, McpWords.AgentNotStarted(surface.Name));
        }
        string shown = machine.Shown(file.Path, folder);
        (string? text, bool unread) = Read(file.Path);
        if (unread)
        {
            return (null, McpWords.AgentFileUnread(shown, McpWords.FileNotRead));
        }
        Func<AgentSetup, string> entry = file.Entry;
        if (file.Later is { } later)
        {
            if (AgentConfigs.WrittenForLater(text) is not { } newer)
            {
                return (null, McpWords.AgentVersionUntold(surface.Name, shown));
            }
            entry = newer ? later : entry;
        }
        string written = entry(setup);
        (string? changed, Words? problem) = AgentConfigs.With(text, file.Shape, written);
        if (changed is null)
        {
            return (null, McpWords.AgentFileUnread(shown, problem ?? McpWords.FileNotRead));
        }
        AgentPlan plan = new(surface, scope)
        {
            File = file.Path, FileShown = shown, Text = changed, Shown = written, Change = now => AgentConfigs.With(now, file.Shape, written),
        };
        return (plan, null);
    }

    /// <summary>A file's text, null where there is no such file; unread where the disk refuses the read.</summary>
    private static (string? Text, bool Unread) Read(string path)
    {
        try
        {
            return (File.Exists(path) ? File.ReadAllText(path) : null, false);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            return (null, true);
        }
    }
}
