using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The faces that draw what a text's own face lacks, by outlines in the text's color, as GDI does: the system's, and for what none of those has the two that go
/// along, Noto Emoji and Noto Sans Symbols 2. A font of colored pictures has emoji and no outline of any.</summary>
internal static class Lenders
{
    private static readonly string[] Outlined = ["Noto Sans Symbols 2", "Noto Sans Symbols2", "Noto Sans Symbols", "Noto Emoji", "DejaVu Sans", "Apple Symbols", "Zapf Dingbats", "Webdings", "Wingdings", "Noto Sans Math", "FreeSerif"];

    private static readonly Lazy<SKTypeface[]> Found = new(() =>
        [.. Outlined.Select(name => (Name: name, Face: SKFontManager.Default.MatchFamily(name))).Where(found => found.Face?.FamilyName.Equals(found.Name, StringComparison.OrdinalIgnoreCase) == true).Select(found => found.Face!)]);

    private static readonly Lazy<SKTypeface[]> Carried = new(() => [.. new[] { "NotoEmoji.ttf", "NotoSansSymbols2.ttf" }.Select(Read)]);

    /// <summary>This system's faces of signs, the nearest to Windows' first.</summary>
    public static IReadOnlyList<SKTypeface> OfSigns => Found.Value;

    /// <summary>What draws a character: the face the system names for it, unless that draws nothing in one color, then its faces of signs, then those that go along; the
    /// system's own word where none has it.</summary>
    public static SKTypeface? For(int point, SKTypeface? named) =>
        named is not null && OutlineOf(named, point) != 0 ? named : Found.Value.Concat(Carried.Value).FirstOrDefault(face => OutlineOf(face, point) != 0) ?? named;

    /// <summary>The glyph that draws a character in one color; 0 for none.</summary>
    public static ushort OutlineOf(SKTypeface typeface, int point)
    {
        // The Mac's last resort has a glyph for anything, a box with a question mark.
        if (typeface.FamilyName.Contains("LastResort", StringComparison.OrdinalIgnoreCase) || GlyphOf(typeface, point) is not (not 0 and ushort glyph))
        {
            return 0;
        }
        using SKFont font = new(typeface);
        using SKPath? outline = font.GetGlyphPath(glyph);
        return outline is { IsEmpty: false } ? glyph : (ushort)0;
    }

    public static ushort GlyphOf(SKTypeface typeface, int point)
    {
        using SKFont font = new(typeface);
        return font.GetGlyph(point);
    }

    private static SKTypeface Read(string name)
    {
        using Stream font = typeof(Lenders).Assembly.GetManifestResourceStream(name)!;
        return SKTypeface.FromStream(font) ?? throw new InvalidDataException($"{name} does not read as a font");
    }
}
