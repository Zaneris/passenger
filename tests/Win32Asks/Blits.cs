using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Win32Asks;

/// <summary>What gdi32 makes of pixels: what becomes of two colors and a brush's by each raster operation, pictures stretched and turned around, which bitmap a context draws on once its
/// state is put back, how a brush and a pen are described, and an icon's picture of each depth.</summary>
internal static class Blits
{
    private const uint Copied = 0xCC0020, Filled = 0xF00021;

    public static void Ask()
    {
        Operations();
        Turned();
        Restored();
        Described();
        Icons();
    }

    private static void Operations()
    {
        (uint To, uint From, uint By)[] colors = [(0x996633, 0x50A0F0, 0x12C47E), (0x000000, 0xFFFFFF, 0x808080), (0xFFFFFF, 0x808080, 0x000000), (0x808080, 0x808080, 0xFFFFFF)];
        (string Name, uint Operation)[] operations =
        [
            ("SRCCOPY", Copied), ("SRCPAINT", 0xEE0086), ("SRCAND", 0x8800C6), ("SRCINVERT", 0x660046), ("SRCERASE", 0x440328), ("NOTSRCCOPY", 0x330008), ("NOTSRCERASE", 0x1100A6), ("MERGECOPY", 0xC000CA),
            ("MERGEPAINT", 0xBB0226), ("PATCOPY", Filled), ("PATPAINT", 0xFB0A09), ("PATINVERT", 0x5A0049), ("DSTINVERT", 0x550009), ("BLACKNESS", 0x42), ("WHITENESS", 0xFF0062), ("DSna", 0x220326), ("PSDPxax", 0xB8074A),
            ("SRCCOPY, not mirrored", 0x80CC0020),
        ];
        foreach ((string name, uint operation) in operations)
        {
            Program.Tell(name, string.Join(' ', colors.Select(each =>
            {
                (nint to, nint from) = (Memory(4, 2, each.To), Memory(4, 2, each.From));
                SelectObject(to, CreateSolidBrush(each.By));
                int answered = BitBlt(to, 1, 0, 2, 1, from, 0, 0, operation);
                return $"{answered}:{At(to, 1, 0)}{(At(to, 3, 0) == $"{each.To:X6}" && At(to, 1, 1) == $"{each.To:X6}" ? "" : " past its place")}";
            })));
        }
        foreach ((string name, uint operation) in new[] { ("PATCOPY", Filled), ("PATINVERT", 0x5A0049u), ("DPa", 0xA000C9u), ("DPna", 0x0A0329u), ("DPo", 0xFA0089u), ("PDno", 0xF50225u), ("DPon", 0x0500A9u) })
        {
            Program.Tell($"PatBlt {name}", string.Join(' ', colors.Select(each =>
            {
                nint to = Memory(4, 2, each.To);
                SelectObject(to, CreateSolidBrush(each.By));
                return $"{PatBlt(to, 0, 0, 2, 1, operation)}:{At(to, 0, 0)}";
            })));
        }
    }

    /// <summary>Four columns and two rows of their own colors, as they come out stretched and with either side told from its end.</summary>
    private static void Turned()
    {
        nint from = Memory(4, 2, 0);
        for (int i = 0; i < 8; i++)
        {
            SetPixel(from, i % 4, i / 4, (uint)(0x101010 * (i + 1)));
        }
        foreach ((string name, int x, int y, int width, int height, int left, int top, int wide, int high) in new[]
        {
            ("as it is", 1, 1, 4, 2, 0, 0, 4, 2), ("its right side left", 5, 1, -4, 2, 0, 0, 4, 2), ("its foot up", 1, 3, 4, -2, 0, 0, 4, 2), ("both", 5, 3, -4, -2, 0, 0, 4, 2), ("read from its right", 1, 1, 4, 2, 4, 0, -4, 2),
            ("both ways about", 5, 1, -4, 2, 4, 0, -4, 2), ("twice as wide and turned", 9, 1, -8, 2, 0, 0, 4, 2), ("half as wide and turned", 3, 1, -2, 2, 0, 0, 4, 2), ("a part of it turned", 3, 1, -2, 1, 1, 1, 2, 1),
        })
        {
            nint to = Memory(10, 4, 0xFFFFFF);
            SetStretchBltMode(to, 3);
            int answered = StretchBlt(to, x, y, width, height, from, left, top, wide, high, Copied);
            Program.Tell($"stretched {name}", $"{answered}: {string.Join(" | ", Enumerable.Range(0, 4).Select(row => string.Join(' ', Enumerable.Range(0, 10).Select(column => At(to, column, row)[..2] is "FF" ? "--" : At(to, column, row)[..2]))))}");
        }
        nint negative = Memory(10, 4, 0xFFFFFF);
        Program.Tell("BitBlt of a width below zero", $"{BitBlt(negative, 5, 1, -4, 2, from, 4, 0, Copied)}: {string.Join(' ', Enumerable.Range(0, 10).Select(column => At(negative, column, 1)[..2]))}");
        nint own = Memory(8, 1, 0);
        for (int i = 0; i < 8; i++)
        {
            SetPixel(own, i, 0, (uint)(0x101010 * (i + 1)));
        }
        BitBlt(own, 2, 0, 5, 1, own, 0, 0, Copied);
        Program.Tell("onto itself, further on", string.Join(' ', Enumerable.Range(0, 8).Select(x => At(own, x, 0)[..2])));
        BitBlt(own, 0, 0, 5, 1, own, 1, 0, Copied);
        Program.Tell("onto itself, back", string.Join(' ', Enumerable.Range(0, 8).Select(x => At(own, x, 0)[..2])));
        nint cut = Memory(4, 1, 0xFFFFFF);
        Program.Tell("more than there is", $"{BitBlt(cut, 0, 0, 4, 1, from, 2, 0, Copied)}: {string.Join(' ', Enumerable.Range(0, 4).Select(x => At(cut, x, 0)))}");
    }

    private static void Restored()
    {
        nint context = CreateCompatibleDC(0), first = Picture(4, 1), second = Picture(4, 1);
        SelectObject(context, first);
        Fill(context, 4, 1, 0x112233);
        int kept = SaveDC(context);
        nint before = SelectObject(context, second);
        Fill(context, 4, 1, 0x445566);
        int restored = RestoreDC(context, -1);
        bool isFirst = GetCurrentObject(context, 7) == first;
        string shows = At(context, 0, 0);
        SetPixel(context, 1, 0, 0xABCDEF);
        SelectObject(context, second);
        string other = At(context, 1, 0);
        SelectObject(context, first);
        Program.Tell("a bitmap chosen since the state was kept", $"{kept} {before == first} {restored}, first {isFirst}, shows {shows}, drawn on the first {At(context, 1, 0)} and the second {other}");
    }

    private static unsafe void Described()
    {
        nint checks = CreateBitmap(8, 8, 1, 1, new ushort[8]), pattern = CreatePatternBrush(checks);
        uint* told = stackalloc uint[8];
        foreach ((string name, nint made) in new[]
        {
            ("a solid brush", CreateSolidBrush(0x0000FF)), ("no brush", GetStockObject(5)), ("the white brush", GetStockObject(0)), ("a hatched brush", CreateHatchBrush(4, 0x123456)), ("a pattern", pattern), ("a pen", CreatePen(1, 1, 0x00FF00)),
            ("a wide pen", CreatePen(0, 7, 0xABCDEF)), ("no pen", GetStockObject(8)), ("the black pen", GetStockObject(7)),
        })
        {
            new Span<uint>(told, 8).Fill(0xCCCCCCCC);
            int length = GetObjectW(made, 0, 0), answered = GetObjectW(made, 32, (nint)told);
            Program.Tell(name, $"{length} {answered}: {string.Join(' ', Enumerable.Range(0, 5).Select(i => name == "a pattern" && i == 2 ? told[i] == (uint)checks ? "its bitmap" : "another" : told[i].ToString("X8", CultureInfo.InvariantCulture)))}; short {GetObjectW(made, 8, (nint)told)}");
        }
    }

    /// <summary>Icons of eight by eight, red, green and blue in turn, the last column hidden by the mask.</summary>
    private static void Icons()
    {
        foreach ((string name, int depth, byte alpha) in new[] { ("1 bit", 1, (byte)0), ("4 bits", 4, (byte)0), ("8 bits", 8, (byte)0), ("16 bits", 16, (byte)0), ("24 bits", 24, (byte)0), ("32 bits", 32, (byte)0xFF), ("32 bits half seen", 32, (byte)0x80), ("32 bits with no alpha", 32, (byte)0) })
        {
            using MemoryStream file = new(Icon(depth, alpha));
            try
            {
                using Icon icon = new(file, 8, 8);
                using Bitmap shown = icon.ToBitmap(), page = new(8, 8);
                using (Graphics g = Graphics.FromImage(page))
                {
                    g.Clear(Color.White);
                    g.DrawIcon(icon, new Rectangle(0, 0, 8, 8));
                }
                string Row(Bitmap of) => string.Join(' ', Enumerable.Range(0, 8).Select(x => of.GetPixel(x, 3).ToArgb().ToString("X8", CultureInfo.InvariantCulture)));
                Program.Tell($"an icon of {name}", $"{Row(shown)} | drawn {Row(page)}");
            }
            catch (Exception refused) when (refused is ArgumentException or ExternalException or System.ComponentModel.Win32Exception)
            {
                Program.Tell($"an icon of {name}", refused.GetType().Name);
            }
        }
    }

    private static byte[] Icon(int depth, byte alpha)
    {
        const int Side = 8, Header = 40, Directory = 22;
        uint[] colors = [0x000000, 0xFF0000, 0x00FF00, 0x0000FF];
        int palette = depth <= 8 ? 1 << depth : 0, stride = ((Side * depth) + 31) / 32 * 4, length = Header + (palette * 4) + (stride * Side) + (4 * Side);
        byte[] file = new byte[Directory + length];
        void Word(int at, int value) => BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), (ushort)value);
        void Long(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), value);
        Word(2, 1);
        Word(4, 1);
        (file[6], file[7], file[8]) = (Side, Side, (byte)(depth < 8 ? 1 << depth : 0));
        Word(10, 1);
        Word(12, depth);
        Long(14, (uint)length);
        Long(18, Directory);
        Long(Directory, Header);
        Long(Directory + 4, Side);
        Long(Directory + 8, Side * 2);
        Word(Directory + 12, 1);
        Word(Directory + 14, depth);
        for (int i = 0; i < Math.Min(palette, 4); i++)
        {
            Long(Directory + Header + (4 * i), colors[i]);
        }
        int pixels = Directory + Header + (palette * 4), mask = pixels + (stride * Side);
        for (int y = 0; y < Side; y++)
        {
            for (int x = 0; x < Side; x++)
            {
                int which = depth == 1 ? x % 2 : 1 + (x % 3), row = pixels + (y * stride);
                uint color = colors[which];
                switch (depth)
                {
                    case 32:
                        Long(row + (4 * x), color | ((uint)alpha << 24));
                        break;
                    case 24:
                        (file[row + (3 * x)], file[row + (3 * x) + 1], file[row + (3 * x) + 2]) = ((byte)color, (byte)(color >> 8), (byte)(color >> 16));
                        break;
                    case 16:
                        Word(row + (2 * x), (int)(((color >> 9) & 0x7C00) | ((color >> 6) & 0x3E0) | ((color >> 3) & 0x1F)));
                        break;
                    default:
                        file[row + (x * depth / 8)] |= (byte)(which << (8 - depth - (x * depth % 8)));
                        break;
                }
            }
            file[mask + (4 * y)] = 0x01;
        }
        return file;
    }

    private static nint Picture(int width, int height)
    {
        nint screen = GetDC(0), made = CreateCompatibleBitmap(screen, width, height);
        ReleaseDC(0, screen);
        return made;
    }

    private static nint Memory(int width, int height, uint color)
    {
        nint context = CreateCompatibleDC(0);
        SelectObject(context, Picture(width, height));
        Fill(context, width, height, color);
        return context;
    }

    private static void Fill(nint context, int width, int height, uint color)
    {
        nint before = SelectObject(context, CreateSolidBrush(color));
        PatBlt(context, 0, 0, width, height, Filled);
        SelectObject(context, before);
    }

    private static string At(nint context, int x, int y) => GetPixel(context, x, y).ToString("X6", CultureInfo.InvariantCulture);

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint context);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint like);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint like, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint CreateBitmap(int width, int height, uint planes, uint bits, ushort[] data);
    [DllImport("gdi32.dll")] private static extern nint CreatePatternBrush(nint bitmap);
    [DllImport("gdi32.dll")] private static extern nint CreateSolidBrush(uint color);
    [DllImport("gdi32.dll")] private static extern nint CreateHatchBrush(int style, uint color);
    [DllImport("gdi32.dll")] private static extern nint CreatePen(int style, int width, uint color);
    [DllImport("gdi32.dll")] private static extern nint GetStockObject(int which);
    [DllImport("gdi32.dll")] private static extern nint GetCurrentObject(nint context, uint kind);
    [DllImport("gdi32.dll")] private static extern int GetObjectW(nint made, int size, nint into);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint context, nint made);
    [DllImport("gdi32.dll")] private static extern int SaveDC(nint context);
    [DllImport("gdi32.dll")] private static extern int RestoreDC(nint context, int to);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint context, int x, int y);
    [DllImport("gdi32.dll")] private static extern uint SetPixel(nint context, int x, int y, uint color);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint context, int mode);
    [DllImport("gdi32.dll")] private static extern int PatBlt(nint context, int x, int y, int width, int height, uint operation);
    [DllImport("gdi32.dll")] private static extern int BitBlt(nint to, int x, int y, int width, int height, nint from, int left, int top, uint operation);
    [DllImport("gdi32.dll")] private static extern int StretchBlt(nint to, int x, int y, int width, int height, nint from, int left, int top, int wide, int high, uint operation);
}
