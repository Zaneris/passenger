using System.Data.Common;
using System.Reflection;

namespace Passenger.TextTemplates;

/// <summary>What a template that reads a database finds as in Visual Studio's own process: SQL Server's client by its provider's name, and
/// on Windows a server of this machine by its name alone, whether or not it has a port open.</summary>
internal static class Databases
{
    public const string Client = "System.Data.SqlClient";
    private const string Pipes = @"\\.\pipe\";

    public static void Ready() => DbProviderFactories.RegisterFactory(Client, $"{Client}.SqlClientFactory, {Client}");

    /// <summary>Gives the client, as it is loaded, what names a server's pipe: Windows' carried one alone asks (tools/Passenger.RoslynPatch).</summary>
    public static void Lead(Assembly client)
    {
        if (OperatingSystem.IsWindows())
        {
            client.GetType($"{Client}.SNI.SNIProxy")?.GetField("ServerNamed", BindingFlags.Public | BindingFlags.Static)?.SetValue(null, (Func<string, string>)Named);
        }
    }

    /// <summary>A server of this machine, named with no protocol but shared memory's and no port, by the pipe it serves this machine on,
    /// where it has one; any other as it was named.</summary>
    private static string Named(string server)
    {
        string bare = server.Trim();
        bare = bare.StartsWith("lpc:", StringComparison.OrdinalIgnoreCase) ? bare[4..].Trim() : bare;
        string[] parts = bare.Split('\\');
        if (parts.Length > 2 || bare.Contains(':') || bare.Contains(',') || !IsHere(parts[0].Trim()))
        {
            return server;
        }
        string instance = parts.Length == 2 ? parts[1].Trim() : "MSSQLSERVER";
        string named = instance.Equals("MSSQLSERVER", StringComparison.OrdinalIgnoreCase) ? @"sql\query" : $@"MSSQL${instance}\sql\query";
        HashSet<string> served = new(Directory.EnumerateFiles(Pipes).Select(p => p[Pipes.Length..]), StringComparer.OrdinalIgnoreCase);
        return ((string[])[named, $@"SQLLocal\{instance}"]).FirstOrDefault(served.Contains) is { } pipe ? $"np:{Pipes}{pipe}" : server;
    }

    private static bool IsHere(string host) => host is "" or "." || host.Equals("(local)", StringComparison.OrdinalIgnoreCase) || host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || host.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
}
