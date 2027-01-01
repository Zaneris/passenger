namespace Passenger.FormsWindows;

/// <summary>Where Windows' keys are for the system: a Mac's numbers of places, and X's signs, of a US keyboard as Windows' own numbers are.</summary>
internal static class KeyPlaces
{
    private const int F1 = 0x70, F24 = 0x87, NumberPad0 = 0x60, NumberPad9 = 0x69, Decimal = 0x6E, Plus = 0xBB;

    private static readonly Dictionary<int, uint> Mac = Told(
        "A0 S1 D2 F3 H4 G5 Z6 X7 C8 V9 B11 Q12 W13 E14 R15 Y16 T17 1:18 2:19 3:20 4:21 6:22 5:23 9:25 7:26 8:28 0:29 O31 U32 I34 P35 L37 J38 K40 N45 M46",
        [(0xBB, 24), (0xBD, 27), (0xDD, 30), (0xDB, 33), (0x0D, 36), (0xDE, 39), (0xBA, 41), (0xDC, 42), (0xBC, 43), (0xBF, 44), (0xBE, 47), (0x09, 48), (0x20, 49), (0xC0, 50), (0x08, 51), (0x1B, 53), (0x70, 122), (0x71, 120), (0x72, 99), (0x73, 118), (0x74, 96),
            (0x75, 97), (0x76, 98), (0x77, 100), (0x78, 101), (0x79, 109), (0x7A, 103), (0x7B, 111), (0x7C, 105), (0x7D, 107), (0x7E, 113), (0x24, 115), (0x21, 116), (0x2E, 117), (0x23, 119), (0x22, 121), (0x25, 123), (0x27, 124), (0x28, 125), (0x26, 126),
            (0x60, 82), (0x61, 83), (0x62, 84), (0x63, 85), (0x64, 86), (0x65, 87), (0x66, 88), (0x67, 89), (0x68, 91), (0x69, 92), (0x6E, 65), (0x6A, 67), (0x6B, 69), (0x6F, 75), (0x6D, 78)]);

    private static readonly Dictionary<int, uint> Signs = Told(string.Empty,
        [(0xBB, '='), (0xBD, '-'), (0xDD, ']'), (0xDB, '['), (0xDE, '\''), (0xBA, ';'), (0xDC, '\\'), (0xBC, ','), (0xBF, '/'), (0xBE, '.'), (0x20, ' '), (0xC0, '`'), (0x08, 0xFF08), (0x09, 0xFF09), (0x0D, 0xFF0D), (0x13, 0xFF13), (0x91, 0xFF14), (0x1B, 0xFF1B),
            (0x24, 0xFF50), (0x25, 0xFF51), (0x26, 0xFF52), (0x27, 0xFF53), (0x28, 0xFF54), (0x21, 0xFF55), (0x22, 0xFF56), (0x23, 0xFF57), (0x2C, 0xFF61), (0x2D, 0xFF63), (0x2E, 0xFFFF), (0x6A, 0xFFAA), (0x6B, 0xFFAB), (0x6D, 0xFFAD), (0x6F, 0xFFAF), (0x6E, Point), (0x5D, 0xFF67), (0xE2, '<'),
            (0xA6, 0x1008FF26), (0xA7, 0x1008FF27), (0xA8, 0x1008FF29), (0xA9, 0x1008FF28), (0xAA, 0x1008FF1B), (0xAB, 0x1008FF30), (0xAC, 0x1008FF18), (0xAD, 0x1008FF12), (0xAE, 0x1008FF11), (0xAF, 0x1008FF13), (0xB0, 0x1008FF17),
            (0xB1, 0x1008FF16), (0xB2, 0x1008FF15), (0xB3, 0x1008FF14), (0xB4, 0x1008FF19), (0xB5, 0x1008FF32)]);

    private static Dictionary<int, uint> Told(string letters, (int Key, uint Place)[] others)
    {
        Dictionary<int, uint> told = others.ToDictionary(each => each.Key, each => each.Place);
        foreach (string each in letters.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            told[each[0]] = uint.Parse(each.AsSpan(1).TrimStart(':'), System.Globalization.CultureInfo.InvariantCulture);
        }
        return told;
    }

    /// <summary>The decimal key of the keypad, which some keyboards have a comma on.</summary>
    public const uint Point = 0xFFAE, Comma = 0xFFAC;

    /// <summary>Whether a key is only there while Num Lock is on.</summary>
    public static bool IsOfNumLock(int key) => key is (>= NumberPad0 and <= NumberPad9) or Decimal;

    /// <summary>Where a key is on a Mac whose layout types what <paramref name="typed"/> says at a place, by itself or with Shift: the one labeled with its letter, figure or sign.</summary>
    public static uint? OnMac(int key, Func<uint, bool, char> typed) => OnLayout(typed).Where(each => each.Key == key).Select(each => (uint?)each.Place).FirstOrDefault();

    /// <summary>The key at one of a Mac's places; 0 for none.</summary>
    public static int KeyAtMacs(uint place, Func<uint, bool, char> typed) => OnLayout(typed).FirstOrDefault(each => each.Place == place).Key;

    /// <summary>Each place with the key the layout has there; one that types neither a Latin letter, a figure nor a sign of Windows' own keys there has the one a US keyboard has, where that is nowhere else.</summary>
    private static List<(uint Place, int Key)> OnLayout(Func<uint, bool, char> typed)
    {
        List<(uint Place, int Key)> labeled = [.. Mac.Where(each => IsLabeled(each.Key)).Select(each => (each.Value, LabelOf(typed(each.Value, false), typed(each.Value, true)))).Where(each => each.Item2 != 0).DistinctBy(each => each.Item2)];
        // A layout of another script has no Latin letters: its keys are Windows' by where they are.
        if (!labeled.Exists(each => each.Key == 'A'))
        {
            labeled.Clear();
        }
        HashSet<int> keys = [.. labeled.Select(each => each.Key)];
        HashSet<uint> places = [.. labeled.Select(each => each.Place)];
        return [.. labeled, .. Mac.Where(each => !keys.Contains(each.Key) && !places.Contains(each.Value)).Select(each => (each.Value, each.Key))];
    }

    private static bool IsLabeled(int key) => key is (>= '0' and <= 'Z') or >= 0xBA;

    /// <summary>The key that types one or the other; a figure typed with Shift, as on a French keyboard, comes before the sign typed without.</summary>
    private static int LabelOf(char plain, char shifted) =>
        char.IsAsciiLetter(plain) ? char.ToUpperInvariant(plain) : char.IsAsciiDigit(plain) ? plain : char.IsAsciiDigit(shifted) ? shifted : plain == 0 ? 0 : plain == '+' ? Plus : Signs.FirstOrDefault(each => each.Key is >= 0xBA and <= 0xDE && each.Value == plain).Key;

    public static uint? OnX(int key)
    {
        const uint FirstF = 0xFFBE, FirstOfPad = 0xFFB0;
        return key is >= 'A' and <= 'Z' ? (uint)(key - 'A' + 'a') : key is >= '0' and <= '9' ? (uint)key : key is >= F1 and <= F24 ? FirstF + (uint)(key - F1) : key is >= NumberPad0 and <= NumberPad9 ? FirstOfPad + (uint)(key - NumberPad0) : Signs.TryGetValue(key, out uint sign) ? sign : null;
    }
}
