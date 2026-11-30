namespace Passenger.Tests;

/// <summary>WSL Containers' <c>wslc</c> reading a command line, as its source reads one (microsoft/WSL, MIT:
/// <c>src/windows/wslc/arguments</c> and <c>commands</c>): its commands and their aliases, each command's options by name
/// and one-letter alias, flags, values and positionals, <c>--</c> ending the options, <c>exec</c>'s command taking all
/// after its container, <c>--session</c> before the command alone, and a format named <c>json</c> or <c>table</c> (an
/// inspect's <c>json</c> alone). What a call is refused for, in wslc's words, else null; values past a format's name are
/// not read.</summary>
internal static class WslcArguments
{
    private enum Kind
    {
        Flag,
        Value,
        Format,
        InspectFormat,
        Positional,
        Positionals,
        Forward,
    }

    private sealed record Option(string Name, string? Alias, Kind Kind, bool Required = false);

    private static Option Flag(string name, string? alias = null) => new(name, alias, Kind.Flag);

    private static Option Value(string name, string? alias = null) => new(name, alias, Kind.Value);

    private static Option One(string name, bool required = true) => new(name, null, Kind.Positional, required);

    private static Option Many(string name, bool required = true) => new(name, null, Kind.Positionals, required);

    private static readonly Option Format = new("format", null, Kind.Format);

    private static readonly Option InspectFormat = new("format", "f", Kind.InspectFormat);

    private static readonly Option[] ContainerList =
        [Flag("all", "a"), Value("filter", "f"), Format, Value("last", "n"), Flag("latest", "l"), Flag("no-trunc"), Flag("quiet", "q"), Flag("size", "s")];

    private static readonly Option[] ContainerMade =
    [
        One("image"), One("command", false), new("arguments", null, Kind.Forward), Value("cap-add"), Value("cap-drop"), Value("cidfile"), Value("cpus"),
        Flag("detach", "d"), Value("dns"), Value("dns-option"), Value("dns-search"), Value("domainname"), Value("entrypoint"), Value("env", "e"),
        Value("env-file"), Value("gpus"), Value("health-cmd"), Value("health-interval"), Value("health-retries"), Value("health-start-period"),
        Value("health-timeout"), Value("hostname", "h"), Flag("interactive", "i"), Value("ip"), Value("label", "l"), Value("memory", "m"),
        Value("mount"), Value("name"), Value("network"), Value("network-alias"), Value("progress"), Flag("no-healthcheck"), Value("publish", "p"),
        Flag("publish-all", "P"), Value("pull"), Flag("rm"), Value("restart"), Value("shm-size"), Value("stop-signal"), Value("stop-timeout"),
        Value("tmpfs"), Flag("tty", "t"), Value("ulimit"), Value("user", "u"), Value("volume", "v"), Value("workdir", "w"),
    ];

    private static readonly Option[] ImageList = [Flag("all", "a"), Flag("digests"), Value("filter", "f"), Format, Flag("no-trunc"), Flag("quiet", "q"), Flag("verbose")];

    private static readonly Option[] ImageRemove = [Many("image"), Flag("force", "f"), Flag("no-prune")];

    private static readonly Dictionary<string, Option[]> Containers = Named(
        ("attach", [One("container-id")]),
        ("create", ContainerMade),
        ("cp", [Flag("archive", "a"), Flag("follow-link", "L"), Flag("quiet", "q"), One("source"), One("target")]),
        ("exec", [One("container-id"), One("command"), new("arguments", null, Kind.Forward), Flag("detach", "d"), Value("env", "e"), Value("env-file"),
            Flag("interactive", "i"), Flag("tty", "t"), Value("user", "u"), Value("workdir", "w")]),
        ("export", [One("container-id"), Value("output", "o")]),
        ("inspect", [Many("container-id"), Flag("size", "s"), InspectFormat]),
        ("kill", [Many("container-id"), Value("signal", "s")]),
        ("list|ls|ps", ContainerList),
        ("logs", [One("container-id"), Flag("details"), Flag("follow", "f"), Value("tail", "n"), Flag("timestamps", "t"), Value("since"), Value("until")]),
        ("remove|delete|rm", [Many("container-id"), Flag("force", "f"), Flag("volumes", "v")]),
        ("restart", [Many("container-id"), Value("signal", "s"), Value("timeout", "t")]),
        ("run", ContainerMade),
        ("start", [One("container-id"), Flag("attach", "a"), Flag("interactive", "i")]),
        ("stats", [Many("container-id", false), Flag("all", "a"), Format, Flag("no-trunc")]),
        ("stop", [Many("container-id"), Value("signal", "s"), Value("time", "t")]),
        ("prune", [Value("filter"), Flag("force", "f")]));

    private static readonly Dictionary<string, Option[]> Images = Named(
        ("build", [One("path"), Value("build-arg"), Flag("pull"), Value("target"), Value("file", "f"), Value("iidfile"), Value("label", "l"), Flag("no-cache"),
            Value("output", "o"), Value("progress"), Value("secret"), Value("tag", "t"), Flag("verbose")]),
        ("list|ls", ImageList),
        ("load", [Value("input", "i"), Flag("quiet", "q")]),
        ("import", [One("file"), One("image", false), Flag("no-trunc")]),
        ("remove|delete|rm", ImageRemove),
        ("inspect", [Many("image"), InspectFormat]),
        ("pull", [One("image"), Flag("all-tags", "a"), Flag("quiet", "q"), Value("progress")]),
        ("push", [One("image"), Flag("all-tags", "a"), Flag("quiet", "q")]),
        ("save", [Many("image"), Value("output", "o")]),
        ("tag", [One("source"), One("target")]),
        ("prune", [Flag("all", "a"), Value("filter"), Flag("force", "f")]));

    private static readonly Dictionary<string, Option[]> Networks = Named(
        ("create", [One("network-name"), Value("driver", "d"), Value("opt", "o"), Value("label", "l"), Value("gateway"), Flag("internal"), Flag("ipv6"),
            Value("ip-range"), Value("subnet")]),
        ("remove|delete|rm", [Many("network"), Flag("force", "f")]),
        ("inspect", [Many("network"), InspectFormat]),
        ("list|ls", [Value("filter", "f"), Format, Flag("no-trunc"), Flag("quiet", "q")]),
        ("prune", [Value("filter"), Flag("force", "f")]),
        ("connect", [One("network"), One("container-id"), Value("driver-opt"), Value("ip"), Value("link"), Value("link-local-ip"), Value("network-alias")]),
        ("disconnect", [One("network"), One("container-id")]));

    private static readonly Dictionary<string, Option[]> Volumes = Named(
        ("create", [One("volume-name", false), Value("driver", "d"), Value("opt", "o"), Value("label", "l")]),
        ("remove|delete|rm", [Many("volume-name"), Flag("force", "f")]),
        ("inspect", [Many("volume-name"), InspectFormat]),
        ("list|ls", [Value("filter", "f"), Format, Flag("quiet", "q")]),
        ("prune", [Flag("all", "a"), Value("filter"), Flag("force", "f")]));

    private static readonly Option[] Events = [Value("since"), Value("until"), Value("filter", "f"), Format];

    private static readonly Dictionary<string, Option[]> Systems = Named(("events", Events), ("info", [Format]));

    private static readonly Dictionary<string, Dictionary<string, Option[]>> Groups = new(StringComparer.Ordinal)
    {
        ["container"] = Containers, ["image"] = Images, ["network"] = Networks, ["volume"] = Volumes, ["system"] = Systems,
    };

    private static readonly Dictionary<string, Option[]> Root = Named(
        ("attach", Containers["attach"]), ("build", Images["build"]), ("cp", Containers["cp"]), ("create", ContainerMade), ("exec", Containers["exec"]),
        ("events", Events), ("export", Containers["export"]), ("images", ImageList), ("import", Images["import"]), ("info", [Format]),
        ("inspect", [Many("object-id"), Value("type", "t"), Flag("size", "s"), InspectFormat]), ("kill", Containers["kill"]), ("list|ls|ps", ContainerList),
        ("load", Images["load"]), ("logs", Containers["logs"]), ("pull", Images["pull"]), ("push", Images["push"]), ("remove|delete|rm", Containers["rm"]),
        ("restart", Containers["restart"]), ("rmi", ImageRemove), ("run", ContainerMade), ("save", Images["save"]), ("start", Containers["start"]),
        ("stats", Containers["stats"]), ("stop", Containers["stop"]), ("tag", Images["tag"]), ("version", [Format]));

    /// <summary>The words a command line given to wslc is refused for, as its parser says them, else null.</summary>
    public static string? Refusal(IReadOnlyList<string> words)
    {
        int at = 0;
        while (at < words.Count && (words[at] == "--session" || words[at].StartsWith("--session=", StringComparison.Ordinal)))
        {
            at += words[at] == "--session" ? 2 : 1;
        }
        if (at >= words.Count)
        {
            return null;
        }
        Option[]? options;
        if (Groups.TryGetValue(words[at], out Dictionary<string, Option[]>? group))
        {
            at++;
            if (at >= words.Count || !group.TryGetValue(words[at], out options))
            {
                return at >= words.Count ? null : $"Unrecognized command: '{words[at]}'";
            }
        }
        else if (!Root.TryGetValue(words[at], out options))
        {
            return words[at] is "--version" or "-v" or "--help" or "-?" ? null : $"Unrecognized command: '{words[at]}'";
        }
        return Parse(options, words.Skip(at + 1).ToList());
    }

    /// <summary>A command's words read as its parser reads them (<c>ParseArgumentsStateMachine</c>).</summary>
    private static string? Parse(Option[] options, List<string> words)
    {
        Option[] positionals = [.. options.Where(o => o.Kind is Kind.Positional or Kind.Positionals)];
        bool forwards = options.Any(o => o.Kind == Kind.Forward);
        Dictionary<string, int> taken = new(StringComparer.Ordinal);
        bool ended = false;
        bool anchored = false;
        for (int at = 0; at < words.Count; at++)
        {
            string word = words[at];
            if (anchored && forwards)
            {
                if (Next() is { } next)
                {
                    Take(next);
                    continue;
                }
                break;
            }
            if (ended || word == "-" || !word.StartsWith('-'))
            {
                if (Next() is not { } slot)
                {
                    return $"Found a positional argument when none was expected: '{word}'";
                }
                Take(slot);
                anchored = true;
                continue;
            }
            if (word == "--")
            {
                ended = true;
                continue;
            }
            if (word.StartsWith("--", StringComparison.Ordinal))
            {
                string name = word[2..].Split('=', 2)[0];
                Option? named = options.FirstOrDefault(o => o.Kind < Kind.Positional && string.Equals(o.Name, name, StringComparison.OrdinalIgnoreCase));
                if (named is null && name != "help")
                {
                    return $"Option name was not recognized for the current command: '{word}'";
                }
                if (named is null || named.Kind == Kind.Flag)
                {
                    continue;
                }
                string? given = word.Contains('=', StringComparison.Ordinal) ? word[(word.IndexOf('=', StringComparison.Ordinal) + 1)..]
                    : ++at < words.Count ? words[at] : null;
                if (given is null)
                {
                    return $"Missing option value: '{word}'";
                }
                if (FormatRefusal(named, given) is { } refused)
                {
                    return refused;
                }
                continue;
            }
            for (int letter = 1; letter < word.Length; letter++)
            {
                if (letter > 1 && word[letter] == '=')
                {
                    // A flag's own value (-a=true), which no call here gives a flag but its parser takes.
                    break;
                }
                string alias = word[letter].ToString();
                Option? aliased = options.FirstOrDefault(o => o.Kind < Kind.Positional && o.Alias == alias);
                if (aliased is null && alias != "?")
                {
                    return letter == 1 ? $"Option alias was not recognized for the current command: '{word}'" : $"Adjoined option alias not found: '{word}'";
                }
                if (aliased is null || aliased.Kind == Kind.Flag)
                {
                    continue;
                }
                string rest = word[(letter + 1)..];
                string? given = rest.Length > 0 ? (rest.Length > 1 && rest[0] == '=' ? rest[1..] : rest) : ++at < words.Count ? words[at] : null;
                if (given is null)
                {
                    return $"Missing option value: '{word}'";
                }
                if (FormatRefusal(aliased, given) is { } refused)
                {
                    return refused;
                }
                break;
            }
        }
        return positionals.FirstOrDefault(p => p.Required && !taken.ContainsKey(p.Name)) is { } missing
            ? $"Required argument not provided: '{missing.Name}'" : null;

        Option? Next() => positionals.FirstOrDefault(p => p.Kind == Kind.Positionals || !taken.ContainsKey(p.Name));

        void Take(Option slot) => taken[slot.Name] = taken.GetValueOrDefault(slot.Name) + 1;
    }

    private static string? FormatRefusal(Option option, string given) => option.Kind switch
    {
        Kind.Format when given is not ("json" or "table") =>
            $"Invalid format value: {given} is not a recognized format type. Supported format types are: json, table.",
        Kind.InspectFormat when given != "json" => $"Invalid format value: {given} is not a recognized format type. Supported format types are: json.",
        _ => null,
    };

    private static Dictionary<string, Option[]> Named(params (string Names, Option[] Options)[] commands)
    {
        Dictionary<string, Option[]> named = new(StringComparer.Ordinal);
        foreach ((string names, Option[] options) in commands)
        {
            foreach (string name in names.Split('|'))
            {
                named[name] = options;
            }
        }
        return named;
    }

    /// <summary>A call as the stand-in wrote it down, its words apart: quoted where they hold a space or what cmd reads as
    /// its own, a quote inside doubled.</summary>
    public static IReadOnlyList<string> Words(string call)
    {
        List<string> words = [];
        System.Text.StringBuilder word = new();
        bool quoted = false;
        bool any = false;
        for (int at = 0; at < call.Length; at++)
        {
            char c = call[at];
            if (c == '"')
            {
                if (quoted && at + 1 < call.Length && call[at + 1] == '"')
                {
                    word.Append('"');
                    at++;
                    continue;
                }
                quoted = !quoted;
                any = true;
                continue;
            }
            if (c == ' ' && !quoted)
            {
                if (any || word.Length > 0)
                {
                    words.Add(word.ToString());
                }
                word.Clear();
                any = false;
                continue;
            }
            word.Append(c);
        }
        if (any || word.Length > 0)
        {
            words.Add(word.ToString());
        }
        return words;
    }
}
