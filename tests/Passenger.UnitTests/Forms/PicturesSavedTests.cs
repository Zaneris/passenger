using Passenger.Win32;
using SkiaSharp;

namespace Passenger.UnitTests.Forms;

/// <summary>Pictures a Windows Forms program saves (#3891): as large as it made them on every screen, and the file that was there left as it was where one can't be saved.</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class PicturesSavedTests
{
    private static readonly Guid Bmp = new("557cf400-1a04-11d3-9a73-0000f81ef32e"), Jpeg = new("557cf401-1a04-11d3-9a73-0000f81ef32e"), Gif = new("557cf402-1a04-11d3-9a73-0000f81ef32e"),
        Png = new("557cf406-1a04-11d3-9a73-0000f81ef32e");

    [Fact]
    public void A_picture_is_saved_as_the_program_made_it_or_not_at_all() => Cases.All(
        ("Its size is the program's at every scale", Its_size_is_the_programs_at_every_scale),
        ("A designer's own frame keeps each pixel it was drawn with", A_designers_own_frame_keeps_each_pixel_it_was_drawn_with),
        ("One that can't be saved leaves the file that was there", One_that_cannot_be_saved_leaves_the_file_that_was_there),
        ("A pixel that shows nothing keeps its color", A_pixel_that_shows_nothing_keeps_its_color),
        ("A GIF holds the colors it has room for", A_GIF_holds_the_colors_it_has_room_for),
        ("A GIF of many colors is near them", A_GIF_of_many_colors_is_near_them));

    private static void A_designers_own_frame_keeps_each_pixel_it_was_drawn_with()
    {
        Surface surface = Surface.Of(100, 60, 2, opaque: false);
        surface.Canvas.Clear(SKColors.Teal);
        nint image = Handles.Add(new GpImage(surface));
        string file = Path.Combine(Path.GetTempPath(), $"saved-{Guid.NewGuid():N}");
        try
        {
            foreach ((bool fine, int width, int height) in new[] { (true, 200, 120), (false, 100, 60) })
            {
                FormsScreen.SavesFine = fine;
                Assert.Equal(0, Save(image, file, Png));
                using SKBitmap back = SKBitmap.Decode(file);
                Assert.True((back.Width, back.Height) == (width, height), $"Drawn at 2 pixels a unit and saved {(fine ? "for a designer" : "by an app")}, it is {back.Width} by {back.Height}");
            }
        }
        finally
        {
            FormsScreen.SavesFine = false;
            ImageCalls.GdipDisposeImage(image);
            File.Delete(file);
        }
    }

    private static void Its_size_is_the_programs_at_every_scale()
    {
        foreach (float scale in new[] { 1, 1.5f, 2 })
        {
            foreach (Guid encoder in new[] { Bmp, Jpeg, Gif, Png })
            {
                Surface surface = Surface.Of(100, 60, scale, opaque: false);
                surface.Canvas.Clear(SKColors.Teal);
                nint image = Handles.Add(new GpImage(surface));
                string file = Path.Combine(Path.GetTempPath(), $"saved-{Guid.NewGuid():N}");
                try
                {
                    Assert.Equal(0, Save(image, file, encoder));
                    using SKBitmap back = SKBitmap.Decode(file);
                    Assert.True((back.Width, back.Height) == (100, 60), $"A picture of 100 by 60 is saved as {back.Width} by {back.Height} at a scale of {scale} by {encoder}");
                    SKColor middle = back.GetPixel(50, 30);
                    Assert.True(Math.Abs(middle.Green - SKColors.Teal.Green) < 4 && middle.Red < 4, $"It is {middle} in its middle at a scale of {scale} by {encoder}");
                    Assert.True(surface.Scale == scale, "A picture that was saved is shown less finely from then on");
                    Assert.True(encoder != Png || new FileInfo(file).Length < 100 * 60 * 4 / 10, $"A PNG of one color has {new FileInfo(file).Length} bytes, as if nothing packed it");
                }
                finally
                {
                    ImageCalls.GdipDisposeImage(image);
                    File.Delete(file);
                }
            }
        }
    }

    private static void One_that_cannot_be_saved_leaves_the_file_that_was_there()
    {
        string file = Path.Combine(Path.GetTempPath(), $"kept-{Guid.NewGuid():N}");
        nint image = Handles.Add(new GpImage(Surface.Of(10, 10, 1, opaque: false))), wide = Handles.Add(new GpImage(Surface.Of(70_000, 1, 1, opaque: false)));
        try
        {
            File.WriteAllText(file, "what was there");
            Assert.Throws<ErrorAnsweredException>(() => Save(image, file, Guid.NewGuid()));
            // No JPEG is as wide.
            Assert.Throws<NotSupportedException>(() => Save(wide, file, Jpeg));
            Assert.Equal("what was there", File.ReadAllText(file));
        }
        finally
        {
            ImageCalls.GdipDisposeImage(image);
            ImageCalls.GdipDisposeImage(wide);
            File.Delete(file);
        }
    }

    /// <summary>The white a PNG's picture stands on, which a JPEG shows: black, it is another picture (#3941).</summary>
    private static void A_pixel_that_shows_nothing_keeps_its_color()
    {
        const int Side = 6;
        const uint Unseen = 0x00FFFFFF, Red = 0xFFFF0000;
        // White that shows nothing, and red in one corner.
        uint[] pixels = [.. Enumerable.Range(0, Side * Side).Select(at => at == 0 ? Red : Unseen)];
        nint image = 0, clone = 0, back = 0, graphics = 0;
        string file = Path.Combine(Path.GetTempPath(), $"unseen-{Guid.NewGuid():N}");
        try
        {
            image = PhotoRowsTests.Made(pixels, Side, Side);
            Holds(image, (0, 0), "as it was given");
            Assert.Equal(0, ImageCalls.GdipCloneImage(image, &clone));
            Assert.Equal(0, ImageCalls.GdipImageRotateFlip(clone, 1));
            Holds(clone, (Side - 1, 0), "cloned and turned");
            Assert.Equal(0, Save(image, file, Png));
            fixed (char* name = file)
            {
                Assert.Equal(0, ImageCalls.GdipLoadImageFromFile(name, &back));
            }
            Holds(back, (0, 0), "read back from a PNG");
            Assert.Equal(0, Save(back, file, Bmp));
            using (SKBitmap shown = SKBitmap.Decode(file))
            {
                Assert.True(shown.GetPixel(3, 3) == SKColors.White, $"A BMP shows what was white and unseen as {shown.GetPixel(3, 3)}");
            }
            // Cleared, a picture has nothing of it, as on Windows.
            Assert.Equal(0, GraphicsCalls.GdipGetImageGraphicsContext(image, &graphics));
            Assert.Equal(0, DrawingCalls.GdipGraphicsClear(graphics, Unseen));
            Assert.Equal(0u, At(image, 3, 3));
        }
        finally
        {
            GraphicsCalls.GdipDeleteGraphics(graphics);
            Array.ForEach([image, clone, back], each => ImageCalls.GdipDisposeImage(each));
            File.Delete(file);
        }

        static void Holds(nint of, (int X, int Y) red, string how)
        {
            Assert.True(At(of, red.X, red.Y) == Red, $"The picture {how} has {At(of, red.X, red.Y):X8} where it is red");
            Assert.True(At(of, 3, 3) == Unseen, $"The picture {how} has {At(of, 3, 3):X8} where it is white and unseen");
        }

        static uint At(nint of, int x, int y)
        {
            uint color = 0;
            Assert.Equal(0, ImageCalls.GdipBitmapGetPixel(of, x, y, &color));
            return color;
        }
    }

    private static int Save(nint image, string file, Guid encoder)
    {
        fixed (char* name = file)
        {
            return CodecCalls.GdipSaveImageToFile(image, name, &encoder, 0);
        }
    }

    /// <summary>Of every size a run may end at, and noise that fills the table of runs again and again.</summary>
    private static void A_GIF_holds_the_colors_it_has_room_for()
    {
        Random random = new(5);
        for (int round = 0; round < 160; round++)
        {
            (int width, int height, int colors) = round < 150 ? (1 + random.Next(40), 1 + random.Next(40), 1 + random.Next(252)) : (200 + random.Next(100), 200, 252);
            uint[] named = [.. Enumerable.Range(0, colors).Select(_ => 0xFF000000 | (uint)random.Next(1 << 24))];
            uint[] pixels = [.. Enumerable.Range(0, width * height).Select(_ => named[random.Next(colors)])];
            uint[] back = Read(GifFile.Write(pixels, width, height), width, height);
            int alike = pixels.AsSpan().CommonPrefixLength(back);
            Assert.True(alike == pixels.Length, $"Round {round}, {width} by {height} in {colors} colors: pixel {alike} comes back as another color");
        }
    }

    private static void A_GIF_of_many_colors_is_near_them()
    {
        const int Side = 128;
        uint[] pixels = [.. Enumerable.Range(0, Side * Side).Select(at => 0xFF000000 | (uint)((at % Side * 2) << 16) | (uint)((at / Side * 2) << 8) | (uint)(255 - (at % Side)))];
        uint[] back = Read(GifFile.Write(pixels, Side, Side), Side, Side);
        // Over any eight by eight the errors make each other good.
        for (int part = 0; part < 24; part += 8)
        {
            for (int y = 0; y < Side; y += 8)
            {
                for (int x = 0; x < Side; x += 8)
                {
                    int shift = part, left = x, top = y;
                    double Mean(uint[] of) => Enumerable.Range(0, 64).Average(at => (int)((of[((top + (at / 8)) * Side) + left + (at % 8)] >> shift) & 0xFF));
                    Assert.True(Math.Abs(Mean(pixels) - Mean(back)) < 12, $"Around {x}, {y} a GIF is {Mean(back):0} where the picture is {Mean(pixels):0}");
                }
            }
        }
    }

    private static uint[] Read(byte[] file, int width, int height)
    {
        using SKBitmap read = SKBitmap.Decode(file) ?? throw new InvalidOperationException("the GIF is none");
        Assert.Equal((width, height), (read.Width, read.Height));
        return PixelRows.Part(read, 0, 0, width, height);
    }
}
