using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Platform;

namespace Passenger.App;

/// <summary>Hears from WebKitGTK itself where a page is about to go, and answers once the program has. Avalonia hears it too and has
/// GTK's thread wait for the windows' then, which waits for GTK's as a web view is made: with both under way the program's windows
/// stand still for good (AvaloniaUI/Avalonia.Controls.WebView#117, mended after 12.1.2). It waits only for those who ask it
/// (NavigationStarted, NewWindowRequested), so on Linux nobody does. Shared with Passenger.FormsWindows.</summary>
internal static unsafe partial class PagePolicy
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Objects = "libgobject-2.0.so.0", Scripts = "libjavascriptcoregtk-4.1.so.0";

    /// <summary>Whether a page may go somewhere, answered whenever that is known and never waited for; of a window of its own that a page
    /// asks for, it is only told. Last whether it is a frame in the page.</summary>
    public delegate void Asks(Uri to, bool isNew, bool isFrame, Action<bool> answers);

    /// <summary>Whom a page's decisions are asked, and who is told of a library that lacks what this calls.</summary>
    private sealed record Asked(Asks May, Func<Uri, bool> IsSent, Action<Exception> Failed, string? Before);

    /// <param name="may">Asked on GTK's thread.</param>
    /// <param name="isSent">Whether the program itself sent the page there, or doesn't care whether it is a frame that goes: asking the page that takes a while.</param>
    /// <param name="before">What the program writes before an address it answers for itself, as a frame of its page's then names it; null for one
    /// that lets its page go nowhere but where it may, and so not to an address that can't be read and asked about either.</param>
    public static void Hear(IPlatformHandle? handle, Asks may, Func<Uri, bool> isSent, Action<Exception> failed, string? before)
    {
        if (handle is IGtkWebViewPlatformHandle gtk)
        {
            (nint view, nint held) = (gtk.WebKitWebView, GCHandle.ToIntPtr(GCHandle.Alloc(new Asked(may, isSent, failed, before))));
            GtkThread.Run(() => g_signal_connect_data(view, "decide-policy", (nint)(delegate* unmanaged<nint, nint, int, nint, int>)&OnDecide, held, (nint)(delegate* unmanaged<nint, nint, void>)&LetGo, 0), failed);
        }
    }

    /// <summary>A page that went somewhere before it was heard (<see cref="Hear"/>), as it may have been given before, goes no further and is
    /// taken away, where <paramref name="leaves"/> says that it isn't where it may be.</summary>
    public static void Hold(IPlatformHandle? handle, Func<Uri, bool> leaves, Action<Exception> failed)
    {
        if (handle is IGtkWebViewPlatformHandle gtk)
        {
            nint view = gtk.WebKitWebView;
            GtkThread.Run(() =>
            {
                if (Uri.TryCreate(Marshal.PtrToStringUTF8(webkit_web_view_get_uri(view)), UriKind.Absolute, out Uri? at) && leaves(at))
                {
                    webkit_web_view_stop_loading(view);
                    webkit_web_view_load_uri(view, "about:blank");
                }
            }, failed);
        }
    }

    [UnmanagedCallersOnly]
    private static void LetGo(nint held, nint closure) => GCHandle.FromIntPtr(held).Free();

    /// <summary>On GTK's thread: the decision is kept until it is made, though its page control may be gone by then.</summary>
    [UnmanagedCallersOnly]
    private static int OnDecide(nint view, nint decision, int kind, nint held)
    {
        const int Goes = 0, New = 1, Kept = 1, WebKits = 0, ByScript = 5;
        if (kind is not (Goes or New))
        {
            return WebKits;
        }
        Asked asker = (Asked)GCHandle.FromIntPtr(held).Target!;
        nint action = webkit_navigation_policy_decision_get_navigation_action(decision);
        if (!Uri.TryCreate(Marshal.PtrToStringUTF8(webkit_uri_request_get_uri(webkit_navigation_action_get_request(action))), UriKind.Absolute, out Uri? to))
        {
            if (asker.Before is not null)
            {
                return WebKits;
            }
            webkit_policy_decision_ignore(decision);
            return Kept;
        }
        bool isNew = kind == New;
        g_object_ref(decision);
        if (isNew || webkit_navigation_action_get_navigation_type(action) != ByScript || asker.IsSent(to))
        {
            Ask(asker, decision, to, isNew, isFrame: false);
            return Kept;
        }
        // No link pressed: a frame of the page's begins so, and WebKitGTK doesn't say that it is one. The page is asked, apart from its own scripts.
        string written = JsonSerializer.Serialize(to.OriginalString);
        Action<bool> told = isFrame => Ask(asker, decision, to, isNew: false, isFrame);
        webkit_web_view_evaluate_javascript(view, $"[...document.querySelectorAll('iframe,frame')].some(frame => frame.src === {written} || frame.src === '{asker.Before}' + {written})", -1, "passenger", 0, 0,
            (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnTold, GCHandle.ToIntPtr(GCHandle.Alloc(told)));
        return Kept;
    }

    [UnmanagedCallersOnly]
    private static void OnTold(nint view, nint result, nint held)
    {
        GCHandle handle = GCHandle.FromIntPtr(held);
        Action<bool> told = (Action<bool>)handle.Target!;
        handle.Free();
        nint value = webkit_web_view_evaluate_javascript_finish(view, result, 0);
        told(value != 0 && jsc_value_to_boolean(value) != 0);
        if (value != 0)
        {
            g_object_unref(value);
        }
    }

    /// <summary>An answer given at once is made at once, as the page goes on meanwhile; one that comes later is made on GTK's thread.</summary>
    private static void Ask(Asked asker, nint decision, Uri to, bool isNew, bool isFrame)
    {
        int gtk = Environment.CurrentManagedThreadId;
        asker.May(to, isNew, isFrame, does =>
        {
            if (Environment.CurrentManagedThreadId == gtk)
            {
                Decide(decision, does && !isNew);
            }
            else
            {
                GtkThread.Run(() => Decide(decision, does && !isNew), asker.Failed);
            }
        });
    }

    private static void Decide(nint decision, bool goes)
    {
        if (goes)
        {
            webkit_policy_decision_use(decision);
        }
        else
        {
            webkit_policy_decision_ignore(decision);
        }
        g_object_unref(decision);
    }

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint g_signal_connect_data(nint of, string name, nint does, nint held, nint letsGo, int how);

    [LibraryImport(Objects)]
    private static partial nint g_object_ref(nint held);

    [LibraryImport(Objects)]
    private static partial void g_object_unref(nint held);

    [LibraryImport(Gtk)]
    private static partial nint webkit_navigation_policy_decision_get_navigation_action(nint decision);

    [LibraryImport(Gtk)]
    private static partial nint webkit_navigation_action_get_request(nint action);

    [LibraryImport(Gtk)]
    private static partial int webkit_navigation_action_get_navigation_type(nint action);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_web_view_evaluate_javascript(nint view, string script, nint length, string world, nint source, nint cancels, nint told, nint held);

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_view_evaluate_javascript_finish(nint view, nint result, nint failure);

    [LibraryImport(Scripts)]
    private static partial int jsc_value_to_boolean(nint value);

    [LibraryImport(Gtk)]
    private static partial nint webkit_web_view_get_uri(nint view);

    [LibraryImport(Gtk)]
    private static partial void webkit_web_view_stop_loading(nint view);

    [LibraryImport(Gtk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_web_view_load_uri(nint view, string address);

    [LibraryImport(Gtk)]
    private static partial nint webkit_uri_request_get_uri(nint request);

    [LibraryImport(Gtk)]
    private static partial void webkit_policy_decision_use(nint decision);

    [LibraryImport(Gtk)]
    private static partial void webkit_policy_decision_ignore(nint decision);
}
