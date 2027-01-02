using System.Net.Http.Headers;
using Passenger.App.Agents;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Packages;

/// <summary>The logins Unity's Package Manager keeps for scoped registries in the person's .upmconfig.toml
/// (<see cref="UnityUserFolders.PackageManagerSettings"/>), a table for each registry's address
/// (<c>[npmAuth."https://host/registry"]</c>) with a token sent as Bearer or <c>_auth</c> as Basic: read, never written, and
/// given only to the registry at the address each is kept for, whatever a project's manifest calls it. A value is told to
/// nobody: a caller learns that a login is held, and hands it to a request.</summary>
public sealed class UnityLogins
{
    /// <summary>The table Unity keeps the logins under.</summary>
    private const string Table = "npmAuth";

    /// <summary>The most of the file that is read.</summary>
    private const long Most = 1024 * 1024;

    private readonly IReadOnlyList<(string Registry, AuthenticationHeaderValue Header)> held;

    private UnityLogins(string file, IReadOnlyList<(string, AuthenticationHeaderValue)> held) => (File, this.held) = (file, held);

    /// <summary>No login, of no file.</summary>
    public static UnityLogins None { get; } = new(string.Empty, []);

    /// <summary>The file they are read from, whether or not it is there.</summary>
    public string File { get; }

    /// <summary>The logins the person's file holds now; none where it is missing or does not read. It reads the disk.</summary>
    public static UnityLogins Read()
    {
        string file = UnityUserFolders.PackageManagerSettings;
        try
        {
            FileInfo kept = new(file);
            return kept.Exists && kept.Length <= Most && FileText.Load(file)?.Text is { } text ? Of(file, text) : new UnityLogins(file, []);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return new UnityLogins(file, []);
        }
    }

    /// <summary>The logins a file's text holds.</summary>
    public static UnityLogins Of(string file, string text) => new(file,
        [.. TomlTables.Under(text, Table).Select(t => (KeyOf(t.Key), HeaderOf(t.Table))).Where(l => l.Item1 is not null && l.Item2 is not null).Select(l => (l.Item1!, l.Item2!))]);

    /// <summary>Whether a login is held for the registry at an address.</summary>
    public bool Holds(Uri registry) => HeaderFor(registry) is not null;

    /// <summary>Gives a request to the registry at <paramref name="registry"/> the login held for it, where the request goes to
    /// that registry's own server; whether it did.</summary>
    public bool Give(HttpRequestMessage request, Uri registry)
    {
        if (request.RequestUri is not { } asked || HeaderFor(registry) is not { } header || Uri.Compare(asked, registry, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return false;
        }
        request.Headers.Authorization = header;
        return true;
    }

    private AuthenticationHeaderValue? HeaderFor(Uri registry) => KeyOf(registry.AbsoluteUri) is { } key ? held.FirstOrDefault(l => l.Registry == key).Header : null;

    /// <summary>An address as logins are kept by: its scheme, host and port, and its path in its own letter case without a last
    /// slash; null for one that is no web address.</summary>
    private static string? KeyOf(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? uri.GetComponents(UriComponents.SchemeAndServer, UriFormat.UriEscaped) + uri.AbsolutePath.TrimEnd('/') : null;

    private static AuthenticationHeaderValue? HeaderOf(string table) =>
        Sendable(TomlTables.Text(table, "token")) is { } token ? new("Bearer", token)
        : Sendable(TomlTables.Text(table, "_auth")) is { } basic ? new("Basic", basic) : null;

    /// <summary>A value a header takes: printable ASCII with no space; null for any other.</summary>
    private static string? Sendable(string? value) => value is { Length: > 0 } && value.All(c => c is > ' ' and < (char)127) ? value : null;
}
