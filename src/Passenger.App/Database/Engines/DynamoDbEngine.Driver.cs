using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What it is through its driver: its connection strings, how it opens and reads, and its SSL.</summary>
public sealed partial class DynamoDbEngine
{
    internal override StoreClient? Store => StoreClient.Dynamo;

    public override (string Host, int Port) Endpoint(string connection) =>
        Uri.TryCreate(DatabaseKinds.Value(connection, "ServiceURL", "Endpoint"), UriKind.Absolute, out Uri? service) ? (service.Host, service.Port)
            : ($"dynamodb.{DatabaseKinds.Value(connection, "Region") ?? "us-east-1"}.amazonaws.com", 443);

    public override string DatabaseOf(string connection) => DatabaseKinds.Value(connection, "Region") ?? "us-east-1";

    public override string InDatabase(string connection, string database) => DatabaseKinds.With(connection, "Region", database);

    /// <summary>With no key of its own, the profile's or the environment's sign its requests, at an endpoint of any host.</summary>
    public override bool LendsLogin(string connection) => DatabaseKinds.Value(connection, "AccessKey") is null;

    /// <summary>Its profile, with no key of its own and no endpoint of DynamoDB Local's.</summary>
    public override string? OwnProfile(string connection) =>
        DatabaseKinds.Value(connection, "AccessKey") is null && DatabaseKinds.Value(connection, "ServiceURL", "Endpoint") is null ? DatabaseKinds.Value(connection, "Profile") ?? string.Empty : null;

    public override ConnectionFields FieldsOf(string connection) => new(DatabaseKinds.Value(connection, "ServiceURL", "Endpoint"), Database: DatabaseKinds.Value(connection, "Region"),
        User: DatabaseKinds.Value(connection, "AccessKey", "Profile"), Password: DatabaseKinds.Value(connection, "SecretKey"));

    /// <summary>A user with no secret is an AWS profile's name, with one an access key's.</summary>
    public override string Written(string baseline, ConnectionFields typed, string? was) => DatabaseKinds.Written(baseline, ("ServiceURL", typed.Host?.Trim() ?? string.Empty),
        ("Region", typed.Database?.Trim() is { Length: > 0 } region ? region : "us-east-1"),
        (string.IsNullOrEmpty(typed.Password) ? "Profile" : "AccessKey", typed.User?.Trim() ?? string.Empty),
        (string.IsNullOrEmpty(typed.Password) ? "AccessKey" : "Profile", string.Empty), ("SecretKey", typed.Password ?? string.Empty));

    /// <summary>Its region's endpoint stands where none is named.</summary>
    public override Words? WhyNotWritten(string? host, string? database) => null;

    public override string TitleOf(string written) =>
        DatabaseWords.DynamoAt(DatabaseKinds.Value(written, "ServiceURL") is not null ? Endpoint(written).Host : DatabaseKinds.Value(written, "Region") ?? Words.Verbatim("us-east-1")).Shown;

    public override bool ReachedByAccount => true;

    public override Words HostLabel => DatabaseWords.EndpointLabel;

    public override Words? HostPlaceholder => DatabaseWords.DynamoPlaceholder;

    public override Words UserLabel => DatabaseWords.ProfileOrAccessKeyLabel;

    public override Words PasswordLabel => DatabaseWords.SecretKeyLabel;

    public override Words DatabaseLabel => DatabaseWords.RegionLabel;

    public override Words DatabasePlaceholder => Words.Verbatim("us-east-1");

    public override Words? OpensTableAs => DatabaseWords.OpenItems;

    public override (Words, Words) ColumnsGroup => (DatabaseWords.AttributesGroup, DatabaseWords.NoAttributes);

    public override string RowNoun => DatabaseNouns.Item;

    /// <summary>Its own endpoint (DynamoDB Local's) where the project reads DynamoDB.</summary>
    internal override (int Rank, string Connection)? Recognized(string value, IReadOnlyList<string> packages) =>
        value.Contains("ServiceURL=", StringComparison.OrdinalIgnoreCase) && packages.Any(p => p.Contains("DynamoDB", StringComparison.OrdinalIgnoreCase)) ? (3, value) : null;
}
