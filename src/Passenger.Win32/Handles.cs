using System.Collections.Concurrent;

namespace Passenger.Win32;

/// <summary>Each object a handle stands for (a window, a device context, a font), by its handle: a multiple of four, as the
/// system's are, never one given before.</summary>
internal static class Handles
{
    private static readonly ConcurrentDictionary<nint, object> Held = new();
    private static int next = 0x4000;

    public static nint Add(object held)
    {
        nint handle = (nint)Interlocked.Increment(ref next) << 2;
        Held[handle] = held;
        return handle;
    }

    public static T? Of<T>(nint handle) where T : class => Held.TryGetValue(handle, out object? held) ? held as T : null;

    public static bool Remove(nint handle) => Held.TryRemove(handle, out _);
}
