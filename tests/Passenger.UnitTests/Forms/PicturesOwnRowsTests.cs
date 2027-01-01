using System.Runtime.InteropServices;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A picture's pixels are in its own format, byte for byte, whatever is drawn on it or from it: what each side has newer reaches the other, and nothing else changes. How each format
/// becomes another is held to Windows' answers ("formats" in tests/Win32Asks).</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class PicturesOwnRowsTests
{
    private const int Width = 8, Height = 6, Stride = Width * sizeof(uint), Reads = 1, Writes = 2;

    /// <summary>A color that hardly shows, which Skia keeps as another.</summary>
    private const uint Faint = 0x0328FA82, Blue = 0xFF0000FF, Red = 0xFFFF0000;

    [Fact]
    public void A_picture_keeps_each_pixel_as_it_was_given_until_it_is_drawn_on() => Cases.All(
        ("What is drawn leaves the other pixels as they are", What_is_drawn_leaves_the_other_pixels_as_they_are),
        ("A picture of the program's memory shows what comes there later", A_picture_of_the_programs_memory_shows_what_comes_there_later),
        ("What is drawn on it is in that memory once the Graphics is done", What_is_drawn_on_it_is_in_that_memory_once_the_Graphics_is_done),
        ("The program writes and draws in turn with one Graphics", The_program_writes_and_draws_in_turn_with_one_Graphics),
        ("Everything it held is given back", Everything_it_held_is_given_back),
        ("Chance", Whatever_is_done_in_whatever_order_both_sides_agree));

    private static nint Of(uint* memory, int format = PixelFormat.Argb32)
    {
        nint image = 0;
        Assert.Equal(0, ImageCalls.GdipCreateBitmapFromScan0(Width, Height, memory == null ? 0 : Stride, format, (byte*)memory, &image));
        return image;
    }

    private static uint At(nint image, int x, int y)
    {
        uint color = 0;
        Assert.Equal(0, ImageCalls.GdipBitmapGetPixel(image, x, y, &color));
        return color;
    }

    private static nint GraphicsOf(nint image)
    {
        nint graphics = 0;
        Assert.Equal(0, GraphicsCalls.GdipGetImageGraphicsContext(image, &graphics));
        return graphics;
    }

    private static void Fill(nint graphics, uint color, int x, int y, int width, int height)
    {
        nint brush = 0;
        Assert.Equal(0, BrushCalls.GdipCreateSolidFill(color, &brush));
        Assert.Equal(0, DrawingCalls.GdipFillRectangleI(graphics, brush, x, y, width, height));
        BrushCalls.GdipDeleteBrush(brush);
    }

    private static void Write(nint image, int x, int y, uint color)
    {
        ImageCalls.Bits held = default;
        RectI part = new() { X = x, Y = y, Width = 1, Height = 1 };
        Assert.Equal(0, ImageCalls.GdipBitmapLockBits(image, &part, Reads | Writes, PixelFormat.Argb32, &held));
        *(uint*)held.Scan = color;
        Assert.Equal(0, ImageCalls.GdipBitmapUnlockBits(image, &held));
    }

    /// <summary>A picture's pixel as it is drawn on another, over nothing.</summary>
    private static uint Drawn(nint image, int x, int y)
    {
        nint onto = Of(null), graphics = GraphicsOf(onto);
        Assert.Equal(0, PictureCalls.GdipDrawImageRectI(graphics, image, 0, 0, Width, Height));
        uint color = At(onto, x, y);
        GraphicsCalls.GdipDeleteGraphics(graphics);
        ImageCalls.GdipDisposeImage(onto);
        return color;
    }

    private static void What_is_drawn_leaves_the_other_pixels_as_they_are()
    {
        nint image = Of(null);
        for (int at = 0; at < Width * Height; at++)
        {
            Assert.Equal(0, ImageCalls.GdipBitmapSetPixel(image, at % Width, at / Width, Faint));
        }
        nint graphics = GraphicsOf(image);
        Fill(graphics, Blue, 2, 2, 3, 1);
        Assert.Equal((Blue, Faint, Faint), (At(image, 3, 2), At(image, 1, 2), At(image, 0, 0)));
        GraphicsCalls.GdipDeleteGraphics(graphics);
        ImageCalls.GdipDisposeImage(image);
    }

    private static void A_picture_of_the_programs_memory_shows_what_comes_there_later()
    {
        uint* memory = (uint*)NativeMemory.AllocZeroed(Stride * Height);
        nint image = Of(memory);
        memory[9] = Red;
        Assert.Equal((Red, Red), (At(image, 1, 1), Drawn(image, 1, 1)));
        // And again, as one frame of a film comes after the other.
        memory[9] = Blue;
        Assert.Equal((Blue, Blue), (Drawn(image, 1, 1), At(image, 1, 1)));
        ImageCalls.GdipDisposeImage(image);
        NativeMemory.Free(memory);
    }

    private static void What_is_drawn_on_it_is_in_that_memory_once_the_Graphics_is_done()
    {
        uint* memory = (uint*)NativeMemory.AllocZeroed(Stride * Height);
        memory[0] = Faint;
        nint image = Of(memory), graphics = GraphicsOf(image);
        Fill(graphics, Red, 1, 1, 1, 1);
        Assert.Equal(0, GraphicsCalls.GdipFlush(graphics, 0));
        Assert.Equal((Red, Faint), (memory[9], memory[0]));
        // What the program writes meanwhile stays, where nothing was drawn.
        memory[10] = Faint;
        Fill(graphics, Blue, 1, 1, 1, 1);
        GraphicsCalls.GdipDeleteGraphics(graphics);
        Assert.Equal((Blue, Faint), (memory[9], memory[10]));
        ImageCalls.GdipDisposeImage(image);
        memory[9] = 7;
        NativeMemory.Free(memory);
    }

    private static void The_program_writes_and_draws_in_turn_with_one_Graphics()
    {
        nint image = Of(null), graphics = GraphicsOf(image);
        Fill(graphics, Red, 0, 0, 4, 4);
        Write(image, 1, 1, Blue);
        Fill(graphics, Red, 2, 2, 1, 1);
        Assert.Equal((Blue, Red, Blue), (At(image, 1, 1), At(image, 2, 2), Drawn(image, 1, 1)));
        // Half red over what was written is mixed with that, and not with what was there before.
        Fill(graphics, 0x80FF0000, 1, 1, 1, 1);
        uint mixed = At(image, 1, 1);
        Assert.True((mixed & 0xFF) is > 100 and < 150 && (mixed >> 16 & 0xFF) is > 100 and < 150, $"Half red over blue is {mixed:X8}");
        GraphicsCalls.GdipDeleteGraphics(graphics);
        ImageCalls.GdipDisposeImage(image);
    }

    private static void Everything_it_held_is_given_back()
    {
        long before = PixelWeight.Held;
        uint* memory = (uint*)NativeMemory.AllocZeroed(200 * 200 * sizeof(uint));
        for (int round = 0; round < 4; round++)
        {
            nint image = 0, clone = 0;
            Assert.Equal(0, ImageCalls.GdipCreateBitmapFromScan0(200, 200, round % 2 == 0 ? 200 * sizeof(uint) : 0, PixelFormat.Argb32, round % 2 == 0 ? (byte*)memory : null, &image));
            nint graphics = GraphicsOf(image);
            Fill(graphics, Red, 1, 1, 50, 50);
            Write(image, 3, 3, Faint);
            Assert.Equal(0, ImageCalls.GdipCloneImage(image, &clone));
            Assert.Equal(0, ImageCalls.GdipImageRotateFlip(clone, 1));
            Assert.Equal(0, DrawingCalls.GdipGraphicsClear(graphics, 0));
            ImageCalls.GdipDisposeImage(image);
            GraphicsCalls.GdipDeleteGraphics(graphics);
            ImageCalls.GdipDisposeImage(clone);
        }
        NativeMemory.Free(memory);
        Assert.True(PixelWeight.Held == before, $"{PixelWeight.Held - before:N0} bytes of pixels are still held after everything was given back");
    }

    /// <summary>Drawing solid colors, writing by bits and by pixels, and the program's own memory, in any order: each pixel is what was done to it last.</summary>
    private static void Whatever_is_done_in_whatever_order_both_sides_agree()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            Random random = new(seed);
            bool isShared = seed % 2 == 0;
            uint* memory = (uint*)NativeMemory.AllocZeroed(Stride * Height);
            uint[] model = new uint[Width * Height];
            nint image = Of(isShared ? memory : null), graphics = 0;
            for (int step = 0; step < 60; step++)
            {
                (int x, int y) = (random.Next(Width), random.Next(Height));
                uint color = random.Next(3) switch { 0 => 0xFF000000 | (uint)random.Next(1 << 24), 1 => Faint, _ => (uint)random.NextInt64(1L << 32) };
                switch (random.Next(6))
                {
                    case 0:
                        graphics = graphics == 0 ? GraphicsOf(image) : graphics;
                        Fill(graphics, color | 0xFF000000, x, y, 1, 1);
                        model[(y * Width) + x] = color | 0xFF000000;
                        // So that the program's memory has it before the program writes there.
                        Assert.Equal(0, GraphicsCalls.GdipFlush(graphics, 0));
                        break;
                    case 1:
                        Write(image, x, y, color);
                        model[(y * Width) + x] = color;
                        break;
                    case 2:
                        Assert.Equal(0, ImageCalls.GdipBitmapSetPixel(image, x, y, color));
                        model[(y * Width) + x] = color;
                        break;
                    case 3 when isShared:
                        memory[(y * Width) + x] = color;
                        model[(y * Width) + x] = color;
                        break;
                    case 4 when graphics != 0:
                        GraphicsCalls.GdipDeleteGraphics(graphics);
                        graphics = 0;
                        break;
                    default:
                        _ = Drawn(image, x, y);
                        break;
                }
                uint[] now = [.. Enumerable.Range(0, model.Length).Select(at => At(image, at % Width, at / Width))];
                int alike = now.AsSpan().CommonPrefixLength(model);
                Assert.True(alike == model.Length, $"Seed {seed}, step {step}: pixel {alike} is {(alike < now.Length ? now[alike] : 0):X8} and not {(alike < now.Length ? model[alike] : 0):X8}");
            }
            GraphicsCalls.GdipDeleteGraphics(graphics);
            ImageCalls.GdipDisposeImage(image);
            NativeMemory.Free(memory);
        }
    }
}
