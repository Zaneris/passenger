using System.Buffers.Binary;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>gdi32's and user32's drawing that programs call by hand and Windows Forms does without: text with tabs, hatches, colors turned about, a hole in what is
/// drawn on, and what fonts there are.</summary>
[Answers]
internal static unsafe class ByHandDrawingCalls
{
    private const uint Failed = 0xFFFFFFFF;

    /// <summary>Every color of a rectangle made its opposite.</summary>
    public static int InvertRect(nint context, Rect* area)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return 0;
        }
        SKRect turned = *area;
        held.Draw(canvas =>
        {
            using SKPaint paint = new() { Color = SKColors.White, BlendMode = SKBlendMode.Difference, IsAntialias = false };
            canvas.DrawRect(turned, paint);
        });
        return 1;
    }

    /// <summary>Lines of a color, eight pixels apart, over the ground of what is drawn on: across, down, falling, rising, and two of them crossed.</summary>
    public static nint CreateHatchBrush(int style, uint color)
    {
        const int Side = 8, Styles = 6, Middle = 3;
        if (style is < 0 or >= Styles)
        {
            return 0;
        }
        SKBitmap pattern = new(Side, Side, SKColorType.Bgra8888, SKAlphaType.Premul);
        pattern.Erase(SKColors.Transparent);
        for (int at = 0; at < Side; at++)
        {
            (int, int)[] points = style switch
            {
                0 => [(at, Middle)], 1 => [(Middle + 1, at)], 2 => [(at, at)], 3 => [(at, Side - 1 - at)], 4 => [(at, Middle), (Middle + 1, at)], _ => [(at, at), (at, Side - 1 - at)],
            };
            foreach ((int x, int y) in points)
            {
                pattern.SetPixel(x, y, Contexts.ColorOf(color));
            }
        }
        return Handles.Add(new GdiBrush(Contexts.ColorOf(color)) { Pattern = pattern, Hatch = style });
    }

    /// <summary>Where a text's pieces begin, each behind a tab at the next stop, and how wide it all is. Stops are where the program puts them, one that is given alone
    /// again and again, else eight letters apart, as wide as the alphabet's are on the whole.</summary>
    private static (List<(string Piece, int At)> Pieces, int Width) Tabbed(Face face, string text, int stops, int* places, int from)
    {
        const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";
        const int Letters = 8, Half = 26;
        List<(string, int)> pieces = [];
        int letter = ((face.Width(Alphabet, kerned: false) / Half) + 1) / 2;
        int at = 0, every = stops == 1 && places[0] != 0 ? Math.Abs(places[0]) : Letters * letter;
        foreach (string piece in text.Split('\t'))
        {
            if (pieces.Count > 0)
            {
                int here = at - from, next = -1;
                for (int i = 0; i < stops && stops > 1 && next < 0; i++)
                {
                    next = Math.Abs(places[i]) > here ? Math.Abs(places[i]) : -1;
                }
                at = from + (next >= 0 ? next : ((here / every) + 1) * every);
            }
            pieces.Add((piece, at));
            at += face.Width(piece, kerned: false);
        }
        return (pieces, at);
    }

    private static uint Told(int width, int height) => (uint)((width & 0xFFFF) | (height << 16));

    public static uint GetTabbedTextExtentW(nint context, char* text, int count, int stops, int* places) =>
        DeviceContext.Of(context) is { Font.Face: { } face } ? Told(Tabbed(face, new string(text, 0, count), stops, places, 0).Width, face.Height) : 0;

    public static int TabbedTextOutW(nint context, int x, int y, char* text, int count, int stops, int* places, int from)
    {
        if (DeviceContext.Of(context) is not { Font.Face: { } face })
        {
            return 0;
        }
        (List<(string Piece, int At)> pieces, int width) = Tabbed(face, new string(text, 0, count), stops, places, from - x);
        foreach ((string piece, int at) in pieces)
        {
            fixed (char* letters = piece)
            {
                TextCalls.TextOutW(context, x + at, y, letters, piece.Length);
            }
        }
        return (int)Told(width, face.Height);
    }

    public static int GetTextFaceW(nint context, int most, char* into)
    {
        if (DeviceContext.Of(context) is not { Font.Described: var described })
        {
            return 0;
        }
        string name = new(described.Name);
        return into == null ? name.Length + 1 : Strings.Put(name, into, most) + 1;
    }

    /// <summary>A table of the font's file, or how long it is; all ones for one it hasn't.</summary>
    public static uint GetFontData(nint context, uint table, uint from, void* into, uint size)
    {
        if (DeviceContext.Of(context) is not { Font.Face.Font.Typeface: { } typeface })
        {
            return Failed;
        }
        byte[]? told;
        if (table == 0)
        {
            using SKStreamAsset file = typeface.OpenStream();
            told = new byte[file.Length];
            file.Read(told, told.Length);
        }
        // A program gives its four letters as they stand in memory.
        else if (!typeface.TryGetTableData(BinaryPrimitives.ReverseEndianness(table), out told))
        {
            return Failed;
        }
        if (from > told.Length)
        {
            return Failed;
        }
        ReadOnlySpan<byte> rest = told.AsSpan((int)from);
        if (into == null)
        {
            return (uint)rest.Length;
        }
        rest = rest[..(int)Math.Min(size, (uint)rest.Length)];
        rest.CopyTo(new Span<byte>(into, rest.Length));
        return (uint)rest.Length;
    }

    /// <summary>Tells of each font there is, or of a family's styles, until the program says it has enough; what it said last.</summary>
    public static int EnumFontFamiliesExW(nint context, FontDescribed* asked, delegate* unmanaged<FontTold*, MetricsTold*, uint, nint, int> each, nint given, uint none) =>
        EachFont(asked, (told, metrics, kind) => each(told, metrics, kind, given));

    internal delegate int TellsFont(FontTold* told, MetricsTold* metrics, uint kind);

    internal static int EachFont(FontDescribed* asked, TellsFont each)
    {
        const uint TrueType = 4;
        const int Normal = 400, Bold = 700, Cell = 40;
        const string Regular = "Regular";
        string family = asked == null ? string.Empty : new string(asked->Name);
        string[] names = family.Length == 0 ? Typefaces.Families : Typefaces.IsKnown(family) ? [Typefaces.Families.FirstOrDefault(known => known.Equals(family, StringComparison.OrdinalIgnoreCase)) ?? family] : [];
        (int, bool, string)[] styles = family.Length == 0 ? [(Normal, false, Regular)] : [(Normal, false, Regular), (Bold, false, "Bold"), (Bold, true, "Bold Italic"), (Normal, true, "Italic")];
        int said = 1;
        foreach (string name in names)
        {
            foreach ((int weight, bool italic, string style) in styles)
            {
                GdiFont font = new(FontDescribed.Of(name, Cell, weight, italic));
                FontTold told = new() { Described = font.Described };
                told.Described.Italic = italic ? byte.MaxValue : (byte)0;
                Strings.Put(style == Regular ? name : $"{name} {style}", told.FullName, FontTold.FullLength);
                Strings.Put(style, told.Style, FontTold.StyleLength);
                MetricsTold metrics = new() { Metrics = TextCalls.MetricsOf(font.Face) };
                said = each(&told, &metrics, TrueType);
                if (said == 0)
                {
                    return 0;
                }
            }
        }
        return said;
    }

    public static int EnumFontFamiliesW(nint context, char* family, delegate* unmanaged<FontTold*, MetricsTold*, uint, nint, int> each, nint given)
    {
        FontDescribed asked = FontDescribed.Of(family == null ? string.Empty : new string(family), 0, 0, italic: false);
        return EnumFontFamiliesExW(context, &asked, each, given, 0);
    }

    /// <summary>Takes a rectangle out of what may be drawn on.</summary>
    public static int ExcludeClipRect(nint context, int left, int top, int right, int bottom)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return GdiRegion.Error;
        }
        SKRegion clip = held.State.Clip is { } before ? new SKRegion(before) : new SKRegion(new SKRectI(0, 0, held.Surface.Width, held.Surface.Height));
        clip.Op(new Rect(left, top, right, bottom).Offset(held.Offset.X, held.Offset.Y), SKRegionOperation.Difference);
        held.State.Clip = clip;
        return GdiRegion.KindOf(clip);
    }

    /// <summary>What is drawn is there at once, but in the bits of a bitmap in another format than the screen's.</summary>
    public static int GdiFlush()
    {
        GdiBitmap.SettleAll();
        return 1;
    }

    public static int GetDCOrgEx(nint context, Point* into)
    {
        if (DeviceContext.Of(context) is not { } held)
        {
            return 0;
        }
        Point corner = held.Window?.Top is { } top ? new Point(top.Bounds.Left, top.Bounds.Top) : default;
        *into = new Point(corner.X + held.X, corner.Y + held.Y);
        return 1;
    }
}

/// <summary>ENUMLOGFONTEXW: a font, with its whole name and its style as a person reads them.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct FontTold
{
    public const int FullLength = 64, StyleLength = 32;

    public FontDescribed Described;
    public fixed char FullName[FullLength];
    public fixed char Style[StyleLength];
    public fixed char Script[StyleLength];
}

/// <summary>NEWTEXTMETRICEXW: a font's measures, and which letters it has, which is not told.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct MetricsTold
{
    public TextMetrics Metrics;
    public fixed uint More[10];
}
