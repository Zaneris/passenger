using System.Globalization;

namespace Passenger.Win32;

/// <summary>What Windows measures of one of its faces in a style: its design's sizes, its heights at each size in pixels, its
/// characters' widths in its design's units, and in whole pixels at the sizes forms are written in, and those of the spaces no letters' face has.</summary>
internal sealed class Metrics
{
    private const int Least = 8;

    private const char First = ' ';

    /// <summary>The spaces measured beside the characters, in the order they are told.</summary>
    private const string Spaces = "\u2000\u2001\u2002\u2003\u2004\u2005\u2006\u2007\u2008\u2009\u200A\u202F\u205F\u3000";

    private static readonly Lazy<Dictionary<string, Lazy<Metrics>>> Told = new(Read);

    private readonly int[][] heights;
    private readonly int[] widths;
    private readonly int[][] advances;
    private readonly int[] spaces;

    private Metrics(string line)
    {
        string[] told = line.Split('|');
        int[] design = Numbers(told[0]);
        Design = new DesignMetrics(design[0], design[1], design[2], design[3]);
        heights = [.. told[1].Split(' ').Select(Numbers)];
        widths = Numbers(told[2]);
        advances = [.. told[3].Split(' ').Select(Numbers)];
        spaces = told.Length > 4 ? Numbers(told[4]) : [];

        static int[] Numbers(string words) => [.. words.Split(',').Select(word => int.Parse(word, CultureInfo.InvariantCulture))];
    }

    public DesignMetrics Design { get; }

    /// <summary>A face's own, or null for one Windows was not asked of.</summary>
    public static Metrics? Of(string face, bool bold, bool italic) => Told.Value.GetValueOrDefault(KeyOf(face, (bold ? 1 : 0) + (italic ? 2 : 0)))?.Value;

    private static string KeyOf(string face, int style) => string.Create(CultureInfo.InvariantCulture, $"{face.ToUpperInvariant()}|{style}");

    /// <summary>Each line a face and its style, then what was measured of it.</summary>
    private static Dictionary<string, Lazy<Metrics>> Read()
    {
        Dictionary<string, Lazy<Metrics>> read = new(StringComparer.Ordinal);
        using StreamReader lines = new(Carried.Open("Metrics.txt.gz"));
        while (lines.ReadLine() is { } line)
        {
            int name = line.IndexOf('|', StringComparison.Ordinal);
            int style = line.IndexOf('|', name + 1);
            read[KeyOf(line[..name], line[name + 1] - '0')] = new Lazy<Metrics>(() => new Metrics(line[(style + 1)..]));
        }
        return read;
    }

    /// <summary>Its ascent, descent, internal leading, external leading and average width at a size in pixels; null for a size not
    /// measured.</summary>
    public int[]? At(int pixels) => pixels >= Least && pixels - Least < heights.Length ? heights[pixels - Least] : null;

    /// <summary>A character's width in its design's units; null for one not measured.</summary>
    public int? WidthOf(char character) => character >= First && character - First < widths.Length ? widths[character - First]
        : Spaces.IndexOf(character, StringComparison.Ordinal) is >= 0 and int at && at < spaces.Length ? spaces[at] : null;

    /// <summary>A character's advance in whole pixels; its design's width scaled where the size was not measured.</summary>
    public int? Advance(char character, int pixels)
    {
        if (pixels >= Least && pixels - Least < advances.Length && character >= First && character - First < advances[pixels - Least].Length)
        {
            return advances[pixels - Least][character - First];
        }
        return WidthOf(character) is int width ? (int)MathF.Round(width * pixels / (float)Design.Em, MidpointRounding.AwayFromZero) : null;
    }
}
