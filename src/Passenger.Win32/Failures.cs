using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace Passenger.Win32;

/// <summary>What the answers could not do, or an app gets less of than on Windows. All of it goes to whoever runs the program (<see cref="Answers.Said"/>), who puts it where a
/// person reads it: there is no other place to write such a line to, so none is written unheard.</summary>
internal static class Failures
{
    private const int Most = 200;

    private static readonly OnceEach Told = new(Most);

    /// <summary>Hears of each answer that threw, once for each place it did: a program goes on without what it asked for, and somebody has to be able to find out why.</summary>
    public static Action<string, Exception>? Broke { get; set; }

    /// <summary>What the program's own code threw last on this thread while an answer had called it.</summary>
    [ThreadStatic]
    private static Exception? theirs;

    /// <summary>Asked by the filter of a catch around each call of a program's own code, which it never has catch anything: what comes out of there is the program's.</summary>
    public static bool Theirs(Exception thrown)
    {
        theirs = thrown;
        return false;
    }

    public static bool IsTheirs(Exception thrown) => ReferenceEquals(thrown, theirs);

    /// <summary>Whether an exception goes on from an answer to whoever called it: one of the program's own code does where Windows calls that code in the program's own mode. Where it
    /// calls it out of its kernel (a window that is made, shown, painted, moved or given the keys), none comes back through that, and the program ends there, whoever would catch it.</summary>
    public static bool Leaves(string function, Exception thrown, bool handsOn) => IsTheirs(thrown) && (handsOn || Ends(function, thrown));

    /// <summary>Ends the program by an exception of its own code; false for any other. Told as any that nobody catches, on the thread it was thrown on.</summary>
    public static bool Ends(string function, Exception thrown)
    {
        if (!IsTheirs(thrown))
        {
            return false;
        }
        Answers.Said?.Invoke($"an exception of the app's own code ends the app: no catch gets one out of what Windows calls as {function} works, on Windows neither");
        ExceptionHandling.RaiseAppDomainUnhandledExceptionEvent(thrown);
        Environment.FailFast(null, thrown);
        return true;
    }

    /// <summary>What a function answers that threw: its library's word for a failure, or its own for a handle there is nothing of.</summary>
    public static int Answer(Exception failure, int failed) => failure is ErrorAnsweredException told ? told.Answer : failed;

    /// <summary>An answer that threw: the function answers its library's failure in its place.</summary>
    public static void Of(string function, Exception failure)
    {
        if (failure is ErrorAnsweredException)
        {
            return;
        }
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
