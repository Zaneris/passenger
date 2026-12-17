using System.Globalization;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>A font as its text names it, as Windows Forms' font converter writes it ("Segoe UI, 9pt, style=Bold, Italic"):
/// its family, its style as the faces are measured in, its em's size in pixels at 96 DPI, and the face GDI makes of it.</summary>
internal sealed record Faces(string Family, string Style, double EmPixels)
{
    /// <summary>The face as Windows measured it at the whole pixels GDI makes of the em (rounded up: 10 points is 14
    /// pixels); none for a face or size not measured.</summary>
    public FaceFacts? Face => FormText.Face(CarriedFacts.Text, Family, (int)Math.Ceiling(Math.Round(EmPixels, 6)), Style);

    /// <summary>The face a control Windows draws itself is given (its font's handle), at the em's pixels rounded to the nearest
    /// (10 points is 13 pixels); none for a face or size not measured.</summary>
    public FaceFacts? Handled => FormText.Face(CarriedFacts.Text, Family, (int)Math.Round(EmPixels, MidpointRounding.AwayFromZero), Style);

    /// <summary>Its height as Windows Forms reads it (<see cref="FormText.FontHeight"/>); none for a family not measured.</summary>
    public int? Height => FormText.FontHeight(CarriedFacts.Text, Family, Style, EmPixels);

    /// <summary>A font's text read; none for one of a unit not in points or pixels.</summary>
    public static Faces? Of(string? font)
    {
        string[] parts = font?.Split(',', StringSplitOptions.TrimEntries) ?? [];
        if (parts.Length < 2 || Pixels(parts[1]) is not { } pixels)
        {
            return null;
        }
        string[] styles = [.. parts.Skip(2).Select(p => p.StartsWith("style=", StringComparison.Ordinal) ? p["style=".Length..] : p)];
        bool bold = styles.Contains("Bold", StringComparer.Ordinal);
        bool italic = styles.Contains("Italic", StringComparer.Ordinal);
        return new Faces(parts[0], bold && italic ? "Bold, Italic" : bold ? "Bold" : italic ? "Italic" : "Regular", pixels);
    }

    /// <summary>A size in pixels at 96 DPI: points by 96 / 72.</summary>
    private static double? Pixels(string size)
    {
        (string number, double scale) = size.EndsWith("pt", StringComparison.Ordinal) ? (size[..^2], 96.0 / 72) : size.EndsWith("px", StringComparison.Ordinal) ? (size[..^2], 1.0) : (string.Empty, 0);
        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double given) && scale > 0 ? given * scale : null;
    }
}
