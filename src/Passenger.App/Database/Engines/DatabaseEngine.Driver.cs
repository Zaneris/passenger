using System.Data.Common;
using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A connection string of keys and values found in a project, as discovery reads it: as written, its keys, and the
/// packages the project reads.</summary>
internal sealed record FoundConnection(string Value, DbConnectionStringBuilder Keys, IReadOnlyList<string> Packages)
{
    /// <summary>Whether it holds any of <paramref name="keys"/>.</summary>
    public bool Has(params ReadOnlySpan<string> keys)
    {
        foreach (string key in keys)
        {
            if (Keys.ContainsKey(key))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Whether the project reads a package whose name holds <paramref name="part"/>.</summary>
    public bool Reads(string part) => Packages.Any(p => p.Contains(part, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether it names a file or a server by Data Source, DataSource or Filename.</summary>
    public bool NamesFile => Has("Data Source", "DataSource", "Filename");
}

/// <summary>What the connection dialog's fields hold of a connection: its host (an account's or an endpoint's), port,
/// database (a file, region or keyspace), user, password, a connection string kept whole, and integrated security; null
/// for a field left as it is.</summary>
public sealed record ConnectionFields(string? Host = null, int? Port = null, string? Database = null, string? User = null, string? Password = null,
    string? Connection = null, bool? Integrated = null);

/// <summary>What an engine is through its driver: its connection strings, its store's client, its SSL and the clouds' sign-ins
/// it takes, apart from what reads its queries' words alone, which a build without drivers takes too.</summary>
public abstract partial class DatabaseEngine
{
    /// <summary>The client of a store that speaks no SQL as <see cref="DatabaseClient"/> reads it; null for one that does.</summary>
    internal virtual StoreClient? Store => null;

    /// <summary>Its own builder of a connection string, which reads and writes its keys as its driver does; a plain one for a
    /// driver that reads the keys a plain one keeps.</summary>
    public virtual DbConnectionStringBuilder Builder(string connection) => new() { ConnectionString = connection };

    /// <summary>The file a file kind's connection string opens; empty for a database in memory.</summary>
    public virtual string FileOf(string connection) =>
        DatabaseKinds.Value(connection, "Data Source", "DataSource") is { } file && file != ":memory:" ? file : string.Empty;

    /// <summary>Copies a database's file whole into one not there yet, by its engine's own backup; null for a kind that has none.</summary>
    internal virtual Action<string, string>? CopyFile => null;

    /// <summary>The host and port a connection string reaches its server at, its driver's default port where it names none.</summary>
    public virtual (string Host, int Port) Endpoint(string connection) => (string.Empty, 0);

    /// <summary>A connection string reaching its server at a loopback port, its tunnel's, where it reached <paramref name="host"/>.</summary>
    public virtual string AtLoopback(string connection, int port, string host) => connection;

    /// <summary>The host and port a connection's data source names, as its driver gives it; its host alone where it names
    /// no port.</summary>
    public virtual (string Host, int? Port) EndpointOfSource(string source) => (source.Split(',')[0].Trim(), null);

    /// <summary>Whether a connection string's server is the one a data source names, as a connection's driver gives it.</summary>
    public virtual bool IsAt(string connection, string source)
    {
        (string host, int? port) = EndpointOfSource(source);
        return Endpoint(connection) is var at && DatabaseKinds.SameHost(at.Host, host) && (port is null || at.Port == port);
    }

    /// <summary>The database a connection string opens, as its driver reads it; throws an ArgumentException for a string
    /// its driver can't read.</summary>
    public abstract string DatabaseOf(string connection);

    /// <summary>A connection string opening another database of its server.</summary>
    public abstract string InDatabase(string connection, string database);

    /// <summary>The language a console of it is written in, and its file's extension.</summary>
    public virtual Languages.Language ConsoleLanguage => Languages.Language.Sql;

    public virtual string ConsoleExtension => ".sql";

    /// <summary>Whether the connection dialog offers its SSL, its driver taking it from <see cref="DatabaseSsl"/>'s settings.</summary>
    public virtual bool SslOffered => false;

    /// <summary>Whether it takes a client certificate.</summary>
    public virtual bool TakesClientCertificate => false;

    /// <summary>Whether verifying a server's certificate by its authority verifies its host name too.</summary>
    public virtual bool VerifiesNameAtAuthority => false;

    /// <summary>Why its driver can't connect with these SSL settings on this system, and what to do instead; null where it can.</summary>
    public virtual Words? WhyNotSsl(SslSettings ssl) => null;

    /// <summary>What a connection string says of its SSL, in its driver's keys.</summary>
    public virtual SslSettings SslOf(string connection) => new(SslChoice.Driver);

    /// <summary>A connection string holding <paramref name="ssl"/> in its driver's keys, with the files it names and its
    /// key's password where given; the driver's own choice leaves the mode and its file out.</summary>
    public virtual string WithSsl(string connection, SslSettings ssl, string? authority, string? certificate, string? key, string? keyPassword) => connection;

    /// <summary>A connection string held to SSL as a cloud's sign-in goes over it (<see cref="DatabaseSsl.ForSignIn"/>), its
    /// certificate and host name verified where <paramref name="verified"/>.</summary>
    public virtual string HeldToSsl(string connection, bool verified, CloudHost host) => connection;

    /// <summary>Whether it takes a cloud's sign-in of a kind.</summary>
    public virtual bool SignsIn(CloudSignInKind sign) => false;

    /// <summary>Whether its Microsoft Entra ID sign-in is Azure SQL's: a token its login asks for (<see cref="SqlEntra"/>),
    /// in Azure SQL's scope and its server's own tenant.</summary>
    public virtual bool EntraIsAzureSql => false;

    /// <summary>Whether its AWS IAM sign-in gets a cluster's temporary credentials, the cluster named with it.</summary>
    public virtual bool IamByCluster => false;

    /// <summary>The AWS profile a connection string signs in with by itself (empty for the environment's or the default);
    /// null for one that names none.</summary>
    public virtual string? OwnProfile(string connection) => null;

    /// <summary>What the dialog's fields show of a connection string: its endpoint, and the Database, Username (or User) and
    /// Password most drivers share.</summary>
    public virtual ConnectionFields FieldsOf(string connection)
    {
        (string host, int port) = Endpoint(connection);
        return new ConnectionFields(host, port, DatabaseKinds.Value(connection, "Database"), DatabaseKinds.Value(connection, "Username", "User"), DatabaseKinds.Value(connection, "Password"));
    }

    /// <summary>A connection string the dialog's fields write over <paramref name="baseline"/>, the string it was opened on
    /// (<paramref name="was"/>) where that is of this kind.</summary>
    public abstract string Written(string baseline, ConnectionFields typed, string? was);

    /// <summary>A connection string typed whole, with the database field where it is kept apart from it.</summary>
    public virtual string FromConnectionText(string text, string? database) => Builder(text).ConnectionString;

    /// <summary>Why the dialog's fields write no connection yet; null where they do.</summary>
    public virtual Words? WhyNotWritten(string? host, string? database) => string.IsNullOrWhiteSpace(host) ? DatabaseWords.EnterHost : null;

    /// <summary>The connection's name where none is given: its database and where it is, or its file.</summary>
    public abstract string TitleOf(string written);

    /// <summary>A connection string naming a server at a host and port alone, the string it was opened on given.</summary>
    public virtual string AtHost(string host, int port, string? was) =>
        DatabaseKinds.With(DatabaseKinds.With(string.Empty, "Host", host), "Port", port.ToString(CultureInfo.InvariantCulture));

    /// <summary>Whether it is reached by an account (its name, an endpoint, a region), never a host and port.</summary>
    public virtual bool ReachedByAccount => false;

    /// <summary>Whether the dialog asks a user's name.</summary>
    public virtual bool AsksUser => true;

    /// <summary>Whether its SSL file pins the server's own certificate, never an authority's.</summary>
    public virtual bool PinsServerCertificate => false;

    /// <summary>Whether it signs in by the system's account (integrated security), in place of a user and password.</summary>
    public virtual bool TakesIntegratedSecurity => false;

    public virtual Words HostLabel => DatabaseWords.HostLabel;

    public virtual Words? HostPlaceholder => null;

    public virtual Words UserLabel => DatabaseWords.UserLabel;

    public virtual Words PasswordLabel => DatabaseWords.PasswordLabel;

    public virtual Words DatabaseLabel => IsFile ? DatabaseWords.DatabaseFileLabel : DatabaseWords.DatabaseLabel;

    public virtual Words DatabasePlaceholder => DatabaseWords.DatabasePlaceholder;

    /// <summary>A file kind's connection string as the dialog keeps it, its file made whole from the open folder.</summary>
    public virtual string FileMadeWhole(string written, string folder) => written;

    /// <summary>The title Open Table takes on one of its tables; null for the action's own.</summary>
    public virtual Words? OpensTableAs => null;

    /// <summary>The words a table's columns are grouped under in the explorer, and said by where it has none.</summary>
    public virtual (Words, Words) ColumnsGroup => (DatabaseWords.ColumnsGroup, DatabaseWords.NoColumns);

    /// <summary>The words its tables are grouped under in the explorer, and said by where it has none.</summary>
    public virtual (Words, Words) TablesGroup => (DatabaseWords.TablesGroup, DatabaseWords.NoTables);

    /// <summary>The statement a console of another database of its server runs first to read in <paramref name="database"/>;
    /// null where its connection reads in no other.</summary>
    public virtual string? UsingDatabase(string database) => null;

    /// <summary>Whether one connection to the server opens any of its databases (<see cref="DatabaseSource.In"/>), so a console
    /// may choose which: its runs and its completion follow the choice. PostgreSQL's kin, Redshift and Netezza, do not say so:
    /// no console has been seen to choose there.</summary>
    public virtual bool PicksDatabase => false;

    /// <summary>The schema a row of <paramref name="database"/> stands in whatever it says, where the database fixes it; null
    /// where the row's own, else <see cref="UsualSchema"/>.</summary>
    public virtual string? SchemaOf(string database) => null;

    /// <summary>A database's usual schema.</summary>
    public virtual string UsualSchema => "public";

    /// <summary>The package of its driver a project reads it through, where a file alone does not say the kind.</summary>
    public virtual string? DriverPackage => null;

    /// <summary>What a row of its tables is called.</summary>
    public virtual string RowNoun => HoldsDocuments ? DatabaseNouns.Document : DatabaseNouns.Row;

    /// <summary>The servers a connection string names, each its address as written; null where its endpoint names its one.</summary>
    public virtual IReadOnlyList<string>? ServersNamed(string connection) => null;

    /// <summary>What a connection string tells its driver, each option by its name and value, a string a value holds whole
    /// (a URI's query, a configuration's) taken apart into its own.</summary>
    internal virtual IEnumerable<(string Key, string Value)> OptionsOf(string connection)
    {
        DbConnectionStringBuilder read = new() { ConnectionString = Builder(connection).ConnectionString };
        return [.. read.Keys.Cast<string>().Select(key => (key, Convert.ToString(read[key], CultureInfo.InvariantCulture) ?? string.Empty))];
    }

    /// <summary>Reads a connection string as its driver does, throwing an ArgumentException or a FormatException for one it refuses.</summary>
    internal virtual void Read(string connection) => Builder(connection);

    /// <summary>Whether its driver may sign in to the server a connection string names with a login the string holds nothing
    /// of, in the person's name: their system's (Windows', Kerberos'), a cloud's found on the machine, a file's of passwords.</summary>
    public virtual bool LendsLogin(string connection) => false;

    /// <summary>How the driver holds the server to SSL, its own choice said as what it comes to: none, where it takes a server
    /// that offers none.</summary>
    public virtual SslChoice SslHeld(string connection) => SslOf(connection).Choice is var choice && choice == SslChoice.Driver ? SslChoice.Off : choice;

    /// <summary>A connection string found in a project that is this kind's whatever its keys, with the string kept for it:
    /// lower ranks first; null for one it is not.</summary>
    internal virtual (int Rank, string Connection)? Recognized(string value, IReadOnlyList<string> packages) => null;

    /// <summary>How surely a found string of keys and values is this kind's, lower ranks first; null for one it is not.</summary>
    internal virtual int? Claims(FoundConnection found) => null;

    /// <summary>A found string of this kind as kept, its file made whole from <paramref name="folder"/>; null for one that
    /// opens nothing of it.</summary>
    internal virtual string? Found(FoundConnection found, string folder) => found.Value;
}
