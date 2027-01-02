using System.Runtime.InteropServices;

namespace Passenger.App;

/// <summary>GTK's own thread, which alone may ask anything of GTK's widgets and of a web view of WebKitGTK's. Shared with
/// Passenger.FormsWindows.</summary>
internal static unsafe partial class GtkThread
{
    private sealed record Asked(Action Does, Action<Exception> Failed);

    /// <summary>Runs something there, in turn with what Avalonia asks there; a library that lacks what it calls is told of,
    /// as nothing may be thrown into GTK's loop.</summary>
    public static void Run(Action does, Action<Exception> failed) =>
        _ = g_timeout_add(0, (nint)(delegate* unmanaged<nint, int>)&Does, GCHandle.ToIntPtr(GCHandle.Alloc(new Asked(does, failed))));

    [UnmanagedCallersOnly]
    private static int Does(nint held)
    {
        GCHandle handle = GCHandle.FromIntPtr(held);
        Asked asked = (Asked)handle.Target!;
        handle.Free();
        try
        {
            asked.Does();
        }
        catch (Exception failed) when (failed is DllNotFoundException or EntryPointNotFoundException)
        {
            asked.Failed(failed);
        }
        return 0;
    }

    [LibraryImport("libglib-2.0.so.0")]
    private static partial uint g_timeout_add(uint after, nint does, nint held);
}
