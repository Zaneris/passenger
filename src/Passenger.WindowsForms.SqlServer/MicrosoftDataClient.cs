using System.Diagnostics;
using Microsoft.Data.SqlClient;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>What an app makes of Microsoft.Data.SqlClient, which came after it, with a connection string of its own.</summary>
[DebuggerNonUserCode]
public static class MicrosoftDataClient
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
