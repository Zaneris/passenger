using System.Collections.Concurrent;
using System.Diagnostics;

namespace Passenger.Win32;

/// <summary>What the answers could not do, written to the log once each: one that threw, a message a window class of the
/// system's does not know, a function answered the same whatever it is asked.</summary>
internal static class Failures
{
    private static readonly ConcurrentDictionary<string, bool> Told = new(StringComparer.Ordinal);

    public static Action<string>? Log { get; set; }

    /// <summary>Hears of each answer that threw, once for each place it did: a program goes on without what it asked for, and somebody has to be able to find out why.</summary>
    public static Action<string, Exception>? Broke { get; set; }

    /// <summary>An answer that threw: the function answers its library's failure in its place.</summary>
    public static void Of(string function, Exception failure)
    {
        Once($"{function} failed: {failure}");
        if (Broke is { } broke && Told.TryAdd($"{function} broke by {failure.GetType()} at {new StackTrace(failure).GetFrame(0)?.GetMethod()}", true))
        {
            broke(function, failure);
        }
    }

    public static void Same(string function) => Once($"{function} is answered the same whatever it is asked");

    /// <summary>A message one of the system's own window classes is sent and does not know, answered 0.</summary>
    public static void Unknown(string windowClass, uint message) => Once($"{windowClass} does not know message 0x{message:X}");

    /// <summary>A limit the program's author should know of, as an app shows or hears less by it than on Windows: told as a function nobody answers is, once, and in the log.</summary>
    public static void Tell(string limit)
    {
        if (Told.TryAdd(limit, true))
        {
            Answers.Said?.Invoke(limit);
            Log?.Invoke(limit);
        }
    }

    /// <summary>Something asked of a function that it does not do.</summary>
    public static void Once(string told)
    {
        if (Log is { } log && Told.TryAdd(told, true))
        {
            log(told);
        }
    }
}
