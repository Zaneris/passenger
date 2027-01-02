namespace Passenger.Win32;

/// <summary>Rows that stand by their words, as the system's own controls keep them where they are asked to.</summary>
internal static class Alphabet
{
    public static int Order(string one, string other) => string.Compare(one, other, StringComparison.CurrentCultureIgnoreCase);

    /// <summary>Where one goes among others: behind those that say the same where they stand so already, and before the first that comes after it where they don't.</summary>
    public static int Behind<T>(List<T> rows, Func<T, string> words, string made, bool backwards = false, bool isSorted = true)
    {
        if (!isSorted)
        {
            return rows.FindIndex(each => Order(words(each), made) > 0) is >= 0 and int first ? first : rows.Count;
        }
        (int low, int high) = (0, rows.Count);
        while (low < high)
        {
            int middle = (low + high) / 2, order = Order(words(rows[middle]), made);
            (low, high) = (backwards ? order >= 0 : order <= 0) ? (middle + 1, high) : (low, middle);
        }
        return low;
    }
}
