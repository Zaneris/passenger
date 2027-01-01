using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Passenger.Win32;

/// <summary>A program's own icon, as the compiler put it into its file (ApplicationIcon): the first of the file's, as Windows shows it.</summary>
internal static class ProgramIcon
{
    private const int Pictures = 3, Groups = 14, HeadLength = 6, OneLength = 14, OneInFileLength = 16;

    /// <summary>The icon with all its sizes as the bytes of an .ico file; null where the program has none, or its file isn't one of Windows' kind.</summary>
    public static byte[]? Of(Stream program)
    {
        try
        {
            using PEReader read = new(program, PEStreamOptions.LeaveOpen);
            return read.PEHeaders.PEHeader?.ResourceTableDirectory is { Size: > 0 } resources ? Of(read, resources.RelativeVirtualAddress) : null;
        }
        catch (Exception e) when (e is BadImageFormatException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static byte[]? Of(PEReader read, int at)
    {
        ReadOnlySpan<byte> table = read.GetSectionData(at).GetContent().AsSpan();
        if (Under(table, 0, Groups) is not { } groups || First(table, groups) is not { } group || First(table, group) is not { } said || Under(table, 0, Pictures) is not { } pictures)
        {
            return null;
        }
        ReadOnlySpan<byte> told = Data(read, table, said);
        int count = BinaryPrimitives.ReadUInt16LittleEndian(told[4..]);
        List<byte> heads = [.. told[..HeadLength]], bodies = [];
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> one = told.Slice(HeadLength + (i * OneLength), OneLength);
            if (Under(table, pictures, BinaryPrimitives.ReadUInt16LittleEndian(one[12..])) is not { } picture || First(table, picture) is not { } lies)
            {
                return null;
            }
            // A file says where each picture begins, where a program says by which number it goes.
            heads.AddRange(one[..12]);
            heads.AddRange(BitConverter.GetBytes(HeadLength + (count * OneInFileLength) + bodies.Count));
            bodies.AddRange(Data(read, table, lies));
        }
        return count == 0 ? null : [.. heads, .. bodies];
    }

    /// <summary>What lies under a number in a folder of the table; null where nothing does.</summary>
    private static int? Under(ReadOnlySpan<byte> table, int folder, int number)
    {
        int named = BinaryPrimitives.ReadUInt16LittleEndian(table[(folder + 12)..]), numbered = BinaryPrimitives.ReadUInt16LittleEndian(table[(folder + 14)..]);
        for (int i = named; i < named + numbered; i++)
        {
            int entry = folder + 16 + (i * 8);
            if (BinaryPrimitives.ReadInt32LittleEndian(table[entry..]) == number)
            {
                return Lies(table, entry);
            }
        }
        return null;
    }

    private static int? First(ReadOnlySpan<byte> table, int folder) =>
        BinaryPrimitives.ReadUInt16LittleEndian(table[(folder + 12)..]) + BinaryPrimitives.ReadUInt16LittleEndian(table[(folder + 14)..]) == 0 ? null : Lies(table, folder + 16);

    /// <summary>Where what an entry names lies; the highest bit alone says that it is a folder.</summary>
    private static int Lies(ReadOnlySpan<byte> table, int entry) => BinaryPrimitives.ReadInt32LittleEndian(table[(entry + 4)..]) & int.MaxValue;

    private static ReadOnlySpan<byte> Data(PEReader read, ReadOnlySpan<byte> table, int entry) =>
        read.GetSectionData(BinaryPrimitives.ReadInt32LittleEndian(table[entry..])).GetContent(0, BinaryPrimitives.ReadInt32LittleEndian(table[(entry + 4)..])).AsSpan();
}
