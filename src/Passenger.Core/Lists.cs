namespace Passenger.Core;

/// <summary>Lists compared item by item, with no enumerator made, as a key's own path compares what it kept.</summary>
public static class Lists
{
    /// <summary>Whether two lists hold equal items in the same order.</summary>
    public static bool Same<T>(IReadOnlyList<T> a, IReadOnlyList<T> b)
    {
        if (ReferenceEquals(a, b))
        {
            return true;
        }
        if (a.Count != b.Count)
        {
            return false;
        }
        EqualityComparer<T> equal = EqualityComparer<T>.Default;
        for (int i = 0; i < a.Count; i++)
        {
            if (!equal.Equals(a[i], b[i]))
            {
                return false;
            }
        }
        return true;
    }
}
