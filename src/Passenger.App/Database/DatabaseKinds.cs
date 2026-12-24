using System.Data.Common;
using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What every kind's connection strings share: their keys read, written and laid over each other, their secrets
/// marked, and the kind a string or a .NET connection's type names; what differs by kind is its engine's (<see cref="DatabaseEngine"/>).</summary>
public static partial class DatabaseKinds
{
    /// <summary>The kinds as the connection dialog offers them, in <see cref="DatabaseKind"/>'s order.</summary>
    public static IReadOnlyList<string> Offered { get; } = [.. DatabaseEngines.All.Select(engine => engine.Offered)];

    /// <summary>Marks the secrets of a connection string Passenger finds or is given, wherever and however it comes, so each
    /// is masked wherever it is said (<see cref="Containers.ContainerSecrets"/>): a URI with a user part whole and its
    /// password (a Redis URI's lone user part is one); a string of keys and values whole, each value a secret key holds
    /// (<see cref="MarkSecrets"/>) and a Redis configuration's password.</summary>
    public static void MarkFound(string connection)
    {
        string written = connection.Trim();
        if (written.Contains("://", StringComparison.Ordinal))
        {
            if (Uri.TryCreate(written, UriKind.Absolute, out Uri? address) && address.UserInfo is { Length: > 0 } info)
            {
                Containers.ContainerSecrets.Mark(written);
                string[] user = info.Split(':', 2);
                bool redis = address.Scheme.Equals("redis", StringComparison.OrdinalIgnoreCase) || address.Scheme.Equals("rediss", StringComparison.OrdinalIgnoreCase);
                if ((user.Length == 2 ? user[1] : redis ? user[0] : null) is { Length: > 0 } password)
                {
                    Containers.ContainerSecrets.Mark(Uri.UnescapeDataString(password));
                }
            }
            return;
        }
        if (!written.Contains('=', StringComparison.Ordinal))
        {
            return;
        }
        Containers.ContainerSecrets.Mark(written);
        try
        {
            MarkSecrets(written);
        }
        catch (ArgumentException)
        {
            // Not keys and values: typed partway, or a Redis configuration, read below.
        }
        if (!written.Contains(';', StringComparison.Ordinal))
        {
            try
            {
                if (StackExchange.Redis.ConfigurationOptions.Parse(written).Password is { Length: > 0 } secret)
                {
                    Containers.ContainerSecrets.Mark(secret);
                }
            }
            catch (ArgumentException)
            {
                // No Redis configuration either.
            }
        }
    }

    /// <summary>Marks each secret a connection string of keys and values holds, by its key's name, so it is masked wherever
    /// it is said (<see cref="Containers.ContainerSecrets"/>).</summary>
    private static void MarkSecrets(string connection)
    {
        DbConnectionStringBuilder read = new() { ConnectionString = connection };
        foreach (string key in read.Keys)
        {
            if (Containers.ContainerSecrets.Secret(key))
            {
                Containers.ContainerSecrets.Mark(Convert.ToString(read[key], System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty);
            }
        }
    }

    /// <summary>A plain connection string's value for the first of <paramref name="keys"/> it holds, letter case aside; null
    /// where it holds none.</summary>
    public static string? Value(string connection, params ReadOnlySpan<string> keys)
    {
        DbConnectionStringBuilder read = new() { ConnectionString = connection };
        foreach (string key in keys)
        {
            if (read.TryGetValue(key, out object? value) && Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) is { Length: > 0 } text)
            {
                return text;
            }
        }
        return null;
    }

    /// <summary>A connection string naming its engine by DevExpress XPO's XpoProvider: the engine (null for one DB Deck opens
    /// none of) and the string without the keyword, which no driver knows; null where it names none.</summary>
    public static (DatabaseKind? Kind, string Connection)? Xpo(string connection)
    {
        DbConnectionStringBuilder read = new() { ConnectionString = connection };
        if (read.Keys.Cast<string>().FirstOrDefault(k => k.Equals("XpoProvider", StringComparison.OrdinalIgnoreCase)) is not { } key)
        {
            return null;
        }
        string provider = Convert.ToString(read[key], CultureInfo.InvariantCulture) ?? string.Empty;
        DatabaseKind? kind = DatabaseEngines.All.FirstOrDefault(e => e.XpoProvider is { } named && named.Equals(provider, StringComparison.OrdinalIgnoreCase))?.Kind;
        read.Remove(key);
        return (kind, read.ConnectionString);
    }

    /// <summary>A plain connection string with one key's value set, written under the name it already has where it has one.</summary>
    public static string With(string connection, string key, string value)
    {
        DbConnectionStringBuilder written = new() { ConnectionString = connection };
        string named = written.Keys.Cast<string>().FirstOrDefault(k => k.Equals(key, StringComparison.OrdinalIgnoreCase)) ?? key;
        written[named] = value;
        return written.ConnectionString;
    }

    /// <summary>A Snowflake account's host: the one its connection names, else the account's own.</summary>
    public static string SnowflakeHost(string connection) =>
        Value(connection, "host") ?? $"{Value(connection, "account") ?? string.Empty}.snowflakecomputing.com";

    /// <summary>A plain connection string with each of <paramref name="values"/> set in turn (<see cref="With"/>).</summary>
    public static string Written(string connection, params (string Key, string Value)[] values) =>
        values.Aggregate(connection, (written, value) => With(written, value.Key, value.Value));

    /// <summary>A connection string with another's keys laid over it, each as its driver names it.</summary>
    public static string LaidOver(DatabaseKind kind, string connection, string over)
    {
        if (over.Length == 0)
        {
            return connection;
        }
        DbConnectionStringBuilder laid = kind.Engine.Builder(connection);
        DbConnectionStringBuilder given = new() { ConnectionString = over };
        foreach (string key in given.Keys)
        {
            laid[key] = given[key];
        }
        return laid.ConnectionString;
    }

    /// <summary>The kind of database a .NET connection's type is of, by its provider; null for another.</summary>
    public static DatabaseKind? OfConnection(string type) => DatabaseEngines.All.FirstOrDefault(engine => engine.NamesConnection(type))?.Kind;

    /// <summary>The host and port of a server reached over HTTP that a data source names (ClickHouse's, Snowflake's), with
    /// no port where it names none; its host alone where it reads as no address.</summary>
    public static (string Host, int? Port) HttpEndpointOf(string source) =>
        Uri.TryCreate(source.Contains("://", StringComparison.Ordinal) ? source : $"http://{source}", UriKind.Absolute, out Uri? server)
            ? (server.Host, server.IsDefaultPort && !source.Contains(':', StringComparison.Ordinal) ? null : server.Port) : (source.Split(',')[0].Trim(), null);

    /// <summary>Whether two hosts name one server: the same name, or both this machine's loopback.</summary>
    public static bool SameHost(string one, string other) =>
        one.Equals(other, StringComparison.OrdinalIgnoreCase) || Loopback(one) && Loopback(other);

    /// <summary>Whether a server's host is this machine: its loopback, its own name, a socket's folder, SQL Server's LocalDB,
    /// or Docker's name for it; a port or an instance after it passed over.</summary>
    public static bool IsHere(string host)
    {
        string name = host.StartsWith('/') ? host : host.Split('\\')[0];
        name = name.StartsWith('[') ? name[..(name.IndexOf(']', StringComparison.Ordinal) + 1)] : name.Count(c => c == ':') == 1 ? name.Split(':')[0] : name;
        return name.StartsWith('/') || Loopback(name) || name.Equals("(localdb)", StringComparison.OrdinalIgnoreCase)
            || name.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) || name.Equals("host.docker.internal", StringComparison.OrdinalIgnoreCase);
    }

    private static bool Loopback(string host) => host.Trim('[', ']') is "localhost" or "127.0.0.1" or "::1" or "." or "(local)";
}
