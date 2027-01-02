using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Languages.Aspire;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>A program as its configuration is given before it runs: its file, its UserSecretsId as MSBuild evaluated it (else
/// as its file sets it, read with the rest), the folders whose compose and .env files it may run with (its own up to the folder open),
/// those of the AppHosts that run it as a service, whose files are read off the UI thread, and the projects whose code runs
/// with it (<see cref="ProjectModel.CodeItRuns"/>), whose reads its keys are.</summary>
public sealed record ConfigurationProject(string Project, string? UserSecretsId, IReadOnlyList<string> ComposeFolders, IReadOnlyList<string> AppHostFolders,
    IReadOnlyList<string> Code)
{
    public string Name => Path.GetFileNameWithoutExtension(Project);

    public string Folder => Path.GetDirectoryName(Project)!;

    /// <summary>Its user secrets' file, there or not, by its id (<see cref="UserSecrets.Of"/>); null without one.</summary>
    public string? SecretsIn(Func<string, string?> text) =>
        UserSecrets.FileOf(UserSecrets.Of(Project, UserSecretsId, text)) is { } file ? PathNames.Canonical(file) : null;

    /// <summary>Its appsettings.json, there or not.</summary>
    public string Settings => Path.Combine(Folder, AppSettingsFiles.Base);

    /// <summary>The JSON files its code adds to its configuration by name, each as <see cref="AppSettingsFiles.Loaded"/>
    /// places it, whose keys it is given as its appsettings' are.</summary>
    public IReadOnlyList<string> Loaded { get; init; } = [];

    public string LaunchSettings => Run.LaunchProfile.SettingsIn(Folder);
}

/// <summary>A project's code as configuration reaches it: the project, whose reads the extension is asked for, and the
/// configurations of the programs that run it (<see cref="ProjectModel.ProgramsRunning"/>), its own where it owns one, by
/// name. A key is given where any of them gives it: which program runs a library's read is not known before it runs.</summary>
public sealed record ConfiguredCode(string Project, IReadOnlyList<ConfigurationProject> Programs)
{
    /// <summary>Every project whose code runs with one of the programs' configurations, the code's own too, each once.</summary>
    public IReadOnlyList<string> Code => [.. Programs.SelectMany(p => p.Code).Append(Project).Distinct(PathNames.Comparer)];

    /// <summary>The programs by name, as a choice is said: "Shop", "Admin or Shop".</summary>
    public Words Names => Plural.Either(Words.Names(Programs.Select(p => p.Name)));

    /// <summary>Whether a program is another project's than the code's, which what is said of it names.</summary>
    public bool Apart(ConfigurationProject program) => !PathNames.Same(program.Project, Project);

    /// <summary>A program's file as said of the code: its name, after the program's where that is another project
    /// ("Shop's appsettings.json").</summary>
    public Words Of(ConfigurationProject program, Words file) => Apart(program) ? WorkspaceWords.ProgramsFile(program.Name, file) : file;

    /// <summary>Every key the programs' sources give (<see cref="ConfigurationFiles.Given"/>), each with the program it was
    /// found for, a place two programs share once.</summary>
    public IReadOnlyList<(ConfigurationProject Program, GivenKey Given)> Given(Func<string, string?> text) =>
        [.. Programs.SelectMany(p => ConfigurationFiles.Given(p, text).Select(g => (p, g))).DistinctBy(g => (g.g.Key, g.g.By, g.g.File, g.g.Start))];

    /// <summary>The keys the programs' files give that a read's key names, or a section's (any under it), the settings'
    /// first, each with its program.</summary>
    public IReadOnlyList<(ConfigurationProject Program, GivenKey Given)> Where(Func<string, string?> text, string key, bool section) =>
        [.. Given(text).Where(g => g.Given.File is not null && ConfigurationFiles.Names(g.Given, key, section))];

    /// <summary>The environments the programs run in (<see cref="ConfigurationFiles.Environments"/>, a host's own default
    /// <see cref="ConfigurationFiles.HostDefault"/>), each once.</summary>
    public IReadOnlyList<string> Environments(Func<string, string?> text) =>
        [.. Programs.SelectMany(p => ConfigurationFiles.Environments(p.LaunchSettings, text, ConfigurationFiles.HostDefault)).Distinct(StringComparer.OrdinalIgnoreCase)];
}

/// <summary>What gives a configuration key: a settings file of the project's (of its folder, or one its code adds), a launch
/// profile's variable, the project's user secrets, a .env file, a compose file's environment or an AppHost's, or the
/// environment Passenger runs in.</summary>
public enum GivenBy
{
    Settings,
    LaunchProfile,
    UserSecrets,
    DotEnv,
    Compose,
    AppHost,
    Environment,
}

/// <summary>A configuration key given (sections joined by ':'), the file that gives it and the stretch of its name there
/// (none for the environment's), and its value as written (a string's characters, a JSON value's text).</summary>
public sealed record GivenKey(string Key, GivenBy By, string? File, int Start, int End, string? Value)
{
    /// <summary>Its value as a person may be shown it: a user secret's always as dots, any other masked by Passenger's rule for
    /// secrets (<see cref="Containers.ContainerSecrets.Shown"/>).</summary>
    public string Shown => Value is null ? string.Empty
        : By == GivenBy.UserSecrets && Value.Length > 0 ? Containers.ContainerSecrets.Masked
        : Containers.ContainerSecrets.Shown(Key.Split(':')[^1], Value);
}

/// <summary>Where a project's configuration keys are given before it runs, read as .NET's configuration reads them (keys
/// joined by ':', letter case aside): its appsettings.json and appsettings.{environment}.json for each environment its launch
/// profiles run in (Development where none says), its launch profiles' variables (<c>A__B</c>), its user secrets, the .env and
/// compose files beside it and above it that set <c>A__B</c>, an AppHost that names it, and Passenger's own environment, which a run
/// inherits. What a key nothing gives is warned of against, completion leaves out as given, and Go to Declaration goes to.</summary>
public static partial class ConfigurationFiles
{
    /// <summary>The environment a .NET host runs a program in where nothing names one, the program's own default.</summary>
    public const string HostDefault = "Production";

    /// <summary>The user secrets id whose secrets.json a file is, under the secrets' folder (<see cref="UserSecrets.Root"/>);
    /// null for any other file.</summary>
    public static string? SecretsIdOf(string path)
    {
        if (!Path.GetFileName(path).Equals("secrets.json", StringComparison.OrdinalIgnoreCase) || Path.GetDirectoryName(path) is not { } folder
            || Path.GetDirectoryName(folder) is not { } root)
        {
            return null;
        }
        return PathNames.Same(PathNames.Canonical(root), PathNames.Canonical(UserSecrets.Root)) ? Path.GetFileName(folder) : null;
    }

    /// <summary>The environments a program runs in from its launch profiles' file, each as a run of it runs in
    /// (<see cref="AspNetCoreVariables.RunEnvironment"/>): the profile's, else Passenger's own, else the program's own
    /// default, <paramref name="otherwise"/>, which is also the one where it has no profile.</summary>
    public static IReadOnlyList<string> Environments(string launchSettings, Func<string, string?> text, string otherwise)
    {
        HashSet<string> found = new(StringComparer.OrdinalIgnoreCase);
        foreach (Run.LaunchProfile profile in Run.LaunchProfile.Parse(text(launchSettings)))
        {
            found.Add(AspNetCoreVariables.RunEnvironment(profile.EnvironmentVariables.GetValueOrDefault, otherwise).Name);
        }
        return found.Count == 0 ? [AspNetCoreVariables.RunEnvironment(_ => null, otherwise).Name] : [.. found];
    }

    /// <summary>The files a run of the program in <paramref name="environment"/> reads its configuration from, in the order its
    /// host adds them, each over those before: appsettings.json, the environment's own, its user secrets in Development, then
    /// the files its code adds (<see cref="ConfigurationProject.Loaded"/>).</summary>
    public static IReadOnlyList<string> ReadInRun(ConfigurationProject project, string environment, Func<string, string?> text) =>
        [.. AppSettingsFiles.Read([environment]).Select(file => Path.Combine(project.Folder, file)),
            .. environment.Equals(Development, StringComparison.OrdinalIgnoreCase) && project.SecretsIn(text) is { } secrets ? [secrets] : (string[])[],
            .. project.Loaded.SelectMany(AppSettingsFiles.Matching)];

    /// <summary>The environment a host reads its user secrets in.</summary>
    private const string Development = "Development";

    /// <summary>Every key the project's sources give, with where.</summary>
    public static IReadOnlyList<GivenKey> Given(ConfigurationProject project, Func<string, string?> text)
    {
        List<GivenKey> given = [];
        foreach (string file in AppSettingsFiles.Read(Environments(project.LaunchSettings, text, HostDefault)))
        {
            string path = Path.Combine(project.Folder, file);
            given.AddRange(Flatten(text(path), path, GivenBy.Settings));
        }
        foreach (string loaded in project.Loaded.SelectMany(AppSettingsFiles.Matching))
        {
            given.AddRange(Flatten(text(loaded), loaded, GivenBy.Settings));
        }
        given.AddRange(LaunchVariables(text(project.LaunchSettings), project.LaunchSettings));
        if (project.SecretsIn(text) is { } secrets)
        {
            given.AddRange(Flatten(text(secrets), secrets, GivenBy.UserSecrets));
        }
        foreach (string env in project.ComposeFolders.SelectMany(f => FilesIn(f, ".env*")).Where(DotEnvFiles.Is))
        {
            given.AddRange(DotEnvFiles.Of(text(env)).Select(v => new GivenKey(v.Key.Replace("__", ":", StringComparison.Ordinal), GivenBy.DotEnv, env, v.Start, v.End, v.Value)));
        }
        foreach (string compose in project.ComposeFolders.SelectMany(f => FilesIn(f, "*.y*ml")).Where(Containers.ComposeFiles.IsCompose))
        {
            given.AddRange(Variables(text(compose), compose, GivenBy.Compose));
        }
        // An AppHost's code: C#, or an AppHost of another language's (TypeScript, Python, Go).
        foreach (string host in project.AppHostFolders.SelectMany(f => FilesIn(f, "*")).Where(f => PathNames.HasExtension(f, [".cs"]) || AppHostScripts.LanguageOf(f) is not null))
        {
            given.AddRange(Variables(text(host), host, GivenBy.AppHost));
        }
        foreach (System.Collections.DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            if (variable.Key is string name && name.Contains("__", StringComparison.Ordinal))
            {
                given.Add(new GivenKey(name.Replace("__", ":", StringComparison.Ordinal), GivenBy.Environment, null, 0, 0, variable.Value as string));
            }
        }
        return given;
    }

    private static IReadOnlyList<string> FilesIn(string folder, string pattern)
    {
        try
        {
            return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, pattern)] : [];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Whether the keys given hold one, letter case aside: the key itself with a value, or for a section any key under it.</summary>
    public static bool Gives(IReadOnlyList<GivenKey> given, string key, bool section) => given.Any(g => Names(g, key, section));

    /// <summary>Whether a key given is a read's, letter case aside: the key itself, or for a section one under it.</summary>
    public static bool Names(GivenKey given, string key, bool section) => given.Key.Equals(key, StringComparison.OrdinalIgnoreCase)
        || section && given.Key.Length > key.Length && given.Key[key.Length] == ':' && given.Key.StartsWith(key, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a key of the code's (<c>*</c> for any item or dictionary key) names a key written in a file, segment by
    /// segment, letter case aside.</summary>
    public static bool Matches(string pattern, IReadOnlyList<string> key)
    {
        string[] wanted = pattern.Split(':');
        return wanted.Length == key.Count && wanted.Zip(key).All(p => p.First == "*" || p.First.Equals(p.Second, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A JSON configuration file's keys as .NET reads them (<see cref="ConfigurationKeys"/>), each with its name's
    /// place and its value; none for a file that is not there or does not read.</summary>
    public static IReadOnlyList<GivenKey> Flatten(string? text, string file, GivenBy by) =>
        [.. ConfigurationKeys.Of(text).Select(k => new GivenKey(k.Key, by, file, k.Start, k.End, k.Value))];

    /// <summary>The launch profiles' variables, each a key with <c>__</c> read as ':'.</summary>
    private static IEnumerable<GivenKey> LaunchVariables(string? text, string file)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            yield break;
        }
        if (JsonText.Read(text)?.Member("profiles")?.Value is not { Kind: JsonText.Kind.Object } profiles)
        {
            yield break;
        }
        foreach (JsonText.Member profile in profiles.Members)
        {
            if (profile.Value.Member("environmentVariables")?.Value is not { Kind: JsonText.Kind.Object } variables)
            {
                continue;
            }
            foreach (JsonText.Member variable in variables.Members)
            {
                string written = text[variable.Value.Start..variable.Value.End];
                yield return new GivenKey(variable.Name.Replace("__", ":", StringComparison.Ordinal), GivenBy.LaunchProfile, file, variable.Start,
                    variable.Start + ConfigurationKeys.Quoted(text, variable.Start), written.StartsWith('"') ? ConfigurationKeys.Unquoted(written) : written);
            }
        }
    }

    /// <summary>The variables a compose file or an AppHost's code names as configuration keys (<c>Payments__ApiKey</c>, in any
    /// language's quotes), each a key with <c>__</c> read as ':'; their values are the run's, not read here.</summary>
    private static IEnumerable<GivenKey> Variables(string? text, string file, GivenBy by)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield break;
        }
        foreach (Match variable in Variable().Matches(text))
        {
            Group name = variable.Groups["name"];
            yield return new GivenKey(name.Value.Replace("__", ":", StringComparison.Ordinal), by, file, name.Index, name.Index + name.Length, null);
        }
    }

    [GeneratedRegex(@"(?<![\w.:-])(?<name>[A-Za-z_][\w.-]*__[\w.:-]+?)(?=\s*[:=""'`])")]
    private static partial Regex Variable();
}
