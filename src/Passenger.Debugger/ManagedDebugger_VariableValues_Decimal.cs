using System.Buffers.Binary;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

public partial class ManagedDebugger
{
    /// <summary>A decimal's text as a row shows it (<see cref="DecimalText"/>), read from its fields by their names, which
    /// differ between runtimes; its type in braces where they are not those of a decimal.</summary>
    private static string GetDecimalValueString(ICorDebugObjectValue corDebugObjectValue) =>
        DecimalBits(corDebugObjectValue) is { } bits && DecimalText(bits) is { } text ? text : "{decimal}";

    /// <summary>A decimal's 16 bytes as the runtime lays them (its flags, its high word, then its low 64 bits), read from its
    /// fields by their names; null where they are not those of a decimal.</summary>
    private static byte[]? DecimalBits(ICorDebugObjectValue corDebugObjectValue)
    {
        IMetaDataImport metaDataImport = corDebugObjectValue.Class.Module.GetMetaDataInterface<IMetaDataImport>();
        uint lo = 0, mid = 0, hi = 0, flags = 0;
        bool hasLo = false, hasMid = false, hasHi = false, hasFlags = false;
        foreach (mdFieldDef fieldDef in metaDataImport.EnumFields(corDebugObjectValue.Class.Token))
        {
            // Read at the field's own size, the room the value's bytes are written into wherever they come from.
            byte[] Read() => ((ICorDebugGenericValue)corDebugObjectValue.GetFieldValue(corDebugObjectValue.Class, fieldDef).UnwrapDebugValue()).GetValueAsBytes();

            switch (metaDataImport.GetFieldProps(fieldDef).szField)
            {
                case "lo" or "_lo32":
                    (lo, hasLo) = (BitConverter.ToUInt32(Read()), true);
                    break;
                case "mid":
                    (mid, hasMid) = (BitConverter.ToUInt32(Read()), true);
                    break;
                case "hi" or "_hi32":
                    (hi, hasHi) = (BitConverter.ToUInt32(Read()), true);
                    break;
                case "flags" or "_flags":
                    (flags, hasFlags) = (BitConverter.ToUInt32(Read()), true);
                    break;
                case "_lo64":
                    ulong low = BitConverter.ToUInt64(Read());
                    (lo, mid, hasLo, hasMid) = ((uint)low, (uint)(low >> 32), true, true);
                    break;
            }
        }
        if (!hasLo || !hasMid || !hasHi || !hasFlags)
        {
            return null;
        }
        byte[] bits = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(bits, flags);
        BinaryPrimitives.WriteUInt32LittleEndian(bits.AsSpan(4), hi);
        BinaryPrimitives.WriteUInt32LittleEndian(bits.AsSpan(8), lo);
        BinaryPrimitives.WriteUInt32LittleEndian(bits.AsSpan(12), mid);
        return bits;
    }
}
