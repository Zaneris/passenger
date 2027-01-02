using System.Drawing;
using System.Globalization;
using System.Text;

namespace Passenger.FormsBrowser;

/// <summary>A color as an old page writes it in a tag (bgcolor="red"), read as every browser reads one, by the HTML standard's "rules for parsing a legacy color value": what is no color is one all the same, by those
/// of its letters that are digits. Told as Internet Explorer tells one, "#rrggbb".</summary>
internal static class PageColors
{
    private const int Parts = 3, Digits = 2, MostOfPart = 8, Longest = 128, Most = 0xFFFFFF;

    /// <summary>The color, or the one a page has that says none.</summary>
    public static string Read(string written, int otherwise)
    {
        string name = written.Trim(' ', '\t', '\n', '\f', '\r');
        return name.Length == 0 || name.Equals("transparent", StringComparison.OrdinalIgnoreCase) ? Told(otherwise) : Named(name) ?? Told(Parsed(name));
    }

    /// <summary>What an app gives as one, as the page is to have it: a number is the color itself, and one that is none says none.</summary>
    public static string Given(object? value) => value switch
    {
        null or DBNull => string.Empty,
        string text => text,
        int number => number is >= 0 and <= Most ? Told(number) : string.Empty,
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    private static string Told(int color) => $"#{color.ToString("x6", CultureInfo.InvariantCulture)}";

    private static string? Named(string name) => Color.FromName(name.Replace("grey", "gray", StringComparison.OrdinalIgnoreCase)) is { IsKnownColor: true, IsSystemColor: false } color ? Told(color.ToArgb() & Most) : null;

    private static int Parsed(string written)
    {
        if (written is ['#', _, _, _] && written[1..].All(char.IsAsciiHexDigit))
        {
            return int.Parse(string.Concat(written[1..].Select(digit => $"{digit}{digit}")), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        }
        StringBuilder digits = new();
        foreach (Rune letter in written.EnumerateRunes())
        {
            digits.Append(letter.IsBmp ? char.IsAsciiHexDigit((char)letter.Value) ? $"{(char)letter.Value}" : letter.Value == '#' && digits.Length == 0 ? "#" : "0" : "00");
        }
        string all = digits.ToString()[..Math.Min(Longest, digits.Length)];
        all = all.StartsWith('#') ? all[1..] : all;
        all = all.PadRight(Math.Max(Parts, (all.Length + Parts - 1) / Parts * Parts), '0');
        int length = all.Length / Parts, from = Math.Max(0, length - MostOfPart);
        string[] parts = [.. Enumerable.Range(0, Parts).Select(part => all.Substring(part * length, length)[from..])];
        while (parts[0].Length > Digits && parts.All(part => part[0] == '0'))
        {
            parts = [.. parts.Select(part => part[1..])];
        }
        return parts.Aggregate(0, (color, part) => (color << 8) | int.Parse(part[..Math.Min(Digits, part.Length)], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
    }
}
