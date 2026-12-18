using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A server a connection names, as a person reads it: its host and port, each of several the driver tries in turn,
/// and the SSH host it is reached through (empty for none). One naming no server is no person's choice yet.</summary>
public sealed record SignInServer(string Server, string Through)
{
    public static readonly SignInServer Nobodys = new(string.Empty, string.Empty);

    public Words Shown => Through.Length == 0 ? Words.Verbatim(Server) : DatabaseWords.ThroughTunnel(Words.Verbatim(Server), Through);
}

/// <summary>The server each connection's cloud sign-in belongs to, by the account its settings are kept under: the one the
/// person chose it for, which alone is sent what it gives. A connection naming another, as a file of the folder written anew
/// may, is sent nothing until the person agrees (<see cref="DatabaseController"/> keeps and asks).</summary>
internal static class SignInServers
{
    private static readonly ConcurrentDictionary<string, SignInServer> Chosen = new(StringComparer.Ordinal);

    /// <summary>Takes the server a connection's sign-in belongs to, null for a connection with none.</summary>
    public static void Keep(string account, SignInServer? server)
    {
        if (server is null)
        {
            Chosen.TryRemove(account, out _);
        }
        else
        {
            Chosen[account] = server;
        }
    }

    /// <summary>The server a connection names now.</summary>
    public static SignInServer Of(DatabaseSource source)
    {
        string connection = DatabaseKinds.LaidOver(source.Kind, source.ConnectionString, source.Over);
        string server;
        if (source.Kind == DatabaseKind.SqlServer)
        {
            SqlConnectionStringBuilder sql = new(connection);
            server = string.Join(", ", new[] { sql.DataSource, sql.FailoverPartner }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(SqlServer));
        }
        else
        {
            (string hosts, int port) = DatabaseKinds.Endpoint(source.Kind, connection);
            server = string.Join(", ", hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(h => At(h, port)));
        }
        return new SignInServer(server.ToLowerInvariant(), source.Tunnel is { } tunnel ? (tunnel.Port > 0 ? At(tunnel.Host, tunnel.Port) : tunnel.Host).ToLowerInvariant() : string.Empty);
    }

    /// <summary>A host with its port, its own where it names one.</summary>
    private static string At(string host, int port) => host.Count(c => c == ':') == 1 || host.StartsWith('[') && host.Contains("]:", StringComparison.Ordinal) ? host
        : string.Create(CultureInfo.InvariantCulture, $"{(host.Contains(':') && !host.StartsWith('[') ? $"[{host}]" : host)}:{port}");

    /// <summary>A SQL Server address as host and port; one naming an instance, a pipe or a local database as it is written.</summary>
    private static string SqlServer(string address)
    {
        string named = address.Trim();
        named = named.StartsWith("tcp:", StringComparison.OrdinalIgnoreCase) ? named[4..] : named;
        string[] parts = named.Split(',', StringSplitOptions.TrimEntries);
        return named.AsSpan().ContainsAny('\\', ':', '(') || parts.Length > 2 || parts.Length == 2 && !int.TryParse(parts[1], CultureInfo.InvariantCulture, out _) ? named
            : $"{parts[0]}:{(parts.Length == 2 ? parts[1] : DatabaseKinds.Port(DatabaseKind.SqlServer).ToString(CultureInfo.InvariantCulture))}";
    }

    /// <summary>The server a connection's sign-in was chosen for; null where no one has chosen one.</summary>
    public static SignInServer? ChosenFor(DatabaseSource source) =>
        Chosen.TryGetValue(source.SettingsAccount, out SignInServer? server) && server != SignInServer.Nobodys ? server : null;

    /// <summary>Whether a connection's sign-in, where it has one, belongs to the server it names.</summary>
    public static bool Belongs(DatabaseSource source) => source.SignIn is null || ChosenFor(source) == Of(source);

    /// <summary>Whether keeping a connection so chooses where its sign-in goes: one given, or its server changed.</summary>
    public static bool Chooses(DatabaseSource? original, DatabaseSource given) =>
        given.SignIn is not null && (original is null || original.SignIn != given.SignIn || Of(original) != Of(given));

    /// <summary>The server a sign-in is taken as chosen for where the person gave it or changed its server (<see cref="Chooses"/>),
    /// to keep the connection or to try it: one they typed, the cloud's own, or the one they agreed to for a sign-in of that
    /// cloud before. Any other a file names is nobody's until they agree.</summary>
    public static SignInServer TakenFor(DatabaseSource? original, DatabaseSource given)
    {
        bool agreed = original?.SignIn is { } had && given.SignIn is { } now && CloudOf(had) == CloudOf(now) && Belongs(given);
        return given.Found is null || IsClouds(given) || agreed ? Of(given) : SignInServer.Nobodys;
    }

    /// <summary>Whether every server a connection names is its sign-in's cloud's own (<see cref="CloudHosts"/>).</summary>
    public static bool IsClouds(DatabaseSource source) => source.SignIn is { } signIn && Of(source).Server.Split(", ")
        .All(server => CloudHosts.Of(server) is var host && (signIn.Kind == CloudSignInKind.AzureEntra ? host == CloudHost.Azure : host is CloudHost.Aws or CloudHost.Rds));

    /// <summary>Where a connection's sign-in goes and how, for the person choosing it, and what to mind of its server: one
    /// naming any server not the cloud's own is said encrypted at most, never verified beside the warning.</summary>
    public static Words Said(DatabaseSource source, CloudSignIn signIn)
    {
        string connection = DatabaseKinds.LaidOver(source.Kind, source.ConnectionString, source.Over);
        Words now = Of(source).Shown;
        bool clouds = IsClouds(source);
        Words sent = DatabaseSsl.HeldTo(source.Kind, connection, signIn.Kind) is not { } held ? DatabaseWords.SignInSentTo(now)
            : clouds && DatabaseSsl.Verifies(source.Kind, held) ? DatabaseWords.SignInSentVerified(now) : DatabaseWords.SignInSentEncrypted(now);
        return !clouds ? DatabaseWords.SignInSentElsewhere(sent, CloudOf(signIn))
            : DatabaseSsl.Unverified(source.Kind, connection, signIn.Kind) ? DatabaseWords.SignInSentUnverified(sent) : sent;
    }

    /// <summary>The cloud a sign-in is of, by its name.</summary>
    [VerbatimWords("the clouds' own names, the same in every language")]
    public static string CloudOf(CloudSignIn signIn) => signIn.Kind == CloudSignInKind.AzureEntra ? "Azure" : "AWS";

    /// <summary>Refuses a connection whose sign-in belongs to another server than it names, before anything is asked of the
    /// cloud or sent.</summary>
    public static void Check(DatabaseSource source)
    {
        if (!Belongs(source))
        {
            Words now = Of(source).Shown;
            throw new RefusedException(ChosenFor(source) is { } was ? Refusals.SignInForAnotherServer(source.Named, now, was.Shown) : Refusals.SignInForNoServer(source.Named, now));
        }
    }
}
