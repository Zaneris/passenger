using System.Text.Json;
using Passenger.Core;

namespace Passenger.App.Agents;

/// <summary>Passenger's entry as a configuration file holds it: the file, the program it names and the arguments after it,
/// and whether that program is there to run.</summary>
public sealed record AgentLink(string File, string Program, IReadOnlyList<string> Arguments, bool Stands)
{
    /// <summary>The folder the entry names to work in, where it names one after <c>--mcp-attach</c>.</summary>
    public string? Folder => Arguments is ["--mcp-attach", { Length: > 0 } folder, ..] ? folder : null;
}

/// <summary>What was found of one agent (<see cref="AgentStates.Read"/>): the program its command runs, whether a surface
/// of it is installed, Passenger's entry for every folder and for the folder asked about, and the files of its that did
/// not read, which are left alone.</summary>
public sealed record AgentState(AgentSurface Surface, string? Program, bool Installed, AgentLink? Everywhere, AgentLink? Project, IReadOnlyList<string> Unread)
{
    /// <summary>Whether an entry names a Passenger that is there, for every folder or this one.</summary>
    public bool Connected => Everywhere is { Stands: true } || Project is { Stands: true };

    /// <summary>Its own rules by names of Passenger's tools that are no tool's any more (<see cref="AgentRules"/>), a file each.</summary>
    public IReadOnlyList<AgentRulesFound> Rules { get; init; } = [];

    /// <summary>The entries naming a Passenger that is no longer there.</summary>
    public IReadOnlyList<AgentLink> Stale => [.. new[] { Everywhere, Project }.OfType<AgentLink>().Where(link => !link.Stands)];
}

/// <summary>The agents on a machine and what each holds of Passenger, read from their own files alone: nothing is run,
/// changed or sent. A read of files, so off the window's thread.</summary>
public static class AgentStates
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>Every agent of <see cref="AgentSurface.All"/> as found on the machine, with what its files for every
    /// folder and in <paramref name="folder"/> say of Passenger, its rules read where <paramref name="renames"/> are given.</summary>
    public static IReadOnlyList<AgentState> Read(AgentMachine machine, string? folder, AgentRenames? renames = null) =>
        [.. AgentSurface.All.Select(surface => Of(surface, machine, folder, renames))];

    /// <summary>One agent as found on the machine.</summary>
    public static AgentState Of(AgentSurface surface, AgentMachine machine, string? folder, AgentRenames? renames = null)
    {
        string? program = surface.Command is { } command ? machine.Command(command) ?? Programs.CommandIn(surface.InstalledIn(machine), command) : null;
        bool installed = program is not null || surface.Folders(machine).Any(Directory.Exists);
        List<string> unread = [];
        AgentLink? everywhere = null, project = null;
        foreach (AgentFile file in surface.Everywhere)
        {
            string path = file.Path(machine);
            if (Text(path, unread) is not { } text)
            {
                continue;
            }
            (AgentLink? found, AgentLink? local, bool read) = Links(path, text, file.Shape, folder, machine);
            if (!read)
            {
                unread.Add(path);
            }
            everywhere ??= found;
            project ??= local;
        }
        foreach (AgentProjectFile file in surface.Project)
        {
            if (folder is null)
            {
                break;
            }
            string path = InFolder(folder, file);
            if (Text(path, unread) is not { } text)
            {
                continue;
            }
            (AgentLink? found, _, bool read) = Links(path, text, file.Shape, null, machine);
            if (!read)
            {
                unread.Add(path);
            }
            project ??= found;
        }
        return new(surface, program, installed, everywhere, project, unread) { Rules = renames is null ? [] : RulesOf(surface, machine, folder, renames) };
    }

    /// <summary>The agent's rules by names of before, in each of its files that has some; one that does not read says nothing of them.</summary>
    private static IReadOnlyList<AgentRulesFound> RulesOf(AgentSurface surface, AgentMachine machine, string? folder, AgentRenames renames)
    {
        List<AgentRulesFound> found = [];
        foreach (AgentRuleFile file in surface.Rules)
        {
            string? path = file.Everywhere?.Invoke(machine) ?? (folder is not null && file.Project is { } below ? InFolder(folder, below) : null);
            // A home opened as the project is one file of the two, the person's own.
            if (path is not null && !found.Any(had => PathNames.Same(had.Path, path)) && Text(path, []) is { } text
                && AgentRules.Anew(text, file.Shape, renames).Found is { Count: > 0 } rules)
            {
                found.Add(new AgentRulesFound(file, path, file.Project is not null, rules));
            }
        }
        return found;
    }

    /// <summary>Where a project's file lies in a folder.</summary>
    public static string InFolder(string folder, AgentProjectFile file) => InFolder(folder, file.Path);

    private static string InFolder(string folder, string path) => Path.Combine([folder, .. path.Split('/')]);

    /// <summary>A file's text; null where there is no such file, or it cannot be read, which <paramref name="unread"/> takes.</summary>
    private static string? Text(string path, List<string> unread)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            unread.Add(path);
            return null;
        }
    }

    /// <summary>Passenger's entry in a file's text, and in Claude Code's the one added for <paramref name="folder"/>
    /// alone; not read where the text is none of its shape's.</summary>
    private static (AgentLink? Found, AgentLink? Local, bool Read) Links(string path, string text, EntryShape shape, string? folder, AgentMachine machine)
    {
        AgentLink? Link((string Program, IReadOnlyList<string> Arguments)? entry) =>
            entry is { } named ? new(path, named.Program, named.Arguments, Stands(named.Program, machine)) : null;
        if (shape == EntryShape.Toml)
        {
            return TomlTables.WrittenOtherwise(text, "mcp_servers", AgentSurface.Server) ? (null, null, false) : (Link(InToml(text)), null, true);
        }
        if (text.AsSpan().Trim().IsEmpty)
        {
            return (null, null, true);
        }
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, Lenient);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, null, false);
            }
            return shape switch
            {
                EntryShape.OpenCode => (Link(OpenCodeEntry(JsonMembers.Object(JsonMembers.Object(JsonMembers.Object(root, "mcp"), "servers"), AgentSurface.Server))
                    ?? OpenCodeEntry(JsonMembers.Object(JsonMembers.Object(root, "mcp"), AgentSurface.Server))), null, true),
                EntryShape.ClaudeJson => (Link(Served(root)), Link(Served(ProjectOf(root, folder))), true),
                _ => (Link(Served(root)), null, true),
            };
        }
        catch (JsonException)
        {
            return (null, null, false);
        }
    }

    /// <summary>The entry under an object's <c>mcpServers</c>: its command and arguments.</summary>
    private static (string, IReadOnlyList<string>)? Served(JsonElement? holder) =>
        JsonMembers.Object(JsonMembers.Object(holder, "mcpServers"), AgentSurface.Server) is { } entry && JsonMembers.Text(entry, "command") is { Length: > 0 } command
            ? (command, JsonMembers.Texts(entry, "args")) : null;

    /// <summary>An OpenCode entry: its command's first word and the rest.</summary>
    private static (string, IReadOnlyList<string>)? OpenCodeEntry(JsonElement? entry) =>
        JsonMembers.Texts(entry, "command") is { Count: > 0 } words && words[0].Length > 0 ? (words[0], [.. words.Skip(1)]) : null;

    /// <summary>Claude Code's own record of a folder, under <c>projects</c> by the folder's path as it wrote it.</summary>
    private static JsonElement? ProjectOf(JsonElement root, string? folder)
    {
        if (folder is null)
        {
            return null;
        }
        foreach (JsonProperty project in JsonMembers.Properties(root, "projects"))
        {
            if (project.Value.ValueKind == JsonValueKind.Object && Path.IsPathFullyQualified(project.Name) && IsFolder(Path.GetFullPath(project.Name), folder))
            {
                return project.Value;
            }
        }
        return null;
    }

    /// <summary>Whether a path as an agent wrote it is the folder: as written, or once its links are followed where it
    /// ends in the folder's name.</summary>
    private static bool IsFolder(string written, string folder) =>
        PathNames.Same(written, folder)
        || PathNames.Same(Path.GetFileName(Path.TrimEndingDirectorySeparator(written)), Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)))
            && PathNames.Same(PathNames.Canonical(written), folder);

    /// <summary>The entry of a TOML text's <c>[mcp_servers.passenger]</c> table.</summary>
    private static (string, IReadOnlyList<string>)? InToml(string text) =>
        TomlTables.Find(text, "mcp_servers", AgentSurface.Server) is { } table && TomlTables.Text(text[table.Start..table.End], "command") is { Length: > 0 } command
            ? (command, TomlTables.Texts(text[table.Start..table.End], "args") ?? []) : null;

    /// <summary>Whether the program an entry names is there: its file, or for a bare name a command on the PATH.</summary>
    private static bool Stands(string program, AgentMachine machine) =>
        Path.IsPathFullyQualified(program) ? Programs.Runs(program) : machine.Command(program) is not null;
}
