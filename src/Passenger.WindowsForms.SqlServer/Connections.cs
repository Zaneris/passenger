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
        connection.ConnectionString = turned;
        Given.Remove(connection);
        if (!ReferenceEquals(turned, value))
        {
            Given.Add(connection, value!);
        }
    }

    [InsteadOf(typeof(DbConnection), "get_ConnectionString", IsVirtual = true)]
    public static string GetConnectionString(DbConnection connection) => Given.TryGetValue(connection, out string? given) ? given : connection.ConnectionString;

    private static bool IsServers(DbConnection? connection) => connection?.GetType().FullName is "System.Data.SqlClient.SqlConnection" or "Microsoft.Data.SqlClient.SqlConnection";
}
