namespace Passenger.Dap;

/// <summary>How a long run of values (an array's elements, a list's items, a dictionary's entries) opens in Variables, in
/// every debugger alike: past <see cref="Most"/> it opens to ranges, each the least power of <see cref="Most"/> long that
/// leaves at most <see cref="Most"/> of them, so a range opens to ranges again until they hold values: 10,000,000 open to
/// 10 ranges of 1,000,000, each to 100 of 10,000, each to 100 of 100.</summary>
public static class ValueRanges
{
    /// <summary>The most rows one level of a run of values opens to.</summary>
    public const int Most = 100;

    /// <summary>How long each range is that a run of <paramref name="length"/> values splits into.</summary>
    public static ulong Size(ulong length)
    {
        ulong size = Most;
        while ((length + size - 1) / size > Most)
        {
            size *= Most;
        }
        return size;
    }

    /// <summary>The ranges a run of <paramref name="count"/> values from <paramref name="first"/> splits into, each by its
    /// first value and how many it holds, the last holding the rest; none for a run of <see cref="Most"/> or fewer, whose
    /// values are listed themselves.</summary>
    public static IEnumerable<(ulong First, ulong Count)> Of(ulong first, ulong count)
    {
        if (count <= Most)
        {
            yield break;
        }
        ulong size = Size(count);
        for (ulong start = first; start < first + count; start += size)
        {
            yield return (start, Math.Min(size, first + count - start));
        }
    }

    /// <summary>A range's row's name, by the indices of its first and last values as the row of each names it: [100..199].</summary>
    public static string Name(string first, string last) => $"[{first}..{last}]";
}
