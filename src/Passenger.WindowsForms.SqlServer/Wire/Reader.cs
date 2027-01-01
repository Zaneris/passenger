using System.Buffers.Binary;
using System.Data.SqlTypes;
using System.Numerics;

namespace Passenger.WindowsForms.SqlServer.Wire;

/// <summary>Reads what a client's message holds.</summary>
internal ref struct Reader(ReadOnlySpan<byte> message)
{
    private const int NoEnd = 0xFFFF;

    private ReadOnlySpan<byte> rest = message;

    public readonly bool HasMore => rest.Length > 0;

    public ReadOnlySpan<byte> Take(int count)
    {
        if (count < 0 || count > rest.Length)
        {
            throw new InvalidDataException("a message that ends too soon");
        }
        ReadOnlySpan<byte> taken = rest[..count];
        rest = rest[count..];
        return taken;
    }

    public byte Byte() => Take(1)[0];

    /// <summary>Whether a byte comes next, which is taken then.</summary>
    public bool Meets(byte next)
    {
        bool isNext = rest.Length > 0 && rest[0] == next;
        rest = isNext ? rest[1..] : rest;
        return isNext;
    }

    public int Short() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

    public int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

    public long Long() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));

    public string Text(int letters) => Units.Wide(Take(letters * 2));

    /// <summary>What a client says before each question; of it, which transaction the question is of: 0 for none.</summary>
    public ulong Heads()
    {
        const int OfTransaction = 2;
        Reader heads = new(Take(BinaryPrimitives.ReadInt32LittleEndian(rest))[4..]);
        ulong transaction = 0;
        while (heads.HasMore)
        {
            Reader head = new(heads.Take(heads.Int() - 4));
            transaction = head.Short() == OfTransaction ? (ulong)head.Long() : transaction;
        }
        return transaction;
    }

    public string Rest()
    {
        ReadOnlySpan<byte> all = rest;
        rest = [];
        return Units.Wide(all);
    }

    /// <summary>A parameter's type and value, the value as the store holds it.</summary>
    public (SqlType Type, object? Value) Value()
    {
        byte token = Byte();
        switch (token)
        {
            case 0x26 or 0x68 or 0x6D or 0x6E or 0x6F or 0x24:
                int room = Byte(), size = Byte();
                ReadOnlySpan<byte> bytes = Take(size);
                SqlType type = (token, room) switch
                {
                    (0x68, _) => SqlType.Bit, (0x26, 1) => new(SqlKind.TinyInt), (0x26, 2) => new(SqlKind.SmallInt), (0x26, 4) => SqlType.Int, (0x26, _) => SqlType.BigInt, (0x6D, 4) => new(SqlKind.Real), (0x6D, _) => SqlType.Float,
                    (0x6E, 4) => new(SqlKind.SmallMoney), (0x6E, _) => SqlType.Money, (0x6F, 4) => new(SqlKind.SmallDateTime), (0x6F, _) => SqlType.DateTime, _ => new(SqlKind.UniqueIdentifier),
                };
                return (type, size == 0 ? null : Fixed(type, bytes));
            case 0x6A or 0x6C:
                _ = Byte();
                SqlType exact = SqlType.Decimal(Byte(), Byte());
                ReadOnlySpan<byte> number = Take(Byte());
                return (exact, number.Length == 0 ? null : Numbers.Decimal(new BigInteger(number[1..], isUnsigned: true) * (number[0] == 0 ? -1 : 1), exact) ?? throw SqlFault.Overflow("numeric"));
            case 0x28:
                ReadOnlySpan<byte> day = Take(Byte());
                return (SqlType.Date, day.Length == 0 ? null : (long)Days(day));
            case 0x29 or 0x2A:
                SqlType moment = new(token == 0x29 ? SqlKind.Time : SqlKind.DateTime2, 0, 0, Byte());
                ReadOnlySpan<byte> all = Take(Byte());
                if (all.Length == 0)
                {
                    return (moment, null);
                }
                ReadOnlySpan<byte> clock = token == 0x29 ? all : all[..^3];
                long ticks = 0;
                for (int i = clock.Length - 1; i >= 0; i--)
                {
                    ticks = ticks << 8 | clock[i];
                }
                ticks *= (long)Math.Pow(10, 7 - moment.Scale);
                return (moment, token == 0x29 ? ticks : Days(all[^3..]) * TimeSpan.TicksPerDay + ticks);
            case 0xE7 or 0xEF or 0xA7 or 0xAF or 0xA5 or 0xAD:
                return Lengthy(token);
            case 0x23 or 0x63 or 0x22:
                _ = Int();
                bool isText = token != 0x22, isWide = token == 0x63;
                if (isText)
                {
                    _ = Take(5);
                }
                int length = Int();
                ReadOnlySpan<byte> old = length < 0 ? [] : Take(length);
                SqlType long_ = isText ? isWide ? SqlType.LongWide : SqlType.LongText : new SqlType(SqlKind.VarBinary, SqlType.Max);
                return (long_, length < 0 ? null : !isText ? old.ToArray() : isWide ? Units.Wide(old) : Collation.Western.GetString(old));
            default:
                throw Refusals.Unanswered($"0x{token:X2}");
        }
    }

    private static int Days(ReadOnlySpan<byte> bytes) => bytes[0] | bytes[1] << 8 | bytes[2] << 16;

    private static object Fixed(SqlType type, ReadOnlySpan<byte> bytes) => type.Kind switch
    {
        SqlKind.Bit or SqlKind.TinyInt => (long)bytes[0],
        SqlKind.SmallInt => (long)BinaryPrimitives.ReadInt16LittleEndian(bytes),
        SqlKind.Int or SqlKind.SmallMoney => (long)BinaryPrimitives.ReadInt32LittleEndian(bytes),
        SqlKind.BigInt => BinaryPrimitives.ReadInt64LittleEndian(bytes),
        SqlKind.Money => (long)BinaryPrimitives.ReadInt32LittleEndian(bytes) << 32 | BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]),
        SqlKind.Real => (double)BinaryPrimitives.ReadSingleLittleEndian(bytes),
        SqlKind.Float => BinaryPrimitives.ReadDoubleLittleEndian(bytes),
        SqlKind.SmallDateTime => BinaryPrimitives.ReadUInt16LittleEndian(bytes) * 1440L + BinaryPrimitives.ReadUInt16LittleEndian(bytes[2..]),
        SqlKind.DateTime => Moments.Keep(new SqlDateTime(BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt32LittleEndian(bytes[4..])).Value, type)!,
        _ => Conversions.Ordered(bytes.ToArray()),
    };

    private (SqlType Type, object? Value) Lengthy(byte token)
    {
        int room = Short();
        bool isBinary = token is 0xA5 or 0xAD, isWide = token is 0xE7 or 0xEF, isFilled = token is 0xAD or 0xEF or 0xAF;
        if (!isBinary)
        {
            _ = Take(5);
        }
        byte[]? bytes = null;
        if (room == NoEnd)
        {
            if (Long() != -1)
            {
                using MemoryStream all = new();
                while (Int() is > 0 and var part)
                {
                    all.Write(Take(part));
                }
                bytes = all.ToArray();
            }
        }
        else if (Short() is not NoEnd and var length)
        {
            bytes = Take(length).ToArray();
        }
        SqlType type = new(isBinary ? SqlKind.VarBinary : isWide ? SqlKind.NVarChar : SqlKind.VarChar, room == NoEnd ? SqlType.Max : Math.Max(1, isWide ? room / 2 : room));
        object? value = bytes is null ? null : isBinary ? bytes : isWide ? Units.Wide(bytes) : Collation.Western.GetString(bytes);
        // One of a length of its own comes without what fills it.
        SqlType filled = type with { Kind = isBinary ? SqlKind.Binary : isWide ? SqlKind.NChar : SqlKind.Char };
        return isFilled ? (filled, Conversions.To(value, type, filled)) : (type, value);
    }
}
