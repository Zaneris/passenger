using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Aspire;

/// <summary>Where Aspire keeps an AppHost's secrets for each environment it runs in, apart from its user secrets: what
/// <c>aspire secret set</c> writes and the AppHost reads beside them, .aspire/secrets/ID/ENVIRONMENT.json in the person's
/// home (by the AppHost's UserSecretsId, or an AppHost of another language's path, <see cref="IdOf"/>), or under
/// <see cref="Variable"/>'s folder in its place; an environment's file named in any letter case, as Aspire takes the name.</summary>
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

    /// <summary>A file of an AppHost of another language's secrets with a parameter's value set, or why it cannot be (<see
    /// cref="AspireParameters.Setting"/>, as a secret); a new one, or one holding nothing, as <c>aspire secret set</c> writes
    /// it, its one flat key indented two spaces and nothing after its closing brace.</summary>
    public static (string? Text, Words? Problem) Setting(string path, string? was, string name, string value) =>
        was is null || was.AsSpan().Trim() is "" or "{}" ? (JsonText.Laid(new JsonObject { [$"Parameters:{name}"] = value }), null)
            : AspireParameters.Setting(path, was, name, secret: true, value);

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
