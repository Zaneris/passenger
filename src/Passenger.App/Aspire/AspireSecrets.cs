using System.Text.Json.Nodes;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Aspire;

/// <summary>Where Aspire keeps an AppHost's secrets for each environment it runs in, apart from its user secrets: what
/// <c>aspire secret set</c> writes and the AppHost reads beside them, .aspire/secrets/ID/ENVIRONMENT.json in the person's
/// home (by the AppHost's UserSecretsId, or an AppHost of another language's path, <see cref="IdOf"/>), or under
/// <see cref="Variable"/>'s folder in its place; an environment's file named in any letter case, as Aspire takes the name.</summary>
public static partial class AspireSecrets
{
    /// <summary>The folder kept in place of the person's when set.</summary>
    [IdentifierHome]
    public const string Variable = "PASSENGER_ASPIRE_SECRETS";

    public static string Root => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } given ? given
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".aspire", "secrets");

    /// <summary>The environment an AppHost runs in where nothing names one, as the aspire CLI runs it.</summary>
    public const string AppHostDefault = "Development";

    /// <summary>The environment an AppHost of another language runs in (<see cref="AspNetCoreVariables.RunEnvironment"/>):
    /// the one its CLI profile names (<see cref="AspireAppHosts.CliProfile"/>), else Passenger's own, else
    /// <see cref="AppHostDefault"/>. Reads the disk.</summary>
    public static string EnvironmentOf(string appHost) => AspNetCoreVariables.RunEnvironment(AspireAppHosts.CliProfile(appHost).GetValueOrDefault, AppHostDefault).Name;

    /// <summary>The file the aspire CLI keeps an AppHost of another language's secrets of an environment in, there or not:
    /// one there under any letter case, else the environment's name as given.</summary>
    public static string FileOf(string appHost, string environment) => FileIn(IdOf(appHost), environment)!;

    /// <summary>The file Aspire keeps the secrets of an id (a C# AppHost's UserSecretsId, another's <see cref="IdOf"/>) for an
    /// environment in, there or not: one there under any letter case, else the environment's name as given; null for an id
    /// that names no folder.</summary>
    public static string? FileIn(string id, string environment) => !UserSecrets.NamesFolder(id) ? null
        : FilesOf(id, [environment]).FirstOrDefault() ?? Path.Combine(Root, id, environment + ".json");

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
