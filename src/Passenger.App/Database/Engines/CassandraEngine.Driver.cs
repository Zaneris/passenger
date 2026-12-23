using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class CassandraEngine
{
    internal override StoreClient? Store => StoreClient.Cassandra;

    /// <summary>Its first contact point, any of which tells the driver of the rest.</summary>
    public override (string Host, int Port) Endpoint(string connection) =>
        ((DatabaseKinds.Value(connection, "Contact Points", "ContactPoints", "Host") ?? "localhost").Split(',')[0].Trim(),
            int.TryParse(DatabaseKinds.Value(connection, "Port"), CultureInfo.InvariantCulture, out int cassandraPort) ? cassandraPort : Port);

    public override IReadOnlyList<string>? ServersNamed(string connection) =>
        [.. (DatabaseKinds.Value(connection, "Contact Points", "ContactPoints", "Host") ?? "localhost").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(point => point.Contains(':') ? point : string.Create(CultureInfo.InvariantCulture, $"{point}:{Endpoint(connection).Port}"))];

    public override string DatabaseOf(string connection) => DatabaseKinds.Value(connection, "Default Keyspace", "Keyspace") ?? string.Empty;

    public override string InDatabase(string connection, string database) => DatabaseKinds.With(connection, "Default Keyspace", database);

    public override Languages.Language ConsoleLanguage => Languages.Language.Cql;

    public override string ConsoleExtension => ".cql";

    /// <summary>Its contact points, any of which tells the driver of the rest, and its keyspace.</summary>
    public override ConnectionFields FieldsOf(string connection) => base.FieldsOf(connection) is var read ? read with
    {
        Host = DatabaseKinds.Value(connection, "Contact Points", "ContactPoints") ?? read.Host, Database = DatabaseKinds.Value(connection, "Default Keyspace", "Keyspace"),
    } : read;

    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.Written(baseline, ("Contact Points", typed.Host!.Trim()),
        ("Port", (typed.Port ?? Port).ToString(CultureInfo.InvariantCulture)), ("Default Keyspace", typed.Database?.Trim() ?? string.Empty), ("Username", typed.User ?? string.Empty),
        ("Password", typed.Password ?? string.Empty));

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new DatabaseSource(string.Empty, Kind, string.Empty) { ConnectionString = written }.Database, Endpoint(written).Host).Shown;

    public override Words DatabaseLabel => DatabaseWords.KeyspaceLabel;

    internal override int? Claims(FoundConnection found) => found.Has("Contact Points", "ContactPoints") ? 10 : null;
}
