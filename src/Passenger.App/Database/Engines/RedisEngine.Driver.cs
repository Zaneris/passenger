using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class RedisEngine
{
    internal override StoreClient? Store => StoreClient.Redis;

    public override (string Host, int Port) Endpoint(string connection)
    {
        if (DatabaseKinds.Value(connection, "Configuration") is { } configuration)
        {
            StackExchange.Redis.ConfigurationOptions options = StackExchange.Redis.ConfigurationOptions.Parse(configuration);
            return options.EndPoints.FirstOrDefault() switch
            {
                System.Net.DnsEndPoint dns => (dns.Host, dns.Port == 0 ? Port : dns.Port),
                System.Net.IPEndPoint ip => (ip.Address.ToString(), ip.Port == 0 ? Port : ip.Port),
                _ => ("localhost", Port),
            };
        }
        return (DatabaseKinds.Value(connection, "Host", "Server") ?? "localhost",
            int.TryParse(DatabaseKinds.Value(connection, "Port"), CultureInfo.InvariantCulture, out int redisPort) ? redisPort : Port);
    }

    public override string DatabaseOf(string connection) =>
        DatabaseKinds.Value(connection, "Database") is { } numbered ? RedisNames.Database(RedisNames.Number(numbered)) : RedisNames.Database(0);

    /// <summary>Each server its configuration names, any of which it signs in to.</summary>
    public override IReadOnlyList<string>? ServersNamed(string connection) => DatabaseKinds.Value(connection, "Configuration") is { } configuration
        ? [.. StackExchange.Redis.ConfigurationOptions.Parse(configuration).EndPoints.Select(e => e switch
        {
            System.Net.DnsEndPoint { Port: 0 } dns => string.Create(CultureInfo.InvariantCulture, $"{dns.Host}:{Port}"),
            System.Net.DnsEndPoint dns => string.Create(CultureInfo.InvariantCulture, $"{dns.Host}:{dns.Port}"),
            _ => e.ToString() ?? string.Empty,
        })] : null;

    internal override void Read(string connection)
    {
        base.Read(connection);
        _ = DatabaseKinds.Value(connection, "Configuration") is { } configuration ? StackExchange.Redis.ConfigurationOptions.Parse(configuration) : null;
    }

    internal override IEnumerable<(string Key, string Value)> OptionsOf(string connection) => base.OptionsOf(connection)
        .SelectMany(o => o.Key.Equals("Configuration", StringComparison.OrdinalIgnoreCase)
            ? o.Value.Split(',').Select(part => part.Split('=', 2)).Where(part => part.Length == 2).Select(part => (part[0].Trim(), part[1].Trim())) : [o]);

    public override string InDatabase(string connection, string database) => DatabaseKinds.With(connection, "Database", database);

    public override Languages.Language ConsoleLanguage => Languages.Language.Redis;

    public override string ConsoleExtension => ".redis";

    public override ConnectionFields FieldsOf(string connection) => DatabaseKinds.Value(connection, "Configuration") is { } configuration
        ? new ConnectionFields(Database: DatabaseKinds.Value(connection, "Database"), Connection: configuration) : base.FieldsOf(connection);

    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.Written(baseline, ("Host", typed.Host!.Trim()),
        ("Port", (typed.Port ?? Port).ToString(CultureInfo.InvariantCulture)), ("Database", RedisNames.Database(RedisNames.Number(typed.Database?.Trim() ?? string.Empty))),
        ("Username", typed.User ?? string.Empty), ("Password", typed.Password ?? string.Empty));

    /// <summary>StackExchange.Redis's configuration (host:port,password=…) kept whole under a key of its own.</summary>
    public override string FromConnectionText(string text, string? database) => !text.Contains("Configuration=", StringComparison.OrdinalIgnoreCase)
        ? DatabaseKinds.Written(string.Empty, ("Configuration", text.Trim()), ("Database", RedisNames.Database(RedisNames.Number(database?.Trim() ?? string.Empty))))
        : base.FromConnectionText(text, database);

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new DatabaseSource(string.Empty, Kind, string.Empty) { ConnectionString = written }.Database, Endpoint(written).Host).Shown;

    public override Words DatabasePlaceholder => Words.Verbatim("0");

    public override Words? OpensTableAs => DatabaseWords.OpenValue;

    /// <summary>A redis:// or rediss:// URI's parts, or StackExchange.Redis's configuration (host:port,password=…) whole where
    /// the project reads Redis.</summary>
    internal override (int Rank, string Connection)? Recognized(string value, IReadOnlyList<string> packages)
    {
        string written = value.Trim();
        if ((written.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) || written.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
            && Uri.TryCreate(written, UriKind.Absolute, out Uri? address))
        {
            string[] user = address.UserInfo.Split(':', 2);
            // A URI's user part alone is its password, as redis://secret@host writes it.
            string? password = user.Length == 2 ? Uri.UnescapeDataString(user[1]) : user[0].Length > 0 ? Uri.UnescapeDataString(user[0]) : null;
            string kept = DatabaseKinds.With(DatabaseKinds.With(string.Empty, "Host", address.Host), "Port",
                (address.Port > 0 ? address.Port : Port).ToString(System.Globalization.CultureInfo.InvariantCulture));
            kept = user.Length == 2 && user[0].Length > 0 ? DatabaseKinds.With(kept, "Username", Uri.UnescapeDataString(user[0])) : kept;
            kept = password is not null ? DatabaseKinds.With(kept, "Password", password) : kept;
            kept = address.Scheme.Equals("rediss", StringComparison.OrdinalIgnoreCase) ? DatabaseKinds.With(kept, "Ssl", "true") : kept;
            return (2, address.AbsolutePath.Trim('/') is { Length: > 0 } number ? DatabaseKinds.With(kept, "Database", RedisNames.Database(RedisNames.Number(number))) : kept);
        }
        if (value.Contains(';') || value.Contains("://", StringComparison.Ordinal) || !packages.Any(p => p.Contains("Redis", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }
        try
        {
            StackExchange.Redis.ConfigurationOptions options = StackExchange.Redis.ConfigurationOptions.Parse(written);
            if (options.EndPoints.Count == 0)
            {
                return null;
            }
            string kept = DatabaseKinds.With(string.Empty, "Configuration", written);
            return (2, options.DefaultDatabase is { } database ? DatabaseKinds.With(kept, "Database", RedisNames.Database(database)) : kept);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
