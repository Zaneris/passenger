using System.Runtime.CompilerServices;

namespace Passenger.Core;

/// <summary>A value made of a list once for each list (the newest .NET a project's frameworks target), as a stream of
/// landings asks it again and again of lists that mostly stand: made again where the list no longer holds what it was made
/// of, item for item, as a list may be changed in place. Any thread.</summary>
public sealed class ListKept<TItem, TValue>(Func<IReadOnlyList<TItem>, TValue> make) where TItem : class
{
    private readonly ConditionalWeakTable<IReadOnlyList<TItem>, Kept> made = new();

    /// <summary>The value made of <paramref name="list"/>, made again where the list differs.</summary>
    public TValue Of(IReadOnlyList<TItem> list)
    {
        if (made.TryGetValue(list, out Kept? kept) && kept.Holds(list))
        {
            return kept.Value;
        }
        TItem[] of = [.. list];
        Kept now = new(of, make(of));
        made.AddOrUpdate(list, now);
        return now.Value;
    }

    private sealed class Kept(TItem[] of, TValue value)
    {
        public TValue Value { get; } = value;

        /// <summary>Whether the list holds what it was made of, item for item.</summary>
        public bool Holds(IReadOnlyList<TItem> list)
        {
            if (list.Count != of.Length)
            {
                return false;
            }
            for (int i = 0; i < of.Length; i++)
            {
                if (!ReferenceEquals(list[i], of[i]))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
