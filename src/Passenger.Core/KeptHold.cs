using System.Diagnostics;
using System.Globalization;

namespace Passenger.Core;

/// <summary>A program held before its Main by Passenger's startup hook until what attaches to it has come, where .NET's own
/// hold (<see cref="RuntimeVariables.DefaultDiagnosticPortSuspend"/>) won't do: that one waits for good, so a container
/// its engine starts again with nobody there never gets going. This one lasts while Passenger says it is coming, in a file it
/// writes anew every few seconds (<see cref="Beat"/>): gone, or left as it was, the program goes on. Freshness is a content
/// that changes from look to look, never a time, which another machine's clock may have written. Framework-free and
/// linked into the hook.</summary>
[IdentifierHome]
public static class KeptHold
{
    /// <summary>The file Passenger says it is coming in, as the program finds it, in its environment.</summary>
    public const string Variable = "PASSENGER_START_HOLD";

    /// <summary>How often Passenger writes the file anew.</summary>
    public static readonly TimeSpan Beat = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan Look = TimeSpan.FromMilliseconds(250);

    /// <summary>The looks in a row at a file left as it was after which nobody is coming: half a minute, several beats.</summary>
    private const int Stale = 120;

    /// <summary>The looks in a row that find no file before it is taken for gone: one may fall as it is written anew.</summary>
    private const int Gone = 2;

    /// <summary>Holds this program until a debugger is attached, what came instead lets it go (<see cref="LetGo"/>), or nobody
    /// is coming, which <paramref name="say"/> is told where the file was there and went stale.</summary>
    public static void Wait(string file, Action<string> say)
    {
        string held = HeldFile(Environment.ProcessId);
        try
        {
            File.Create(held).Dispose();
        }
        catch (Exception unwritten) when (unwritten is IOException or UnauthorizedAccessException)
        {
            // The runtime opens its own ports in the same folder: with none of them, nothing could attach either.
            return;
        }
        try
        {
            string? last = null;
            int missing = 0;
            int same = 0;
            while (!Debugger.IsAttached && File.Exists(held))
            {
                string? now = Read(file);
                missing = now is null ? missing + 1 : 0;
                same = now is null || now == last ? same + 1 : 0;
                last = now ?? last;
                if (missing >= Gone)
                {
                    return;
                }
                if (same >= Stale)
                {
                    say(string.Create(CultureInfo.InvariantCulture, $"Held at its start for a debugger, which didn't come in {Stale * Look.TotalSeconds:0} s: the program goes on without it."));
                    return;
                }
                Thread.Sleep(Look);
            }
        }
        finally
        {
            LetGo(Environment.ProcessId);
        }
    }

    /// <summary>Lets go a program held so, by its id in this container; one not held is let be.</summary>
    public static void LetGo(int process)
    {
        try
        {
            File.Delete(HeldFile(process));
        }
        catch (Exception kept) when (kept is IOException or UnauthorizedAccessException)
        {
            // Another user's: the program lets itself go once nobody is coming.
        }
    }

    /// <summary>The file that stands while a program is held, beside its runtime's own ports.</summary>
    private static string HeldFile(int process) => Path.Combine(Path.GetTempPath(), string.Create(CultureInfo.InvariantCulture, $"passenger-held-{process}"));

    private static string? Read(string file)
    {
        try
        {
            return File.ReadAllText(file);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
