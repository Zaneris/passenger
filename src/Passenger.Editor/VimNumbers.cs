using System.Globalization;

namespace Passenger.Editor;

/// <summary>CTRL-A and CTRL-X: a number of a line found and added to as Vim's 'nrformats' "bin,hex" reads it, decimal
/// with a minus sign before it, hexadecimal after 0x and binary after 0b, each as wide as it was where it began with a
/// zero, hexadecimal and binary wrapping as unsigned 64-bit numbers.</summary>
public static class VimNumbers
{
    /// <summary>A number found on a line: where it begins (its sign for a decimal), where its digits begin and end, its base.</summary>
    public readonly record struct Found(int Start, int Digits, int End, int Base);

    /// <summary>The number CTRL-A takes from a cursor at column <paramref name="at"/>: a hexadecimal one it stands in (on
    /// its 0, its x or a digit of it), a decimal one it stands on with its minus sign, that one read as binary where 0b
    /// comes before its digits, else the first after the cursor; null where none is there.</summary>
    public static Found? AtCursor(string line, int at)
    {
        if (at >= line.Length)
        {
            return null;
        }
        char c = line[at];
        if (c is 'x' or 'X' && at > 0 && line[at - 1] == '0' && at + 1 < line.Length && char.IsAsciiHexDigit(line[at + 1]))
        {
            return At(line, at - 1, line.Length);
        }
        if (char.IsAsciiHexDigit(c))
        {
            int back = at;
            while (back > 0 && char.IsAsciiHexDigit(line[back - 1]))
            {
                back--;
            }
            if (back >= 2 && line[back - 2] == '0' && line[back - 1] is 'x' or 'X')
            {
                return new Found(back - 2, back - 2, Run(line, back, line.Length, char.IsAsciiHexDigit), 16);
            }
            if (line[back] == '0' && back + 2 < line.Length && line[back + 1] is 'x' or 'X' && char.IsAsciiHexDigit(line[back + 2]))
            {
                return At(line, back, line.Length);
            }
        }
        if (char.IsAsciiDigit(c))
        {
            int back = at;
            while (back > 0 && char.IsAsciiDigit(line[back - 1]))
            {
                back--;
            }
            if (back >= 2 && line[back - 2] == '0' && line[back - 1] is 'b' or 'B' && line[back] is '0' or '1')
            {
                return new Found(back - 2, back - 2, Run(line, back, line.Length, b => b is '0' or '1'), 2);
            }
            return Signed(line, At(line, back, line.Length)!.Value);
        }
        if (c is 'b' or 'B' && at > 0 && line[at - 1] == '0' && at + 1 < line.Length && line[at + 1] is '0' or '1')
        {
            return At(line, at - 1, line.Length);
        }
        for (int i = at + 1; i < line.Length; i++)
        {
            if (char.IsAsciiDigit(line[i]))
            {
                return Signed(line, At(line, i, line.Length)!.Value);
            }
        }
        return null;
    }

    /// <summary>The first number beginning within columns <paramref name="from"/> to <paramref name="end"/> of a line, as
    /// visual mode's CTRL-A takes it from a stretch, a minus sign before a decimal taken only where the stretch holds it.</summary>
    public static Found? FirstIn(string line, int from, int end)
    {
        for (int i = from; i < end; i++)
        {
            if (At(line, i, end) is { } number)
            {
                return number.Base == 10 && i - 1 >= from && line[i - 1] == '-' ? number with { Start = i - 1 } : number;
            }
        }
        return null;
    }

    /// <summary>A decimal number with the minus sign before it, if one is.</summary>
    private static Found Signed(string line, Found number) =>
        number.Base == 10 && number.Digits > 0 && line[number.Digits - 1] == '-' ? number with { Start = number.Digits - 1 } : number;

    /// <summary>The number whose prefix or digits begin at <paramref name="i"/>: 0x and hexadecimal digits, 0b and binary
    /// digits, else a run of decimal digits; null where no digit is there.</summary>
    private static Found? At(string line, int i, int end)
    {
        if (!char.IsAsciiDigit(line[i]))
        {
            return null;
        }
        if (line[i] == '0' && i + 2 < end)
        {
            char kind = line[i + 1];
            if (kind is 'x' or 'X' && char.IsAsciiHexDigit(line[i + 2]))
            {
                return new Found(i, i, Run(line, i + 2, end, char.IsAsciiHexDigit), 16);
            }
            if (kind is 'b' or 'B' && line[i + 2] is '0' or '1')
            {
                return new Found(i, i, Run(line, i + 2, end, c => c is '0' or '1'), 2);
            }
        }
        return new Found(i, i, Run(line, i, end, char.IsAsciiDigit), 10);
    }

    private static int Run(string line, int from, int end, Func<char, bool> takes)
    {
        int i = from;
        while (i < end && takes(line[i]))
        {
            i++;
        }
        return i;
    }

    /// <summary>The number <paramref name="number"/> of <paramref name="line"/> with <paramref name="amount"/> added, as Vim
    /// writes it: a decimal's sign come or gone, its width kept where it began with a zero; a hexadecimal's letters in the
    /// case of its rightmost letter, else <paramref name="upper"/>, which is set from it; prefixes kept.</summary>
    public static string Added(string line, Found number, long amount, ref bool upper)
    {
        if (number.Base == 10)
        {
            string digits = line[number.Digits..number.End];
            bool negative = number.Start < number.Digits;
            ulong magnitude = ulong.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture);
            (bool resultNegative, ulong result) = Signed(negative, magnitude, amount);
            string written = result.ToString(CultureInfo.InvariantCulture);
            if (digits.Length > 1 && digits[0] == '0')
            {
                written = written.PadLeft(digits.Length, '0');
            }
            return (resultNegative && result != 0 ? "-" : string.Empty) + written;
        }
        string prefix = line.Substring(number.Digits, 2);
        string old = line[(number.Digits + 2)..number.End];
        ulong value = number.Base == 16
            ? ulong.Parse(old, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
            : Convert.ToUInt64(old, 2);
        ulong sum = unchecked(value + (ulong)amount);
        string text = number.Base == 16 ? sum.ToString("x", CultureInfo.InvariantCulture) : Convert.ToString(unchecked((long)sum), 2);
        if (number.Base == 16)
        {
            for (int i = old.Length - 1; i >= 0; i--)
            {
                if (char.IsAsciiLetter(old[i]))
                {
                    upper = char.IsAsciiLetterUpper(old[i]);
                    break;
                }
            }
            text = upper ? text.ToUpperInvariant() : text;
        }
        return prefix + text.PadLeft(old.Length, '0');
    }

    /// <summary>A signed magnitude with <paramref name="amount"/> added: its sign and magnitude after.</summary>
    private static (bool Negative, ulong Magnitude) Signed(bool negative, ulong magnitude, long amount)
    {
        bool down = amount < 0;
        ulong by = down ? unchecked((ulong)(-amount)) : (ulong)amount;
        if (negative == down)
        {
            return (negative, unchecked(magnitude + by));
        }
        return magnitude >= by ? (negative, magnitude - by) : (!negative, by - magnitude);
    }
}
