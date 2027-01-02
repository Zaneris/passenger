using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Where a connection's login goes and how, none of its secrets among it: its server as a person reads it (its host
/// and port, each of several the driver tries in turn; a database file's path), the SSH host it is reached through (empty for
/// none), and all else that may change who is given the login (<see cref="LoginServers.Of"/>). One naming no server is no
/// person's choice yet.</summary>
public sealed record LoginServer(string Server, string Through)
{
    public static LoginServer Nobodys { get; } = new(string.Empty, string.Empty);

    /// <summary>Whether it is no person's choice: it names nothing at all.</summary>
    public bool IsNobodys => Server.Length == 0 && Through.Length == 0 && Ssl is null && Options.Count == 0;

    /// <summary>What stands for an option's value that is a secret, before what tells it from another.</summary>
    internal const string Unsaid = ContainerSecrets.Masked;

    public DatabaseKind Kind { get; init; }

    public string User { get; init; } = string.Empty;

    /// <summary>How the driver holds the server to SSL, where its engine's is read (<see cref="DatabaseEngine.SslOffered"/>); null elsewhere.</summary>
    public SslChoice? Ssl { get; init; }

    /// <summary>The file its certificate is verified by, empty for none.</summary>
    public string Authority { get; init; } = string.Empty;

    /// <summary>The tunnel's user and key file as given, empty for its configuration's.</summary>
    public string TunnelUser { get; init; } = string.Empty;

    public string TunnelKey { get; init; } = string.Empty;

    public CloudSignIn? SignIn { get; init; }

    /// <summary>Every other option its driver is given, by name, but those that say nothing of where the login goes.</summary>
    public Dictionary<string, string> Options { get; init; } = [];

    public Words Shown => Through.Length == 0 ? Words.Verbatim(Server) : DatabaseWords.ThroughTunnel(Words.Verbatim(Server), Through);

    /// <summary>Whether a login that belongs here goes to <paramref name="now"/> with nothing asked: to the same place, by the
    /// same way, as the same user, held to SSL no less.</summary>
    public bool Holds(LoginServer now) => !IsNobodys && Kind == now.Kind && SameServer(now) && User == now.User && TunnelUser == now.TunnelUser && TunnelKey == now.TunnelKey
        && SignIn == now.SignIn && HoldsSsl(now) && HoldsAuthority(now) && Options.Count == now.Options.Count
        && Options.All(option => now.Options.TryGetValue(option.Key, out string? value) && value == option.Value);

    /// <summary>Whether two reach one server through one tunnel.</summary>
    public bool SameServer(LoginServer other) => Server == other.Server && Through == other.Through;

    private bool HoldsSsl(LoginServer now) => Ssl is null ? now.Ssl is null : now.Ssl >= Ssl;

    /// <summary>The file matters only where the server was verified by it: before, any server passed.</summary>
    private bool HoldsAuthority(LoginServer now) => Ssl is null or < SslChoice.VerifyAuthority || Authority == now.Authority;

    /// <summary>What differs of <paramref name="now"/> beside its server, each named and said as it is and as it was, in the
    /// order the connection dialog has them, no secret among them.</summary>
    public IEnumerable<(Words Label, Words Now, Words Was)> Changes(LoginServer now)
    {
        if (Kind != now.Kind)
        {
            yield return (DatabaseWords.ProviderLabel, now.Kind.Engine.Title, Kind.Engine.Title);
        }
        if (User != now.User)
        {
            yield return (DatabaseWords.UserLabel, Named(now.User), Named(User));
        }
        if (!HoldsSsl(now))
        {
            yield return (DatabaseWords.EncryptionLabel, Said(now.Ssl), Said(Ssl));
        }
        if (!HoldsAuthority(now))
        {
            yield return (DatabaseWords.CertificateLabel, Named(now.Authority), Named(Authority));
        }
        if (SignIn != now.SignIn)
        {
            yield return (DatabaseWords.SignInLabel, Said(now.SignIn), Said(SignIn));
        }
        if (TunnelUser != now.TunnelUser)
        {
            yield return (DatabaseWords.SshUserLabel, Named(now.TunnelUser), Named(TunnelUser));
        }
        if (TunnelKey != now.TunnelKey)
        {
            yield return (DatabaseWords.SshKeyFileLabel, Named(now.TunnelKey), Named(TunnelKey));
        }
        foreach (string option in Options.Keys.Union(now.Options.Keys).Order(StringComparer.Ordinal))
        {
            (string value, string before) = (now.Options.GetValueOrDefault(option, string.Empty), Options.GetValueOrDefault(option, string.Empty));
            if (value != before)
            {
                yield return (Words.Verbatim(option), Named(value), Named(before));
            }
        }
    }

    private static Words Named(string value) => value.Length == 0 ? DatabaseWords.NoneBefore
        : value.StartsWith(Unsaid, StringComparison.Ordinal) ? Words.Verbatim(Unsaid) : ContainerSecrets.InSaid(Words.Verbatim(value));

    private static Words Said(SslChoice? ssl) => ssl is { } choice ? DatabaseSsl.Titles[(int)choice] : DatabaseWords.NoneBefore;

    /// <summary>A sign-in by what tells it from another: its kind, then what it names.</summary>
    private static Words Said(CloudSignIn? signIn) => signIn is null ? DatabaseWords.NoneBefore : Words.Joined(", ",
        [CloudSignIns.Titles[(int)signIn.Kind], .. new[] { signIn.Account, signIn.Tenant, signIn.Profile, signIn.Secret, signIn.Cluster, signIn.Region }.Where(n => n.Length > 0).Select(Words.Verbatim)]);
}

/// <summary>A login that would go elsewhere than where it belongs: where the connection sends it now, where it belongs (null
/// where no one knows), and whether nothing of it is kept, so that the person's own first connect says where it belongs.</summary>
public sealed record LoginElsewhere(DatabaseSource Source, LoginServer Now, LoginServer? Was, bool FirstOfItsOwn)
{
    /// <summary>Why the connection is not opened, for the person and an agent.</summary>
    public Words Why => Was is not { } was ? Refusals.SignInForNoServer(Source.Named, Now.Shown)
        : was.SameServer(Now) ? Refusals.LoginChanged(Source.Named) : Refusals.SignInForAnotherServer(Source.Named, Now.Shown, was.Shown);
}

/// <summary>Where each connection's login belongs, by the account its settings are kept under: a password or tunnel's secret
/// the system's store keeps, a cloud sign-in, or one the person's system or driver gives for them (Windows', Kerberos', a
/// password file's, an SSH agent's). It is sent only as the person chose, typed, agreed or first connected; a connection a
/// folder's file changed since is sent nothing until they agree (<see cref="DatabaseController"/> keeps and asks).</summary>
public static class LoginServers
{
    private static readonly ConcurrentDictionary<string, LoginServer> Chosen = new(StringComparer.Ordinal);

    /// <summary>The options that say nothing of who is given a login or how it is guarded, as <see cref="Name"/> writes them;
    /// any other a driver knows, or comes to know, counts.</summary>
    private static readonly HashSet<string> Harmless =
    [
        "applicationname", "app", "clientname", "workstationid", "timeout", "connecttimeout", "connectiontimeout", "commandtimeout", "defaultcommandtimeout", "internalcommandtimeout",
        "cancellationtimeout", "pooling", "minpoolsize", "maxpoolsize", "minimumpoolsize", "maximumpoolsize", "connectionlifetime", "connectionidletimeout", "connectionidlelifetime",
        "connectionpruninginterval", "connectionreset", "loadbalancetimeout", "poolblockingperiod", "keepalive", "tcpkeepalive", "tcpkeepalivetime", "tcpkeepaliveinterval", "packetsize",
        "readbuffersize", "writebuffersize", "socketreceivebuffersize", "socketsendbuffersize", "maxautoprepare", "autoprepareminusages",
    ];

    /// <summary>The options a server's address is written in, which <see cref="LoginServer.Server"/> says.</summary>
    private static readonly HashSet<string> Addressing = ["host", "server", "port", "datasource", "failoverpartner", "contactpoints"];

    private static readonly HashSet<string> Users = ["user", "username", "userid", "uid"];

    /// <summary>The options <see cref="LoginServer.Ssl"/> says.</summary>
    private static readonly HashSet<string> Encrypting = ["sslmode", "encrypt", "trustservercertificate"];

    /// <summary>Takes where a connection's login belongs, null for one of which nothing is known.</summary>
    public static void Keep(string account, LoginServer? server)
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

    /// <summary>Where a connection's login goes now, whichever of its server's databases it opens.</summary>
    public static LoginServer Of(DatabaseSource source) =>
        Of(source.Kind, DatabaseKinds.LaidOver(source.Kind, source.ConnectionString, source.Over), source.Tunnel, source.SignIn);

    /// <summary>Where a login goes by a connection string whole, through its tunnel.</summary>
    public static LoginServer Of(DatabaseKind kind, string whole, SshTunnel? through = null, CloudSignIn? signIn = null)
    {
        DatabaseEngine engine = kind.Engine;
        (string connection, string secret) = KeptConnection.Split(kind, whole);
        string server = ServerOf(engine, connection);
        SslSettings? ssl = engine.SslOffered ? engine.SslOf(connection) : null;
        string user = string.Empty;
        Dictionary<string, string> options = new(StringComparer.Ordinal);
        bool typed = engine.Builder(string.Empty).GetType() != typeof(DbConnectionStringBuilder);
        // The option that differs as another database of the server is opened says that alone.
        Dictionary<string, string> elsewhere = engine.OptionsOf(engine.InDatabase(connection, "1")).DistinctBy(o => o.Key).ToDictionary(o => o.Key, o => o.Value, StringComparer.Ordinal);
        foreach ((string key, string value) in engine.OptionsOf(engine.InDatabase(connection, "0")))
        {
            if (elsewhere.GetValueOrDefault(key) != value)
            {
                continue;
            }
            string name = Name(key);
            if (Users.Contains(name))
            {
                // Of two spellings no one says which the driver takes.
                user = user.Length == 0 || user == value ? value : $"{user}, {value}";
            }
            else if (!(value.Length == 0 || Harmless.Contains(name)
                || Addressing.Contains(name) && (typed || value.Split(',').All(address => server.Contains(address.Trim(), StringComparison.OrdinalIgnoreCase)))
                || ssl is not null && (Encrypting.Contains(name) || value == ssl.Authority)))
            {
                options[key] = ContainerSecrets.Secret(key) ? LoginServer.Unsaid + FileNames.Hash(value, 16) : value;
            }
        }
        // Each of the string's own secrets by its name alone: one a file adds counts, whatever it holds.
        foreach (string key in new DbConnectionStringBuilder { ConnectionString = secret }.Keys)
        {
            options[key] = LoginServer.Unsaid;
        }
        return new LoginServer(server, through is { } tunnel ? (tunnel.Port > 0 ? At(tunnel.Host, tunnel.Port) : tunnel.Host).ToLowerInvariant() : string.Empty)
        {
            Kind = kind,
            User = user,
            Ssl = ssl is null ? null : engine.SslHeld(connection),
            Authority = ssl?.Authority ?? string.Empty,
            TunnelUser = through?.User ?? string.Empty,
            TunnelKey = through?.KeyFile ?? string.Empty,
            SignIn = signIn,
            Options = options,
        };
    }

    /// <summary>What is laid over a found connection's own string, whose server its file names with its login: its settings and
    /// tunnel alone, unless it signs in to a cloud.</summary>
    public static LoginServer RecordOf(DatabaseSource source) => Of(source.Found is null || source.SignIn is not null ? source : source with { ConnectionString = string.Empty });

    private static string Name(string key) => string.Concat(key.Where(c => c is not (' ' or '_' or '-'))).ToLowerInvariant();

    private static string ServerOf(DatabaseEngine engine, string connection)
    {
        if (engine.IsFile)
        {
            return engine.FileOf(connection) is { Length: > 0 } file ? file : ":memory:";
        }
        if (engine.ServersNamed(connection) is { } named)
        {
            return string.Join(", ", named.Where(s => !string.IsNullOrWhiteSpace(s)).Select(SqlServer)).ToLowerInvariant();
        }
        (string hosts, int port) = engine.Endpoint(connection);
        return string.Join(", ", hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(h => At(h, port))).ToLowerInvariant();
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
            : $"{parts[0]}:{(parts.Length == 2 ? parts[1] : DatabaseKind.SqlServer.Engine.Port.ToString(CultureInfo.InvariantCulture))}";
    }

    /// <summary>Where a connection's login belongs; null where no one has said.</summary>
    public static LoginServer? ChosenFor(DatabaseSource source) =>
        Chosen.TryGetValue(source.SettingsAccount, out LoginServer? server) && !server.IsNobodys ? server : null;

    /// <summary>Whether its driver takes the connection's string at all; one it does not is sent nothing, its driver saying why.</summary>
    public static bool Reads(DatabaseSource source)
    {
        try
        {
            source.Engine.Read(DatabaseKinds.LaidOver(source.Kind, source.ConnectionString, source.Over));
            return true;
        }
        catch (Exception unread) when (unread is ArgumentException or FormatException or OverflowException)
        {
            return false;
        }
    }

    /// <summary>Whether a connection's login goes where it belongs, as far as is known without asking the system's store: one
    /// not kept is as it was just typed, and one found goes where its own string says but for what is laid over it.</summary>
    public static bool Belongs(DatabaseSource source)
    {
        if (!Reads(source))
        {
            return true;
        }
        if (source.SignIn is null && (source.Found is null ? !source.SecretKept : source.Over.Length == 0 && source.Tunnel is null || Of(Bare(source)).Holds(Of(source))))
        {
            return true;
        }
        return ChosenFor(source)?.Holds(RecordOf(source)) == true;
    }

    /// <summary>A found connection as its own string says it, nothing laid over it.</summary>
    private static DatabaseSource Bare(DatabaseSource source) => source with { Over = string.Empty, Tunnel = null };

    /// <summary>The login a connection would send elsewhere than where it belongs, or nowhere anyone chose; null where it sends
    /// none, or sends it where it belongs. Reads the system's store, so off the window's thread.</summary>
    public static LoginElsewhere? Elsewhere(DatabaseSource source)
    {
        if (Belongs(source))
        {
            return null;
        }
        bool kept = source.SignIn is not null || IsKept(source);
        if (!kept && !Lends(source.Kind, DatabaseKinds.LaidOver(source.Kind, source.ConnectionString, source.Over), source.Tunnel))
        {
            return null;
        }
        LoginServer? was = ChosenFor(source);
        LoginServer? shown = source.Found is null || source.SignIn is not null ? was
            : was is null ? Of(Bare(source)) : Of(Bare(source)) with { Through = was.Through, TunnelUser = was.TunnelUser, TunnelKey = was.TunnelKey, Ssl = was.Ssl };
        return new LoginElsewhere(source, Of(source), shown, FirstOfItsOwn: was is null && !kept);
    }

    /// <summary>Whether a connection has a secret of the person's: one the system's store keeps, or may, where it doesn't say
    /// (<see cref="SystemCredentials.MayKeep"/>), or its found string's own.</summary>
    private static bool IsKept(DatabaseSource source) =>
        (source.Found is null ? SystemCredentials.MayKeep(DatabaseController.CredentialService, source.Account) : KeptConnection.Split(source.Kind, source.ConnectionString).Secret.Length > 0)
        || source.Tunnel is not null && SystemCredentials.MayKeep(DatabaseController.CredentialService, source.TunnelAccount);

    /// <summary>Whether another machine is given a login no one kept, in the person's name: its driver's or system's own, an
    /// SSH agent's or key's through a tunnel, or Windows' to the host of a share a file of the connection's lies on. One that
    /// stays on this machine needs no one's word, so an agent opens a local server that asks for no password.</summary>
    public static bool Lends(DatabaseKind kind, string whole, SshTunnel? through = null)
    {
        LoginServer now = Of(kind, whole);
        return through is not null || kind.Engine.LendsLogin(whole) && !StaysHere(now) || now.Options.Values.Append(now.Authority).Append(kind.Engine.IsFile ? now.Server : string.Empty).Any(OnShare);
    }

    /// <summary>Whether every server a login goes to is this machine by a name or address that always means it, a Unix
    /// socket's path among them, and no option hands the connection on to another.</summary>
    private static bool StaysHere(LoginServer now) => now.Server.Split(", ").All(IsHere)
        && !now.Options.Keys.Any(o => Name(o) is var name && (name.Contains("proxy", StringComparison.Ordinal) || name.Contains("redirect", StringComparison.Ordinal)));

    private static bool IsHere(string server)
    {
        if (server.StartsWith("(localdb)", StringComparison.Ordinal))
        {
            return true;
        }
        string host = server.StartsWith('[') ? server[1..Math.Max(1, server.IndexOf(']'))]
            : server.LastIndexOf(':') is var port and > 1 ? server[..port] : server;
        if (Path.IsPathFullyQualified(host) || host.StartsWith('@'))
        {
            return !OnShare(host);
        }
        // SQL Server's instance after its host.
        host = host.IndexOf('\\') is var instance and > 0 ? host[..instance] : host;
        return host is "localhost" or "." or "(local)" || System.Net.IPAddress.TryParse(host, out System.Net.IPAddress? address) && System.Net.IPAddress.IsLoopback(address);
    }

    private static bool OnShare(string value) => value.Length > 0 && FoundPaths.WhyNotAsked(value) is FoundPathRefusal.Share or FoundPathRefusal.Automounted;

    /// <summary>Whether keeping a connection so chooses where its sign-in goes: one given, or where it goes changed.</summary>
    public static bool Chooses(DatabaseSource? original, DatabaseSource given) =>
        given.SignIn is not null && (original is null || original.SignIn != given.SignIn || Moves(original, given));

    /// <summary>Whether two connections' logins go to different places, or guarded otherwise.</summary>
    public static bool Moves(DatabaseSource original, DatabaseSource given)
    {
        (LoginServer from, LoginServer to) = (Of(original), Of(given));
        return !from.Holds(to) || !to.Holds(from);
    }

    /// <summary>Where a sign-in is taken as chosen for where the person gave it or changed its server (<see cref="Chooses"/>),
    /// to keep the connection or to try it: the server they typed, the cloud's own, or the one they agreed to for a sign-in of
    /// that cloud before. Any other a file names is nobody's until they agree.</summary>
    public static LoginServer TakenFor(DatabaseSource? original, DatabaseSource given)
    {
        bool agreed = original?.SignIn is { } had && given.SignIn is { } now && CloudOf(had) == CloudOf(now) && ChosenFor(original)?.SameServer(Of(given)) == true;
        return given.Found is null || IsClouds(given) || agreed ? Of(given) : LoginServer.Nobodys;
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

    /// <summary>Refuses a connection whose login would go elsewhere than where it belongs, before it is read, asked of a cloud
    /// or sent: asked of the very connection about to open, whatever its file says by now.</summary>
    public static void Check(DatabaseSource source)
    {
        if (Elsewhere(source) is { } elsewhere)
        {
            throw new RefusedException(elsewhere.Why);
        }
    }
}
