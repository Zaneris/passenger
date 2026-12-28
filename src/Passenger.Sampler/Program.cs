using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Diagnostics.Runtime;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.Sampler;

/// <summary>Run as <c>Passenger.Sampler EVERY FILE</c> (and, by a test alone, what it does wrong, <see cref="HeldTraceWords.Ends"/>): says "ready" on its standard output, reads the program's id as a line of its
/// standard input, and records the program into FILE, holding it every EVERY milliseconds, until its standard input ends or
/// the program does, a line meanwhile asking for its heap in a file (<see cref="HeldTraceWords.Dump"/>). It exits with 0 then;
/// with 1, why on its standard error, where it could not record. As <c>Passenger.Sampler read DUMP</c> it reads such a file.</summary>
[SupportedOSPlatform("windows")]
internal static class Program
{
    /// <summary>How long a program is waited for to load .NET Framework, which one of no .NET code never does.</summary>
    private static readonly TimeSpan Loading = TimeSpan.FromSeconds(30);

    /// <summary>A program by its id; null for one that has ended already.</summary>
    private static Process? Running(int id)
    {
        try
        {
            return Process.GetProcessById(id);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Reads a dump of a program of this process's processor, with .NET Framework's own debugging library, and writes its heap,
    /// or why it isn't read, to the standard output.</summary>
    private static int Heap(string dump)
    {
        using Stream output = StandardOutput.Take(StandardOutput.Unnamed);
        try
        {
            HeapGraph graph = HeapGraph.Read(dump);
            HeapWire.WriteSnapshot(output, new MemorySnapshot(new KeptSnapshots(), 1, DateTime.Now, graph, TimeSpan.Zero, new SnapshotPhases(TimeSpan.Zero, graph.Walked, graph.Analysed), []));
        }
        catch (HeapUnreadableException)
        {
            return HeldTraceWords.CaughtCollecting;
        }
        catch (Exception unread) when (unread is ProfilerFailure or ClrDiagnosticsException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
        {
            HeapWire.WriteFailure(output, SystemFailures.Of(unread));
        }
        return 0;
    }

    private static int Main(string[] arguments)
    {
        if (arguments is [HeldTraceWords.Read, { Length: > 0 } dump])
        {
            return Heap(dump);
        }
        if (arguments is not [{ } often, { Length: > 0 } file, ..] || !int.TryParse(often, NumberStyles.None, CultureInfo.InvariantCulture, out int every) || every == 0)
        {
            Console.Error.WriteLine($"Passenger.Sampler EVERY FILE: how many milliseconds apart, and the recording to write; or {HeldTraceWords.Read} DUMP");
            return 2;
        }
        Recorder.Warm();
        Console.WriteLine("ready");
        if (!int.TryParse(Console.ReadLine(), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
        {
            return 0;
        }
        using CancellationTokenSource over = new();
        try
        {
            using StreamWriter written = new(file, append: false);
            using Process? program = Running(id);
            if (program is null)
            {
                Recorder.Nothing(written);
                return 0;
            }
            using Recorder recorder = new(program, written, arguments.ElementAtOrDefault(2));
            Thread asked = new(() =>
            {
                while (Console.ReadLine() is { } line)
                {
                    if (line.Split('\t') is [HeldTraceWords.Dump, { Length: > 0 } dump])
                    {
                        recorder.Dump(dump);
                    }
                }
                over.Cancel();
            }) { IsBackground = true, Name = "Asked for a dump or to stop" };
            asked.Start();
            Stopwatch waited = Stopwatch.StartNew();
            while (!recorder.Attach())
            {
                if (!DotnetProcesses.Runs(program) || over.IsCancellationRequested)
                {
                    recorder.End();
                    return 0;
                }
                if (waited.Elapsed > Loading)
                {
                    Console.Error.WriteLine("The program loaded no .NET Framework");
                    return 1;
                }
                Thread.Sleep(1);
            }
            recorder.Record(every, over.Token);
            recorder.End();
            return 0;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or ClrDiagnosticsException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}
