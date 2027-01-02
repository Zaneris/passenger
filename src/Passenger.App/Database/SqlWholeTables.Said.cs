using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What a statement reaching every row of a table does, in words.</summary>
public static partial class SqlWholeTables
{
    /// <summary>What it does, with the number of the table's rows where it is known, the table's name's secrets masked.</summary>
    public static Words Said(this SqlWholeTable at, long? rows)
    {
        string deletes = at.Deletes ? "true" : "false";
        string table = ContainerSecrets.InSaid(at.Named);
        return rows is { } counted ? DatabaseWords.EveryRow(deletes, counted, table) : DatabaseWords.EveryRowUncounted(deletes, table);
    }
}
