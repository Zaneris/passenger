using System.Buffers.Binary;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>GIFs of several frames as a Windows Forms program shows them (#4113). What each frame shows by what its file says of the one before is held to Windows by tests/Win32Asks
/// (gif-frames); here are files of every size, frames asked for in any order, and files that are broken.</summary>
public sealed class GifFramesTests
{
    private const int Head = 13, Table = 768, Control = 8, Descriptor = 10;

    [Fact]
    public void A_GIF_that_moves_shows_each_frame_whatever_is_asked_for_and_in_which_order() => Cases.All(
        ("one frame of any size comes back by its colors", One_frame_comes_back),
        ("a frame is the same whichever was shown before it", A_frame_is_the_same_after_any_other),
        ("a file cut short or changed anywhere is read as far as it goes", A_broken_file_is_read_as_far_as_it_goes),
        ("a picture too large for memory is refused", A_picture_too_large_is_refused),
        ("a long one keeps one frame of its pixels", A_long_one_keeps_one_frame));

    private static void One_frame_comes_back()
    {
        Random random = new(11);
        for (int round = 0; round < 120; round++)
        {
            (int width, int height, int count) = round < 112 ? (1 + random.Next(40), 1 + random.Next(40), 1 + random.Next(252)) : (200 + random.Next(100), 200, 252);
            uint[] pixels = Noise(random, width, height, count);
            GifFrames read = GifFrames.Of(GifFile.Write(pixels, width, height))!;
            PictureRows rows = read.Alone();
            uint[] back = new uint[width * height];
            for (int y = 0; y < height; y++)
            {
                rows.Colors(0, y, back.AsSpan(y * width, width));
            }
            rows.Free();
            Assert.True(pixels.AsSpan().SequenceEqual(back), $"Round {round}: {width} by {height} in {count} colors comes back otherwise");
        }
    }

    private static void A_frame_is_the_same_after_any_other()
    {
        Random random = new(12);
        for (int round = 0; round < 40; round++)
        {
            byte[] file = Moving(random, 2 + random.Next(9));
            GifFrames inTurn = GifFrames.Of(file)!, anyhow = GifFrames.Of(file)!;
            uint[][] shown = [.. Enumerable.Range(0, inTurn.Count).Select(at => inTurn.Show(at).ToArray())];
            for (int i = 0; i < 30; i++)
            {
                int at = random.Next(anyhow.Count);
                Assert.True(anyhow.Show(at).SequenceEqual(shown[at]), $"Round {round}: frame {at} of {anyhow.Count} isn't the same once others were shown");
            }
        }
    }

    private static void A_broken_file_is_read_as_far_as_it_goes()
    {
        Random random = new(13);
        for (int round = 0; round < 1500; round++)
        {
            byte[] file = Moving(random, 3);
            if (round % 2 == 0)
            {
                file = file[..random.Next(file.Length)];
            }
            for (int i = round % 2 == 0 ? 0 : 1 + random.Next(6); i > 0; i--)
            {
                // Not its size, which would only make it a large one.
                int at = 10 + random.Next(file.Length - 10);
                file[at] = (byte)random.Next(256);
            }
            if (GifFrames.Of(file) is not { } read)
            {
                continue;
            }
            for (int at = 0; at < read.Count && read.Count > 1; at++)
            {
                Assert.Equal(read.Width * read.Height, read.Show(at).Length);
            }
            if (read.Count == 1)
            {
                read.Alone().Free();
            }
        }
    }

    private static void A_picture_too_large_is_refused()
    {
        byte[] file = Moving(new Random(14), 2);
        file.AsSpan(6, 4).Fill(0xFF);
        Assert.Null(GifFrames.Of(file));
    }

    private static void A_long_one_keeps_one_frame()
    {
        const int Frames = 200;
        GifFrames read = GifFrames.Of(Moving(new Random(15), Frames, 160, 120))!;
        Assert.Equal(Frames, read.Count);
        read.Show(Frames - 1);
        long before = GC.GetAllocatedBytesForCurrentThread();
        uint[] first = read.Show(0).ToArray();
        Assert.Equal(read.Width * read.Height, first.Length);
        // One frame made anew allocates its own numbers and little else: were all kept, or all made again, it would be a hundred times that.
        Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 20L * first.Length * sizeof(uint), "Showing the first again costs as much as all of them");
    }

    private static uint[] Noise(Random random, int width, int height, int count)
    {
        uint[] named = [.. Enumerable.Range(0, count).Select(_ => 0xFF000000 | (uint)random.Next(1 << 24))];
        return [.. Enumerable.Range(0, width * height).Select(_ => named[random.Next(count)])];
    }

    /// <summary>A file of frames that each are a part of it, with colors of their own, by what they say is to become of them.</summary>
    private static byte[] Moving(Random random, int count, int width = 24, int height = 17)
    {
        List<byte> file = [.. "GIF89a"u8, .. Two(width), .. Two(height), 0xF7, (byte)random.Next(256), 0, .. Enumerable.Range(0, Table).Select(_ => (byte)random.Next(256))];
        for (int i = 0; i < count; i++)
        {
            (int across, int down) = (1 + random.Next(width), 1 + random.Next(height));
            byte[] alone = GifFile.Write(Noise(random, across, down, 1 + random.Next(30)), across, down);
            file.AddRange([0x21, 0xF9, 4, (byte)((random.Next(4) << 2) | random.Next(2)), .. Two(random.Next(50)), (byte)random.Next(30), 0]);
            file.AddRange([0x2C, .. Two(random.Next(width)), .. Two(random.Next(height)), .. Two(across), .. Two(down), 0x87, .. alone[Head..(Head + Table)], .. alone[(Head + Table + Control + Descriptor)..^1]]);
        }
        return [.. file, 0x3B];
    }

    private static byte[] Two(int value)
    {
        byte[] made = new byte[sizeof(ushort)];
        BinaryPrimitives.WriteUInt16LittleEndian(made, (ushort)value);
        return made;
    }
}
