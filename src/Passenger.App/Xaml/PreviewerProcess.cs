using System.Diagnostics;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Channels;
using Passenger.App.Run;
using Passenger.Core;

namespace Passenger.App.Xaml;

/// <summary>A previewer of Passenger's own in a process of its own (WPF's, MAUI's, Windows Forms' designer), a peer on its
/// standard streams run through ChildProcesses: each request a JSON line made and written in turn off the window's thread;
/// each answer a JSON line (<typeparamref name="TReply"/>) read and handed over off it, a line not the wire's its own
/// output; what it writes kept in its log for when it ends by itself, which the window's thread is told once its last words
/// are in. Ended, unheard, by its host.</summary>
internal sealed class PreviewerProcess<TReply> where TReply : class
{
    private readonly Channel<(Func<Task<string>> Line, Action? Unsent)> outgoing = Channel.CreateUnbounded<(Func<Task<string>> Line, Action? Unsent)>(new UnboundedChannelOptions { SingleReader = true });
    private bool ended;

    private PreviewerProcess(Process process) => Process = process;

    /// <summary>The previewer's process, which its host lets go of once it has let go of its files.</summary>
    public Process Process { get; }

    /// <summary>The previewer started, its fork off the window's thread, each answer handed to <paramref name="answered"/> off
    /// it and its exit code to <paramref name="exited"/> on it, unless its host ended it first.</summary>
    public static async Task<PreviewerProcess<TReply>> StartAsync(ProcessStartInfo start, JsonTypeInfo<TReply> wire, PreviewerLog log, Action<TReply> answered, Action<int> exited)
    {
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        Process started;
        using (BackgroundWork.Scope())
        {
            started = await ChildProcesses.StartAsync(start);
        }
        PreviewerProcess<TReply> peer = new(started);
        Task errors = ChildProcesses.Hear(started, errors: log.Heard);
        IdeErrors.Observe(errors);
        // Long-lived readers of the previewer's streams: each answer holds the window's work itself (UiThread.Post).
        IdeErrors.Observe(BackgroundWork.Unheld(peer.WriteAsync));
        Task output = BackgroundWork.Unheld(() => peer.ReadAsync(wire, log, answered));
        IdeErrors.Observe(output);
        AvaloniaPreviewHost.HearEnd(started, [errors, output], () =>
        {
            if (!peer.ended)
            {
                peer.ended = true;
                exited(started.ExitCode);
            }
        });
        return peer;
    }

    /// <summary>A request sent, its line made off the window's thread as it is written, after each sent before it; where a file
    /// the line is made of can't be read then, it alone is left out, which <paramref name="unsent"/> is told off that thread.</summary>
    public void Send(Func<Task<string>> line, Action? unsent = null)
    {
        if (!ended)
        {
            outgoing.Writer.TryWrite((line, unsent));
        }
    }

    /// <summary>The previewer ended by its host, which is told nothing of it.</summary>
    public void End()
    {
        if (ended)
        {
            return;
        }
        ended = true;
        outgoing.Writer.TryComplete();
        ChildProcesses.Kill(Process);
    }

    private async Task WriteAsync()
    {
        try
        {
            await foreach ((Func<Task<string>> line, Action? unsent) in outgoing.Reader.ReadAllAsync())
            {
                string made;
                try
                {
                    made = await line();
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    IdeLog.Write(IdeLog.Ide, $"Preview: a request left out, as a file it takes couldn't be read: {error.Message}");
                    unsent?.Invoke();
                    continue;
                }
                await Process.StandardInput.WriteLineAsync(made);
                await Process.StandardInput.FlushAsync();
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The previewer ended, which its end says.
        }
    }

    private async Task ReadAsync(JsonTypeInfo<TReply> wire, PreviewerLog log, Action<TReply> answered)
    {
        try
        {
            // A line that is not the wire's is the previewer's own output.
            await foreach (TReply answer in JsonLines.ReadAsync(ChildProcesses.OutputStream(Process), wire, (line, _) => log.Heard(line)))
            {
                answered(answer);
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // The previewer ended, which its end says.
        }
    }
}

/// <summary>What a previewer's process last said, its last five lines, heard on any thread, with the exception it ended on
/// (<see cref="LastLines"/>), and its end: written to passenger.log with its exit code and those lines, and given back for
/// its pane to say.</summary>
/// <param name="previewer">Whose previewer it is and of what, as the log names it: "Avalonia previewer of MainWindow.axaml",
/// "Windows Forms designer of Form1.cs".</param>
internal sealed class PreviewerLog(string previewer)
{
    private readonly LastLines said = new(5);

    /// <summary>A line the previewer wrote, kept for when it ends.</summary>
    public void Heard(string? line)
    {
        if (line is null)
        {
            return;
        }
        lock (said)
        {
            said.Heard(line);
        }
    }

    /// <summary>The last lines the previewer wrote, heard on any thread.</summary>
    public IReadOnlyList<string> Kept
    {
        get
        {
            lock (said)
            {
                return said.Kept;
            }
        }
    }

    /// <summary>The previewer ended by itself: its exit code and last lines written to passenger.log, and how it ended.</summary>
    public PreviewerEnd Ended(int exitCode)
    {
        string? last;
        string all;
        string? thrown;
        lock (said)
        {
            last = said.Last;
            all = said.Kept.Count == 0 ? last ?? XamlWords.SaidNothing.English : string.Join(" | ", said.Kept);
            thrown = said.Thrown;
        }
        IdeErrors.Write($"The {previewer} ended with {ExitCodes.Said(exitCode)}: {all}");
        return new PreviewerEnd(ExitCodes.Words(exitCode), last is null ? XamlWords.SaidNothing : Words.Verbatim(last), thrown);
    }
}

/// <summary>How a previewer ended: its exit code as the pane says it, the exception it ended on, else its last line, and the
/// exception alone, where it ended on one.</summary>
internal sealed record PreviewerEnd(Words Exit, Words Last, string? Thrown);

/// <summary>The window's background work held while a previewer draws what it was sent, so screenshots and tests wait for its
/// answer, let go of as the answer comes or a minute later at most. A UI-thread object.</summary>
/// <param name="lapsed">Told where the answer didn't come in that time.</param>
internal sealed class AnswerHold(Action? lapsed = null)
{
    /// <summary>How long a hold waits for the previewer's answer before it is let go.</summary>
    public TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(60);

    private IDisposable? waiting;

    /// <summary>Ends the wait of the hold under way as it is let go.</summary>
    private CancellationTokenSource? answered;

    /// <summary>Held from now, unless held already.</summary>
    public void Hold()
    {
        if (waiting is not null)
        {
            return;
        }
        IDisposable held = BackgroundWork.Scope();
        waiting = held;
        answered = new CancellationTokenSource();
        IdeErrors.Observe(Task.Delay(Limit, answered.Token).ContinueWith(_ => UiThread.Post(() =>
        {
            if (waiting == held)
            {
                Let();
                lapsed?.Invoke();
            }
        }), TaskScheduler.Default));
    }

    public void Let()
    {
        // The hold's clock goes with it: its callback would keep the hold, and what holds it, until it fired.
        answered?.Cancel();
        answered?.Dispose();
        answered = null;
        waiting?.Dispose();
        waiting = null;
    }
}
