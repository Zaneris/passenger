using Passenger.Core;

namespace Passenger.UnitTests.Core;

/// <summary>Work shared by key (<see cref="SharedWork{TKey, T}"/>): asks at once take one task, an ask that stops waiting
/// leaves it to the rest, an ended task is taken again only where it stands, until forgotten or an ask anew, and unheld
/// work ends whatever becomes of its first asker's thread. Each task ends when the test says.</summary>
public class SharedWorkTests
{
    [Fact]
    public Task Work_shared_by_key_runs_once_for_every_ask_and_is_let_go_only_by_the_last() => Cases.AllAsync(
        ("Asks at once take one task and one that stops waiting leaves it to the rest", Asks_at_once_take_one_task_and_one_that_stops_waiting_leaves_it_to_the_rest),
        ("An ended task is taken again only where it stands and one that does not is begun anew", An_ended_task_is_taken_again_only_where_it_stands_and_one_that_does_not_is_begun_anew),
        ("Without stands a task that ended is never taken again", Without_stands_a_task_that_ended_is_never_taken_again),
        ("A task that stands is begun anew once forgotten", A_task_that_stands_is_begun_anew_once_forgotten),
        ("An ask anew begins the work again though a task stands, and the asks after take that one", An_ask_anew_begins_the_work_again_though_a_task_stands_and_the_asks_after_take_that_one),
        ("Unheld work ends for every asker though the first ones thread never runs again", Unheld_work_ends_for_every_asker_though_the_first_ones_thread_never_runs_again),
        ("A fault no ask waits for any more is left for no finalizer to report", A_fault_no_ask_waits_for_any_more_is_left_for_no_finalizer_to_report));

    private async Task Asks_at_once_take_one_task_and_one_that_stops_waiting_leaves_it_to_the_rest()
    {
        SharedWork<string, string> shared = new(comparer: StringComparer.Ordinal);
        TaskCompletionSource<string> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int begun = 0;
        Func<Task<string>> work = () =>
        {
            Interlocked.Increment(ref begun);
            return answer.Task;
        };

        Task<string> first = shared.Take("bootstrap.min.css", work);
        Task<string> second = shared.Take("bootstrap.min.css", work);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first.WaitAsync(new CancellationToken(canceled: true)));
        Task<string> third = shared.Take("bootstrap.min.css", work);
        answer.SetResult(".btn{}");

        Assert.Equal(".btn{}", await third);
        Assert.True(ReferenceEquals(first, second) && ReferenceEquals(first, third) && begun == 1,
            $"Three asks at once, the first giving up, began the work {begun} times, so a download would be made once for each");
    }

    private async Task An_ended_task_is_taken_again_only_where_it_stands_and_one_that_does_not_is_begun_anew()
    {
        SharedWork<string, string> shared = new(task => task.IsCompletedSuccessfully, StringComparer.Ordinal);
        int begun = 0;
        Task<string> Fails() => Interlocked.Increment(ref begun) == 1 ? Task.FromException<string>(new HttpRequestException("offline")) : Task.FromResult("{}");

        await Assert.ThrowsAsync<HttpRequestException>(() => shared.Take("schema.json", Fails));
        Task<string> again = shared.Take("schema.json", Fails);
        Assert.Equal("{}", await again);
        Task<string> kept = shared.Take("schema.json", Fails);

        Assert.True(ReferenceEquals(again, kept) && begun == 2,
            $"After a failed and a good download the work was begun {begun} times, so a failure is never tried again or a schema had is downloaded anew");
    }

    private async Task Without_stands_a_task_that_ended_is_never_taken_again()
    {
        SharedWork<string, string> shared = new(comparer: StringComparer.Ordinal);
        int begun = 0;
        Task<string> Work() => Task.FromResult($"download {Interlocked.Increment(ref begun)}");

        Assert.Equal("download 1", await shared.Take("bootstrap.min.css", Work));

        Assert.Equal("download 2", await shared.Take("bootstrap.min.css", Work));
    }

    private async Task A_task_that_stands_is_begun_anew_once_forgotten()
    {
        SharedWork<string, string> shared = new(task => task.IsCompletedSuccessfully, StringComparer.Ordinal);
        int begun = 0;
        Task<string> Work() => Task.FromResult($"10.0.{Interlocked.Increment(ref begun)}");

        Assert.Equal("10.0.1", await shared.Take("/src/app", Work));
        shared.Forget();

        Assert.True(await shared.Take("/src/app", Work) == "10.0.2", "An SDK named before one was installed is still the folder's once told to forget it");
    }

    private async Task An_ask_anew_begins_the_work_again_though_a_task_stands_and_the_asks_after_take_that_one()
    {
        SharedWork<string, string> shared = new(task => task.IsCompletedSuccessfully, StringComparer.Ordinal);
        int begun = 0;
        Task<string> Work() => Task.FromResult($"Xcode 27.{Interlocked.Increment(ref begun)}");

        Assert.Equal("Xcode 27.1", await shared.Take("net11.0-ios", Work));
        Task<string> anew = shared.Take("net11.0-ios", Work, anew: true);
        Assert.Equal("Xcode 27.2", await anew);

        Assert.True(ReferenceEquals(anew, shared.Take("net11.0-ios", Work)) && begun == 2,
            $"An ask anew and one after it began the work {begun} times in all, so what was asked again is not what the next asker gets");
    }

    /// <summary>The SDK asked of a folder whose only asker gave up (a Run stopped as it starts), the folder then deleted: the
    /// work's fault, heard by no ask, never reaches the process's unobserved faults, which the IDE reports as its own error.</summary>
    private async Task A_fault_no_ask_waits_for_any_more_is_left_for_no_finalizer_to_report()
    {
        InvalidOperationException gone = new("dotnet --version was not run in /src/Hello, which is not there");
        bool reported = false;
        EventHandler<UnobservedTaskExceptionEventArgs> finalized = (_, e) => reported |= e.Exception.InnerExceptions.Contains(gone);
        TaskScheduler.UnobservedTaskException += finalized;
        try
        {
            await AskedThenLeft(gone);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= finalized;
        }

        Assert.False(reported, "The shared work's fault, which its one asker had stopped waiting for, was left for the finalizer: the IDE reports it as an error of its own");
    }

    /// <summary>Asks for work, waits, stops waiting, then fails the work: what ends once it has, holding nothing of it.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static Task AskedThenLeft(Exception fault)
    {
        SharedWork<string, string> shared = new(task => task.IsCompletedSuccessfully, StringComparer.Ordinal, unheld: true);
        TaskCompletionSource<string> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<string> asked = shared.Take("/src/Hello", () => answer.Task);
        using CancellationTokenSource leaving = new();
        Task waited = asked.WaitAsync(leaving.Token);
        leaving.Cancel();
        answer.SetException(fault);
        return Task.WhenAll(asked.Ended(), waited.Ended());
    }

    /// <summary>The first asker's thread runs nothing posted to it, as a headless test's thread once its test is over.</summary>
    private async Task Unheld_work_ends_for_every_asker_though_the_first_ones_thread_never_runs_again()
    {
        SharedWork<string, string> shared = new(task => task.IsCompletedSuccessfully, StringComparer.Ordinal, unheld: true);
        TaskCompletionSource<string> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        SynchronizationContext? own = SynchronizationContext.Current;
        NeverRuns never = new();
        SynchronizationContext.SetSynchronizationContext(never);
        Task<string> first;
        try
        {
            first = shared.Take("/src/app", () => answer.Task);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(own);
        }
        Task<string> second = shared.Take("/src/app", () => answer.Task);
        answer.SetResult("10.0.404");

        Assert.True(await Task.WhenAny(second, never.Posted) == second,
            "The work's end was posted to its first asker's thread, which never runs again, so every asker waits for its answer for good");
        Assert.True(ReferenceEquals(first, second) && await second == "10.0.404", "A second asker was given work of its own, so the SDK would be asked twice at once");
    }

    /// <summary>A thread's context that runs nothing posted to it, saying when something is.</summary>
    private sealed class NeverRuns : SynchronizationContext
    {
        private readonly TaskCompletionSource posted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Posted => posted.Task;

        public override void Post(SendOrPostCallback d, object? state) => posted.TrySetResult();
    }
}
