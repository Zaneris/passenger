namespace Passenger.Core;

/// <summary>A tree walked as its text or view lists it, each node before what it holds, with a stack of its own, so no
/// tree is too deep for the thread walking it.</summary>
public static class Trees
{
    /// <summary>The roots and every node they hold, in order, each before its children.</summary>
    public static IEnumerable<T> DepthFirst<T>(IEnumerable<T> roots, Func<T, IReadOnlyList<T>> children)
    {
        Stack<T> left = new(roots.Reverse());
        while (left.TryPop(out T? node))
        {
            yield return node;
            IReadOnlyList<T> held = children(node);
            for (int i = held.Count - 1; i >= 0; i--)
            {
                left.Push(held[i]);
            }
        }
    }
}
