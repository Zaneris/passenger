using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Passenger.Core;

/// <summary>A window's longs (its style, its extended style, a top level's owner), read and written in a process of either
/// bitness: a 64-bit process's user32 has GetWindowLongPtrW and SetWindowLongPtrW, a 32-bit one's only GetWindowLongW and
/// SetWindowLongW, a pointer wide there. Linked into what loads into a 32-bit program (Windows Forms' designer and its
/// inspector). <see cref="Set"/> says why Windows refused through <see cref="Marshal.GetLastPInvokeError"/>.</summary>
[SupportedOSPlatform("windows")]
public static partial class WindowLongs
{
    /// <summary>GWL_STYLE, GWL_EXSTYLE and GWLP_HWNDPARENT, a top-level window's owner.</summary>
    public const int Style = -16;
    public const int ExtendedStyle = -20;
    public const int Owner = -8;

    /// <summary>A window's long at <paramref name="index"/>; 0 for a window gone.</summary>
    public static nint Get(nint window, int index) => Environment.Is64BitProcess ? GetWindowLongPtr(window, index) : GetWindowLong(window, index);

    /// <summary>A window's long at <paramref name="index"/> set to <paramref name="value"/>, answering what it was: 0 with
    /// the last P/Invoke error set where Windows refused.</summary>
    public static nint Set(nint window, int index, nint value) =>
        Environment.Is64BitProcess ? SetWindowLongPtr(window, index, value) : SetWindowLong(window, index, (int)value);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static partial int GetWindowLong(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static partial int SetWindowLong(nint window, int index, int value);
}
