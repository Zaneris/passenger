using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Passenger.FormsWindows;

/// <summary>Hears from WebKit itself that a page that is there has another title, as its own script gives it one: nothing in the page is asked, or finds that anybody listens.</summary>
internal static unsafe partial class PageTitles
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Objects = "libgobject-2.0.so.0", Objc = "/usr/lib/libobjc.dylib", Hears = "observeValueForKeyPath:ofObject:change:context:";

    /// <summary>A Mac's views by what each has to tell, and what watches them, one for all.</summary>
    private static readonly Dictionary<nint, Action<string>> Heard = [];

    private static readonly Lazy<nint> Watch = new(() =>
    {
        nint kind = objc_allocateClassPair(objc_getClass("NSObject"), "PassengerPageTitles", 0);
        class_addMethod(kind, sel_registerName(Hears), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, void>)&OnMacs, "v@:@@@^v");
        objc_registerClassPair(kind);
        return objc_msgSend(kind, sel_registerName("new"));
    });

    /// <param name="told">The title, on WebKit's thread.</param>
    /// <returns>What is to be done as the view goes.</returns>
    public static Action? Hear(IPlatformHandle? handle, Action<string> told)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                (nint view, nint held) = (gtk.WebKitWebView, GCHandle.ToIntPtr(GCHandle.Alloc(told)));
                WebBridge.OnGtk(() => g_signal_connect_data(view, "notify::title", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnGtks, held, (nint)(delegate* unmanaged<nint, nint, void>)&LetGo, 0));
                return null;
            case IAppleWKWebViewPlatformHandle apple:
                nint shown = apple.WKWebView, title = Words("title");
                Heard[shown] = told;
                Observe(shown, sel_registerName("addObserver:forKeyPath:options:context:"), Watch.Value, title, 0, 0);
                objc_msgSend(title, sel_registerName("release"));
                // Kept until it is let go of, as its page would end while it is still watched.
                objc_msgSend(shown, sel_registerName("retain"));
                return () =>
                {
                    nint what = Words("title");
                    Heard.Remove(shown);
                    objc_msgSend(shown, sel_registerName("removeObserver:forKeyPath:"), Watch.Value, what);
                    objc_msgSend(what, sel_registerName("release"));
                    objc_msgSend(shown, sel_registerName("release"));
                };
            default:
                return null;
        }
    }

    /// <summary>While a page is on its way its title comes with it, and is told of then.</summary>
    [UnmanagedCallersOnly]
    private static void OnGtks(nint view, nint what, nint held)
    {
        if (webkit_web_view_is_loading(view) == 0)
        {
            ((Action<string>)GCHandle.FromIntPtr(held).Target!)(Marshal.PtrToStringUTF8(webkit_web_view_get_title(view)) ?? string.Empty);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnMacs(nint self, nint what, nint path, nint view, nint change, nint context)
    {
        if (Heard.TryGetValue(view, out Action<string>? told) && (objc_msgSend(view, sel_registerName("isLoading")) & byte.MaxValue) == 0)
        {
            told(Marshal.PtrToStringUTF8(objc_msgSend(objc_msgSend(view, sel_registerName("title")), sel_registerName("UTF8String"))) ?? string.Empty);
        }
    }

    [UnmanagedCallersOnly]
    private static void LetGo(nint held, nint closure) => GCHandle.FromIntPtr(held).Free();

    private static nint Words(string text) => objc_msgSend(objc_msgSend(objc_getClass("NSString"), sel_registerName("alloc")), sel_registerName("initWithUTF8String:"), text);

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint g_signal_connect_data(nint of, string name, nint does, nint held, nint letsGo, int how);

    [LibraryImport(Gtk)]
    private static partial int webkit_web_view_is_loading(nint view);

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_view_get_title(nint view);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint from, string name, nint more);

    [LibraryImport(Objc)]
    private static partial void objc_registerClassPair(nint kind);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint to, nint what, nint does, string types);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint first, nint second);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_msgSend(nint to, nint what, string with);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial void Observe(nint to, nint what, nint watch, nint path, nuint options, nint context);
}
