using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Passenger.FormsWindows;

/// <summary>What a person's press on one of the program's windows does to the others on a Mac, held to what it does on Windows. Asked on the windows' thread alone.</summary>
internal static unsafe partial class MacFront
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

    /// <summary>Has a window over all others in every space of the person's, one in full screen too, that a press gives no keys.</summary>
    public static void Overlie(IPlatformHandle? window)
    {
        // Where the menu bar's own things stand; and in all spaces, still as they change, beside a window in full screen.
        const nint OfTheBar = 25, Everywhere = (1 << 0) | (1 << 4) | (1 << 8);
        if (OperatingSystem.IsMacOS() && window is { HandleDescriptor: "NSWindow" })
        {
            Give(window, may: false);
            Send(window.Handle, sel_registerName("setLevel:"), OfTheBar);
            Send(window.Handle, sel_registerName("setCollectionBehavior:"), Everywhere);
        }
    }

    /// <summary>Takes a window from the screen, which stays the program's as it is until it is put back (<see cref="PutOver"/>).</summary>
    public static void TakeAway(IPlatformHandle? window)
    {
        if (OperatingSystem.IsMacOS() && window is { HandleDescriptor: "NSWindow" })
        {
            Send(window.Handle, sel_registerName("orderOut:"), 0);
        }
    }

    /// <summary>What is done as a window is about to grow until it has the screen to itself, by its NSWindow.</summary>
    private static Action<nint>? grows;

    /// <summary>Has macOS say before a window grows into full screen, of which its state tells only once it is there, all it was on the way long said.</summary>
    public static void HearGrowing(Action<nint> does)
    {
        const string Hears = "windowGrows:";
        bool isHeard = grows is not null;
        grows = does;
        if (!OperatingSystem.IsMacOS() || isHeard)
        {
            return;
        }
        nint kind = objc_allocateClassPair(objc_getClass("NSObject"), "PassengerWindowWatch", 0);
        class_addMethod(kind, sel_registerName(Hears), (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnGrows, "v@:@");
        objc_registerClassPair(kind);
        nint name = CFStringCreateWithCString(0, "NSWindowWillEnterFullScreenNotification", Utf8);
        AddObserver(Number(objc_getClass("NSNotificationCenter"), sel_registerName("defaultCenter")), sel_registerName("addObserver:selector:name:object:"),
            Number(kind, sel_registerName("new")), sel_registerName(Hears), name, 0);
    }

    [UnmanagedCallersOnly]
    private static void OnGrows(nint watch, nint hears, nint told) => grows?.Invoke(Number(told, sel_registerName("object")));

    private const uint Utf8 = 0x08000100;

    [LibraryImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint CFStringCreateWithCString(nint by, string text, uint encoding);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint from, string name, nint more);

    [LibraryImport(Objc)]
    private static partial void objc_registerClassPair(nint kind);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint to, nint what, nint does, string types);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial void AddObserver(nint to, nint what, nint watch, nint hears, nint name, nint of);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint to, nint what, nint with);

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
