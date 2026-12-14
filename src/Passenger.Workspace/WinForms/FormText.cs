using System.Runtime.CompilerServices;
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>Text as Windows Forms' TextRenderer measures it at 96 DPI, from what Windows measured of a face and is carried
/// (<see cref="TextFacts"/>): each character's advance and the kerning TextRenderer applies between two, a mnemonic's
/// ampersand left out where prefixes are read, the padding TextRenderer adds unless told none, a line's height the face's.</summary>
public static class FormText
{
    /// <summary>Each face's kerning by its pair of characters, read once.</summary>
    private static readonly ConditionalWeakTable<FaceFacts, Dictionary<(char, char), int>> Kernings = [];

    /// <summary>A face as measured at a size in pixels and a style (Regular, Bold, Italic, "Bold, Italic"); null for a face
    /// or size not measured.</summary>
    public static FaceFacts? Face(TextFacts facts, string face, int pixels, string style) =>
        facts.Faces.FirstOrDefault(f => f.Face == face && f.Pixels == pixels && f.Style == style);

    /// <summary>One line's width as TextRenderer measures it: with no padding (TextFormatFlags.NoPadding), or with the
    /// padding it adds by default (<paramref name="padded"/>); a mnemonic's ampersand left out unless
    /// <paramref name="prefixes"/> is false (TextFormatFlags.NoPrefix).</summary>
    public static int Width(TextFacts facts, FaceFacts face, string text, bool padded = false, bool prefixes = true)
    {
        string shown = prefixes ? Unprefixed(text) : text;
        Dictionary<(char, char), int> kerning = Kernings.GetValue(face, f => f.Kerning.ToDictionary(k => ((char)k[0], (char)k[1]), k => k[2]));
        int width = 0;
        for (int i = 0; i < shown.Length; i++)
        {
            width += Advance(facts, face, shown[i]) + (i > 0 ? kerning.GetValueOrDefault((shown[i - 1], shown[i])) : 0);
        }
        return padded && shown.Length > 0 ? width + Padding(face) : width;
    }

    /// <summary>A font's height as Windows Forms reads it (Font.Height, a control's FontHeight): its family's line spacing at
    /// its em's size in pixels, unrounded (10 points is 13.33), rounded up; none for a family not measured.</summary>
    public static int? FontHeight(TextFacts facts, string face, string style, double emPixels) =>
        facts.Families.FirstOrDefault(f => f.Face == face && f.Style == style) is { } family
            ? (int)Math.Ceiling((float)emPixels * family.LineSpacing / family.EmHeight) : null;

    /// <summary>One line's height: the face's.</summary>
    public static int Height(FaceFacts face) => face.Height;

    /// <summary>What TextRenderer adds to a line's width by default, the same for every text of a face, as its samples show.</summary>
    public static int Padding(FaceFacts face) => face.Samples.FirstOrDefault(s => s.Text.Length > 0) is { } sample ? sample.Width - sample.Unpadded : 0;

    /// <summary>A character's advance; the face's average for one beyond the ranges measured.</summary>
    private static int Advance(TextFacts facts, FaceFacts face, char character)
    {
        int at = 0;
        foreach (int[] range in facts.Ranges)
        {
            if (character >= range[0] && character <= range[1])
            {
                return face.Advances[at + character - range[0]];
            }
            at += range[1] - range[0] + 1;
        }
        return face.AverageWidth;
    }

    /// <summary>Text as a mnemonic prefix leaves it drawn: each ampersand before a character left out, a doubled one drawn once.</summary>
    private static string Unprefixed(string text)
    {
        if (!text.Contains('&', StringComparison.Ordinal))
        {
            return text;
        }
        System.Text.StringBuilder shown = new(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '&' && i + 1 < text.Length)
            {
                i++;
            }
            shown.Append(text[i]);
        }
        return shown.ToString();
    }
}
