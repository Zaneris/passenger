using Passenger.Roslyn.Extension;

namespace Passenger.UnitTests.Roslyn;

/// <summary>What reads whole projects for the window's own sake waits only for the person's questions under way as it got
/// there (AskedFirst): at once with none, through each of those however often one is let go of, never for one begun after,
/// and no longer than its own asking lasts.</summary>
public sealed class AskedFirstTests
{
    [Fact]
    public async Task A_reader_waits_only_for_the_questions_under_way_as_it_got_there()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Assert.True(AskedFirst.AnsweredAsync(cancel).IsCompleted, "With no question being answered a reader waited");
        IDisposable first = AskedFirst.Asking();
        IDisposable second = AskedFirst.Asking();
        Task waiting = AskedFirst.AnsweredAsync(cancel);
        first.Dispose();
        first.Dispose();
        Assert.False(waiting.IsCompleted, "A reader went on while the second of two questions was still being answered: the first, let go of twice, counted twice");
        using (CancellationTokenSource given = CancellationTokenSource.CreateLinkedTokenSource(cancel))
        {
            Task up = AskedFirst.AnsweredAsync(given.Token);
            given.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => up);
        }
        IDisposable later = AskedFirst.Asking();
        second.Dispose();
        await waiting.WaitAsync(cancel);
        Assert.False(AskedFirst.AnsweredAsync(cancel).IsCompleted, "A reader that came while a question was under way went on before it was answered");
        later.Dispose();
        Assert.True(AskedFirst.AnsweredAsync(cancel).IsCompleted, "A reader waits though every question has been answered");
    }
}
