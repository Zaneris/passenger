namespace Passenger.Win32;

/// <summary>How a program takes the screen's dots an inch: unaware of them, so everything is measured at 96. What a thread sets for itself and the windows it makes is there again when it asks, and changes no size.</summary>
[Answers]
internal static unsafe class DpiCalls
{
    private const uint Dpi = 96;

    /// <summary>DPI_AWARENESS_CONTEXT_UNAWARE and the last of the others, and DPI_AWARENESS_UNAWARE.</summary>
    internal const nint Unaware = -1;

    private const nint LastContext = -5;

    /// <summary>DPI_HOSTING_BEHAVIOR_MIXED: the windows a thread makes may have children of another awareness.</summary>
    private const int Mixed = 1;

    public static uint GetDpiForSystem() => Dpi;

    public static uint GetDpiForWindow(nint window) => Desk.Of(window) is null ? 0 : Dpi;

    public static nint GetThreadDpiAwarenessContext() => Desk.Mine.Awareness;

    public static nint SetThreadDpiAwarenessContext(nint context)
    {
        if (IsValidDpiAwarenessContext(context) == 0)
        {
            return 0;
        }
        nint before = Desk.Mine.Awareness;
        Desk.Mine.Awareness = context;
        return before;
    }

    public static nint GetWindowDpiAwarenessContext(nint window) => Desk.Of(window)?.Awareness ?? 0;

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

    public static int GetThreadDpiHostingBehavior() => Desk.Mine.IsMixed ? Mixed : 0;

    public static int SetThreadDpiHostingBehavior(int behavior)
    {
        const int Invalid = -1;
        if (behavior is not (0 or Mixed))
        {
            return Invalid;
        }
        int before = GetThreadDpiHostingBehavior();
        Desk.Mine.IsMixed = behavior == Mixed;
        return before;
    }

    public static int GetProcessDpiAwareness(nint process, int* awareness)
    {
        *awareness = 0;
        return 0;
    }

    [Same]
    public static int SetProcessDpiAwareness(int awareness) => 0;
}
