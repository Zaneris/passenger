using System.Numerics;
using System.Runtime.CompilerServices;

namespace Passenger.Win32;

/// <summary>A picture's pixels in its own format, byte for byte as Windows keeps them, in memory of its own or of the program's; and how those of one format become another's, as Windows was
/// seen to do it (tests/Win32Asks, "formats").</summary>
internal sealed unsafe class PictureRows
{
    /// <summary>A color of the wide formats, which are in steps of a 8,192nd of light and not of a color: each of the 256 by that, and back.</summary>
    private const int Whole = 8192;

    private static readonly ushort[] Lights = [.. Enumerable.Range(0, 256).Select(part => part / 255.0).Select(part => (ushort)((Whole * (part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4))) + 0.5))];
    private static readonly byte[] Parts = BackFromLight();

    private readonly OwnBits? own;

    /// <summary>In memory of its own, with nothing in it yet.</summary>
    public PictureRows(int width, int height, int format)
    {
        (Width, Height, Format, Stride) = (width, height, format, Dib.StrideOf(width, PixelFormat.BitsOf(format)));
        own = new OwnBits(Stride * height);
        Scan = (byte*)own.At;
        Palette = Palettes.Of(format, isMade: false);
    }

    /// <summary>In the program's, which writes there whenever it likes. From the foot up where the stride is negative.</summary>
    public PictureRows(int width, int height, int format, int stride, byte* scan)
    {
        (Width, Height, Format, Stride) = (width, height, format, stride);
        Scan = scan;
        Palette = Palettes.Of(format, isMade: false);
    }

    public int Width { get; }
    public int Height { get; }
    public int Format { get; }
    public int Stride { get; }
    public byte* Scan { get; }

    /// <summary>The colors an indexed format's pixels name; none for another.</summary>
    public uint[] Palette { get; set; }

    /// <summary>Whether its colors are those of a picture made of another, and what a program told of those it gave itself.</summary>
    public bool IsMade { get; init; }
    public int? Flags { get; set; }

    public bool IsPrograms => own is null;

    public void Free() => own?.Free();

    public byte* Row(int y) => Scan + ((nint)y * Stride);

    public PictureRows Copy()
    {
        PictureRows copy = new(Width, Height, Format) { Palette = [.. Palette], IsMade = IsMade, Flags = Flags };
        Copy(this, 0, 0, copy, 0, 0, Width, Height);
        return copy;
    }

    /// <summary>A row's pixels from one on, as colors (0xAARRGGBB).</summary>
    public void Colors(int x, int y, Span<uint> into) => Read(Format, Palette, Row(y), x, into);

    public void Set(int x, int y, ReadOnlySpan<uint> colors) => Write(Format, Palette, Row(y), x, colors);

    /// <summary>Takes a part of other rows into a part of these, each pixel as it is where the formats are the same.</summary>
    public static void Copy(PictureRows from, int fromX, int fromY, PictureRows to, int toX, int toY, int width, int height)
    {
        uint[] line = new uint[width];
        for (int y = 0; y < height; y++)
        {
            byte* source = from.Row(fromY + y), into = to.Row(toY + y);
            (int ofSource, int ofInto) = (from.Format, to.Format);
            int bits = PixelFormat.BitsOf(ofSource);
            if (ofSource == ofInto && bits >= 8)
            {
                Buffer.MemoryCopy(source + (fromX * bits / 8), into + (toX * bits / 8), (long)width * bits / 8, (long)width * bits / 8);
            }
            else if (PixelFormat.IsIndexed(ofSource) && PixelFormat.IsIndexed(ofInto))
            {
                // By the numbers of its colors, whatever those are; one there is no such number for is the first.
                int room = PixelFormat.BitsOf(ofInto);
                for (int x = 0; x < width; x++)
                {
                    int name = Named(source, fromX + x, bits);
                    Name(into, toX + x, room, name < 1 << room ? name : 0);
                }
            }
            else if (ofSource is PixelFormat.Argb32 or PixelFormat.PremultipliedArgb32 && ofInto is PixelFormat.Rgb32 or PixelFormat.Rgb24 or PixelFormat.Rgb555 or PixelFormat.Rgb565)
            {
                // Into a format that doesn't know how solid a pixel is its bytes go as they are, thinned ones too.
                Read(PixelFormat.Argb32, [], source, fromX, line);
                Write(ofInto, [], into, toX, line);
            }
            else if (bits > 32 && PixelFormat.BitsOf(ofInto) > 32)
            {
                for (int x = 0; x < width; x++)
                {
                    Light(ofInto, into, toX + x, LightOf(ofSource, source, fromX + x));
                }
            }
            else
            {
                Read(ofSource, from.Palette, source, fromX, line);
                Write(ofInto, to.Palette, into, toX, line);
            }
        }
    }

    /// <summary>The same rows turned by quarters, and then mirrored across.</summary>
    public PictureRows Turned(int quarters, bool mirrored)
    {
        (int width, int height) = quarters % 2 == 0 ? (Width, Height) : (Height, Width);
        PictureRows turned = new(width, height, Format) { Palette = Palette, IsMade = IsMade, Flags = Flags };
        int bits = PixelFormat.BitsOf(Format), bytes = bits / 8;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int across = mirrored ? width - 1 - x : x;
                (int fromX, int fromY) = quarters switch { 1 => (y, Height - 1 - across), 2 => (Width - 1 - across, Height - 1 - y), 3 => (Width - 1 - y, across), _ => (across, y) };
                if (bits < 8)
                {
                    Name(turned.Row(y), x, bits, Named(Row(fromY), fromX, bits));
                }
                else
                {
                    Unsafe.CopyBlockUnaligned(turned.Row(y) + (x * bytes), Row(fromY) + (fromX * bytes), (uint)bytes);
                }
            }
        }
        return turned;
    }

    private static int Named(byte* row, int x, int bits) => (row[x * bits / 8] >> (8 - bits - (x * bits % 8))) & ((1 << bits) - 1);

    private static void Name(byte* row, int x, int bits, int name)
    {
        int shift = 8 - bits - (x * bits % 8);
        ref byte at = ref row[x * bits / 8];
        at = (byte)((at & ~(((1 << bits) - 1) << shift)) | (name << shift));
    }

    /// <summary>A loop for each kind, as a photo has twelve million of them.</summary>
    private static void Read(int format, uint[] palette, byte* row, int x, Span<uint> into)
    {
        const uint Solid = 0xFF000000;
        int bits = PixelFormat.BitsOf(format);
        byte* at = row + (x * bits / 8);
        ReadOnlySpan<uint> words = new(at, bits == 32 ? into.Length : 0);
        ReadOnlySpan<ushort> halves = new(at, bits == 16 ? into.Length : 0);
        switch (format)
        {
            case PixelFormat.Argb32:
                words.CopyTo(into);
                break;
            case PixelFormat.Rgb32:
                int done = 0;
                for (Vector<uint> solid = new(Solid); done + Vector<uint>.Count <= into.Length; done += Vector<uint>.Count)
                {
                    (new Vector<uint>(words[done..]) | solid).CopyTo(into[done..]);
                }
                for (; done < into.Length; done++)
                {
                    into[done] = words[done] | Solid;
                }
                break;
            case PixelFormat.PremultipliedArgb32:
                for (int i = 0; i < into.Length; i++)
                {
                    into[i] = words[i] >= Solid ? words[i] : Whitened(words[i]);
                }
                break;
            case PixelFormat.Rgb24:
                for (int i = 0; i < into.Length; i++, at += 3)
                {
                    into[i] = Solid | ((uint)at[2] << 16) | ((uint)at[1] << 8) | at[0];
                }
                break;
            case PixelFormat.Rgb555 or PixelFormat.Rgb565:
                for (int i = 0; i < into.Length; i++)
                {
                    into[i] = Solid | Of16(halves[i], greens: format == PixelFormat.Rgb565 ? 6 : 5);
                }
                break;
            case PixelFormat.Argb1555:
                for (int i = 0; i < into.Length; i++)
                {
                    into[i] = (halves[i] >= 0x8000 ? Solid : 0) | Of16(halves[i], greens: 5);
                }
                break;
            case var _ when bits > 32:
                for (int i = 0; i < into.Length; i++)
                {
                    (short red, short green, short blue, short alpha) = LightOf(format, row, x + i);
                    into[i] = ((uint)(Held(alpha) * 255 / Whole) << 24) | ((uint)PartOf(red) << 16) | ((uint)PartOf(green) << 8) | PartOf(blue);
                }
                break;
            default:
                for (int i = 0; i < into.Length; i++)
                {
                    int name = Named(row, x + i, bits);
                    into[i] = name < palette.Length ? palette[name] : Solid;
                }
                break;
        }
    }

    private static void Write(int format, uint[] palette, byte* row, int x, ReadOnlySpan<uint> from)
    {
        int bits = PixelFormat.BitsOf(format);
        byte* at = row + (x * bits / 8);
        Span<uint> words = new(at, bits == 32 ? from.Length : 0);
        Span<ushort> halves = new(at, bits == 16 ? from.Length : 0);
        switch (format)
        {
            case PixelFormat.Argb32 or PixelFormat.Rgb32:
                // The byte nobody uses says how solid a pixel was: by it .NET finds an icon's.
                from.CopyTo(words);
                break;
            case PixelFormat.PremultipliedArgb32:
                for (int i = 0; i < from.Length; i++)
                {
                    words[i] = from[i] >= 0xFF000000 ? from[i] : Thinned(from[i]);
                }
                break;
            case PixelFormat.Rgb24:
                for (int i = 0; i < from.Length; i++, at += 3)
                {
                    uint color = from[i];
                    (at[0], at[1], at[2]) = ((byte)color, (byte)(color >> 8), (byte)(color >> 16));
                }
                break;
            case PixelFormat.Rgb565:
                for (int i = 0; i < from.Length; i++)
                {
                    halves[i] = (ushort)(((from[i] >> 8) & 0xF800) | ((from[i] >> 5) & 0x7E0) | ((from[i] >> 3) & 0x1F));
                }
                break;
            case PixelFormat.Rgb555 or PixelFormat.Argb1555:
                uint solid = format == PixelFormat.Argb1555 ? 0x8000u : 0;
                for (int i = 0; i < from.Length; i++)
                {
                    halves[i] = (ushort)(((from[i] >> 16) & solid) | ((from[i] >> 9) & 0x7C00) | ((from[i] >> 6) & 0x3E0) | ((from[i] >> 3) & 0x1F));
                }
                break;
            case var _ when bits > 32:
                for (int i = 0; i < from.Length; i++)
                {
                    uint color = from[i];
                    Light(format, row, x + i, ((short)Lights[(color >> 16) & 0xFF], (short)Lights[(color >> 8) & 0xFF], (short)Lights[color & 0xFF], (short)((color >> 24) * Whole / 255)));
                }
                break;
            default:
                ushort[] nearest = Palettes.NearestIn(palette);
                for (int i = 0; i < from.Length; i++)
                {
                    Name(row, x + i, bits, nearest[Palettes.Cut(from[i])]);
                }
                break;
        }
    }

    private static uint Thinned(uint color)
    {
        uint alpha = color >> 24;
        return (alpha << 24) | (Part(color >> 16) << 16) | (Part(color >> 8) << 8) | Part(color);

        uint Part(uint of) => (((of & 0xFF) * alpha) + 127) / 255;
    }

    /// <summary>A color as it was before it was thinned by how solid it is; one that is more than that lets is at its most, and one of no solidity as it is.</summary>
    private static uint Whitened(uint color)
    {
        uint alpha = color >> 24;
        if (alpha is 0 or 255)
        {
            return color;
        }
        uint times = (255u << 16) / alpha;
        return (alpha << 24) | (Part(color >> 16) << 16) | (Part(color >> 8) << 8) | Part(color);

        uint Part(uint of) => Math.Min(255, ((of & 0xFF) * times) >> 16);
    }

    private static uint Of16(uint pixel, int greens)
    {
        uint green = (pixel >> 5) & ((1u << greens) - 1);
        return (Five((pixel >> (5 + greens)) & 0x1F) << 16) | ((greens == 5 ? Five(green) : (green << 2) | (green >> 4)) << 8) | Five(pixel & 0x1F);

        static uint Five(uint part) => (part << 3) | (part >> 2);
    }

    private static int Held(int light) => Math.Clamp(light, 0, Whole);

    private static byte PartOf(short light) => Parts[Held(light)];

    private static byte[] BackFromLight()
    {
        byte[] parts = new byte[Whole + 1];
        for (int light = 0, part = 0; light <= Whole; light++)
        {
            while (part < 255 && Lights[part + 1] - light < light - Lights[part])
            {
                part++;
            }
            parts[light] = (byte)part;
        }
        return parts;
    }

    /// <summary>A pixel of a wide format, its parts not thinned.</summary>
    private static (short Red, short Green, short Blue, short Alpha) LightOf(int format, byte* row, int x)
    {
        short* at = (short*)(row + (x * PixelFormat.BitsOf(format) / 8));
        short alpha = format == PixelFormat.Rgb48 ? (short)Whole : at[3];
        int solid = Held(alpha);
        return format != PixelFormat.PremultipliedArgb64 || solid == 0 ? (at[2], at[1], at[0], alpha)
            : (unchecked((short)(at[2] * Whole / solid)), unchecked((short)(at[1] * Whole / solid)), unchecked((short)(at[0] * Whole / solid)), alpha);
    }

    private static void Light(int format, byte* row, int x, (short Red, short Green, short Blue, short Alpha) light)
    {
        short* at = (short*)(row + (x * PixelFormat.BitsOf(format) / 8));
        int solid = format == PixelFormat.PremultipliedArgb64 ? Held(light.Alpha) : Whole;
        (at[2], at[1], at[0]) = ((short)((light.Red * solid) >> 13), (short)((light.Green * solid) >> 13), (short)((light.Blue * solid) >> 13));
        if (format != PixelFormat.Rgb48)
        {
            at[3] = light.Alpha;
        }
    }
}

/// <summary>The colors indexed pictures have by themselves, and how another color is found among some.</summary>
internal static class Palettes
{
    /// <summary>Every color whose parts are each one of six even steps, blue the quickest.</summary>
    private static readonly uint[] Web = [.. Enumerable.Range(0, 216).Select(at => 0xFF000000 | ((uint)(at / 36) * 0x330000) | ((uint)(at / 6 % 6) * 0x3300) | ((uint)(at % 6) * 0x33))];

    /// <summary>The system's sixteen in their own order, which one made from nothing has.</summary>
    private static readonly uint[] Sixteen =
    [
        0xFF000000, 0xFF800000, 0xFF008000, 0xFF808000, 0xFF000080, 0xFF800080, 0xFF008080, 0xFF808080, 0xFFC0C0C0, 0xFFFF0000, 0xFF00FF00, 0xFFFFFF00, 0xFF0000FF, 0xFFFF00FF, 0xFF00FFFF, 0xFFFFFFFF,
    ];

    /// <summary>The dark ones and the grays, which one made of a picture has after its others.</summary>
    private static readonly uint[] Dark = [0xFFC0C0C0, 0xFF808080, 0xFF800000, 0xFF008000, 0xFF000080, 0xFF808000, 0xFF800080, 0xFF008080];

    private static readonly uint[] Two = [0xFF000000, 0xFFFFFFFF];

    /// <param name="isMade">Whether it is of a picture made of another's colors.</param>
    public static uint[] Of(int format, bool isMade) => format switch
    {
        PixelFormat.Indexed1 => [.. Two],
        PixelFormat.Indexed4 => isMade ? [.. Enumerable.Range(0, 8).Select(at => 0xFF000000 | ((uint)(at >> 2) * 0xFF0000) | ((uint)((at >> 1) & 1) * 0xFF00) | ((uint)(at & 1) * 0xFF)), .. Dark] : [.. Sixteen],
        PixelFormat.Indexed8 => isMade ? [.. Web, .. Dark] : [.. Sixteen, .. new uint[24], .. Web],
        _ => [],
    };

    /// <summary>What a program is told of them (ColorPalette's flags).</summary>
    public static int FlagsOf(int format, bool isMade) => (format, isMade) switch
    {
        (PixelFormat.Indexed1, _) => isMade ? 512 : 2, (PixelFormat.Indexed4, true) => 768, (PixelFormat.Indexed8, _) => isMade ? 1792 : 4, _ => 0,
    };

    /// <summary>A color by the upper four bits of each part, by which Windows looks for it.</summary>
    public static int Cut(uint color) => (int)(((color >> 12) & 0xF00) | ((color >> 8) & 0xF0) | ((color >> 4) & 0xF));

    private static readonly ConditionalWeakTable<uint[], ushort[]> Found = [];

    /// <summary>For each color so cut the nearest of some, the first of those alike.</summary>
    public static ushort[] NearestIn(uint[] palette) => Found.GetValue(palette, static colors =>
    {
        ushort[] nearest = new ushort[1 << 12];
        for (int cut = 0; cut < nearest.Length; cut++)
        {
            (int red, int green, int blue, int least) = ((cut >> 8) * 17, ((cut >> 4) & 0xF) * 17, (cut & 0xF) * 17, int.MaxValue);
            for (int at = 0; at < colors.Length; at++)
            {
                (int r, int g, int b) = ((int)((colors[at] >> 16) & 0xFF) - red, (int)((colors[at] >> 8) & 0xFF) - green, (int)(colors[at] & 0xFF) - blue);
                int far = (r * r) + (g * g) + (b * b);
                if (far < least)
                {
                    (least, nearest[cut]) = (far, (ushort)at);
                }
            }
        }
        return nearest;
    });
}
