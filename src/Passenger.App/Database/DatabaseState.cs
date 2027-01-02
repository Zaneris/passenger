using System.Buffers;
using System.Data.Common;
using System.Globalization;
using System.Text.Json.Nodes;
using Passenger.App.Containers;
using Passenger.App.State;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A folder's database connections made by hand, without their secrets (kept in the system's credential store,
/// <see cref="DatabaseSecrets"/>), and the connection each console runs against.</summary>
public sealed record DatabaseState : IStateDocument<DatabaseState>
{
    /// <summary>The folder a folder's consoles are kept in, beside its connections.</summary>
    public const string ConsolesFolder = "consoles";

    /// <summary>Whether a file is a console of an open folder's, wherever its consoles are kept: in what the state folder keeps
    /// of it (<paramref name="kept"/>), or in the .passenger of the folder or of one above it. Read off the path alone.</summary>
    public static bool IsConsole(string path, string folder, string kept)
    {
        if (Path.GetDirectoryName(path) is not { } consoles || Path.GetFileName(consoles) != ConsolesFolder || Path.GetDirectoryName(consoles) is not { } place)
        {
            return false;
        }
        string? at = place;
        while (at is not null && Path.GetFileName(at) != PassengerFolder.Name)
        {
            at = Path.GetDirectoryName(at);
        }
        return PathNames.Same(place, kept) || Path.GetDirectoryName(at) is { } top && PathNames.Within(folder, top);
    }

    public List<KeptConnection> Connections { get; init; } = [];

    /// <summary>The host keys the person trusted for each tunnel, by its connection's id or a found connection's key after
    /// "found:", where the connections are kept in the folder's .passenger and these in the state folder (<see cref="Split"/>);
    /// none where each tunnel keeps its own.</summary>
    public Dictionary<string, List<TrustedHostKey>> HostKeys { get; init; } = [];

    /// <summary>The most consoles kept for a folder.</summary>
    public const int MostConsoles = 500;

    /// <summary>Each console's file and the id of the connection it runs against.</summary>
    [KeptPath]
    public Dictionary<string, Guid> Consoles { get; init; } = [];

    /// <summary>Consoles in this folder's state, most recently used first. A connection found in the folder gets a new id
    /// each time it opens, so its consoles, like its history, go by <see cref="DatabaseSource.HistoryKey"/>.</summary>
    public List<ConsoleUse> RecentConsoles { get; init; } = [];

    /// <summary>The consoles that run in manual commit, by their files.</summary>
    [KeptPath]
    public List<string> ManualCommit { get; init; } = [];

    /// <summary>The database each console that chose one runs in, by its file.</summary>
    [KeptPath]
    public Dictionary<string, string> ConsoleDatabases { get; init; } = [];

    /// <summary>The marks of connections the folder's files name, by <see cref="DatabaseSource.FoundKey"/>: none kept too, where
    /// another kept by the same name has one (<see cref="MarkOf"/>).</summary>
    public Dictionary<string, DatabaseMark> FoundMarks { get; init; } = [];

    /// <summary>The SSL, tunnels and names given connections the folder's files name, by <see cref="DatabaseSource.FoundKey"/>.</summary>
    public Dictionary<string, FoundSetting> FoundSettings { get; init; } = [];

    /// <summary>The server each connection's cloud sign-in belongs to as an earlier Passenger kept it, by
    /// <see cref="DatabaseSource.SettingsAccount"/>: read until where its login belongs is kept (<see cref="LoginServersState"/>).</summary>
    public Dictionary<string, LoginServer> SignInServers { get; init; } = [];

    /// <summary>Where the person left a diagram's boxes, by its connection, database and schema (<see cref="DatabaseController.DiagramKey"/>) and table.</summary>
    public Dictionary<string, Dictionary<string, DiagramSpot>> Diagrams { get; init; } = [];

    /// <summary>The values each console's parameters were last given, by its file and the parameter's name.</summary>
    [KeptPath]
    public Dictionary<string, Dictionary<string, string>> Parameters { get; init; } = [];

    /// <summary>What ran on each connection, newest first, by <see cref="DatabaseSource.HistoryKey"/>.</summary>
    public Dictionary<string, List<SqlRan>> History { get; init; } = [];

    /// <summary>The most runs kept for a connection, and the longest statement kept whole.</summary>
    public const int MostRuns = 500;

    public const int LongestRun = 20_000;

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    /// <summary>Whether a kept tunnel is whole; one whose host, port or user can be none is kept, and refused as it opens, never
    /// left out for its connection to go without.</summary>
    private static bool Usable(SshTunnel? tunnel) => tunnel is { Host: not null, User: not null, HostKeys: not null };

    /// <summary>The state in two, where the folder keeps its connections in its .passenger: those, its consoles, marks and
    /// diagrams for there, each tunnel's trusted host keys taken out; and for the state folder the person's trust and what
    /// ran: the host keys, the servers their cloud sign-ins belong to, what ran on each connection, the values given its
    /// consoles' parameters, the consoles last used, those in manual commit and the database each runs in, which nobody else's
    /// change may move.</summary>
    public (DatabaseState Shared, DatabaseState Apart) Split() => (this with
    {
        Connections = [.. Connections.Select(c => c.Tunnel is { } tunnel ? c with { Tunnel = tunnel with { HostKeys = [] } } : c)],
        FoundSettings = FoundSettings.ToDictionary(f => f.Key, f => f.Value.Tunnel is { } tunnel ? f.Value with { Tunnel = tunnel with { HostKeys = [] } } : f.Value),
        History = [],
        Parameters = [],
        HostKeys = [],
        SignInServers = [],
        RecentConsoles = [],
        ManualCommit = [],
        ConsoleDatabases = [],
    }, new DatabaseState
    {
        History = History, Parameters = Parameters, HostKeys = Trusted(this), SignInServers = SignInServers, RecentConsoles = RecentConsoles, ManualCommit = ManualCommit,
        ConsoleDatabases = ConsoleDatabases,
    });

    /// <summary>Whether any connection is marked, made by hand or found, listed yet or not.</summary>
    public bool Marks => Connections.Any(c => c.Mark != DatabaseMark.None) || FoundMarks.Values.Any(m => m != DatabaseMark.None);

    /// <summary>The mark kept for a kind's connections found where <paramref name="found"/> says (<see cref="DatabaseSource.FoundKey"/>),
    /// whatever their names: none where they have none.</summary>
    public DatabaseMark MarkOfFound(DatabaseKind kind, string found) =>
        FoundMarks.Where(m => m.Value != DatabaseMark.None && m.Key.StartsWith($"{kind}|{found}", StringComparison.Ordinal)).Select(m => m.Value).FirstOrDefault();

    /// <summary>The mark kept for a found connection: its own, else the strictest kept for one found by the same name in a project
    /// of the same name, as one an earlier Passenger kept or whose project moved, so none goes unsaid.</summary>
    public DatabaseMark MarkOf(DatabaseSource source) => FoundMarks.TryGetValue(source.FoundKey, out DatabaseMark own) ? own
        : FoundMarks.Where(m => Shares(m.Key, source)).Select(m => m.Value).DefaultIfEmpty(DatabaseMark.None).Max();

    /// <summary>Whether something is kept by a key another connection of <paramref name="source"/>'s name may have.</summary>
    public static bool Shares(string key, DatabaseSource source) => key == source.SharedKey || key.StartsWith(source.SharedKey + "|", StringComparison.Ordinal);

    /// <summary>The connections, consoles, marks and diagrams joined: a connection both changed is the person's, the folder's
    /// put beside it as one of its own.</summary>
    public static DatabaseState Joined(DatabaseState own, DatabaseState shared, DatabaseState last, Joining joining)
    {
        HashSet<string> taken = new(own.Connections.Concat(shared.Connections).Select(c => c.Name), StringComparer.OrdinalIgnoreCase);
        Dictionary<Guid, KeptConnection> beside = [];
        List<KeptConnection> connections = Joining.Entries(own.Connections, shared.Connections, last.Connections, c => c.Id,
            both: (_, theirs) => beside[theirs.Id] = theirs with { Id = Guid.NewGuid(), Name = joining.PutBeside(theirs.Name, taken) });
        return Joining.Whole(own, shared, last) with
        {
            Connections = [.. connections, .. beside.Values],
            Consoles = Joining.Entries(own.Consoles, shared.Consoles.ToDictionary(c => c.Key, c => beside.TryGetValue(c.Value, out KeptConnection? put) ? put.Id : c.Value), last.Consoles),
        };
    }

    /// <summary>What is kept of a connection by its key, else what an earlier Passenger kept of it; null for nothing.</summary>
    public static T? KeptOf<T>(Dictionary<string, T> kept, DatabaseSource source, string after = "")
        where T : class => kept.GetValueOrDefault(source.HistoryKey + after) ?? (source.Found is null ? null : kept.GetValueOrDefault(source.SharedKey + after));

    /// <summary>What the folder's .passenger and the state folder keep, whole again: each tunnel given the host keys trusted
    /// for it and no other the .passenger holds, those an earlier Passenger kept inside the state folder's own tunnels among them.</summary>
    public static DatabaseState Joined(DatabaseState shared, DatabaseState apart)
    {
        Dictionary<string, List<TrustedHostKey>> keys = Trusted(apart);
        return shared with
        {
            Connections = [.. shared.Connections.Select(c => c.Tunnel is { } tunnel ? c with { Tunnel = tunnel with { HostKeys = keys.GetValueOrDefault(c.Id.ToString()) ?? [] } } : c)],
            FoundSettings = shared.FoundSettings.ToDictionary(f => f.Key, f => f.Value.Tunnel is { } tunnel
                ? f.Value with { Tunnel = tunnel with { HostKeys = keys.GetValueOrDefault(FoundHostKeys + f.Key) ?? [] } } : f.Value),
            History = apart.History,
            Parameters = apart.Parameters,
            HostKeys = [],
            SignInServers = apart.SignInServers,
            RecentConsoles = apart.RecentConsoles,
            // A .passenger written before these were the person's may name some still, until it is written again.
            ManualCommit = [.. apart.ManualCommit.Union(shared.ManualCommit)],
            ConsoleDatabases = apart.ConsoleDatabases,
        };
    }

    /// <summary>What a found connection's host keys are kept under in <see cref="HostKeys"/>, before its key.</summary>
    private const string FoundHostKeys = "found:";

    /// <summary>The host keys a state trusts, by connection: those inside its tunnels, then those it keeps apart over them.</summary>
    private static Dictionary<string, List<TrustedHostKey>> Trusted(DatabaseState state)
    {
        Dictionary<string, List<TrustedHostKey>> keys = new(StringComparer.Ordinal);
        foreach (KeptConnection connection in state.Connections.Where(c => c.Tunnel is { HostKeys.Count: > 0 }))
        {
            keys[connection.Id.ToString()] = [.. connection.Tunnel!.HostKeys];
        }
        foreach ((string key, FoundSetting setting) in state.FoundSettings.Where(f => f.Value.Tunnel is { HostKeys.Count: > 0 }))
        {
            keys[FoundHostKeys + key] = [.. setting.Tunnel!.HostKeys];
        }
        foreach ((string key, List<TrustedHostKey> held) in state.HostKeys)
        {
            keys[key] = held;
        }
        return keys;
    }

    public DatabaseState Clamped() => this with
    {
        HostKeys = (HostKeys ?? []).Where(k => k.Key.Length > 0 && k.Value is not null).Take(500)
            .ToDictionary(k => k.Key, k => k.Value.Where(h => h is { Host.Length: > 0, Fingerprint.Length: > 0 }).ToList(), StringComparer.Ordinal),
        Connections = [.. (Connections ?? []).Where(c => c is { Name.Length: > 0 } && Enum.IsDefined(c.Kind))
            .Select(c => Enum.IsDefined(c.Mark) ? c : c with { Mark = DatabaseMark.None })
            .Select(c => Usable(c.Tunnel) ? c : c with { Tunnel = null })
            .Select(c => CloudSignIns.Usable(c.SignIn) ? c : c with { SignIn = null }).DistinctBy(c => c.Id).Take(200)],
        Consoles = (Consoles ?? []).Where(c => c.Key.Length > 0).Take(MostConsoles).ToDictionary(),
        RecentConsoles = [.. (RecentConsoles ?? []).Where(c => c is { File.Length: > 0, Connection.Length: > 0 } && FileNames.Safe(c.File) == c.File)
            .DistinctBy(c => c.File, PathNames.Comparer).Take(MostConsoles)],
        ManualCommit = [.. (ManualCommit ?? []).Where(p => p is { Length: > 0 }).Distinct().Take(MostConsoles)],
        ConsoleDatabases = (ConsoleDatabases ?? []).Where(c => c.Key.Length > 0 && c.Value is { Length: > 0 }).Take(MostConsoles).ToDictionary(),
        FoundMarks = (FoundMarks ?? []).Where(m => m.Key.Length > 0 && Enum.IsDefined(m.Value)).Take(500).ToDictionary(),
        FoundSettings = (FoundSettings ?? []).Where(f => f.Key.Length > 0 && f.Value is not null)
            .Select(f => KeyValuePair.Create(f.Key, f.Value with
            {
                Over = f.Value.Over ?? string.Empty,
                Tunnel = Usable(f.Value.Tunnel) ? f.Value.Tunnel : null,
                SignIn = CloudSignIns.Usable(f.Value.SignIn) ? f.Value.SignIn : null,
                Name = string.IsNullOrWhiteSpace(f.Value.Name) ? null : f.Value.Name,
            }))
            .Where(f => f.Value.Over.Length > 0 || f.Value.Tunnel is not null || f.Value.SignIn is not null || f.Value.Name is not null).Take(500).ToDictionary(),
        SignInServers = (SignInServers ?? []).Where(s => s.Key.Length > 0 && s.Value is { Server: not null, Through: not null }).Take(500).ToDictionary(),
        Diagrams = (Diagrams ?? []).Where(d => d.Key.Length > 0 && d.Value is not null).Take(200)
            .ToDictionary(d => d.Key, d => d.Value.Where(s => s.Key.Length > 0 && s.Value is { X: var x, Y: var y } && double.IsFinite(x) && double.IsFinite(y)).Take(1000).ToDictionary()),
        Parameters = (Parameters ?? []).Where(p => p.Key.Length > 0 && p.Value is not null).Take(500)
            .ToDictionary(p => p.Key, p => p.Value.Where(v => v.Key.Length > 0 && v.Value is not null).Take(100).ToDictionary()),
        History = (History ?? []).Where(h => h.Key.Length > 0 && h.Value is not null).Take(200)
            .ToDictionary(h => h.Key, h => h.Value.Where(r => r is { Statement.Length: > 0 and <= LongestRun, Outcome: not null }).Take(MostRuns).ToList()),
    };
}

/// <summary>Where each connection's login belongs (<see cref="LoginServers"/>), and how the person last saw it marked, by <see cref="DatabaseSource.SettingsAccount"/>:
/// the person's alone, kept once for every folder in the state folder, as the system's store keeps their secrets.</summary>
public sealed record LoginServersState : IStateDocument<LoginServersState>
{
    /// <summary>The most connections kept, the oldest let go first.</summary>
    private const int Most = 5000;

    public Dictionary<string, LoginServer> Servers { get; init; } = [];

    /// <summary>The mark the person last saw on each connection, none where they took it off or were told that it went.</summary>
    public Dictionary<string, DatabaseMark> Marks { get; init; } = [];

    public static IReadOnlyList<Action<JsonObject>> Upgrades { get; } = [StateStore.Unversioned];

    public LoginServersState Clamped() => this with
    {
        Servers = (Servers ?? []).Where(s => s.Key.Length > 0 && s.Value is { Server: not null, Through: not null, User: not null, Authority: not null, TunnelUser: not null, TunnelKey: not null, Options: not null })
            .TakeLast(Most).ToDictionary(StringComparer.Ordinal),
        Marks = (Marks ?? []).Where(m => m.Key.Length > 0 && Enum.IsDefined(m.Value)).TakeLast(Most).ToDictionary(StringComparer.Ordinal),
    };
}

public sealed record ConsoleUse([property: KeptPath] string File, string Connection);

/// <summary>A connection the folder's files name given SSL settings of its own (connection string keys laid over its own,
/// without their secrets), a tunnel, a cloud sign-in and a name in Passenger, null for the files' own.</summary>
public sealed record FoundSetting(string Over, SshTunnel? Tunnel, CloudSignIn? SignIn = null, string? Name = null);

/// <summary>Where the person left a table's box in a diagram, in the diagram's units.</summary>
public sealed record DiagramSpot(double X, double Y);

/// <summary>A statement or batch run on a connection, when, and what it came to: in English, and kept as words to say in
/// the language in force (none in a history kept before).</summary>
public sealed record SqlRan(string Statement, DateTime At, string Outcome, bool Failed = false, KeptWords? Said = null);

/// <summary>A connection made by hand, its connection string with every secret part taken out, its mark, its tunnel and its
/// cloud sign-in.</summary>
public sealed record KeptConnection(Guid Id, string Name, DatabaseKind Kind, string ConnectionString, DatabaseMark Mark = DatabaseMark.None, SshTunnel? Tunnel = null,
    CloudSignIn? SignIn = null)
{
    /// <summary>What a secret held inside another part's value is kept under: MongoDB's URI's password as "Uri password".</summary>
    private const string Inside = " password";

    /// <summary>A connection's string split in two: what may be kept in a file, and its secret parts as a connection string,
    /// a password inside a part's value too (a URL's user's, StackExchange.Redis's configuration's password=) under
    /// <see cref="Inside"/>.</summary>
    public static (string Kept, string Secret) Split(DatabaseKind kind, string connection)
    {
        DbConnectionStringBuilder kept = new() { ConnectionString = connection };
        DbConnectionStringBuilder secret = new();
        foreach (string key in kept.Keys.Cast<string>().ToList())
        {
            if (ContainerSecrets.Secret(key) && kept[key] is not (null or ""))
            {
                secret[key] = kept[key];
                kept.Remove(key);
            }
            else if (Convert.ToString(kept[key], CultureInfo.InvariantCulture) is { } value && PasswordIn(key, value) is { } inside)
            {
                kept[key] = inside.Without;
                secret[key + Inside] = inside.Password;
            }
        }
        return (kind.Engine.Builder(kept.ConnectionString).ConnectionString, secret.ConnectionString);
    }

    /// <summary>A kept connection's string with its secret parts put back, a password kept from inside a part's value put
    /// back inside it.</summary>
    public static string Joined(DatabaseKind kind, string kept, string? secret)
    {
        DbConnectionStringBuilder joined = new() { ConnectionString = kept };
        if (!string.IsNullOrEmpty(secret))
        {
            DbConnectionStringBuilder parts = new() { ConnectionString = secret };
            foreach (string key in parts.Keys)
            {
                string value = Convert.ToString(parts[key], CultureInfo.InvariantCulture) ?? string.Empty;
                string outer = key.EndsWith(Inside, StringComparison.OrdinalIgnoreCase) ? key[..^Inside.Length] : string.Empty;
                if (outer.Length > 0 && joined.TryGetValue(outer, out object? held) && Convert.ToString(held, CultureInfo.InvariantCulture) is { } within && HoldsPassword(outer, within))
                {
                    joined[outer] = WithPassword(outer, within, value);
                }
                else
                {
                    joined[key] = value;
                }
            }
        }
        return kind.Engine.Builder(joined.ConnectionString).ConnectionString;
    }

    /// <summary>The password a part's value holds inside it, and the value without it: a URL's user's (mongodb://app:pw@host,
    /// as written there), a Redis URL's user alone too, which is its password (redis://pw@host), so one left without its
    /// password keeps its colon; or StackExchange.Redis's configuration's password= part; null where it holds none.</summary>
    private static (string Without, string Password)? PasswordIn(string key, string value)
    {
        if (key.Equals("Configuration", StringComparison.OrdinalIgnoreCase) && !value.Contains("://", StringComparison.Ordinal))
        {
            string[] options = value.Split(',');
            int at = Array.FindIndex(options, o => o.Trim().StartsWith("password=", StringComparison.OrdinalIgnoreCase));
            return at < 0 || options[at].Trim().Length == "password=".Length ? null
                : (string.Join(',', options.Where((_, i) => i != at)), options[at].Trim()["password=".Length..]);
        }
        if (UserInfo(value) is not { } user)
        {
            return null;
        }
        int colon = value.IndexOf(':', user.Start, user.End - user.Start);
        if (colon < 0)
        {
            return IsRedis(value) && user.End > user.Start ? (value[..user.Start] + value[user.End..], value[user.Start..user.End]) : null;
        }
        return colon + 1 == user.End ? null : (value[..(IsRedis(value) ? colon + 1 : colon)] + value[user.End..], value[(colon + 1)..user.End]);
    }

    /// <summary>A part's value with a kept password put back inside it, where it has a user and no password of its own.</summary>
    private static string WithPassword(string key, string value, string password)
    {
        if (key.Equals("Configuration", StringComparison.OrdinalIgnoreCase) && !value.Contains("://", StringComparison.Ordinal))
        {
            return value.Split(',').Any(o => o.Trim().StartsWith("password=", StringComparison.OrdinalIgnoreCase)) ? value : $"{value},password={password}";
        }
        if (UserInfo(value) is not { } user)
        {
            return value;
        }
        int colon = value.IndexOf(':', user.Start, user.End - user.Start);
        bool alone = IsRedis(value) && (user.End == user.Start || colon + 1 == user.End);
        return alone || colon < 0 ? value[..user.End] + (alone ? string.Empty : ":") + password + value[user.End..] : value;
    }

    private static bool IsRedis(string value) =>
        value.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where a URL's user (and its password) stand, from after its scheme's // to its @; null where it names none.</summary>
    private static (int Start, int End)? UserInfo(string value)
    {
        int scheme = value.IndexOf("://", StringComparison.Ordinal);
        if (scheme <= 0 || value.AsSpan(0, scheme).ContainsAnyExcept(SchemeCharacters))
        {
            return null;
        }
        int from = scheme + 3;
        int end = value.IndexOfAny(['/', '?', '#'], from) is var stop and >= 0 ? stop : value.Length;
        int at = end > from ? value.LastIndexOf('@', end - 1, end - from) : -1;
        return at >= from ? (from, at) : null;
    }

    /// <summary>Whether a part's value is one a password is kept from inside of: StackExchange.Redis's configuration, a URL
    /// naming a user.</summary>
    private static bool HoldsPassword(string key, string value) =>
        key.Equals("Configuration", StringComparison.OrdinalIgnoreCase) && !value.Contains("://", StringComparison.Ordinal) || UserInfo(value) is not null;

    private static readonly SearchValues<char> SchemeCharacters =
        SearchValues.Create("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.");
}
