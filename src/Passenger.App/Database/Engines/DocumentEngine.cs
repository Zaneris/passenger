namespace Passenger.App.Database;

/// <summary>The driver <see cref="DocumentClient"/> reads a document store through: MongoDB's, or Cosmos DB's SDK.</summary>
public enum DocumentDriver
{
    MongoDb,
    CosmosDb,
}

/// <summary>What the engines that keep documents share: their tables are collections, read and written through their own
/// clients (<see cref="DocumentClient"/>, <see cref="DynamoClient"/>).</summary>
public abstract partial class DocumentEngine : DatabaseEngine
{
    public override bool HoldsDocuments => true;
}
