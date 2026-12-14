using System.Globalization;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.FormStandIns;

/// <summary>The face a font's text names, as Windows Forms' font converter writes it ("Segoe UI, 9pt, style=Bold, Italic"),
/// as Windows measured it at its size in pixels at 96 DPI; none for a face, size or unit not measured.</summary>
internal static class Faces
{
    public static FaceFacts? Of(string? font)
    {
        string[] parts = font?.Split(',', StringSplitOptions.TrimEntries) ?? [];
        if (parts.Length < 2 || Pixels(parts[1]) is not { } pixels)
        {
            return null;
        }
        string[] styles = [.. parts.Skip(2).Select(p => p.StartsWith("style=", StringComparison.Ordinal) ? p["style=".Length..] : p)];
        bool bold = styles.Contains("Bold", StringComparer.Ordinal);
        bool italic = styles.Contains("Italic", StringComparer.Ordinal);
        string style = bold && italic ? "Bold, Italic" : bold ? "Bold" : italic ? "Italic" : "Regular";
        return FormText.Face(CarriedFacts.Text, parts[0], pixels, style);
    }

    /// <summary>A size in whole pixels at 96 DPI, as GDI makes a font of it: points by 96 / 72, rounded up.</summary>
    private static int? Pixels(string size)
    {
        (string number, double scale) = size.EndsWith("pt", StringComparison.Ordinal) ? (size[..^2], 96.0 / 72) : size.EndsWith("px", StringComparison.Ordinal) ? (size[..^2], 1.0) : (string.Empty, 0);
        return double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double given) && scale > 0
            ? (int)Math.Ceiling(Math.Round(given * scale, 6)) : null;
    }
}
