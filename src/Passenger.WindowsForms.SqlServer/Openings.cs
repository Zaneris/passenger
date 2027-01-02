using System.Data.Common;
using System.Diagnostics;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>Leads a connection here that the app's own code doesn't make: Entity Framework and other libraries give theirs its string by
/// themselves, and a signed one's code isn't to be changed. Both of Microsoft's clients tell .NET's diagnostics of each connection just
/// before it is opened, as its string can still be another.</summary>
[DebuggerNonUserCode]
public sealed class Openings : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>
{
    private const string Clients = "SqlClientDiagnosticListener", Opens = "WriteConnectionOpenBefore";

    private static int isWatching;

    private Openings()
    {
    }

    /// <summary>Called as the app starts, before anything of it can have opened one.</summary>
    public static void Watch()
    {
        if (!OperatingSystem.IsWindows() && Interlocked.Exchange(ref isWatching, 1) == 0)
        {
            _ = DiagnosticListener.AllListeners.Subscribe(new Openings());
        }
    }

    public void OnNext(DiagnosticListener value)
    {
        if (value.Name == Clients)
        {
            _ = value.Subscribe(this, static name => name.EndsWith(Opens, StringComparison.Ordinal));
        }
    }

    public void OnNext(KeyValuePair<string, object?> value)
    {
        if (value.Key.EndsWith(Opens, StringComparison.Ordinal) && value.Value?.GetType().GetProperty("Connection")?.GetValue(value.Value) is DbConnection connection)
        {
            Connections.Lead(connection);
        }
    }

    public void OnCompleted()
    {
    }

    public void OnError(Exception error)
    {
    }
}
