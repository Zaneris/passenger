using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Amazon DynamoDB, through the AWS SDK: a region's tables of items, its queries PartiQL, which reads as SQL does.</summary>
public sealed partial class DynamoDbEngine : DocumentEngine
{
    public override DatabaseKind Kind => DatabaseKind.DynamoDb;

    public override Words Title => Words.Verbatim("DynamoDB");

    public override string Offered => "DynamoDB";

    public override int Port => 8000;

    public override bool QueriesAsSql => true;

    public override bool NamesConnection(string type) => type.Contains("DynamoDB", StringComparison.OrdinalIgnoreCase);

    public override IReadOnlyList<string> Keywords => SqlCompletions.PartiQl;
}
