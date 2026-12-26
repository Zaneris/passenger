using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using HarfBuzzSharp;
using SkiaSharp;
using Buffer = HarfBuzzSharp.Buffer;

namespace Passenger.Win32;

/// <summary>Text whose letters join, stack or read right to left (Arabic, Hebrew, Thai, Devanagari), or whose characters take two
/// units or a face's own lack: cut into runs of one script and one typeface, each shaped by HarfBuzz and laid in the order read
/// from the left, a run of a right-to-left script among left-to-right text turned whole, its numbers kept.</summary>
internal sealed class Shaped
{
    /// <summary>HarfBuzz's units to a pixel.</summary>
    private const int Units = 64;

    private readonly List<Run> runs = [];

    private sealed record Run(SKFont Font, ushort[] Glyphs, SKPoint[] Places, float Width);

    /// <summary>A stretch of the text one typeface draws, and how deep in changes of direction it lies: 0 left to right, 1 right to
    /// left, 2 a number among what reads right to left.</summary>
    private readonly record struct Stretch(int Start, int Length, SKTypeface Typeface, int Level);

    public float Width { get; private set; }

    /// <summary>Whether a text must be shaped, its characters no glyph each at its own advance.</summary>
    public static bool Needs(ReadOnlySpan<char> text) => text.ContainsAnyInRange('֐', 'ࣿ') || text.ContainsAnyInRange('ऀ', '႟') || text.ContainsAnyInRange('ក', '៿')
        || text.ContainsAnyInRange('\uD800', '\uDFFF') || text.ContainsAnyInRange('יִ', 'ﻼ') || text.ContainsAnyInRange('̀', 'ͯ');

    /// <summary>A text in a face, as heavy as GDI draws it, or as GDI+ does, whose letters are not hinted.</summary>
    public static Shaped Of(ReadOnlySpan<char> text, Face face, bool hinted = true) => Of(text, face, hinted, LanguageOf(text));

    /// <summary>One whose shared letters are of a language, as those of the text it is a part of are.</summary>
    public static Shaped Of(ReadOnlySpan<char> text, Face face, bool hinted, string? language)
    {
        Shaped shaped = new();
        string whole = text.ToString();
        foreach (Stretch stretch in InOrder(Cut(whole, face, language)))
        {
            shaped.Add(whole, stretch, face, hinted);
        }
        return shaped;
    }

    public void Draw(SKCanvas canvas, float x, float baseline, SKPaint paint, SKFontEdging edging)
    {
        foreach (Run run in runs)
        {
            SKPoint[] places = [.. run.Places.Select(place => new SKPoint(x + place.X, baseline + place.Y))];
            Glyphs.Draw(canvas, run.Font, run.Glyphs, places, paint, edging);
            x += run.Width;
        }
    }

    /// <summary>The text cut where its direction or the typeface drawing it changes: a space or a sign goes with what is before it,
    /// right to left only between two that are.</summary>
    private static List<Stretch> Cut(string text, Face face, string? language)
    {
        List<Stretch> cut = [];
        for (int i = 0; i < text.Length;)
        {
            int point = PointAt(text, i, out int length);
            int before = cut.Count > 0 ? cut[^1].Level : 0;
            bool? turned = IsRightToLeft(point);
            int level = char.IsAsciiDigit(text[i]) ? (before > 0 ? 2 : 0) : turned ?? (before > 0 && NextIsRightToLeft(text, i + length)) ? 1 : 0;
            SKTypeface typeface = turned is null && cut.Count > 0 && Has(cut[^1].Typeface, point) ? cut[^1].Typeface
                : Has(face.Font.Typeface, point) ? face.Font.Typeface : Lender(point, face.IsBold, language) ?? face.Font.Typeface;
            if (cut.Count > 0 && before == level && cut[^1].Typeface.Handle == typeface.Handle)
            {
                cut[^1] = cut[^1] with { Length = cut[^1].Length + length };
            }
            else
            {
                cut.Add(new Stretch(i, length, typeface, level));
            }
            i += length;
        }
        return cut;
    }

    private static readonly Lazy<IReadOnlyList<string>> Languages = new(Passenger.Core.SystemLanguages.Read);

    /// <summary>Each character another face has drawn, with that face, as the system takes its time to name one.</summary>
    private static readonly ConcurrentDictionary<(int Point, bool Bold, string? Language), SKTypeface?> Lent = new();

    /// <summary>The installed typeface the system names for a character, in the forms of a language; null for none.</summary>
    public static SKTypeface? Lender(int point, bool bold, string? language) => Lent.GetOrAdd((point, bold, language), static asked =>
        SKFontManager.Default.MatchCharacter(null, asked.Bold ? SKFontStyle.Bold : SKFontStyle.Normal, asked.Language is { } named ? [named] : [], asked.Point));

    /// <summary>The language in whose forms a text's letters are drawn that Chinese, Japanese and Korean share: the one it says itself by a
    /// letter only that one has, else the first of those the person's system asks for; null where neither says.</summary>
    public static string? LanguageOf(ReadOnlySpan<char> text, IReadOnlyList<string> system)
    {
        bool isShared = false;
        foreach (char letter in text)
        {
            Script script = letter < 'ᄀ' ? Script.Common : UnicodeFunctions.Default.GetScript(letter);
            if (script == Script.Hiragana || script == Script.Katakana || script == Script.Hangul)
            {
                return script == Script.Hangul ? "ko" : "ja";
            }
            isShared |= script == Script.Han;
        }
        return isShared ? system.FirstOrDefault(tag => tag.Split('-')[0].ToLowerInvariant() is "zh" or "ja" or "ko") : null;
    }

    /// <summary>The language of a text as this person's system has it.</summary>
    public static string? LanguageOf(ReadOnlySpan<char> text) => LanguageOf(text, Languages.Value);

    /// <summary>Whether a typeface draws a character, or need not, as HarfBuzz gives a space it has no glyph for the room it takes.</summary>
    private static bool Has(SKTypeface typeface, int point)
    {
        if (point <= char.MaxValue && Spaces.Is((char)point))
        {
            return true;
        }
        using SKFont font = new(typeface);
        return font.ContainsGlyph(point);
    }

    private static int PointAt(string text, int at, out int length)
    {
        length = char.IsHighSurrogate(text[at]) && at + 1 < text.Length && char.IsLowSurrogate(text[at + 1]) ? 2 : 1;
        return length == 2 ? char.ConvertToUtf32(text[at], text[at + 1]) : text[at];
    }

    /// <summary>Whether a character's script reads right to left; null for one of no script of its own (a space, a sign, a mark).</summary>
    private static bool? IsRightToLeft(int point)
    {
        Script script = UnicodeFunctions.Default.GetScript(point);
        return script == Script.Common || script == Script.Inherited || script == Script.Unknown ? null : script.HorizontalDirection == Direction.RightToLeft;
    }

    private static bool NextIsRightToLeft(string text, int at)
    {
        while (at < text.Length)
        {
            if (IsRightToLeft(PointAt(text, at, out int length)) is bool turned)
            {
                return turned;
            }
            at += length;
        }
        return false;
    }

    /// <summary>The stretches from the left: each run of those read right to left, with the numbers among them, from its last.</summary>
    private static IEnumerable<Stretch> InOrder(List<Stretch> cut)
    {
        for (int i = 0; i < cut.Count;)
        {
            int end = i;
            while (cut[i].Level > 0 && end + 1 < cut.Count && cut[end + 1].Level > 0)
            {
                end++;
            }
            for (int j = end; j >= i; j--)
            {
                yield return cut[j];
            }
            i = end + 1;
        }
    }

    private void Add(string text, Stretch stretch, Face face, bool hinted)
    {
        using Buffer buffer = new();
        buffer.AddUtf16(text.AsSpan(), stretch.Start, stretch.Length);
        buffer.GuessSegmentProperties();
        buffer.Direction = stretch.Level == 1 ? Direction.RightToLeft : Direction.LeftToRight;
        using Font shaper = ShaperOf(stretch.Typeface, face.Pixels);
        shaper.Shape(buffer);
        ReadOnlySpan<GlyphInfo> infos = buffer.GetGlyphInfoSpan();
        ReadOnlySpan<GlyphPosition> positions = buffer.GetGlyphPositionSpan();
        ushort[] glyphs = new ushort[infos.Length];
        SKPoint[] places = new SKPoint[infos.Length];
        float x = 0;
        for (int i = 0; i < infos.Length; i++)
        {
            glyphs[i] = (ushort)infos[i].Codepoint;
            places[i] = new SKPoint(x + (positions[i].XOffset / (float)Units), -positions[i].YOffset / (float)Units);
            x += positions[i].XAdvance / (float)Units;
        }
        runs.Add(new Run(Face.FontOf(stretch.Typeface, face.Pixels, face.IsBold || face.Font.Embolden, face.IsItalic, hinted), glyphs, places, x));
        Width += x;
    }

    private static Font ShaperOf(SKTypeface typeface, int pixels)
    {
        Font font = new(Read.GetOrAdd(typeface.Handle, static (_, asked) => (ReadOf(asked), asked), typeface).Face);
        font.SetScale(pixels * Units, pixels * Units);
        font.SetFunctionsOpenType();
        return font;
    }

    /// <summary>Each typeface as HarfBuzz reads it, kept with it: a Chinese or Japanese one is tens of megabytes, too many to read at
    /// each drawing.</summary>
    private static readonly ConcurrentDictionary<nint, (HarfBuzzSharp.Face Face, SKTypeface Typeface)> Read = new();

    private static HarfBuzzSharp.Face ReadOf(SKTypeface typeface)
    {
        using SKStreamAsset stream = typeface.OpenStream(out int index);
        byte[] data = new byte[stream.Length];
        stream.Read(data, data.Length);
        GCHandle held = GCHandle.Alloc(data, GCHandleType.Pinned);
        using Blob blob = new(held.AddrOfPinnedObject(), data.Length, MemoryMode.ReadOnly, held.Free);
        return new HarfBuzzSharp.Face(blob, index);
    }
}
