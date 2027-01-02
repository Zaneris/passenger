using System.Collections.Concurrent;
using System.Globalization;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The pictures a face of signs (Webdings, Wingdings, Marlett) has where another has letters, as a game's cards or a button's arrow: its own where this machine or the
/// program has the face, by the code it keeps them at, else Unicode's character for each, by a table, as a face of the machine's draws it.</summary>
internal sealed class Signs
{
    /// <summary>Where a face of signs keeps them, from U+F020 on.</summary>
    private const int Kept = 0xF000;

    private static readonly Lazy<Dictionary<(string Family, int Code), int[]>> Told = new(Read);

    private static readonly Lazy<HashSet<string>> Families = new(() => new HashSet<string>(Told.Value.Keys.Select(key => key.Family), StringComparer.OrdinalIgnoreCase));

    /// <summary>Windows' Western letters from its code 0x80 on, where they are none of Unicode's own.</summary>
    private const string From80 = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F\u0090‘’“”•–—˜™š›œ\u009DžŸ";
    private const int FirstPast = 0x80;

    private readonly ConcurrentDictionary<char, (SKTypeface Typeface, ushort Glyph)> found = new();
    private readonly string family;
    private readonly SKTypeface own;
    private readonly bool isKept;

    private Signs(string family, SKTypeface own, bool isKept) => (this.family, this.own, this.isKept) = (family.ToUpperInvariant(), own, isKept);

    /// <summary>The signs of a family, as the typeface found for it gives them; null for one of letters, or whose signs stand at the letters' own codes.</summary>
    public static Signs? Of(string family, SKTypeface found)
    {
        const int Letter = 'A';
        bool isKept = Lenders.GlyphOf(found, Letter) == 0 && Lenders.GlyphOf(found, Kept + Letter) != 0;
        return isKept || (Families.Value.Contains(family) && !found.FamilyName.Equals(family, StringComparison.OrdinalIgnoreCase)) ? new Signs(family, found, isKept) : null;
    }

    /// <summary>The glyph a character is drawn by, and the typeface that has it: the character's own where nothing here has its sign.</summary>
    public (SKTypeface Typeface, ushort Glyph) this[char character] => found.GetOrAdd(character, static (asked, signs) => signs.Find(asked), this);

    private (SKTypeface Typeface, ushort Glyph) Find(char character)
    {
        int code = CodeOf(character);
        if (isKept)
        {
            return (own, Lenders.GlyphOf(own, Kept + code));
        }
        foreach (int point in Told.Value.GetValueOrDefault((family, code), []))
        {
            foreach (SKTypeface lender in Lenders.OfSigns.Append(Shaped.Lender(point, bold: false, language: null)).OfType<SKTypeface>())
            {
                if (Lenders.OutlineOf(lender, point) is not 0 and ushort glyph)
                {
                    return (lender, glyph);
                }
            }
        }
        return (own, Lenders.GlyphOf(own, character));
    }

    /// <summary>The letter a sign's own character (U+F000 on) stands for; any other is itself.</summary>
    public static char LetterOf(char character) => character is < (char)Kept or > (char)(Kept + byte.MaxValue) ? character
        : character - Kept - FirstPast is >= 0 and int at && at < From80.Length ? From80[at] : (char)(character - Kept);

    /// <summary>A character's place among a face's signs: that of Windows' Western letters, or the one the face keeps it at.</summary>
    private static int CodeOf(char character)
    {
        return character is >= (char)Kept and <= (char)(Kept + byte.MaxValue) ? character - Kept : From80.IndexOf(character, StringComparison.Ordinal) is >= 0 and int at ? FirstPast + at : character;
    }

    /// <summary>Each line a family, a code, and the characters of Unicode's that are its sign, the nearest first.</summary>
    private static Dictionary<(string Family, int Code), int[]> Read()
    {
        Dictionary<(string, int), int[]> read = [];
        using StreamReader lines = new(typeof(Signs).Assembly.GetManifestResourceStream("Signs.txt")!);
        while (lines.ReadLine() is { } line)
        {
            string[] told = line.Split('|');
            read[(told[0].ToUpperInvariant(), Number(told[1]))] = [.. told[2].Split(' ').Select(Number)];
        }
        return read;

        static int Number(string written) => int.Parse(written, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }
}
