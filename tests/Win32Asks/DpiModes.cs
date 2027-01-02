using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>How a thread and the windows it makes hold the ways a program takes the screen's dots an inch (DPI_AWARENESS_CONTEXT): what is set is there again, and each window has the thread's as it was made.</summary>
internal static unsafe partial class DpiModes
{
    [LibraryImport("user32")] private static partial nint SetThreadDpiAwarenessContext(nint context);
    [LibraryImport("user32")] private static partial nint GetThreadDpiAwarenessContext();
    [LibraryImport("user32")] private static partial nint GetWindowDpiAwarenessContext(nint window);
    [LibraryImport("user32")] private static partial int AreDpiAwarenessContextsEqual(nint one, nint other);
    [LibraryImport("user32")] private static partial int GetAwarenessFromDpiAwarenessContext(nint context);
    [LibraryImport("user32")] private static partial int IsValidDpiAwarenessContext(nint context);
    [LibraryImport("user32")] private static partial int SetThreadDpiHostingBehavior(int behavior);
    [LibraryImport("user32")] private static partial int GetThreadDpiHostingBehavior();

    private static readonly (string Name, nint Context)[] All = [("unaware", -1), ("the system's", -2), ("each monitor's", -3), ("each monitor's twice over", -4), ("unaware and sharp", -5)];

    private static string Of(nint context) =>
        context == 0 ? "none" : $"{string.Join('+', All.Where(each => AreDpiAwarenessContextsEqual(context, each.Context) != 0).Select(each => each.Name))} {GetAwarenessFromDpiAwarenessContext(context)}";

    public static void Ask()
    {
        nint before = GetThreadDpiAwarenessContext();
        SetThreadDpiAwarenessContext(-1);
        foreach ((string name, nint context) in All)
        {
            nint was = SetThreadDpiAwarenessContext(context);
            Program.Tell($"a thread set to {name}", $"was {Of(was)}, is {Of(GetThreadDpiAwarenessContext())}");
            nint window = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 50, 50, 0, 0, 0, 0);
            SetThreadDpiAwarenessContext(-1);
            Program.Tell($"a window made in {name}", Of(GetWindowDpiAwarenessContext(window)));
            foreach (int hosting in new[] { 0, 1 })
            {
                int hosted = SetThreadDpiHostingBehavior(hosting);
                nint child = CreateWindowExW(0, "STATIC", null, 0x40000000, 0, 0, 10, 10, window, 1, 0, 0);
                Program.Tell($"a child an unaware thread makes in it, hosting {hosting}", $"was {hosted}, {(child == 0 ? "not made" : Of(GetWindowDpiAwarenessContext(child)))}");
                SetThreadDpiHostingBehavior(0);
            }
            DestroyWindow(window);
        }
        foreach (nint none in new nint[] { 0, -6, -100, 5 })
        {
            SetThreadDpiAwarenessContext(-2);
            Program.Tell($"a thread set to {none}", $"was {Of(SetThreadDpiAwarenessContext(none))}, is {Of(GetThreadDpiAwarenessContext())}, valid {IsValidDpiAwarenessContext(none)}");
        }
        foreach (int hosting in new[] { 1, 0, 2, -1, 1 })
        {
            Program.Tell($"hosting {hosting}", $"was {SetThreadDpiHostingBehavior(hosting)}, is {GetThreadDpiHostingBehavior()}");
        }
        SetThreadDpiHostingBehavior(0);
        string elsewhere = string.Empty;
        SetThreadDpiAwarenessContext(-3);
        Thread other = new(() => elsewhere = Of(GetThreadDpiAwarenessContext()) == Of(before) ? "as the program is" : "another");
        other.Start();
        other.Join();
        Program.Tell("another thread begun meanwhile", elsewhere);
        SetThreadDpiAwarenessContext(before);
    }
}
