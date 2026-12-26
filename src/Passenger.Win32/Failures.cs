using System.Collections.Concurrent;
using System.Diagnostics;

namespace Passenger.Win32;

/// <summary>What the answers could not do, or an app gets less of than on Windows. All of it goes to whoever runs the program (<see cref="Answers.Said"/>), who puts it where a
/// person reads it: there is no other place to write such a line to, so none is written unheard.</summary>
internal static class Failures
{
    private const int Most = 200;

    private static readonly OnceEach Told = new(Most);

    /// <summary>Hears of each answer that threw, once for each place it did: a program goes on without what it asked for, and somebody has to be able to find out why.</summary>
    public static Action<string, Exception>? Broke { get; set; }

    /// <summary>An answer that threw: the function answers its library's failure in its place.</summary>
    public static void Of(string function, Exception failure)
    {
        if (Broke is { } broke && Told.Takes($"{function} broke by {failure.GetType()} at {new StackTrace(failure).GetFrame(0)?.GetMethod()}"))
        {
            broke(function, failure);
        }
    }

    /// <summary>A limit the program's author is to know of, told once.</summary>
    public static void Tell(string limit)
    {
        if (Told.Takes(limit))
        {
            Answers.Said?.Invoke(limit);
        }
        if (Told.EndsNow())
        {
            Answers.Said?.Invoke("there is more the program gets less of here, which is told no further in this run");
        }
    }

    /// <summary>What is ordinary where Windows Forms asks for itself, and worth knowing where the program's own code does: told then, once, with who asked.</summary>
    /// <param name="what">What is asked for, and what there is of it here.</param>
    public static void TellCaller(string what)
    {
        if (Told.Lacks(what) && Answers.SaidToCaller?.Invoke(what) == true)
        {
            Told.Takes(what);
        }
    }

    /// <summary>A function whose answer never varies.</summary>
    public static void Same(string function) => TellCaller($"{function}, which is answered the same here whatever it is asked");
}

/// <summary>What was told already, each once and so many at most: an app that runs for months may well meet something new to tell each hour.</summary>
internal sealed class OnceEach(int most)
{
    private readonly ConcurrentDictionary<string, bool> told = new(StringComparer.Ordinal);
    private int ended;

    /// <summary>Whether something is new, and taken to be told.</summary>
    public bool Takes(string what) => told.Count < most && told.TryAdd(what, true);

    public bool Lacks(string what) => told.Count < most && !told.ContainsKey(what);

    /// <summary>Whether no more is taken from here on, answered so once.</summary>
    public bool EndsNow() => told.Count >= most && Interlocked.Exchange(ref ended, 1) == 0;
}
