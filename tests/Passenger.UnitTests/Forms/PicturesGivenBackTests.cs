using System.Runtime.CompilerServices;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>The pixels of a Windows Forms program's pictures, which lie where .NET knows nothing of them, are gone as the program disposes of a picture, and stay while anything still draws on
/// them: by how many bytes are held. An app that showed one photo after another grew until the system ended it (#3892).</summary>
[Collection(Alone.Name)]
public sealed unsafe class PicturesGivenBackTests
{
    private const int Side = 200, Bytes = Side * Side * sizeof(uint), Argb = 0x26200A;

    [Fact]
    public void Pixels_go_as_their_picture_is_given_back_and_stay_while_it_is_drawn_on()
    {
        // What tests before this one forgot would be collected in the middle of a count, which is the whole process's.
        GC.Collect(2, GCCollectionMode.Forced, blocking: true);
        GC.WaitForPendingFinalizers();
        All();
    }

    private static void All() => Cases.All(
        ("A picture disposed of", () => Leaves(nothing: () => ImageCalls.GdipDisposeImage(Made()))),
        ("One with a Graphics that was given back first", A_picture_drawn_on_goes_with_it),
        ("One whose Graphics is still out goes with that", A_picture_whose_graphics_is_out_goes_with_that),
        ("A texture and its clones share one, which goes with the last", A_texture_and_its_clones_share_one_which_goes_with_the_last),
        ("One turned leaves nothing of what it was", A_turned_one_leaves_nothing_of_what_it_was),
        ("A handle made of one and deleted", A_handle_made_of_one_and_deleted),
        ("A bitmap with bits of the program's own goes once it is no longer chosen", A_bitmap_with_bits_goes_once_it_is_no_longer_chosen),
        ("One given back on another thread, or forgotten, is collected", One_given_back_on_another_thread_or_forgotten_is_collected),
        ("A cursor and the picture it was read from leave nothing", A_cursor_and_the_picture_it_was_read_from_leave_nothing),
        ("A bitmap given to the clipboard by hand goes as another takes its place", A_bitmap_given_to_the_clipboard_goes_as_another_takes_its_place),
        ("A part drawn of a large bitmap of few bits reads the rows it takes", A_part_drawn_of_a_large_bitmap_of_few_bits_reads_the_rows_it_takes),
        ("A picture that is gone is asked as on Windows", () => Assert.Equal(Flat.InvalidParameter, Failures.Answer(Assert.Throws<ErrorAnsweredException>(() => Flat.I(0)), failed: 1))));

    private static void Leaves(Action nothing)
    {
        long before = PixelWeight.Held;
        for (int i = 0; i < 5; i++)
        {
            nothing();
        }
        Assert.True(PixelWeight.Held == before, $"{PixelWeight.Held - before:N0} bytes of pixels are still held after five pictures of {Bytes:N0} were given back, so an app grows with each");
    }

    private static void A_bitmap_given_to_the_clipboard_goes_as_another_takes_its_place()
    {
        nint context = Contexts.CreateCompatibleDC(0);
        int before = Handles.Count<GdiBitmap>();
        nint last = 0;
        for (int i = 0; i < 5; i++)
        {
            last = Bitmaps.CreateCompatibleBitmap(context, 8, 8);
            Assert.Equal(1, ClipboardCalls.OpenClipboard(0));
            Assert.Equal(1, ClipboardCalls.EmptyClipboard());
            Assert.Equal(last, ClipboardCalls.SetClipboardData(ClipFormat.Bitmap, last));
            Assert.Equal(1, ClipboardCalls.CloseClipboard());
        }
        Assert.True(Handles.Count<GdiBitmap>() == before + 1 && Handles.Of<GdiBitmap>(last) is not null, $"{Handles.Count<GdiBitmap>() - before} bitmaps are kept after five were copied in turn, so an app that copies keeps each");
        ClipboardCalls.OpenClipboard(0);
        ClipboardCalls.EmptyClipboard();
        ClipboardCalls.CloseClipboard();
        Assert.Equal(before, Handles.Count<GdiBitmap>());
        Contexts.DeleteDC(context);
    }

    /// <summary>A map or a sheet of tiles of 256 colors is drawn from a small part at a time, sixty times a second: each time all of it was read from its bits.</summary>
    private static void A_part_drawn_of_a_large_bitmap_of_few_bits_reads_the_rows_it_takes()
    {
        const int Large = 400, Part = 16, Left = 30, Top = 100;
        byte* given = stackalloc byte[sizeof(BitmapHeader) + (256 * sizeof(uint))];
        foreach (int way in new[] { 1, -1 })
        {
            *(BitmapHeader*)given = new BitmapHeader { Size = (uint)sizeof(BitmapHeader), Width = Large, Height = Large * way, Planes = 1, BitCount = 8 };
            for (uint i = 0; i < 256; i++)
            {
                ((uint*)(given + sizeof(BitmapHeader)))[i] = i;
            }
            nint bits = 0, from = Contexts.CreateCompatibleDC(0), to = Contexts.CreateCompatibleDC(0), large = Bitmaps.CreateDIBSection(from, (BitmapHeader*)given, 0, &bits, 0, 0), small = Bitmaps.CreateCompatibleBitmap(to, Part, Part);
            for (int at = 0; at < Large * Large; at++)
            {
                ((byte*)bits)[at] = (byte)(way < 0 ? at / Large : Large - 1 - (at / Large));
            }
            nint was = Contexts.SelectObject(from, large), before = Contexts.SelectObject(to, small);
            GdiBitmap held = Handles.Of<GdiBitmap>(large)!;
            long read = held.RowsRead;
            for (int draws = 0; draws < 3; draws++)
            {
                Assert.Equal(1, Drawing.BitBlt(to, 0, 0, Part, Part, from, Left, Top, 0xCC0020));
            }
            Assert.Equal((uint)Top, ByHandWindowCalls.GetPixel(to, 0, 0) >> 16);
            Assert.Equal((uint)(Top + Part - 1), ByHandWindowCalls.GetPixel(to, Part - 1, Part - 1) >> 16);
            Assert.True(held.RowsRead - read <= 3 * Part, $"{held.RowsRead - read} rows are read of a bitmap of {Large} as {Part} of them are drawn three times");
            Contexts.SelectObject(from, was);
            Contexts.SelectObject(to, before);
            Contexts.DeleteDC(from);
            Contexts.DeleteDC(to);
            Contexts.DeleteObject(large);
            Contexts.DeleteObject(small);
        }
    }

    private static nint Made()
    {
        nint image = 0;
        Assert.Equal(0, ImageCalls.GdipCreateBitmapFromScan0(Side, Side, 0, Argb, null, &image));
        return image;
    }

    private static nint GraphicsOf(nint image)
    {
        nint graphics = 0;
        Assert.Equal(0, GraphicsCalls.GdipGetImageGraphicsContext(image, &graphics));
        return graphics;
    }

    private static void A_picture_drawn_on_goes_with_it() => Leaves(nothing: () =>
    {
        nint image = Made(), graphics = GraphicsOf(image);
        Assert.Equal(0, DrawingCalls.GdipGraphicsClear(graphics, 0xFFFF0000));
        GraphicsCalls.GdipDeleteGraphics(graphics);
        ImageCalls.GdipDisposeImage(image);
    });

    private static void A_picture_whose_graphics_is_out_goes_with_that() => Leaves(nothing: () =>
    {
        long before = PixelWeight.Held;
        nint image = Made(), graphics = GraphicsOf(image), context = 0;
        ImageCalls.GdipDisposeImage(image);
        Assert.Equal(before + Bytes, PixelWeight.Held);
        Assert.Equal(0, DrawingCalls.GdipGraphicsClear(graphics, 0xFFFF0000));
        Assert.Equal(0, GraphicsCalls.GdipGetDC(graphics, &context));
        Assert.Equal(0xFFu, ByHandWindowCalls.GetPixel(context, 3, 3));
        GraphicsCalls.GdipReleaseDC(graphics, context);
        GraphicsCalls.GdipDeleteGraphics(graphics);
    });

    private static void A_texture_and_its_clones_share_one_which_goes_with_the_last() => Leaves(nothing: () =>
    {
        long before = PixelWeight.Held;
        nint image = Made(), brush = 0, clone = 0, pen = 0;
        Assert.Equal(0, BrushCalls.GdipCreateTexture(image, 0, &brush));
        ImageCalls.GdipDisposeImage(image);
        Assert.Equal(0, BrushCalls.GdipCloneBrush(brush, &clone));
        Assert.Equal(0, PenCalls.GdipCreatePen2(brush, 2, 2, &pen));
        BrushCalls.GdipDeleteBrush(brush);
        BrushCalls.GdipDeleteBrush(clone);
        Assert.True(PixelWeight.Held == before + Bytes, "A pen made of a texture has lost its picture with the brush");
        // Another brush in its place takes the pen's out of the texture too.
        Assert.Equal(0, PenCalls.GdipSetPenColor(pen, 0xFF00FF00));
        Assert.Equal(before, PixelWeight.Held);
        PenCalls.GdipDeletePen(pen);
    });

    private static void A_turned_one_leaves_nothing_of_what_it_was() => Leaves(nothing: () =>
    {
        nint image = Made();
        Assert.Equal(0, ImageCalls.GdipImageRotateFlip(image, 1));
        ImageCalls.GdipDisposeImage(image);
    });

    private static void A_handle_made_of_one_and_deleted() => Leaves(nothing: () =>
    {
        nint image = Made(), handle = 0;
        Assert.Equal(0, ImageCalls.GdipCreateHBITMAPFromBitmap(image, &handle, 0));
        Assert.Equal(1, Contexts.DeleteObject(handle));
        ImageCalls.GdipDisposeImage(image);
    });

    private static void A_bitmap_with_bits_goes_once_it_is_no_longer_chosen()
    {
        foreach (ushort depth in new ushort[] { 32, 24 })
        {
            Leaves(nothing: () =>
            {
                BitmapHeader header = new() { Size = BitmapHeader.Length, Width = Side, Height = -Side, Planes = 1, BitCount = depth };
                nint bits = 0, context = Contexts.CreateCompatibleDC(0), bitmap = Bitmaps.CreateDIBSection(context, &header, 0, &bits, 0, 0), before = Contexts.SelectObject(context, bitmap);
                Assert.NotEqual(0, bits);
                Assert.Equal(1, Contexts.DeleteObject(bitmap));
                // Still chosen, and so still drawn on.
                ByHandWindowCalls.SetPixel(context, 3, 3, 0xFF);
                Assert.Equal(0xFFu, ByHandWindowCalls.GetPixel(context, 3, 3));
                Contexts.SelectObject(context, before);
                Contexts.DeleteDC(context);
            });
        }
    }

    /// <summary>As Windows Forms makes a Cursor of a file: a picture reads it, the cursor takes a copy of that one's icon and destroys it in the end (#3928).</summary>
    private static void A_cursor_and_the_picture_it_was_read_from_leave_nothing()
    {
        const uint Cursor = 2;
        int before = Handles.Count<GdiIcon>();
        nint copy = Read(out WeakReference picture);
        for (int i = 0; i < 4 && picture.IsAlive; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
        }
        Assert.True(Handles.Count<GdiIcon>() == before + 1, "The picture a cursor was read from keeps its icon after it is gone");
        Assert.True(Handles.Of<GdiIcon>(copy)?.Picture.Width == Side, "The cursor's own went with the picture it was read from");
        Assert.Equal(1, InputCalls.DestroyCursor(copy));
        Assert.True(Handles.Count<GdiIcon>() == before, "A cursor that was disposed of keeps its picture");

        [MethodImpl(MethodImplOptions.NoInlining)]
        static nint Read(out WeakReference picture)
        {
            OlePicture made = new(Handles.Add(new GdiIcon(GdiIcon.Blank(Side, Side))), isOwn: true);
            picture = new WeakReference(made);
            made.Handle(out uint icon);
            return IconCalls.CopyImage((nint)icon, Cursor, 0, 0, 0);
        }
    }

    private static void One_given_back_on_another_thread_or_forgotten_is_collected()
    {
        long before = PixelWeight.Held;
        Apart();
        for (int i = 0; i < 4 && PixelWeight.Held > before; i++)
        {
            GC.Collect(2, GCCollectionMode.Forced, blocking: true);
            GC.WaitForPendingFinalizers();
        }
        Assert.True(PixelWeight.Held <= before, $"{PixelWeight.Held - before:N0} bytes stay of a picture that was given back on another thread");

        [MethodImpl(MethodImplOptions.NoInlining)]
        static void Apart()
        {
            nint image = Made();
            Thread other = new(() => ImageCalls.GdipDisposeImage(image));
            other.Start();
            other.Join();
        }
    }
}
