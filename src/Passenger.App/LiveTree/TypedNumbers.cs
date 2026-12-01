using System.Globalization;
using System.Text;

namespace Passenger.App.LiveTree;

/// <summary>The numbers a value typed for a vector, a color or a rectangle of a game's node holds, as its engine writes one
/// or a person types it: parentheses, a type's letters and each part's name up to its colon passed over
/// (<c>(1, 2)</c>, <c>RGBA(1, 0, 0, 1)</c>, <c>origin: (0, 0)</c>), the rest numbers separated by commas.</summary>
public static class TypedNumbers
{
    /// <summary>The numbers <paramref name="text"/> holds, in turn; null where a part is no number.</summary>
    public static List<double>? Of(string text)
    {
        StringBuilder numbersOnly = new();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsAsciiLetter(c) && c is not ('e' or 'E') || c == '_')
            {
                // A part's name ("origin:") is passed over up to its colon; an exponent's e stays with its number.
                int colon = text.IndexOf(':', i);
                i = colon < 0 ? i : colon;
                continue;
            }
            if (c is not ('(' or ')'))
            {
                numbersOnly.Append(c);
            }
        }
        List<double> numbers = [];
        foreach (string part in numbersOnly.ToString().Split(',', StringSplitOptions.TrimEntries))
        {
            if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            {
                return null;
            }
            numbers.Add(number);
        }
        return numbers;
    }
}
