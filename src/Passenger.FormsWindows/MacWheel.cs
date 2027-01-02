using System.Runtime.InteropServices;

namespace Passenger.FormsWindows;

/// <summary>Whether a turn on a Mac is that of a wheel with steps, which Avalonia doesn't say: of the event macOS has the program take now, asked on the windows' thread.</summary>
internal static partial class MacWheel
{
    private const string Objc = "/usr/lib/libobjc.dylib";

    /// <summary>The lines macOS scrolls for one step of a wheel, up and to the left above zero; null for a trackpad, a mouse one strokes, or any other system.</summary>
    public static (double Down, double Across)? Lines()
    {
        const nint ScrollWheel = 22;
        if (!OperatingSystem.IsMacOS())
        {
            return null;
        }
        nint turned = objc_msgSend(objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication")), sel_registerName("currentEvent"));
        return turned == 0 || objc_msgSend(turned, sel_registerName("type")) != ScrollWheel || (byte)objc_msgSend(turned, sel_registerName("hasPreciseScrollingDeltas")) != 0
            ? null
            : (Number(turned, sel_registerName("scrollingDeltaY")), Number(turned, sel_registerName("scrollingDeltaX")));
    }

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial double Number(nint of, nint what);
}
