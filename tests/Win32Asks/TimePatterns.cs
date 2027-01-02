using System.Globalization;

namespace Win32Asks;

/// <summary>How .NET writes a time in each culture as it has it on the system: the long and the short pattern and the words for the half of a day, with each space that isn't a plain one by its number.</summary>
internal static class TimePatterns
{
    public static void Ask()
    {
        foreach (CultureInfo culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures).OrderBy(each => each.Name, StringComparer.Ordinal))
        {
            DateTimeFormatInfo format = culture.DateTimeFormat;
            Program.Tell(culture.Name, Spelled($"{format.LongTimePattern} | {format.ShortTimePattern} | {format.AMDesignator} | {format.PMDesignator} | {format.FullDateTimePattern}"));
        }
    }

    private static string Spelled(string text) => string.Concat(text.Select(letter => char.IsWhiteSpace(letter) && letter != ' ' ? $"<{(int)letter:X4}>" : $"{letter}"));
}
