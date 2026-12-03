namespace Passenger.Host;

/// <summary>The latest answers asked for, by key, at most <c>most</c> of them, the one least lately given let go first. A
/// kept answer is given again only where <c>holds</c> says what it read still stands, a check made outside the lock, so an
/// ask never waits on another key's check; its verdict is applied under the lock again, to that answer alone where another
/// ask has since kept a newer one. A key is kept once: an answer made for a key already kept takes its place.</summary>
internal sealed class KeptAnswers<T>(int most, Func<T, bool> holds)
    where T : class
{
    private readonly List<(string Key, T Answer)> kept = [];

    /// <summary>How many answers are kept.</summary>
    public int Count
    {
        get
        {
            lock (kept)
            {
                return kept.Count;
            }
        }
    }

    /// <summary>The key's kept answer where it still holds, else <paramref name="answer"/>'s, kept in its place.</summary>
    public T Take(string key, Func<T> answer)
    {
        T? found;
        lock (kept)
        {
            found = kept.Find(k => k.Key == key).Answer;
        }
        if (found is not null)
        {
            bool stands = holds(found);
            lock (kept)
            {
                int at = kept.FindIndex(k => ReferenceEquals(k.Answer, found));
                if (at >= 0)
                {
                    kept.RemoveAt(at);
                    if (stands)
                    {
                        kept.Add((key, found));
                    }
                }
            }
            if (stands)
            {
                return found;
            }
        }
        T made = answer();
        lock (kept)
        {
            kept.RemoveAll(k => k.Key == key);
            kept.Add((key, made));
            if (kept.Count > most)
            {
                kept.RemoveAt(0);
            }
        }
        return made;
    }
}
