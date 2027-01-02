namespace Passenger.Win32;

/// <summary>Work begun that nobody waits for: what it fails with is in the log, where it would else be told to no one.</summary>
internal static class Unawaited
{
    public static void Observe(Task work) => _ = work.ContinueWith(static failed => Failures.Tell($"work nobody waited for failed: {failed.Exception!.InnerException}"),
        CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
}
