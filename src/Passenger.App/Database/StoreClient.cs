using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A store that speaks no SQL as <see cref="DatabaseClient"/> reads, runs and writes it, through the store's own
/// client: its databases, what each holds, a table's schema and pages, a console's runs, completion's catalogue, and a
/// table's changes where its rows are edited here (none for Cassandra, which writes by its statements alone).</summary>
internal sealed record StoreClient(
    Func<DatabaseSource, CancellationToken, Task<IReadOnlyList<string>>> Databases,
    Func<DatabaseSource, CancellationToken, Task<IReadOnlyList<(string Schema, IReadOnlyList<DatabaseObject> Objects)>>> Objects,
    Func<DatabaseSource, DatabaseTable, CancellationToken, Task<DatabaseSchema>> Schema,
    Func<DatabaseSource, DatabaseSchema, int, CancellationToken, DatabaseFilter?, (string Column, bool Descending)?, Task<DatabaseRows>> Page,
    Func<DatabaseSource, IReadOnlyList<string>, int, Action<SqlResult>, CancellationToken, Task> Run,
    Func<DatabaseSource, CancellationToken, Task<SqlCatalog>> Catalog,
    Func<DatabaseSource, DatabaseSchema, DatabaseRows, PendingEdits, CancellationToken, Task>? Submit)
{
    private static readonly StoreClient Cassandra = new(CassandraClient.DatabasesAsync, CassandraClient.TablesAsync, CassandraClient.SchemaAsync,
        CassandraClient.PageAsync, CassandraClient.RunAsync, CassandraClient.CatalogAsync, null);

    private static readonly StoreClient Dynamo = new(DynamoClient.DatabasesAsync, DynamoClient.TablesAsync, DynamoClient.SchemaAsync,
        DynamoClient.PageAsync, DynamoClient.RunAsync, DynamoClient.CatalogAsync, DynamoClient.SubmitAsync);

    private static readonly StoreClient Redis = new(RedisClient.DatabasesAsync, RedisClient.KeysAsync, RedisClient.SchemaAsync,
        RedisClient.PageAsync, RedisClient.RunAsync, RedisClient.CatalogAsync, RedisClient.SubmitAsync);

    private static readonly StoreClient Documents = new(DocumentClient.DatabasesAsync, DocumentClient.CollectionsAsync, DocumentClient.SchemaAsync,
        DocumentClient.PageAsync, DocumentClient.RunAsync, DocumentClient.CatalogAsync, DocumentClient.SubmitAsync);

    /// <summary>The client of a kind of store that speaks no SQL; null for one that does.</summary>
    public static StoreClient? Of(DatabaseKind kind) => kind switch
    {
        DatabaseKind.Cassandra => Cassandra,
        DatabaseKind.DynamoDb => Dynamo,
        DatabaseKind.Redis => Redis,
        _ => DatabaseKinds.HoldsDocuments(kind) ? Documents : null,
    };
}
