using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

namespace Passenger.WindowsForms.Build;

/// <summary>A method's signature (ECMA-335, II.23.2) written for another assembly: the same bytes, but for the numbers of the types it
/// names, which are the other's.</summary>
internal static class SignatureCopy
{
    private const byte LastPlain = 0x0E, Pointer = 0x0F, ByReference = 0x10, ValueType = 0x11, Class = 0x12, Generic = 0x15, TypedReference = 0x16, Native = 0x18, Unsigned = 0x19, Object = 0x1C, Array = 0x1D, Required = 0x1F, Optional = 0x20;

    /// <summary>The signature of a static method that is generic in nothing, each type it names given by its number in the other assembly.</summary>
    public static byte[] Of(MetadataReader metadata, BlobHandle signature, Func<EntityHandle, int> named)
    {
        BlobReader from = metadata.GetBlobReader(signature);
        List<byte> to = [];
        byte header = from.ReadByte();
        if (header != 0)
        {
            throw new EditException("a helper is not a plain static method");
        }
        to.Add(header);
        int arguments = from.ReadCompressedInteger();
        to.AddRange(Compressed(arguments));
        for (int i = 0; i <= arguments; i++)
        {
            Type(ref from, to, named);
        }
        return [.. to];
    }

    private static void Type(ref BlobReader from, List<byte> to, Func<EntityHandle, int> named)
    {
        byte kind = from.ReadByte();
        to.Add(kind);
        switch (kind)
        {
            case <= LastPlain or TypedReference or Native or Unsigned or Object:
                break;
            case Pointer or ByReference or Array:
                Type(ref from, to, named);
                break;
            case ValueType or Class:
                to.AddRange(Compressed(named(from.ReadTypeHandle())));
                break;
            case Required or Optional:
                to.AddRange(Compressed(named(from.ReadTypeHandle())));
                Type(ref from, to, named);
                break;
            case Generic:
                to.Add(from.ReadByte());
                to.AddRange(Compressed(named(from.ReadTypeHandle())));
                int arguments = from.ReadCompressedInteger();
                to.AddRange(Compressed(arguments));
                for (int i = 0; i < arguments; i++)
                {
                    Type(ref from, to, named);
                }
                break;
            default:
                throw new EditException($"a helper takes or gives a type of a kind (0x{kind:X}) that is not written for others");
        }
    }

    public static byte[] Compressed(int value)
    {
        BlobBuilder written = new();
        written.WriteCompressedInteger(value);
        return written.ToArray();
    }
}
