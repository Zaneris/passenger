using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class CosmosDbEngine
{
    public override (string Host, int Port) Endpoint(string connection) =>
        Uri.TryCreate(DatabaseKinds.Value(connection, "AccountEndpoint"), UriKind.Absolute, out Uri? account) ? (account.Host, account.Port) : (string.Empty, 0);

    public override string DatabaseOf(string connection) => DatabaseKinds.Value(connection, "Database") ?? string.Empty;

    public override string InDatabase(string connection, string database) => DatabaseKinds.With(connection, "Database", database);

    public override DocumentDriver Driver => DocumentDriver.CosmosDb;

    /// <summary>_rid, _self, _etag, _attachments and _ts.</summary>
    public override bool WritesField(string name) => name is "_rid" or "_self" or "_etag" or "_attachments" or "_ts";

    public override ConnectionFields FieldsOf(string connection) => new(DatabaseKinds.Value(connection, "AccountEndpoint"), Database: DatabaseKinds.Value(connection, "Database"),
        Password: DatabaseKinds.Value(connection, "AccountKey"));

    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.Written(baseline, ("AccountEndpoint", typed.Host!.Trim()),
        ("AccountKey", typed.Password ?? string.Empty), ("Database", typed.Database?.Trim() ?? string.Empty));

    public override Words? WhyNotWritten(string? host, string? database) => !Uri.TryCreate(host?.Trim(), UriKind.Absolute, out _) ? DatabaseWords.EnterEndpoint : null;

    public override string TitleOf(string written) =>
        DatabaseWords.NamedAt(new DatabaseSource(string.Empty, Kind, string.Empty) { ConnectionString = written }.Database, Endpoint(written).Host).Shown;

    public override bool ReachedByAccount => true;

    /// <summary>Its key alone signs in.</summary>
    public override bool AsksUser => false;

    public override Words HostLabel => DatabaseWords.EndpointLabel;

    public override Words? HostPlaceholder => Words.Verbatim("https://myaccount.documents.azure.com:443/");

    public override Words PasswordLabel => DatabaseWords.KeyLabel;

    public override (Words, Words) TablesGroup => (DatabaseWords.ContainersGroup, DatabaseWords.NoContainers);

    /// <summary>One naming its account's endpoint.</summary>
    internal override (int Rank, string Connection)? Recognized(string value, IReadOnlyList<string> packages) =>
        value.Contains("AccountEndpoint=", StringComparison.OrdinalIgnoreCase) ? (4, value) : null;
}
