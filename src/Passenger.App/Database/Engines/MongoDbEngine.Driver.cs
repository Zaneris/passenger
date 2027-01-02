using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class MongoDbEngine
{
    public override (string Host, int Port) Endpoint(string connection)
    {
        if (DatabaseKinds.Value(connection, "Uri") is { } uri)
        {
            MongoDB.Driver.MongoServerAddress first = new MongoDB.Driver.MongoUrl(uri).Servers.FirstOrDefault() ?? new MongoDB.Driver.MongoServerAddress("localhost", Port);
            return (first.Host, first.Port);
        }
        return (DatabaseKinds.Value(connection, "Host", "Server") ?? "localhost",
            int.TryParse(DatabaseKinds.Value(connection, "Port"), CultureInfo.InvariantCulture, out int named) ? named : Port);
    }

    /// <summary>Each server its URI names, a mongodb+srv one's by the name that lists them.</summary>
    public override IReadOnlyList<string>? ServersNamed(string connection) => DatabaseKinds.Value(connection, "Uri") is { } uri
        ? [.. new MongoDB.Driver.MongoUrl(uri).Servers.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Host}:{s.Port}"))] : null;

    internal override void Read(string connection)
    {
        base.Read(connection);
        try
        {
            _ = DatabaseKinds.Value(connection, "Uri") is { } uri ? new MongoDB.Driver.MongoUrl(uri) : null;
        }
        catch (MongoDB.Driver.MongoException refused)
        {
            throw new FormatException(refused.Message, refused);
        }
    }

    /// <summary>A login its URI names a way of its own for: Kerberos', AWS', a cloud's token.</summary>
    public override bool LendsLogin(string connection) => OptionsOf(connection).Any(o => o.Key.Equals("authMechanism", StringComparison.OrdinalIgnoreCase)
        && !o.Value.StartsWith("SCRAM", StringComparison.OrdinalIgnoreCase) && !o.Value.Equals("PLAIN", StringComparison.OrdinalIgnoreCase));

    internal override IEnumerable<(string Key, string Value)> OptionsOf(string connection)
    {
        foreach ((string key, string value) in base.OptionsOf(connection))
        {
            if (!key.Equals("Uri", StringComparison.OrdinalIgnoreCase))
            {
                yield return (key, value);
                continue;
            }
            MongoDB.Driver.MongoUrl url = new(value);
            yield return ("scheme", url.Scheme.ToString());
            yield return ("user", url.Username ?? string.Empty);
            yield return ("authSource", url.AuthenticationSource ?? url.DatabaseName ?? string.Empty);
            foreach (string option in value.Contains('?') ? value[(value.IndexOf('?') + 1)..].Split('&', ';') : [])
            {
                string[] parts = option.Split('=', 2);
                yield return (parts[0], parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : string.Empty);
            }
        }
    }

    public override string DatabaseOf(string connection) => DatabaseKinds.Value(connection, "Database")
        ?? (DatabaseKinds.Value(connection, "Uri") is { } uri ? new MongoDB.Driver.MongoUrl(uri).DatabaseName : null) ?? "test";

    public override string InDatabase(string connection, string database) => DatabaseKinds.With(connection, "Database", database);

    public override Languages.Language ConsoleLanguage => Languages.Language.MongoDb;

    public override string ConsoleExtension => ".mongodb";

    public override string KeyField => "_id";

    public override ConnectionFields FieldsOf(string connection) =>
        DatabaseKinds.Value(connection, "Uri") is { } uri ? new ConnectionFields(Database: DatabaseKinds.Value(connection, "Database"), Connection: uri) : base.FieldsOf(connection);

    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.Written(baseline, ("Host", typed.Host!.Trim()),
        ("Port", (typed.Port ?? Port).ToString(CultureInfo.InvariantCulture)), ("Database", typed.Database?.Trim() ?? string.Empty), ("Username", typed.User ?? string.Empty),
        ("Password", typed.Password ?? string.Empty));

    /// <summary>Its URI kept whole under a key of its own.</summary>
    public override string FromConnectionText(string text, string? database) => text.TrimStart().StartsWith("mongodb", StringComparison.OrdinalIgnoreCase)
        ? DatabaseKinds.Written(string.Empty, ("Uri", text.Trim()), ("Database", database?.Trim() ?? string.Empty)) : base.FromConnectionText(text, database);

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new DatabaseSource(string.Empty, Kind, string.Empty) { ConnectionString = written }.Database, Endpoint(written).Host).Shown;

    public override (Words, Words) TablesGroup => (DatabaseWords.CollectionsGroup, DatabaseWords.NoCollections);

    /// <summary>Its URI, kept whole under a key of its own.</summary>
    internal override (int Rank, string Connection)? Recognized(string value, IReadOnlyList<string> packages) =>
        value.Trim() is var uri && (uri.StartsWith("mongodb://", StringComparison.OrdinalIgnoreCase) || uri.StartsWith("mongodb+srv://", StringComparison.OrdinalIgnoreCase))
            ? (1, DatabaseKinds.With(string.Empty, "Uri", uri)) : null;
}
