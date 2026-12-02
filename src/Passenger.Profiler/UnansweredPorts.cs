using System.Diagnostics.Tracing;
using System.Globalization;
using Microsoft.Diagnostics.NETCore.Client;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>What a program's diagnostic port shows once a request of it went unanswered: whether its process still runs,
/// whether its port is there at all (on Windows a client waits on a pipe that is not, where elsewhere it is refused at once),
/// and whether the port answers a request now that runs none of the program's code, which tells a runtime whose diagnostics
/// are held up from one whose own work for the request was.</summary>
internal static class UnansweredPorts
{
    /// <summary>How long the port is given to answer that request.</summary>
    private static TimeSpan AnswerLimit => Waits.Of(TimeSpan.FromSeconds(2));

    /// <summary>What process <paramref name="processId"/>'s port, which left a request unanswered, shows now: the words, and
    /// whether it answered another request at once, its runtime slow to answer the first rather than held up.</summary>
    public static async Task<(Words Why, bool AnswersNow)> WhyAsync(int processId, CancellationToken cancel)
    {
        Words process = Words.Verbatim(processId.ToString(CultureInfo.InvariantCulture));
        if (!DotnetProcesses.Runs(processId))
        {
            return (ProfilerWords.PortProcessEnded(process), false);
        }
        string system = OperatingSystem.IsWindows() ? "windows" : "other";
        if (OperatingSystem.IsWindows() && !DiagnosticsClient.GetPublishedProcesses().Contains(processId))
        {
            return (ProfilerWords.PortMissing(process), false);
        }
        return await AnswerAsync(processId, cancel).ConfigureAwait(false) switch
        {
            null => (ProfilerWords.PortAnsweredOther(process, system), true),
            { IsEmpty: true } => (ProfilerWords.PortAnsweredNone(process, system, Durations.Words(AnswerLimit)), false),
            { } failed => (ProfilerWords.PortFailedOther(process, system, failed), false),
        };
    }

    /// <summary>Null once the port started and stopped a session of no provider within <see cref="AnswerLimit"/>; empty
    /// when it gave no answer by then; else why it failed.</summary>
    private static async Task<Words?> AnswerAsync(int processId, CancellationToken cancel)
    {
        using CancellationTokenSource answered = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        answered.CancelAfter(AnswerLimit);
        try
        {
            await SessionStarts.NoProviderAsync(await DiagnosticPorts.ClientAsync(processId).ConfigureAwait(false), AnswerLimit, answered.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return Words.Verbatim(string.Empty);
        }
        catch (Exception error) when (DiagnosticsFailures.Of(error))
        {
            return SystemFailures.Of(error);
        }
        return null;
    }
}
