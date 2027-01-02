using System.ComponentModel;
using System.ComponentModel.Design;
using System.Drawing;
using System.Windows.Forms;
using Passenger.Core;

namespace Passenger.WinFormsDesigner;

/// <summary>How Windows Forms draws a form's components (<see cref="ElementLook"/>), for whoever can't see the picture: what
/// their holders cut off of them, and their words with the room they ask for.</summary>
internal static class Looks
{
    /// <summary>How little more than its room a text may ask before it is said: Windows measures a pixel or two wide.</summary>
    private const int Least = 2;

    /// <summary>The boxes with the look of each component drawn, the root's too.</summary>
    public static List<DesignedBox> Told(List<DesignedBox> boxes, IDesignerHost host, Control root, Point origin) =>
        [.. boxes.Select(box => box is { Width: > 0, Height: > 0, Stopped: null } && Components.Find(host, root, box.Field) is { } component ? box with { Look = Of(component, box, root, origin) } : box)];

    private static ElementLook Of(IComponent component, DesignedBox box, Control root, Point origin)
    {
        LookBox whole = new(box.X, box.Y, box.Width, box.Height);
        switch (component)
        {
            case Control control:
                (LookBox? seen, LookBox? inView) = LookRoom.Of(whole, Around(control, root, origin));
                return new ElementLook
                {
                    Seen = seen,
                    InView = inView,
                    Words = WordsOf(control, whole) is { } words ? [words] : null,
                    Disabled = control.Enabled ? null : true,
                    // One that holds others is laid under them on purpose.
                    Used = control != root && control.Controls.Count == 0 && control is not (Panel or GroupBox or PictureBox or Splitter) ? true : null,
                };
            case ToolStripItem { Text.Length: > 0, DisplayStyle: ToolStripItemDisplayStyle.Text or ToolStripItemDisplayStyle.ImageAndText } item:
                return new ElementLook { Words = [new LookWords(item.Text!, whole, Pixels(item.Font)) { Bold = item.Font.Bold ? true : null }], Disabled = item.Enabled ? null : true };
            default:
                return new ElementLook();
        }
    }

    /// <summary>What a control lies in, from the nearest out to the form: each holder's client area clips what it holds.</summary>
    private static IEnumerable<LookHolder> Around(Control control, Control root, Point origin)
    {
        for (Control? holder = control == root ? null : control.Parent; holder is not null; holder = holder == root ? null : holder.Parent)
        {
            Rectangle at = Components.Framed(holder.RectangleToScreen(holder.ClientRectangle), origin);
            bool scrolls = holder is ScrollableControl { AutoScroll: true };
            yield return new LookHolder(new LookBox(at.X, at.Y, at.Width, at.Height), Clips: true, scrolls, scrolls);
        }
    }

    /// <summary>The words a control draws of its own Text, in the part of it they stand in; null for one that draws none.</summary>
    private static LookWords? WordsOf(Control control, LookBox box)
    {
        if (string.IsNullOrWhiteSpace(control.Text))
        {
            return null;
        }
        Size asks;
        LookBox part;
        switch (control)
        {
            case Label { AutoSize: true }:
                return Said(box);
            case Label:
                part = box;
                break;
            case CheckBox { Appearance: Appearance.Normal } or RadioButton { Appearance: Appearance.Normal }:
                // Its mark beside its words, on whichever side.
                part = new LookBox(box.X + 16, box.Y, Math.Max(0, box.Width - 16), box.Height);
                break;
            case ButtonBase:
                part = Within(box, 3);
                break;
            case GroupBox:
                return Said(new LookBox(box.X + 8, box.Y, Math.Max(0, box.Width - 16), Math.Min(box.Height, control.Font.Height)));
            case TextBoxBase { Multiline: false } typed:
                return Said(Within(box, 3)) with { Text = typed is TextBox { UseSystemPasswordChar: true } or TextBox { PasswordChar: not '\0' } ? new string('•', typed.TextLength) : typed.Text };
            case TextBoxBase or ComboBox or DateTimePicker:
                return Said(Within(box, 3));
            default:
                return null;
        }
        asks = TextRenderer.MeasureText(control.Text, control.Font, new Size(Math.Max(1, (int)part.Width), int.MaxValue), TextFormatFlags.WordBreak);
        return Said(part) with { AsksWidth = asks.Width > part.Width + Least ? asks.Width : null, AsksHeight = asks.Height > part.Height + Least ? asks.Height : null };

        LookWords Said(LookBox at) => new(control.Text, at, Pixels(control.Font)) { Bold = control.Font.Bold ? true : null };
    }

    private static LookBox Within(LookBox box, double inset) => new(box.X + inset, box.Y + inset, Math.Max(0, box.Width - (2 * inset)), Math.Max(0, box.Height - (2 * inset)));

    /// <summary>A font's height in the form's units, 96 to an inch.</summary>
    private static double Pixels(Font font) => font.SizeInPoints * 96 / 72;
}
