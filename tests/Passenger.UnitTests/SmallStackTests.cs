namespace Passenger.UnitTests;

/// <summary>Pooled <see cref="SmallStack"/> workers carry each caller's own <see cref="ExecutionContext"/> and never
/// leak ambient <see cref="AsyncLocal{T}"/> values across callers, including when execution context flow is suppressed.</summary>
public sealed class SmallStackTests
{
    [Fact]
    public void Pooled_workers_isolate_caller_execution_contexts_including_when_flow_is_suppressed()
    {
        AsyncLocal<string?> tag = new();

        tag.Value = "first";
        string? seenFirst = null;
        SmallStack.Run(() =>
        {
            seenFirst = tag.Value;
            tag.Value = "mutated";
        });
        Assert.Equal("first", seenFirst);
        Assert.Equal("first", tag.Value);

        tag.Value = "second";
        string? seenSecond = null;
        SmallStack.Run(() => seenSecond = tag.Value);
        Assert.Equal("second", seenSecond);

        // Two consecutive suppressed-flow calls must not share ambient values through the reused worker thread.
        string? seenAfterSuppressed = "unexpected";
        using (ExecutionContext.SuppressFlow())
        {
            SmallStack.Run(() => tag.Value = "leaked");
            SmallStack.Run(() => seenAfterSuppressed = tag.Value);
        }
        Assert.Null(seenAfterSuppressed);
    }
}
