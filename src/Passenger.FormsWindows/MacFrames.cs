using System.Runtime.InteropServices;

namespace Passenger.FormsWindows;

/// <summary>Whether what a Mac's web view asks about is a page or a frame in one: WebKit says so to who follows a page's way, and Avalonia, which is that, passes the address on alone. For the
/// main thread.</summary>
internal static unsafe partial class MacFrames
{
    private const string Objc = "/usr/lib/libobjc.dylib", Decides = "webView:decidePolicyForNavigationAction:decisionHandler:";

    private static nint before;

    /// <summary>Of the page that is asked about right now.</summary>
    public static bool IsFrame { get; private set; }

    /// <summary>Once for all web views, as one kind of object follows each.</summary>
    public static void Hear(nint view)
    {
        if (before == 0 && class_getInstanceMethod(object_getClass(objc_msgSend(view, sel_registerName("navigationDelegate"))), sel_registerName(Decides)) is var method and not 0)
        {
            before = method_setImplementation(method, (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&OnDecide);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnDecide(nint self, nint what, nint view, nint action, nint answers)
    {
        nint frame = objc_msgSend(action, sel_registerName("targetFrame"));
        IsFrame = frame != 0 && (objc_msgSend(frame, sel_registerName("isMainFrame")) & 1) == 0;
        ((delegate* unmanaged<nint, nint, nint, nint, nint, void>)before)(self, what, view, action, answers);
        IsFrame = false;
    }

    [LibraryImport(Objc)]
    private static partial nint object_getClass(nint of);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint class_getInstanceMethod(nint of, nint what);

    [LibraryImport(Objc)]
    private static partial nint method_setImplementation(nint method, nint does);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);
}
