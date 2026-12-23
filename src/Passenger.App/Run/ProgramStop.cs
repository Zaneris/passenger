using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>How a program Stop ended came to its end.</summary>
public enum StopWay
{
    /// <summary>By itself, asked to.</summary>
    Asked,

    /// <summary>Ended by Passenger, still running <see cref="ProgramStop.Limit"/> after it was asked.</summary>
    Overran,

    /// <summary>Ended by Passenger at once: it could not be asked, or a second Stop came first.</summary>
    Ended,
}

/// <summary>Stop of one start of a program, wherever it runs: the first asks it to end, as Ctrl+C in its console does, what
/// it writes as it shuts down shown on; a second, or <see cref="Limit"/> gone by, ends it with all it started. One nothing
/// can ask is ended at the first. What it does is <paramref name="ask"/>, false where nothing heard it, and
/// <paramref name="end"/>, its lines said through <paramref name="say"/>, until <paramref name="ended"/>. A UI-thread object.</summary>
public sealed class ProgramStop(Func<bool> ask, Action end, Action<Words> say, Task ended)
{
    /// <summary>In a test's run, how long a program asked to end is given, in milliseconds.</summary>
    [IdentifierHome]
    public const string LimitVariable = "PASSENGER_STOP_MS";

    /// <summary>How long a program asked to end is given: the 30 s .NET's host gives its services to stop by default
    /// (HostOptions.ShutdownTimeout), and 5 s more for one that took them all to say so and end by itself.</summary>
    public static TimeSpan Limit => EnvironmentValues.Milliseconds(LimitVariable, Waits.Of(TimeSpan.FromSeconds(35)));

    /// <summary>What a console and the status bar say while a program Stop asked to end shuts down.</summary>
    public static Words Stopping => LaunchWords.Stopping;

    /// <summary>What was said as the program was asked to end, which holds while it shuts down; null before.</summary>
    public Words? Said { get; private set; }

    /// <summary>How its end came about or is coming, from the first Stop on; null before one.</summary>
    public StopWay? Way { get; private set; }

    /// <summary>Stop: asks the program to end the first time, and ends it at once the next. What it says as it asks is
    /// <paramref name="says"/>'s, asked only then, where something else than Stop has it end; else Stop's own.</summary>
    public void Press(Func<Words>? says = null)
    {
        UiThread.Check();
        if (ended.IsCompleted)
        {
            return;
        }
        if (Way is null && ask())
        {
            Way = StopWay.Asked;
            say(Said = says?.Invoke() ?? Stopping);
            IdeErrors.Observe(EndAtLimitAsync());
            return;
        }
        End();
    }

    /// <summary>Ends the program with all it started, now.</summary>
    public void End()
    {
        UiThread.Check();
        Way = StopWay.Ended;
        end();
    }

    private async Task EndAtLimitAsync()
    {
        TimeSpan limit = Limit;
        using CancellationTokenSource over = new();
        await Task.WhenAny(ended, Task.Delay(limit, over.Token));
        await over.CancelAsync();
        if (ended.IsCompleted || Way != StopWay.Asked)
        {
            return;
        }
        Way = StopWay.Overran;
        say(LaunchWords.StoppedAtLimit(Durations.Words(limit)));
        end();
    }
}
