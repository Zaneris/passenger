using System.Diagnostics;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A program's start, which a live session waits out where its runtime can hang for good: before .NET 11's first
/// release candidate, a session enabling a managed EventSource (the runtime's metrics, ASP.NET Core's events, logging) runs
/// that source's command under EventSource's listeners' lock, and the command may need a type the program's own start is
/// making (ArrayPool's EventSource, as its first array is rented), whose making waits for that lock. Past its start is
/// judged by its age, the system's record of when it started, which reads none of its code and holds for a program
/// Passenger did not start: a start slower than <see cref="Settling"/>, or a first rented array later than it, can still
/// meet the hang.</summary>
public static class ProgramStarts
{
    /// <summary>How long a program is taken to be starting, as much longer on a slower machine as every wait of the IDE's.</summary>
    public static TimeSpan Settling => Waits.Of(TimeSpan.FromSeconds(5));

    /// <summary>How long a session at process <paramref name="processId"/> waits before it starts: none for a program past
    /// <see cref="Settling"/>, gone or unreadable, or on a runtime that takes sessions as it starts.</summary>
    public static TimeSpan DueAt(int processId)
    {
        if (DotnetProcesses.StartedAt(processId) is not { } started)
        {
            return TimeSpan.Zero;
        }
        TimeSpan age = DateTime.UtcNow - started;
        return age >= Settling ? TimeSpan.Zero : Due(RuntimeVersion(processId), age, Settling);
    }

    /// <summary>Waits out process <paramref name="processId"/>'s start (<see cref="DueAt"/>) before a session enabling a
    /// managed EventSource begins there, <paramref name="waiting"/> told how long first, on its caller's thread, which may
    /// be a window's; none for a program past it.</summary>
    public static async Task WaitOutAsync(int processId, Action<TimeSpan>? waiting, CancellationToken cancel)
    {
        TimeSpan due = await BackgroundWork.Run(() => DueAt(processId), cancel);
        if (due > TimeSpan.Zero)
        {
            waiting?.Invoke(due);
            await Task.Delay(due, cancel).ConfigureAwait(false);
        }
    }

    /// <summary>How long a session waits at a program <paramref name="age"/> old on runtime <paramref name="version"/> (its
    /// CoreLib's product version, "10.0.14-servicing.26522.126+…"; null when unread): the rest of <paramref name="settling"/>,
    /// or none.</summary>
    public static TimeSpan Due(string? version, TimeSpan age, TimeSpan settling) =>
        TakesSessionsAsItStarts(version) || age >= settling ? TimeSpan.Zero : settling - (age < TimeSpan.Zero ? TimeSpan.Zero : age);

    /// <summary>Whether a runtime of <paramref name="version"/> takes a session as its program starts: .NET 11 from its first
    /// release candidate on (any label but a preview's or an alpha's), whose runtime makes those EventSources before the
    /// program runs. An unread version does not.</summary>
    public static bool TakesSessionsAsItStarts(string? version)
    {
        if (version is null || VersionOrder.Major(version) is not { } major)
        {
            return false;
        }
        string label = VersionOrder.Label(version) ?? string.Empty;
        return major > 11 || major == 11 && !label.StartsWith("preview", StringComparison.Ordinal) && !label.StartsWith("alpha", StringComparison.Ordinal);
    }

    /// <summary>The product version of the runtime process <paramref name="processId"/> runs on, as the CoreLib beside its
    /// CoreCLR names it; null when its runtime cannot be found (a single-file app's) or read.</summary>
    public static string? RuntimeVersion(int processId)
    {
        if (DotnetProcesses.RuntimeFolder(processId) is not { } folder)
        {
            return null;
        }
        try
        {
            return FileVersionInfo.GetVersionInfo(Path.Combine(folder, "System.Private.CoreLib.dll")).ProductVersion;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }
}
