namespace Passenger.Inspector.NetFramework;

/// <summary>How an inspector begins in an app on .NET Framework, which calls no startup hook: the debugger has the app load it and
/// call this as its Main is first called, on the main thread, before any code of its own (<c>LiveApp.FirstCall</c>). As the hooks do,
/// it takes its variables out of the environment first, so nothing the app starts is told of them, and nothing it does can stop
/// the app.</summary>
public static class Begin
{
    public static void Now()
    {
        string? socket = Environment.GetEnvironmentVariable(Wire.SocketVariable);
        string? project = Environment.GetEnvironmentVariable(Wire.ProjectVariable);
        Environment.SetEnvironmentVariable(Wire.SocketVariable, null);
        Environment.SetEnvironmentVariable(Wire.ProjectVariable, null);
        if (socket is not { Length: > 0 })
        {
            return;
        }
        try
        {
            Served.Start(socket, project);
        }
        catch (Exception error)
        {
            InspectorTrace.Step($"could not start in the app: {error}");
            Connection.Refuse(socket, null, $"The inspector could not start in the app: {error.GetBaseException().Message}");
        }
    }
}
