using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Passenger.Core;

/// <summary>The tools a folder's mise configuration names, as mise itself answers for it (<see cref="AskAsync"/>): asked
/// only of a folder <see cref="WorkspaceTrust"/> trusts and whose every config mise reads lies in a trusted folder, kept
/// per folder (<see cref="Keep"/>) until a config or an install changes, and given to each program Passenger starts there
/// (<see cref="Give"/>) and to the dotnet it takes (<see cref="DotnetsIn"/>). Never a config read as data: what mise
/// answers is a terminal's answer, and its words say what it refused.</summary>
public static partial class Mise
{
    /// <summary>The longest mise takes to answer one question before what it starts goes on without it.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    /// <summary>The config files mise reads in a folder, by name: existence is all Passenger sees of them.</summary>
    public static readonly string[] ConfigNames = ["mise.toml", ".mise.toml", "mise.local.toml", ".mise.local.toml"];

    /// <summary>The config a folder's <c>.mise</c> holds, as <see cref="FoldersUp.Found"/> names it.</summary>
    public const string ConfigInFolder = ".mise/config.toml";

    /// <summary>The name of mise's program on this system.</summary>
    public static string HostName => OperatingSystem.IsWindows() ? "mise.exe" : "mise";

    /// <summary>The mise Settings names, else null for the first on the PATH.</summary>
    public static string? Named { get; set; }

    /// <summary>Whether mise is asked at all (Settings' Use mise).</summary>
    public static bool Used { get; set; } = true;

    /// <summary>Whether a config's <c>[env]</c> reaches what Passenger starts, or the tools' variables alone.</summary>
    public static bool TakeEnv { get; set; } = true;

    /// <summary>Whether Passenger's own servers for a folder take its environment (<see cref="ChildProcesses.HelperCommand"/>).</summary>
    public static bool Servers { get; set; } = true;

    /// <summary>A test's stand-in for the search of mise's program; null for the search itself.</summary>
    public static Func<string?>? ProgramSearch { get; set; }

    /// <summary>A test's stand-in for the ask, by folder; null for mise itself.</summary>
    public static Func<string, Task<MiseAnswer>>? Asker { get; set; }

    /// <summary>A test's stand-in for the person's own and the system's configs; null for this machine's.</summary>
    public static IReadOnlyList<string>? PersonalStandIn { get; set; }

    /// <summary>The mise to run: the one Settings names where its file is there, else the first on the PATH; null with none.</summary>
    public static string? Program() => ProgramSearch is { } standIn ? standIn() : Named is { Length: > 0 } named ? (File.Exists(named) ? named : null) : Programs.OnPath(HostName);

    /// <summary>The mise on the PATH Passenger reads; null with none. What the Settings row says where none is named.</summary>
    public static string? OnPath() => ProgramSearch is { } standIn ? standIn() : Programs.OnPath(HostName);

    /// <summary>The first config file mise would read for <paramref name="folder"/> that is there by name: its own or one
    /// above it, then the person's own, then the system's; null with none. Existence alone, nothing parsed.</summary>
    public static string? ConfigIn(string folder) => ConfigIn(folder, PersonalConfigs(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Environment.GetEnvironmentVariable));

    /// <summary><see cref="ConfigIn(string)"/> with the person's own and the system's configs given.</summary>
    internal static string? ConfigIn(string folder, IReadOnlyList<string> personal)
    {
        foreach (string at in FoldersUp.From(folder))
        {
            foreach (string name in ConfigNames)
            {
                if (FoldersUp.Found(at, name) is { } found)
                {
                    return found;
                }
            }
            if (FoldersUp.Found(at, ConfigInFolder) is { } within)
            {
                return within;
            }
        }
        return personal.FirstOrDefault(File.Exists);
    }

    /// <summary>The config files that are the person's own or the system's, which no folder's trust guards: mise's global
    /// and system ones.</summary>
    public static IReadOnlyList<string> PersonalConfigs(string home, Func<string, string?> variable)
    {
        if (PersonalStandIn is { } standIn)
        {
            return standIn;
        }
        List<string> personal = [];
        if (XdgFolders.Config(variable) is { } config)
        {
            personal.Add(Path.Combine(config, "mise", "config.toml"));
        }
        personal.AddRange([Path.Combine(home, "mise.toml"), Path.Combine(home, ".mise.toml")]);
        personal.Add(variable("ProgramData") is { Length: > 0 } system ? Path.Combine(system, "mise", "config.toml") : "/etc/mise/config.toml");
        return personal;
    }

    /// <summary>Whether a config file is the person's own or the system's (<see cref="PersonalConfigs"/>), which no trust guards.</summary>
    public static bool Personal(string config, string home, Func<string, string?> variable) =>
        PersonalConfigs(home, variable).Any(personal => PathNames.Same(personal, config));

    /// <summary>The folder mise installs tools into (MISE_DATA_DIR's, else its data folder's <c>installs</c>), watched for an
    /// install coming or going; null where neither names a folder.</summary>
    public static string? Installs()
    {
        if (Environment.GetEnvironmentVariable("MISE_DATA_DIR") is { Length: > 0 } named)
        {
            return Path.Combine(named, "installs");
        }
        string? data = OperatingSystem.IsWindows()
            ? Environment.GetEnvironmentVariable("LOCALAPPDATA") is { Length: > 0 } local ? Path.Combine(local, "mise") : null
            : XdgFolders.Data(Environment.GetEnvironmentVariable) is { } xdg ? Path.Combine(xdg, "mise") : null;
        return data is null ? null : Path.Combine(data, "installs");
    }

    /// <summary>Asks mise for <paramref name="folder"/>: the config files it reads (<c>config ls</c>), each in a folder
    /// <see cref="WorkspaceTrust"/> trusts unless it is the person's own, then its environment (<c>env</c>), every variable
    /// with its source. Off, not found, failing or refused, the answer says which (<see cref="MiseAnswer.Problem"/>); nothing
    /// is kept. Off the window's thread.</summary>
    public static async Task<MiseAnswer> AskAsync(string folder, CancellationToken cancel = default)
    {
        if (Asker is { } standIn)
        {
            return await standIn(folder).ConfigureAwait(false);
        }
        if (!Used)
        {
            return MiseAnswer.None(MiseProblem.Off, null);
        }
        if (Program() is not { } program)
        {
            return MiseAnswer.None(MiseProblem.NotFound, null);
        }
        try
        {
            ChildResult listed = await ChildProcesses.RunAsync(Start(program, ["config", "ls", "-C", folder, "--json"], folder), limit: Limit, cancel: cancel).ConfigureAwait(false);
            if (!listed.Succeeded)
            {
                return Refused(listed, program);
            }
            IReadOnlyList<string> configs = ReadConfigs(listed.Output);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (configs.FirstOrDefault(config => !Personal(config, home, Environment.GetEnvironmentVariable) && !WorkspaceTrust.Trusts(Path.GetDirectoryName(config)!)) is { } untrusted)
            {
                return MiseAnswer.None(MiseProblem.Untrusted, untrusted);
            }
            ChildResult environment = await ChildProcesses.RunAsync(Start(program, ["env", "-C", folder, "--json-extended"], folder), limit: Limit, cancel: cancel).ConfigureAwait(false);
            return environment.Succeeded ? MiseAnswer.Answered(Read(environment.Output), configs) : Refused(environment, program);
        }
        catch (TimeoutException timeout)
        {
            return MiseAnswer.None(MiseProblem.TimedOut, null) with { Said = timeout.Message };
        }
        catch (Exception error) when (error is UnauthorizedAccessException || ChildFailures.Of(error))
        {
            return MiseAnswer.None(MiseProblem.Failed, null) with { Said = error.Message };
        }
    }

    /// <summary>What a refused or failed mise said: its own trust refused (<c>mise trust</c>), else a version too old for
    /// what was asked, else its words.</summary>
    internal static MiseAnswer Refused(ChildResult result, string program) => TrustRefused().Match(result.Said) is { Success: true } trust
        ? MiseAnswer.None(MiseProblem.MiseTrust, trust.Groups[1].Value.TrimEnd('.')) with { Said = result.Said }
        : MiseAnswer.None(MiseProblem.Failed, null) with { Said = $"{PathNames.Shown(program, null)}: {result.Said}" };

    /// <summary>The words mise refuses a config it does not trust with: the files, before "are not trusted".</summary>
    [GeneratedRegex(@"Config files? in (.+?) are not trusted")]
    private static partial Regex TrustRefused();

    /// <summary>A start of mise asking for <paramref name="folder"/>, there: never given a kept answer's environment, which
    /// is its own to give (<see cref="ChildProcesses.CommandAlone"/>).</summary>
    private static ProcessStartInfo Start(string program, string[] arguments, string folder) => ChildProcesses.CommandAlone(program, arguments, folder);

    /// <summary>What <c>mise env --json-extended</c> wrote: each variable's value, and what sets it: a config file's path,
    /// a tool's name, or neither (PATH, which mise makes of the caller's and its own entries). What is no object is read
    /// as empty, the answer refused for its words instead.</summary>
    internal static MiseVariables Read(string json)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal);
        Dictionary<string, string> sources = new(StringComparer.Ordinal);
        HashSet<string> tools = new(StringComparer.Ordinal);
        foreach (JsonProperty property in JsonDocument.Parse(json).RootElement.EnumerateObject())
        {
            if (JsonMembers.Text(property.Value, "value") is not { } value)
            {
                continue;
            }
            values[property.Name] = value;
            if (JsonMembers.Text(property.Value, "source") is { Length: > 0 } source)
            {
                sources[property.Name] = source;
            }
            else if (JsonMembers.Text(property.Value, "tool") is { Length: > 0 } tool)
            {
                sources[property.Name] = tool;
                tools.Add(property.Name);
            }
        }
        return new MiseVariables(values, sources, tools);
    }

    /// <summary>The config files <c>mise config ls --json</c> lists, in its order; an empty answer for words that are no
    /// list of objects with a path.</summary>
    internal static IReadOnlyList<string> ReadConfigs(string json)
    {
        try
        {
            return JsonDocument.Parse(json).RootElement is { ValueKind: JsonValueKind.Array } array
                ? [.. array.EnumerateArray().Select(item => JsonMembers.Text(item, "path")).OfType<string>()]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The answers kept, by the folder asked (canonical).</summary>
    private static readonly ConcurrentDictionary<string, MiseAnswer> Kept = new(PathNames.Comparer);

    /// <summary>Keeps mise's answer for <paramref name="folder"/> (<see cref="AskAsync"/>), asked or refused, until
    /// <see cref="Forget"/>: what each program started there, or under it, is given.</summary>
    public static void Keep(string folder, MiseAnswer answer) => Kept[PathNames.Canonical(folder)] = answer;

    /// <summary>Lets go of <paramref name="folder"/>'s answer, or every folder's for null.</summary>
    public static void Forget(string? folder = null)
    {
        if (folder is null)
        {
            Kept.Clear();
        }
        else
        {
            Kept.TryRemove(PathNames.Canonical(folder), out _);
        }
    }

    /// <summary>The answer kept for <paramref name="folder"/> or the nearest folder above it that has one; null with none.</summary>
    public static MiseAnswer? KeptFor(string? folder)
    {
        if (!Used || folder is null)
        {
            return null;
        }
        for (string? at = PathNames.Canonical(folder); !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
        {
            if (Kept.TryGetValue(at, out MiseAnswer? answer))
            {
                return answer;
            }
        }
        return null;
    }

    /// <summary>The variables a kept answer gives what Passenger starts: all of them, or with <see cref="TakeEnv"/> off
    /// those a tool sets and PATH alone, none of a config's <c>[env]</c>.</summary>
    internal static IReadOnlyDictionary<string, string> Given(MiseVariables given) => TakeEnv ? given.Variables
        : given.Variables.Where(pair => pair.Key == "PATH" || given.Tools.Contains(pair.Key)).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

    /// <summary>Gives a start for <paramref name="folder"/>, or a folder under it, the environment mise answered for it,
    /// each variable over the one it has by that name (as Windows tells names apart); a start with no kept answer, or for
    /// no folder, is given nothing.</summary>
    public static ProcessStartInfo Give(ProcessStartInfo start, string? folder)
    {
        if (KeptFor(folder) is not { Asked: true, Variables: { } given } answer)
        {
            return start;
        }
        StringComparer names = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        foreach ((string name, string value) in Given(given))
        {
            string key = start.Environment.Keys.FirstOrDefault(k => names.Equals(k, name)) ?? name;
            start.Environment[key] = value;
        }
        return start;
    }

    /// <summary>The dotnet on a kept answer's PATH, each installation mise puts there in its order (a shim, which is mise
    /// itself in another name, passed over): the folder's dotnet comes before every other <see cref="Dotnet"/> finds.</summary>
    internal static IEnumerable<DotnetFound> DotnetsIn(string? folder)
    {
        if (KeptFor(folder) is not { Asked: true, Variables: { } given } answer || !given.Variables.TryGetValue("PATH", out string? path))
        {
            return [];
        }
        return path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).Where(entry => Path.GetFileName(entry) != "shims")
            .Select(entry => Programs.CommandIn([entry], Dotnet.HostName)).OfType<string>().Select(host => new DotnetFound(host, DotnetPlace.Mise));
    }

    /// <summary>What the mise Settings names runs, for the row's words: its version where it answers, else why not. Off
    /// the window's thread: it starts <c>mise --version</c>.</summary>
    public static async Task<string> DescribedAsync(string? named)
    {
        string? program = named is { Length: > 0 } ? (File.Exists(named) ? named : null) : Program();
        if (program is null)
        {
            return named is { Length: > 0 } ? $"There is no mise at {named}" : "mise is not on the PATH Passenger reads";
        }
        try
        {
            ChildResult version = await ChildProcesses.RunAsync(Start(program, ["--version"], Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)), limit: Limit).ConfigureAwait(false);
            return version.Succeeded ? $"mise {ChildResult.FirstLineOf(version.Output)}, at {PathNames.Shown(program, null)}" : $"{PathNames.Shown(program, null)}: {version.Said}";
        }
        catch (Exception error) when (error is TimeoutException or UnauthorizedAccessException || ChildFailures.Of(error))
        {
            return $"{PathNames.Shown(program, null)}: {error.Message}";
        }
    }
}

/// <summary>What mise refused or could not answer for a folder.</summary>
public enum MiseProblem
{
    /// <summary>Settings has Use mise off.</summary>
    Off,

    /// <summary>No mise where Settings names it, else on the PATH.</summary>
    NotFound,

    /// <summary>A config file mise reads lies in a folder Passenger does not trust.</summary>
    Untrusted,

    /// <summary>Mise itself does not trust a config the folder's environment needs (its <c>[env]</c>).</summary>
    MiseTrust,

    /// <summary>Mise failed: too old for what was asked, or saying why.</summary>
    Failed,

    /// <summary>Mise had not answered in <see cref="Mise.Limit"/>.</summary>
    TimedOut,
}

/// <summary>What <c>mise env</c> gave: each variable's value, what sets each (a config file's path, a tool's name, or
/// nothing for PATH) and which a tool sets.</summary>
public sealed record MiseVariables(IReadOnlyDictionary<string, string> Variables, IReadOnlyDictionary<string, string> Sources, IReadOnlySet<string> Tools);

/// <summary>Mise's answer for a folder: its environment and the config files it read, or what it refused.</summary>
public sealed record MiseAnswer(bool Asked, MiseVariables? Variables, IReadOnlyList<string> Configs, MiseProblem? Problem, string? File, string? Said)
{
    /// <summary>No environment: what mise refused (<paramref name="problem"/>), naming <paramref name="file"/> where one is its cause.</summary>
    public static MiseAnswer None(MiseProblem problem, string? file) => new(false, null, [], problem, file, null);

    /// <summary>The environment mise gave, from the config files it read.</summary>
    public static MiseAnswer Answered(MiseVariables variables, IReadOnlyList<string> configs) => new(true, variables, configs, null, null, null);
}
