using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>What a part of a run of several parts runs: a .NET project, a Node package's script by its own package manager,
/// that package's dependencies installed by it, a command, or a Compose application's services.</summary>
public enum RunPartKind
{
    Project,
    Script,
    Install,
    Command,
    Compose,
}

/// <summary>How a part of a run is known to be ready, which every part after it waits for: once it has started, once it has
/// ended with exit code 0 (a step), once a line of its output matches a pattern, once something listens at an address
/// (for a .NET part naming none, once its host says it has started), or for a Compose part once its services are up,
/// healthy where they check.</summary>
public enum ReadyWhen
{
    Started,
    Exited,
    Line,
    Listening,
    Healthy,
}

/// <summary>One part of a run of several parts, in the order they start: what it runs (<see cref="Kind"/>), what Run and
/// Debug do with it (<see cref="Action"/>: a .NET project Start debugs under Debug, as a Compose part's .NET services, any
/// other part runs either way; None leaves it), and for a .NET project the launch profile of its own it starts in, empty for its default. Paths are
/// canonical: a project's file, a script's or install's package.json, a command's folder.</summary>
public sealed record RunPart([property: KeptPath] string Project, ProjectLaunchAction? Action, string LaunchProfile)
{
    public RunPartKind Kind { get; init; }

    /// <summary>A script part's script of its package.json.</summary>
    public string Script { get; init; } = string.Empty;

    /// <summary>A command part's command line: its program, found as a terminal finds a command, and its arguments.</summary>
    public string Command { get; init; } = string.Empty;

    /// <summary>Where a command part runs (canonical); empty for the open folder.</summary>
    [KeptPath]
    public string Folder { get; init; } = string.Empty;

    /// <summary>A Compose part's files, the first the base and the rest its overrides, as <c>-f</c> gives them (canonical).</summary>
    [KeptPath]
    public List<string> ComposeFiles { get; init; } = [];

    /// <summary>A Compose part's services started, with what they depend on; none for every one its files start.</summary>
    public List<string> Services { get; init; } = [];

    /// <summary>A script part's arguments after its script, as one command line.</summary>
    public string Arguments { get; init; } = string.Empty;

    /// <summary>Variables its program is given, over its own configuration's for a .NET project.</summary>
    public Dictionary<string, string> Environment { get; init; } = [];

    public ReadyWhen Ready { get; init; }

    /// <summary>What <see cref="Ready"/> waits for: a line's pattern, or the address listened at (empty for a .NET part's host's own).</summary>
    public string ReadyText { get; init; } = string.Empty;

    /// <summary>A page opened in the browser once something answers there; empty for none beyond a .NET project's own.</summary>
    public string Browser { get; init; } = string.Empty;

    /// <summary>Its own name, which its console's tab is called; empty for its kind's (<see cref="RunsFile.NameOf"/>).</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>It as Visual Studio's file held it when read, which a change is written over; null for one not read from one.</summary>
    [JsonIgnore]
    public SolutionLaunchProject? Launch { get; init; }

    /// <summary>It as passenger-runs.json held it when read, whose members Passenger does not model a change keeps.</summary>
    [JsonIgnore]
    public JsonObject? Read { get; init; }

    /// <summary>Why it cannot run as its file says it (a kind or readiness this Passenger does not know); null when it can.</summary>
    [JsonIgnore]
    public string? Unread { get; init; }

    /// <summary>An entry of passenger-runs.json's parts that is no object (a string, a number), kept as written.</summary>
    [JsonIgnore]
    public JsonElement? NoObject { get; init; }

    /// <summary>Whether Visual Studio's multi-project launch profile can hold it: a .NET project with nothing of its own but
    /// its action and launch profile.</summary>
    [JsonIgnore]
    public bool FitsSolutionLaunch => Kind == RunPartKind.Project && Environment.Count == 0 && Ready == ReadyWhen.Started && Browser.Length == 0
        && Name.Length == 0 && Unread is null;
}

/// <summary>A run of several parts as a folder's passenger-runs.json holds it: its name and its parts in order, with its place
/// in the file (-1 for one made here) and what the file held of it, whose members Passenger does not model are kept.</summary>
public sealed record RunsFileRun(string Name, IReadOnlyList<RunPart> Parts)
{
    /// <summary>The run configurations run before its parts start, by their names, in order.</summary>
    public IReadOnlyList<string> Before { get; init; } = [];

    /// <summary>The run configurations run once its parts have ended, by their names, in order.</summary>
    public IReadOnlyList<string> After { get; init; } = [];

    public JsonObject? Read { get; init; }

    public int Index { get; init; } = -1;
}

/// <summary>A folder's <c>passenger-runs.json</c> at its top (docs/runs.md): the runs of several parts its team shares that
/// Visual Studio's <c>.slnLaunch</c> cannot hold, each a <c>name</c>, its <c>parts</c> in the order they start and the names
/// of the run configurations run <c>before</c> and <c>after</c> them, a part's
/// kind by the member naming what it runs (<c>project</c>, <c>script</c> with its <c>package</c>, <c>install</c>,
/// <c>command</c>, <c>compose</c> with its <c>services</c>), its paths from the folder in forward slashes. Read as JSON with comments, and written back as text where
/// each run stands (<see cref="JsonText.ItemsInPlace"/>), so a run unchanged keeps its every character.</summary>
public static class RunsFile
{
    public const string FileName = "passenger-runs.json";

    /// <summary>The format a Passenger writes and reads; a later one is refused, saying so.</summary>
    public const int Format = 1;

    private const string FormatKey = "passengerRuns";
    private const string RunsKey = "runs";
    private const string PartsKey = "parts";
    private const string BeforeKey = "before";
    private const string AfterKey = "after";

    /// <summary>The file of a folder's runs at its top, where a Passenger kept it before its .passenger held it.</summary>
    public static string PathIn(string folder) => Path.Combine(folder, FileName);

    /// <summary>Whether a path is a folder's file of runs, by its name.</summary>
    public static bool IsFile(ReadOnlySpan<char> path) => Path.GetFileName(path).Equals(FileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>A folder's runs as a file of them holds them (at its top, or in its .passenger), their paths read from the
    /// folder, with why where it cannot be read; none for no file. On any thread.</summary>
    public static (IReadOnlyList<RunsFileRun> Runs, Words? Problem) Read(string folder, string file) =>
        Files.Read(file, f => ReadFile(f, folder)) is { } read ? (read.Runs, read.Problem) : ([], null);

    /// <summary>The file's runs and why it does not read, kept by its stamp, so a read again reads only a file changed since.</summary>
    private sealed record FileRead(IReadOnlyList<RunsFileRun> Runs, Words? Problem);

    private static readonly FileMemo<FileRead> Files = new();

    private static FileRead ReadFile(string file, string folder)
    {
        string? text;
        try
        {
            text = FileText.Load(file)?.Text;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return new FileRead([], RunFileWords.FileUnread(FileName, SystemFailures.Of(unread)));
        }
        if (text is null)
        {
            return new FileRead([], RunFileWords.FileNotText(FileName));
        }
        (IReadOnlyList<RunsFileRun> runs, Words? problem) = Parse(text, folder);
        return new FileRead(runs, problem);
    }

    /// <summary>The runs a file's text holds, their paths read from the <paramref name="folder"/>; none with why for a text
    /// that is no object of runs, or of a later format. A run without a name, or a run's item that is no object, is passed
    /// over; a part this Passenger cannot read, one that is no object too, keeps its run, which says why it cannot start.</summary>
    public static (IReadOnlyList<RunsFileRun> Runs, Words? Problem) Parse(string text, string folder)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text.TrimStart('\uFEFF'), LenientJson.Document);
            JsonElement root = read.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ([], RunFileWords.NoRunsObject(FileName));
            }
            if (JsonMembers.Number(root, FormatKey) is > Format)
            {
                return ([], RunFileWords.LaterRunsFormat(FileName));
            }
            List<RunsFileRun> runs = [];
            IReadOnlyList<JsonElement> items = JsonMembers.Items(root, RunsKey);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].ValueKind != JsonValueKind.Object || JsonMembers.Text(items[i], "name") is not { Length: > 0 } name)
                {
                    continue;
                }
                List<RunPart> parts = [.. JsonMembers.Items(items[i], PartsKey).Select(p => p.ValueKind == JsonValueKind.Object ? PartOf(p, folder)
                    : new RunPart(string.Empty, ProjectLaunchAction.Start, string.Empty) { Kind = RunPartKind.Command, Unread = "it is no object of a part's members", NoObject = p.Clone() })];
                runs.Add(new RunsFileRun(name, parts)
                {
                    Before = JsonMembers.Texts(items[i], BeforeKey),
                    After = JsonMembers.Texts(items[i], AfterKey),
                    Read = JsonObject.Create(items[i].Clone()),
                    Index = i,
                });
            }
            return (runs, null);
        }
        catch (JsonException unreadable)
        {
            return ([], RunFileWords.FileNotJson(FileName, SystemFailures.Of(unreadable)));
        }
    }

    /// <summary>A part as its file writes it, its kind by the member naming what it runs.</summary>
    private static RunPart PartOf(JsonElement part, string folder)
    {
        string? action = JsonMembers.Text(part, "action");
        ProjectLaunchAction? known = action is null ? ProjectLaunchAction.Start : ActionOf(action);
        IReadOnlyList<string> compose = JsonMembers.Text(part, "compose") is { Length: > 0 } one ? [one] : JsonMembers.Texts(part, "compose");
        RunPartKind? defaulted = JsonMembers.Text(part, "install") is { Length: > 0 } ? RunPartKind.Install : compose.Count > 0 ? RunPartKind.Compose : null;
        (ReadyWhen ready, string readyText, string? unready) = ReadyOf(JsonMembers.Value(part, "readyWhen"), defaulted);
        RunPart read = new(string.Empty, known, JsonMembers.Text(part, "launchProfile") ?? string.Empty)
        {
            Name = JsonMembers.Text(part, "name") ?? string.Empty,
            Arguments = JsonMembers.Text(part, "arguments") ?? string.Empty,
            Environment = VariablesOf(JsonMembers.Object(part, "environment")),
            Ready = ready,
            ReadyText = readyText,
            Browser = JsonMembers.Text(part, "browser") ?? string.Empty,
            Read = JsonObject.Create(part.Clone()),
        };
        string? unread = known is null ? $"its action {action} is not one Passenger knows" : unready;
        if (JsonMembers.Text(part, "project") is { Length: > 0 } project)
        {
            return read with { Kind = RunPartKind.Project, Project = Named(project, folder), Unread = unread };
        }
        if (JsonMembers.Text(part, "script") is { Length: > 0 } script)
        {
            return JsonMembers.Text(part, "package") is { Length: > 0 } package
                ? read with { Kind = RunPartKind.Script, Project = Named(package, folder), Script = script, Unread = unread }
                : read with { Kind = RunPartKind.Script, Script = script, Unread = $"its script {script} names no package" };
        }
        if (JsonMembers.Text(part, "install") is { Length: > 0 } install)
        {
            return read with { Kind = RunPartKind.Install, Project = Named(install, folder), Unread = unread };
        }
        if (compose.Count > 0)
        {
            return read with
            {
                Kind = RunPartKind.Compose,
                ComposeFiles = [.. compose.Select(f => Named(f, folder))],
                Services = [.. JsonMembers.Texts(part, "services").Where(s => s.Length > 0)],
                Unread = unread ?? (ready == ReadyWhen.Healthy ? null : "a Compose part is ready once its services are up, healthy where they check: its readyWhen is healthy"),
            };
        }
        if (JsonMembers.Text(part, "command") is { Length: > 0 } command)
        {
            return read with
            {
                Kind = RunPartKind.Command,
                Command = command,
                Folder = JsonMembers.Text(part, "folder") is { Length: > 0 } at ? Named(at, folder) : string.Empty,
                Unread = unread,
            };
        }
        return read with { Kind = RunPartKind.Command, Unread = "it names no project, script, install, command or compose files this Passenger runs" };
    }

    /// <summary>An object of variables, each a string, number or truth as written; the last of a name, as a reader takes it.</summary>
    private static Dictionary<string, string> VariablesOf(JsonElement? variables)
    {
        Dictionary<string, string> read = new(StringComparer.Ordinal);
        if (variables is not { } given)
        {
            return read;
        }
        foreach (JsonProperty variable in given.EnumerateObject())
        {
            if (variable.Name.Length > 0 && JsonMembers.Scalar(given, variable.Name) is { } value)
            {
                read[variable.Name] = value;
            }
        }
        return read;
    }

    /// <summary>A part's readiness as written: a word, or an object of the one thing it waits for; for none, the default (an
    /// install's once it has ended, being a step), and why for one this Passenger does not know.</summary>
    private static (ReadyWhen Ready, string Text, string? Problem) ReadyOf(JsonElement? written, RunPartKind? kind)
    {
        if (written is not { } given || given.ValueKind == JsonValueKind.Null)
        {
            return (kind switch { RunPartKind.Install => ReadyWhen.Exited, RunPartKind.Compose => ReadyWhen.Healthy, _ => ReadyWhen.Started }, string.Empty, null);
        }
        if (given.ValueKind == JsonValueKind.String)
        {
            return given.GetString() switch
            {
                "started" => (ReadyWhen.Started, string.Empty, null),
                "exited" => (ReadyWhen.Exited, string.Empty, null),
                "listening" => (ReadyWhen.Listening, string.Empty, null),
                "healthy" => kind == RunPartKind.Compose ? (ReadyWhen.Healthy, string.Empty, null) : (ReadyWhen.Started, string.Empty, "only a Compose part's services are healthy"),
                string said => (ReadyWhen.Started, string.Empty, $"its readyWhen {said} is not one Passenger knows"),
                null => (ReadyWhen.Started, string.Empty, "its readyWhen is not one Passenger knows"),
            };
        }
        return JsonMembers.Text(given, "line") is { Length: > 0 } line ? (ReadyWhen.Line, line, null)
            : JsonMembers.Text(given, "listening") is { } address ? (ReadyWhen.Listening, address, null)
            : (ReadyWhen.Started, string.Empty, "its readyWhen is not one Passenger knows");
    }

    /// <summary>An action as written, by the file's words; null for one Passenger does not know.</summary>
    private static ProjectLaunchAction? ActionOf(string written) => written switch
    {
        "start" => ProjectLaunchAction.Start,
        "startWithoutDebugging" => ProjectLaunchAction.StartWithoutDebugging,
        "none" => ProjectLaunchAction.None,
        _ => null,
    };

    private static string ActionWord(ProjectLaunchAction action) => action switch
    {
        ProjectLaunchAction.StartWithoutDebugging => "startWithoutDebugging",
        ProjectLaunchAction.None => "none",
        _ => "start",
    };

    /// <summary>The name a part goes by where it names none of its own: a .NET project's file name and launch profile, a
    /// script's package and script, an install's package (by the name <paramref name="packageOf"/> gives a package.json, else
    /// its folder's), a command's program, a Compose part's first file and the services it names.</summary>
    public static string NameOf(RunPart part, Func<string, string?>? packageOf = null) => part.Name.Length > 0 ? part.Name : part.Kind switch
    {
        RunPartKind.Project => part.LaunchProfile.Length > 0 ? $"{Path.GetFileNameWithoutExtension(part.Project)}: {part.LaunchProfile}" : Path.GetFileNameWithoutExtension(part.Project),
        RunPartKind.Script => $"{packageOf?.Invoke(part.Project) ?? PackageName(part.Project)}: {part.Script}",
        RunPartKind.Install => $"{packageOf?.Invoke(part.Project) ?? PackageName(part.Project)}: install",
        RunPartKind.Compose => $"{(part.ComposeFiles.Count > 0 ? Path.GetFileNameWithoutExtension(part.ComposeFiles[0]) : "compose")}{(part.Services.Count > 0 ? $": {string.Join(", ", part.Services)}" : string.Empty)}",
        _ => ProgramOf(part.Command) is { Length: > 0 } program ? Path.GetFileNameWithoutExtension(program) : "command",
    };

    /// <summary>A command line's program: its first word, or what its opening quotes hold.</summary>
    private static string ProgramOf(string command)
    {
        ReadOnlySpan<char> line = command.AsSpan().Trim();
        if (line.StartsWith('"'))
        {
            int close = line[1..].IndexOf('"');
            return (close < 0 ? line[1..] : line[1..(close + 1)]).ToString();
        }
        int space = line.IndexOfAny(' ', '\t');
        return (space < 0 ? line : line[..space]).ToString();
    }

    /// <summary>A package by its folder's name, its package.json's path being the part's.</summary>
    private static string PackageName(string manifest) => Path.GetFileName(Path.GetDirectoryName(manifest)) is { Length: > 0 } name ? name : "package";

    /// <summary>The text of a folder's file holding these runs in this order (<paramref name="text"/>, null for none yet), paths
    /// from the <paramref name="folder"/>: a run read unchanged kept, one changed written in its place, one gone taken out,
    /// one new put last; written anew, as the format's first file, where there is none. Null with why for a text that is no
    /// object of runs, left for the person to mend.</summary>
    public static (string? Text, Words? Problem) Written(string? text, IReadOnlyList<RunsFileRun> runs, string folder)
    {
        List<JsonObject> values = [.. runs.Select(r => ValueOf(r, folder))];
        if (text is null || text.Trim('﻿').Trim().Length == 0)
        {
            JsonObject made = new() { [FormatKey] = Format, [RunsKey] = new JsonArray([.. values]) };
            return (JsonText.Laid(made) + "\n", null);
        }
        (string? written, Words? problem) = JsonText.ItemsInPlace(text, [RunsKey], [.. runs.Select((r, i) => (r.Read is not null ? r.Index : -1, values[i]))], IsRun, Holds);
        return problem is null ? (written, null) : (null, RunFileWords.FileSays(FileName, problem));
    }

    /// <summary>A folder's file of runs following files and folders moved or renamed, as a save writes it: each path a part
    /// names (its project, package, install, folder or compose files) that moved named where it is now (<see cref="Moved"/>). Whether it
    /// changed; a file that does not read as runs is left as it is.</summary>
    public static bool Move(string file, IReadOnlyList<(string From, string To)> moves)
    {
        FileText read = FileText.Load(file) ?? throw new NotTextFileException(file);
        if (Moved(read.Text, Path.GetDirectoryName(file)!, moves) is not { } text || text == read.Text)
        {
            return false;
        }
        FileText.SaveOver(file, read, text);
        return true;
    }

    /// <summary>The text with each path its parts name that names a file or folder moved written where it is now, from the
    /// <paramref name="folder"/>, every other character as it was. Null for a text that does not read as an object of runs.</summary>
    public static string? Moved(string text, string folder, IReadOnlyList<(string From, string To)> moves)
    {
        string Now(string path) => PathNames.AfterMoves(path, moves);
        if (JsonText.Read(text) is not { Kind: JsonText.Kind.Object } root)
        {
            return null;
        }
        List<(int Start, int End, string Written)> changes = [];
        foreach (JsonText.Node run in root.Member(RunsKey)?.Value is { Kind: JsonText.Kind.Array } runs ? runs.Items : [])
        {
            foreach (JsonText.Node part in run.Member(PartsKey)?.Value is { Kind: JsonText.Kind.Array } parts ? parts.Items : [])
            {
                List<JsonText.Node> named = [.. ((string[])["project", "package", "install", "folder", "compose"]).Select(m => part.Member(m)?.Value).OfType<JsonText.Node>()
                    .SelectMany(v => v.Kind == JsonText.Kind.Array ? v.Items : [v])];
                foreach (JsonText.Node value in named)
                {
                    if (ItemOf(text[value.Start..value.End]) is not JsonValue literal || !literal.TryGetValue(out string? written) || written.Length == 0)
                    {
                        continue;
                    }
                    string was = Named(written, folder);
                    string now = Now(was);
                    if (!PathNames.Same(now, was))
                    {
                        changes.Add((value.Start, value.End, JsonSerializer.Serialize(Written(now, folder), JsonText.Written)));
                    }
                }
            }
        }
        return TextEdit.Applied(text, changes.Select(c => new TextEdit(c.Start, c.End - c.Start, c.Written)));
    }

    /// <summary>A run as its file is to hold it: what it was read as, with its name and parts as they are now.</summary>
    private static JsonObject ValueOf(RunsFileRun run, string folder)
    {
        JsonObject value = run.Read is { } read ? (JsonObject)read.DeepClone() : [];
        value["name"] = run.Name;
        value[PartsKey] = new JsonArray([.. run.Parts.Select(p => p.NoObject is { } kept ? JsonSerializer.SerializeToNode(kept) : PartValue(p, folder))]);
        SetNames(value, BeforeKey, run.Before);
        SetNames(value, AfterKey, run.After);
        return value;
    }

    /// <summary>A list of names in a run, left as it is written where it gives these already.</summary>
    private static void SetNames(JsonObject value, string key, IReadOnlyList<string> names)
    {
        using JsonDocument now = JsonSerializer.SerializeToDocument(value);
        if (!JsonMembers.Texts(now.RootElement, key).SequenceEqual(names, StringComparer.Ordinal))
        {
            Set(value, key, names.Count == 0 ? null : new JsonArray([.. names.Select(n => (JsonNode)n)]));
        }
    }

    /// <summary>A part's entry: what it was read as, each member Passenger models set as it is now (one at its default left
    /// out), the rest kept; one this Passenger could not read kept as written.</summary>
    private static JsonObject PartValue(RunPart part, string folder)
    {
        if (part is { Unread: not null, Read: { } kept })
        {
            return (JsonObject)kept.DeepClone();
        }
        JsonObject value = part.Read is { } read ? (JsonObject)read.DeepClone() : [];
        // A member that reads as the part holds it now stays as written, its default spelled out included.
        RunPart? was = part.Read is { } held ? PartOf(JsonSerializer.SerializeToElement(held), folder) : null;
        JsonObject what = part.Kind switch
        {
            RunPartKind.Project => new() { ["project"] = Written(part.Project, folder) },
            RunPartKind.Script => new() { ["script"] = part.Script, ["package"] = Written(part.Project, folder) },
            RunPartKind.Install => new() { ["install"] = Written(part.Project, folder) },
            RunPartKind.Compose => part.Services.Count > 0
                ? new() { ["compose"] = Paths(part.ComposeFiles, folder), ["services"] = new JsonArray([.. part.Services.Select(v => (JsonNode)v)]) }
                : new() { ["compose"] = Paths(part.ComposeFiles, folder) },
            _ => part.Folder.Length > 0 ? new() { ["command"] = part.Command, ["folder"] = Written(part.Folder, folder) } : new() { ["command"] = part.Command },
        };
        if (KindMembers.All(k => what.ContainsKey(k) == value.ContainsKey(k)))
        {
            // The same kind as read: each set where it stands.
            foreach ((string name, JsonNode? member) in what)
            {
                bool same = was is not null && name switch
                {
                    "script" => was.Script == part.Script,
                    "command" => was.Command == part.Command,
                    "folder" => PathNames.Same(was.Folder, part.Folder),
                    "compose" => was.ComposeFiles.Count == part.ComposeFiles.Count && was.ComposeFiles.Zip(part.ComposeFiles).All(f => PathNames.Same(f.First, f.Second)),
                    "services" => was.Services.SequenceEqual(part.Services, StringComparer.Ordinal),
                    _ => PathNames.Same(was.Project, part.Project),
                };
                if (!same)
                {
                    value[name] = member?.DeepClone();
                }
            }
        }
        else
        {
            // What it runs first, as a person reads a part, then the rest as they stood.
            JsonObject ordered = [];
            foreach ((string name, JsonNode? member) in what)
            {
                ordered[name] = member?.DeepClone();
            }
            foreach ((string name, JsonNode? member) in value.Where(m => !KindMembers.Contains(m.Key)).ToList())
            {
                value.Remove(name);
                ordered[name] = member;
            }
            value = ordered;
        }
        void Keep(string name, bool same, JsonNode? now)
        {
            if (!(same && value.ContainsKey(name)))
            {
                Set(value, name, now);
            }
        }
        Keep("name", was?.Name == part.Name, part.Name.Length > 0 ? JsonValue.Create(part.Name) : null);
        Keep("action", was?.Action == part.Action, part.Action is { } action and not ProjectLaunchAction.Start ? JsonValue.Create(ActionWord(action)) : null);
        Keep("launchProfile", was?.LaunchProfile == part.LaunchProfile,
            part.Kind == RunPartKind.Project && part.LaunchProfile.Length > 0 ? JsonValue.Create(part.LaunchProfile) : null);
        Keep("arguments", was?.Arguments == part.Arguments, part.Kind == RunPartKind.Script && part.Arguments.Length > 0 ? JsonValue.Create(part.Arguments) : null);
        Keep("environment", was is not null && was.Environment.Count == part.Environment.Count && !was.Environment.Except(part.Environment).Any(),
            part.Environment.Count == 0 ? null : new JsonObject(part.Environment.Select(v => KeyValuePair.Create(v.Key, (JsonNode?)v.Value))));
        Keep("readyWhen", was is not null && was.Ready == part.Ready && was.ReadyText == part.ReadyText, (part.Ready, part.Kind) switch
        {
            (ReadyWhen.Exited, RunPartKind.Install) or (ReadyWhen.Healthy, RunPartKind.Compose) or (ReadyWhen.Started, not (RunPartKind.Install or RunPartKind.Compose)) => null,
            (ReadyWhen.Healthy, _) => JsonValue.Create("healthy"),
            (ReadyWhen.Started, _) => JsonValue.Create("started"),
            (ReadyWhen.Exited, _) => JsonValue.Create("exited"),
            (ReadyWhen.Line, _) => new JsonObject { ["line"] = part.ReadyText },
            _ => part.ReadyText.Length > 0 ? new JsonObject { ["listening"] = part.ReadyText } : JsonValue.Create("listening"),
        });
        Keep("browser", was?.Browser == part.Browser, part.Browser.Length > 0 ? JsonValue.Create(part.Browser) : null);
        return value;
    }

    /// <summary>The members naming what a part runs, one kind's or another's.</summary>
    private static readonly string[] KindMembers = ["project", "script", "package", "install", "command", "folder", "compose", "services"];

    /// <summary>Paths as the file writes them, a list of each from its folder.</summary>
    private static JsonArray Paths(IEnumerable<string> paths, string folder) => new([.. paths.Select(p => (JsonNode)Written(p, folder))]);

    /// <summary>A path as the file writes it: from its folder in forward slashes.</summary>
    private static string Written(string path, string folder) => PathNames.Route(path, folder);

    private static string Named(string written, string folder) => SolutionFilter.Named(written, folder);

    private static void Set(JsonObject value, string name, JsonNode? now)
    {
        if (now is null)
        {
            value.Remove(name);
        }
        else
        {
            value[name] = now;
        }
    }

    private static void Set(JsonObject value, string name, string? now) => Set(value, name, now is null ? null : JsonValue.Create(now));

    /// <summary>Whether an item is one the file's reader takes for a run: an object with a name.</summary>
    private static bool IsRun(string itemText) => ItemOf(itemText) is JsonObject item && item["name"] is JsonValue name && name.TryGetValue(out string? named) && named.Length > 0;

    private static bool Holds(string itemText, JsonObject value) => ItemOf(itemText) is { } read && JsonNode.DeepEquals(read, value);

    private static JsonNode? ItemOf(string itemText)
    {
        try
        {
            return JsonNode.Parse(itemText, documentOptions: LenientJson.Document);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
