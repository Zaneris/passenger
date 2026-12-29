using System.Runtime.InteropServices;
using Avalonia.Platform;
using Passenger.Win32;

namespace Passenger.FormsWindows;

/// <summary>Hears from WebKitGTK itself where a page is about to go, and answers once the program has. Avalonia hears it too and has GTK's thread wait for the windows' then, which waits for
/// GTK's as a web view is made: with both under way the program's windows stand still for good (AvaloniaUI/Avalonia.Controls.WebView#117, mended after 12.1.2). It waits only for those
/// who ask it (NavigationStarted, NewWindowRequested), so on Linux nobody does.</summary>
internal static unsafe partial class PagePolicy
{
    private const string Gtk = "libwebkit2gtk-4.1.so.0", Objects = "libgobject-2.0.so.0";

    /// <param name="may">Whether the page may go there, asked on a thread of its own; of a window of its own that a page asks for, it is only told.</param>
    public static void Hear(IPlatformHandle? handle, Func<Uri, bool, bool> may)
    {
        if (handle is IGtkWebViewPlatformHandle gtk)
        {
            (nint view, nint held) = (gtk.WebKitWebView, GCHandle.ToIntPtr(GCHandle.Alloc(new PageAsker(may))));
            WebBridge.OnGtk(() => g_signal_connect_data(view, "decide-policy", (nint)(delegate* unmanaged<nint, nint, int, nint, int>)&OnDecide, held, (nint)(delegate* unmanaged<nint, nint, void>)&LetGo, 0));
        }
    }

    [UnmanagedCallersOnly]
    private static void LetGo(nint held, nint closure) => GCHandle.FromIntPtr(held).Free();

    /// <summary>On GTK's thread: the decision is kept until it is made, though its page control may be gone by then.</summary>
    [UnmanagedCallersOnly]
    private static int OnDecide(nint view, nint decision, int kind, nint held)
    {
        const int Goes = 0, New = 1, Kept = 1, WebKits = 0;
        if (kind is not (Goes or New) || !Uri.TryCreate(Marshal.PtrToStringUTF8(webkit_uri_request_get_uri(webkit_navigation_action_get_request(webkit_navigation_policy_decision_get_navigation_action(decision)))), UriKind.Absolute, out Uri? to))
        {
            return WebKits;
        }
        bool isNew = kind == New;
        g_object_ref(decision);
        ((PageAsker)GCHandle.FromIntPtr(held).Target!).Ask(to, isNew, does => WebBridge.OnGtk(() =>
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
        return Kept;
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
    private static partial nint webkit_uri_request_get_uri(nint request);

    [LibraryImport(Gtk)]
    private static partial void webkit_policy_decision_use(nint decision);

    [LibraryImport(Gtk)]
    private static partial void webkit_policy_decision_ignore(nint decision);
}

/// <summary>Whom one web view asks, one question after the other, on a thread that nobody waits for.</summary>
/// <param name="may">Whether a page may go there, and whether that is in a window of its own.</param>
internal sealed class PageAsker(Func<Uri, bool, bool> may)
{
    private Task last = Task.CompletedTask;

    public void Ask(Uri to, bool isNew, Action<bool> answers) => Unawaited.Observe(last = AfterAsync(last, to, isNew, answers));

    private async Task AfterAsync(Task before, Uri to, bool isNew, Action<bool> answers)
    {
        await before.ConfigureAwait(ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.SuppressThrowing);
        bool does = false;
        try
        {
            does = may(to, isNew);
        }
        finally
        {
            answers(does);
        }
    }
}
