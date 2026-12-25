using System.Diagnostics;
using System.Data.SqlClient;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>What an app makes of System.Data.SqlClient, which came with .NET Framework, with a connection string of its own.</summary>
[DebuggerNonUserCode]
[Obsolete("Its client is: Microsoft.Data.SqlClient is made in its place.")]
public static class SystemDataClient
{
    [InsteadOf(typeof(SqlConnection), ".ctor")]
    public static SqlConnection Make(string? connectionString)
    {
        SqlConnection made = new();
        Connections.SetConnectionString(made, connectionString);
        return made;
    }

    /// <summary>A person's name and word are for a server of its own: one led here has this door's.</summary>
    [InsteadOf(typeof(SqlConnection), ".ctor")]
    public static SqlConnection Make(string? connectionString, SqlCredential? credential) => ReferenceEquals(ConnectionText.Turned(connectionString), connectionString) ? new SqlConnection(connectionString, credential) : Make(connectionString);

    [InsteadOf(typeof(SqlDataAdapter), ".ctor")]
    public static SqlDataAdapter Make(string? selectCommandText, string? selectConnectionString) => new(selectCommandText, Make(selectConnectionString));
}
