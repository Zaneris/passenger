namespace Passenger.App.CSharp;

/// <summary>The latest of a kind of thing a person asks for at a place, a list of fixes or a card: a later ask of the kind
/// lets the one before it go, and one whose place the caret or the pointer has left before it opens opens nothing. Answers
/// that come late, as a load ends, so open the latest ask alone, where it was asked, never a queue played back. One per
/// kind; the window's thread.</summary>
internal sealed class LatestAsk
{
    private Ask? latest;

    /// <summary>An ask begun, standing while <paramref name="here"/> holds (the caret or the pointer where it was asked;
    /// none: wherever they go), the one before it let go.</summary>
    public Ask Begin(Func<bool>? here = null)
    {
        latest?.Stop();
        return latest = new Ask(here);
    }

    /// <summary>An ask answered as it begins (a card the window fills itself), open at once, the one before it let go.</summary>
    public void Opening()
    {
        latest?.Stop();
        latest = new Ask(null) { Opened = true };
    }

    /// <summary>Lets go of the latest ask, open or still waiting.</summary>
    public void LetGo() => latest?.Stop();

    /// <summary>The caret or the pointer moved: the ask still waiting is let go where its place no longer stands.</summary>
    public void Moved()
    {
        if (latest is { Opened: false } waiting && !waiting.Stands)
        {
            waiting.Stop();
        }
    }

    /// <summary>One ask: its token, cancelled once it is let go.</summary>
    internal sealed class Ask(Func<bool>? here)
    {
        private readonly CancellationTokenSource stop = new();

        public CancellationToken Token => stop.Token;

        public bool IsCancellationRequested => stop.IsCancellationRequested;

        /// <summary>Whether it has opened, past which its place no longer lets it go.</summary>
        public bool Opened { get; internal set; }

        /// <summary>Whether it is still asked where it was.</summary>
        public bool Stands => !stop.IsCancellationRequested && here?.Invoke() != false;

        public void Stop() => stop.Cancel();

        /// <summary>Whether it opens now, its answer come: where it still stands; let go where it does not.</summary>
        public bool Open()
        {
            if (!Stands)
            {
                Stop();
                return false;
            }
            Opened = true;
            return true;
        }
    }
}
