using System.Runtime.InteropServices;
using Avalonia.Platform;
using Passenger.App;

namespace Passenger.FormsWindows;

/// <summary>Takes out of a web view what Avalonia puts in every page for a program to be called by, a message handler and a function (invokeCSharpAction): on Windows a page
/// calls a program by window.external alone, and only where the program gave it an object.</summary>
internal static unsafe partial class WebBridge
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Objc = "/usr/lib/libobjc.dylib", Handler = "postAvWebViewMessage";

    /// <summary>Before the first page, on the windows' thread.</summary>
    public static void TakeOut(IPlatformHandle? handle)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                nint view = gtk.WebKitWebView;
                OnGtk(() =>
                {
                    nint scripts = webkit_web_view_get_user_content_manager(view);
                    webkit_user_content_manager_remove_all_scripts(scripts);
                    webkit_user_content_manager_unregister_script_message_handler(scripts, Handler);
                });
                break;
            case IAppleWKWebViewPlatformHandle apple:
                nint controller = Send(Send(apple.WKWebView, "configuration"), "userContentController"), name = objc_msgSend(Send(objc_getClass("NSString"), "alloc"), sel_registerName("initWithUTF8String:"), Handler);
                Send(controller, "removeAllUserScripts");
                objc_msgSend(controller, sel_registerName("removeScriptMessageHandlerForName:"), name);
                Send(name, "release");
                break;
        }
    }

    /// <summary>Gives every page from the next on scripts that run in turn before any of its own, in the page itself and none of its frames, in place of those before. They are
    /// the only ones a view has.</summary>
    public static void Begin(IPlatformHandle? handle, IReadOnlyList<string> scripts)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                nint view = gtk.WebKitWebView;
                OnGtk(() =>
                {
                    const int PageAlone = 1, AtStart = 0;
                    nint manager = webkit_web_view_get_user_content_manager(view);
                    webkit_user_content_manager_remove_all_scripts(manager);
                    foreach (string script in scripts)
                    {
                        nint given = webkit_user_script_new(script, PageAlone, AtStart, 0, 0);
                        webkit_user_content_manager_add_script(manager, given);
                        webkit_user_script_unref(given);
                    }
                });
                break;
            case IAppleWKWebViewPlatformHandle apple:
                nint controller = Send(Send(apple.WKWebView, "configuration"), "userContentController");
                Send(controller, "removeAllUserScripts");
                foreach (string script in scripts)
                {
                    nint text = objc_msgSend(Send(objc_getClass("NSString"), "alloc"), sel_registerName("initWithUTF8String:"), script);
                    nint given = objc_msgSend(Send(objc_getClass("WKUserScript"), "alloc"), sel_registerName("initWithSource:injectionTime:forMainFrameOnly:"), text, 0, 1);
                    objc_msgSend(controller, sel_registerName("addUserScript:"), given);
                    Send(given, "release");
                    Send(text, "release");
                }
                break;
        }
    }

    public static void Zoom(IPlatformHandle handle, double factor)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                nint view = gtk.WebKitWebView;
                OnGtk(() => webkit_web_view_set_zoom_level(view, factor));
                break;
            case IAppleWKWebViewPlatformHandle apple:
                Send(apple.WKWebView, sel_registerName("setPageZoom:"), factor);
                break;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private record struct Allocation(int X, int Y, int Width, int Height);

    /// <summary>Gives a page of GTK's its size, which it gets from its window alone, and none while that isn't shown; another's has the one of its control.</summary>
    public static void Measure(IPlatformHandle handle, int width, int height)
    {
        if (handle is IGtkWebViewPlatformHandle gtk)
        {
            nint view = gtk.WebKitWebView;
            OnGtk(() =>
            {
                Allocation all = new(0, 0, width, height);
                gtk_widget_size_allocate(view, in all);
            });
        }
    }

    public const int Back = -1, Forward = 1;

    /// <summary>Goes a page of GTK's back or forward, if it can; false for another's. Avalonia asks first whether it can (<see cref="StepsAsync"/>).</summary>
    public static bool Step(IPlatformHandle? handle, int by)
    {
        if (handle is not IGtkWebViewPlatformHandle gtk)
        {
            return false;
        }
        nint view = gtk.WebKitWebView;
        OnGtk(() =>
        {
            if (by == Back)
            {
                webkit_web_view_go_back(view);
            }
            else
            {
                webkit_web_view_go_forward(view);
            }
        });
        return true;
    }

    /// <summary>Whether a page of GTK's can go back and forward; null for another's. Avalonia's own answer (CanGoBack, CanGoForward) waits for GTK's thread, which waits for this one where
    /// a page asks at that moment whether it may start: neither goes on then, and the program's windows stand still for good.</summary>
    public static Task<(bool Back, bool Forward)?> StepsAsync(IPlatformHandle? handle)
    {
        if (handle is not IGtkWebViewPlatformHandle gtk)
        {
            return Task.FromResult<(bool, bool)?>(null);
        }
        nint view = gtk.WebKitWebView;
        TaskCompletionSource<(bool, bool)?> told = new(TaskCreationOptions.RunContinuationsAsynchronously);
        OnGtk(() => told.SetResult((webkit_web_view_can_go_back(view) != 0, webkit_web_view_can_go_forward(view) != 0)));
        return told.Task;
    }

    /// <summary>Runs something on GTK's own thread (<see cref="GtkThread"/>).</summary>
    internal static void OnGtk(Action does) => GtkThread.Run(does, failed => Win32.Failures.Of("a web page's scripts", failed));

    private static nint Send(nint to, string what) => objc_msgSend(to, sel_registerName(what));

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_view_get_user_content_manager(nint view);

    [LibraryImport(Gtk)]
    private static partial void webkit_user_content_manager_remove_all_scripts(nint scripts);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_user_content_manager_unregister_script_message_handler(nint scripts, string name);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint webkit_user_script_new(string source, int frames, int when, nint allowed, nint blocked);

    [LibraryImport(Gtk)]
    private static partial void webkit_user_content_manager_add_script(nint scripts, nint script);

    [LibraryImport(Gtk)]
    private static partial void webkit_user_script_unref(nint script);

    [LibraryImport("libgtk-3.so.0")]
    private static partial void gtk_widget_size_allocate(nint widget, in Allocation all);

    [LibraryImport(Gtk)]
    private static partial void webkit_web_view_go_back(nint view);

    [LibraryImport(Gtk)]
    private static partial void webkit_web_view_go_forward(nint view);

    [LibraryImport(Gtk)]
    private static partial int webkit_web_view_can_go_back(nint view);

    [LibraryImport(Gtk)]
    private static partial int webkit_web_view_can_go_forward(nint view);

    [LibraryImport(Gtk)]
    private static partial void webkit_web_view_set_zoom_level(nint view, double factor);

    [LibraryImport(Objc, EntryPoint = "objc_msgSend")]
    private static partial void Send(nint to, nint what, double with);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_msgSend(nint to, nint what, string with);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint source, nint when, byte mainAlone);
}
