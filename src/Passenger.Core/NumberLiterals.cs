namespace Passenger.Core;

/// <summary>A number as code writes it, in the languages whose numbers are digits, a point, letters (a suffix, hex digits,
/// an exponent's e) and the sign after an exponent: where one starts and where it ends.</summary>
public static class NumberLiterals
{
    /// <summary>Whether a number starts at a place: a digit, or a point before one.</summary>
    public static bool Starts(string text, int at) => char.IsAsciiDigit(text[at]) || text[at] == '.' && at + 1 < text.Length && char.IsAsciiDigit(text[at + 1]);

    /// <summary>Where the number starting at a place ends.</summary>
    public static int End(string text, int at)
    {
        while (at < text.Length && (char.IsAsciiLetterOrDigit(text[at]) || text[at] == '.' || text[at] is '+' or '-' && text[at - 1] is 'e' or 'E'))
        {
            at++;
        }
        return at;
    }
}
