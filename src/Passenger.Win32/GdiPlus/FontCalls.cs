using SkiaSharp;
using static Passenger.Win32.Flat;

namespace Passenger.Win32;

/// <summary>GDI+'s fonts and their families, its formats of text, and text measured and drawn.</summary>
[Answers(Failed = GenericError)]
internal static unsafe class FontCalls
{
    public static int GdipCreateFontFamilyFromName(char* name, nint collection, nint* family)
    {
        string asked = new(name);
        bool known = Handles.Of<GpCollection>(collection)?.Holds(asked) ?? Typefaces.IsKnown(asked);
        return known ? Made(new GpFamily(asked), family) : FontFamilyNotFound;
    }

    public static int GdipCloneFontFamily(nint f, nint* to) => Made(new GpFamily(Of<GpFamily>(f).Name), to);
    public static int GdipDeleteFontFamily(nint f) => Free(f);
    public static int GdipGetGenericFontFamilySansSerif(nint* f) => Made(new GpFamily("Microsoft Sans Serif"), f);
    public static int GdipGetGenericFontFamilySerif(nint* f) => Made(new GpFamily("Times New Roman"), f);
    public static int GdipGetGenericFontFamilyMonospace(nint* f) => Made(new GpFamily("Courier New"), f);

    public static int GdipGetFamilyName(nint f, char* into, ushort language)
    {
        Strings.Put(Of<GpFamily>(f).Name, into, FontDescribed.NameLength);
        return Ok;
    }

    /// <summary>Every style is there: one a family has no face of is made of another.</summary>
    public static int GdipIsStyleAvailable(nint f, int style, int* r) => Give(r, 1);
    public static int GdipGetEmHeight(nint f, int style, ushort* h) => Give(h, (ushort)Of<GpFamily>(f).Metrics(style).Em);
    public static int GdipGetCellAscent(nint f, int style, ushort* h) => Give(h, (ushort)Of<GpFamily>(f).Metrics(style).Ascent);
    public static int GdipGetCellDescent(nint f, int style, ushort* h) => Give(h, (ushort)Of<GpFamily>(f).Metrics(style).Descent);
    public static int GdipGetLineSpacing(nint f, int style, ushort* h) => Give(h, (ushort)Of<GpFamily>(f).Metrics(style).LineSpacing);

    public static int GdipNewInstalledFontCollection(nint* c)
    {
        GpCollection made = new() { IsInstalled = true, Families = [.. Typefaces.Families] };
        return Made(made, c);
    }

    public static int GdipNewPrivateFontCollection(nint* c) => Made(new GpCollection(), c);

    public static int GdipDeletePrivateFontCollection(nint* c) => Free(*c);

    public static int GdipGetFontCollectionFamilyCount(nint c, int* n) => Give(n, Of<GpCollection>(c).Families.Count);

    public static int GdipGetFontCollectionFamilyList(nint c, int most, nint* into, int* n)
    {
        List<string> all = Of<GpCollection>(c).Families;
        *n = Math.Min(most, all.Count);
        for (int i = 0; i < *n; i++)
        {
            into[i] = Handles.Add(new GpFamily(all[i]));
        }
        return Ok;
    }

    public static int GdipPrivateAddMemoryFont(nint c, void* memory, int length)
    {
        using SKData data = SKData.CreateCopy((nint)memory, (ulong)length);
        return SKTypeface.FromData(data) is { } face ? Added(Of<GpCollection>(c), face) : InvalidParameter;
    }

    public static int GdipPrivateAddFontFile(nint c, char* file) => SKTypeface.FromFile(Answers.PathAt(new string(file))) is { } face ? Added(Of<GpCollection>(c), face) : FileNotFound;

    private static int Added(GpCollection collection, SKTypeface face)
    {
        Typefaces.Add(face);
        if (!collection.Holds(face.FamilyName))
        {
            collection.Families.Add(face.FamilyName);
        }
        return Ok;
    }

    public static int GdipCreateFont(nint family, float size, int style, int unit, nint* font) => Made(new GpFont(Of<GpFamily>(family), size, style, unit), font);

    public static int GdipCreateFontFromLogfontW(nint context, FontDescribed* described, nint* font) => Made(Of(*described), font);

    public static int GdipCreateFontFromLogfontA(nint context, FontDescribed* described, nint* font) => Made(Of(LetteredShapes.FontOf(described)), font);

    public static int GdipGetLogFontA(nint f, nint g, [GivesText] FontDescribed* into)
    {
        FontDescribed told = default;
        int answered = GdipGetLogFontW(f, g, into == null ? null : &told);
        if (answered == 0)
        {
            LetteredShapes.Give(told, into);
        }
        return answered;
    }

    public static int GdipCreateFontFromDC(nint context, nint* font) => DeviceContext.Of(context) is { } held ? Made(Of(held.Font.Described), font) : InvalidParameter;

    private static GpFont Of(FontDescribed described)
    {
        const int World = 0;
        Face face = new GdiFont(described).Face;
        int style = (face.IsBold ? GpFont.BoldStyle : 0) | (face.IsItalic ? GpFont.ItalicStyle : 0) | (described.Underline != 0 ? GpFont.UnderlineStyle : 0) | (described.StrikeOut != 0 ? GpFont.StrikeoutStyle : 0);
        return new GpFont(new GpFamily(face.Name), face.Pixels, style, World);
    }

    public static int GdipCloneFont(nint f, nint* to) => Made(Of<GpFont>(f) with { }, to);
    public static int GdipDeleteFont(nint f) => Free(f);
    public static int GdipGetFamily(nint f, nint* family) => Made(Of<GpFont>(f).Family, family);
    public static int GdipGetFontSize(nint f, float* s) => Give(s, Of<GpFont>(f).Size);
    public static int GdipGetFontStyle(nint f, int* s) => Give(s, Of<GpFont>(f).Style);
    public static int GdipGetFontUnit(nint f, int* u) => Give(u, Of<GpFont>(f).Unit);

    public static int GdipGetFontHeight(nint f, nint g, float* h) => Give(h, Of<GpFont>(f) is var font && Handles.Of<GpGraphics>(g) is { } on ? font.LineSpacing(on.EmOf(font)) : font.LineSpacing(font.Pixels(GpGraphics.ScreenDots)));
    public static int GdipGetFontHeightGivenDPI(nint f, float dpi, float* h) => Give(h, Of<GpFont>(f).LineSpacing(Of<GpFont>(f).Pixels(dpi)));

    public static int GdipGetLogFontW(nint f, nint g, FontDescribed* into)
    {
        GpFont font = Of<GpFont>(f);
        FontDescribed described = FontDescribed.Of(font.Family.Name, -(int)MathF.Round(font.Pixels(Handles.Of<GpGraphics>(g)?.Dots ?? GpGraphics.ScreenDots), MidpointRounding.AwayFromZero), font.IsBold ? 700 : 400, font.IsItalic);
        described.Underline = (byte)((font.Style & GpFont.UnderlineStyle) != 0 ? 1 : 0);
        described.StrikeOut = (byte)((font.Style & GpFont.StrikeoutStyle) != 0 ? 1 : 0);
        return Give(into, described);
    }

    private static GpFormat F(nint format) => Of<GpFormat>(format);

    public static int GdipCreateStringFormat(int flags, ushort language, nint* f) => Made(new GpFormat { Flags = flags }, f);
    public static int GdipStringFormatGetGenericDefault(nint* f) => Made(new GpFormat(), f);
    public static int GdipStringFormatGetGenericTypographic(nint* f) => Made(new GpFormat { IsTypographic = true, Flags = GpFormat.TypographicFlags, Trimming = GpFormat.NoTrimming }, f);
    public static int GdipCloneStringFormat(nint f, nint* to) => Made(F(f) with { }, to);
    public static int GdipDeleteStringFormat(nint f) => Free(f);
    public static int GdipGetStringFormatFlags(nint f, int* v) => Give(v, F(f).Flags);
    public static int GdipSetStringFormatFlags(nint f, int v) => Set(F(f).Flags = v);
    public static int GdipGetStringFormatAlign(nint f, int* v) => Give(v, F(f).Align);
    public static int GdipSetStringFormatAlign(nint f, int v) => Set(F(f).Align = v);
    public static int GdipGetStringFormatLineAlign(nint f, int* v) => Give(v, F(f).LineAlign);
    public static int GdipSetStringFormatLineAlign(nint f, int v) => Set(F(f).LineAlign = v);
    public static int GdipGetStringFormatTrimming(nint f, int* v) => Give(v, F(f).Trimming);
    public static int GdipSetStringFormatTrimming(nint f, int v) => Set(F(f).Trimming = v);
    public static int GdipGetStringFormatHotkeyPrefix(nint f, int* v) => Give(v, F(f).Hotkey);
    public static int GdipSetStringFormatHotkeyPrefix(nint f, int v) => Set(F(f).Hotkey = v);

    public static int GdipSetStringFormatTabStops(nint f, float first, int n, float* tabs)
    {
        (F(f).FirstTab, F(f).Tabs) = (first, Numbers(tabs, n));
        return Ok;
    }

    public static int GdipGetStringFormatTabStops(nint f, int n, float* first, float* tabs)
    {
        F(f).Tabs.AsSpan(0, Math.Min(n, F(f).Tabs.Length)).CopyTo(new Span<float>(tabs, n));
        return Give(first, F(f).FirstTab);
    }

    /// <summary>Digits as they are written, whatever language the format names.</summary>
    public static int GdipGetStringFormatDigitSubstitution(nint f, ushort* language, int* how)
    {
        Give(language, (ushort)0);
        return Give(how, 0);
    }

    public static int GdipSetStringFormatDigitSubstitution(nint f, ushort language, int how) => Set(F(f));

    public static int GdipGetStringFormatTabStopCount(nint f, int* n) => Give(n, F(f).Tabs.Length);

    public static int GdipSetStringFormatMeasurableCharacterRanges(nint f, int n, int* ranges)
    {
        (int, int)[] made = new (int, int)[n];
        for (int i = 0; i < n; i++)
        {
            made[i] = (ranges[i * 2], ranges[(i * 2) + 1]);
        }
        F(f).Ranges = made;
        return Ok;
    }

    public static int GdipGetStringFormatMeasurableCharacterRangeCount(nint f, int* n) => Give(n, F(f).Ranges.Length);

    private static Words Laid(nint g, nint font, char* text, int length, RectF* area, nint format) =>
        new(Of<GpFont>(font), Text(text, length), *area, Handles.Of<GpFormat>(format) ?? new GpFormat { IsNone = true }, G(g).EmOf(Of<GpFont>(font)));

    /// <summary>Where each of a format's ranges of characters lies in the text as it would be drawn, a rectangle a line.</summary>
    public static int GdipMeasureCharacterRanges(nint g, char* text, int length, nint font, RectF* area, nint format, int n, nint* regions)
    {
        (int First, int Length)[] ranges = Handles.Of<GpFormat>(format)?.Ranges ?? [];
        Words words = Laid(g, font, text, length, area, format);
        for (int i = 0; i < Math.Min(n, ranges.Length); i++)
        {
            GpRegion region = R(regions[i]);
            region.Combine(GpRegion.Replace, SKRect.Empty);
            foreach (SKRect part in words.Places(ranges[i].First, ranges[i].Length))
            {
                region.Combine(GpRegion.Union, part);
            }
        }
        return Ok;
    }

    public static int GdipDrawString(nint g, char* text, int length, nint font, RectF* area, nint format, nint b)
    {
        using SKPaint paint = Of<GpBrush>(b).Paint();
        Laid(g, font, text, length, area, format).Draw(G(g), paint);
        return Ok;
    }

    public static int GdipMeasureString(nint g, char* text, int length, nint font, RectF* area, nint format, RectF* bounds, int* fitted, int* lines)
    {
        Words words = Laid(g, font, text, length, area, format);
        if (fitted != null)
        {
            *fitted = words.Fitted;
        }
        if (lines != null)
        {
            *lines = words.Count;
        }
        return Give(bounds, words.Bounds);
    }
}
