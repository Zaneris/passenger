using Passenger.Profiler;

namespace Passenger.UnitTests.Profiler;

/// <summary>A helper asked by lines, as the sampler of a .NET Framework program is for its heap (#3990): each who asks reads the answer
/// to their own question, whoever gave up waiting before them.</summary>
public sealed class AskedInTurnTests
{
    [Fact]
    public async Task Each_question_reads_its_own_answer_though_the_one_before_was_given_up()
    {
        StringWriter asked = new();
        Answers answers = new();
        AskedInTurn turn = new();
        Task<string?> first = turn.AskAsync(asked, answers, "first", TestContext.Current.CancellationToken);
        // Whoever asked waits no longer; the helper writes its answer all the same.
        Task<string?> second = turn.AskAsync(asked, answers, "second", TestContext.Current.CancellationToken);
        using CancellationTokenSource giving = new();
        Task<string?> never = turn.AskAsync(asked, answers, "never", giving.Token);
        await giving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => never);
        Assert.Equal($"first{Environment.NewLine}", asked.ToString());

        answers.Give("first's");
        Assert.Equal("first's", await first);
        answers.Give("second's");
        Assert.Equal("second's", await second);
        Assert.Equal(string.Join(Environment.NewLine, "first", "second", string.Empty), asked.ToString());
    }

    /// <summary>An output whose lines are read as they are given, and which refuses two reads at once, as a process's does.</summary>
    private sealed class Answers : TextReader
    {
        private readonly System.Threading.Channels.Channel<string> lines = System.Threading.Channels.Channel.CreateUnbounded<string>();
        private int reading;

        public void Give(string line) => lines.Writer.TryWrite(line);

        public override async Task<string?> ReadLineAsync()
        {
            if (Interlocked.Exchange(ref reading, 1) == 1)
            {
                throw new InvalidOperationException("The stream is currently in use by a previous operation on the stream.");
            }
            try
            {
                return await lines.Reader.ReadAsync();
            }
            finally
            {
                Interlocked.Exchange(ref reading, 0);
            }
        }
    }
}
