namespace Passenger.App.Database;

public enum DatabaseKind
{
    Sqlite,
    Postgres,
    SqlServer,
    MySql,
    DuckDb,
    ClickHouse,
    Snowflake,
    MongoDb,
    CosmosDb,
    Redis,
    DynamoDb,
    Cassandra,
    Redshift,
    Netezza,
}

/// <summary>What a kind of database is, as code that reads its queries' words, without its drivers, asks it.</summary>
public static partial class DatabaseKinds
{
    /// <summary>Whether a host is a Redshift cluster's or serverless workgroup's endpoint, the name AWS gives it.</summary>
    public static bool IsRedshiftHost(string host) =>
        host.Contains(".redshift.amazonaws.com", StringComparison.OrdinalIgnoreCase) || host.Contains(".redshift-serverless.amazonaws.com", StringComparison.OrdinalIgnoreCase);
}
