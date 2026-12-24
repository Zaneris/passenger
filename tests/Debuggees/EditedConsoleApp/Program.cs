using System.Runtime.Versioning;
using EditedLibrary;

[assembly: SupportedOSPlatform("windows")]

namespace EditedConsoleApp;

internal static class Program
{
    private static int worked;

    [STAThread]
    private static int Main(string[] arguments)
    {
        int before = arguments.Length;
        Thread thread = new(Work);
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        int library = Apart.Run();
        Console.WriteLine($"worked {worked}, library {library}, main {Thread.CurrentThread.GetApartmentState()}");
        return before + worked + library;
    }

    private static void Work()
    {
        ApartmentState state = Thread.CurrentThread.GetApartmentState();
        worked = state == ApartmentState.STA ? 20 : 1;
    }
}
