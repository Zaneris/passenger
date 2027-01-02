using System.Globalization;

namespace Passenger.WindowsForms;

/// <summary>The person's own times in English as Windows writes them, with a plain space before AM and PM. .NET has a narrow one there that doesn't break (U+202F), which what reads a file an app wrote may not know.
/// Windows was asked of every culture .NET has (Win32Asks, time-patterns): it has the plain one in each English and in no other, where the narrow one is its own too. A culture the app makes itself is .NET's.</summary>
internal static class EnglishTimes
{
    private const char Narrow = '\u202F';

    public static void Begin()
    {
        CultureInfo own = CultureInfo.CurrentCulture;
        if (OperatingSystem.IsWindows() || CultureInfo.DefaultThreadCurrentCulture is not null || own.TwoLetterISOLanguageName != "en" || !own.DateTimeFormat.LongTimePattern.Contains(Narrow))
        {
            return;
        }
        CultureInfo made = (CultureInfo)own.Clone();
        DateTimeFormatInfo format = made.DateTimeFormat;
        foreach (char kind in "tT")
        {
            format.SetAllDateTimePatterns([.. format.GetAllDateTimePatterns(kind).Select(Plain).Distinct()], kind);
        }
        (format.ShortTimePattern, format.LongTimePattern, format.FullDateTimePattern) = (Plain(own.DateTimeFormat.ShortTimePattern), Plain(own.DateTimeFormat.LongTimePattern), Plain(own.DateTimeFormat.FullDateTimePattern));
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.ReadOnly(made);
    }

    private static string Plain(string pattern) => pattern.Replace(Narrow, ' ');
}
