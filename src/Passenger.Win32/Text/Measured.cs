using System.Text.Json;

namespace Passenger.Win32;

/// <summary>What Windows measured of a face at a size in pixels and a style.</summary>
internal sealed record Measured(string Face, int Pixels, string Style)
{
    public int Height { get; init; }
    public int Ascent { get; init; }
    public int Descent { get; init; }
    public int InternalLeading { get; init; }
    public int ExternalLeading { get; init; }
    public int AverageWidth { get; init; }

    /// <summary>The height Windows gives a combo box of the face that is typed in, and one only chosen from.</summary>
    public int ComboHeight { get; init; }

    public int ComboListHeight { get; init; }

    /// <summary>Each character's advance, in the order of the ranges carried (<see cref="MeasuredText.Ranges"/>).</summary>
    public int[] Advances { get; init; } = [];

    /// <summary>The pairs drawn closer or further apart: the first character, the second, by how many pixels.</summary>
    public int[][] Kerning { get; init; } = [];
}

/// <summary>Windows' own measurements of the faces its controls are drawn in, carried as data.</summary>
internal sealed record MeasuredText
{
    /// <summary>The characters measured, each range its first and its last.</summary>
    public int[][] Ranges { get; init; } = [];

    public Measured[] Faces { get; init; } = [];

    public static MeasuredText Carried { get; } = Read();

    private static MeasuredText Read()
    {
        using Stream json = Win32.Carried.Open("Faces.json.gz");
        return JsonSerializer.Deserialize<MeasuredText>(json, JsonSerializerOptions.Web)!;
    }

    /// <summary>A character's place among the advances; -1 for one not measured.</summary>
    public int PlaceOf(char character)
    {
        int at = 0;
        foreach (int[] range in Ranges)
        {
            if (character >= range[0] && character <= range[1])
            {
                return at + character - range[0];
            }
            at += range[1] - range[0] + 1;
        }
        return -1;
    }
}
