namespace Passenger.Win32;

/// <summary>Numbers kept as runs of those that follow one another, so a million rows chosen at once cost no more than one.</summary>
internal sealed class Runs
{
    private readonly List<(int From, int To)> runs = [];

    /// <summary>How many numbers there are in them.</summary>
    public int Count { get; private set; }

    public bool Holds(int number) => After(number) is > 0 and int next && runs[next - 1].To >= number;

    /// <summary>The first number past one that is among them; -1 where none is.</summary>
    public int Next(int after)
    {
        int next = After(after + 1);
        return next > 0 && runs[next - 1].To > after ? after + 1 : next < runs.Count ? runs[next].From : -1;
    }

    public void Add(int from, int to)
    {
        // Those it touches become one with it.
        int first = After(from - 1), last = After(to + 1);
        first -= first > 0 && runs[first - 1].To >= from - 1 ? 1 : 0;
        if (first < last)
        {
            (from, to) = (Math.Min(from, runs[first].From), Math.Max(to, runs[last - 1].To));
        }
        Replace(first, last, (from, to), null);
    }

    public void Remove(int from, int to)
    {
        int first = After(from - 1), last = After(to);
        first -= first > 0 && runs[first - 1].To >= from ? 1 : 0;
        if (first < last)
        {
            (int begins, int ends) = (runs[first].From, runs[last - 1].To);
            Replace(first, last, begins < from ? (begins, from - 1) : null, ends > to ? (to + 1, ends) : null);
        }
    }

    public void Clear()
    {
        runs.Clear();
        Count = 0;
    }

    /// <summary>The first run that begins after a number.</summary>
    private int After(int number)
    {
        (int low, int high) = (0, runs.Count);
        while (low < high)
        {
            int middle = (low + high) / 2;
            (low, high) = runs[middle].From <= number ? (middle + 1, high) : (low, middle);
        }
        return low;
    }

    private void Replace(int first, int last, (int From, int To)? one, (int From, int To)? other)
    {
        for (int i = first; i < last; i++)
        {
            Count -= runs[i].To - runs[i].From + 1;
        }
        runs.RemoveRange(first, last - first);
        if (other is { } behind)
        {
            Put(behind);
        }
        if (one is { } before)
        {
            Put(before);
        }

        void Put((int From, int To) run)
        {
            runs.Insert(first, run);
            Count += run.To - run.From + 1;
        }
    }
}
