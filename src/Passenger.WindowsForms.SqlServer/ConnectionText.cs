using System.Data.Common;
using System.Diagnostics;
using System.Reflection;
using Passenger.WindowsForms.SqlServer.Store;
using Passenger.WindowsForms.SqlServer.Wire;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>A connection string that leads to LocalDB, attaches a database's file, or names a server on this machine where there is none, made
/// one that leads to this process's own server. Any other is left as it is: an app's real server is reached by its client as ever.</summary>
[DebuggerNonUserCode]
internal static class ConnectionText
{
    /// <summary>Names another folder for the databases that name none (an absolute path): a test's own, or where a person wants theirs.</summary>
    public const string FolderVariable = "PASSENGER_FORMS_DATABASES";

    private const string LocalServer = "(localdb)";

    /// <summary>What the server is told in other words, or can't be told.</summary>
    private static readonly string[] Replaced =
    [
        "data source", "server", "address", "addr", "network address", "attachdbfilename", "extended properties", "initial file name", "initial catalog", "database", "integrated security", "trusted_connection", "user id", "uid", "user", "password", "pwd",
        "persist security info", "persistsecurityinfo", "encrypt", "trustservercertificate", "trust server certificate", "user instance", "failover partner", "network library", "net", "network", "authentication", "context connection", "hostnameincertificate", "host name in certificate", "servercertificate", "server certificate", "connectretrycount", "connect retry count",
    ];

    private static readonly Lazy<(Door Door, Instance Instance)> Own = new(static () => (Door.Own.Value, Made()));

    private static Instance Made()
    {
        // Where the app itself lies: run by a host of Passenger's, .NET's base directory is that one's.
        string beside = Assembly.GetEntryAssembly()?.Location is { Length: > 0 } app ? Path.GetDirectoryName(app)! : AppContext.BaseDirectory;
        Instance made = new(Folder(Environment.GetEnvironmentVariable(FolderVariable)), beside, Here.At);
        Tell($"SQL Server databases that name no file of their own are kept in {made.Folder}, for all of a person's apps, as LocalDB keeps them ({FolderVariable} names another folder)");
        return made;
    }

    /// <summary>Where databases lie that name no file: in the person's own data, one folder for every app, so that two programs of one solution find
    /// the same, and none is lost with an app's build.</summary>
    internal static string Folder(string? named) => string.IsNullOrEmpty(named) ? Path.Combine(Here.Places.Local, "Passenger.WindowsForms", "Databases")
        : Path.IsPathRooted(named) ? named : throw new InvalidOperationException($"{FolderVariable} is no absolute path: {named}");

    /// <summary>Says something of its databases where the app tells what its author is to know.</summary>
    public static void Tell(string said) => App.Tell(said);

    /// <summary>The string to open by in place of an app's own; the same where it isn't for this server.</summary>
    public static string Turned(string? text) => Turned(text, Own);

    internal static string Turned(string? text, Lazy<(Door Door, Instance Instance)> own)
    {
        if (OperatingSystem.IsWindows() || string.IsNullOrEmpty(text) || Read(text) is not { } given)
        {
            return text!;
        }
        string? One(params string[] names) => names.Select(name => given.TryGetValue(name, out object? value) ? value.ToString()?.Trim() : null).FirstOrDefault(each => !string.IsNullOrEmpty(each));
        string? server = One("data source", "server", "address", "addr", "network address"), file = One("attachdbfilename", "extended properties", "initial file name");
        if (file is null && server?.StartsWith(LocalServer, StringComparison.OrdinalIgnoreCase) != true
            && !(server is not null && IsWindowsSignIn() && ThisMachine.Port(server) is { } port && ThisMachine.IsStoodFor(server, port)))
        {
            return text;
        }
        (Door door, Instance instance) = own.Value;
        string? database = One("initial catalog", "database");
        string user = door.Ask(instance, database, file);
        foreach (string name in Replaced)
        {
            given.Remove(name);
        }
        given["Data Source"] = door.Server;
        given["User ID"] = user;
        given["Password"] = door.Word;
        given["Encrypt"] = "False";
        given["ConnectRetryCount"] = "0";
        // A library that makes another string of this one, for another database, has what it takes to come in with it.
        given["Persist Security Info"] = "True";
        if (database is not null)
        {
            given["Initial Catalog"] = database;
        }
        return given.ConnectionString;

        // A name and a password are for a server that knows them, wherever it is.
        bool IsWindowsSignIn() => One("integrated security", "trusted_connection")?.ToUpperInvariant() is "TRUE" or "YES" or "SSPI" && One("user id", "uid", "user", "password", "pwd", "authentication") is null;
    }

    /// <summary>The string's parts; null where it has none that can be read, which its client says better.</summary>
    private static DbConnectionStringBuilder? Read(string text)
    {
        try
        {
            return new DbConnectionStringBuilder { ConnectionString = text };
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
