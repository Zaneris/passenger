using System.Buffers.Binary;
using System.Data.SqlTypes;
using System.Numerics;

namespace Passenger.WindowsForms.SqlServer.DataFiles;

/// <summary>A value's bytes in a file, made what the store holds for it.</summary>
internal static class Values
{
    /// <summary>SQL Server's numbers of its types (sys.types).</summary>
    public const byte Decimal = 106, Numeric = 108, Time = 41, DateTime2 = 42;

    private const byte Image = 34, Text = 35, Identifier = 36, Date = 40, TinyInt = 48, SmallInt = 52, Int = 56, SmallDateTime = 58, Real = 59, Money = 60, DateTime = 61, Float = 62, NText = 99, SmallMoney = 122, Stamp = 189, BigInt = 127, VarBinary = 165, VarChar = 167, Binary = 173, Char = 175,
        NVarChar = 231, NChar = 239;

    /// <summary>A column's type; null for one nothing here stands for.</summary>
    public static SqlType? TypeOf(byte type, int length, byte precision, byte scale)
    {
        int many = length is -1 or 0xFFFF ? SqlType.Max : length;
        return type switch
        {
            Contents.Bit => SqlType.Bit, TinyInt => new(SqlKind.TinyInt), SmallInt => new(SqlKind.SmallInt), Int => SqlType.Int, BigInt => SqlType.BigInt, Decimal or Numeric => SqlType.Decimal(precision, scale), Money => SqlType.Money, SmallMoney => new(SqlKind.SmallMoney),
            Real => new(SqlKind.Real), Float => SqlType.Float, Date => SqlType.Date, DateTime => SqlType.DateTime, SmallDateTime => new(SqlKind.SmallDateTime), Time => new(SqlKind.Time, 0, 0, scale), DateTime2 => new(SqlKind.DateTime2, 0, 0, scale),
            Char => new(SqlKind.Char, many), VarChar => new(SqlKind.VarChar, many), NChar => new(SqlKind.NChar, many / 2), NVarChar => new(SqlKind.NVarChar, many == SqlType.Max ? many : many / 2), Text => new(SqlKind.Text), NText => new(SqlKind.NText), Image => new(SqlKind.Image),
            Binary => new(SqlKind.Binary, many), VarBinary => new(SqlKind.VarBinary, many), Identifier => new(SqlKind.UniqueIdentifier), Stamp => SqlType.RowVersion, _ => null,
        };
    }

    /// <summary>How many bytes a value takes among those of fixed length.</summary>
    public static int Size(byte type, int length, byte precision, byte scale) => type switch
    {
        Contents.Bit or TinyInt => 1, SmallInt => 2, Int or Real or SmallDateTime or SmallMoney => 4, BigInt or Money or DateTime or Float or Stamp => 8, Date => 3, Identifier => 16,
        Decimal or Numeric => precision switch { <= 9 => 5, <= 19 => 9, <= 28 => 13, _ => 17 }, Time => Clock(scale), DateTime2 => Clock(scale) + 3, _ => length,
    };

    private static int Clock(byte scale) => scale switch { <= 2 => 3, <= 4 => 4, _ => 5 };

    public static object? Of(Stored column, byte[]? bytes)
    {
        if (bytes is null)
        {
            return null;
        }
        switch (column.Type)
        {
            case Contents.Bit or TinyInt:
                return (long)bytes[0];
            case SmallInt:
                return (long)BinaryPrimitives.ReadInt16LittleEndian(bytes);
            case Int or SmallMoney:
                return (long)BinaryPrimitives.ReadInt32LittleEndian(bytes);
            case BigInt or Money:
                return BinaryPrimitives.ReadInt64LittleEndian(bytes);
            case Decimal or Numeric:
                return Exact(new BigInteger(bytes.AsSpan(1), isUnsigned: true) * (bytes[0] == 0 ? -1 : 1), SqlType.Decimal(column.Precision, column.Scale));
            case Real:
                return (double)BinaryPrimitives.ReadSingleLittleEndian(bytes);
            case Float:
                return BinaryPrimitives.ReadDoubleLittleEndian(bytes);
            case Date:
                return Days(bytes);
            case DateTime:
                return Moments.Keep(new SqlDateTime(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(4)), BinaryPrimitives.ReadInt32LittleEndian(bytes)).Value, SqlType.DateTime);
            case SmallDateTime:
                const long Minutes = 24 * 60;
                return BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)) * Minutes + BinaryPrimitives.ReadUInt16LittleEndian(bytes);
            case Time:
                return Ticks(bytes, column.Scale);
            case DateTime2:
                return Days(bytes.AsSpan(bytes.Length - 3)) * TimeSpan.TicksPerDay + Ticks(bytes.AsSpan(0, bytes.Length - 3), column.Scale);
            case Identifier:
                return Conversions.Ordered(bytes);
            case NVarChar or NChar or NText:
                return Units.Wide(bytes);
            case VarChar or Char or Text:
                // An app's column in the letters of another collation is refused before; the server's own hold plain ones.
                return Collation.Western.GetString(bytes);
            default:
                return bytes;
        }
    }

    private static object Exact(BigInteger number, SqlType type) => WindowsForms.SqlServer.Numbers.Decimal(number, type) ?? throw UnreadException.Holds(type.ToString());

    private static long Days(ReadOnlySpan<byte> bytes) => bytes[0] | bytes[1] << 8 | bytes[2] << 16;

    private static long Ticks(ReadOnlySpan<byte> bytes, byte scale)
    {
        const int Finest = 7;
        long ticks = 0;
        for (int i = bytes.Length - 1; i >= 0; i--)
        {
            ticks = ticks << 8 | bytes[i];
        }
        for (int i = scale; i < Finest; i++)
        {
            ticks *= 10;
        }
        return ticks;
    }

    /// <summary>The bytes of a value of any type (sql_variant): before them stand its type, a version, and what the type needs said of it.</summary>
    public static byte[] Inside(byte[] value) => value[(value[0] switch { Decimal or Numeric or VarBinary or Binary => 4, Time or DateTime2 => 3, VarChar or Char or NVarChar or NChar => 8, _ => 2 })..];

    /// <summary>What an identity column counts by: the last number it gave, its step, where it begins, and whether it has given any.</summary>
    public static (long Last, long Step, long Seed, bool IsUsed) Numbers(SqlType type, byte[] bytes)
    {
        int each = (bytes.Length - 1) / 3;
        return (One(0), One(1), One(2), bytes[^1] == 0);

        long One(int at)
        {
            ReadOnlySpan<byte> own = bytes.AsSpan(at * each, each);
            return type.Kind == SqlKind.Decimal ? (long)(new BigInteger(own[1..], isUnsigned: true) * (own[0] == 0 ? -1 : 1)) : (long)new BigInteger(own, isUnsigned: type.Kind == SqlKind.TinyInt);
        }
    }
}
