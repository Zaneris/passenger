namespace Passenger.Win32;

/// <summary>How a program takes the screen's dots an inch: unaware of them, so everything is measured at 96.</summary>
[Answers]
internal static unsafe class DpiCalls
{
    private const uint Dpi = 96;

    /// <summary>DPI_AWARENESS_CONTEXT_UNAWARE and the last of the others, and DPI_AWARENESS_UNAWARE.</summary>
    private const nint Unaware = -1, LastContext = -5;

    public static uint GetDpiForSystem() => Dpi;

    public static uint GetDpiForWindow(nint window) => Desk.Of(window) is null ? 0 : Dpi;

    public static nint GetThreadDpiAwarenessContext() => Unaware;

    [Same]
    public static nint SetThreadDpiAwarenessContext(nint context) => Unaware;

    public static nint GetWindowDpiAwarenessContext(nint window) => Unaware;

    public static nint GetDpiAwarenessContextForProcess(nint process) => Unaware;

    /// <summary>A context's awareness, each a step further from unaware (0): the system's, each monitor's twice over, unaware and
    /// drawn sharply.</summary>
    public static int GetAwarenessFromDpiAwarenessContext(nint context) => context switch { Unaware or LastContext => 0, -2 => 1, -3 or -4 => 2, _ => -1 };

    public static int AreDpiAwarenessContextsEqual(nint one, nint other) => one == other ? 1 : 0;

    public static int IsValidDpiAwarenessContext(nint context) => context is >= LastContext and <= Unaware ? 1 : 0;

    [Same]
    public static int SetProcessDpiAwarenessContext(nint context) => 1;

    public static int IsProcessDPIAware() => 0;

    [Same]
    public static int SetProcessDPIAware() => 1;

    public static int GetThreadDpiHostingBehavior() => 0;

    [Same]
    public static int SetThreadDpiHostingBehavior(int behavior) => 0;

    public static int GetProcessDpiAwareness(nint process, int* awareness)
    {
        *awareness = 0;
        return 0;
    }

    [Same]
    public static int SetProcessDpiAwareness(int awareness) => 0;
}
