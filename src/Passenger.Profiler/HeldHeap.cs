using System.Diagnostics;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>A run's memory snapshots of a program on .NET Framework: a copy of the program, taken by what samples it between two of
/// its looks (<see cref="HeldSampler.DumpAsync"/>), written to a dump where every dump of Passenger's goes
/// (<see cref="DumpTool"/>), read by a process of the program's processor and deleted. .NET Framework says nothing to Passenger
/// of what its garbage collector moves, so two are compared by their types alone.</summary>
internal sealed class HeldHeap(HeldSampler sampler, int processId)
{
    /// <summary>How many dumps are taken of a program caught in a collection each time.</summary>
    private const int Attempts = 3;

    private readonly SemaphoreSlim taking = new(1, 1);
    private readonly KeptSnapshots kept = new() { TypesAlone = ProfilerWords.MovesUntold };
    private int taken;

    public async Task<MemorySnapshot> TakeAsync(CancellationToken cancel)
    {
        await taking.WaitAsync(cancel);
        try
        {
            await BackgroundWork.Run(DumpTool.Sweep, cancel);
            Stopwatch clock = Stopwatch.StartNew();
            for (int attempt = 1; ; attempt++)
            {
                string dump = DumpTool.Named(processId);
                using CancellationTokenSource giving = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                Task? writing = null;
                Task<HeapGraph>? reading = null;
                try
                {
                    writing = sampler.DumpAsync(dump, giving.Token);
                    await WrittenAsync(writing, cancel);
                    TimeSpan dumped = clock.Elapsed;
                    HeapGraph graph = await (reading = sampler.ReadAsync(dump, cancel));
                    MemorySnapshot snapshot = new(kept, ++taken, DateTime.Now, graph, clock.Elapsed, new SnapshotPhases(dumped, graph.Walked, graph.Analysed), []);
                    kept.Took(snapshot);
                    return snapshot;
                }
                catch (HeapUnreadableException) when (attempt < Attempts)
                {
                }
                finally
                {
                    // One waiting still for an earlier one to be written is never begun.
                    await giving.CancelAsync();
                    UnawaitedWork.Observe(DumpTool.DeleteAfterAsync(dump, writing, reading));
                }
            }
        }
        finally
        {
            taking.Release();
        }
    }

    private static async Task WrittenAsync(Task writing, CancellationToken cancel)
    {
        TimeSpan limit = SnapshotStages.DumpLimit;
        try
        {
            await writing.WaitAsync(limit, cancel);
        }
        catch (TimeoutException past) when (!writing.IsCompleted)
        {
            throw new ProfilerFailure(ProfilerWords.NoDumpWritten("windows", Durations.Words(limit)), past);
        }
    }
}
