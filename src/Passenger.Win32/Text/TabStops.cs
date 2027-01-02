namespace Passenger.Win32;

/// <summary>Where a text goes on behind a tab, in pixels: at the next of some places, and past the last of them at the next of those all alike far apart. They are counted from
/// so far <paramref name="Before"/> the text.</summary>
internal sealed record TabStops(int Every, IReadOnlyList<int> Places, int Before = 0)
{
    /// <summary>The next stop past a place in the text.</summary>
    public int After(int at)
    {
        int from = at + Before;
        foreach (int place in Places)
        {
            if (place > from)
            {
                return place - Before;
            }
        }
        return (((from / Math.Max(1, Every)) + 1) * Math.Max(1, Every)) - Before;
    }
}
