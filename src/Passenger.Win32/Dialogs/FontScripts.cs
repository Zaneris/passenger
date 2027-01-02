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

    /// <summary>A pitch of letters that all have one width (FIXED_PITCH).</summary>
    private const int OneWidth = 1;

    /// <summary>Every kind, by the bit a font says it with.</summary>
    private static readonly FontScript[] All =
    [
        new(0, 0, BoxWords.ScriptWestern, "AaBbYyZz"), new(161, 3, BoxWords.ScriptGreek, "AaBbΑαΒβ"), new(162, 4, BoxWords.ScriptTurkish, "AaBbĞğŞş"), new(186, 7, BoxWords.ScriptBaltic, "AaBbĢģŽž"),
        new(238, 1, BoxWords.ScriptCentral, "AaBbÁáÔô"), new(204, 2, BoxWords.ScriptCyrillic, "AaBbБбФф"), new(163, 8, BoxWords.ScriptVietnamese, "AaBbƠơƯư"), new(177, 5, BoxWords.ScriptHebrew, "AaBbנסשת"),
        new(178, 6, BoxWords.ScriptArabic, "AaBbابجد"), new(222, 16, BoxWords.ScriptThai, "AaBbอักษร"), new(128, 17, BoxWords.ScriptJapanese, "AaBbあいアイ"), new(134, 18, BoxWords.ScriptSimplified, "AaBb中文字体"),
        new(136, 20, BoxWords.ScriptTraditional, "AaBb中文字型"), new(129, 19, BoxWords.ScriptKorean, "AaBb가나다"), new(Symbols, SymbolBit, BoxWords.ScriptSymbols, "AaBbYyZz"),
    ];

    /// <summary>The families of Windows' own as Windows says they are, whatever face this machine draws them in: the first half of what their table says of the writing
    /// they are for, and how their letters are (FF_ and a pitch).</summary>
    private static readonly Dictionary<string, (uint Ranges, byte Pitch)> Windows = new((new (uint Ranges, byte Pitch, string Names)[]
    {
        (0x00000001, 0x22, "Gadugi|Microsoft New Tai Lue|Microsoft PhagsPa|Microsoft Tai Le|Myanmar Text|Nirmala UI|Nirmala UI Semilight|Segoe UI Emoji|Segoe UI Historic|Segoe UI Symbol"),
        (0x2000019F, 0x02, "Segoe UI Variable Display|Segoe UI Variable Small|Segoe UI Variable Text|Sitka Banner|Sitka Display|Sitka Heading|Sitka Small|Sitka Subheading|Sitka Text"),
        (0x2000019F, 0x22, "Bahnschrift|Candara|Candara Light|Corbel|Corbel Light|Segoe UI Black|Verdana"),
        (0x200001FF, 0x22, "Calibri|Calibri Light|Segoe UI|Segoe UI Light|Segoe UI Semibold|Segoe UI Semilight"),
        (0x2000019F, 0x12, "Cambria|Cambria Math|Constantia|Palatino Linotype"),
        (0x2002009F, 0x22, "Yu Gothic|Yu Gothic Light|Yu Gothic Medium|Yu Gothic UI"),
        (0x2000009F, 0x22, "Franklin Gothic Medium|Impact|Trebuchet MS"),
        (0x00000001, 0x02, "Javanese Text|MV Boli|Microsoft Himalaya"),
        (0x2000009F, 0x12, "Georgia|Sylfaen"),
        (0x00010101, 0x22, "Leelawadee UI|Leelawadee UI Semilight"),
        (0x4002009F, 0x22, "MS PGothic|MS UI Gothic"),
        (0x00100009, 0x22, "Microsoft JhengHei|Microsoft JhengHei UI"),
        (0x200101FF, 0x22, "Microsoft Sans Serif|Tahoma"),
        (0x0004001F, 0x22, "Microsoft YaHei|Microsoft YaHei UI"),
        (0x00000001, 0x42, "Microsoft Yi Baiti|Mongolian Baiti"),
        (0x00000001, 0x12, "Segoe Fluent Icons|Segoe MDL2 Assets"),
        (0x80000000, 0x12, "Symbol|Webdings"),
        (0x400001FF, 0x22, "Arial"),
        (0x6000009F, 0x22, "Arial Black"),
        (0x2000009F, 0x42, "Comic Sans MS"),
        (0x6000019F, 0x31, "Consolas"),
        (0x400001FF, 0x31, "Courier New"),
        (0x00000093, 0x02, "Ebrima"),
        (0x2000009F, 0x52, "Gabriola"),
        (0x0000019F, 0x42, "Ink Free"),
        (0x0000001F, 0x31, "Lucida Console"),
        (0x200000BF, 0x22, "Lucida Sans Unicode"),
        (0x4002009F, 0x31, "MS Gothic"),
        (0x00080001, 0x22, "Malgun Gothic"),
        (0x203E01BD, 0x22, "Malgun Gothic Semilight"),
        (0x00100001, 0x12, "MingLiU-ExtB"),
        (0x00040001, 0x31, "NSimSun"),
        (0x2000009F, 0x02, "Segoe Print"),
        (0x0000009F, 0x42, "Segoe Script"),
        (0x00040001, 0x02, "SimSun"),
        (0x400001FF, 0x12, "Times New Roman"),
        (0x80000000, 0x02, "Wingdings"),
    }).SelectMany(alike => alike.Names.Split('|').Select(name => KeyValuePair.Create(name, (alike.Ranges, alike.Pitch)))), StringComparer.OrdinalIgnoreCase);

    /// <summary>The kinds of writing a family is for; Western for one that says nothing.</summary>
    public static IReadOnlyList<FontScript> Of(string family)
    {
        const int RangesAt = 78;
        uint bits = Windows.TryGetValue(family, out (uint Ranges, byte) known) ? known.Ranges : TableOf(family) is { } table && table.Length >= RangesAt + sizeof(uint) ? BinaryPrimitives.ReadUInt32BigEndian(table.AsSpan(RangesAt)) : 0;
        FontScript[] said = [.. All.Where(script => (bits >> script.Bit & 1) != 0)];
        return said.Length > 0 ? said : [All[0]];
    }

    public static bool IsEvenlySpaced(string family) => Windows.TryGetValue(family, out (uint, byte Pitch) known) ? (known.Pitch & OneWidth) != 0 : Typefaces.Of(family, (int)SKFontStyleWeight.Normal, italic: false).IsFixedPitch;

    /// <summary>How its letters are, as a font's description says it (FF_ and a pitch): one width, with feet, without, or as a hand writes.</summary>
    public static byte PitchOf(string family)
    {
        const byte Modern = 0x31, Roman = 0x12, Swiss = 0x22, Hand = 0x42;
        const int ClassAt = 30, LastWithFeet = 7, OfHands = 10;
        if (Windows.TryGetValue(family, out (uint, byte Pitch) known))
        {
            return known.Pitch;
        }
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
