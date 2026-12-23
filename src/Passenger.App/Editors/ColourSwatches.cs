using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.App.Editors;

/// <summary>A colour a file writes or names, where its swatch stands: the stretch of the file that writes or names it, the
/// colour, and how a colour chosen for it is written: a C# or XAML colour's use (<see cref="ColourUse"/>), written as it
/// was written, or, with none, the stretch itself in the form the file's web server writes a colour in; whether the use is
/// written in this file.</summary>
public sealed record ColourAt(TextRange Range, Argb Colour, ColourUse? Use, bool WrittenHere)
{
    /// <summary>As it stands once the text before it moved it by <paramref name="shift"/>, its use's place in this file with it.</summary>
    public ColourAt Moved(int shift) => shift == 0 ? this : this with
    {
        Range = new TextRange(Range.Start + shift, Range.Length),
        Use = Use is { WriteRange: { } written } use && WrittenHere
            ? use with { Offset = use.Offset + shift, WriteRange = new TextRange(written.Start + shift, written.Length) }
            : Use is { } other ? other with { Offset = other.Offset + shift } : null,
    };
}

/// <summary>Each colour of a file as a swatch before the text writing it (<see cref="Passenger.Editor.InlayHintKind.Swatch"/>), its
/// <see cref="ColourAt"/> its data, which a click on it opens the colour picker for.</summary>
public static class ColourSwatches
{
    /// <summary>The swatches of the colours C# or XAML writes or names in a text, a file's path naming the file their uses
    /// write in when it is this one.</summary>
    public static IReadOnlyList<InlayHint> Of(TextSnapshot text, IReadOnlyList<ColourUse> colours, string? path = null) =>
        [.. colours.Where(c => c.Offset <= text.Length).Select(c => Swatch(new ColourAt(Shown(text, c, path), c.Colour, c, WrittenHere(c, path))))];

    /// <summary>The swatches of the colours a web server found in its document's text.</summary>
    public static IReadOnlyList<InlayHint> Of(LspDocument lsp, IReadOnlyList<ColorInformation> colours)
    {
        TextSnapshot text = lsp.Text.Snapshot;
        return [.. colours.Select(c => (Start: Math.Min(lsp.OffsetOf(c.Range.Start), text.Length), End: Math.Min(lsp.OffsetOf(c.Range.End), text.Length), c.Color))
            .Where(c => c.End >= c.Start)
            .Select(c => Swatch(new ColourAt(TextRange.FromBounds(c.Start, c.End), new Argb(Byte(c.Color.Alpha), Byte(c.Color.Red), Byte(c.Color.Green), Byte(c.Color.Blue)), null, true)))];
    }

    /// <summary>The colour a file writes at a place, where the caret stands in or at the end of the stretch writing it; null
    /// where none does.</summary>
    public static (InlayHint Swatch, ColourAt Colour)? At(IReadOnlyList<InlayHint> swatches, int offset)
    {
        foreach (InlayHint swatch in swatches)
        {
            if (swatch.Data is ColourAt colour && offset >= swatch.Offset && offset <= swatch.Offset + colour.Range.Length)
            {
                return (swatch, colour.Moved(swatch.Offset - colour.Range.Start));
            }
        }
        return null;
    }

    /// <summary>Of the forms a web server writes a colour in, the one a colour written as <paramref name="written"/> was
    /// written in: #hex for #hex or a name, else the function it calls (rgb(), hsl(), hwb()); null where it offers none.</summary>
    public static string? InFormOf(string written, IReadOnlyList<ColorPresentation> forms)
    {
        int call = written.IndexOf('(', StringComparison.Ordinal);
        string form = written.StartsWith('#') || call < 0 ? "#" : written[..Math.Min(call, 3)];
        return forms.Select(f => f.Label).FirstOrDefault(label => label.StartsWith(form, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Whether a colour's use is written in the file shown: one naming no file, or this one.</summary>
    private static bool WrittenHere(ColourUse use, string? path) => use.WritePath is null || (path is not null && PathNames.Same(use.WritePath, path));

    /// <summary>A server's colour component, 0 to 1, as a byte.</summary>
    public static byte Byte(double component) => (byte)Math.Clamp(Math.Round(component * 255), 0, 255);

    private static InlayHint Swatch(ColourAt colour) =>
        new(colour.Range.Start, $"#{colour.Colour.A:X2}{colour.Colour.R:X2}{colour.Colour.G:X2}{colour.Colour.B:X2}", Kind: Passenger.Editor.InlayHintKind.Swatch, Data: colour);

    /// <summary>Where a colour's use is written in the text: from its place to the end of what is written for it in this file
    /// (a call, a literal, a value), else the name at its place (a brush's, a resource's key).</summary>
    private static TextRange Shown(TextSnapshot text, ColourUse use, string? path)
    {
        if (use.WriteRange is { } written && WrittenHere(use, path) && written.End >= use.Offset && written.End <= text.Length)
        {
            return TextRange.FromBounds(use.Offset, written.End);
        }
        int end = use.Offset;
        while (end < text.Length && (WordCharacters.IsWord(text[end]) || text[end] is '.' or '-'))
        {
            end++;
        }
        return TextRange.FromBounds(use.Offset, end);
    }
}
