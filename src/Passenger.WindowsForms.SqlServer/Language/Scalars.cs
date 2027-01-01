using System.Collections.Concurrent;
using System.Globalization;
using System.Numerics;
using System.Text;
using Passenger.WindowsForms.SqlServer.Store;

namespace Passenger.WindowsForms.SqlServer.Language;

/// <summary>What the functions a statement is made of do, on values as the store holds them.</summary>
internal static class Scalars
{
    private static readonly ConcurrentDictionary<string, SqlType> Types = new(StringComparer.Ordinal);

    /// <summary>A row's values in one text, each just as it was: what kind it is, how long, and its bytes.</summary>
    private static string Packed(object?[] row)
    {
        using MemoryStream all = new();
        using BinaryWriter to = new(all);
        foreach (object? each in row)
        {
            byte[] bytes = each switch { null => [], long whole => BitConverter.GetBytes(whole), double number => BitConverter.GetBytes(number), string text => Units.Wide(text), _ => (byte[])each };
            to.Write((byte)(each switch { null => 0, long => 1, double => 2, string => 3, _ => 4 }));
            to.Write(bytes.Length);
            to.Write(bytes);
        }
        return Convert.ToBase64String(all.GetBuffer(), 0, (int)all.Length);
    }

    private static object? Unpacked(string row, int at)
    {
        ReadOnlySpan<byte> all = Convert.FromBase64String(row);
        while (true)
        {
            (byte kind, int length) = (all[0], BitConverter.ToInt32(all[1..]));
            ReadOnlySpan<byte> own = all.Slice(5, length);
            if (at-- == 0)
            {
                return kind switch { 0 => null, 1 => BitConverter.ToInt64(own), 2 => BitConverter.ToDouble(own), 3 => Units.Wide(own), _ => own.ToArray() };
            }
            all = all[(5 + length)..];
        }
    }

    private static SqlType Type(object? text) => Types.GetOrAdd((string)text!, SqlType.Read);

    /// <summary>Gives a connection the functions and orders its statements name.</summary>
    public static void AddTo(Sqlite store)
    {
        store.AddOrder("s_wide", static (one, other) => Collation.Compare(one, other, isWide: true));
        store.AddOrder("s_narrow", static (one, other) => Collation.Compare(one, other, isWide: false));
        store.Add("s_cast", static given => Conversions.To(given[0], Type(given[1]), Type(given[2]), (int)(long)given[3]!));
        store.Add("s_try", static given => Tried(given));
        store.Add("s_sum", static given => Numbers.Answer(((string)given[0]!)[0], given[1], given[2], Type(given[3]), Type(given[4]), Type(given[5])));
        store.Add("s_days", static given => Days(given));
        store.Add("s_like", static given => given[0] is string text && given[1] is string pattern ? Collation.IsLike(text, pattern, given[2] is string escape ? escape[0] : null, given[3] is 1L) ? 1L : 0L : null);
        store.Add("s_rows", static given => given[0] is long and >= 0 ? given[0] : throw Rows((long?)given[0], given[1] is 1L));
        store.Add("s_row", static given => Packed(given));
        store.Add("s_field", static given => given[0] is string row ? Unpacked(row, (int)(long)given[1]!) : null);
        store.Add("s_newid", static _ => Conversions.Ordered(Guid.NewGuid().ToByteArray()), isSteady: false);
        store.AddOfGroup("s_one", static () => new Only());
        store.Add("s_call", static given => given.AsSpan(2).Contains(null) ? null : Call((string)given[0]!, given[1] is 1L, given.AsSpan(2)));
    }

    /// <summary>What is said of a number of rows that is none, or less than nothing.</summary>
    public static SqlFault Rows(long? count, bool isOffset) => (count is null, isOffset) switch
    {
        (true, true) => new(SqlFault.NoOffset, "The number of rows provided for a OFFSET clause must be an integer.", 15),
        (true, false) => new(SqlFault.NoTop, "A TOP or FETCH clause contains an invalid value.", 15),
        (false, true) => new(SqlFault.NegativeOffset, "The offset specified in a OFFSET clause may not be negative.", 15),
        (false, false) => new(SqlFault.NegativeTop, "A TOP N or FETCH rowcount value may not be negative.", 15),
    };

    private static object? Tried(object?[] given)
    {
        try
        {
            return Conversions.To(given[0], Type(given[1]), Type(given[2]), (int)(long)given[3]!);
        }
        catch (SqlFault)
        {
            return null;
        }
    }

    /// <summary>A datetime and so many days, or two of them, as days since 1900.</summary>
    private static object? Days(object?[] given)
    {
        if (given[1] is null || given[2] is null)
        {
            return null;
        }
        SqlType type = Type(given[3]);
        (long one, long other) = ((long)given[1]!, (long)given[2]!);
        long made = given[0] is "+" ? one + other : one - other;
        return Moments.OfDays(Moments.Days(made, type.Kind), type.Kind) is null ? throw SqlFault.Overflow(type.Name) : made;
    }

    private static object? Call(string name, bool isWide, ReadOnlySpan<object?> given)
    {
        string text = given.Length > 0 ? given[0] as string ?? string.Empty : string.Empty;
        int Number(ReadOnlySpan<object?> all, int i) => (int)(long)all[i]!;
        switch (name)
        {
            case "LEN":
                return (long)text.TrimEnd(' ').Length;
            case "DATALENGTH":
                return given[0] is byte[] bytes ? bytes.Length : text.Length * (isWide ? 2L : 1L);
            case "SUBSTRING":
                return Cut(given[0]!, Number(given, 1), Number(given, 2));
            case "LEFT" or "RIGHT":
                int length = Number(given, 1);
                return length < 0 ? throw NoLength() : length >= text.Length ? text : name == "LEFT" ? text[..length] : text[^length..];
            case "UPPER":
                return isWide ? Collation.Upper(text) : Collation.Narrow(Collation.Upper(text));
            case "LOWER":
                return isWide ? Collation.Lower(text) : Collation.Narrow(Collation.Lower(text));
            case "LTRIM":
                return text.TrimStart(' ');
            case "RTRIM":
                return text.TrimEnd(' ');
            case "TRIM":
                return text.Trim(' ');
            case "REVERSE":
                return new string([.. text.Reverse()]);
            case "REPLACE":
                return Collation.Replace(text, (string)given[1]!, (string)given[2]!, isWide) is var full && full.Length > Number(given, 3) ? full[..Number(given, 3)] : full;
            case "CHARINDEX":
                return Collation.Find((string)given[1]!, text, Number(given, 2) - 1, isWide) is { Length: > 0 } found ? found.At + 1L : 0L;
            case "PATINDEX":
                return (long)Collation.Place((string)given[1]!, text, isWide);
            case "REPLICATE":
                int times = Number(given, 1), most = Number(given, 2);
                return times < 0 ? null : text.Length == 0 ? text : new StringBuilder().Insert(0, text, (int)Math.Min(times, (long)most / text.Length + 1)) is var all && all.Length > most ? all.ToString(0, most) : all.ToString();
            case "SPACE":
                return Number(given, 0) < 0 ? null : new string(' ', Math.Min(Number(given, 0), SqlType.Longest));
            case "STUFF":
                (int start, int left) = (Number(given, 1), Number(given, 2));
                return start < 1 || start > text.Length || left < 0 ? null : string.Concat(text.AsSpan(0, start - 1), (string)given[3]!, text.AsSpan((int)Math.Min(text.Length, start - 1L + left)));
            case "CHAR":
                return Number(given, 0) is >= 0 and <= 255 and var code ? Collation.Western.GetString([(byte)code]) : null;
            case "NCHAR":
                return Number(given, 0) is >= 0 and <= char.MaxValue and var letter ? ((char)letter).ToString() : null;
            case "ASCII":
                return text.Length == 0 ? null : (long)Collation.Western.GetBytes(text, 0, 1)[0];
            case "UNICODE":
                return text.Length == 0 ? null : (long)text[0];
            case "STR":
                return Figures((double)given[0]!, Number(given, 1), Number(given, 2));
            case "QUOTENAME":
                return $"[{text.Replace("]", "]]", StringComparison.Ordinal)}]";
            case "ISNUMERIC":
                return IsNumber(text) ? 1L : 0L;
            case "ISDATE":
                return Moments.Parse(text, SqlKind.DateTime, 0, out _) is { } moment && Moments.Keep(moment, SqlType.DateTime) is not null && text.Trim(' ').Length > 0 ? 1L : 0L;
            case "ABS" or "SIGN" or "CEILING" or "FLOOR":
                return Of(name, given[0]!, Type(given[1]));
            case "ROUND":
                return Round(given[0]!, Number(given, 1), Number(given, 2) != 0, Type(given[3]));
            case "POWER":
                return Finite(Math.Pow((double)given[0]!, (double)given[1]!));
            case "SQRT":
                return Finite(Math.Sqrt((double)given[0]!));
            case "SQUARE":
                return Finite((double)given[0]! * (double)given[0]!);
            case "EXP":
                return Finite(Math.Exp((double)given[0]!));
            case "LOG":
                return Finite(Math.Log((double)given[0]!));
            case "LOG10":
                return Finite(Math.Log10((double)given[0]!));
            case "SIN":
                return Math.Sin((double)given[0]!);
            case "COS":
                return Math.Cos((double)given[0]!);
            case "TAN":
                return Math.Tan((double)given[0]!);
            case "DATEADD":
                SqlType type = Type(given[3]);
                return Added((string)given[0]!, (long)given[1]!, given[2]!, type) ?? throw new SqlFault(517, $"Adding a value to a '{type.Name}' column caused an overflow.");
            case "DATEDIFF" when text == IsoWeek:
                throw new SqlFault(9806, $"The datepart {text} is not supported by date function datediff.");
            case "DATEDIFF":
                long between = Moments.Between((string)given[0]!, Moments.Read(given[1]!, Type(given[2]).Kind), Moments.Read(given[3]!, Type(given[4]).Kind));
                return between is >= int.MinValue and <= int.MaxValue ? between
                    : throw new SqlFault(535, "The datediff function resulted in an overflow. The number of dateparts separating two date/time instances is too large. Try to use datediff with a less precise datepart.");
            case "DATEPART" or "DATENAME" when Type(given[2]).Kind is SqlKind.Time && !IsOfClock(text) || Type(given[2]).Kind is SqlKind.Date && IsOfClock(text) && name == "DATEPART":
                throw NoPart(text, name, Type(given[2]));
            case "DATEPART":
                return Moments.Part(text, Moments.Read(given[1]!, Type(given[2]).Kind));
            case "DATENAME":
                DateTime named = Moments.Read(given[1]!, Type(given[2]).Kind);
                return text switch { "month" => named.ToString("MMMM", CultureInfo.InvariantCulture), "weekday" => named.DayOfWeek.ToString(), _ => Moments.Part(text, named).ToString(CultureInfo.InvariantCulture) };
            case "EOMONTH":
                DateTime month = Moments.Read(given[0]!, SqlKind.Date).AddMonths(Number(given, 1));
                return Moments.Keep(new DateTime(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month)), SqlType.Date);
            case "DATEFROMPARTS":
                (int year, int which, int day) = (Number(given, 0), Number(given, 1), Number(given, 2));
                return year is < 1 or > 9999 || which is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, which) ? throw new SqlFault(289, "Cannot construct data type date, some of the arguments have values which are not valid.") : Moments.Keep(new DateTime(year, which, day), SqlType.Date);
            default:
                throw new InvalidOperationException(name);
        }
    }

    private const string IsoWeek = "iso_week";

    private static bool IsOfClock(string part) => part is "hour" or "minute" or "second" or "millisecond" or "microsecond" or "nanosecond";

    private static SqlFault NoPart(string part, string function, SqlType type) => new(9810, $"The datepart {part} is not supported by date function {function.ToLowerInvariant()} for data type {type.Name}.");

    private static object? Added(string part, long count, object to, SqlType type)
    {
        if (type.Kind == SqlKind.Date && IsOfClock(part) || type.Kind == SqlKind.Time && !IsOfClock(part) || part == IsoWeek)
        {
            throw NoPart(part, "dateadd", type);
        }
        DateTime moment = Moments.Read(to, type.Kind);
        if (Moments.Add(part, count, moment) is not { } made)
        {
            return null;
        }
        return Moments.Keep(made, type);
    }

    private static double Finite(double number) => double.IsNaN(number) || double.IsNegativeInfinity(number) ? throw new SqlFault(3623, "An invalid floating point operation occurred.") : double.IsInfinity(number) ? throw SqlFault.Overflow("float") : number;

    private static SqlFault NoLength() => new(537, "Invalid length parameter passed to the LEFT or SUBSTRING function.");

    private static object Cut(object from, int start, int length)
    {
        if (length < 0)
        {
            throw NoLength();
        }
        int all = from is string text ? text.Length : ((byte[])from).Length;
        int end = (int)Math.Clamp((long)start - 1 + length, 0, all), first = Math.Clamp(start - 1, 0, end);
        return from is string letters ? letters[first..end] : ((byte[])from)[first..end];
    }

    private static string Figures(double number, int length, int places)
    {
        (BigInteger all, int after) = Numbers.Figures(number);
        places = Math.Clamp(places, 0, 16);
        // One that rounds to nothing is still less than nothing.
        string Written() => (all.Sign < 0 ? "-" : string.Empty) + Numbers.Text(Numbers.Scaled(BigInteger.Abs(all), after, places), places);
        string text = Written();
        if (text.Length > length && places > 0)
        {
            // What there is no room for goes from behind the point first.
            places = Math.Max(0, places - (text.Length - length));
            text = Written();
        }
        return text.Length > length ? new string('*', length) : text.PadLeft(length);
    }

    /// <summary>Whether a text can be made some number. One with a tab after plain figures can be a money alone, which isn't told.</summary>
    private static bool IsNumber(string text) => text.Trim(' ').Length > 0 && (Numbers.TryFloat(text, out _) || Numbers.TryRead(text, out _, out _) || Numbers.TryMoney(text, out _, out _) && !Numbers.TryFloat(text.TrimEnd(), out _));

    private static object Of(string name, object value, SqlType type)
    {
        if (type.IsFloat)
        {
            double number = (double)value;
            return name switch { "ABS" => Math.Abs(number), "SIGN" => Math.Sign(number), "CEILING" => Math.Ceiling(number) + 0d, _ => Math.Floor(number) };
        }
        int places = Numbers.Places(type);
        BigInteger whole = Numbers.Whole(value), one = Numbers.Power(places), floor = BigInteger.DivRem(whole, one, out BigInteger rest) - (rest.Sign < 0 ? 1 : 0);
        BigInteger made = name switch { "ABS" => BigInteger.Abs(whole), "SIGN" => whole.Sign * one, "CEILING" => (rest.IsZero ? floor : floor + 1) * one, _ => floor * one };
        return type.Kind != SqlKind.Decimal ? Numbers.InRange(made, type) : name is "CEILING" or "FLOOR" ? Numbers.Decimal(made / one, SqlType.Decimal(type.Precision, 0)) ?? throw SqlFault.Overflow("numeric") : Numbers.Decimal(made, type) ?? throw SqlFault.Overflow("numeric");
    }

    private static object Round(object value, int places, bool cuts, SqlType type)
    {
        if (type.IsFloat)
        {
            double number = (double)value, by = Math.Pow(10, Math.Clamp(places, -300, 300)), moved = number * by;
            return double.IsFinite(moved) && by > 0 ? (cuts ? Math.Truncate(moved) : Math.Round(moved, MidpointRounding.AwayFromZero)) / by + 0d : number;
        }
        int now = Numbers.Places(type);
        if (places >= now)
        {
            return value;
        }
        BigInteger whole = Numbers.Whole(value), step = Numbers.Power(now - places), kept = BigInteger.DivRem(whole, step, out BigInteger rest);
        BigInteger made = (!cuts && BigInteger.Abs(rest) * 2 >= step ? kept + whole.Sign : kept) * step;
        return type.Kind == SqlKind.Decimal ? Numbers.Decimal(made, type) ?? throw SqlFault.Overflow("expression", "numeric") : Numbers.InRange(made, type);
    }

    /// <summary>The value of a query that may answer with one row and no more.</summary>
    private sealed class Only : IOfGroup
    {
        private object? value;
        private bool isTaken;

        public void Take(object?[] values) => (value, isTaken) = isTaken
            ? throw new SqlFault(512, "Subquery returned more than 1 value. This is not permitted when the subquery follows =, !=, <, <= , >, >= or when the subquery is used as an expression.") : (values[0], true);

        public object? Answer() => value;
    }

    /// <summary>A sum or an average of a group, exact but for a float's.</summary>
    public sealed class Total(bool isAverage, SqlType type, SqlType answer) : IOfGroup
    {
        private BigInteger whole;
        private double number;
        private long count;

        public void Take(object?[] values)
        {
            if (values[0] is not { } value)
            {
                return;
            }
            count++;
            if (type.IsFloat)
            {
                number += (double)value;
            }
            else
            {
                whole += Numbers.Whole(value);
            }
        }

        public object? Answer()
        {
            if (count == 0)
            {
                return null;
            }
            if (type.IsFloat)
            {
                return isAverage ? number / count : number;
            }
            BigInteger made = isAverage ? whole * Numbers.Power(Numbers.Places(answer) - Numbers.Places(type)) / count : whole;
            return answer.Kind == SqlKind.Decimal ? Numbers.Decimal(made, answer) ?? throw SqlFault.Overflow("numeric") : Numbers.InRange(isAverage ? whole / count : whole, answer);
        }
    }
}
