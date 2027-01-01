using System.Buffers.Binary;

namespace Passenger.Win32;

/// <summary>The dots an inch a picture's file says it has: a PNG's pHYs, a JPEG's JFIF header, a BMP's own; 96 where it says
/// none.</summary>
internal static class Resolution
{
    private const float MetersToInches = 0.0254f;

    public static (float Across, float Down) Of(ReadOnlySpan<byte> file)
    {
        (float across, float down) = file switch
        {
            [0x89, (byte)'P', (byte)'N', (byte)'G', ..] => Png(file),
            [0xFF, 0xD8, 0xFF, 0xE0, _, _, (byte)'J', (byte)'F', (byte)'I', (byte)'F', ..] when file.Length > 18 => Jfif(file),
            [(byte)'B', (byte)'M', ..] when file.Length > 46 => (BinaryPrimitives.ReadInt32LittleEndian(file[38..]) * MetersToInches, BinaryPrimitives.ReadInt32LittleEndian(file[42..]) * MetersToInches),
            _ => default,
        };
        return across > 0 && down > 0 ? (across, down) : (GpGraphics.ScreenDots, GpGraphics.ScreenDots);
    }

    /// <summary>Each chunk's length, name, data and check in turn, up to the pixels.</summary>
    private static (float, float) Png(ReadOnlySpan<byte> file)
    {
        const int Signature = 8, Around = 12, PerMeter = 1;
        for (int at = Signature; at + Around <= file.Length;)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(file[at..]);
            ReadOnlySpan<byte> name = file.Slice(at + 4, 4);
            if (length < 0 || name.SequenceEqual("IDAT"u8))
            {
                break;
            }
            if (name.SequenceEqual("pHYs"u8) && length == 9 && at + 8 + length <= file.Length)
            {
                ReadOnlySpan<byte> data = file.Slice(at + 8, length);
                return data[8] == PerMeter ? (BinaryPrimitives.ReadInt32BigEndian(data) * MetersToInches, BinaryPrimitives.ReadInt32BigEndian(data[4..]) * MetersToInches) : default;
            }
            at += length + Around;
        }
        return default;
    }

    /// <summary>A PNG with a resolution of its own said after its header.</summary>
    public static byte[] Into(byte[] png, float across, float down)
    {
        const int Header = 33, Length = 9;
        const byte PerMeter = 1;
        byte[] chunk = new byte[Length + 12];
        BinaryPrimitives.WriteInt32BigEndian(chunk, Length);
        "pHYs"u8.CopyTo(chunk.AsSpan(4));
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(8), (int)(across / MetersToInches));
        BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(12), (int)(down / MetersToInches));
        chunk[16] = PerMeter;
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(17), Check(chunk.AsSpan(4, 4 + Length)));
        return [.. png.AsSpan(0, Header), .. chunk, .. png.AsSpan(Header)];
    }

    /// <summary>A JPEG with a resolution of its own, in dots an inch, where its header has room for one.</summary>
    public static byte[] IntoJpeg(byte[] jpeg, float across, float down)
    {
        const int Unit = 13, Across = 14, Down = 16, Header = 20;
        if (jpeg.Length > Header && jpeg.AsSpan(6, 4).SequenceEqual("JFIF"u8))
        {
            jpeg[Unit] = 1;
            BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(Across), (ushort)MathF.Round(across));
            BinaryPrimitives.WriteUInt16BigEndian(jpeg.AsSpan(Down), (ushort)MathF.Round(down));
        }
        return jpeg;
    }

    /// <summary>A PNG chunk's check (CRC-32).</summary>
    private static uint Check(ReadOnlySpan<byte> data)
    {
        const uint Polynomial = 0xEDB88320;
        uint check = uint.MaxValue;
        foreach (byte each in data)
        {
            check ^= each;
            for (int bit = 0; bit < 8; bit++)
            {
                check = (check & 1) != 0 ? (check >> 1) ^ Polynomial : check >> 1;
            }
        }
        return ~check;
    }

    private static (float, float) Jfif(ReadOnlySpan<byte> file)
    {
        const int Unit = 13, Across = 14, Down = 16, PerInch = 1, PerCentimeter = 2;
        float scale = file[Unit] switch { PerInch => 1, PerCentimeter => 2.54f, _ => 0 };
        return (BinaryPrimitives.ReadUInt16BigEndian(file[Across..]) * scale, BinaryPrimitives.ReadUInt16BigEndian(file[Down..]) * scale);
    }
}
