namespace Passenger.Inspector.NetFramework;

/// <summary>The app served: WPF's.</summary>
internal static class Served
{
    public static void Start(string socket, string? project)
    {
        // Before the app's first page loads, so a breakpoint in its XAML stops as that page is made.
        Wpf.XamlStops.Begin();
        Wpf.Agent.Start(socket, Thread.CurrentThread, project);
    }
}
