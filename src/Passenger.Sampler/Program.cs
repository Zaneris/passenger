using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Microsoft.Diagnostics.Runtime;
using Passenger.Profiler;

namespace Passenger.Sampler;

/// <summary>Run as <c>Passenger.Sampler EVERY FILE</c> (and, by a test alone, what it does wrong, <see cref="HeldTraceWords.Ends"/>): says "ready" on its standard output, reads the program's id as a line of its
/// standard input, and records the program into FILE, holding it every EVERY milliseconds, until its standard input ends or
/// the program does. It exits with 0 then; with 1, why on its standard error, where it could not record.</summary>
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

    private static int Main(string[] arguments)
    {
        if (arguments is not [{ } often, { Length: > 0 } file, ..] || !int.TryParse(often, NumberStyles.None, CultureInfo.InvariantCulture, out int every) || every == 0)
        {
            Console.Error.WriteLine("Passenger.Sampler EVERY FILE: how many milliseconds apart, and the recording to write");
            return 2;
        }
        Recorder.Warm();
        Console.WriteLine("ready");
        if (!int.TryParse(Console.ReadLine(), NumberStyles.None, CultureInfo.InvariantCulture, out int id))
        {
            return 0;
        }
        using CancellationTokenSource over = new();
        Thread asked = new(() =>
        {
            while (Console.ReadLine() is not null)
            {
            }
            over.Cancel();
        }) { IsBackground = true, Name = "Asked to stop" };
        asked.Start();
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
            Stopwatch waited = Stopwatch.StartNew();
            while (!recorder.Attach())
            {
                if (program.HasExited || over.IsCancellationRequested)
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
