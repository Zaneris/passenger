using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;

namespace Passenger.WindowsForms.SqlServer;

/// <summary>A stored value of one type made another's, rounded, cut and refused as SQL Server does.</summary>
internal static class Conversions
{
    /// <summary>Whether SQL Server makes one type the other at all; by itself, or only where a cast asks for it.</summary>
    public static bool Can(SqlType from, SqlType to, bool isAsked)
    {
        if (from.Kind == to.Kind || from.IsText && to.IsText)
        {
            return true;
        }
        if (from.IsOld || to.IsOld)
        {
            return from.IsText && !from.IsOld && to.IsText || to.Kind == SqlKind.Image && (from.IsBinary || from.IsText && !from.IsWide) || from.Kind == SqlKind.Image && to.IsBinary;
        }
        bool isClock = to.Kind is SqlKind.DateTime or SqlKind.SmallDateTime, isNew = to.IsMoment && !isClock;
        return from switch
        {
            { IsText: true } => !to.IsBinary || isAsked,
            { IsNumber: true } => to.IsNumber || to.IsText || isClock || to.IsBinary,
            { Kind: SqlKind.DateTime or SqlKind.SmallDateTime } => to.IsMoment || to.IsText || (to.IsNumber || to.IsBinary) && isAsked,
            { IsMoment: true } => isNew && (from.Kind, to.Kind) is not ((SqlKind.Date, SqlKind.Time) or (SqlKind.Time, SqlKind.Date)) || isClock || to.IsText || to.IsBinary && isAsked,
            { IsBinary: true } => !to.IsFloat && (!(isNew || to.IsText) || isAsked),
            _ => to.IsText || to.IsBinary,
        };
    }

    public static object? To(object? value, SqlType from, SqlType to, int style = 0)
    {
        if (value is null || from == to)
        {
            return value;
        }
        return to switch
        {
            { IsText: true } => Text(value, from, to, style),
            { IsBinary: true } => Binary(value, from, to, style),
            { IsMoment: true } => Moment(value, from, to, style),
            { IsFloat: true } => Float(value, from, to),
            { Kind: SqlKind.UniqueIdentifier } => Identifier(value, from),
            _ => Exact(value, from, to),
        };
    }

    /// <summary>A whole number, a money or a decimal.</summary>
    private static object Exact(object value, SqlType from, SqlType to)
    {
        bool isDecimal = to.Kind == SqlKind.Decimal;
        int places = Numbers.Places(to);
        if (from.IsText)
        {
            return OfText((string)value, from, to);
        }
        if (from.IsBinary)
        {
            if (isDecimal)
            {
                throw Unread(from, to);
            }
            long bits = ((byte[])value).TakeLast(Bytes(to)).Aggregate(0L, (all, each) => all << 8 | each);
            return to.Kind switch { SqlKind.Bit => bits == 0 ? 0L : 1L, SqlKind.TinyInt or SqlKind.BigInt or SqlKind.Money => bits, SqlKind.SmallInt => (short)bits, _ => (int)bits };
        }
        if (from.IsMoment)
        {
            double days = Moments.Days(value, from.Kind);
            return to.Kind is SqlKind.TinyInt or SqlKind.SmallInt && Math.Abs(days) > short.MaxValue ? throw SqlFault.Overflow(to.Name) : Exact(days, SqlType.Float, to, isRounded: true);
        }
        return Exact(value, from, to, isRounded: isDecimal || to.IsMoney || from.IsMoney);
    }

    private static object Exact(object value, SqlType from, SqlType to, bool isRounded)
    {
        if (to.Kind == SqlKind.Bit)
        {
            return (from.IsFloat ? (double)value == 0 : Numbers.Whole(value).IsZero) ? 0L : 1L;
        }
        (BigInteger number, int places) = from.IsFloat ? Numbers.Figures((double)value) : (Numbers.Whole(value), Numbers.Places(from));
        BigInteger made = Numbers.Scaled(number, places, Numbers.Places(to), cuts: !isRounded);
        if (to.Kind == SqlKind.Decimal)
        {
            return Numbers.Decimal(made, to) ?? throw SqlFault.Overflow(from.IsMoment ? "datetime" : from.NumericName, "numeric");
        }
        (long low, long high) = Numbers.Range(to.Kind);
        if (made >= low && made <= high)
        {
            return (long)made;
        }
        throw to.Kind is SqlKind.TinyInt or SqlKind.SmallInt && from.IsWhole && from.Kind != SqlKind.BigInt ? new SqlFault(220, $"Arithmetic overflow error for data type {to.Name}, value = {made}.")
            : (from.IsFloat || from.IsMoney) && isLoud(from, to) && number.Sign > 0 ? TooLarge((number, places), to)
            : SqlFault.Overflow(to.Name);

        static bool isLoud(SqlType from, SqlType to) => to.Kind != SqlKind.BigInt && (from.IsFloat || to.Kind == SqlKind.TinyInt);
    }

    private static SqlFault TooLarge((BigInteger Number, int Places) value, SqlType to) => new(232, $"Arithmetic overflow error for type {Called(to)}, value = {Numbers.Text(Numbers.Scaled(value.Number, value.Places, 6), 6)}.");

    private static int Bytes(SqlType type) => type.Kind switch { SqlKind.Bit or SqlKind.TinyInt => 1, SqlKind.SmallInt => 2, SqlKind.Int or SqlKind.SmallMoney => 4, _ => 8 };

    private static object OfText(string text, SqlType from, SqlType to)
    {
        string bare = text.Trim(' ');
        if (to.IsMoney)
        {
            string figures = bare.Replace(",", string.Empty, StringComparison.Ordinal).Replace("$", string.Empty, StringComparison.Ordinal);
            return figures.Length == 0 ? 0L : Numbers.TryRead(figures, out BigInteger money, out int parts) ? Numbers.InRange(Numbers.Scaled(money, parts, 4), to)
                : throw (to.Kind == SqlKind.Money ? new SqlFault(235, "Cannot convert a char value to money. The char value has incorrect syntax.") : new SqlFault(293, "Cannot convert char value to smallmoney. The char value has incorrect syntax."));
        }
        if (to.Kind == SqlKind.Decimal)
        {
            return Numbers.TryRead(bare, out BigInteger number, out int places) ? Numbers.Decimal(Numbers.Scaled(number, places, to.Scale), to) ?? throw SqlFault.Overflow(Called(from), "numeric") : throw Unread(from, to);
        }
        if (bare.Length == 0)
        {
            return 0L;
        }
        if (to.Kind == SqlKind.Bit && (bare.Equals("true", StringComparison.OrdinalIgnoreCase) || bare.Equals("false", StringComparison.OrdinalIgnoreCase)))
        {
            return bare.Length == 4 ? 1L : 0L;
        }
        if (!Numbers.TryRead(bare, out BigInteger whole, out int after) || after > 0 || bare.EndsWith('.'))
        {
            throw to.Kind == SqlKind.BigInt ? Unread(from, to) : new SqlFault(245, $"Conversion failed when converting the {Called(from)} value '{text}' to data type {to.Name}.");
        }
        if (to.Kind == SqlKind.Bit)
        {
            return whole.IsZero ? 0L : 1L;
        }
        (long low, long high) = Numbers.Range(to.Kind);
        return whole >= low && whole <= high ? (long)whole : throw to.Kind switch
        {
            SqlKind.Int => new SqlFault(248, $"The conversion of the {Called(from)} value '{text}' overflowed an int column."),
            SqlKind.BigInt => SqlFault.Overflow(to.Name),
            _ => new SqlFault(244, $"The conversion of the {Called(from)} value '{text}' overflowed an INT{Bytes(to).ToString(CultureInfo.InvariantCulture)} column. Use a larger integer column."),
        };
    }

    /// <summary>A type as a failed conversion names it: a text's as if its length varied.</summary>
    private static string Called(SqlType type) => type.Kind switch { SqlKind.Char => "varchar", SqlKind.NChar => "nvarchar", SqlKind.Binary => "varbinary", _ => type.Name };

    public static SqlFault Unread(SqlType from, SqlType to) => new(8114, $"Error converting data type {Called(from)} to {(to.IsBinary || to.IsText ? Called(to) : to.NumericName)}.");

    private static object Float(object value, SqlType from, SqlType to)
    {
        double made = from switch
        {
            { IsFloat: true } => (double)value,
            { IsMoment: true } => Moments.Days(value, from.Kind),
            { IsText: true } => ((string)value).Trim(' ') is var bare && bare.Length == 0 ? 0 : double.TryParse(bare, NumberStyles.Float, CultureInfo.InvariantCulture, out double read) && double.IsFinite(read) ? read : throw Unread(from, to),
            _ => double.Parse(Numbers.Text(Numbers.Whole(value), Numbers.Places(from)), CultureInfo.InvariantCulture),
        };
        made = to.Kind == SqlKind.Real ? (float)made : made;
        return double.IsFinite(made) ? made : throw SqlFault.Overflow(to.Name);
    }

    private static object Moment(object value, SqlType from, SqlType to, int style)
    {
        if (from.IsMoment)
        {
            DateTime moment = Moments.Read(value, from.Kind);
            moment = from.Kind is SqlKind.DateTime or SqlKind.SmallDateTime ? moment : Moments.Coarser(moment, to.Kind);
            return Moments.Keep(moment, to) ?? throw new SqlFault(242, $"The conversion of a {Called(from)} data type to a {to.Name} data type resulted in an out-of-range value.");
        }
        if (from.IsBinary)
        {
            byte[] bytes = [.. new byte[8], .. (byte[])value];
            return to.Kind switch
            {
                SqlKind.DateTime => Moments.OfDays(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(^8..)) + BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(^4..)) / (24 * 60 * 60 * 300d), to.Kind) ?? throw SqlFault.Overflow(to.Name),
                SqlKind.SmallDateTime => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(^4..)) * 1440L + BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(^2..)),
                _ => throw new SqlFault(241, "Conversion failed when converting date and/or time from character string."),
            };
        }
        if (from.IsText)
        {
            object? read = Moments.Parse((string)value, to.Kind, style, out bool isOff) is { } moment ? Moments.Keep(moment, to) : null;
            return read ?? throw (to.Kind == SqlKind.SmallDateTime && !isOff ? new SqlFault(295, "Conversion failed when converting character string to smalldatetime data type.")
                : to.Kind is SqlKind.DateTime or SqlKind.SmallDateTime && (isOff || Moments.Parse((string)value, to.Kind, style, out _) is not null) ? new SqlFault(242, $"The conversion of a {Called(from)} data type to a {to.Name} data type resulted in an out-of-range value.")
                : new SqlFault(241, "Conversion failed when converting date and/or time from character string."));
        }
        return Moments.OfDays((double)Float(value, from, SqlType.Float), to.Kind) ?? throw SqlFault.Overflow(to.Name);
    }

    private static object Identifier(object value, SqlType from)
    {
        if (from.IsBinary)
        {
            return Ordered(((byte[])value).Concat(new byte[16]).Take(16).ToArray());
        }
        return Guid.TryParse(((string)value).AsSpan(0, Math.Min(38, ((string)value).Length)).Trim(' '), out Guid read) ? Ordered(read.ToByteArray())
            : throw new SqlFault(8169, "Conversion failed when converting from a character string to uniqueidentifier.");
    }

    /// <summary>An identifier's bytes in the order SQL Server compares them by, its last six first.</summary>
    public static byte[] Ordered(byte[] bytes) => [.. bytes[10..], .. bytes[8..10], bytes[7], bytes[6], bytes[5], bytes[4], bytes[3], bytes[2], bytes[1], bytes[0]];

    /// <summary>An identifier's own bytes again.</summary>
    public static byte[] Unordered(byte[] bytes) => [bytes[15], bytes[14], bytes[13], bytes[12], bytes[11], bytes[10], bytes[9], bytes[8], .. bytes[6..8], .. bytes[..6]];

    private static byte[] Binary(object value, SqlType from, SqlType to, int style)
    {
        byte[] bytes = value switch
        {
            string text when style != 0 && to.Kind != SqlKind.Image => Figures(text, from, to, style),
            string text => from.IsWide ? Units.Wide(text) : Collation.Western.GetBytes(text),
            byte[] own => from.Kind == SqlKind.UniqueIdentifier ? Unordered(own) : own,
            long number when from.IsWhole || from.IsMoney => OfNumber(number, Bytes(from)),
            _ => Bytes(value, from),
        };
        int length = to.IsMax ? bytes.Length : to.Length;
        // A number's last bytes stay where there is no room for all, anything else's first.
        byte[] kept = bytes.Length <= length ? bytes : value is long ? bytes[^length..] : bytes[..length];
        return to.Kind != SqlKind.Binary || kept.Length == length ? kept : value is long ? [.. new byte[length - kept.Length], .. kept] : [.. kept, .. new byte[length - kept.Length]];

        static byte[] OfNumber(long number, int size)
        {
            byte[] all = new byte[sizeof(long)];
            BinaryPrimitives.WriteInt64BigEndian(all, number);
            return all[^size..];
        }
    }

    /// <summary>The bytes a text names by their figures, two for each: after 0x in style 1, bare in style 2.</summary>
    private static byte[] Figures(string text, SqlType from, SqlType to, int style)
    {
        HoldToStyle(from, to, style);
        string figures = text.TrimEnd(' ');
        bool isMarked = style == Marked;
        if (isMarked && !figures.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            throw Unread(from, to);
        }
        figures = isMarked ? figures[2..] : figures;
        return figures.Length % 2 == 0 && figures.All(char.IsAsciiHexDigit) ? Convert.FromHexString(figures) : throw Unread(from, to);
    }

    /// <summary>The styles bytes are written in by their figures: after 0x, or bare.</summary>
    private const int Marked = 1, Bare = 2;

    private static void HoldToStyle(SqlType from, SqlType to, int style)
    {
        if (style is not (0 or Marked or Bare))
        {
            throw new SqlFault(9809, $"The style {style.ToString(CultureInfo.InvariantCulture)} is not supported for conversions from {Called(from)} to {Called(to)}.");
        }
    }

    /// <summary>The bytes SQL Server itself keeps a value of the other types in.</summary>
    private static byte[] Bytes(object value, SqlType from)
    {
        byte[] all = new byte[16];
        switch (from.Kind)
        {
            case SqlKind.Decimal:
                BigInteger whole = Numbers.Whole(value);
                _ = BigInteger.Abs(whole).TryWriteBytes(all, out _, isUnsigned: true);
                return [from.Precision, from.Scale, 0, whole.Sign < 0 ? (byte)0 : (byte)1, .. all[..(from.Precision switch { <= 9 => 4, <= 19 => 8, <= 28 => 12, _ => 16 })]];
            case SqlKind.Float:
                BinaryPrimitives.WriteDoubleBigEndian(all, (double)value);
                return all[..8];
            case SqlKind.Real:
                BinaryPrimitives.WriteSingleBigEndian(all, (float)(double)value);
                return all[..4];
            case SqlKind.DateTime:
                System.Data.SqlTypes.SqlDateTime clock = new(Moments.Read(value, from.Kind));
                BinaryPrimitives.WriteInt32BigEndian(all, clock.DayTicks);
                BinaryPrimitives.WriteInt32BigEndian(all.AsSpan(4), clock.TimeTicks);
                return all[..8];
            case SqlKind.SmallDateTime:
                BinaryPrimitives.WriteUInt16BigEndian(all, (ushort)((long)value / 1440));
                BinaryPrimitives.WriteUInt16BigEndian(all.AsSpan(2), (ushort)((long)value % 1440));
                return all[..4];
        }
        byte[] days = [.. BitConverter.GetBytes(from.Kind == SqlKind.Date ? (long)value : (long)value / TimeSpan.TicksPerDay)[..3]];
        if (from.Kind == SqlKind.Date)
        {
            return days;
        }
        byte[] time = BitConverter.GetBytes((long)value % TimeSpan.TicksPerDay / (long)Math.Pow(10, 7 - from.Scale))[..(from.Scale <= 2 ? 3 : from.Scale <= 4 ? 4 : 5)];
        return [from.Scale, .. time, .. from.Kind == SqlKind.Time ? [] : days];
    }

    /// <summary>A value as text, cut or refused where the type is too short for it.</summary>
    private static string Text(object value, SqlType from, SqlType to, int style)
    {
        string text = Whole(value, from, to, style);
        int room = to.IsMax ? int.MaxValue : to.Length;
        if (text.Length > room)
        {
            bool isShort = from.IsWhole && from.Kind != SqlKind.BigInt;
            text = from switch
            {
                // Of bytes written by their figures none is cut in half.
                { IsBinary: true } when style is Marked or Bare => text[..(room - room % 2)],
                { IsText: true } or { IsBinary: true } or { IsMoment: true } => text[..room],
                _ when isShort && !to.IsWide => "*",
                { Kind: SqlKind.Decimal } when !to.IsWide => throw SqlFault.Overflow("numeric", Called(to)),
                { IsMoney: true } => throw new SqlFault(234, $"There is insufficient result space to convert a money value to {Called(to)}."),
                { Kind: SqlKind.UniqueIdentifier } when !to.IsWide => throw new SqlFault(8170, "Insufficient result space to convert uniqueidentifier value to char."),
                { IsFloat: true } when !to.IsWide => throw TooLarge(Numbers.Figures((double)value), to),
                _ => throw SqlFault.Overflow(Called(to)),
            };
        }
        // A money stands at the end of a char, everything else at its start.
        return !to.IsFilled ? text : from.IsMoney ? text.PadLeft(room) : text.PadRight(room);
    }

    /// <summary>The style of XML's texts, in which nothing of a number is lost.</summary>
    private const int WholeStyle = 126;

    private static string Whole(object value, SqlType from, SqlType to, int style)
    {
        switch (value)
        {
            case string text:
                return to.IsWide || !from.IsWide ? text : Collation.Narrow(text);
            case double number:
                return style is > 0 and <= 3 or WholeStyle ? Numbers.Text(number, style switch { 1 => 7, 3 => 16, _ => from.Kind == SqlKind.Real && style == WholeStyle ? 7 : 15 }) : Numbers.Text(number);
            case byte[] bytes when from.Kind == SqlKind.UniqueIdentifier:
                return new Guid(Unordered(bytes)).ToString().ToUpperInvariant();
            case byte[] bytes when from.IsBinary:
                HoldToStyle(from, to, style);
                return style switch { Marked => "0x" + Convert.ToHexString(bytes), Bare => Convert.ToHexString(bytes), _ => to.IsWide ? Units.Wide(bytes) : Collation.Western.GetString(bytes) };
        }
        if (from.IsMoment)
        {
            return Moments.Text(value, from, to, style);
        }
        BigInteger whole = Numbers.Whole(value);
        if (!from.IsMoney)
        {
            return Numbers.Text(whole, from.Scale);
        }
        if (style is 2 or WholeStyle)
        {
            return Numbers.Text(whole, 4);
        }
        // One that rounds to nothing is still less than nothing.
        string figures = $"{(whole.Sign < 0 ? "-" : string.Empty)}{Numbers.Text(Numbers.Scaled(BigInteger.Abs(whole), 4, 2), 2)}";
        if (style != 0)
        {
            for (int at = figures.Length - 6; at > (whole.Sign < 0 ? 1 : 0); at -= 3)
            {
                figures = figures.Insert(at, ",");
            }
        }
        return figures;
    }
}
