using System.Net;
using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Passenger.FormsWindows;

/// <summary>Hears from WebKit itself that a page can't be reached. WebKitGTK shows a page of its own then that says why, which Avalonia takes for one that is there, of no address; on a Mac
/// Avalonia says nothing at all (<see cref="MacFailures"/>). Here the reason is shown under the address that was asked for, and told as a failure.</summary>
internal static unsafe partial class PageFailures
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Glib = "libglib-2.0.so.0", Objects = "libgobject-2.0.so.0";

    /// <param name="told">By the address, on WebKit's thread, before the page that says it comes.</param>
    /// <param name="ends">On a Mac alone: the page that was there in part is all there will be of it.</param>
    /// <returns>What is to be done as the view goes.</returns>
    public static Action? Hear(IPlatformHandle? handle, Action<Uri> told, Action ends)
    {
        switch (handle)
        {
            case IGtkWebViewPlatformHandle gtk:
                (nint view, nint held) = (gtk.WebKitWebView, GCHandle.ToIntPtr(GCHandle.Alloc(told)));
                WebBridge.OnGtk(() => g_signal_connect_data(view, "load-failed", (nint)(delegate* unmanaged<nint, int, nint, Failure*, nint, int>)&OnFailed, held, (nint)(delegate* unmanaged<nint, nint, void>)&LetGo, 0));
                return null;
            case IAppleWKWebViewPlatformHandle apple:
                return MacFailures.Hear(apple.WKWebView, told, ends);
            default:
                return null;
        }
    }

    [UnmanagedCallersOnly]
    private static void LetGo(nint held, nint closure) => GCHandle.FromIntPtr(held).Free();

    /// <summary>GLib's GError.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Failure
    {
        public uint Of;
        public int Code;
        public nint Says;
    }

    [UnmanagedCallersOnly]
    private static int OnFailed(nint view, int when, nint address, Failure* failure, nint held)
    {
        const int Shown = 1, WebKits = 0, Canceled = 302, LeftByProgram = 102, ShownElsewhere = 204;
        string to = Marshal.PtrToStringUTF8(address) ?? string.Empty;
        bool isStopped = failure->Code is Canceled or LeftByProgram or ShownElsewhere && Marshal.PtrToStringUTF8(g_quark_to_string(failure->Of)) is { } of && of.StartsWith("WebKit", StringComparison.Ordinal);
        if (isStopped || !Uri.TryCreate(to, UriKind.Absolute, out Uri? read))
        {
            return WebKits;
        }
        ((Action<Uri>)GCHandle.FromIntPtr(held).Target!)(read);
        webkit_web_view_load_alternate_html(view, $"<!doctype html><title>{WebUtility.HtmlEncode(read.Host)}</title><p>{WebUtility.HtmlEncode(Marshal.PtrToStringUTF8(failure->Says))}", to, to);
        return Shown;
    }

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint g_signal_connect_data(nint of, string name, nint does, nint held, nint letsGo, int how);

    [LibraryImport(Glib)]
    private static partial nint g_quark_to_string(uint quark);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_web_view_load_alternate_html(nint view, string html, string address, string basis);
}
