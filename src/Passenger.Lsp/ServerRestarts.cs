using System.Diagnostics;
using Passenger.Core;

namespace Passenger.Lsp;

/// <summary>How often a language server that keeps ending or hanging is started again in its place: three times within
/// five minutes of Stopwatch's clock, after which it is left stopped. Asked on its owner's thread alone.</summary>
public sealed class ServerRestarts
{
    private const int Limit = 3;

    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    /// <summary>When each restart within the window was, a timestamp of Stopwatch's.</summary>
    private readonly List<long> restarts = [];

    /// <summary>How often a server left stopped stopped: "4 times in 5 minutes".</summary>
    public static Words Often => LspWords.RestartsOften(Limit + 1, Durations.Words(Window));

    /// <summary>Whether a server lost now is started again, which counts as one of its restarts.</summary>
    public bool Again()
    {
        long now = Stopwatch.GetTimestamp();
        restarts.RemoveAll(at => Stopwatch.GetElapsedTime(at, now) > Window);
        if (restarts.Count >= Limit)
        {
            return false;
        }
        restarts.Add(now);
        return true;
    }

    /// <summary>A person started the server again: the restarts before count no more.</summary>
    public void Forget() => restarts.Clear();

    /// <summary>What the status bar says of a server lost (<paramref name="what"/>: "The C# language server ended") and
    /// started again.</summary>
    public static Words StartedAgain(Words what) => LspWords.StartedAgain(what);

    /// <summary>Why a server lost was left stopped: "The C# language server ended 4 times in 5 minutes, so it was left
    /// stopped".</summary>
    public static Words LeftStopped(Words what) => LspWords.LeftStopped(what, Often);
}
