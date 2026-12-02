using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Aspire;

/// <summary>An AppHost as its parameters' values are read: its project file (or single file) and its UserSecretsId as
/// MSBuild evaluated it, none for one without.</summary>
public sealed record AspireAppHostSettings(string AppHost, string? UserSecretsId)
{
    public string Folder => Path.GetDirectoryName(AppHost)!;

    /// <summary>Its user secrets' file, there or not, by its id (<see cref="UserSecrets.Of"/>); null without one.</summary>
    public string? SecretsIn(Func<string, string?> text) => UserSecrets.FileOf(UserSecrets.Of(AppHost, UserSecretsId, text));

    /// <summary>Its appsettings.json, there or not.</summary>
    public string Settings => Path.Combine(Folder, AppSettingsFiles.Base);

    /// <summary>The file its launch profiles are in, there or not.</summary>
    public string LaunchSettings => Passenger.Host.ProgramFiles.IsProgram(AppHost) ? Run.LaunchProfile.FileSettingsPath(AppHost) : Run.LaunchProfile.SettingsIn(Folder);
}

/// <summary>Where Aspire keeps an AppHost's secrets for each environment it runs in, apart from its user secrets: what
/// <c>aspire secret set</c> writes and the AppHost reads beside them, .aspire/secrets/ID/ENVIRONMENT.json in the person's
/// home (by the AppHost's UserSecretsId, or an AppHost of another language's path, <see cref="IdOf"/>), or under <see cref="Variable"/>'s folder in its place; an environment's file
/// named in any letter case, as Aspire takes the name.</summary>
public static class AspireSecrets
{
    /// <summary>The folder kept in place of the person's when set.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_ASPIRE_SECRETS";

    public static string Root => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } given ? given
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".aspire", "secrets");

    /// <summary>The id the aspire CLI keeps an AppHost of another language's secrets under, by its full path as Passenger runs
    /// it (<c>aspire run --apphost</c>): <c>aspire-</c> and the first 32 hexadecimal digits of the SHA-256 of the path in
    /// lower case, as <c>aspire secret path</c> names its folder.</summary>
    public static string IdOf(string appHost) =>
        "aspire-" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(appHost.ToLowerInvariant())))[..32];

    /// <summary>The environment an AppHost of another language runs in: the one its CLI profile names
    /// (<see cref="AspireAppHosts.CliProfile"/>), else Development. Reads the disk.</summary>
    public static string EnvironmentOf(string appHost) => AspNetCoreVariables.EnvironmentOf(AspireAppHosts.CliProfile(appHost).GetValueOrDefault, "Development");

    /// <summary>The file the aspire CLI keeps an AppHost of another language's secrets of an environment in, there or not:
    /// one there under any letter case, else the environment's name as given.</summary>
    public static string FileOf(string appHost, string environment) =>
        FilesOf(IdOf(appHost), [environment]).FirstOrDefault() ?? Path.Combine(Root, IdOf(appHost), environment + ".json");

    /// <summary>The secrets files of an id that are there for the environments given; none for an id that names no folder.</summary>
    public static IReadOnlyList<string> FilesOf(string? id, IReadOnlyList<string> environments)
    {
        string? folder = UserSecrets.NamesFolder(id) ? Path.Combine(Root, id!) : null;
        if (folder is null || !Directory.Exists(folder))
        {
            return [];
        }
        try
        {
            return [.. Directory.EnumerateFiles(folder, "*.json").Where(file => environments.Contains(Path.GetFileNameWithoutExtension(file), StringComparer.OrdinalIgnoreCase))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}

/// <summary>An AppHost's parameters' values where Passenger can know them before it runs: <c>Parameters:NAME</c> in the
/// settings files it reads in the environments its launch profiles run it in (<see cref="ConfigurationFiles.Environments"/>),
/// in its user secrets and in Aspire's secrets of those environments (<see cref="AspireSecrets"/>) (an environment variable
/// or the command line only a run has), and the change that sets one: in the user secrets for a secret, else in
/// appsettings.json, every other character of the file kept. A value is never read back out of any, only whether it is there.</summary>
public static class AspireParameters
{
    /// <summary>Whether the AppHost's configuration gives a parameter a value, read from <paramref name="text"/> (an open
    /// file's text as it stands, else the disk's).</summary>
    public static bool HasValue(AspireAppHostSettings host, string name, Func<string, string?> text)
    {
        IReadOnlyList<string> environments = ConfigurationFiles.Environments(host.LaunchSettings, text);
        return AppSettingsFiles.Read(environments).Select(file => Path.Combine(host.Folder, file))
            .Append(host.SecretsIn(text)).OfType<string>()
            .Concat(AspireSecrets.FilesOf(UserSecrets.Of(host.AppHost, host.UserSecretsId, text), environments))
            .Any(file => Holds(text(file), name));
    }

    /// <summary>Whether Aspire's secrets of an AppHost of another language give a parameter a value in the environment it runs
    /// in (<see cref="AspireSecrets.EnvironmentOf"/>), read from <paramref name="text"/>. Reads the disk.</summary>
    public static bool ScriptHasValue(string appHost, string name, Func<string, string?> text) =>
        AspireSecrets.FilesOf(AspireSecrets.IdOf(appHost), [AspireSecrets.EnvironmentOf(appHost)]).Any(file => Holds(text(file), name));

    /// <summary>Whether a configuration file's text gives Parameters:NAME a value, its keys read as .NET's configuration
    /// reads them (nested objects joined by ':', letter case aside), the name also with its dashes as underscores.</summary>
    private static bool Holds(string? text, string name)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }
        HashSet<string> wanted = new(StringComparer.OrdinalIgnoreCase) { $"Parameters:{name}", $"Parameters:{name.Replace('-', '_')}" };
        try
        {
            using JsonDocument read = JsonDocument.Parse(text, LenientJson.Document);
            return Keys(read.RootElement, string.Empty).Any(wanted.Contains);
        }
        catch (JsonException)
        {
            return false;
        }

        static IEnumerable<string> Keys(JsonElement element, string prefix)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    foreach (string key in Keys(property.Value, prefix.Length == 0 ? property.Name : $"{prefix}:{property.Name}"))
                    {
                        yield return key;
                    }
                }
            }
            else if (element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Array or JsonValueKind.Undefined) && prefix.Length > 0)
            {
                yield return prefix;
            }
        }
    }

    /// <summary>A configuration file's text with a parameter's value set (a new file's whole text when it has none), or why
    /// it cannot be: where the file has its key already (with no value, null), there, flat or in its Parameters object,
    /// so the configuration never reads the key twice; else in user secrets for a secret (as <c>dotnet user-secrets set</c>
    /// writes them, beside a Parameters object when the file has one), else in appsettings.json's Parameters object.</summary>
    public static (string? Text, Words? Problem) Setting(string path, string? was, string name, bool secret, string value)
    {
        if (string.IsNullOrWhiteSpace(was))
        {
            JsonObject made = secret ? new JsonObject { [$"Parameters:{name}"] = value } : new JsonObject { ["Parameters"] = new JsonObject { [name] = value } };
            return (made.ToJsonString(new JsonSerializerOptions(JsonText.Written) { WriteIndented = true }) + "\n", null);
        }
        (string? changed, Words? problem) = KeyIn(was, name) switch
        {
            ({ } flat, null) => JsonText.SetInRoot(was, flat, null, value),
            ({ } parameters, { } entry) => JsonText.SetInRoot(was, parameters, entry, value),
            _ => !secret || NestsParameters(was) ? JsonText.SetInRoot(was, "Parameters", name, value) : JsonText.SetInRoot(was, $"Parameters:{name}", null, value),
        };
        return changed is null ? (null, AspireWords.FileNotChanged(Words.Verbatim(Path.GetFileName(path)), problem!)) : (changed, null);
    }

    /// <summary>Where a configuration file's root has a parameter's key, as written: a flat <c>Parameters:NAME</c> member
    /// (its entry null), or the Parameters object's member and its NAME entry, letter case aside, the name also with its
    /// dashes as underscores, the last of each that .NET's configuration reads; nulls where it has none.</summary>
    private static (string? Member, string? Entry) KeyIn(string text, string name)
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase) { name, name.Replace('-', '_') };
        try
        {
            using JsonDocument read = JsonDocument.Parse(text, LenientJson.Document);
            if (read.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }
            (string? Member, string? Entry) found = (null, null);
            foreach (JsonProperty member in read.RootElement.EnumerateObject())
            {
                if (member.Name.Split(':', 2) is [{ } section, { } key] && section.Equals("Parameters", StringComparison.OrdinalIgnoreCase) && names.Contains(key))
                {
                    found = (member.Name, null);
                }
                else if (member.Name.Equals("Parameters", StringComparison.OrdinalIgnoreCase) && member.Value.ValueKind == JsonValueKind.Object
                    && member.Value.EnumerateObject().Select(entry => entry.Name).LastOrDefault(names.Contains) is { } entry)
                {
                    found = (member.Name, entry);
                }
            }
            return found;
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    /// <summary>Whether a configuration file keeps its parameters in a Parameters object rather than as flat keys.</summary>
    private static bool NestsParameters(string text)
    {
        try
        {
            using JsonDocument read = JsonDocument.Parse(text, LenientJson.Document);
            return read.RootElement.ValueKind == JsonValueKind.Object && read.RootElement.EnumerateObject()
                .Any(p => p.Name.Equals("Parameters", StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Object);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
