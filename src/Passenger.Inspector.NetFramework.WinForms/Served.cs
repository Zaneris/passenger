namespace Passenger.Inspector.NetFramework;

/// <summary>The app served: Windows Forms'.</summary>
internal static class Served
{
    public static void Start(string socket, string? project) => WinForms.Agent.Start(socket);
}
