using System.Globalization;
using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.Debugging;

/// <summary>A debugged thread in Passenger's words, one way wherever one is named (the Debug window's threads, the status
/// bar's stop, a snapshot's and a recorded moment's words): by the name its program or the debugger gave it, else by its
/// id, that id after a name only where it tells the thread apart from another.</summary>
public static class ThreadNames
{
    /// <summary>What the protocol names a thread whose program named it nothing and the debugger gave no words.</summary>
    private const string NoName = "<No Name>";

    /// <summary>As a sentence names it: "Main Thread", "Worker", "thread 12".</summary>
    public static Words Of(DapThread thread) => thread.NameWords?.Said ?? (Unnamed(thread) ? DebuggingWords.ThreadNumbered(Id(thread)) : Words.Verbatim(thread.Name));

    /// <summary>Told apart from every other thread by its id after its name: "Worker (12)", "thread 12".</summary>
    public static Words WithId(DapThread thread) =>
        thread.NameWords is null && Unnamed(thread) ? DebuggingWords.ThreadNumbered(Id(thread)) : DebuggingWords.ThreadNamed(Of(thread), Id(thread));

    /// <summary>As a list of threads names it, starting as a row does: its id after its name only where another of
    /// <paramref name="listed"/> has the same name.</summary>
    public static Words Listed(DapThread thread, IEnumerable<DapThread> listed) =>
        thread.NameWords is null && Unnamed(thread) ? DebuggingWords.ThreadNumbered(Id(thread)).Capitalized()
        : listed.Any(other => other.Id != thread.Id && other.Name == thread.Name) ? WithId(thread) : Of(thread);

    private static bool Unnamed(DapThread thread) => string.IsNullOrEmpty(thread.Name) || thread.Name == NoName;

    private static string Id(DapThread thread) => thread.Id.ToString(CultureInfo.InvariantCulture);
}
