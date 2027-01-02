using System.Globalization;
using Passenger.App.Mcp;
using Passenger.Core;

namespace Passenger.App.Agents;

/// <summary>Where an agent is connected: for every folder it works in, or for the open project alone, by a file in its
/// folder that everyone working there shares.</summary>
public enum AgentScope
{
    Everywhere,
    Project,
}

/// <summary>What an agent's command said of its version when it was asked: its major version, none where its answer told
/// none or it gave no answer.</summary>
public readonly record struct AgentVersion(int? Major);

/// <summary>What connecting or disconnecting an agent does, made before anything is done so it can be shown whole: the
/// agent's own commands, each a program with its arguments, run in <see cref="Folder"/> in turn; or one file with the text
/// it will hold as it was read, <see cref="Shown"/> being Passenger's entry in it and <see cref="Change"/> the same change
/// of whatever text the file holds as it is written (none: a file to make), which answers why not where that reads no more.
/// One whose file's entry waits on the agent's version names the file and <see cref="Asks"/> alone.</summary>
public sealed record AgentPlan(AgentSurface Surface, AgentScope Scope)
{
    public IReadOnlyList<IReadOnlyList<string>> Commands { get; init; } = [];

    public string? Folder { get; init; }

    public string? File { get; init; }

    /// <summary>The file as the person is shown it (<see cref="AgentMachine.Shown"/>).</summary>
    public string? FileShown { get; init; }

    /// <summary>The agent's command with the arguments that have it say its version, run in <see cref="Folder"/>, where
    /// the entry to write depends on it and nothing on disk tells it: asked only once the person chose to connect the
    /// agent, <see cref="Told"/> then making the plan from its answer.</summary>
    public IReadOnlyList<string>? Asks { get; init; }

    /// <summary>The plan once <see cref="Asks"/> was answered, or why there is none.</summary>
    public Func<AgentVersion, (AgentPlan? Plan, Words? Refused)>? Told { get; init; }

    public string? Text { get; init; }

    public string? Shown { get; init; }

    public Func<string?, (string? Text, Words? Problem)>? Change { get; init; }

    /// <summary>Whether it takes Passenger out of the agent's settings rather than putting it in.</summary>
    public bool Leaves { get; init; }

    /// <summary>What an undo of a project's file changed so is named by; null for its connecting's.</summary>
    public Words? Title { get; init; }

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
    /// neither where the agent has no such way in (<see cref="Everywhere"/>, <see cref="Project"/>). Runs nothing: where
    /// the entry depends on the agent's version and no file shows it, <paramref name="told"/> is what its command said when
    /// it was asked, and with none asked yet the plan is one that asks (<see cref="AgentPlan.Asks"/>).</summary>
    public static (AgentPlan? Plan, Words? Refused) Connect(AgentState state, AgentMachine machine, AgentSetup setup, AgentScope scope, string? folder, AgentVersion? told = null)
    {
        AgentSurface surface = state.Surface;
        if (scope == AgentScope.Project)
        {
            return folder is null ? (null, null)
                : InPlace(state, machine, scope, [.. surface.Project.Where(f => f.Entry is not null).Select(f => new Written(f.Shape, AgentStates.InFolder(folder, f), f.Entry!, f.Later))], setup, folder, told);
        }
        if (surface.NamesFolder && setup.Folder is null)
        {
            return (null, AgentWords.AgentNeedsFolder(surface.Name));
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
        return files.Length == 0 && surface.Command is { } command ? (null, AgentWords.AgentNeedsCommand(surface.Name, command)) : InPlace(state, machine, scope, files, setup, null, told);
    }

    /// <summary>The plans that write an agent's rules by names of before anew, a file each, its rules shown as the lines of a change.</summary>
    public static IReadOnlyList<AgentPlan> Rules(AgentState state, AgentMachine machine, AgentRenames renames, string? folder) => [.. state.Rules.Select(found =>
        new AgentPlan(state.Surface, found.InProject ? AgentScope.Project : AgentScope.Everywhere)
        {
            File = found.Path, FileShown = machine.Shown(found.Path, folder), Title = AgentWords.RulesAnewAsked(state.Surface.Name),
            Shown = string.Join('\n', found.Rules.GroupBy(rule => rule.List).SelectMany(list => (string[])[$"{list.Key}:", .. list.SelectMany(Lines).Distinct(StringComparer.Ordinal)])),
            Change = now => now is null ? (null, null) : AgentRules.Anew(now, found.File.Shape, renames) is var anew ? (anew.Text, anew.Problem) : default,
        })];

    /// <summary>A rule's lines of the change that writes it anew: itself taken out, unless it stays, and those in its place.</summary>
    private static IEnumerable<string> Lines(AgentRule rule) => [.. rule.Anew.Contains(rule.Written) ? [] : (string[])[$"- {rule.Written}"],
        .. rule.Anew.Where(anew => anew != rule.Written).Select(anew => $"+ {anew}")];

    /// <summary>The major version a command's answer names, the first number in it with a part after a dot ("1.4.2",
    /// "opencode v2.0.1"); null where it names none.</summary>
    public static int? MajorIn(string said)
    {
        for (int at = 0; at < said.Length; at++)
        {
            if (!char.IsAsciiDigit(said[at]))
            {
                continue;
            }
            int end = at;
            while (end < said.Length && char.IsAsciiDigit(said[end]))
            {
                end++;
            }
            bool begins = at == 0 || !(said[at - 1] == '.' || char.IsAsciiDigit(said[at - 1]));
            if (begins && end + 1 < said.Length && said[end] == '.' && char.IsAsciiDigit(said[end + 1])
                && int.TryParse(said.AsSpan(at, end - at), NumberStyles.None, CultureInfo.InvariantCulture, out int major))
            {
                return major;
            }
            at = end;
        }
        return null;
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
            AgentPlan runs = new(surface, scope) { Commands = [[program, .. removes]], Folder = scope == AgentScope.Project ? folder : machine.Home, Leaves = true };
            return (runs, null);
        }
        EntryShape shape = surface.Everywhere.Where(f => PathNames.Same(f.Path(machine), link.File)).Select(f => f.Shape)
            .Concat(surface.Project.Where(f => folder is not null && PathNames.Same(AgentStates.InFolder(folder, f), link.File)).Select(f => f.Shape)).First();
        if (shape == EntryShape.ClaudeJson)
        {
            return (null, AgentWords.AgentNeedsCommand(surface.Name, surface.Command ?? string.Empty));
        }
        (string? text, bool unread) = Read(link.File);
        if (text is null)
        {
            return (null, unread ? AgentWords.AgentFileUnread(machine.Shown(link.File, folder), AgentWords.FileNotRead) : null);
        }
        (string? changed, Words? problem) = AgentConfigs.Without(text, shape);
        if (changed is null)
        {
            return (null, AgentWords.AgentFileUnread(machine.Shown(link.File, folder), problem ?? AgentWords.FileNotRead));
        }
        AgentPlan plan = new(surface, scope)
        {
            File = link.File, FileShown = machine.Shown(link.File, folder), Text = changed, Change = now => now is null ? (null, null) : AgentConfigs.Without(now, shape),
            Leaves = true,
        };
        return (plan, null);
    }

    /// <summary>A file Passenger's entry is written in: its shape, its path, and the setups its entry comes from.</summary>
    private sealed record Written(EntryShape Shape, string Path, Func<AgentSetup, string> Entry, Func<AgentSetup, string>? Later);

    /// <summary>A file changed in place: the first of <paramref name="files"/> that is there, else the first, which is made
    /// only in a project's <paramref name="folder"/>, an agent's own folder being the agent's to make first. Where two
    /// versions of the agent read the file in two shapes and it shows neither, the version is its command's to say.</summary>
    private static (AgentPlan? Plan, Words? Refused) InPlace(AgentState state, AgentMachine machine, AgentScope scope, Written[] files, AgentSetup setup, string? folder, AgentVersion? told)
    {
        AgentSurface surface = state.Surface;
        if (files.Length == 0)
        {
            return (null, null);
        }
        Written file = files.FirstOrDefault(f => File.Exists(f.Path), files[0]);
        if (folder is null && !Directory.Exists(Path.GetDirectoryName(file.Path)))
        {
            return (null, AgentWords.AgentNotStarted(surface.Name));
        }
        string shown = machine.Shown(file.Path, folder);
        (string? text, bool unread) = Read(file.Path);
        if (unread)
        {
            return (null, AgentWords.AgentFileUnread(shown, AgentWords.FileNotRead));
        }
        Func<AgentSetup, string> entry = file.Entry;
        if (file.Later is { } later)
        {
            bool? newer = AgentConfigs.WrittenForLater(text) ?? (told?.Major is { } major ? major >= surface.LaterFrom : null);
            if (newer is null && told is null && surface.SaysVersion is { } says && state.Program is { } program)
            {
                AgentPlan asks = new(surface, scope)
                {
                    File = file.Path, FileShown = shown, Folder = machine.Home, Asks = [program, .. says],
                    Told = answer => InPlace(state, machine, scope, files, setup, folder, answer),
                };
                return (asks, null);
            }
            if (newer is null)
            {
                return (null, AgentWords.AgentVersionUntold(surface.Name, shown));
            }
            entry = newer.Value ? later : entry;
        }
        string written = entry(setup);
        (string? changed, Words? problem) = AgentConfigs.With(text, file.Shape, written);
        if (changed is null)
        {
            return (null, AgentWords.AgentFileUnread(shown, problem ?? AgentWords.FileNotRead));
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
