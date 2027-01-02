namespace Passenger.Win32;

/// <summary>A size of paper: Windows' number for it (DMPAPER_), what a person calls it, and how wide and high it is, in tenths of a millimeter.</summary>
internal sealed record Paper(int Kind, string Name, int Width, int Height)
{
    public const int Letter = 1, A4 = 9;

    /// <summary>The first number for one Windows has no name for (DMPAPER_USER).</summary>
    public const int FirstOwn = 256;

    /// <summary>What the system's queue calls it; null for a printer that is none of its.</summary>
    public string? Media { get; init; }

    /// <summary>What a printer leaves white at each side, in the same tenths.</summary>
    public Rect Edges { get; init; }

    private static Paper Envelope(int kind, string name, int width, int height) => new(kind, BoxWords.With(BoxWords.Envelope, name), width, height);

    /// <summary>The sizes Windows' own printer for PDFs has that somebody prints on, by their numbers there.</summary>
    public static IReadOnlyList<Paper> Known { get; } =
    [
        new(Letter, "Letter", 2159, 2794), new(3, "Tabloid", 2794, 4318), new(5, "Legal", 2159, 3556), new(6, "Statement", 1397, 2159), new(7, "Executive", 1842, 2667), new(8, "A3", 2970, 4200), new(A4, "A4", 2100, 2970),
        new(11, "A5", 1480, 2100), new(12, "B4 (JIS)", 2570, 3640), new(13, "B5 (JIS)", 1820, 2570), Envelope(19, "#9", 984, 2254), Envelope(20, "#10", 1048, 2413), new(24, "C", 4318, 5588), new(25, "D", 5588, 8636),
        new(26, "E", 8636, 11176), Envelope(27, "DL", 1100, 2200), Envelope(28, "C5", 1620, 2290), Envelope(30, "C4", 2290, 3240), Envelope(34, "B5", 1760, 2500), Envelope(37, "Monarch", 984, 1905), new(43, "Postcard (JIS)", 1000, 1480),
        new(66, "A2", 4200, 5940), new(70, "A6", 1050, 1480), new(169, "A0", 8410, 11890), new(170, "A1", 5940, 8410), new(172, "4 × 6″", 1016, 1524), new(173, "5 × 7″", 1270, 1778), new(174, "8 × 10″", 2032, 2540),
    ];

    /// <summary>The size a system's queue names by its measures: one of Windows' where it is as large to a millimeter, else one of its own.</summary>
    public static Paper Of(string media, string name, int width, int height, Rect edges, int own)
    {
        const int Near = 10;
        Paper found = Known.FirstOrDefault(paper => Math.Abs(paper.Width - width) <= Near && Math.Abs(paper.Height - height) <= Near) ?? new Paper(FirstOwn + own, name, width, height);
        return found with { Media = media, Edges = edges };
    }
}
