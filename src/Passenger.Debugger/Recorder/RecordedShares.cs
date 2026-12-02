namespace Passenger.Debugger.Recorder;

/// <summary>How a recording shares the room it keeps moments in among the methods it records: where they hold more than
/// fits, a method holding more than its share lets its oldest go first, the room shared alike, so the thousands of calls of
/// one method (a query's lambda, a loop's helper) leave every call of a method called a few times within reach.</summary>
internal static class RecordedShares
{
    /// <summary>The most each method keeps so that all fit <paramref name="room"/>: a method holding less keeps all it holds,
    /// the others alike; <see cref="int.MaxValue"/> where all fit.</summary>
    public static int Cap(IEnumerable<int> held, int room)
    {
        int[] sorted = [.. held.Order()];
        long left = Math.Max(0, room);
        for (int i = 0; i < sorted.Length; i++)
        {
            int others = sorted.Length - i;
            if ((long)sorted[i] * others > left)
            {
                return (int)(left / others);
            }
            left -= sorted[i];
        }
        return int.MaxValue;
    }

    /// <summary>Which of the moments, oldest first, each by the method it is of, stay within <paramref name="room"/>: each
    /// method's newest, as many as its share (<see cref="Cap"/>).</summary>
    public static bool[] Kept(IReadOnlyList<long> methods, int room)
    {
        Dictionary<long, int> held = [];
        foreach (long method in methods)
        {
            held[method] = held.GetValueOrDefault(method) + 1;
        }
        int cap = Cap(held.Values, room);
        bool[] kept = new bool[methods.Count];
        held.Clear();
        for (int at = methods.Count - 1; at >= 0; at--)
        {
            int taken = held.GetValueOrDefault(methods[at]);
            if (taken < cap)
            {
                kept[at] = true;
                held[methods[at]] = taken + 1;
            }
        }
        return kept;
    }
}
