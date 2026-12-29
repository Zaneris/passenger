using System.Net;
using System.Runtime.InteropServices;

namespace Passenger.FormsWindows;

/// <summary>The same on a Mac, where WebKit tells who follows a page's way (WKNavigationDelegate) and shows nothing itself: Avalonia's hears of a page that came and of none that failed, so it is
/// taught to. For the main thread.</summary>
internal static unsafe partial class MacFailures
{
    private const string Objc = "/usr/lib/libobjc.dylib", BeforeIt = "webView:didFailProvisionalNavigation:withError:", InIt = "webView:didFailNavigation:withError:";

    private static readonly Dictionary<nint, (Action<Uri> Told, Action Ends)> Heard = [];

    /// <param name="told">By the address, before the page that says it comes.</param>
    /// <param name="ends">The page that was there in part is all there will be of it.</param>
    /// <returns>What is to be done as the view goes.</returns>
    public static Action Hear(nint view, Action<Uri> told, Action ends)
    {
        Heard[view] = (told, ends);
        nint follows = Send(view, "navigationDelegate"), kind = object_getClass(follows);
        // One that is there already stays as it is.
        class_addMethod(kind, sel_registerName(BeforeIt), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&OnFailedBefore, "v@:@@@");
        class_addMethod(kind, sel_registerName(InIt), (nint)(delegate* unmanaged<nint, nint, nint, nint, nint, void>)&OnFailedIn, "v@:@@@");
        // WebKit asks what one can hear as it is given it, and never again.
        objc_msgSend(view, sel_registerName("setNavigationDelegate:"), 0);
        objc_msgSend(view, sel_registerName("setNavigationDelegate:"), follows);
        return () => Heard.Remove(view);
    }

    [UnmanagedCallersOnly]
    private static void OnFailedBefore(nint self, nint what, nint view, nint way, nint failure)
    {
        if (Lost(failure) is { } address && Heard.TryGetValue(view, out (Action<Uri> Told, Action Ends) heard))
        {
            heard.Told(address);
            nint html = Words($"<!doctype html><title>{WebUtility.HtmlEncode(address.Host)}</title><p>{WebUtility.HtmlEncode(TextOf(Send(failure, "localizedDescription")))}"), text = Words(address.AbsoluteUri);
            objc_msgSend(view, sel_registerName("loadHTMLString:baseURL:"), html, objc_msgSend(objc_getClass("NSURL"), sel_registerName("URLWithString:"), text));
            Send(text, "release");
            Send(html, "release");
        }
    }

    [UnmanagedCallersOnly]
    private static void OnFailedIn(nint self, nint what, nint view, nint way, nint failure)
    {
        if (Lost(failure) is { } address && Heard.TryGetValue(view, out (Action<Uri> Told, Action Ends) heard))
        {
            heard.Told(address);
            heard.Ends();
        }
    }

    /// <summary>The address that couldn't be reached; null for one that was given up, by the program or for another.</summary>
    private static Uri? Lost(nint failure)
    {
        const int Canceled = -999, LeftByProgram = 102, ShownElsewhere = 204;
        nint name = Words("NSErrorFailingURLKey"), address = objc_msgSend(Send(failure, "userInfo"), sel_registerName("objectForKey:"), name);
        Send(name, "release");
        return Send(failure, "code") is Canceled or LeftByProgram or ShownElsewhere || address == 0 || !Uri.TryCreate(TextOf(Send(address, "absoluteString")), UriKind.Absolute, out Uri? read) ? null : read;
    }

    private static string TextOf(nint text) => Marshal.PtrToStringUTF8(Send(text, "UTF8String")) ?? string.Empty;

    private static nint Words(string text) => objc_msgSend(Send(objc_getClass("NSString"), "alloc"), sel_registerName("initWithUTF8String:"), text);

    private static nint Send(nint to, string what) => objc_msgSend(to, sel_registerName(what));

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(Objc)]
    private static partial nint object_getClass(nint of);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial byte class_addMethod(nint to, nint what, nint does, string types);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint with);

    [LibraryImport(Objc, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_msgSend(nint to, nint what, string with);

    [LibraryImport(Objc)]
    private static partial nint objc_msgSend(nint to, nint what, nint first, nint second);
}
