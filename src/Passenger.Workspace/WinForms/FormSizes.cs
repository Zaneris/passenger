// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Controls/Labels/Label.cs (GetPreferredSizeCore, GetBordersAndPadding) and
// src/System.Windows.Forms/System/Windows/Forms/Control.cs (GetPreferredSize, ApplyBoundsConstraints).
using Passenger.Core;

namespace Passenger.Workspace.WinForms;

/// <summary>The size an AutoSize control takes for what it shows, as Windows Forms works it out (its GetPreferredSize), its
/// text measured as TextRenderer measures it (<see cref="FormText"/>); none where that is not known exactly here.</summary>
public static class FormSizes
{
    /// <summary>A label's or a link label's: its text's lines measured with TextRenderer's padding (none: a line's height and
    /// no width), its padding and border round them, held within its least and most sizes; none where its most width would
    /// wrap its words.</summary>
    public static (int Width, int Height)? Label(TextFacts facts, FaceFacts face, string text, bool mnemonic, (int Left, int Top, int Right, int Bottom) padding,
        string border, (int Width, int Height) least, (int Width, int Height) most)
    {
        // A single border is the window's own (WS_BORDER), a sunken one drawn inside it (SS_SUNKEN): each two pixels each way.
        (int Width, int Height) bordered = border is "FixedSingle" or "Fixed3D" ? (2, 2) : (0, 0);
        string[] lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        (int Width, int Height) measured = text.Length == 0 ? (0, FormText.Height(face))
            : (lines.Max(l => FormText.Width(facts, face, l, padded: true, prefixes: mnemonic)), lines.Length * FormText.Height(face));
        (int Width, int Height) wanted = (measured.Width + padding.Left + padding.Right + bordered.Width, measured.Height + padding.Top + padding.Bottom + bordered.Height);
        return most.Width > 0 && wanted.Width > most.Width ? null : Constrained(wanted, least, most);
    }

    /// <summary>A size held within a control's least and most sizes, a most of 0 none.</summary>
    public static (int Width, int Height) Constrained((int Width, int Height) size, (int Width, int Height) least, (int Width, int Height) most)
    {
        if (least == (0, 0) && most == (0, 0))
        {
            return size;
        }
        int width = Math.Min(size.Width, most.Width == 0 ? int.MaxValue : most.Width);
        int height = Math.Min(size.Height, most.Height == 0 ? int.MaxValue : most.Height);
        return (Math.Max(width, least.Width), Math.Max(height, least.Height));
    }
}
