using System.Diagnostics;
using Passenger.Core;

namespace Passenger.App.AgentMode;

/// <summary>Agent mode's lines in the IDE's log, each beginning "Agent mode:": its agents' starts, ends and stops, every
/// redraw slower than <see cref="SlowRedraw"/>, every time the window's thread answered nothing for longer than
/// <see cref="Stall"/> (with what agent mode was doing), and once a minute while agents work, how many updates came, how
/// many redraws they took and the longest. Any thread.</summary>
public static class AgentModeLog
{
    /// <summary>How long the window's thread may answer nothing before it is logged as stalled.</summary>
    public static readonly TimeSpan Stall = TimeSpan.FromMilliseconds(250);

    /// <summary>How long a redraw may take before it is logged by itself.</summary>
    public static readonly TimeSpan SlowRedraw = TimeSpan.FromMilliseconds(100);

    private static readonly TimeSpan SummaryEvery = TimeSpan.FromMinutes(1);
    private static readonly Lock Counts = new();
    private static int updates;
    private static int redraws;
    private static TimeSpan longest;
    private static long summedAt = Stopwatch.GetTimestamp();
    private const string Nothing = "nothing of agent mode's";
    private static readonly Lock Scopes = new();
    private static readonly List<Said> said = [];
    private static volatile string? layingOut;

    /// <summary>What agent mode does on the window's thread now, which a stall names: the latest scope still open.</summary>
    public static string Doing
    {
        get
        {
            lock (Scopes)
            {
                return layingOut ?? (said.Count > 0 ? said[^1].What : Nothing);
            }
        }
    }

    /// <summary>How many updates the agents sent since Passenger started, for a test's count.</summary>
    public static int UpdatesHeard { get; private set; }

    /// <summary>How many redraws those updates took since Passenger started, for a test's count.</summary>
    public static int RedrawsDone { get; private set; }

    /// <summary>A line of agent mode's own.</summary>
    public static void Write(string line) => IdeLog.Write(IdeLog.Ide, "Agent mode: " + line);

    /// <summary>An update an agent sent.</summary>
    public static void Updated()
    {
        lock (Counts)
        {
            updates++;
            UpdatesHeard++;
        }
    }

    /// <summary>Work of agent mode's under way on the window's thread, awaits and all, said as what agent mode does until
    /// the scope ends (a stall then names it). Scopes of several agents overlap: each ends alone, whatever order they end in.</summary>
    public static IDisposable During(string what)
    {
        Said scope = new(what);
        lock (Scopes)
        {
            said.Add(scope);
        }
        return scope;
    }

    private sealed class Said(string what) : IDisposable
    {
        public string What { get; } = what;

        public void Dispose()
        {
            lock (Scopes)
            {
                said.Remove(this);
            }
        }
    }

    /// <summary>A redraw of <paramref name="what"/> begun: said as what agent mode does until the scope ends, which counts
    /// it and logs it when slow.</summary>
    public static IDisposable Redrawing(string what)
    {
        layingOut = null;
        return new Redraw(what, Stopwatch.GetTimestamp(), During("redrawing " + what));
    }

    private sealed class Redraw(string what, long began, IDisposable scope) : IDisposable
    {
        public void Dispose()
        {
            TimeSpan took = Stopwatch.GetElapsedTime(began);
            scope.Dispose();
            // Background work comes after the frame's layout and render, so the label lasts as long as they do.
            string laying = $"laying out what redrawing {what} made";
            layingOut = laying;
            UiThread.Post(() =>
            {
                if (layingOut == laying)
                {
                    layingOut = null;
                }
            }, Avalonia.Threading.DispatcherPriority.Background);
            if (took > SlowRedraw)
            {
                Write($"redrawing {what} took {Durations.Said(took)}");
            }
            lock (Counts)
            {
                redraws++;
                RedrawsDone++;
                longest = took > longest ? took : longest;
                if (Stopwatch.GetElapsedTime(summedAt) < SummaryEvery || updates == 0)
                {
                    return;
                }
                Write($"in the last minute the agents sent {updates} updates, drawn in {redraws} redraws, the longest {Durations.Said(longest)}");
                (updates, redraws, longest, summedAt) = (0, 0, TimeSpan.Zero, Stopwatch.GetTimestamp());
            }
        }
    }

    /// <summary>The window's thread answered nothing for <paramref name="busy"/>.</summary>
    public static void Stalled(TimeSpan busy, string what) => Write($"the window answered nothing for {Durations.Said(busy)} while {what}");
}

/// <summary>Watches whether the window's thread answers: a thread of its own asks it something every quarter second and
/// logs each wait longer than <see cref="AgentModeLog.Stall"/>, naming what agent mode did meanwhile. Never in a window
/// nobody sees, whose thread a test holds on purpose.</summary>
public sealed class WindowWatch : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(250);
    private readonly CancellationTokenSource stop = new();

    private WindowWatch() => ApartThreads.Start("Agent mode's window watch", Watch);

    /// <summary>Starts watching; Dispose stops it.</summary>
    public static WindowWatch Start() => new();

    private void Watch()
    {
        CancellationToken stopped = stop.Token;
        try
        {
            while (!stopped.IsCancellationRequested)
            {
                using ManualResetEventSlim answered = new();
                long asked = Stopwatch.GetTimestamp();
                UiThread.Post(() => answered.Set(), () => answered.Set());
                if (!answered.Wait(AgentModeLog.Stall, stopped))
                {
                    string what = AgentModeLog.Doing;
                    answered.Wait(stopped);
                    AgentModeLog.Stalled(Stopwatch.GetElapsedTime(asked), what);
                }
                stopped.WaitHandle.WaitOne(Every);
            }
        }
        catch (OperationCanceledException) when (stopped.IsCancellationRequested)
        {
            // Stopped with the window: nothing more to watch.
        }
    }

    // The source is only cancelled, never disposed: the watching thread may still read its token as it ends.
    public void Dispose() => stop.Cancel();
}
