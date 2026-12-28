using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Diagnostics.Runtime;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.Sampler;

/// <summary>A program's threads recorded as they are caught (<see cref="HeldTraceWords"/>): all of them held at once, each stack
/// walked by .NET Framework's own debugging library, and let go, however a walk ends. A program held past
/// <see cref="Longest"/> is let go by a thread that only watches for it, which ends the recording and this process, as the walk
/// that took so long may never end.</summary>
[SupportedOSPlatform("windows")]
internal sealed class Recorder(Process program, TextWriter written, string? fault = null) : IDisposable
{
    /// <summary>The most frames a stack is walked to, which only endless recursion passes.</summary>
    private const int Deepest = 2000;

    /// <summary>How many times as long as it was held the program runs before it is held again, so never more than a fifth of its time,
    /// however many threads it has or slow the machine is.</summary>
    private const int RunsAfter = 4;

    /// <summary>The runtime's frames, as it names them, of a call out of .NET code. A thread in .NET's mode is in none: where its walk
    /// begins at one, it was caught in the runtime's own code, called by .NET code the walk doesn't find, as a window's
    /// handler that asks the time is, whose time would go to what called the window.</summary>
    private static readonly string[] LeavesDotnet = ["InlinedCallFrame", "NDirectMethodFrame", "ComPlusMethodFrame"];

    /// <summary>The look at which a test's fault comes.</summary>
    private const int FaultAt = 10;

    /// <summary>How much longer a test's slow look holds the program.</summary>
    private const int SlowMs = 40;

    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(5);

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Dictionary<ulong, int> methods = [];
    private readonly Dictionary<(int Method, int Il), int> places = [];
    private readonly Dictionary<string, int> stacks = new(StringComparer.Ordinal);
    private readonly HashSet<uint> named = [];
    private readonly StringBuilder told = new();
    private DataTarget? target;
    private ClrRuntime? runtime;

    /// <summary>When the program was held, by the clock, while it is; 0 while it runs.</summary>
    private long held;

    private bool begun;
    private bool closed;
    private int looks;

    /// <summary>The dump asked for, until it is taken between two looks.</summary>
    private string? dump;

    /// <summary>The dump being written, off the thread that looks.</summary>
    private Thread? writing;

    /// <summary>What a first hold would load meanwhile, loaded before any program is held.</summary>
    public static void Warm()
    {
        using DataTarget itself = DataTarget.CreateSnapshotAndAttach(Environment.ProcessId);
        _ = itself.ClrVersions.Length;
    }

    /// <summary>The recording of a program that ended before it could be looked at.</summary>
    public static void Nothing(TextWriter written)
    {
        written.WriteLine(HeldTraceWords.Heading);
        written.WriteLine($"{HeldTraceWords.End}\t0");
    }

    /// <summary>Whether the program has loaded .NET Framework, whose debugging library then reads it.</summary>
    public bool Attach()
    {
        DataTarget? found = null;
        try
        {
            found = DataTarget.AttachToProcess(program.Id, suspend: false);
            if (found.ClrVersions.FirstOrDefault(v => v.Flavor == ClrFlavor.Desktop) is not { } loaded)
            {
                return false;
            }
            runtime = ProgramRuntimes.Open(loaded);
            (target, found) = (found, null);
            return true;
        }
        catch (Exception early) when (early is ClrDiagnosticsException or ArgumentException or InvalidOperationException or IOException or Win32Exception)
        {
            // Its runtime is still starting, whose tables are read half made, or the program has ended, which the caller looks at.
            return false;
        }
        finally
        {
            found?.Dispose();
        }
    }

    public void Record(int every, CancellationToken over)
    {
        Begin();
        using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(over);
        Thread watching = new(() => Watch(ended.Token)) { IsBackground = true, Name = "Lets a program held too long go", Priority = ThreadPriority.AboveNormal };
        watching.Start();
        while (!ended.IsCancellationRequested && DotnetProcesses.Runs(program))
        {
            double began = clock.Elapsed.TotalMilliseconds;
            double heldMs = Take();
            if (Interlocked.Exchange(ref dump, null) is { } path)
            {
                heldMs += Clone(path);
            }
            double due = Math.Max(began + every, clock.Elapsed.TotalMilliseconds + RunsAfter * heldMs);
            // Again where Windows ends a wait early, by its own coarser clock.
            while (due - clock.Elapsed.TotalMilliseconds is var left and > 0 && !ended.Token.WaitHandle.WaitOne((int)Math.Ceiling(left)))
            {
            }
        }
    }

    public void End()
    {
        Begin();
        Close(HeldTraceWords.End);
        writing?.Join();
    }

    /// <summary>Asks for the program's heap in a file, answered on the standard output.</summary>
    public void Dump(string path) => dump = path;

    /// <summary>The program cloned here, between two looks and on their thread, so it is never held by both; the clone is written
    /// to the file while the looks go on. For how many milliseconds it was held.</summary>
    private double Clone(string path)
    {
        double at = clock.Elapsed.TotalMilliseconds;
        long began = Stopwatch.GetTimestamp();
        ProgramClone clone;
        try
        {
            clone = ProgramClone.Take(program.Id);
        }
        catch (Win32Exception refused)
        {
            Undumped(refused);
            return Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        }
        double heldMs = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        Tell($"{HeldTraceWords.Cloned}\t{Said(at)}\t{Said(heldMs)}");
        writing = new Thread(() =>
        {
            using (clone)
            {
                try
                {
                    if (fault == HeldTraceWords.EndsDumping)
                    {
                        using FileStream begun = File.Create(path);
                        begun.Write(new byte[4096]);
                        begun.Flush();
                        Fail();
                    }
                    clone.WriteHeapDump(path);
                    Console.WriteLine(HeldTraceWords.Dumped);
                }
                catch (Exception refused) when (refused is Win32Exception or IOException or UnauthorizedAccessException)
                {
                    Undumped(refused);
                }
            }
        }) { Name = "Writes the program's heap" };
        writing.Start();
        return heldMs;
    }

    private static void Undumped(Exception why) => Console.WriteLine($"{HeldTraceWords.Undumped}\t{why.Message.ReplaceLineEndings(" ")}");

    /// <summary>The recording's last line, after which nothing is written: a walk let go of may yet come back.</summary>
    private void Close(string how)
    {
        lock (told)
        {
            Tell($"{how}\t{Said(clock.Elapsed.TotalMilliseconds)}");
            closed = true;
            written.Flush();
        }
    }

    private void Tell(string line)
    {
        lock (told)
        {
            if (!closed)
            {
                written.WriteLine(line);
            }
        }
    }

    private void Begin()
    {
        if (!begun)
        {
            begun = true;
            Tell(HeldTraceWords.Heading);
            clock.Restart();
        }
    }

    private void Watch(CancellationToken ended)
    {
        while (!ended.WaitHandle.WaitOne(100))
        {
            if (Interlocked.Read(ref held) is > 0 and long since && Stopwatch.GetElapsedTime(since) > Longest && Interlocked.CompareExchange(ref held, 0, since) == since)
            {
                Kernel32.ResumeProcess(program.SafeHandle);
                Close(HeldTraceWords.GivenUp);
                Environment.Exit(0);
            }
        }
    }

    /// <summary>The program held once and each thread's stack taken, written once it is let go. For how many milliseconds it was held.</summary>
    private double Take()
    {
        List<(uint Thread, bool Finalizer, bool Pooled, List<(ClrMethod Method, ulong At)> Frames, ulong First)> caught = [];
        int unwalked = 0;
        long began = Stopwatch.GetTimestamp();
        double at = clock.Elapsed.TotalMilliseconds;
        if (Kernel32.SuspendProcess(program.SafeHandle) != 0)
        {
            // Ending.
            return 0;
        }
        Interlocked.Exchange(ref held, began);
        try
        {
            if (fault is HeldTraceWords.Ends or HeldTraceWords.Stays && ++looks == FaultAt)
            {
                Fail();
            }
            if (fault == HeldTraceWords.Slow)
            {
                Thread.Sleep(SlowMs);
            }
            runtime!.FlushCachedData();
            foreach (ClrThread thread in runtime.Threads.Where(t => t.IsAlive))
            {
                List<(ClrMethod, ulong)> frames = [];
                ulong first = 0;
                bool inDotnet = thread.GCMode == GCMode.Cooperative, begun = false, astray = false;
                foreach (ClrStackFrame frame in thread.EnumerateStackTrace(includeContext: false, Deepest))
                {
                    if (!begun)
                    {
                        begun = true;
                        astray = inDotnet && frame.FrameName is { } kind && LeavesDotnet.Any(leaves => kind.StartsWith(leaves, StringComparison.Ordinal));
                    }
                    if (frame.Method is { } method)
                    {
                        frames.Add((method, frame.InstructionPointer));
                        first = frame.StackPointer;
                    }
                }
                if (frames.Count > 0 && !astray)
                {
                    caught.Add((thread.OSThreadId, thread.IsFinalizer, thread.State.HasFlag(ClrThreadState.TS_TPWorkerThread), frames, first));
                    // Named while it is held: a method's code may be let go of after.
                    foreach ((ClrMethod method, _) in frames)
                    {
                        Number(method);
                    }
                }
                else if (inDotnet)
                {
                    // In .NET code, or it would be in the other mode, and not one frame of it found, or none of its innermost.
                    unwalked++;
                }
            }
        }
        catch (Exception unread) when (unread is ClrDiagnosticsException or InvalidOperationException or IOException or ArgumentException or NullReferenceException)
        {
            // Caught as its runtime changed what was read: this pass tells nothing of the threads after.
            unwalked++;
        }
        finally
        {
            if (Interlocked.Exchange(ref held, 0) != 0)
            {
                Kernel32.ResumeProcess(program.SafeHandle);
            }
        }
        double heldMs = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        StringBuilder pass = new(string.Create(CultureInfo.InvariantCulture, $"{HeldTraceWords.Pass}\t{Said(at)}\t{Said(heldMs)}\t{unwalked}"));
        foreach ((uint thread, bool finalizer, bool pooled, List<(ClrMethod Method, ulong At)> frames, ulong first) in caught)
        {
            if (named.Add(thread) && (finalizer || pooled))
            {
                Tell(string.Create(CultureInfo.InvariantCulture, $"{HeldTraceWords.Thread}\t{thread}\t{(finalizer ? ".NET Finalizer" : ".NET TP Worker")}"));
            }
            pass.Append(CultureInfo.InvariantCulture, $"\t{thread}:{Stack(frames)}:{first}");
        }
        lock (told)
        {
            Tell(pass.ToString());
            // Whole on the disk while the program runs, for a snapshot of it should this process end.
            if (!closed)
            {
                written.Flush();
            }
        }
        return heldMs;
    }

    private void Fail()
    {
        if (fault != HeldTraceWords.Stays)
        {
            using Process own = Process.GetCurrentProcess();
            Kernel32.TerminateProcess(own.SafeHandle, Kernel32.Killed);
        }
        Thread.Sleep(Timeout.Infinite);
    }

    private static string Said(double milliseconds) => milliseconds.ToString("0.###", CultureInfo.InvariantCulture);

    private int Number(ClrMethod method)
    {
        if (!methods.TryGetValue(method.MethodDesc, out int number))
        {
            methods[method.MethodDesc] = number = methods.Count;
            ClrModule? module = method.Type?.Module;
            Tell(string.Create(CultureInfo.InvariantCulture,
                $"{HeldTraceWords.Method}\t{number}\t{method.MetadataToken}\t{module?.Pdb?.Guid ?? Guid.Empty}\t{module?.Name}\t{method.Signature ?? $"{method.Type?.Name}.{method.Name}()"}"));
        }
        return number;
    }

    /// <summary>A stack's number, its places written the first time; a caller's place is that of the call it waits on.</summary>
    private int Stack(List<(ClrMethod Method, ulong At)> frames)
    {
        told.Clear();
        for (int i = 0; i < frames.Count; i++)
        {
            (ClrMethod method, ulong at) = frames[i];
            (int, int) place = (Number(method), Math.Max(-1, method.GetILOffset(i == 0 ? at : at - 1)));
            if (!places.TryGetValue(place, out int number))
            {
                places[place] = number = places.Count;
                Tell(string.Create(CultureInfo.InvariantCulture, $"{HeldTraceWords.Place}\t{number}\t{place.Item1}\t{place.Item2}"));
            }
            told.Append(CultureInfo.InvariantCulture, $"\t{number}");
        }
        string all = told.ToString();
        if (!stacks.TryGetValue(all, out int stack))
        {
            stacks[all] = stack = stacks.Count;
            Tell(string.Create(CultureInfo.InvariantCulture, $"{HeldTraceWords.Stack}\t{stack}{all}"));
        }
        return stack;
    }

    public void Dispose()
    {
        runtime?.Dispose();
        target?.Dispose();
    }
}
