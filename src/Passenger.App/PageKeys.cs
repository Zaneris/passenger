using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Passenger.App;

/// <summary>Has the keys go where the person put them in a window with a web page in it, on Linux (#4325). X11 gives a key to the
/// child window under the pointer while the window above it has the focus, and Avalonia's web view never gives its own the focus:
/// letters typed in the code went to the page the pointer rested on, and those typed in the page to the window. So the page's
/// windows ask for keys only while the page has them, and X's focus is the page's then. Shared with Passenger.FormsWindows.
/// To go once a release of Avalonia.Controls.WebView after 12.1.2 is taken, which does this itself
/// (AvaloniaUI/Avalonia.Controls.WebView#128, #129).</summary>
internal static unsafe partial class PageKeys
{
    /// <summary>GDK_KEY_PRESS_MASK and GDK_KEY_RELEASE_MASK.</summary>
    private const int Keys = 1 << 10 | 1 << 11;

    private const string Gtk = "libgtk-3.so.0", Gdk = "libgdk-3.so.0", Objects = "libgobject-2.0.so.0";

    /// <summary>A page as X has it: its window, the program's window it lies in, which is listened to as GDK knows it
    /// (<see cref="Heard"/>), and whether the page is to have the keys.</summary>
    private sealed class Page(Action<uint> pressed)
    {
        /// <summary>Told when the page was pressed, in X's milliseconds.</summary>
        public Action<uint> Pressed { get; } = pressed;

        public nint Own { get; set; }

        public nint Top { get; set; }

        public nint Heard { get; set; }

        public bool Has { get; set; }
    }

    /// <summary>The pages followed, each by its web view. Of GTK's thread alone.</summary>
    private static readonly Dictionary<nint, Page> Pages = [];

    /// <summary>Follows a web view from before it is shown, for as long as it lives; <paramref name="failed"/> is told of a
    /// library that lacks what this calls.</summary>
    public static void Follow(NativeWebView view, Action<Exception> failed)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }
        nint followed = 0;
        uint beside = 0;
        TopLevel? over = null;
        void OnPressed(object? sender, PointerPressedEventArgs e) => beside = (uint)e.Timestamp;
        // A busy page hears its press late, maybe after the person pressed elsewhere, where the keys are then to stay.
        void Take(uint at)
        {
            if ((int)(at - beside) >= 0)
            {
                view.Focus();
            }
        }
        view.AdapterCreated += (_, _) =>
        {
            if (view.TryGetPlatformHandle() is IGtkWebViewPlatformHandle { WebKitWebView: not 0 and var web })
            {
                followed = web;
                GtkThread.Run(() => Begin(web, at => Dispatcher.UIThread.Post(() => Take(at), DispatcherPriority.Input)), failed);
            }
            To(view, failed);
        };
        view.AdapterDestroyed += (_, _) =>
        {
            nint gone = followed;
            GtkThread.Run(() => Forget(gone), failed);
        };
        view.AttachedToVisualTree += (_, _) =>
        {
            over = TopLevel.GetTopLevel(view);
            over?.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        };
        view.DetachedFromVisualTree += (_, _) => over?.RemoveHandler(InputElement.PointerPressedEvent, OnPressed);
        view.PropertyChanged += (_, change) =>
        {
            if (change.Property == InputElement.IsKeyboardFocusWithinProperty)
            {
                To(view, failed);
            }
        };
    }

    /// <summary>A page takes the program's own focus as it is pressed, and then alone. The web view took it each time GTK was given
    /// one: as X's came to the window again with a press in the code, and with no window manager as the pointer came over it.</summary>
    private static void Begin(nint web, Action<uint> pressed)
    {
        const int ById = 1;
        Pages[web] = new Page(pressed);
        // The web view's own hearing, in place before this; what GTK does of itself goes on.
        _ = g_signal_handlers_block_matched(web, ById, g_signal_lookup("focus-in-event", gtk_widget_get_type()), 0, 0, 0, 0);
        _ = g_signal_connect_data(web, "button-press-event", (nint)(delegate* unmanaged<nint, nint, nint, int>)&Pressed, 0, 0, 0);
    }

    [UnmanagedCallersOnly]
    private static int Pressed(nint web, nint e, nint data)
    {
        const int Time = 20;
        if (Pages.TryGetValue(web, out Page? page))
        {
            page.Pressed((uint)Marshal.ReadInt32(e, Time));
        }
        return 0;
    }

    private static void To(NativeWebView view, Action<Exception> failed)
    {
        if (view.TryGetPlatformHandle() is not IGtkWebViewPlatformHandle { WebKitWebView: not 0 and var web } handle || handle is not IPlatformHandle { HandleDescriptor: "XID", Handle: var own })
        {
            return;
        }
        bool has = view.IsKeyboardFocusWithin;
        // None once it is taken out of its window, whose the keys are then again.
        nint top = TopLevel.GetTopLevel(view)?.TryGetPlatformHandle() is { HandleDescriptor: "XID", Handle: var there } ? there : 0;
        // Held until GTK's thread comes to it, as the web view may go meanwhile.
        g_object_ref(web);
        GtkThread.Run(() =>
        {
            Hear(web, has);
            Give(web, own, top, has);
            g_object_unref(web);
        }, failed);
    }

    /// <summary>Whether a page's two windows, the web view's and the one it lies in, ask for keys: where neither does, a key
    /// over them goes up to the window they are in.</summary>
    private static void Hear(nint web, bool keys)
    {
        // Made now: GTK makes the web view's only as it is shown, and a new one asks for keys.
        gtk_widget_realize(web);
        foreach (nint widget in (ReadOnlySpan<nint>)[gtk_widget_get_toplevel(web), web])
        {
            if (gtk_widget_get_window(widget) is var window and not 0)
            {
                int events = gdk_window_get_events(window);
                gdk_window_set_events(window, keys ? events | Keys : events & ~Keys);
            }
        }
    }

    private static void Give(nint web, nint own, nint top, bool has)
    {
        if (!Pages.TryGetValue(web, out Page? page))
        {
            return;
        }
        page.Own = own;
        if (top != 0 && top != page.Top)
        {
            Listen(page, web, top);
        }
        page.Has = has;
        Hand(page);
    }

    private static void Forget(nint web)
    {
        if (Pages.Remove(web, out Page? page))
        {
            page.Has = false;
            Hand(page);
            Listen(page, web, 0);
        }
    }

    /// <summary>Has GDK tell of the focus the program's window is given (<see cref="Given"/>), in place of
    /// the one the page lay in before; 0 for none.</summary>
    private static void Listen(Page page, nint web, nint top)
    {
        const int FocusChanges = 1 << 14;
        nint hears = (nint)(delegate* unmanaged<nint, nint, nint, int>)&Given;
        if (page.Heard != 0)
        {
            gdk_window_remove_filter(page.Heard, hears, web);
            g_object_unref(page.Heard);
        }
        page.Top = top;
        page.Heard = top == 0 ? 0 : gdk_x11_window_foreign_new_for_display(gdk_display_get_default(), top);
        if (page.Heard != 0)
        {
            gdk_window_set_events(page.Heard, FocusChanges);
            gdk_window_add_filter(page.Heard, hears, web);
        }
    }

    /// <summary>X's focus to the page that is to have the keys, or back to the window from one that isn't; never from another
    /// program's window. With no window manager Avalonia takes a window whose focus goes to a page for one that is left, so
    /// there it stays. A window gone or hidden meanwhile is X's error alone.</summary>
    private static void Hand(Page page)
    {
        const int RevertToParent = 2;
        nint shown = gdk_display_get_default(), display = gdk_x11_display_get_xdisplay(shown);
        if (gdk_x11_screen_supports_net_wm_hint(gdk_screen_get_default(), gdk_atom_intern("_NET_ACTIVE_WINDOW", 0)) == 0)
        {
            return;
        }
        gdk_x11_display_error_trap_push(shown);
        _ = Xlib.GetInputFocus(display, out nint at, out _);
        // X gives a page's focus to what it lies in as it goes, and then to nobody.
        if (page.Has ? at != page.Own && IsIn(display, at, page.Top) : at == 0 || at == page.Own || at == Xlib.ParentOf(display, page.Own))
        {
            _ = Xlib.SetInputFocus(display, page.Has ? page.Own : page.Top, RevertToParent, 0);
        }
        gdk_x11_display_error_trap_pop_ignored(shown);
        gdk_flush();
    }

    private static bool IsIn(nint display, nint window, nint top)
    {
        const nint UnderPointer = 1;
        while (window is not (0 or UnderPointer) && window != top)
        {
            window = Xlib.ParentOf(display, window);
        }
        return window != 0 && window == top;
    }

    /// <summary>What X tells of the program's window: given the focus, by the window manager as it comes in front or is
    /// pressed, it passes it on to its page that is to have the keys. Avalonia's own word of it comes before.</summary>
    [UnmanagedCallersOnly]
    private static int Given(nint told, nint e, nint web)
    {
        const int FocusIn = 9, Generic = 35, GenericKind = 36;
        int kind = Marshal.ReadInt32(told);
        if ((kind == Generic ? Marshal.ReadInt32(told, GenericKind) : kind) == FocusIn && Pages.TryGetValue(web, out Page? page) && page.Has)
        {
            Hand(page);
        }
        return 0;
    }

    [LibraryImport(Gtk)]
    private static partial void gtk_widget_realize(nint widget);

    [LibraryImport(Gtk)]
    private static partial nuint gtk_widget_get_type();

    [LibraryImport(Gtk)]
    private static partial nint gtk_widget_get_toplevel(nint widget);

    [LibraryImport(Gtk)]
    private static partial nint gtk_widget_get_window(nint widget);

    [LibraryImport(Gdk)]
    private static partial int gdk_window_get_events(nint window);

    [LibraryImport(Gdk)]
    private static partial void gdk_window_set_events(nint window, int events);

    [LibraryImport(Gdk)]
    private static partial void gdk_window_add_filter(nint window, nint hears, nint data);

    [LibraryImport(Gdk)]
    private static partial void gdk_window_remove_filter(nint window, nint hears, nint data);

    [LibraryImport(Gdk)]
    private static partial nint gdk_x11_window_foreign_new_for_display(nint display, nint window);

    [LibraryImport(Gdk)]
    private static partial nint gdk_display_get_default();

    [LibraryImport(Gdk)]
    private static partial nint gdk_screen_get_default();

    [LibraryImport(Gdk, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint gdk_atom_intern(string name, int onlyIfThere);

    [LibraryImport(Gdk)]
    private static partial int gdk_x11_screen_supports_net_wm_hint(nint screen, nint hint);

    [LibraryImport(Gdk)]
    private static partial nint gdk_x11_display_get_xdisplay(nint display);

    [LibraryImport(Gdk)]
    private static partial void gdk_x11_display_error_trap_push(nint display);

    [LibraryImport(Gdk)]
    private static partial void gdk_x11_display_error_trap_pop_ignored(nint display);

    [LibraryImport(Gdk)]
    private static partial void gdk_flush();

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial ulong g_signal_connect_data(nint widget, string signal, nint hears, nint data, nint ends, int how);

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial uint g_signal_lookup(string signal, nuint type);

    [LibraryImport(Objects)]
    private static partial uint g_signal_handlers_block_matched(nint widget, int by, uint signal, uint detail, nint closure, nint hears, nint data);

    [LibraryImport(Objects)]
    private static partial nint g_object_ref(nint held);

    [LibraryImport(Objects)]
    private static partial void g_object_unref(nint held);
}
