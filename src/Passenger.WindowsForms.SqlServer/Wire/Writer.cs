using System.Buffers.Binary;
using System.Data.SqlTypes;
using System.Numerics;
using Passenger.WindowsForms.SqlServer.Language;

namespace Passenger.WindowsForms.SqlServer.Wire;

/// <summary>Writes one message in packets as it grows, so that a long answer is on its way before its end is known.</summary>
internal sealed class Writer(Stream stream)
{
    public const int PacketSize = 8000;

    private const int Head = 8;

    /// <summary>English in Windows' Western letters, case alike and accents not, in SQL Server's own order 52.</summary>
    private static readonly byte[] Letters = [0x09, 0x04, 0xD0, 0x00, 0x34];

    private readonly byte[] packet = new byte[PacketSize];
    private int length = Head;
    private byte number = 1;

    public Writer Bytes(params ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            if (length == PacketSize)
            {
                Send(isLast: false);
            }
            int part = Math.Min(bytes.Length, PacketSize - length);
            bytes[..part].CopyTo(packet.AsSpan(length));
            length += part;
            bytes = bytes[part..];
        }
        return this;
    }

    private void Send(bool isLast)
    {
        packet[0] = Token.Answer;
        packet[1] = isLast ? Token.Last : (byte)0;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2), (ushort)length);
        packet[6] = number++;
        stream.Write(packet, 0, length);
        length = Head;
    }

    /// <summary>Ends the message.</summary>
    public void End()
    {
        Send(isLast: true);
        stream.Flush();
        number = 1;
    }

    public Writer Short(int number) => Bytes((byte)number, (byte)(number >> 8));

    public Writer Int(uint number) => Short((int)(number & 0xFFFF)).Short((int)(number >> 16));

    public Writer Long(ulong number) => Int((uint)number).Int((uint)(number >> 32));

    /// <summary>A text after how many letters it has, in one byte or in two.</summary>
    public Writer Text(string text) => Bytes((byte)text.Length).Bytes(Units.Wide(text));

    public Writer LongText(string text) => Short(text.Length).Bytes(Units.Wide(text));

    /// <summary>A token whose length stands before what it holds.</summary>
    public Writer Whole(byte token, Action<Writer> holds)
    {
        using MemoryStream made = new();
        Writer inner = new(made);
        holds(inner);
        // Nothing sent yet is all in the one packet; more than that has gone to the stream with heads of its own.
        ReadOnlySpan<byte> bytes = inner.length <= PacketSize && made.Length == 0 ? inner.packet.AsSpan(Head, inner.length - Head) : Headless(made, inner);
        return Bytes(token).Short(bytes.Length).Bytes(bytes);
    }

    private static byte[] Headless(MemoryStream made, Writer inner)
    {
        inner.Send(isLast: true);
        List<byte> all = [];
        ReadOnlySpan<byte> bytes = made.ToArray();
        while (bytes.Length > 0)
        {
            int size = BinaryPrimitives.ReadUInt16BigEndian(bytes[2..]);
            all.AddRange(bytes[Head..size]);
            bytes = bytes[size..];
        }
        return [.. all];
    }

    public Writer Change(byte what, string now, string before) => Whole(Token.Change, all => all.Bytes(what).Text(now).Text(before));

    public Writer Change(byte what, byte[] now, byte[] before) => Whole(Token.Change, all => all.Bytes(what, (byte)now.Length).Bytes(now).Bytes((byte)before.Length).Bytes(before));

    /// <summary>What a client is told as it is let in.</summary>
    public Writer Welcome(string database) => Change(Token.Database, database, Store.Instance.First).Change(Token.Letters, Letters, []).Change(Token.PacketSize, "8000", "4096")
        .Whole(Token.LoggedIn, all => all.Bytes(1, 0x74, 0, 0, 4).Text(Session.ServerName).Bytes(16, 0, 0x03, 0xE8)).Done(Token.Done, 0, 0, 0);

    /// <summary>An error or, by its grade, something only said.</summary>
    public Writer Told(int number, byte grade, string text, int line = 1, string? procedure = null, byte state = 1)
    {
        const int Longest = 2000;
        const byte Grave = 11;
        return Whole(grade < Grave ? Token.Info : Token.Error, all => all.Int((uint)number).Bytes(state, grade).LongText(text.Length > Longest ? text[..Longest] : text).Text("(LocalDB)").Text(procedure ?? string.Empty).Int((uint)Math.Max(1, line)));
    }

    public Writer Done(byte token, int says, int command, long rows) => Bytes(token).Short(says).Short(command).Long((ulong)rows);

    /// <summary>The type a value never NULL has a token of its own for, its values without a length; 0 for none.</summary>
    private static byte Fixed(SqlKind kind) => kind switch
    {
        SqlKind.TinyInt => 0x30, SqlKind.Bit => 0x32, SqlKind.SmallInt => 0x34, SqlKind.Int => 0x38, SqlKind.SmallDateTime => 0x3A, SqlKind.Real => 0x3B, SqlKind.Money => 0x3C, SqlKind.DateTime => 0x3D, SqlKind.Float => 0x3E, SqlKind.SmallMoney => 0x7A, SqlKind.BigInt => 0x7F, _ => 0,
    };

    /// <summary>The type of a column of an answer.</summary>
    public Writer Kind(Field field) => field.From.IsVariant ? Bytes(0x62).Int(8009) : Type(field.Type, field.From.IsNull);

    /// <summary>A value of any type, a whole number or a text, with its own type before it.</summary>
    public Writer Variant(object? value)
    {
        const int Head = 2;
        if (value is not string text)
        {
            return value is long whole ? Int(Head + sizeof(int)).Bytes(0x38, 0).Int(unchecked((uint)whole)) : Int(0);
        }
        byte[] bytes = Units.Wide(text);
        return Int((uint)(Head + Letters.Length + sizeof(short) + bytes.Length)).Bytes(0xE7, 7).Bytes(Letters).Short(256).Bytes(bytes);
    }

    public Writer Type(SqlType type, bool isNull)
    {
        if (!isNull && Fixed(type.Kind) is not 0 and var token)
        {
            return Bytes(token);
        }
        const int NoEnd = 0xFFFF;
        int length = type.IsMax ? NoEnd : type.Length;
        return type.Kind switch
        {
            SqlKind.Bit => Bytes(0x68, 1), SqlKind.TinyInt => Bytes(0x26, 1), SqlKind.SmallInt => Bytes(0x26, 2), SqlKind.Int => Bytes(0x26, 4), SqlKind.BigInt => Bytes(0x26, 8),
            SqlKind.Decimal => Bytes(0x6A, 17, type.Precision, type.Scale), SqlKind.Money => Bytes(0x6E, 8), SqlKind.SmallMoney => Bytes(0x6E, 4), SqlKind.Float => Bytes(0x6D, 8), SqlKind.Real => Bytes(0x6D, 4),
            SqlKind.Date => Bytes(0x28), SqlKind.DateTime => Bytes(0x6F, 8), SqlKind.SmallDateTime => Bytes(0x6F, 4), SqlKind.Time => Bytes(0x29, type.Scale), SqlKind.DateTime2 => Bytes(0x2A, type.Scale), SqlKind.UniqueIdentifier => Bytes(0x24, 16),
            // The old three go with the name of their table, which a client wants no more than their length; as text they come out the same.
            SqlKind.Text => Bytes(0x23).Int(int.MaxValue).Bytes(Letters).Table(), SqlKind.NText => Bytes(0x63).Int(int.MaxValue - 1).Bytes(Letters).Table(), SqlKind.Image => Bytes(0x22).Int(int.MaxValue).Table(),
            SqlKind.VarBinary => Bytes(0xA5).Short(length), SqlKind.Binary or SqlKind.RowVersion => Bytes(0xAD).Short(length), SqlKind.VarChar => Bytes(0xA7).Short(length).Bytes(Letters), SqlKind.Char => Bytes(0xAF).Short(length).Bytes(Letters),
            SqlKind.NChar => Bytes(0xEF).Short(length * 2).Bytes(Letters), _ => Bytes(0xE7).Short(type.IsMax ? NoEnd : length * 2).Bytes(Letters),
        };
    }

    private Writer Table() => Bytes(1).LongText("t");

    public Writer Value(object? value, SqlType type, bool isNull)
    {
        if (type.IsText || type.IsBinary)
        {
            return Lengthy(value switch { null => null, byte[] own => own, _ => type.IsWide ? Units.Wide((string)value) : Collation.Western.GetBytes((string)value) }, type);
        }
        if (value is null)
        {
            // Said to be never NULL, it has no way to be: better an error than a row its client reads wrongly from here on.
            return isNull || Fixed(type.Kind) == 0 ? Bytes(0) : throw new InvalidDataException($"NULL as {type}");
        }
        Span<byte> made = stackalloc byte[17];
        int size;
        switch (type.Kind)
        {
            case SqlKind.Decimal:
                BigInteger whole = Numbers.Whole(value);
                made[0] = whole.Sign < 0 ? (byte)0 : (byte)1;
                BigInteger.Abs(whole).TryWriteBytes(made[1..], out _, isUnsigned: true);
                size = 17;
                break;
            case SqlKind.Money:
                BinaryPrimitives.WriteInt32LittleEndian(made, (int)((long)value >> 32));
                BinaryPrimitives.WriteUInt32LittleEndian(made[4..], (uint)(long)value);
                size = 8;
                break;
            case SqlKind.Float:
                BinaryPrimitives.WriteDoubleLittleEndian(made, (double)value);
                size = 8;
                break;
            case SqlKind.Real:
                BinaryPrimitives.WriteSingleLittleEndian(made, (float)(double)value);
                size = 4;
                break;
            case SqlKind.UniqueIdentifier:
                Conversions.Unordered((byte[])value).CopyTo(made);
                size = 16;
                break;
            case SqlKind.DateTime:
                SqlDateTime clock = new(Moments.Read(value, type.Kind));
                BinaryPrimitives.WriteInt32LittleEndian(made, clock.DayTicks);
                BinaryPrimitives.WriteInt32LittleEndian(made[4..], clock.TimeTicks);
                size = 8;
                break;
            case SqlKind.SmallDateTime:
                BinaryPrimitives.WriteUInt16LittleEndian(made, (ushort)((long)value / 1440));
                BinaryPrimitives.WriteUInt16LittleEndian(made[2..], (ushort)((long)value % 1440));
                size = 4;
                break;
            case SqlKind.Date:
                BinaryPrimitives.WriteInt32LittleEndian(made, (int)(long)value);
                size = 3;
                break;
            case SqlKind.Time or SqlKind.DateTime2:
                long ticks = (long)value % TimeSpan.TicksPerDay;
                size = type.Scale <= 2 ? 3 : type.Scale <= 4 ? 4 : 5;
                BinaryPrimitives.WriteInt64LittleEndian(made, ticks / (long)Math.Pow(10, 7 - type.Scale));
                if (type.Kind == SqlKind.DateTime2)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(made[size..], (int)((long)value / TimeSpan.TicksPerDay));
                    size += 3;
                }
                break;
            default:
                BinaryPrimitives.WriteInt64LittleEndian(made, (long)value);
                size = type.Kind switch { SqlKind.Bit or SqlKind.TinyInt => 1, SqlKind.SmallInt => 2, SqlKind.Int or SqlKind.SmallMoney => 4, _ => 8 };
                break;
        }
        return !isNull && Fixed(type.Kind) != 0 ? Bytes(made[..size]) : Bytes((byte)size).Bytes(made[..size]);
    }

    private Writer Lengthy(byte[]? bytes, SqlType type)
    {
        if (type.IsOld)
        {
            // A pointer and a moment of its writing, which only a server that is asked by them again reads.
            return bytes is null ? Bytes(0) : Bytes(16).Bytes(new byte[24]).Int((uint)bytes.Length).Bytes(bytes);
        }
        if (!type.IsMax)
        {
            return bytes is null ? Short(0xFFFF) : Short(bytes.Length).Bytes(bytes);
        }
        if (bytes is null)
        {
            return Long(ulong.MaxValue);
        }
        _ = Long((ulong)bytes.Length);
        return (bytes.Length > 0 ? Int((uint)bytes.Length).Bytes(bytes) : this).Int(0);
    }
}
