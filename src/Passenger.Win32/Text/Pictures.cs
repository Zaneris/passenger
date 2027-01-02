using System.Globalization;

namespace Passenger.Win32;

/// <summary>The characters GDI draws from Windows' own face of emoji where a text's face has none of them, each in the same room whatever it shows: so a button's emoji
/// leaves its word where it stands on Windows, whichever face draws it here.</summary>
internal static class Pictures
{
    /// <summary>What puts the digit before it in a key.</summary>
    public const char Key = '\u20E3';

    /// <summary>What joins two signs to one.</summary>
    public const char Joiner = '\u200D';

    /// <summary>What asks for a sign's picture, the tones of skin, and the letters that name a flag.</summary>
    private const int Form = 0xFE0F, FirstTone = 0x1F3FB, LastTone = 0x1F3FF, FirstTag = 0xE0020, LastTag = 0xE007F;

    /// <summary>Those characters, as Windows 11 has them.</summary>
    private const string All =
        "2139 231A-231B 2328 23CF 23E9-23F3 23F8-23FA 2600-2604 260E 2611 2614-2615 2618 261D 2620 2622-2623 2626 262A 262E-262F 2638-263A 2640 2642 2648-2653 " +
        "265F 2668 267B 267E-267F 2692-2697 2699 269B-269C 26A0-26A1 26A7 26AA-26AB 26B0-26B1 26BD-26BE 26C4-26C5 26C8 26CE-26CF 26D1 26D3-26D4 26E9-26EA " +
        "26F0-26F5 26F7-26FA 26FD 2702 2705 2708-270D 270F 2712 2714 2716 271D 2721 2728 2733-2734 2744 2747 274C 274E 2753-2755 2757 2763-2764 2795-2797 27A1 " +
        "27B0 27BF 2B1B 1F0CF 1F170-1F171 1F17E-1F17F 1F18E 1F191-1F19A 1F201-1F202 1F21A 1F22F 1F232-1F23A 1F250-1F251 1F300-1F321 1F324-1F393 1F396-1F397 " +
        "1F399-1F39B 1F39E-1F3F0 1F3F3-1F3F5 1F3F7-1F4FD 1F4FF-1F53D 1F549-1F54E 1F550-1F567 1F56F-1F570 1F573-1F57A 1F587 1F58A-1F58D 1F590 1F595-1F596 " +
        "1F5A4-1F5A5 1F5A8 1F5B1-1F5B2 1F5BC 1F5C2-1F5C4 1F5D1-1F5D3 1F5DC-1F5DE 1F5E1 1F5E3 1F5E8 1F5EF 1F5F3 1F5FA-1F64F 1F680-1F6C5 1F6CB-1F6D2 1F6D5-1F6D7 " +
        "1F6DC-1F6E5 1F6E9 1F6EB-1F6EC 1F6F0 1F6F3-1F6FC 1F7E0-1F7EB 1F7F0 1F90C-1F93A 1F93C-1F945 1F947-1F9FF 1FA70-1FA7A 1FA80-1FA88 1FA90-1FABD 1FABF-1FAC5 " +
        "1FACE-1FADB 1FAE0-1FAE8 1FAF0-1FAF8";

    /// <summary>Those of them that take a tone of skin; after any other a tone is a picture of its own.</summary>
    private const string Toned =
        "261D 26F9 270A-270D 1F385 1F3C2-1F3C4 1F3C7 1F3CA-1F3CC 1F442-1F443 1F446-1F450 1F466-1F469 1F46B-1F478 1F47C 1F481-1F483 1F485-1F487 1F48F 1F491 1F4AA 1F574-1F575 1F57A " +
        "1F590 1F595-1F596 1F645-1F647 1F64B-1F64F 1F6A3 1F6B4-1F6B6 1F6C0 1F6CC 1F90C 1F90F 1F918-1F91F 1F926 1F930-1F939 1F93C-1F93E 1F977 1F9B5-1F9B6 1F9B8-1F9B9 1F9BB 1F9CD-1F9CF " +
        "1F9D1-1F9DD 1FAC3-1FAC5 1FAF0-1FAF8";

    /// <summary>Those that a woman's or a man's sign is joined to.</summary>
    private const string Gendered =
        "26F9 1F3C3-1F3C4 1F3CA-1F3CC 1F46E-1F471 1F473 1F477 1F481-1F482 1F486-1F487 1F575 1F645-1F647 1F64B 1F64D-1F64E 1F6A3 1F6B4-1F6B6 1F926 1F935 1F937-1F939 1F93C-1F93E " +
        "1F9B8-1F9B9 1F9CD-1F9CF 1F9D4 1F9D6-1F9DF";

    /// <summary>Grown people, and all people a family is of.</summary>
    private const string Grown = "1F468-1F469 1F9D1", Family = "1F466-1F469 1F9D1-1F9D2";

    /// <summary>What a joiner makes one sign of: any of the first with any of the second.</summary>
    private static readonly ((int First, int Last)[] Before, (int First, int Last)[] After)[] Joined =
    [
        (Runs(Gendered), Runs("2640 2642")), (Runs("1F9D1"), Runs("1F384")),
        (Runs(Grown), Runs("2695-2696 2708 1F33E 1F373 1F37C 1F393 1F3A4 1F3A8 1F3EB 1F3ED 1F4BB-1F4BC 1F527 1F52C 1F680 1F692 1F9AF-1F9B3 1F9BC-1F9BD")),
        (Runs(Family), Runs(Family)), (Runs("2764 1F48B 1F91D"), Runs(Grown)), (Runs("2764"), Runs("1F48B 1F525 1FA79")), (Runs("1F3F3"), Runs("26A7 1F308")), (Runs("1F3F4"), Runs("2620")),
        (Runs("1F408 1F426"), Runs("2B1B")), (Runs("1F426"), Runs("1F525")), (Runs("1F415"), Runs("1F9BA")), (Runs("1F43B"), Runs("2744")), (Runs("1F441"), Runs("1F5E8")), (Runs("1F62E"), Runs("1F4A8")),
        (Runs("1F635"), Runs("1F4AB")), (Runs("1F636"), Runs("1F32B")), (Runs("26D3"), Runs("1F4A5")), (Runs("1F34B"), Runs("1F7E9")), (Runs("1F344"), Runs("1F7EB")),
    ];

    private static readonly (int First, int Last)[] Every = Runs(All), Takes = Runs(Toned), People = Runs(Grown);

    public static bool Has(int point) => IsIn(Every, point);

    /// <summary>How long the sign is that begins at a place of a text, of however many characters Windows draws it as one: with its tone of skin, what is joined to it and the
    /// marks that change it, or a digit in its key; 0 where none begins.</summary>
    public static int LengthAt(string text, int at)
    {
        int point = PointAt(text, at), end = at + (point > char.MaxValue ? 2 : 1);
        if (IsKey(text, at))
        {
            return text[end] == Form ? 3 : 2;
        }
        if (!Has(point))
        {
            return 0;
        }
        for (bool isToned = false; end < text.Length;)
        {
            int next = PointAt(text, end);
            if (next == Joiner && end + 1 < text.Length && PointAt(text, end + 1) is int joined && AreOne(point, joined, text, end + 1))
            {
                (point, isToned, next) = (joined, false, joined);
                end++;
            }
            else if (!isToned && next is >= FirstTone and <= LastTone && IsIn(Takes, point))
            {
                isToned = true;
            }
            else if (next is not (Joiner or Form or (>= FirstTag and <= LastTag)))
            {
                break;
            }
            end += next > char.MaxValue ? 2 : 1;
        }
        return end - at;
    }

    private static bool AreOne(int point, int joined, string text, int at)
    {
        const int Heart = 0x2764, Hands = 0x1F91D;
        if (joined is Heart or Hands && IsIn(People, point))
        {
            // Between two people alone: somebody and a heart are two signs.
            int after = at + (joined > char.MaxValue ? 2 : 1);
            after += after < text.Length && text[after] == Form ? 1 : 0;
            return after < text.Length && text[after] == Joiner;
        }
        return Array.Exists(Joined, pair => IsIn(pair.Before, point) && IsIn(pair.After, joined));
    }

    /// <summary>Whether a digit or one of a telephone's signs in its key begins there.</summary>
    public static bool IsKey(string text, int at) => (char.IsAsciiDigit(text[at]) || text[at] is '#' or '*') && at + 1 < text.Length && (text[at + 1] == Key || (text[at + 1] == Form && at + 2 < text.Length && text[at + 2] == Key));

    /// <summary>How much room a key takes at a size in pixels.</summary>
    public static int KeyWidthAt(int pixels, bool isBold)
    {
        const float Ems = 0.976f;
        return (isBold ? 1 : 0) + (int)MathF.Round(pixels * Ems);
    }

    /// <summary>How much room one takes at a size in pixels: the sizes the face is measured by hand at have their own, and a bold one, made from the only face, is a pixel wider.</summary>
    public static int WidthAt(int pixels, bool isBold)
    {
        const float Ems = 1.3726f;
        return (isBold ? 1 : 0) + pixels switch { 8 or 10 => 11, 9 or 11 or 12 => 12, 19 => 21, 47 => 59, _ => (int)MathF.Round(pixels * Ems) };
    }

    private static bool IsIn((int First, int Last)[] runs, int point)
    {
        int at = Array.BinarySearch(runs, (point, int.MaxValue));
        int before = at < 0 ? ~at - 1 : at;
        return before >= 0 && point <= runs[before].Last;
    }

    private static int PointAt(string text, int at) => char.IsSurrogatePair(text, at) ? char.ConvertToUtf32(text[at], text[at + 1]) : text[at];

    /// <summary>Characters written as runs, in their order.</summary>
    private static (int First, int Last)[] Runs(string written) => [.. written.Split(' ').Select(run => run.Split('-')).Select(ends => (Number(ends[0]), Number(ends[^1]))).Order()];

    private static int Number(string written) => int.Parse(written, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
