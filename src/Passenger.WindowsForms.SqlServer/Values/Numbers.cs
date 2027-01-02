using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>Exact numbers as the store holds them: a money's ten-thousandths and a decimal of up to 18 digits as a whole number of its
/// last place, a longer one as such a number's 16 bytes, highest first and its sign turned, so that bytes in order are numbers in
/// order. Nothing of them is ever a binary fraction.</summary>
internal static partial class Numbers
{
    private const int DigitsInLong = 18, LongBytes = 16;

    public static BigInteger Power(int places) => BigInteger.Pow(10, places);

    /// <summary>How many places after the point an exact type's numbers have.</summary>
    public static int Places(SqlType type) => type.IsMoney ? 4 : type.Scale;

    /// <summary>A stored value as a whole number of its type's last place.</summary>
    public static BigInteger Whole(object value) => value switch
    {
        long number => number,
        byte[] bytes => (BigInteger)(BinaryPrimitives.ReadInt128BigEndian(bytes) ^ Int128.MinValue),
        _ => throw new InvalidDataException(value.GetType().Name),
    };

    /// <summary>The number as the store holds it in a decimal type; null where it has more digits than that takes.</summary>
    public static object? Decimal(BigInteger number, SqlType type)
    {
        if (BigInteger.Abs(number) >= Power(type.Precision))
        {
            return null;
        }
        if (type.Precision <= DigitsInLong)
        {
            return (long)number;
        }
        byte[] bytes = new byte[LongBytes];
        BinaryPrimitives.WriteInt128BigEndian(bytes, (Int128)number ^ Int128.MinValue);
        return bytes;
    }

    /// <summary>A number of so many places with another count of them, half of the last rounded away from nothing or, where
    /// <paramref name="cuts"/>, what is past it left off.</summary>
    public static BigInteger Scaled(BigInteger number, int places, int wanted, bool cuts = false)
    {
        if (wanted >= places)
        {
            return number * Power(wanted - places);
        }
        BigInteger by = Power(places - wanted), kept = BigInteger.DivRem(number, by, out BigInteger rest);
        return !cuts && BigInteger.Abs(rest) * 2 >= by ? kept + number.Sign : kept;
    }

    /// <summary>A sum of two values already in the type they meet in; its answer's type is <paramref name="answer"/>.</summary>
    public static object? Answer(char sign, object? one, object? other, SqlType a, SqlType b, SqlType answer)
    {
        if (one is null || other is null)
        {
            return null;
        }
        if (answer.IsFloat)
        {
            (double x, double y) = ((double)one, (double)other);
            double z = sign switch { '+' => x + y, '-' => x - y, '*' => x * y, _ => y == 0 ? throw SqlFault.ByZero() : x / y };
            z = answer.Kind == SqlKind.Real ? (float)z : z;
            return double.IsFinite(z) ? z : throw SqlFault.Overflow(answer.Name);
        }
        (BigInteger m, BigInteger n) = (Whole(one), Whole(other));
        if (sign is '/' or '%' && n.IsZero)
        {
            throw SqlFault.ByZero();
        }
        if (answer.IsWhole)
        {
            return InRange(sign switch { '+' => m + n, '-' => m - n, '*' => m * n, '/' => m / n, '%' => BigInteger.Remainder(m, n), '&' => m & n, '|' => m | n, _ => m ^ n }, answer);
        }
        if (answer.IsMoney)
        {
            return InRange(sign switch { '+' => m + n, '-' => m - n, '*' => Scaled(m * n, 8, 4), '/' => m * Power(4) / n, _ => BigInteger.Remainder(m, n) }, answer);
        }
        int most = Math.Max(a.Scale, b.Scale);
        BigInteger made = sign switch
        {
            '+' => Scaled(Scaled(m, a.Scale, most) + Scaled(n, b.Scale, most), most, answer.Scale),
            '-' => Scaled(Scaled(m, a.Scale, most) - Scaled(n, b.Scale, most), most, answer.Scale),
            '*' => Scaled(m * n, a.Scale + b.Scale, answer.Scale),
            '/' => m * Power(answer.Scale + b.Scale) / (n * Power(a.Scale)),
            _ => Scaled(BigInteger.Remainder(Scaled(m, a.Scale, most), Scaled(n, b.Scale, most)), most, answer.Scale),
        };
        return Decimal(made, answer) ?? throw SqlFault.Overflow("numeric");
    }

    /// <summary>A whole number, or a money's, in the room its type has.</summary>
    public static object InRange(BigInteger number, SqlType type)
    {
        (long low, long high) = Range(type.Kind);
        return number >= low && number <= high ? (long)number : throw SqlFault.Overflow(type.Name);
    }

    public static (long Low, long High) Range(SqlKind kind) => kind switch
    {
        SqlKind.Bit => (0, 1),
        SqlKind.TinyInt => (byte.MinValue, byte.MaxValue),
        SqlKind.SmallInt => (short.MinValue, short.MaxValue),
        SqlKind.Int or SqlKind.SmallMoney => (int.MinValue, int.MaxValue),
        _ => (long.MinValue, long.MaxValue),
    };

    /// <summary>A number's figures with its point: <c>-0.50</c>.</summary>
    public static string Text(BigInteger number, int places)
    {
        string figures = BigInteger.Abs(number).ToString(CultureInfo.InvariantCulture).PadLeft(places + 1, '0');
        return $"{(number.Sign < 0 ? "-" : string.Empty)}{figures[..^places]}{(places > 0 ? "." : string.Empty)}{figures[^places..]}";
    }

    /// <summary>A text's number and how many places it has; false where it is none.</summary>
    public static bool TryRead(ReadOnlySpan<char> text, out BigInteger number, out int places)
    {
        (number, places) = (default, 0);
        text = text.Trim(' ');
        ReadOnlySpan<char> figures = text.Length > 0 && text[0] is '+' or '-' ? text[1..].TrimStart(' ') : text;
        int point = figures.IndexOf('.');
        string all = point < 0 ? figures.ToString() : string.Concat(figures[..point], figures[(point + 1)..]);
        if (all.Length == 0 || all.AsSpan().ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }
        places = point < 0 ? 0 : figures.Length - point - 1;
        number = BigInteger.Parse(all, NumberStyles.None, CultureInfo.InvariantCulture) * (text[0] == '-' ? -1 : 1);
        return true;
    }

    /// <summary>A text's money: a sign and a currency's before the figures, commas anywhere among them, blanks around and tabs after all, and nothing at all
    /// for nothing. False where it is none.</summary>
    public static bool TryMoney(string text, out BigInteger number, out int places)
    {
        (number, places) = (default, 0);
        Match read = Money().Match(text);
        if (!read.Success)
        {
            return false;
        }
        string whole = read.Groups["whole"].Value.Replace(",", string.Empty, StringComparison.Ordinal), parts = read.Groups["parts"].Value.Replace(",", string.Empty, StringComparison.Ordinal);
        places = parts.Length;
        number = BigInteger.Parse($"0{whole}{parts}", NumberStyles.None, CultureInfo.InvariantCulture) * (read.Groups["sign"].Value.Contains('-', StringComparison.Ordinal) ? -1 : 1);
        return true;
    }

    /// <summary>No blank is given back: shared out between its runs in every way, a long text of blanks that is no money would take minutes.</summary>
    [GeneratedRegex(@"^(?> *)(?<sign>[+-](?> *)\p{Sc}?|\p{Sc}(?> *)[+-]?|)(?> *)(?<whole>[0-9,]*)(\.(?<parts>[0-9,]*))?\s*\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture)]
    private static partial Regex Money();

    /// <summary>A text's binary fraction, its power of ten after an e or a d, tabs before it and blanks around; false where it is none, or larger than one can be.</summary>
    public static bool TryFloat(string text, out double number) => double.TryParse(text.TrimStart().TrimEnd(' ').Replace('d', 'e').Replace('D', 'e'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);

    /// <summary>A binary fraction's first 17 figures, as a whole number of so many places.</summary>
    public static (BigInteger Number, int Places) Figures(double value)
    {
        string text = value.ToString("E16", CultureInfo.InvariantCulture);
        int mark = text.IndexOf('E', StringComparison.Ordinal), power = int.Parse(text[(mark + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        BigInteger figures = BigInteger.Parse(text[..mark].Replace(".", string.Empty, StringComparison.Ordinal), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return power > 16 ? (figures * Power(power - 16), 0) : (figures, 16 - power);
    }

    /// <summary>A binary fraction with one figure before its point and so many after it, and its power of ten, as the styles of CONVERT have it.</summary>
    public static string Text(double value, int places) => value.ToString($"e{places.ToString(CultureInfo.InvariantCulture)}", CultureInfo.InvariantCulture);

    /// <summary>A binary fraction as SQL Server writes it by itself: six figures, a power of three from a million on and below a ten-thousandth.</summary>
    public static string Text(double value)
    {
        if (value == 0)
        {
            return double.IsNegative(value) ? "-0" : "0";
        }
        string[] parts = value.ToString("E5", CultureInfo.InvariantCulture).Split('E');
        int power = int.Parse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        return power is < -4 or > 5
            ? string.Create(CultureInfo.InvariantCulture, $"{Bare(parts[0])}e{(power < 0 ? '-' : '+')}{Math.Abs(power):000}")
            : Bare(double.Parse(value.ToString("E5", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture).ToString("F" + (5 - power).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

        static string Bare(string figures) => figures.Contains('.', StringComparison.Ordinal) ? figures.TrimEnd('0').TrimEnd('.') : figures;
    }
}
