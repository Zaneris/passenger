using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Passenger.Core;

namespace Passenger.Profiler;

/// <summary>Passenger's own sampler of a program on .NET Framework, whose runtime has none: a program of its own
/// (<c>Passenger.Sampler</c>), started before what it samples so that it misses little of its start, ended through its input,
/// and what it held let go should it end any other way.</summary>
internal sealed class HeldSampler : IAsyncDisposable
{
    /// <summary>How many milliseconds apart it looks at the program's threads: each look holds the program for one or two, so any
    /// oftener would hold it for much of its time.</summary>
    private const int Every = 20;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly Process process;
    private readonly string trace;
    private readonly Task<string> errors;
    private Process? sampled;
    private int disposed;

    private HeldSampler(Process process, string trace)
    {
        this.process = process;
        this.trace = trace;
        errors = ChildProcesses.Errors(process).ReadToEndAsync();
    }

    private static string Assembly => Path.Combine(AppContext.BaseDirectory, "sampler", "Passenger.Sampler.dll");

    /// <summary>Finishes once its recording is whole, or it has ended.</summary>
    public Task Ended { get; private set; } = Task.CompletedTask;

    /// <summary>Starts it, ready for a program, whose recording it writes into <paramref name="trace"/>: by Passenger's own
    /// helper host, or by the one in <paramref name="host"/> for a program of another processor. One that can't start is a
    /// <see cref="ProfilingException"/> saying why.</summary>
    public static async Task<HeldSampler> StartAsync(string trace, string name, string? host, CancellationToken cancellation)
    {
        HeldSampler? made = null;
        try
        {
            ProcessStartInfo start = ChildProcesses.HelperCommand(Assembly, [Every.ToString(CultureInfo.InvariantCulture), trace, .. ProfilingSession.SamplerFault is { } fault ? (string[])[fault] : []], host: host);
            start.RedirectStandardInput = start.RedirectStandardOutput = start.RedirectStandardError = true;
            made = new HeldSampler(await ChildProcesses.StartAsync(start), trace);
            using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
            limit.CancelAfter(Limit);
            if (await ChildProcesses.Output(made.process).ReadLineAsync(limit.Token) is not null)
            {
                (HeldSampler ready, made) = (made, null);
                return ready;
            }
            throw new ProfilingException(ProfilerWords.SamplerEnded(name, await made.WhyAsync()));
        }
        catch (Exception error) when (ChildFailures.Of(error) || error is FileNotFoundException or IOException)
        {
            throw new ProfilingException(ProfilerWords.SamplerNotStarted(name, SystemFailures.Of(error)), error);
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        {
            throw new ProfilingException(ProfilerWords.SamplerNotReady(name));
        }
        finally
        {
            if (made is not null)
            {
                await made.DisposeAsync();
            }
        }
    }

    /// <summary>Samples a program from now, until <see cref="Stop"/> or its end.</summary>
    public async Task SampleAsync(Process program)
    {
        sampled = program;
        StreamWriter input = ChildProcesses.Input(process);
        await input.WriteLineAsync(program.Id.ToString(CultureInfo.InvariantCulture));
        await input.FlushAsync();
        Ended = EndedAsync();
    }

    public void Stop() => ChildProcesses.CloseInput(process);

    /// <summary>What it said on its standard error of why it ended, else the code it ended with.</summary>
    private async Task<Words> WhyAsync()
    {
        string said = (await errors).Trim();
        await process.WaitForExitAsync();
        return said.Length > 0 ? Words.Verbatim(said) : ExitCodes.Words(process.ExitCode);
    }

    private async Task EndedAsync()
    {
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            LetGo();
            // What it recorded until then is a snapshot all the same, which says it is cut short.
            if (new FileInfo(trace) is not { Exists: true, Length: > 0 })
            {
                throw new ProfilingException(ProfilerWords.SamplerFailed(await WhyAsync()));
            }
        }
    }

    /// <summary>The program let go where the sampler ended other than by itself and left every thread of it held; where one runs,
    /// the sampler had let it go. What remains: a thread the program or a debugger had suspended itself keeps that, as the
    /// sampler's hold came on top of it, but a program each of whose threads was suspended so, while the sampler held none,
    /// would have them let go once.</summary>
    private void LetGo()
    {
        if (!OperatingSystem.IsWindows() || sampled is not { } held || !DotnetProcesses.Runs(held))
        {
            return;
        }
        using Process now = Process.GetProcessById(held.Id);
        if (now.Threads.Cast<ProcessThread>().All(IsHeld))
        {
            _ = Kernel32.ResumeProcess(held.SafeHandle);
        }
    }

    /// <summary>Whether a thread is held, by how many times it was as it is held once more, or has ended. What Windows says a
    /// thread waits for doesn't tell: one held as it reads a pipe waits for the pipe all the same.</summary>
    [SupportedOSPlatform("windows")]
    private static bool IsHeld(ProcessThread thread)
    {
        const uint SuspendResume = 0x2;
        nint opened = Kernel32.OpenThread(SuspendResume, false, (uint)thread.Id);
        if (opened == 0)
        {
            return true;
        }
        try
        {
            uint times = Kernel32.SuspendThread(opened);
            if (times != uint.MaxValue)
            {
                _ = Kernel32.ResumeThread(opened);
            }
            return times > 0;
        }
        finally
        {
            Kernel32.CloseHandle(opened);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0)
        {
            return;
        }
        if (DotnetProcesses.Runs(process))
        {
            await ChildProcesses.EndThroughInputAsync(process, TimeSpan.FromSeconds(10));
        }
        // Lets the program go where it was killed, and reads its end of the process.
        await Ended.Ended();
        process.Dispose();
    }
}
