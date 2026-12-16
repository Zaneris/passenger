using MongoDB.Bson;
using MongoDB.Driver;

namespace Passenger.App.Database;

/// <summary>MongoDB's shell as a console writes it: its statements, each a call on db ending at a semicolon or at a line
/// that begins another (a chained .sort(…) on the next line goes on); what each does to the database; and each run
/// against the database through the driver, its documents as rows. Values are read by the driver's own JSON reader, which
/// takes the shell's words (unquoted names, ObjectId(…), ISODate(…), /regex/).</summary>
internal static partial class DocumentShell
{
    /// <summary>Runs a statement against a database: its documents as one set of rows (at most <paramref name="limit"/>), or
    /// the documents it wrote, changed or deleted.</summary>
    public static async Task<(IReadOnlyList<DatabaseRows> Sets, int Affected)> RunAsync(IMongoDatabase database, string run, int limit, CancellationToken cancel)
    {
        ShellCall call = Parse(run);
        if (call.Collection is null)
        {
            return await OnDatabaseAsync(database, call, limit, cancel);
        }
        IMongoCollection<BsonDocument> collection = database.GetCollection<BsonDocument>(call.Collection);
        BsonDocument Document(int at) => call.Arguments.Count > at ? call.Arguments[at] is BsonDocument document ? document
            : throw new StatementRefusedException(DatabaseWords.ShellArgumentNoDocument(call.Method, at + 1)) : [];
        switch (call.Method)
        {
            case "find" or "findOne":
                IFindFluent<BsonDocument, BsonDocument> found = collection.Find(Document(0));
                if (call.Arguments.Count > 1)
                {
                    found = found.Project(Document(1));
                }
                int most = call.Method == "findOne" ? 1 : limit;
                bool counted = false;
                foreach ((string method, IReadOnlyList<BsonValue> arguments) in call.Chain)
                {
                    switch (method)
                    {
                        case "sort" when arguments is [BsonDocument order]:
                            found = found.Sort(order);
                            break;
                        case "skip" when arguments is [{ IsNumeric: true } skip]:
                            found = found.Skip(skip.ToInt32());
                            break;
                        case "limit" when arguments is [{ IsNumeric: true } taken]:
                            most = Math.Min(most, Math.Max(1, Math.Abs(taken.ToInt32())));
                            break;
                        case "projection" or "project" when arguments is [BsonDocument shape]:
                            found = found.Project(shape);
                            break;
                        case "count" or "itcount" or "size":
                            counted = true;
                            break;
                        case "toArray" or "pretty" or "batchSize":
                            break;
                        default:
                            throw new StatementRefusedException(DatabaseWords.ShellNotAfterFind(method));
                    }
                }
                if (counted)
                {
                    return ([Single("count", await collection.CountDocumentsAsync(Document(0), cancellationToken: cancel))], -1);
                }
                List<BsonDocument> read = await found.Limit(most + 1).ToListAsync(cancel);
                return ([DocumentClient.Rows([.. read.Take(most)], read.Count > most)], -1);
            case "aggregate":
                BsonDocument[] stages = call.Arguments is [BsonArray pipeline, ..] ? [.. pipeline.Select(s => s as BsonDocument ?? throw new StatementRefusedException(DatabaseWords.ShellPipelineStages))]
                    : throw new StatementRefusedException(DatabaseWords.ShellAggregateTakesPipeline);
                List<BsonDocument> aggregated = await (await collection.AggregateAsync<BsonDocument>(stages, cancellationToken: cancel)).ToListAsync(cancel);
                return ([DocumentClient.Rows([.. aggregated.Take(limit)], aggregated.Count > limit)], -1);
            case "countDocuments" or "count":
                return ([Single("count", await collection.CountDocumentsAsync(Document(0), cancellationToken: cancel))], -1);
            case "estimatedDocumentCount":
                return ([Single("count", await collection.EstimatedDocumentCountAsync(cancellationToken: cancel))], -1);
            case "distinct":
                string field = call.Arguments is [BsonString named, ..] ? named.AsString : throw new StatementRefusedException(DatabaseWords.ShellDistinctTakesField);
                List<BsonValue> values = await (await collection.DistinctAsync<BsonValue>(field, Document(1), cancellationToken: cancel)).ToListAsync(cancel);
                return ([DocumentClient.Rows([.. values.Take(limit).Select(v => new BsonDocument(field, v))], values.Count > limit)], -1);
            case "getIndexes":
                return ([DocumentClient.Rows(await (await collection.Indexes.ListAsync(cancel)).ToListAsync(cancel), false)], -1);
            case "insertOne":
                await collection.InsertOneAsync(Document(0), cancellationToken: cancel);
                return ([], 1);
            case "insertMany":
                BsonDocument[] many = call.Arguments is [BsonArray documents, ..] ? [.. documents.Select(d => d as BsonDocument ?? throw new StatementRefusedException(DatabaseWords.ShellInsertManyTakesDocuments))]
                    : throw new StatementRefusedException(DatabaseWords.ShellInsertManyTakesArray);
                await collection.InsertManyAsync(many, cancellationToken: cancel);
                return ([], many.Length);
            case "updateOne" or "updateMany":
                UpdateDefinition<BsonDocument> update = call.Arguments.Count > 1 && call.Arguments[1] is BsonArray stagesOfUpdate
                    ? new PipelineUpdateDefinition<BsonDocument>(new BsonDocumentStagePipelineDefinition<BsonDocument, BsonDocument>(stagesOfUpdate.OfType<BsonDocument>()))
                    : new BsonDocumentUpdateDefinition<BsonDocument>(Document(1));
                UpdateOptions upsert = new() { IsUpsert = call.Arguments.Count > 2 && Document(2).GetValue("upsert", false).ToBoolean() };
                UpdateResult updated = call.Method == "updateOne"
                    ? await collection.UpdateOneAsync(Document(0), update, upsert, cancel)
                    : await collection.UpdateManyAsync(Document(0), update, upsert, cancel);
                return ([], (int)Math.Min(int.MaxValue, updated.IsModifiedCountAvailable ? updated.ModifiedCount : updated.MatchedCount));
            case "replaceOne":
                ReplaceOneResult replaced = await collection.ReplaceOneAsync(Document(0), Document(1),
                    new ReplaceOptions { IsUpsert = call.Arguments.Count > 2 && Document(2).GetValue("upsert", false).ToBoolean() }, cancel);
                return ([], (int)Math.Min(int.MaxValue, replaced.IsModifiedCountAvailable ? replaced.ModifiedCount : replaced.MatchedCount));
            case "deleteOne" or "deleteMany":
                DeleteResult deleted = call.Method == "deleteOne" ? await collection.DeleteOneAsync(Document(0), cancel) : await collection.DeleteManyAsync(Document(0), cancel);
                return ([], (int)Math.Min(int.MaxValue, deleted.DeletedCount));
            case "createIndex":
                BsonDocument given = Document(1);
                CreateIndexOptions options = new()
                {
                    Name = given.TryGetValue("name", out BsonValue indexName) ? indexName.AsString : null,
                    Unique = given.TryGetValue("unique", out BsonValue unique) ? unique.ToBoolean() : null,
                    Sparse = given.TryGetValue("sparse", out BsonValue sparse) ? sparse.ToBoolean() : null,
                };
                string index = await collection.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(Document(0), options), cancellationToken: cancel);
                return ([Single("index", index)], 0);
            case "dropIndex":
                await collection.Indexes.DropOneAsync(call.Arguments is [BsonString name] ? name.AsString
                    : throw new StatementRefusedException(DatabaseWords.ShellDropIndexTakesName), cancel);
                return ([], 0);
            case "drop":
                await database.DropCollectionAsync(call.Collection, cancel);
                return ([], 0);
            default:
                throw new StatementRefusedException(DatabaseWords.ShellMethodNotRun(call.Method));
        }
    }

    /// <summary>A call on the database itself.</summary>
    private static async Task<(IReadOnlyList<DatabaseRows>, int)> OnDatabaseAsync(IMongoDatabase database, ShellCall call, int limit, CancellationToken cancel)
    {
        switch (call.Method)
        {
            case "show" when call.Arguments is [BsonString { Value: "dbs" or "databases" }]:
                List<string> databases = await (await database.Client.ListDatabaseNamesAsync(cancel)).ToListAsync(cancel);
                return ([DocumentClient.Rows([.. databases.Select(d => new BsonDocument("name", d))], false)], -1);
            case "show" or "getCollectionNames":
                List<string> names = await (await database.ListCollectionNamesAsync(cancellationToken: cancel)).ToListAsync(cancel);
                return ([DocumentClient.Rows([.. names.Order(StringComparer.Ordinal).Select(n => new BsonDocument("name", n))], false)], -1);
            case "runCommand" when call.Arguments is [BsonDocument command, ..]:
                BsonDocument answer = await database.RunCommandAsync<BsonDocument>(command, cancellationToken: cancel);
                // A cursor's first batch is its documents.
                return answer.TryGetValue("cursor", out BsonValue cursor) && cursor is BsonDocument held && held.TryGetValue("firstBatch", out BsonValue batch) && batch is BsonArray first
                    ? ([DocumentClient.Rows([.. first.OfType<BsonDocument>().Take(limit)], first.Count > limit)], -1)
                    : ([DocumentClient.Rows([answer], false)], -1);
            case "createCollection" when call.Arguments is [BsonString name, ..]:
                await database.CreateCollectionAsync(name.AsString, cancellationToken: cancel);
                return ([], 0);
            case "dropDatabase":
                await database.Client.DropDatabaseAsync(database.DatabaseNamespace.DatabaseName, cancel);
                return ([], 0);
            default:
                throw new StatementRefusedException(DatabaseWords.ShellDbMethodNotRun(call.Method));
        }
    }

    private static DatabaseRows Single(string name, BsonValue value) => DocumentClient.Rows([new BsonDocument(name, value)], false);
}
