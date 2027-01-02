using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A photo in a Windows Forms program is turned, read and written by whole rows. A pixel set by itself goes through a canvas of its own, which the bytes allocated tell however
/// fast the machine is: a photo's twelve million took ten seconds, in which the program answered nothing.</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class PhotoRowsTests
{
    private const int Width = 400, Height = 300, Argb = 0x26200A, Premultiplied = 0xE200B, Rgb = 0x21808;

    /// <summary>What may be allocated for a pixel: its four bytes, in a few copies.</summary>
    private const int MostForPixel = 24;

    [Fact]
    public void A_photo_is_worked_on_by_rows_and_keeps_its_pixels() => Cases.All(
        ("Turning one goes by rows", () => GoesByRows("turning it", image => ImageCalls.GdipImageRotateFlip(image, 1))),
        ("Mirroring one goes by rows", () => GoesByRows("mirroring it", image => ImageCalls.GdipImageRotateFlip(image, 4))),
        ("Its pixels are handed over and taken by rows", Its_pixels_are_handed_over_and_taken_by_rows),
        ("Every turn puts each pixel where it belongs", Every_turn_puts_each_pixel_where_it_belongs),
        ("What is written is what is read", What_is_written_is_what_is_read),
        ("Pixels written without how solid they are are solid", Pixels_written_without_how_solid_they_are_are_solid));

    private static void Its_pixels_are_handed_over_and_taken_by_rows()
    {
        foreach (int format in new[] { Argb, Premultiplied, Rgb })
        {
            GoesByRows($"reading and writing format {format:X}", image =>
            {
                ImageCalls.Bits held = default;
                Assert.Equal(0, ImageCalls.GdipBitmapLockBits(image, null, 3, format, &held));
                Assert.Equal(0, ImageCalls.GdipBitmapUnlockBits(image, &held));
            });
        }
    }

    private static void GoesByRows(string what, Action<nint> does)
    {
        nint image = Made(Width, Height, (x, y) => 0xFF000000 | (uint)((x << 8) | (y & 0xFF)));
        try
        {
            // Once before, as the first of each makes what stays.
            does(image);
            long before = GC.GetAllocatedBytesForCurrentThread();
            does(image);
            long each = (GC.GetAllocatedBytesForCurrentThread() - before) / (Width * Height);
            Assert.True(each <= MostForPixel, $"{what} allocates {each} bytes for every pixel, so it goes by single pixels and a photo freezes the program for seconds");
        }
        finally
        {
            ImageCalls.GdipDisposeImage(image);
        }
    }

    private static void Every_turn_puts_each_pixel_where_it_belongs()
    {
        const int Wide = 5, High = 3;
        static uint Mark(int x, int y) => 0xFF000000 | (uint)((x * 40) << 16) | (uint)((y * 60) << 8);
        for (int kind = 0; kind < 8; kind++)
        {
            nint image = Made(Wide, High, Mark);
            Assert.Equal(0, ImageCalls.GdipImageRotateFlip(image, kind));
            bool upright = kind % 2 == 0;
            (int width, int height) = upright ? (Wide, High) : (High, Wide);
            uint[] seen = Read(image, width, height);
            for (int y = 0; y < High; y++)
            {
                for (int x = 0; x < Wide; x++)
                {
                    // By quarters with the clock, and then mirrored across.
                    (int toX, int toY) = (kind & 3) switch { 1 => (High - 1 - y, x), 2 => (Wide - 1 - x, High - 1 - y), 3 => (y, Wide - 1 - x), _ => (x, y) };
                    toX = kind >= 4 ? width - 1 - toX : toX;
                    Assert.True(seen[(toY * width) + toX] == Mark(x, y), $"Turned by {kind}, the pixel {x}, {y} is not at {toX}, {toY}: the picture is shown wrong");
                }
            }
            ImageCalls.GdipDisposeImage(image);
        }
    }

    private static void What_is_written_is_what_is_read()
    {
        uint[] colors = [0xFF102030, 0x80FF8000, 0x00000000, 0xFFFFFFFF, 0x01FF0000, 0xC0804020];
        nint image = Made(3, 2, (x, y) => colors[(y * 3) + x]);
        Assert.Equal(colors, Read(image, 3, 2));
        ImageCalls.GdipDisposeImage(image);
    }

    /// <summary>The fourth byte of such a pixel is nobody's, and programs leave it 0: taken for how solid it is, a picture would show nothing.</summary>
    private static void Pixels_written_without_how_solid_they_are_are_solid()
    {
        const int Plain = 0x22009, Written = 2;
        foreach (int format in new[] { Argb, Plain, Rgb })
        {
            nint image = 0;
            Assert.Equal(0, ImageCalls.GdipCreateBitmapFromScan0(4, 2, 0, format, null, &image));
            ImageCalls.Bits held = default;
            Assert.Equal(0, ImageCalls.GdipBitmapLockBits(image, null, Written, Plain, &held));
            new Span<uint>((void*)held.Scan, 8).Fill(0x00102030);
            Assert.Equal(0, ImageCalls.GdipBitmapUnlockBits(image, &held));
            uint[] back = Read(image, 4, 2);
            Assert.True(back.All(each => each == 0xFF102030), $"Written without how solid it is into format {format:X}, a pixel is {back[0]:X8}, so the picture is seen through");
            ImageCalls.GdipDisposeImage(image);
        }
    }

    private static nint Made(int width, int height, Func<int, int, uint> color) => Made([.. Enumerable.Range(0, width * height).Select(at => color(at % width, at / width))], width, height);

    /// <summary>A picture of its own of these pixels: one made over a program's memory needs that as long as it is there.</summary>
    internal static nint Made(uint[] pixels, int width, int height)
    {
        nint image = 0;
        Assert.Equal(0, ImageCalls.GdipCreateBitmapFromScan0(width, height, 0, Argb, null, &image));
        ImageCalls.Bits held = default;
        Assert.Equal(0, ImageCalls.GdipBitmapLockBits(image, null, 2, Argb, &held));
        pixels.CopyTo(new Span<uint>((void*)held.Scan, pixels.Length));
        Assert.Equal(0, ImageCalls.GdipBitmapUnlockBits(image, &held));
        return image;
    }

    private static uint[] Read(nint image, int width, int height)
    {
        ImageCalls.Bits held = default;
        Assert.Equal(0, ImageCalls.GdipBitmapLockBits(image, null, 1, Argb, &held));
        Assert.Equal((width, height), ((int)held.Width, (int)held.Height));
        uint[] pixels = new uint[width * height];
        for (int y = 0; y < height; y++)
        {
            new ReadOnlySpan<uint>((byte*)held.Scan + (y * held.Stride), width).CopyTo(pixels.AsSpan(y * width));
        }
        Assert.Equal(0, ImageCalls.GdipBitmapUnlockBits(image, &held));
        return pixels;
    }
}
