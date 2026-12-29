using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia.Platform;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Hears from WebKitGTK itself where a page is about to go, and answers once the program has. Avalonia hears it too and has GTK's thread wait for the windows' then, which waits for
/// GTK's as a web view is made: with both under way the program's windows stand still for good (AvaloniaUI/Avalonia.Controls.WebView#117, mended after 12.1.2). It waits only for those
/// who ask it (NavigationStarted, NewWindowRequested), so on Linux nobody does.</summary>
internal static unsafe partial class PagePolicy
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Objects = "libgobject-2.0.so.0", Scripts = "libjavascriptcoregtk-4.1.so.0";

    /// <param name="may">Whether the page may go there, asked on a thread of its own; of a window of its own that a page asks for, it is only told. Last whether it is a frame in it.</param>
    /// <param name="isSent">Whether the program itself sent the page there.</param>
    public static void Hear(IPlatformHandle? handle, Func<Uri, bool, bool, bool> may, Func<Uri, bool> isSent)
    {
        if (handle is IGtkWebViewPlatformHandle gtk)
        {
            (nint view, nint held) = (gtk.WebKitWebView, GCHandle.ToIntPtr(GCHandle.Alloc(new PageAsker(may, isSent))));
            WebBridge.OnGtk(() => g_signal_connect_data(view, "decide-policy", (nint)(delegate* unmanaged<nint, nint, int, nint, int>)&OnDecide, held, (nint)(delegate* unmanaged<nint, nint, void>)&LetGo, 0));
        }
    }

    [UnmanagedCallersOnly]
    private static void LetGo(nint held, nint closure) => GCHandle.FromIntPtr(held).Free();

    /// <summary>On GTK's thread: the decision is kept until it is made, though its page control may be gone by then.</summary>
    [UnmanagedCallersOnly]
    private static int OnDecide(nint view, nint decision, int kind, nint held)
    {
        const int Goes = 0, New = 1, Kept = 1, WebKits = 0, ByScript = 5;
        if (kind is not (Goes or New) || !Uri.TryCreate(Marshal.PtrToStringUTF8(webkit_uri_request_get_uri(webkit_navigation_action_get_request(webkit_navigation_policy_decision_get_navigation_action(decision)))), UriKind.Absolute, out Uri? to))
        {
            return WebKits;
        }
        bool isNew = kind == New;
        nint action = webkit_navigation_policy_decision_get_navigation_action(decision);
        PageAsker asker = (PageAsker)GCHandle.FromIntPtr(held).Target!;
        g_object_ref(decision);
        if (isNew || webkit_navigation_action_get_navigation_type(action) != ByScript || asker.IsSent(to))
        {
            Ask(asker, decision, to, isNew, isFrame: false);
            return Kept;
        }
        // No link pressed: a frame of the page's begins so, and WebKitGTK doesn't say that it is one. The page is asked, apart from its own scripts.
        string written = JsonSerializer.Serialize(to.OriginalString);
        Action<bool> told = isFrame => Ask(asker, decision, to, isNew: false, isFrame);
        webkit_web_view_evaluate_javascript(view, $"[...document.querySelectorAll('iframe,frame')].some(frame => frame.src === {written} || frame.src === '{PartAsked.Scheme}' + {written})", -1, "passenger", 0, 0,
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

    private static void Ask(PageAsker asker, nint decision, Uri to, bool isNew, bool isFrame) => asker.Ask(to, isNew, isFrame, does => WebBridge.OnGtk(() =>
        {
            if (does && !isNew)
            {
                webkit_policy_decision_use(decision);
            }
            else
            {
                webkit_policy_decision_ignore(decision);
            }
            g_object_unref(decision);
        }));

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
    private static partial nint webkit_uri_request_get_uri(nint request);

    [LibraryImport(Gtk)]
    private static partial void webkit_policy_decision_use(nint decision);

    [LibraryImport(Gtk)]
    private static partial void webkit_policy_decision_ignore(nint decision);
}

/// <summary>Whom one web view asks, one question after the other, on a thread that nobody waits for.</summary>
/// <param name="may">Whether a page may go there, whether that is in a window of its own, and whether in a frame.</param>
internal sealed class PageAsker(Func<Uri, bool, bool, bool> may, Func<Uri, bool> isSent)
{
    public bool IsSent(Uri to) => isSent(to);

    private Task last = Task.CompletedTask;

    public void Ask(Uri to, bool isNew, bool isFrame, Action<bool> answers) => Unawaited.Observe(last = AfterAsync(last, to, isNew, isFrame, answers));

    private async Task AfterAsync(Task before, Uri to, bool isNew, bool isFrame, Action<bool> answers)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        bool does = false;
        try
        {
            does = may(to, isNew, isFrame);
        }
        finally
        {
            answers(does);
        }
    }
}
