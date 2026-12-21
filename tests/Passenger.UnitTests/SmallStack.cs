using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace Passenger.UnitTests;

/// <summary>Work on a stack a third of the thread pool's, where a reader of deep text is held to leave room: a reader that
/// runs out ends the process, the test run with it, as it would end the IDE.</summary>
internal static class SmallStack
{
    private const int Size = 512 * 1024;

    private static readonly ConcurrentBag<Worker> DefaultWorkers = [];

    public static void Run(Action work)
    {
        if (!DefaultWorkers.TryTake(out Worker? worker))
        {
            worker = new Worker(Size);
        }
        try
        {
            worker.Run(work);
        }
        finally
        {
            DefaultWorkers.Add(worker);
        }
    }

    /// <summary>Work on a stack of <paramref name="size"/> bytes.</summary>
    public static void Run(int size, Action work)
    {
        if (size == Size)
        {
            Run(work);
            return;
        }
        ExceptionDispatchInfo? failed = null;
        Thread thread = new(() =>
        {
            try
            {
                work();
            }
            catch (Exception failure)
            {
                failed = ExceptionDispatchInfo.Capture(failure);
            }
        }, size);
        thread.Start();
        thread.Join();
        failed?.Throw();
    }

    /// <summary>A reusable background thread with a fixed stack size so repeated calls avoid OS thread creation.</summary>
    private sealed class Worker
    {
        private readonly AutoResetEvent start = new(false);
        private readonly AutoResetEvent done = new(false);
        private Action? current;
        private ExecutionContext? context;
        private ExceptionDispatchInfo? failed;

        public Worker(int size)
        {
            using (ExecutionContext.SuppressFlow())
            {
                Thread thread = new(Loop, size) { IsBackground = true, Name = "SmallStack worker" };
                thread.Start();
            }
        }

        public void Run(Action work)
        {
            current = work;
            context = ExecutionContext.Capture();
            failed = null;
            start.Set();
            done.WaitOne();
            ExceptionDispatchInfo? error = failed;
            current = null;
            context = null;
            failed = null;
            error?.Throw();
        }

        private void Loop()
        {
            // Captured once on the clean worker thread so callers with suppressed flow still run in an isolated context.
            ExecutionContext? clean = ExecutionContext.Capture();
            while (true)
            {
                start.WaitOne();
                try
                {
                    if ((context ?? clean) is { } run)
                    {
                        ExecutionContext.Run(run, static state => ((Action)state!)(), current);
                    }
                    else
                    {
                        current!();
                    }
                }
                catch (Exception failure)
                {
                    failed = ExceptionDispatchInfo.Capture(failure);
                }
                done.Set();
            }
        }
    }
}
