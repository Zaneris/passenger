using System.Runtime.InteropServices;
using Avalonia.Platform;
using Avalonia.Threading;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Hears a page's dialogs before the web view shows any. What it says to the person and asks them (alert, confirm) comes up in the program's own box, as on Windows; a Mac's
/// web view shows none at all. By the one for a text (prompt), whose answer a page waits for, it calls the program: that goes the system's own way, over no network, and no rule a
/// page has for what it may load concerns it.</summary>
internal static unsafe partial class WebCalls
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Objects = "libgobject-2.0.so.0", Objc = "/usr/lib/libobjc.dylib";

    /// <returns>What is to be done as the view goes.</returns>
    public static Action? Hear(IPlatformHandle? handle, IPageHeard heard)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                nint view = gtk.WebKitWebView, held = GCHandle.ToIntPtr(GCHandle.Alloc(new GtkPage(heard)));
                WebBridge.OnGtk(() =>
                {
                    g_signal_connect_data(view, "load-changed", (nint)(delegate* unmanaged<nint, int, nint, void>)&OnLoad, held, 0, 0);
                    g_signal_connect_data(view, "script-dialog", (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnDialog, held, (nint)(delegate* unmanaged<nint, nint, void>)&LetGo, 0);
                });
                return null;
            case IAppleWKWebViewPlatformHandle apple:
                nint page = apple.WKWebView;
                Heard[page] = heard;
                objc_msgSend(page, sel_registerName("setUIDelegate:"), Dialogs.Value);
                return () => Heard.Remove(page);
            default:
                return null;
        }
    }

    [UnmanagedCallersOnly]
    private static void LetGo(nint held, nint closure) => GCHandle.FromIntPtr(held).Free();

    /// <summary>Who hears a page of GTK's, and where that page is: on its way to another, the view has the other's address already, while the page that is there still speaks.</summary>
    private sealed class GtkPage(IPageHeard heard)
    {
        private const int Starts = 0, IsThere = 2, Ends = 3;

        /// <summary>The address the page that is there came by.</summary>
        private Uri? came;
        private bool isLeaving;

        public IPageHeard Heard { get; } = heard;

        /// <summary>A load goes on (WebKitLoadEvent).</summary>
        public void Went(nint view, int to)
        {
            isLeaving = to == Starts || (isLeaving && to is not (IsThere or Ends));
            came = to == IsThere ? AddressOf(view) : came;
        }

        /// <summary>The page that is there, at the place of its own it is at by now: of another origin none ever is without a load. Whether a frame in it asks is told by nothing.</summary>
        public PageSpeaker AskerOf(nint view) => new(came is null ? null : PageSpeaker.At(PageSpeaker.OriginOf(came), isLeaving ? null : AddressOf(view)) ?? came, IsFrame: null);

        private static Uri? AddressOf(nint view) => Uri.TryCreate(Marshal.PtrToStringUTF8(webkit_web_view_get_uri(view)), UriKind.Absolute, out Uri? address) ? address : null;
    }

    [UnmanagedCallersOnly]
    private static void OnLoad(nint view, int stands, nint held) => ((GtkPage)GCHandle.FromIntPtr(held).Target!).Went(view, stands);

    /// <summary>On GTK's thread: whether the dialog is answered here. The page's scripts wait until it is closed.</summary>
    [UnmanagedCallersOnly]
    private static int OnDialog(nint view, nint dialog, nint held)
    {
        const int Says = 0, Asks = 1, ForText = 2;
        GtkPage page = (GtkPage)GCHandle.FromIntPtr(held).Target!;
        IPageHeard heard = page.Heard;
        PageSpeaker by = page.AskerOf(view);
        string text = Marshal.PtrToStringUTF8(webkit_script_dialog_get_message(dialog)) ?? string.Empty;
        switch (webkit_script_dialog_get_dialog_type(dialog))
        {
            case var kind and (Says or Asks):
                Task<bool> agrees = heard.Says(text, asks: kind == Asks, by);
                Close(agrees, () =>
                {
                    if (kind == Asks)
                    {
                        webkit_script_dialog_confirm_set_confirmed(dialog, agrees.IsCompletedSuccessfully && agrees.Result ? 1 : 0);
                    }
                });
                return 1;
            case ForText when heard.Asked(text, by) is { } answer:
                Close(answer, () => webkit_script_dialog_prompt_set_text(dialog, answer.IsCompletedSuccessfully ? answer.Result : string.Empty));
                return 1;
            default:
                return 0;
        }

        void Close(Task answered, Action gives)
        {
            webkit_script_dialog_ref(dialog);
            answered.GetAwaiter().OnCompleted(() => WebBridge.OnGtk(() =>
            {
                gives();
                webkit_script_dialog_close(dialog);
                webkit_script_dialog_unref(dialog);
            }));
        }
    }

    /// <summary>Who is told of a Mac's web view's dialogs, on the main thread alone.</summary>
    private static readonly Dictionary<nint, IPageHeard> Heard = [];

    /// <summary>The one object every web view asks, which a view itself doesn't keep.</summary>
    private static readonly Lazy<nint> Dialogs = new(() =>
    {
        const string ForText = "webView:runJavaScriptTextInputPanelWithPrompt:defaultText:initiatedByFrame:completionHandler:", Says = "webView:runJavaScriptAlertPanelWithMessage:initiatedByFrame:completionHandler:",
            Asks = "webView:runJavaScriptConfirmPanelWithMessage:initiatedByFrame:completionHandler:", Types = "v@:@@@@?";
        nint made = objc_allocateClassPair(objc_getClass("NSObject"), "PassengerPageDialogs", 0);
        class_addMethod(made, sel_registerName(ForText), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint, void>)&OnText, "v@:@@@@@?");
        class_addMethod(made, sel_registerName(Says), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, void>)&OnSays, Types);
        class_addMethod(made, sel_registerName(Asks), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, void>)&OnAsks, Types);
        objc_registerClassPair(made);
        return objc_msgSend(objc_msgSend(made, sel_registerName("alloc")), sel_registerName("init"));
    });

    /// <summary>A text asked for on a Mac. Nothing is answered to a page's own, as where nobody listens.</summary>
    [UnmanagedCallersOnly]
    private static void OnText(nint self, nint what, nint view, nint text, nint given, nint frame, nint answers)
    {
        if (!Heard.TryGetValue(view, out IPageHeard? heard) || heard.Asked(TextOf(text), AskerOf(view, frame)) is not { } answer)
        {
            Give(answers, null);
            return;
        }
        Later(answer, answers, block => Give(block, answer.IsCompletedSuccessfully ? answer.Result : string.Empty));
    }

    [UnmanagedCallersOnly]
    private static void OnSays(nint self, nint what, nint view, nint text, nint frame, nint done)
    {
        if (!Heard.TryGetValue(view, out IPageHeard? heard))
        {
            Done(done);
            return;
        }
        Later(heard.Says(TextOf(text), asks: false, AskerOf(view, frame)), done, Done);

        static void Done(nint block) => ((delegate* unmanaged<nint, void>)((nint*)block)[2])(block);
    }

    [UnmanagedCallersOnly]
    private static void OnAsks(nint self, nint what, nint view, nint text, nint frame, nint done)
    {
        if (!Heard.TryGetValue(view, out IPageHeard? heard))
        {
            Agree(done, false);
            return;
        }
        Task<bool> agrees = heard.Says(TextOf(text), asks: true, AskerOf(view, frame));
        Later(agrees, done, block => Agree(block, agrees.IsCompletedSuccessfully && agrees.Result));

        static void Agree(nint block, bool does) => ((delegate* unmanaged<nint, byte, void>)((nint*)block)[2])(block, does ? (byte)1 : (byte)0);
    }

    /// <summary>Who asks on a Mac (WKFrameInfo): the view's address is the page's only where it is of the origin that asks, as it is the next page's already while that is on its way.</summary>
    private static PageSpeaker AskerOf(nint view, nint frame)
    {
        bool isFrame = (byte)Of(frame, "isMainFrame") == 0;
        nint origin = Of(frame, "securityOrigin");
        string scheme = TextOf(Of(origin, "protocol")), host = TextOf(Of(origin, "host"));
        long port = Of(origin, "port");
        Uri? of = scheme.Length == 0 ? null : Uri.TryCreate($"{scheme}://{host}{(port == 0 ? string.Empty : $":{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}")}/", UriKind.Absolute, out Uri? read) ? read : null;
        return scheme.Length > 0 && of is null ? new PageSpeaker(null, isFrame)
            : new PageSpeaker(PageSpeaker.At(of, isFrame ? null : AddressOf(Of(view, "URL")), AddressOf(Of(Of(frame, "request"), "URL"))), isFrame);

        static nint Of(nint held, string what) => held == 0 ? 0 : objc_msgSend(held, sel_registerName(what));

        static Uri? AddressOf(nint url) => url != 0 && Uri.TryCreate(TextOf(Of(url, "absoluteString")), UriKind.Absolute, out Uri? address) ? address : null;
    }

    private static string TextOf(nint text) => Marshal.PtrToStringUTF8(objc_msgSend(text, sel_registerName("UTF8String"))) ?? string.Empty;

    /// <summary>Calls a block once something is answered, on the main thread. It lies on the stack of who gives it until it is copied.</summary>
    private static void Later(Task answered, nint block, Action<nint> calls)
    {
        nint kept = objc_msgSend(block, sel_registerName("copy"));
        answered.GetAwaiter().OnCompleted(() => Dispatcher.UIThread.Post(() =>
        {
            calls(kept);
            objc_msgSend(kept, sel_registerName("release"));
        }, DispatcherPriority.Send));
    }

    /// <summary>Calls a block that takes a text: what it runs stands third in it, after its class and its flags.</summary>
    private static void Give(nint block, string? text)
    {
        nint words = text is null ? 0 : objc_msgSend(objc_msgSend(objc_getClass("NSString"), sel_registerName("alloc")), sel_registerName("initWithUTF8String:"), text);
        ((delegate* unmanaged<nint, nint, void>)((nint*)block)[2])(block, words);
        if (words != 0)
        {
            objc_msgSend(words, sel_registerName("release"));
        }
    }

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint g_signal_connect_data(nint of, string name, nint does, nint held, nint letsGo, int how);

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_view_get_uri(nint view);

    [LibraryImport(Gtk)]
    private static partial int webkit_script_dialog_get_dialog_type(nint dialog);

    [LibraryImport(Gtk)]
    private static partial nint webkit_script_dialog_get_message(nint dialog);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_script_dialog_prompt_set_text(nint dialog, string text);

    [LibraryImport(Gtk)]
    private static partial void webkit_script_dialog_confirm_set_confirmed(nint dialog, int does);

    [LibraryImport(Gtk)]
    private static partial nint webkit_script_dialog_ref(nint dialog);

    [LibraryImport(Gtk)]
    private static partial void webkit_script_dialog_unref(nint dialog);

    [LibraryImport(Gtk)]
    private static partial void webkit_script_dialog_close(nint dialog);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_allocateClassPair(nint from, string name, nint more);

    [LibraryImport(Objc)]
    private static partial void objc_registerClassPair(nint made);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint to, nint what, nint does, string types);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_msgSend(nint to, nint what, string with);
}
