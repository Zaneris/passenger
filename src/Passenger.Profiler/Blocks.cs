namespace Passenger.Profiler;

/// <summary>What is added one by one, kept in blocks of one size (2 to the <c>shift</c> items): nothing is copied as it
/// grows, nor more held than a block past what was added. Read in place by its index, or taken from the first block on,
/// each let go as it is taken.</summary>
internal sealed class Blocks<T>(int shift = 16)
{
    private readonly int mask = (1 << shift) - 1;
    private T[]?[] blocks = new T[]?[64];
    private int taken;

    public int Count { get; private set; }

    public ref T this[int at] => ref blocks[at >> shift]![at & mask];

    public void Add(T item)
    {
        int block = Count >> shift;
        if ((Count & mask) == 0)
        {
            if (block == blocks.Length)
            {
                Array.Resize(ref blocks, blocks.Length * 2);
            }
            blocks[block] = new T[1 << shift];
        }
        blocks[block]![Count++ & mask] = item;
    }

    /// <summary>Keeps the first <paramref name="count"/> items, letting go of every block past them.</summary>
    public void Cut(int count)
    {
        for (int block = ((count + mask) >> shift); block < blocks.Length && blocks[block] is not null; block++)
        {
            blocks[block] = null;
        }
        Count = Math.Min(Count, count);
    }

    /// <summary>The next block not yet taken, what was added of it, let go of here; false once all are taken.</summary>
    public bool TryTake(out ArraySegment<T> items)
    {
        int from = taken << shift;
        if (from >= Count)
        {
            items = default;
            return false;
        }
        items = new ArraySegment<T>(blocks[taken]!, 0, Math.Min(1 << shift, Count - from));
        blocks[taken++] = null;
        return true;
    }

    /// <summary>What is kept of all that was added, each item in the place <paramref name="kept"/> gives it (below zero,
    /// nowhere), the blocks let go one by one as they are read.</summary>
    public T[] Kept(int[] kept, int live)
    {
        T[] made = new T[live];
        int at = 0;
        while (TryTake(out ArraySegment<T> items))
        {
            foreach (T item in items)
            {
                if (kept[at++] is var place and >= 0)
                {
                    made[place] = item;
                }
            }
        }
        return made;
    }

    /// <summary>All that was added as one array of its length, the blocks let go one by one as they are copied.</summary>
    public T[] Settled()
    {
        T[] all = new T[Count];
        int at = 0;
        while (TryTake(out ArraySegment<T> items))
        {
            items.CopyTo(all, at);
            at += items.Count;
        }
        return all;
    }
}
