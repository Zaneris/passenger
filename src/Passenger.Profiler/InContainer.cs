using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.Diagnostics.NETCore.Client;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>What Passenger's container tools run inside a container for the profiler outside it, over docker exec's
/// standard input and output: a run's EventPipe stream (<see cref="TraceAsync"/>), the heap's snapshots
/// (<see cref="HeapAsync"/>) and the sources of methods from the modules' PDBs there (<see cref="Sources"/>). Each
/// reaches the program at the diagnostic port its runtime opens for itself, in the container's temporary
/// folder.</summary>
public static class InContainer
{
    /// <summary>The line <see cref="TraceAsync"/> writes on its error stream once the session has begun (and the program
    /// held at its start has been let go): from then on its output is the trace.</summary>
    public const string Recording = "recording";

    /// <summary>The word beginning each line <see cref="HeapAsync"/> writes on its error stream as a stage of a snapshot
    /// begins, followed by the snapshot's count among those asked of it and the stage's name (<see cref="SnapshotStage"/>).</summary>
    public const string Stage = "stage";

    /// <summary>The snapshot's count and its stage that a line of <see cref="HeapAsync"/>'s error stream tells; null for any
    /// other line.</summary>
    internal static (int Snapshot, SnapshotStage Stage)? StageOf(string line) =>
        line.Trim().Split(' ', 3) is [Stage, { } count, { Length: > 0 } named] && int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int snapshot)
            && Enum.TryParse(named, out SnapshotStage stage) && Enum.IsDefined(stage)
            ? (snapshot, stage)
            : null;

    /// <summary>The word beginning a line the tools write, on their error stream or as a failure's frame
    /// (<see cref="HeapWire"/>), that carries words as <see cref="KeptWords"/> keeps them, so the IDE says them in the
    /// person's language (<see cref="WordsOf"/>).</summary>
    public const string Said = "said";

    /// <summary>Words as a line the tools write: <see cref="Said"/>, then the words kept, as JSON.</summary>
    internal static string LineOf(Words words) => $"{Said} {JsonSerializer.Serialize(words.Keep())}";

    /// <summary>What the tools said: words kept (<see cref="LineOf"/>) said again in the person's language, their English
    /// where this build cannot; else its last line as written (an older tool's, the runtime's); null where it says nothing.</summary>
    internal static Words? WordsOf(string said)
    {
        string line = said.Trim();
        if (line.StartsWith(Said + " ", StringComparison.Ordinal))
        {
            try
            {
                if (JsonSerializer.Deserialize<KeptWords>(line.AsSpan(Said.Length + 1)) is { English: not null } kept)
                {
                    return Words.Of(kept, typeof(InContainer).Assembly);
                }
            }
            catch (JsonException)
            {
                // Not words the tools kept: their last line as it came.
            }
        }
        return ErrorLines.Last(line) is { } last ? Words.Verbatim(last) : null;
    }

    /// <summary>The command <see cref="HeapAsync"/> takes a snapshot for, one a line.</summary>
    public const string TakeSnapshot = "snapshot";

    /// <summary>The command <see cref="HeapAsync"/> takes a snapshot for even where only the runtime can write it, into
    /// the program's output (<see cref="DumpIntoOutputException"/>).</summary>
    public const string TakeSnapshotIntoOutput = "snapshot into-output";

    /// <summary>Records a program from now: its EventPipe session written to <paramref name="output"/> as it comes,
    /// until <paramref name="input"/> ends, when the session is stopped and its rundown flushed, or the program ends.
    /// With <paramref name="resume"/> a runtime held at its start is let go once the session has begun, and nothing it
    /// starts is held so; with <paramref name="requests"/> the session is <see cref="LiveRequests"/>', with
    /// <paramref name="metrics"/> <see cref="LiveMetrics"/>', with <paramref name="tasks"/> the runtime's task events too. Problems go to <paramref name="said"/>; the exit code is 0 once recorded.</summary>
    public static async Task<int> TraceAsync(int processId, bool resume, Stream input, Stream output, TextWriter said, bool requests = false, bool metrics = false,
        bool tasks = false)
    {
        EventPipeSession? session = null;
        try
        {
            if (!resume)
            {
                // A session enabling a managed EventSource waits out the program's start, where its runtime could hang for good.
                if (requests || metrics || tasks)
                {
                    await ProgramStarts.WaitOutAsync(processId, null, CancellationToken.None).ConfigureAwait(false);
                }
                session = await StartAsync(await DiagnosticPorts.ClientAsync(processId).ConfigureAwait(false)).ConfigureAwait(false);
            }
            else
            {
                // A program just started held opens its port as its runtime starts.
                using Process process = Process.GetProcessById(processId);
                await HeldStart.AtPortAsync(process, async client => session = await StartAsync(client).ConfigureAwait(false)).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (DiagnosticsFailures.Of(error))
        {
            await said.WriteLineAsync(LineOf(Unreachable(processId, error))).ConfigureAwait(false);
            return 1;
        }
        if (session is null)
        {
            await said.WriteLineAsync(LineOf(Unreachable(processId, null))).ConfigureAwait(false);
            return 1;
        }
        using (session)
        {
            if (resume)
            {
                // Recorded either way: a runtime not held at its start may refuse what it never waits for, and runs.
                _ = await HeldStart.LetGoAsync(processId).ConfigureAwait(false);
                KeptHold.LetGo(processId);
            }
            await said.WriteLineAsync(Recording).ConfigureAwait(false);
            await said.FlushAsync().ConfigureAwait(false);
            Task copying = CopyAsync(session.EventStream, output);
            Task ended = EndOfAsync(input);
            if (await Task.WhenAny(copying, ended).ConfigureAwait(false) == ended)
            {
                await EventPipeStops.StopAsync(session, TimeSpan.FromSeconds(30)).ConfigureAwait(false);
                if (await Task.WhenAny(copying, Task.Delay(TimeSpan.FromSeconds(60))).ConfigureAwait(false) != copying)
                {
                    await said.WriteLineAsync("The program's runtime did not finish the run's rundown in 60 s: the trace may name fewer methods").ConfigureAwait(false);
                }
            }
            else
            {
                await copying.ConfigureAwait(false);
            }
        }
        return 0;

        // A web app's requests and a program's metrics need no rundown: nothing in them is named by address.
        Task<EventPipeSession> StartAsync(DiagnosticsClient client) => requests
            ? SessionStarts.OnAsync(client, LiveRequests.Providers, circularBufferMB: 64, CancellationToken.None)
            : metrics ? SessionStarts.OnAsync(client, LiveMetrics.Providers(LiveMetrics.ContainerSession, LiveMetrics.Shipped), circularBufferMB: 16, CancellationToken.None)
            : client.StartEventPipeSessionAsync(ProfilingSession.Providers(tasks), requestRundown: true, circularBufferMB: 512);
    }

    /// <summary>Why a program's runtime could not be reached for a session, in words for the person: no error when its port
    /// never opened.</summary>
    private static Words Unreachable(int processId, Exception? error) =>
        error is null or ServerNotAvailableException or ArgumentException
            ? ProfilerWords.NoPortInContainer(Words.Verbatim(processId.ToString(CultureInfo.InvariantCulture)), RuntimeVariables.EnableDiagnostics)
            : ProfilerWords.CouldNotReachProcess(Words.Verbatim(processId.ToString(CultureInfo.InvariantCulture)), SystemFailures.Of(error));

    /// <summary>The session's stream to the output until either ends: the output gone (the IDE's docker CLI ended) ends it too.</summary>
    private static async Task CopyAsync(Stream events, Stream output)
    {
        try
        {
            await events.CopyToAsync(output).ConfigureAwait(false);
            await output.FlushAsync().ConfigureAwait(false);
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            // The program ended mid-write, or no one reads any more: what was written is the run.
        }
    }

    /// <summary>Done when the input ends: the IDE's asking for the run to end.</summary>
    private static async Task EndOfAsync(Stream input)
    {
        byte[] buffer = new byte[256];
        try
        {
            while (await input.ReadAsync(buffer).ConfigureAwait(false) > 0)
            {
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
        }
    }

    /// <summary>Takes a snapshot of the program's heap for each <see cref="TakeSnapshot"/> or
    /// <see cref="TakeSnapshotIntoOutput"/> line on <paramref name="input"/> and writes it to <paramref name="output"/>
    /// (<see cref="HeapWire"/>), its objects followed from one snapshot to the next through the collections between
    /// them; one that fails is written as why. Each stage is said on <paramref name="said"/> as it begins
    /// (<see cref="Stage"/>). Ends with the input. Exit code 2 for a line it does not know.</summary>
    public static async Task<int> HeapAsync(int processId, Stream input, Stream output, TextWriter said)
    {
        int asked = 0;
        await using HeapHistory history = new(processId, stage =>
        {
            said.WriteLine($"{Stage} {asked.ToString(CultureInfo.InvariantCulture)} {stage}");
            said.Flush();
        });
        using StreamReader commands = new(input);
        while (await commands.ReadLineAsync().ConfigureAwait(false) is { } line)
        {
            bool intoOutput = line.Trim() == TakeSnapshotIntoOutput;
            if (!intoOutput && line.Trim() != TakeSnapshot)
            {
                await said.WriteLineAsync($"heap takes one command a line, {TakeSnapshot} or {TakeSnapshotIntoOutput}, not '{line}'").ConfigureAwait(false);
                return 2;
            }
            asked++;
            try
            {
                MemorySnapshot taken = await history.TakeAsync(intoOutput, CancellationToken.None).ConfigureAwait(false);
                HeapWire.WriteSnapshot(output, taken);
            }
            catch (DumpIntoOutputException only)
            {
                HeapWire.WriteIntoOutput(output, only.Reason);
            }
            catch (Exception error) when (error is HeapUnreadableException or ProfilingException || DiagnosticsFailures.Of(error))
            {
                HeapWire.WriteFailure(output, error is ServerNotAvailableException ? Unreachable(processId, error) : SystemFailures.Of(error));
            }
            await output.FlushAsync().ConfigureAwait(false);
        }
        return 0;
    }

    /// <summary>For each line of <paramref name="input"/> naming a method by its token and module's path
    /// (<c>TOKEN\tPATH</c>), a line of its source file and line from the module's PDB here (<c>FILE\tLINE</c>), or an empty
    /// line where it has none; exit code 2 for a line not so written.</summary>
    public static int Sources(TextReader input, TextWriter output, TextWriter said)
    {
        using MethodSources sources = new();
        while (input.ReadLine() is { } line)
        {
            string[] parts = line.Split('\t', 2);
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int token))
            {
                said.WriteLine($"sources takes a method a line, its token and its module's path apart by a tab, not '{line}'");
                return 2;
            }
            output.WriteLine(sources.Find(new MethodCode(parts[1], token)) is { } at ? $"{at.File}\t{at.Line.ToString(CultureInfo.InvariantCulture)}" : string.Empty);
        }
        output.Flush();
        return 0;
    }
}
