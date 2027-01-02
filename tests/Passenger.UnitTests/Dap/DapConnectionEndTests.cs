using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using Passenger.Dap;

namespace Passenger.UnitTests.Dap;

/// <summary>A debugger's connection that goes after the window that asked something of it.</summary>
public sealed class DapConnectionEndTests
{
    /// <summary>A window closed while Stop waits for its answer takes its loop along, so what waits there never goes on: the answer's failure,
    /// once the connection closes, is left for no finalizer, whose report would be an error of the IDE's own.</summary>
    [Fact]
    public async Task A_sessions_last_requests_that_fail_once_their_asker_is_gone_are_left_for_no_finalizer_to_report()
    {
        List<string> reported = [];
        EventHandler<UnobservedTaskExceptionEventArgs> finalized = (_, e) =>
        {
            lock (reported)
            {
                reported.AddRange(e.Exception.InnerExceptions.OfType<DapException>().Select(error => error.Message));
            }
        };
        TaskScheduler.UnobservedTaskException += finalized;
        try
        {
            await AskedThenGone();
            // The thread that handed the loop what it dropped may hold it on its stack for a moment yet.
            for (int i = 0; i < 20; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Yield();
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= finalized;
        }

        lock (reported)
        {
            Assert.True(reported.Count == 0, $"Requests whose window had gone were left for the finalizer, which the IDE reports as its own error: {string.Join("; ", reported)}");
        }
    }

    /// <summary>Asks both of a session's last requests from a loop that runs nothing more, then closes the connection; holds nothing of them.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task AskedThenGone()
    {
        Pipe answers = new();
        await using DapConnection connection = new(answers.Reader.AsStream(), Stream.Null);
        connection.Start();
        SynchronizationContext? own = SynchronizationContext.Current;
        GoneLoop gone = new();
        SynchronizationContext.SetSynchronizationContext(gone);
        Task asked = Asks(connection);
        SynchronizationContext.SetSynchronizationContext(own);
        await answers.Writer.CompleteAsync();
        await connection.Completion;
        await gone.Dropped.WaitAsync(TestContext.Current.CancellationToken);
        Assert.False(asked.IsCompleted, "The asker went on, though its loop runs nothing more");
    }

    private static async Task Asks(DapConnection connection)
    {
        Task disconnects = connection.RequestAtEndAsync(DapCommands.Disconnect, new DisconnectArguments());
        await connection.RequestAtEndAsync<TerminateResponse>(DapCommands.Terminate, new TerminateArguments());
        await disconnects;
    }

    /// <summary>A window's loop once the window has gone: what is posted to it never runs.</summary>
    private sealed class GoneLoop : SynchronizationContext
    {
        private readonly TaskCompletionSource dropped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Done once something was posted to it.</summary>
        public Task Dropped => dropped.Task;

        public override void Post(SendOrPostCallback d, object? state) => dropped.TrySetResult();
    }
}
