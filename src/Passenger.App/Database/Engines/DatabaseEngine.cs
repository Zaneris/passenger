using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>What one kind of database is, in one place: its name and port, its connection strings and the form that writes
/// them, its driver, the SQL it speaks and how its catalog is read. Each kind is one sealed engine (<see cref="DatabaseEngines"/>),
/// keyed by the <see cref="DatabaseKind"/> that kept connections and wire formats name; whatever differs by kind is read off
/// its engine, never a switch on the kind (DatabaseRulesTests), so one more engine is its class, its driver, notice and words.
/// A member a kind takes no part in keeps the default, which nothing asks of it.</summary>
public abstract partial class DatabaseEngine
{
    /// <summary>The kind this engine is, its key wherever a connection is kept or sent.</summary>
    public abstract DatabaseKind Kind { get; }

    /// <summary>The kind as a person knows it: a product's name, as written in every language.</summary>
    public abstract Words Title { get; }

    /// <summary>The kind as the connection dialog lists it.</summary>
    public abstract string Offered { get; }

    /// <summary>Its server's usual port, which the dialog's port field holds as the kind is chosen.</summary>
    public abstract int Port { get; }

    /// <summary>Whether its database is a file of its own (SQLite's, DuckDB's), opened with no server, port or tunnel.</summary>
    public virtual bool IsFile => false;

    /// <summary>Whether it keeps documents (MongoDB's, Cosmos DB's, DynamoDB's items): its tables are collections of them,
    /// read and written through its own client, a console of it run in its own queries.</summary>
    public virtual bool HoldsDocuments => false;

    /// <summary>Whether it is read in SQL, through its ADO.NET driver: a <see cref="SqlEngine"/>.</summary>
    public virtual bool SpeaksSql => false;

    /// <summary>Whether it speaks PostgreSQL's protocol and its SQL, through Npgsql.</summary>
    public virtual bool SpeaksPostgres => false;

    /// <summary>Whether its own queries read as SQL does, their statements, strings, names and effects.</summary>
    public virtual bool QueriesAsSql => SpeaksSql;

    /// <summary>Whether a database is its one schema, which the explorer leaves out.</summary>
    public virtual bool SchemaIsDatabase => !SpeaksSql;

    /// <summary>Whether it holds a statement's changes in a transaction its console can open and end.</summary>
    public virtual bool HasTransactions => SpeaksSql;

    /// <summary>Whether the explorer's tables take changes row by row, written by their primary key.</summary>
    public virtual bool EditsRows => true;

    /// <summary>Whether its connection may go through an SSH tunnel: a server reached at a host and port.</summary>
    public virtual bool Tunnels => SpeaksSql && !IsFile;

    /// <summary>The name DevExpress XPO's XpoProvider keyword gives it, where DB Deck opens what XPO names so.</summary>
    public virtual string? XpoProvider => null;

    /// <summary>Whether it reads the open folder's Parquet and CSV files (<see cref="DuckDbFiles"/>), by its own SQL.</summary>
    public virtual bool ReadsFolderFiles => false;

    /// <summary>Whether a .NET connection's type, by its provider's name, is one of this kind's.</summary>
    public virtual bool NamesConnection(string type) => false;

    /// <summary>Whether an EF Core provider, by its package's name, is one of this kind's.</summary>
    public virtual bool NamesProvider(string provider) => NamesConnection(provider);

    /// <summary>Whether a column holds only values of the type and length it declares, so one declared narrower may lose some.</summary>
    public virtual bool HoldsTypes => true;

    /// <summary>Whether its server has been seen to keep an agent's query to reading (<see cref="Mcp.HeldReads"/>).</summary>
    public virtual bool HoldsReads => true;

    /// <summary>How an agent's read is held to reading on a connection of its own.</summary>
    public virtual HeldReadWay HeldRead => HeldReadWay.AsOpened;

    /// <summary>Whether a CREATE TABLE commits the transaction it stands in, so its driver can't be asked whether one is open.</summary>
    public virtual bool SchemaChangesCommit => false;

    /// <summary>The query that answers NULL once no transaction is open, for a database whose changes of schema commit and which
    /// has no savepoints to tell it by; null where it has.</summary>
    public virtual string? OpenTransactionQuery => null;

    /// <summary>What its server answers a session's current database to, asked after a USE alone, and only where the server tells its driver
    /// of none; null where the connection's own word always holds.</summary>
    public virtual string? StandingQuery => null;

    /// <summary>What commits the transactions statements began inside the one a console holds, where its database counts them and
    /// writes nothing before the last is committed; null where a BEGIN inside one begins no other.</summary>
    public virtual string? NestedCommit => null;

    /// <summary>The .NET type an imported value is given as for a column read as <paramref name="type"/>, named <paramref name="name"/>.</summary>
    public virtual Type ImportedAs(Type type, string name) => type;

    /// <summary>Whether its schemas have names of their own, where a database with no such name is its one schema.</summary>
    public virtual bool NamesSchemas => true;

    /// <summary>Whether its tables are keys of values (Redis's), each opening its value and living for a time.</summary>
    public virtual bool HoldsKeys => false;

    /// <summary>Whether its console's runs are its shell's, each read whole before it runs.</summary>
    public virtual bool RunsShell => false;
}
