using System.Runtime.InteropServices;
using Passenger.App.Godot;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>GTK on a thread of its own, as Avalonia has it, and web views of WebKitGTK's on it, with no window round them: for one class of
/// a process alone, as GTK is begun once in one.</summary>
public sealed partial class GtkView : IAsyncLifetime
{
    private const string Gtk = "libgtk-3.so.0", Gdk = "libgdk-3.so.0", Web = "libwebkit2gtk-4.1.so.0", Glib = "libglib-2.0.so.0", Objects = "libgobject-2.0.so.0";

    private Thread? thread;
    private nint loop;

    /// <summary>Why there is none here; null where there is one.</summary>
    public string? Lacks { get; private set; }

    public async ValueTask InitializeAsync()
    {
        if (!OperatingSystem.IsLinux() || !NativeLibrary.TryLoad(Web, out _))
        {
            Lacks = "WebKitGTK 4.1 is not installed, or not Linux's";
            return;
        }
        if (await VirtualDisplays.OpenAsync(CancellationToken.None) is not { } display)
        {
            Lacks = "Xvfb is not installed, so no X server draws to memory here";
            return;
        }
        // GDK ends the process as its server goes.
        VirtualDisplays.Hold();
        // The process's own variables, as GTK and WebKit's own processes read them there.
        OwnEnvironment.Set("DISPLAY", display);
        OwnEnvironment.Set("GDK_BACKEND", "x11");
        TaskCompletionSource<bool> begins = new(TaskCreationOptions.RunContinuationsAsynchronously);
        thread = new Thread(() =>
        {
            gtk_disable_setlocale();
            bool there = gtk_init_check(0, 0) != 0;
            loop = there ? g_main_loop_new(0, 0) : 0;
            begins.SetResult(there);
            if (there)
            {
                g_main_loop_run(loop);
                gdk_display_close(gdk_display_get_default());
            }
        })
        { IsBackground = true, Name = "GTK" };
        thread.Start();
        Lacks = await begins.Task ? null : $"GTK didn't begin on display {display}";
    }

    public async ValueTask DisposeAsync()
    {
        if (loop != 0)
        {
            await OnAsync(() =>
            {
                g_main_loop_quit(loop);
                return 0;
            });
            thread!.Join();
        }
        if (thread is not null)
        {
            OwnEnvironment.Set("DISPLAY", null);
            OwnEnvironment.Set("GDK_BACKEND", null);
            VirtualDisplays.Release();
        }
    }

    /// <summary>A web view that lets a page open windows by itself, as nobody presses anything here.</summary>
    public Task<nint> ViewAsync() => OnAsync(() =>
    {
        nint view = g_object_ref_sink(webkit_web_view_new());
        webkit_settings_set_javascript_can_open_windows_automatically(webkit_web_view_get_settings(view), 1);
        return view;
    });

    /// <summary>Has a view refuse, there and then, to go to any address that ends so.</summary>
    public Task RefuseAsync(nint view, string ends) => OnAsync(() =>
    {
        refused = ends;
        Refuse(view);
        return 0;
    });

    private static string refused = string.Empty;

    private static unsafe void Refuse(nint view) => g_signal_connect_data(view, "decide-policy", (nint)(delegate* unmanaged<nint, nint, int, nint, int>)&OnDecide, 0, 0, 0);

    [UnmanagedCallersOnly]
    private static int OnDecide(nint view, nint decision, int kind, nint held)
    {
        if (kind != 0 || Marshal.PtrToStringUTF8(webkit_uri_request_get_uri(webkit_navigation_action_get_request(webkit_navigation_policy_decision_get_navigation_action(decision))))?.EndsWith(refused, StringComparison.Ordinal) != true)
        {
            return 0;
        }
        webkit_policy_decision_ignore(decision);
        return 1;
    }

    public Task LoadAsync(nint view, string page, string at) => OnAsync(() =>
    {
        webkit_web_view_load_html(view, page, at);
        return 0;
    });

    public Task<string> AtAsync(nint view) => OnAsync(() => Marshal.PtrToStringUTF8(webkit_web_view_get_uri(view)) ?? string.Empty);

    /// <summary>Waits until the page there has a title: null once it has, else the one it kept.</summary>
    public async Task<string?> TitledAsync(nint view, string title)
    {
        string last = string.Empty;
        return await Waiting.UntilAsync(async () => (last = await OnAsync(() => Marshal.PtrToStringUTF8(webkit_web_view_get_title(view)) ?? string.Empty)) == title, TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken) ? null : last;
    }

    public Task EndAsync(nint view) => OnAsync(() =>
    {
        gtk_widget_destroy(view);
        g_object_unref(view);
        return 0;
    });

    private static Task<T> OnAsync<T>(Func<T> does)
    {
        TaskCompletionSource<T> done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Action runs = () =>
        {
            try
            {
                done.SetResult(does());
            }
            catch (Exception failed)
            {
                done.SetException(failed);
            }
        };
        Give(GCHandle.ToIntPtr(GCHandle.Alloc(runs)));
        return done.Task;
    }

    private static unsafe void Give(nint held) => _ = g_timeout_add(0, (nint)(delegate* unmanaged<nint, int>)&Runs, held);

    [UnmanagedCallersOnly]
    private static int Runs(nint held)
    {
        GCHandle handle = GCHandle.FromIntPtr(held);
        Action runs = (Action)handle.Target!;
        handle.Free();
        runs();
        return 0;
    }

    [LibraryImport(Gtk)]
    private static partial void gtk_disable_setlocale();

    [LibraryImport(Gtk)]
    private static partial int gtk_init_check(nint count, nint arguments);

    [LibraryImport(Gtk)]
    private static partial void gtk_widget_destroy(nint widget);

    [LibraryImport(Glib)]
    private static partial nint g_main_loop_new(nint context, int runs);

    [LibraryImport(Glib)]
    private static partial void g_main_loop_run(nint loop);

    [LibraryImport(Glib)]
    private static partial void g_main_loop_quit(nint loop);

    [LibraryImport(Gdk)]
    private static partial nint gdk_display_get_default();

    [LibraryImport(Gdk)]
    private static partial void gdk_display_close(nint display);

    [LibraryImport(Glib)]
    private static partial uint g_timeout_add(uint after, nint does, nint held);

    [LibraryImport(Objects)]
    private static partial nint g_object_ref_sink(nint held);

    [LibraryImport(Objects)]
    private static partial void g_object_unref(nint held);

    [LibraryImport(Objects, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nuint g_signal_connect_data(nint of, string name, nint does, nint held, nint letsGo, int how);

    [LibraryImport(Web)]
    private static partial nint webkit_navigation_policy_decision_get_navigation_action(nint decision);

    [LibraryImport(Web)]
    private static partial nint webkit_navigation_action_get_request(nint action);

    [LibraryImport(Web)]
    private static partial nint webkit_uri_request_get_uri(nint request);

    [LibraryImport(Web)]
    private static partial void webkit_policy_decision_ignore(nint decision);

    [LibraryImport(Web)]
    private static partial nint webkit_web_view_new();

    [LibraryImport(Web)]
    private static partial nint webkit_web_view_get_settings(nint view);

    [LibraryImport(Web)]
    private static partial void webkit_settings_set_javascript_can_open_windows_automatically(nint settings, int may);

    [LibraryImport(Web, StringMarshalling = StringMarshalling.Utf8)]
    private static partial void webkit_web_view_load_html(nint view, string page, string at);

    [LibraryImport(Web)]
    private static partial nint webkit_web_view_get_uri(nint view);

    [LibraryImport(Web)]
    private static partial nint webkit_web_view_get_title(nint view);
}
