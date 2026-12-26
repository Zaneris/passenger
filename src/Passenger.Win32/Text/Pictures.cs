using System.Globalization;

namespace Passenger.Win32;

/// <summary>The characters GDI draws from Windows' own face of emoji where a text's face has none of them, each in the same room whatever it shows: so a button's emoji
/// leaves its word where it stands on Windows, whichever face draws it here.</summary>
internal static class Pictures
{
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

    private static readonly (int First, int Last)[] Runs = [.. All.Split(' ').Select(run => run.Split('-')).Select(ends => (Number(ends[0]), Number(ends[^1])))];

    public static bool Has(int point)
    {
        int at = Array.BinarySearch(Runs, (point, int.MaxValue));
        int before = at < 0 ? ~at - 1 : at;
        return before >= 0 && point <= Runs[before].Last;
    }

    /// <summary>What joins or changes the emoji before it: a joiner, a form of its picture.</summary>
    public static bool Goes(int point) => point is 0x200D or 0xFE0F;

    /// <summary>How much room one takes at a size in pixels: the sizes the face is measured by hand at have their own, and a bold one, made from the only face, is a pixel wider.</summary>
    public static int WidthAt(int pixels, bool isBold)
    {
        const float Ems = 1.3726f;
        return (isBold ? 1 : 0) + pixels switch { 8 or 10 => 11, 9 or 11 or 12 => 12, 19 => 21, 47 => 59, _ => (int)MathF.Round(pixels * Ems) };
    }

    private static int Number(string written) => int.Parse(written, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
