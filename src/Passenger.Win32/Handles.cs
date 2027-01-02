using System.Collections.Concurrent;

namespace Passenger.Win32;

/// <summary>An object that lets go of what it holds as a program gives its handle back.</summary>
internal interface IGivenBack
{
    void GivenBack();
}

/// <summary>What a program asked is answered with an error, as on Windows, such as a handle whose picture was disposed of: no fault of the answers.</summary>
internal sealed class ErrorAnsweredException(string message, int answer) : ArgumentException(message)
{
    /// <summary>What the function asked says of it.</summary>
    public int Answer { get; } = answer;
}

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

    /// <summary>How many objects of a kind there are, which a test holds to what a program gave back.</summary>
    public static int Count<T>() => Held.Values.Count(each => each is T);

    public static bool Remove(nint handle)
    {
        if (!Held.TryRemove(handle, out object? held))
        {
            return false;
        }
        (held as IGivenBack)?.GivenBack();
        return true;
    }
}
