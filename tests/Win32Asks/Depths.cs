using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What Image.FromHbitmap makes of GDI's bitmaps of each depth: the format, the colors an indexed one names, and what its pixels are, as an app that has one from a scanner or a library locks its bits by that.</summary>
internal static unsafe partial class Depths
{
    [LibraryImport("gdi32")] private static partial nint CreateDIBSection(nint dc, void* info, uint usage, void** bits, nint section, uint offset);
    [LibraryImport("gdi32")] private static partial nint CreateBitmap(int width, int height, uint planes, uint depth, void* bits);
    [LibraryImport("gdi32")] private static partial nint CreateDIBitmap(nint dc, void* header, uint uses, void* bits, void* info, uint usage);
    [LibraryImport("gdi32")] private static partial nint CreateCompatibleBitmap(nint dc, int width, int height);
    [LibraryImport("gdi32")] private static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport("gdi32")] private static partial int DeleteDC(nint dc);
    [LibraryImport("gdi32")] private static partial uint GetPixel(nint dc, int x, int y);
    [LibraryImport("gdi32")] private static partial uint SetPixel(nint dc, int x, int y, uint color);
    [LibraryImport("gdi32")] private static partial int GdiFlush();
    [LibraryImport("gdi32")] private static partial int GetDIBits(nint dc, nint bitmap, uint first, uint rows, void* bits, void* info, uint usage);
    [LibraryImport("gdi32")] private static partial int GetBitmapBits(nint bitmap, int room, void* bits);
    [LibraryImport("user32")] private static partial nint CopyImage(nint image, uint kind, int width, int height, uint flags);
    [LibraryImport("gdi32")] private static partial nint CreateSolidBrush(uint color);
    [LibraryImport("user32")] private static partial int FillRect(nint dc, int* area, nint brush);
    [LibraryImport("user32")] private static partial nint GetDC(nint window);
    [LibraryImport("user32")] private static partial int ReleaseDC(nint window, nint dc);

    private const int Wide = 9, High = 2, Header = 40;

    private static readonly uint[] Named = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF, 0x336699, 0xFFFFFF];

    public static void Ask()
    {
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen);
        byte* info = stackalloc byte[Header + 1024];
        byte[] bits = new byte[256];
        for (int i = 0; i < bits.Length; i++)
        {
            bits[i] = (byte)(i * 37 + 11);
        }
        fixed (byte* some = bits)
        {
            foreach (ushort depth in new ushort[] { 1, 4, 8, 16, 24, 32 })
            {
                Tell($"CreateBitmap of {depth}", CreateBitmap(Wide, High, 1, depth, some));
                foreach ((string way, int height) in new[] { ("from its foot", High), ("from its top", -High) })
                {
                    new Span<byte>(info, Header + 1024).Clear();
                    Described(info, depth, height);
                    void* own;
                    nint section = CreateDIBSection(screen, info, 0, &own, 0, 0);
                    if (section != 0)
                    {
                        new Span<byte>(some, (((Wide * depth) + 31) / 32 * 4) * High).CopyTo(new Span<byte>(own, 256));
                    }
                    Tell($"a section of {depth} {way}", section);
                    section = CreateDIBSection(screen, info, 0, &own, 0, 0);
                    if (section != 0)
                    {
                        new Span<byte>(some, (((Wide * depth) + 31) / 32 * 4) * High).CopyTo(new Span<byte>(own, 256));
                        DrawnOn($"a section of {depth} {way}", section, (byte*)own, ((Wide * depth) + 31) / 32 * 4);
                    }
                    Tell($"CreateDIBitmap of {depth} {way}", CreateDIBitmap(screen, info, 4, some, info, 0));
                }
            }
            byte* fields = stackalloc byte[Header + 12];
            new Span<byte>(fields, Header + 12).Clear();
            Described(fields, 16, High, named: false);
            *(uint*)(fields + 16) = 3;
            (((uint*)(fields + Header))[0], ((uint*)(fields + Header))[1], ((uint*)(fields + Header))[2]) = (0xF800, 0x07E0, 0x001F);
            void* at;
            nint green = CreateDIBSection(screen, fields, 0, &at, 0, 0);
            new Span<byte>(some, 40).CopyTo(new Span<byte>(at, 40));
            Tell("a section of 16 with six bits of green", green);
        }
        Tell("one like the screen's", CreateCompatibleBitmap(screen, Wide, High));
        Tell("one like an empty memory's", CreateCompatibleBitmap(memory, Wide, High));
        DeleteDC(memory);
        ReleaseDC(0, screen);
    }

    private static void Described(byte* info, ushort depth, int height, bool named = true)
    {
        (*(int*)info, ((int*)info)[1], ((int*)info)[2], *(ushort*)(info + 12), *(ushort*)(info + 14)) = (Header, Wide, height, 1, depth);
        for (int i = 0; named && depth <= 8 && i < Math.Min(Named.Length, 1 << depth); i++)
        {
            ((uint*)(info + Header))[i] = Named[i];
        }
    }

    /// <summary>What a program reads in its own memory of what was drawn there, in colors the bits have by name: after a flush, and once it is out of what drew on it.</summary>
    private static void DrawnOn(string of, nint section, byte* own, int stride)
    {
        nint memory = CreateCompatibleDC(0), copy = CopyImage(section, 0, 0, 0, 0), before = SelectObject(memory, copy);
        Program.Tell($"{of}: a copy's dots", $"{GetPixel(memory, 2, 0):X8} {GetPixel(memory, 2, 1):X8}");
        SelectObject(memory, before);
        DeleteObject(copy);
        byte[] kept = new byte[Wide * High * sizeof(uint)];
        fixed (byte* into = kept)
        {
            byte* described = stackalloc byte[Header + 1024];
            new Span<byte>(described, Header + 1024).Clear();
            Described(described, 32, -High);
            int rows = GetDIBits(memory, section, 0, High, into, described, 0);
            Program.Tell($"{of}: given as 32 bits", $"{rows} {Convert.ToHexString(kept)}");
            Array.Clear(kept);
            int given = GetBitmapBits(section, stride * High, into);
            Program.Tell($"{of}: its bits as they are", $"{given} {Convert.ToHexString(kept, 0, Math.Max(0, given))}");
        }
        before = SelectObject(memory, section);
        Program.Tell($"{of}: a dot of it", $"{GetPixel(memory, 2, 1):X8}");
        foreach ((int x, int y, uint color) in new[] { (1, 0, 0x0000FFu), (4, 1, 0x000000u) })
        {
            SetPixel(memory, x, y, color);
        }
        GdiFlush();
        Program.Tell($"{of}: drawn on and flushed", Convert.ToHexString(new ReadOnlySpan<byte>(own, stride * High)));
        own[0] ^= 0xFF;
        Program.Tell($"{of}: a dot written since", $"{GetPixel(memory, 0, High - 1):X8} {GetPixel(memory, 0, 0):X8}");
        nint brush = CreateSolidBrush(0x0000FF);
        int* some = stackalloc int[] { 5, 0, 7, High };
        FillRect(memory, some, brush);
        SelectObject(memory, before);
        Program.Tell($"{of}: filled, and out of the memory", Convert.ToHexString(new ReadOnlySpan<byte>(own, stride * High)));
        DeleteObject(brush);
        DeleteDC(memory);
        DeleteObject(section);
    }

    private static void Tell(string asked, nint bitmap)
    {
        if (bitmap == 0)
        {
            Program.Tell(asked, "no bitmap");
            return;
        }
        Bitmap taken;
        try
        {
            taken = Image.FromHbitmap(bitmap);
        }
        catch (ExternalException e)
        {
            Program.Tell(asked, $"threw {e.HResult:X}");
            DeleteObject(bitmap);
            return;
        }
        using Bitmap made = taken;
        string colors = string.Join(' ', made.Palette.Entries.Take(8).Select(each => $"{each.ToArgb():X8}"));
        Program.Tell($"{asked}: format", $"{made.PixelFormat} {made.Width}x{made.Height}, {made.Palette.Entries.Length} colors {colors}, flags {made.Flags:X}");
        Program.Tell($"{asked}: pixels", string.Join(' ', Enumerable.Range(0, High).SelectMany(y => Enumerable.Range(0, Wide).Select(x => $"{made.GetPixel(x, y).ToArgb():X8}"))));
        BitmapData data = made.LockBits(new Rectangle(0, 0, made.Width, made.Height), ImageLockMode.ReadOnly, made.PixelFormat);
        Program.Tell($"{asked}: locked", $"{data.PixelFormat} {Math.Abs(data.Stride)} {Convert.ToHexString(new ReadOnlySpan<byte>((void*)data.Scan0, Math.Min(Math.Abs(data.Stride), 36)))}");
        made.UnlockBits(data);
        DeleteObject(bitmap);
    }
}
