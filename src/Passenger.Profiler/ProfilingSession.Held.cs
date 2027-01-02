using System.Diagnostics;
using Passenger.Core;

namespace Passenger.Profiler;

public sealed partial class ProfilingSession
{
    /// <summary>What samples a program on .NET Framework; null for one its own runtime samples.</summary>
    private HeldSampler? sampler;

    /// <summary>The memory snapshots of such a program, from the first.</summary>
    private HeldHeap? heldHeap;

    /// <summary>Whether the program runs on .NET Framework, a copy of which its memory snapshots are taken of.</summary>
    public bool OnNetFramework => sampler is not null;

    /// <summary>What a test has that sampler do wrong while it holds the program (<see cref="HeldTraceWords"/>); null always but there.</summary>
    public static string? SamplerFault { get; set; }

    /// <summary>Starts a program that runs on .NET Framework, sampled by Passenger's own sampler from as its runtime loads: its
    /// output and errors read by <paramref name="pump"/>, its recording in <paramref name="folder"/>, the sampler run by the host
    /// in <paramref name="host"/> where the program is of another processor than Passenger. A start that fails is a
    /// <see cref="ProfilingException"/> saying why, the program ended.</summary>
    public static async Task<ProfilingSession> StartHeldAsync(ProfileTarget target, string folder, string? host, ProgramPump pump, CancellationToken cancellation = default)
    {
        Startable(target);
        string trace = TraceIn(folder, target.Name, Named, Snapshots.HeldExtension);
        HeldSampler sampler = await HeldSampler.StartAsync(trace, target.Name, host, cancellation);
        Process? process = null;
        try
        {
            process = await StartedAsync(target, port: null);
            await sampler.SampleAsync(process);
            Task reading = Task.WhenAll(pump(ChildProcesses.Output(process), false, null), pump(ChildProcesses.Errors(process), true, null));
            return new ProfilingSession(process, null, null, sampler.Ended, reading, trace, null, attached: false, fromStart: true) { sampler = sampler };
        }
        catch (IOException gone)
        {
            await EndAsync();
            throw new ProfilingException(ProfilerWords.SamplerNotStarted(target.Name, SystemFailures.Of(gone)), gone);
        }
        catch
        {
            await EndAsync();
            throw;
        }

        async Task EndAsync()
        {
            await sampler.DisposeAsync();
            if (process is not null)
            {
                ChildProcesses.Kill(process);
                process.Dispose();
            }
        }
    }

    /// <summary>Samples a program that already runs on .NET Framework, as <see cref="StartHeldAsync"/> does, from now until
    /// <see cref="StopAsync"/> or its end, leaving it as it was.</summary>
    public static async Task<ProfilingSession> AttachHeldAsync(int processId, string name, string folder, string? host, CancellationToken cancellation = default)
    {
        string trace = TraceIn(folder, name, Named, Snapshots.HeldExtension);
        Process process = Running(processId, name);
        HeldSampler sampler;
        try
        {
            sampler = await HeldSampler.StartAsync(trace, name, host, cancellation);
        }
        catch
        {
            process.Dispose();
            throw;
        }
        try
        {
            await sampler.SampleAsync(process);
            return new ProfilingSession(process, null, null, sampler.Ended, Task.CompletedTask, trace, null, attached: true) { sampler = sampler };
        }
        catch (IOException gone)
        {
            await sampler.DisposeAsync();
            process.Dispose();
            throw new ProfilingException(ProfilerWords.SamplerNotStarted(name, SystemFailures.Of(gone)), gone);
        }
    }
}
