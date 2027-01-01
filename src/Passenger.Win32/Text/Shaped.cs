using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using HarfBuzzSharp;
using SkiaSharp;
using Buffer = HarfBuzzSharp.Buffer;

namespace Passenger.Win32;

/// <summary>Text whose letters join, stack or read right to left (Arabic, Hebrew, Thai, Devanagari), or whose characters take two
/// units or a face's own lack: cut into runs of one direction and one typeface, each shaped by HarfBuzz and laid from the left in the order
/// the line is read in (<see cref="ReadingOrder"/>).</summary>
internal sealed class Shaped
{
    /// <summary>HarfBuzz's units to a pixel.</summary>
    private const int Units = 64;

    private readonly List<Run> runs = [];

    private sealed record Run(SKFont Font, ushort[] Glyphs, SKPoint[] Places, float Width);

    /// <summary>From where to where a character reaches from the text's left, and whether it reads from the right.</summary>
    internal readonly record struct Reach(float Left, float Right, bool IsTurned);

    /// <summary>Each character's reach: those of one sign share it, as the caret goes through it.</summary>
    internal Reach[] Reaches { get; private init; } = [];

    /// <summary>A stretch of the text one typeface draws, and how deep in changes of direction it lies, odd where it reads from the right; and whether it is
    /// of emoji, each in the room Windows gives it.</summary>
    private readonly record struct Stretch(int Start, int Length, SKTypeface Typeface, byte Level, bool IsPicture)
    {
        public bool IsTurned => (Level & 1) != 0;
    }

    public float Width { get; private set; }

    /// <summary>How many glyphs were looked at to find where its letters stand, which a test holds to how long it is.</summary>
    internal long Steps { get; private set; }

    /// <summary>Where each glyph stands, from the text's left.</summary>
    internal IEnumerable<float> Places => runs.SelectMany((run, i) => run.Places.Select(place => runs.Take(i).Sum(before => before.Width) + place.X));

    /// <summary>Whether a text must be shaped, its characters no glyph each at its own advance.</summary>
    public static bool Needs(ReadOnlySpan<char> text) => text.ContainsAnyInRange('֐', 'ࣿ') || text.ContainsAnyInRange('ऀ', '႟') || text.ContainsAnyInRange('ក', '៿')
        || text.ContainsAnyInRange('\uD800', '\uDFFF') || text.ContainsAnyInRange('יִ', 'ﻼ') || text.ContainsAnyInRange('̀', 'ͯ') || text.ContainsAny(Pictures.Key, Pictures.Joiner);

    /// <summary>A text in a face, as heavy as GDI draws it, or as GDI+ does, whose letters are not hinted.</summary>
    public static Shaped Of(ReadOnlySpan<char> text, Face face, bool hinted = true, bool fromRight = false) => Of(text, face, hinted, LanguageOf(text), fromRight);

    /// <summary>One whose shared letters are of a language, as those of the text it is a part of are.</summary>
    public static Shaped Of(ReadOnlySpan<char> text, Face face, bool hinted, string? language, bool fromRight = false)
    {
        Shaped shaped = new() { Reaches = new Reach[text.Length] };
        string whole = text.ToString();
        if (face.Shapes([]))
        {
            for (int i = 0; i < whole.Length; i++)
            {
                float from = shaped.Width;
                shaped.AddSign(whole[i], face, hinted);
                shaped.Reaches[i] = new Reach(from, shaped.Width, IsTurned: false);
            }
            return shaped;
        }
        byte[] levels = ReadingOrder.Matters(text, fromRight) ? ReadingOrder.Levels(text, fromRight, pairs: hinted) : new byte[text.Length];
        List<Stretch> cut = Cut(whole, face, language, hinted, levels);
        foreach (Stretch stretch in ReadingOrder.FromLeft([.. cut.Select(each => each.Level)]).Select(at => cut[at]))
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

    /// <summary>The text cut where its direction or the typeface drawing it changes: a space or a sign is drawn by the face of what is before it, a digit by the
    /// text's own where that has it.</summary>
    private static List<Stretch> Cut(string text, Face face, string? language, bool hinted, byte[] levels)
    {
        List<Stretch> cut = [];
        for (int i = 0; i < text.Length;)
        {
            int point = PointAt(text, i, out int length);
            // GDI alone takes emoji from a face of its own; GDI+ has none for them.
            int sign = hinted ? Pictures.LengthAt(text, i) : 0;
            bool isKey = sign > 0 && Pictures.IsKey(text, i), isPicture = isKey || (sign > 0 && !Has(face.Font.Typeface, point));
            length = isPicture ? sign : length;
            // A space after an emoji is the text's own.
            bool goesOn = !isPicture && HasNoScript(point) && !char.IsAsciiDigit(text[i]) && cut.Count > 0 && !cut[^1].IsPicture && Has(cut[^1].Typeface, point);
            SKTypeface typeface = goesOn ? cut[^1].Typeface : !isKey && Has(face.Font.Typeface, point) ? face.Font.Typeface : Lender(isKey ? Pictures.Key : point, face.IsBold, language) ?? face.Font.Typeface;
            if (cut.Count > 0 && cut[^1].Level == levels[i] && cut[^1].IsPicture == isPicture && cut[^1].Typeface.Handle == typeface.Handle)
            {
                cut[^1] = cut[^1] with { Length = cut[^1].Length + length };
            }
            else
            {
                cut.Add(new Stretch(i, length, typeface, levels[i], isPicture));
            }
            i += length;
        }
        return cut;
    }

    private static readonly Lazy<IReadOnlyList<string>> Languages = new(Passenger.Core.SystemLanguages.Read);

    /// <summary>Each character another face has drawn, with that face, as the system takes its time to name one.</summary>
    internal static readonly ConcurrentDictionary<(int Point, bool Bold, string? Language), SKTypeface?> Lent = new();

    /// <summary>The typeface that draws a character, in the forms of a language: the one the system names, or one that has it as an outline; null for none.</summary>
    public static SKTypeface? Lender(int point, bool bold, string? language) => Lent.GetOrAdd((point, bold, language), static asked =>
        Lenders.For(asked.Point, SKFontManager.Default.MatchCharacter(null, asked.Bold ? SKFontStyle.Bold : SKFontStyle.Normal, asked.Language is { } named ? [named] : [], asked.Point)));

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

    /// <summary>Whether a character is of no script of its own: a space, a sign, a mark.</summary>
    private static bool HasNoScript(int point) => UnicodeFunctions.Default.GetScript(point) is var script && (script == Script.Common || script == Script.Inherited || script == Script.Unknown);

    /// <summary>A sign, in the room the face of signs has for it: one of another face stands in its middle, no wider than that.</summary>
    private void AddSign(char character, Face face, bool hinted)
    {
        (SKFont font, ushort glyph, float width) = face.SignFor(character, hinted)!.Value;
        const int Hair = 1;
        float room = face.Advance(character);
        if (width > room + Hair && room > 0)
        {
            font.Size *= room / width;
            width = room;
        }
        runs.Add(new Run(font, [glyph], [new SKPoint((room - width) / 2, 0)], room));
        Width += room;
    }

    private void Add(string text, Stretch stretch, Face face, bool hinted)
    {
        ReadOnlySpan<char> words = text.AsSpan(stretch.Start, stretch.Length);
        if (!stretch.IsPicture && hinted && stretch.Typeface.Handle == face.Font.Typeface.Handle && !Needs(words) && !face.Lacks(words))
        {
            // Letters of the face itself stand as they do in a text of them alone; one no font has is the face's empty box, whose room it would ask of a lender for ever.
            char[] seen = words.ToArray();
            if (stretch.IsTurned)
            {
                // From its last, each sign that has a side turned over.
                Array.Reverse(seen);
                seen = [.. seen.Select(ReadingOrder.TurnedOver)];
            }
            (ushort[] own, SKPoint[] at) = face.Laid(seen);
            float width = face.Width(seen, kerned: true);
            for (int i = 0; i < at.Length; i++)
            {
                Reaches[stretch.Start + (stretch.IsTurned ? at.Length - 1 - i : i)] = new Reach(Width + at[i].X, Width + (i + 1 < at.Length ? at[i + 1].X : width), stretch.IsTurned);
            }
            runs.Add(new Run(face.Font, own, at, width));
            Width += width;
            return;
        }
        using Buffer buffer = new();
        buffer.AddUtf16(text.AsSpan(), stretch.Start, stretch.Length);
        buffer.GuessSegmentProperties();
        // An emoji has no direction: AddPictures lays those among right-to-left words from the right.
        buffer.Direction = stretch.IsTurned && !stretch.IsPicture ? Direction.RightToLeft : Direction.LeftToRight;
        using Font shaper = ShaperOf(stretch.Typeface, face.Pixels);
        shaper.Shape(buffer);
        ReadOnlySpan<GlyphInfo> infos = buffer.GetGlyphInfoSpan();
        ReadOnlySpan<GlyphPosition> positions = buffer.GetGlyphPositionSpan();
        if (stretch.IsPicture)
        {
            AddPictures(text, stretch, face, infos, positions);
            return;
        }
        ushort[] glyphs = new ushort[infos.Length];
        SKPoint[] places = new SKPoint[infos.Length];
        float x = 0;
        Stand(text, stretch, infos, positions);
        for (int i = 0; i < infos.Length; i++)
        {
            glyphs[i] = (ushort)infos[i].Codepoint;
            places[i] = new SKPoint(x + (positions[i].XOffset / (float)Units), -positions[i].YOffset / (float)Units);
            x += positions[i].XAdvance / (float)Units;
        }
        runs.Add(new Run(Face.FontOf(stretch.Typeface, face.Pixels, face.IsBold || face.Font.Embolden, face.IsItalic, hinted), glyphs, places, x));
        Width += x;
    }

    /// <summary>Where the characters of a stretch stand: letters drawn as one sign (a ligature) have each their part of it, a mark that of the letter it is on.</summary>
    private void Stand(string text, Stretch stretch, ReadOnlySpan<GlyphInfo> infos, ReadOnlySpan<GlyphPosition> positions)
    {
        float x = Width;
        for (int i = 0; i < infos.Length;)
        {
            uint cluster = infos[i].Cluster;
            int begins = i;
            float from = x;
            for (; i < infos.Length && infos[i].Cluster == cluster; i++, Steps++)
            {
                x += positions[i].XAdvance / (float)Units;
            }
            // The glyphs come in the order of their letters, or the other way round where they are read from the right: the next letter's are beside them.
            int first = (int)cluster, beside = stretch.IsTurned ? begins - 1 : i, end = beside >= 0 && beside < infos.Length ? (int)infos[beside].Cluster : stretch.Start + stretch.Length;
            int letters = 0;
            for (int at = first; at < end; at++)
            {
                letters += IsPart(text, at) ? 0 : 1;
            }
            float wide = (x - from) / Math.Max(1, letters);
            for (int at = first, letter = -1; at < end; at++)
            {
                letter = IsPart(text, at) ? Math.Max(0, letter) : letter + 1;
                Reaches[at] = stretch.IsTurned ? new Reach(x - ((letter + 1) * wide), x - (letter * wide), IsTurned: true) : new Reach(from + (letter * wide), from + ((letter + 1) * wide), IsTurned: false);
            }
        }
    }

    /// <summary>Whether a character has no place of its own: a mark on a letter, or the second half of one of two units.</summary>
    internal static bool IsPart(string text, int at) => char.IsLowSurrogate(text[at])
        || char.GetUnicodeCategory(text[at]) is System.Globalization.UnicodeCategory.NonSpacingMark or System.Globalization.UnicodeCategory.EnclosingMark;

    /// <summary>Emoji, each in the middle of the room Windows gives it: of one the typeface has in parts alone (a person and a tone of skin, two empty boxes) only the first, as
    /// what is one sign there is one here.</summary>
    private void AddPictures(string text, Stretch stretch, Face face, ReadOnlySpan<GlyphInfo> infos, ReadOnlySpan<GlyphPosition> positions)
    {
        List<(int First, int End, float Advance, int Room, int From, int To)> signs = [];
        for (int at = stretch.Start, glyph = 0; at < stretch.Start + stretch.Length;)
        {
            int room = Pictures.IsKey(text, at) ? Pictures.KeyWidthAt(face.Pixels, face.IsBold) : Pictures.WidthAt(face.Pixels, face.IsBold);
            int from = at;
            at += Pictures.LengthAt(text, at);
            (int first, int end, float advance) = (glyph, glyph, 0);
            for (bool isWhole = false; glyph < infos.Length && infos[glyph].Cluster < at; glyph++)
            {
                isWhole |= advance > 0 && positions[glyph].XAdvance > 0;
                (end, advance) = isWhole ? (end, advance) : (glyph + 1, advance + (positions[glyph].XAdvance / (float)Units));
            }
            signs.Add((first, end, advance, room, from, at));
        }
        if (stretch.IsTurned)
        {
            signs.Reverse();
        }
        float scale = signs.Min(sign => sign.Advance > sign.Room ? sign.Room / sign.Advance : 1), x = 0;
        List<ushort> glyphs = [];
        List<SKPoint> places = [];
        foreach ((int first, int end, float advance, int room, int from, int to) in signs)
        {
            Array.Fill(Reaches, new Reach(Width + x, Width + x + room, stretch.IsTurned), from, to - from);
            float pen = x + ((room - (advance * scale)) / 2);
            for (int i = first; i < end; i++)
            {
                glyphs.Add((ushort)infos[i].Codepoint);
                places.Add(new SKPoint(pen + (positions[i].XOffset * scale / Units), -positions[i].YOffset * scale / Units));
                pen += positions[i].XAdvance * scale / Units;
            }
            x += room;
        }
        runs.Add(new Run(Face.FontOf(stretch.Typeface, face.Pixels * scale, face.IsBold || face.Font.Embolden, face.IsItalic, hinted: true), [.. glyphs], [.. places], x));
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
