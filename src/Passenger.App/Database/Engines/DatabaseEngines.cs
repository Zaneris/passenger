namespace Passenger.App.Database;

/// <summary>Every kind's engine, in <see cref="DatabaseKind"/>'s order, which the connection dialog lists them by.</summary>
public static class DatabaseEngines
{
    public static IReadOnlyList<DatabaseEngine> All { get; } =
    [
        new SqliteEngine(), new PostgresEngine(), new SqlServerEngine(), new MySqlEngine(), new DuckDbEngine(), new ClickHouseEngine(), new SnowflakeEngine(),
        new MongoDbEngine(), new CosmosDbEngine(), new RedisEngine(), new DynamoDbEngine(), new CassandraEngine(), new RedshiftEngine(), new NetezzaEngine(),
    ];

    extension(DatabaseKind kind)
    {
        /// <summary>What the kind is: its engine.</summary>
        public DatabaseEngine Engine => All[(int)kind];
    }
}
