namespace Passenger.Profiler;

/// <summary>A program asked by a line and answering by one, one question at a time: each reads its own answer, however many of those
/// who asked before it waited for theirs no longer.</summary>
internal sealed class AskedInTurn
{
    private readonly SemaphoreSlim turn = new(1, 1);

    /// <summary>The answer to a question, null where the program's output ended; <paramref name="cancel"/> gives up one not yet asked,
    /// never one that is.</summary>
    public async Task<string?> AskAsync(TextWriter input, TextReader output, string question, CancellationToken cancel)
    {
        await turn.WaitAsync(cancel);
        try
        {
            await input.WriteLineAsync(question);
            await input.FlushAsync(CancellationToken.None);
            return await output.ReadLineAsync();
        }
        finally
        {
            turn.Release();
        }
    }
}
