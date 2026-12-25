namespace Passenger.Win32;

/// <summary>Rows that stand by their words, as the system's own controls keep them where they are asked to.</summary>
internal static class Alphabet
{
    /// <summary>Where one goes among others that stand so already: behind those that say the same.</summary>
    public static int Behind<T>(List<T> rows, Func<T, string> words, string made, bool backwards = false)
    {
        (int low, int high) = (0, rows.Count);
        while (low < high)
        {
            int middle = (low + high) / 2, order = string.Compare(words(rows[middle]), made, StringComparison.CurrentCultureIgnoreCase);
            (low, high) = (backwards ? order >= 0 : order <= 0) ? (middle + 1, high) : (low, middle);
        }
        return low;
    }
}
