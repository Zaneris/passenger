using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Passenger.WindowsForms.Build;

/// <summary>An assembly's file, added to at its end: its last section grows by what is added, and nothing before moves.</summary>
internal sealed class Image
{
    private const int CoffSize = 20, SectionSize = 40, VirtualSizeAt = 8, RawSizeAt = 16, ImageSizeAt = 56, ChecksumAt = 64, MetadataAt = 8, EntryAt = 20;

    private readonly PEHeaders headers;
    private readonly int last;
    private readonly List<byte> more = [];

    public Image(byte[] bytes, PEHeaders headers)
    {
        (Bytes, this.headers) = (bytes, headers);
        last = headers.SectionHeaders.Length - 1;
        SectionHeader section = headers.SectionHeaders[last];
        if (headers.SectionHeaders.Any(each => each.VirtualAddress > section.VirtualAddress || each.PointerToRawData > section.PointerToRawData) || section.PointerToRawData + section.SizeOfRawData != bytes.Length)
        {
            throw new EditException("something follows its last section");
        }
    }

    public byte[] Bytes { get; }

    /// <summary>Where in the file something of the loaded image lies.</summary>
    public int At(int address)
    {
        SectionHeader section = headers.SectionHeaders[headers.GetContainingSectionIndex(address)];
        return address - section.VirtualAddress + section.PointerToRawData;
    }

    /// <summary>Adds bytes; where in the loaded image they will lie.</summary>
    public int Add(ReadOnlySpan<byte> added)
    {
        const int Aligned = 4;
        more.AddRange(new byte[-more.Count & (Aligned - 1)]);
        int at = headers.SectionHeaders[last].VirtualAddress + headers.SectionHeaders[last].SizeOfRawData + more.Count;
        more.AddRange(added);
        return at;
    }

    public void Point(int metadataAt, int metadataSize, int? entry)
    {
        Write(headers.CorHeaderStartOffset + MetadataAt, metadataAt);
        Write(headers.CorHeaderStartOffset + MetadataAt + 4, metadataSize);
        if (entry is int token)
        {
            Write(headers.CorHeaderStartOffset + EntryAt, token);
        }
    }

    private void Write(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(Bytes.AsSpan(at), value);

    /// <summary>The file with what was added.</summary>
    public byte[] ToArray()
    {
        PEHeader optional = headers.PEHeader!;
        SectionHeader section = headers.SectionHeaders[last];
        int size = section.SizeOfRawData + more.Count;
        int raw = Aligned(size, optional.FileAlignment);
        int header = headers.CoffHeaderStartOffset + CoffSize + headers.CoffHeader.SizeOfOptionalHeader + (last * SectionSize);
        Write(header + VirtualSizeAt, size);
        Write(header + RawSizeAt, raw);
        Write(headers.PEHeaderStartOffset + ImageSizeAt, Aligned(section.VirtualAddress + size, optional.SectionAlignment));
        Write(headers.PEHeaderStartOffset + ChecksumAt, 0);
        return [.. Bytes, .. more, .. new byte[raw - size]];

        static int Aligned(int size, int to) => (size + to - 1) / to * to;
    }
}
