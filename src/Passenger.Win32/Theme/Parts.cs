using System.Globalization;

namespace Passenger.Win32;

/// <summary>A part of Windows 11's theme as Windows answers for it: its size and its least, its content's room at each side, its
/// text's color, the margins it is stretched and filled within, and whether what is behind it shows.</summary>
internal sealed record PartFacts(Size Size, Size Least, Rect Room, uint TextColor, Rect Sizing, Rect Content, bool ShowsBehind)
{
    private static readonly Dictionary<(string Class, int Part, int State), PartFacts> Told = Read();

    private static readonly HashSet<string> Classes = [.. Told.Keys.Select(key => key.Class)];

    /// <summary>The class of the theme a name comes to: its own, or for a look the theme lacks (Other::Button), its control's.</summary>
    public static string? ClassOf(string name)
    {
        name = name.Trim().ToUpperInvariant();
        return Classes.Contains(name) || name == ThemeWords.Styles ? name : name.Split("::")[^1] is var plain && Classes.Contains(plain) ? plain : null;
    }

    /// <summary>What Windows says of a part in a state, or in its first where that one is no different.</summary>
    public static PartFacts? Of(string windowClass, int part, int state) => Told.GetValueOrDefault((windowClass, part, state)) ?? Told.GetValueOrDefault((windowClass, part, 1));

    /// <summary>Each line a class, a part and a state, then what Windows says of it (tools/win32-facts.py).</summary>
    private static Dictionary<(string, int, int), PartFacts> Read()
    {
        const int Color = 11;
        Dictionary<(string, int, int), PartFacts> read = [];
        using StreamReader lines = new(typeof(PartFacts).Assembly.GetManifestResourceStream("Parts.txt")!);
        while (lines.ReadLine() is { } line)
        {
            string[] words = line.Split(' ');
            int[] n = [.. words.Select((word, at) => at is 0 or Color ? 0 : int.Parse(word, CultureInfo.InvariantCulture))];
            uint color = uint.Parse(words[Color], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            read[(words[0], n[1], n[2])] = new PartFacts(new Size(n[3], n[4]), new Size(n[5], n[6]), new Rect(n[7], n[8], n[9], n[10]), color, new Rect(n[12], n[13], n[14], n[15]), new Rect(n[16], n[17], n[18], n[19]), n[20] != 0);
        }
        return read;
    }
}
