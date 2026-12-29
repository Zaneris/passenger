using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Passenger.FormsWindows;

/// <summary>What a person's press on one of the program's windows does to the others on a Mac, held to what it does on Windows. Asked on the windows' thread alone.</summary>
internal static partial class MacFront
{
    private const string Objc = "/usr/lib/libobjc.dylib", MayHave = "setCanBecomeKeyWindow:";

    /// <summary>Whether a press gives a window the keys: none to a form that waits for its dialog, which would lose them for a moment. By the word Avalonia's own windows are asked
    /// for, which macOS asks before it gives one the keys.</summary>
    public static void Give(IPlatformHandle? window, bool may)
    {
        if (OperatingSystem.IsMacOS() && window is { HandleDescriptor: "NSWindow" } && Asked(window.Handle, sel_registerName("respondsToSelector:"), sel_registerName(MayHave)) != 0)
        {
            Tell(window.Handle, sel_registerName(MayHave), may ? (byte)1 : (byte)0);
        }
    }

    /// <summary>Puts a window that another owns right over that one, the keys where they are.</summary>
    public static void PutOver(IPlatformHandle? owned, IPlatformHandle? owner)
    {
        const nint Above = 1;
        if (OperatingSystem.IsMacOS() && owned is { HandleDescriptor: "NSWindow" } && owner is { HandleDescriptor: "NSWindow" })
        {
            Order(owned.Handle, sel_registerName("orderWindow:relativeTo:"), Above, Number(owner.Handle, sel_registerName("windowNumber")));
        }
    }

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial byte Asked(nint to, nint what, nint with);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial nint Number(nint to, nint what);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial void Order(nint to, nint what, nint how, nint than);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial void Tell(nint to, nint what, byte with);
}
