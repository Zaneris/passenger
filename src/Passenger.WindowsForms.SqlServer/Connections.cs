using System.Data.Common;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>A connection's own string, which C# names where .NET first declares it, whatever the connection's type: only those of
/// SQL Server's two clients are looked at, and any other database's has just what the app gives it.</summary>
[DebuggerNonUserCode]
public static class Connections
{
    /// <summary>What the app gave a connection that was led elsewhere, for the app to read again.</summary>
    private static readonly ConditionalWeakTable<DbConnection, string> Given = [];

    [InsteadOf(typeof(DbConnection), "set_ConnectionString", IsVirtual = true)]
    public static void SetConnectionString(DbConnection connection, string? value)
    {
        string? turned = IsServers(connection) ? ConnectionText.Turned(value) : value;
        Given.Remove(connection);
        if (ReferenceEquals(turned, value))
        {
            connection.ConnectionString = value;
            return;
        }
        try
        {
            // A client keeps from asking for a while where a database wasn't there. A library that makes one then has it forget that, by a string that isn't this one.
            connection.ConnectionString = $"{turned};PoolBlockingPeriod=NeverBlock";
        }
        catch (ArgumentException)
        {
            // An older client has no word for it.
            connection.ConnectionString = turned;
        }
        Given.Add(connection, value!);
    }

    [InsteadOf(typeof(DbConnection), "get_ConnectionString", IsVirtual = true)]
    public static string GetConnectionString(DbConnection connection) => Given.TryGetValue(connection, out string? given) ? given : connection.ConnectionString;

    /// <summary>Leads one that is about to be opened, whoever has made it: the app reads the string it was given all the same.</summary>
    internal static void Lead(DbConnection connection)
    {
        if (IsServers(connection) && connection.ConnectionString is { Length: > 0 } given && !ReferenceEquals(ConnectionText.Turned(given), given))
        {
            SetConnectionString(connection, given);
        }
    }

    private static bool IsServers(DbConnection? connection) => connection?.GetType().FullName is "System.Data.SqlClient.SqlConnection" or "Microsoft.Data.SqlClient.SqlConnection";
}
