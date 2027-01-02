namespace Passenger.Win32;

/// <summary>How far each of many reaches, for the farthest of them to be known as some come and go without a look at the others.</summary>
internal sealed class Reaches
{
    private readonly SortedSet<int> all = [];
    private readonly Dictionary<int, int> counts = [];

    public int Farthest => all.Max;

    public void Add(int reach)
    {
        all.Add(reach);
        counts[reach] = counts.GetValueOrDefault(reach) + 1;
    }

    public void Remove(int reach)
    {
        if (--counts[reach] == 0)
        {
            counts.Remove(reach);
            all.Remove(reach);
        }
    }

    public void Clear()
    {
        all.Clear();
        counts.Clear();
    }
}
