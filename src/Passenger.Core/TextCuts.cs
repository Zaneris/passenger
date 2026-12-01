using System.Globalization;

namespace Passenger.Core;

/// <summary>A text cut short where it runs long, as Passenger shows one: at most so many characters, its end marked, cut at
/// a whole character, so neither a surrogate pair nor a letter and its marks are split. Framework-free and linked into the
/// inspectors and the project host.</summary>
public static class TextCuts
{
    /// <summary>A text as it is where it holds at most <paramref name="longest"/> characters, else as much of it as fits
    /// before <paramref name="mark"/> within them, cut at a whole character.</summary>
    public static string To(string text, int longest, string mark = "…")
    {
        if (text.Length <= longest)
        {
            return text;
        }
        int room = Math.Max(0, longest - mark.Length);
        int end = 0;
        while (end < text.Length && end + StringInfo.GetNextTextElementLength(text.AsSpan(end)) is var next && next <= room)
        {
            end = next;
        }
        return text[..end] + mark;
    }
}
