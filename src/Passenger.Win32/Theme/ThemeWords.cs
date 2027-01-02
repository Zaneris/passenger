namespace Passenger.Win32;

/// <summary>What the theme says of words: how a dialog writes its instruction, its text and its links (TEXTSTYLE), and the fonts of the few other parts that have one.</summary>
/// <param name="Pixels">How high the letters' em is.</param>
/// <param name="Color">None where the part's own facts say it.</param>
internal readonly record struct ThemeWords(int Pixels, bool IsBold = false, bool IsUnderlined = false, uint? Color = null)
{
    public const string Styles = "TEXTSTYLE";

    private const uint Blue = 0xFF003399, Link = 0xFF0066CC, LinkUnder = 0xFF3399FF, LinkOff = 0xFF7E859C, Black = 0xFF000000;
    private const int Title = 16, Text = 12;

    /// <summary>A part's, by its class, its number and its state; none where the theme has no font for it.</summary>
    public static ThemeWords? Of(string classes, int part, int state) => (classes, part) switch
    {
        (Styles, 1) => new(Title, Color: Blue),
        (Styles, 2) => new(Text, Color: Blue),
        (Styles, 3) => new(Text, IsBold: true, Color: Black),
        (Styles, 4 or 5 or 7 or 8) => new(Text, Color: Black),
        (Styles, 6) => state switch { 2 or 3 => new(Text, IsUnderlined: true, Color: LinkUnder), 4 => new(Text, Color: LinkOff), _ => new(Text, Color: Link) },
        (Styles, 9) => new(Text, Color: state == 2 ? LinkOff : Link),
        ("EXPLORERBAR", 1 or 5 or 8 or 9 or 12) or ("REBAR", _) or ("TOOLTIP", 1 or 3) => new(Text),
        ("TOOLTIP", 2) => new(Text, IsBold: true),
        ("TOOLTIP", 4) => new(Title),
        _ => null,
    };

    /// <summary>Whether a dialog's words have such a part, 0 standing for all of them.</summary>
    public static bool HasStyle(string classes, int part) => classes == Styles && part is >= 0 and <= 9;
}
