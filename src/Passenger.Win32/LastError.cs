using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a function says of its failing beside what it gives back (GetLastError), by thread. .NET reads it for a program from the system's own number for that,
/// in which any call beneath an answer leaves something: so each answer leaves there what it said itself, or nothing.</summary>
internal static class LastError
{
    /// <summary>Numbers of Windows' for what the answers say most.</summary>
    public const int InvalidWindow = 1400, InvalidMenu = 1401, ClipboardNotOpen = 1418, WrongHook = 1404, NoModule = 1428, AccessDenied = 5, WrongHookKind = 1426, TooLittleRoom = 122, WrongParameter = 87, NotWorking = 31;

    [ThreadStatic]
    private static int said;

    /// <summary>The last one said on this thread, by whichever function.</summary>
    [field: ThreadStatic]
    public static int Last { get; private set; }

    /// <summary>An answer begins, which has said nothing yet.</summary>
    public static void Begin() => said = 0;

    /// <summary>Says why the answer under way fails; what it gives back in saying so.</summary>
    public static int Is(int number)
    {
        (said, Last) = (number, number);
        return 0;
    }

    /// <summary>The answer ends: what it said is where .NET looks as the call comes back.</summary>
    public static void Leave() => Marshal.SetLastSystemError(said);
}
