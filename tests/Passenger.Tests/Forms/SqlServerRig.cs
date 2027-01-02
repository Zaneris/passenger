using System.Data.Common;
using System.Reflection;
using Passenger.Tests.Debugging.Helpers;
using Passenger.WindowsForms.SqlServer;
using Passenger.WindowsForms.SqlServer.Store;
using Passenger.WindowsForms.SqlServer.Wire;

namespace Passenger.Tests.Forms;

/// <summary>The server that stands for LocalDB, with a door and databases of a test's own, reached by either of Microsoft's clients through the
/// string an app has for LocalDB.</summary>
internal sealed class SqlServerRig
{
    public const string OnWindows = "SQL Server's clients go to LocalDB itself on Windows";

    public const string FolderVariable = ConnectionText.FolderVariable;

    public const string LocalServer = @"Data Source=(LocalDB)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=30;";

    public static readonly DbProviderFactory Newer = Microsoft.Data.SqlClient.SqlClientFactory.Instance;

    /// <summary>The client most Windows Forms apps have, by its name: Microsoft calls it obsolete (OlderClient.targets).</summary>
    public static DbProviderFactory Older { get; } = (DbProviderFactory)Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "System.Data.SqlClient.dll")).GetType("System.Data.SqlClient.SqlClientFactory", throwOnError: true)!.GetField("Instance")!.GetValue(null)!;

    /// <summary>What is kept of the asking of a real server.</summary>
    public static string Asks(params string[] parts) => Path.Combine([Debuggees.Root, "tests", "SqlServerAsks", .. parts]);

    private readonly Lazy<(Door, Instance)> own;

    /// <param name="folder">That of another, for its databases as an app's next start finds them.</param>
    public SqlServerRig(string? folder = null)
    {
        Folder = folder ?? TestFolders.Create("sql-");
        Door = new Door("/tmp");
        Instance = new Instance(Path.Combine(Folder, "data"), Path.Combine(Folder, "app"), path => path is [_, ':', ..] ? Path.Combine([Folder, "drives", .. path[3..].Split('\\')]) : path);
        own = new((Door, Instance));
        Directory.CreateDirectory(Path.Combine(Folder, "app"));
    }

    public string Folder { get; }

    /// <summary>Where its databases lie that name no file.</summary>
    public string Data => Path.Combine(Folder, "data");

    public Door Door { get; }

    public Instance Instance { get; }

    /// <summary>Another connection to a database the test has made.</summary>
    public DbConnection Again(DbProviderFactory client, string name, string more = "") => Open(client, $"{LocalServer}Initial Catalog={name};{more}");

    /// <summary>The file of a database the test has made.</summary>
    public string File(string name) => Path.Combine(Folder, "data", $"{name}.mdf");

    /// <summary>An open connection by an app's own string.</summary>
    public DbConnection Open(DbProviderFactory client, string text)
    {
        DbConnection connection = client.CreateConnection()!;
        connection.ConnectionString = Turned(text);
        connection.Open();
        return connection;
    }

    public string Turned(string text) => ConnectionText.Turned(text, own);

    /// <summary>A database made as an app makes one, and a connection to it.</summary>
    public DbConnection Made(DbProviderFactory client, string name)
    {
        using (DbConnection master = Open(client, LocalServer))
        {
            Do(master, $"CREATE DATABASE {name}");
        }
        return Open(client, $"{LocalServer}Initial Catalog={name}");
    }

    /// <summary>Waits until all that was saved is in the database's one file, which it is once its app rests.</summary>
    public void Rest(string name)
    {
        FileInfo beside = new(Path.Combine(Folder, "data", $"{name}.mdf-wal"));
        Assert.True(Waiting.Until(() =>
        {
            beside.Refresh();
            return !beside.Exists || beside.Length == 0;
        }, TimeSpan.FromSeconds(30)), "A person who copies the .mdf file alone would leave behind what was saved last");
    }

    public static int Do(DbConnection connection, string sql, params (string Name, object Value)[] given)
    {
        using DbCommand command = Command(connection, sql, given);
        return command.ExecuteNonQuery();
    }

    public static object? Ask(DbConnection connection, string sql, params (string Name, object Value)[] given)
    {
        using DbCommand command = Command(connection, sql, given);
        return command.ExecuteScalar();
    }

    public static DbCommand Command(DbConnection connection, string sql, params (string Name, object Value)[] given)
    {
        DbCommand command = connection.CreateCommand();
        command.CommandText = sql;
        foreach ((string name, object value) in given)
        {
            DbParameter parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, value);
            command.Parameters.Add(parameter);
        }
        return command;
    }

    /// <summary>The number SQL Server refuses a statement by, with either client's own exception.</summary>
    public static int Refused(Action asks) => Record.Exception(asks) switch
    {
        DbException refused when refused.GetType().GetProperty("Number") is { } number => (int)number.GetValue(refused)!,
        { } other => throw new InvalidOperationException("Refused otherwise than by the server", other),
        null => 0,
    };
}
