using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Passenger.Core;
using Passenger.Inspector.WinForms;

namespace Passenger.WinFormsDesigner;

/// <summary>The menus open in a design for what is chosen in it, a menu item's own and those it lies in, or a context menu, each
/// laid out and drawn by Windows Forms apart from the form, on a window never shown; and the places its texts are typed in.
/// The next item's is one Windows Forms made room for: an item more is laid out with what the empty place says, drawn blank
/// and taken out again.</summary>
internal static class Menus
{
    /// <summary>The menus open, from the strip outward (none for a component that has none and lies in none), and the places typed in.</summary>
    internal readonly record struct Open(List<DesignMenu>? Menus, DesignField? Next, DesignField? Over);

    /// <param name="typeHere">What the next item's place says while it is empty; null to make no room for one.</param>
    public static Open Opened(object? chosen, Control root, Point origin, string? typeHere)
    {
        List<ToolStripDropDown> open = [];
        if (chosen is ContextMenuStrip context)
        {
            open.Add(context);
        }
        for (ToolStripItem? at = chosen as ToolStripItem; at is not null; at = at.OwnerItem)
        {
            if (at is ToolStripDropDownItem opening)
            {
                open.Insert(0, opening.DropDown);
            }
            if (at.OwnerItem is null && at.Owner is ContextMenuStrip holding)
            {
                open.Insert(0, holding);
            }
        }
        DesignField? next = null;
        DesignField? over = null;
        List<DesignMenu> drawn = [];
        string named = chosen is System.ComponentModel.IComponent component ? Components.NameOf(component, root) : string.Empty;
        foreach (ToolStripDropDown menu in open)
        {
            bool takes = typeHere is not null && (menu == chosen || menu.OwnerItem == chosen);
            (byte[] png, Size size, DesignField? room, DesignField? own) = Drawn(menu, takes ? typeHere : null, chosen as ToolStripItem, named);
            (next, over) = (room ?? next, own ?? over);
            string owner = menu is ContextMenuStrip ? Components.NameOf(menu, root) : menu.OwnerItem is { } item ? Components.NameOf(item, root) : string.Empty;
            drawn.Add(new DesignMenu(owner, size.Width, size.Height, png,
                [.. menu.Items.Cast<ToolStripItem>().Where(i => i.Site is not null && i.Available).Select(i => new DesignMenuItem(Components.NameOf(i, root), Bounds(i.Bounds)))]));
        }
        ToolStrip? strip = chosen as ToolStrip ?? (chosen as ToolStripItem)?.Owner;
        if (strip is not (null or ToolStripDropDown))
        {
            (_, _, DesignField? room, DesignField? own) = Drawn(strip, strip == chosen ? typeHere : null, chosen as ToolStripItem, named);
            Rectangle frame = Components.Framed(strip.RectangleToScreen(strip.ClientRectangle), origin);
            next ??= Moved(room);
            over ??= Moved(own);

            DesignField? Moved(DesignField? field) => field is null ? null : field with { At = field.At with { X = field.At.X + frame.X, Y = field.At.Y + frame.Y } };
        }
        return new Open(drawn.Count == 0 ? null : drawn, next, over);
    }

    /// <summary>A strip or a menu drawn, with room for an item more that says <paramref name="typeHere"/> where that is given, and
    /// the places in it: that item's, and the chosen one's.</summary>
    private static (byte[] Png, Size Size, DesignField? Next, DesignField? Over) Drawn(ToolStrip strip, string? typeHere, ToolStripItem? chosen, string named)
    {
        // Its window, which lays its items out, is made and never shown.
        _ = strip.Handle;
        using ToolStripItem? more = typeHere is null ? null : strip switch
        {
            StatusStrip => new ToolStripStatusLabel(typeHere),
            MenuStrip or ToolStripDropDown => new ToolStripMenuItem(typeHere),
            _ => new ToolStripButton(typeHere),
        };
        if (more is not null)
        {
            strip.Items.Add(more);
        }
        strip.PerformLayout();
        Size size = strip.Size;
        (Rectangle, Rectangle)? room = more is null ? null : (more.Placement == ToolStripItemPlacement.Main ? more.Bounds
            : new Rectangle(Math.Max(0, strip.DisplayRectangle.Right - more.Width), strip.DisplayRectangle.Y, more.Width, strip.DisplayRectangle.Height), TextAt(more));
        using Bitmap picture = new(Math.Max(1, size.Width), Math.Max(1, size.Height), PixelFormat.Format32bppArgb);
        strip.SuspendLayout();
        try
        {
            if (more is not null)
            {
                more.Text = string.Empty;
            }
            using Graphics drawing = Graphics.FromImage(picture);
            ControlDrawing.Client(drawing, strip, Point.Empty);
        }
        finally
        {
            strip.ResumeLayout(false);
        }
        // Saved as finely as it is drawn, before its pixels are read, which settles it to one a unit.
        using MemoryStream png = new();
        picture.Save(png, ImageFormat.Png);
        DesignField? next = room is var (at, text) ? Field(more!, at, text) : null;
        DesignField? over = chosen is not (null or ToolStripSeparator) && chosen.Owner == strip ? Field(chosen, chosen.Bounds, TextAt(chosen)) : null;
        if (more is not null)
        {
            strip.Items.Remove(more);
            strip.PerformLayout();
        }
        return (png.ToArray(), size, next, over);

        DesignField Field(ToolStripItem item, Rectangle box, Rectangle words)
        {
            // The ground just before the text, as drawn: a renderer's own colours say it nowhere else.
            Color ground = picture.GetPixel(Math.Clamp(box.X + Math.Max(0, words.X - 2), 0, picture.Width - 1), Math.Clamp(box.Y + (box.Height / 2), 0, picture.Height - 1));
            Font font = item.Font;
            // Windows' text begins a sixth of its line in, for letters that reach out of their box.
            words.X += font.Height / 6;
            return new DesignField(named, Bounds(box), Bounds(words), new DesignLook(unchecked((uint)ground.ToArgb()), unchecked((uint)item.ForeColor.ToArgb()), unchecked((uint)SystemColors.GrayText.ToArgb()),
                font.Name, font.SizeInPoints * 96 / 72, font.Bold, font.Italic));
        }
    }

    private static DesignBounds Bounds(Rectangle box) => new(box.X, box.Y, box.Width, box.Height);

    /// <summary>Where in an item its text stands, as its layout says; in its middle for one laid out otherwise.</summary>
    private static Rectangle TextAt(ToolStripItem item)
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        object? layout = typeof(ToolStripItem).GetProperty("InternalLayout", Any)?.GetValue(item);
        return layout?.GetType().GetProperty("TextRectangle", Any)?.GetValue(layout) is Rectangle text ? text
            : new Rectangle(Math.Max(0, (item.Width - TextRenderer.MeasureText(item.Text, item.Font).Width) / 2), 0, item.Width, item.Height);
    }
}
