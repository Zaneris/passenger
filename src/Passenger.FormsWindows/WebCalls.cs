using System.Runtime.InteropServices;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Passenger.FormsWindows;

/// <summary>Hears what a page asks by its dialog for a text (prompt) before the web view shows one: a page waits for its answer, so it is how one calls the program. It goes
/// from the web view to the program by the system's own way, over no network, and no rule a page has for what it may load concerns it.</summary>
internal static unsafe partial class WebCalls
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Objects = "libgobject-2.0.so.0", Objc = "/usr/lib/libobjc.dylib";

    /// <param name="heard">What to answer a text with, once it is there; null for a dialog of the page's own.</param>
    /// <returns>What is to be done as the view goes.</returns>
    public static Action? Hear(IPlatformHandle? handle, Func<string, Task<string>?> heard)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                nint view = gtk.WebKitWebView, held = GCHandle.ToIntPtr(GCHandle.Alloc(heard));
                WebBridge.OnGtk(() => g_signal_connect_data(view, "script-dialog", (nint)(delegate* unmanaged<nint, nint, nint, int>)&OnDialog, held, (nint)(delegate* unmanaged<nint, nint, void>)&LetGo, 0));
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

    /// <summary>On GTK's thread: whether the dialog is answered here. The page's scripts wait until it is closed.</summary>
    [UnmanagedCallersOnly]
    private static int OnDialog(nint view, nint dialog, nint held)
    {
        const int ForText = 2;
        if (webkit_script_dialog_get_dialog_type(dialog) != ForText || Marshal.PtrToStringUTF8(webkit_script_dialog_get_message(dialog)) is not { } asked
            || ((Func<string, Task<string>?>)GCHandle.FromIntPtr(held).Target!)(asked) is not { } answer)
        {
            return 0;
        }
        webkit_script_dialog_ref(dialog);
        answer.GetAwaiter().OnCompleted(() => WebBridge.OnGtk(() =>
        {
            webkit_script_dialog_prompt_set_text(dialog, answer.IsCompletedSuccessfully ? answer.Result : string.Empty);
            webkit_script_dialog_close(dialog);
            webkit_script_dialog_unref(dialog);
        }));
        return 1;
    }

    /// <summary>Who is told of a Mac's web view's texts, on the main thread alone.</summary>
    private static readonly Dictionary<nint, Func<string, Task<string>?>> Heard = [];

    /// <summary>The one object every web view asks, which a view itself doesn't keep.</summary>
    private static readonly Lazy<nint> Dialogs = new(() =>
    {
        const string ForText = "webView:runJavaScriptTextInputPanelWithPrompt:defaultText:initiatedByFrame:completionHandler:";
        nint made = objc_allocateClassPair(objc_getClass("NSObject"), "PassengerPageDialogs", 0);
        class_addMethod(made, sel_registerName(ForText), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, nint, nint, void>)&OnText, "v@:@@@@@?");
        objc_registerClassPair(made);
        return objc_msgSend(objc_msgSend(made, sel_registerName("alloc")), sel_registerName("init"));
    });

    /// <summary>A text asked for on a Mac. Nothing is answered to a page's own, as where nobody listens.</summary>
    [UnmanagedCallersOnly]
    private static void OnText(nint self, nint what, nint view, nint text, nint given, nint frame, nint answers)
    {
        if (Marshal.PtrToStringUTF8(objc_msgSend(text, sel_registerName("UTF8String"))) is not { } asked || !Heard.TryGetValue(view, out Func<string, Task<string>?>? heard) || heard(asked) is not { } answer)
        {
            Give(answers, null);
            return;
        }
        // A block lies on the stack of who gives it until it is copied.
        nint kept = objc_msgSend(answers, sel_registerName("copy"));
        answer.GetAwaiter().OnCompleted(() => Dispatcher.UIThread.Post(() =>
        {
            Give(kept, answer.IsCompletedSuccessfully ? answer.Result : string.Empty);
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
    private static partial int webkit_script_dialog_get_dialog_type(nint dialog);

    [LibraryImport(Gtk)]
    private static partial nint webkit_script_dialog_get_message(nint dialog);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_script_dialog_prompt_set_text(nint dialog, string text);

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
