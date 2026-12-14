// Ported from dotnet/winforms (MIT), release/10.0:
// src/System.Windows.Forms/System/Windows/Forms/Controls/Labels/Label.cs (GetPreferredSizeCore, GetBordersAndPadding) and
// src/System.Windows.Forms/System/Windows/Forms/Control.cs (GetPreferredSize, ApplyBoundsConstraints),
// src/System.Windows.Forms/System/Windows/Forms/Controls/Buttons/ButtonBase.cs (GetPreferredSizeCore) and
// src/System.Windows.Forms/System/Windows/Forms/Controls/Buttons/ButtonInternal/ButtonBaseAdapter.LayoutOptions.cs
// (GetPreferredSizeCore, Compose and its compositions), with the check box's and radio button's standard adapters' options,
// src/System.Windows.Forms/System/Windows/Forms/Controls/TextBox/TextBoxBase.cs (PreferredHeight, SetBoundsCore),
// src/System.Windows.Forms/System/Windows/Forms/Controls/UpDown/UpDownBase.cs (PreferredHeight, ApplyBoundsConstraints) and
// src/System.Windows.Forms/System/Windows/Forms/Controls/ComboBox/ComboBox.cs (DefaultSimpleStyleHeight).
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

    /// <summary>A check box's or a radio button's of the standard look with no picture: its check (the theme's glyph, its
    /// padding, a check box's one pixel and a radio button's none, and a pixel more across) beside its text or over it as its
    /// CheckAlign places it, its text measured with TextRenderer's padding and inset two pixels each side, its padding round
    /// them, held within its least and most sizes.</summary>
    public static (int Width, int Height) Checkable(TextFacts facts, FaceFacts face, string text, bool mnemonic, int glyph, int checkPadding, string checkAlign,
        (int Left, int Top, int Right, int Bottom) padding, (int Width, int Height) least, (int Width, int Height) most)
    {
        const int Inset = 2;
        int check = glyph + checkPadding;
        (int Width, int Height) checkSize = (check + 1, check);
        string[] lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
        (int Width, int Height) textSize = text.Length == 0 ? (0, 0)
            : (lines.Max(l => FormText.Width(facts, face, l, padded: true, prefixes: mnemonic)) + (2 * Inset), (lines.Length * FormText.Height(face)) + (2 * Inset));
        // A check centred across stands within the text's width; one but over or under the text, within its height.
        bool acrossTogether = checkAlign is "MiddleCenter" or "TopCenter" or "BottomCenter";
        bool downTogether = checkAlign is not ("TopCenter" or "BottomCenter");
        (int Width, int Height) wanted = (acrossTogether ? Math.Max(checkSize.Width, textSize.Width) : checkSize.Width + textSize.Width,
            downTogether ? Math.Max(checkSize.Height, textSize.Height) : checkSize.Height + textSize.Height);
        wanted = (Math.Max(wanted.Width + padding.Left + padding.Right, least.Width), Math.Max(wanted.Height + padding.Top + padding.Bottom, least.Height));
        return Constrained(wanted, least, most);
    }

    /// <summary>A single-line AutoSize text box's height, which it keeps whatever its code sets: its font's height and, with a
    /// border, four of the system's border widths and three pixels more.</summary>
    public static int TextBoxHeight(int fontHeight, string border, int borderSize) => fontHeight + (border == "None" ? 0 : (borderSize * 4) + 3);

    /// <summary>An up-down box's height, which it keeps whatever its code sets: its font's height and three pixels, and with
    /// a border four of the system's border widths more.</summary>
    public static int UpDownHeight(int fontHeight, string border, int borderSize) => fontHeight + 3 + (border == "None" ? 0 : borderSize * 4);

    /// <summary>A simple combo box's height where its code sets none.</summary>
    public const int SimpleComboHeight = 150;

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
