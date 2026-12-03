using System.Buffers.Binary;
using System.Globalization;
using Passenger.Core;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>The texts a value takes from what it stores, whichever way it was read: from the program as it runs or from a
/// recording's copy of it. A row's text and a record's printing of its members are written here alone, so Variables, the
/// hover card, a tracepoint, an agent's answer and the Timeline read a value alike.</summary>
public partial class ManagedDebugger
{
    /// <summary>A value's text that is its type alone, for a value with nothing else to show (an object whose ToString does not
    /// run or is its own, a delegate): its type as C# writes it, in braces (<see cref="TypeNames.Braced"/>).</summary>
    private static string TypeAlone(string type) => TypeNames.Braced(type);

    /// <summary>A decimal's text as a row shows it, its digits in the invariant culture, from its 16 bytes as the runtime
    /// lays them (its flags, its high word, then its low 64 bits); null for bytes no decimal holds.</summary>
    private static string? DecimalText(ReadOnlySpan<byte> bits) => DecimalOf(bits) is decimal value ? DecimalText(value) : null;

    /// <summary>A decimal's text as a row shows it, its digits in the invariant culture.</summary>
    private static string DecimalText(decimal value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A decimal from its 16 bytes as the runtime lays them; null for too few, or a scale or flags none has.</summary>
    private static decimal? DecimalOf(ReadOnlySpan<byte> bits)
    {
        if (bits.Length < 16)
        {
            return null;
        }
        int flags = BinaryPrimitives.ReadInt32LittleEndian(bits);
        int high = BinaryPrimitives.ReadInt32LittleEndian(bits[4..]);
        ulong low = BinaryPrimitives.ReadUInt64LittleEndian(bits[8..]);
        // Only the sign and a scale of at most 28 are a decimal's.
        return (flags & 0x7F00_FFFF) != 0 || ((flags >> 16) & 0xFF) > 28 ? null : new decimal([(int)low, (int)(low >> 32), high, flags]);
    }

    /// <summary>A primitive as a record's printing writes it, by its ToString: a bool's True or False, a character itself, a
    /// number in <paramref name="numbers"/>; null for another kind.</summary>
    private static string? PrintedPrimitive(CorElementType kind, ReadOnlySpan<byte> bytes, IFormatProvider numbers)
    {
        if (PrimitiveSize(kind) is not int size || bytes.Length < size)
        {
            return null;
        }
        return kind switch
        {
            CorElementType.BOOLEAN => bytes[0] != 0 ? bool.TrueString : bool.FalseString,
            CorElementType.CHAR => ((char)BinaryPrimitives.ReadUInt16LittleEndian(bytes)).ToString(),
            CorElementType.I1 => ((sbyte)bytes[0]).ToString(numbers),
            CorElementType.U1 => bytes[0].ToString(numbers),
            CorElementType.I2 => BinaryPrimitives.ReadInt16LittleEndian(bytes).ToString(numbers),
            CorElementType.U2 => BinaryPrimitives.ReadUInt16LittleEndian(bytes).ToString(numbers),
            CorElementType.I4 => BinaryPrimitives.ReadInt32LittleEndian(bytes).ToString(numbers),
            CorElementType.U4 => BinaryPrimitives.ReadUInt32LittleEndian(bytes).ToString(numbers),
            CorElementType.I8 or CorElementType.I => BinaryPrimitives.ReadInt64LittleEndian(bytes).ToString(numbers),
            CorElementType.U8 or CorElementType.U => BinaryPrimitives.ReadUInt64LittleEndian(bytes).ToString(numbers),
            CorElementType.R4 => BinaryPrimitives.ReadSingleLittleEndian(bytes).ToString(numbers),
            CorElementType.R8 => BinaryPrimitives.ReadDoubleLittleEndian(bytes).ToString(numbers),
            _ => null,
        };
    }

    /// <summary>A decimal as a record's printing writes it, by its ToString in <paramref name="numbers"/>; null for bytes no
    /// decimal holds.</summary>
    private static string? PrintedDecimal(ReadOnlySpan<byte> bits, IFormatProvider numbers) => DecimalOf(bits)?.ToString(numbers);

    /// <summary>An enum as a record's printing writes it, by its ToString, from its row's text: its flags joined by commas.</summary>
    private static string PrintedEnum(string shown) => shown.Replace(" | ", ", ", StringComparison.Ordinal);

    /// <summary>The bytes of a primitive of an element type, null for another kind.</summary>
    private static int? PrimitiveSize(CorElementType element) => element switch
    {
        CorElementType.BOOLEAN or CorElementType.I1 or CorElementType.U1 => 1,
        CorElementType.CHAR or CorElementType.I2 or CorElementType.U2 => 2,
        CorElementType.I4 or CorElementType.U4 or CorElementType.R4 => 4,
        CorElementType.I8 or CorElementType.U8 or CorElementType.R8 or CorElementType.I or CorElementType.U => 8,
        _ => null,
    };
}
