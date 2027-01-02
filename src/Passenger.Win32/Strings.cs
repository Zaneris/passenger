namespace Passenger.Win32;

/// <summary>Text given back through a buffer of the caller's.</summary>
internal static unsafe class Strings
{
    /// <summary>Writes as much of a text as a buffer of so many characters holds, its end after it; how many characters of it.</summary>
    public static int Put(string text, char* into, int most)
    {
        if (into == null || most <= 0)
        {
            return 0;
        }
        int length = Math.Min(text.Length, most - 1);
        text.AsSpan(0, length).CopyTo(new Span<char>(into, most));
        into[length] = '\0';
        return length;
    }
}
