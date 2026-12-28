using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Passenger.WindowsForms.Build;

/// <summary>An assembly built for one of Windows' processors though nothing in it is of any: many old projects say x86, for a driver or by habit, and .NET loads one marked so on that
/// processor alone.</summary>
internal static class Processors
{
    private const int FlagsAt = 16;

    /// <summary>The assembly as one for any processor; null where it is one already, where it has machine code of its own, or where it is none.</summary>
    public static byte[]? ForAny(byte[] assembly)
    {
        const CorFlags Marks = CorFlags.Requires32Bit | CorFlags.Prefers32Bit;
        PEHeaders headers;
        try
        {
            headers = new PEHeaders(new MemoryStream(assembly));
        }
        catch (BadImageFormatException)
        {
            return null;
        }
        if (headers.CorHeader is not { } header || !header.Flags.HasFlag(CorFlags.ILOnly) || (headers.CoffHeader.Machine == Machine.I386 && !header.Flags.HasFlag(CorFlags.Requires32Bit)))
        {
            return null;
        }
        byte[] any = [.. assembly];
        // What .NET takes on every processor says that it is for this one, and doesn't require it.
        BinaryPrimitives.WriteUInt16LittleEndian(any.AsSpan(headers.CoffHeaderStartOffset), (ushort)Machine.I386);
        BinaryPrimitives.WriteInt32LittleEndian(any.AsSpan(headers.CorHeaderStartOffset + FlagsAt), (int)(header.Flags & ~Marks));
        return any;
    }

    /// <summary>Writes each of these that needs it into a folder, under its own name; one that needs none has no copy there.</summary>
    public static void Write(string folder, IEnumerable<string> assemblies)
    {
        Directory.CreateDirectory(folder);
        foreach (string assembly in assemblies)
        {
            string into = Path.Combine(folder, Path.GetFileName(assembly));
            if (ForAny(File.ReadAllBytes(assembly)) is not { } any)
            {
                File.Delete(into);
            }
            else if (!File.Exists(into) || !File.ReadAllBytes(into).AsSpan().SequenceEqual(any))
            {
                File.WriteAllBytes(into, any);
            }
        }
    }
}
