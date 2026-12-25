using System.Buffers.Binary;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A kind of writing a font is for, as Windows numbers them (its character sets): what a person reads of it, and letters that show it.</summary>
internal sealed record FontScript(byte Set, int Bit, string Words, string Letters);

/// <summary>What a family's own table (OS/2) says of the writing it is for and how its letters are.</summary>
internal static class FontScripts
{
    public const byte Default = 1, Symbols = 2;

    private const int SymbolBit = 31;

    /// <summary>Every kind, by the bit a font says it with.</summary>
    private static readonly FontScript[] All =
    [
        new(0, 0, BoxWords.ScriptWestern, "AaBbYyZz"), new(161, 3, BoxWords.ScriptGreek, "AaBbΑαΒβ"), new(162, 4, BoxWords.ScriptTurkish, "AaBbĞğŞş"), new(186, 7, BoxWords.ScriptBaltic, "AaBbĢģŽž"),
        new(238, 1, BoxWords.ScriptCentral, "AaBbÁáÔô"), new(204, 2, BoxWords.ScriptCyrillic, "AaBbБбФф"), new(163, 8, BoxWords.ScriptVietnamese, "AaBbƠơƯư"), new(177, 5, BoxWords.ScriptHebrew, "AaBbנסשת"),
        new(178, 6, BoxWords.ScriptArabic, "AaBbابجد"), new(222, 16, BoxWords.ScriptThai, "AaBbอักษร"), new(128, 17, BoxWords.ScriptJapanese, "AaBbあいアイ"), new(134, 18, BoxWords.ScriptSimplified, "AaBb中文字体"),
        new(136, 20, BoxWords.ScriptTraditional, "AaBb中文字型"), new(129, 19, BoxWords.ScriptKorean, "AaBb가나다"), new(Symbols, SymbolBit, BoxWords.ScriptSymbols, "AaBbYyZz"),
    ];

    private static readonly HashSet<string> OfSigns = new(StringComparer.OrdinalIgnoreCase) { "Symbol", "Webdings", "Wingdings", "Segoe MDL2 Assets", "Segoe Fluent Icons", "Marlett" };

    /// <summary>The kinds of writing a family is for; Western for one that says nothing.</summary>
    public static IReadOnlyList<FontScript> Of(string family)
    {
        const int RangesAt = 78;
        if (OfSigns.Contains(family))
        {
            return [All[^1]];
        }
        uint bits = TableOf(family) is { } table && table.Length >= RangesAt + sizeof(uint) ? BinaryPrimitives.ReadUInt32BigEndian(table.AsSpan(RangesAt)) : 0;
        FontScript[] said = [.. All.Where(script => (bits >> script.Bit & 1) != 0)];
        return said.Length > 0 ? said : [All[0]];
    }

    public static bool IsEvenlySpaced(string family) => Typefaces.Of(family, (int)SKFontStyleWeight.Normal, italic: false).IsFixedPitch;

    /// <summary>How its letters are, as a font's description says it (FF_ and a pitch): one width, with feet, without, or as a hand writes.</summary>
    public static byte PitchOf(string family)
    {
        const byte Modern = 0x31, Roman = 0x12, Swiss = 0x22, Hand = 0x42;
        const int ClassAt = 30, LastWithFeet = 7, OfHands = 10;
        if (IsEvenlySpaced(family))
        {
            return Modern;
        }
        int kind = TableOf(family) is { Length: > ClassAt } table ? table[ClassAt] : 0;
        return kind is > 0 and <= LastWithFeet ? Roman : kind == OfHands ? Hand : Swiss;
    }

    private static byte[]? TableOf(string family)
    {
        const uint Tag = 0x4F532F32;
        return Typefaces.Of(family, (int)SKFontStyleWeight.Normal, italic: false).TryGetTableData(Tag, out byte[] table) ? table : null;
    }
}
