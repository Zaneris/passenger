using System.Data.Common;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A file of this machine that a database's server asked to read or write, refused as its statement runs: a failure
/// of the statement's, as its driver's own is, its words kept (<see cref="IWordedFailure"/>).</summary>
public sealed class ServerAskedFileException(DatabaseKind kind) : DbException(Said(kind).English), IWordedFailure
{
    public Words Why { get; } = Said(kind);

    /// <summary>Why a server of <paramref name="kind"/> gets no file, and what moves rows from and to one.</summary>
    public static Words Said(DatabaseKind kind) =>
        Refusals.ServerAskedFile(DatabaseKinds.Title(kind), ActionTitles.DatabaseImport.TrimmedEnd('…'), ActionTitles.DatabaseExport.TrimmedEnd('…'));
}
