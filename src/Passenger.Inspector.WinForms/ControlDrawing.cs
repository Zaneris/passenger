using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;
using Passenger.Core;

namespace Passenger.Inspector.WinForms;

/// <summary>A window of Windows Forms drawn as the app itself draws it, through each window's own WM_PRINT, so it is the
/// same on the screen, behind other windows, on a desktop of its own or never shown: its client area with every control in
/// it, each drawn after those behind it and clipped to what holds it (a window's WM_PRINT of its children draws them the
/// other way round). One drawing for the inspector's pictures of a running app and the designer's of a form.</summary>
internal static partial class ControlDrawing
{
    private const int Print = 0x0317;
    private const int PrintClientOnly = 0x0318;
    private const int PrintFrame = 0x02;
    private const int PrintClient = 0x04;
    private const int PrintBackground = 0x08;
    private const int PrintChildren = 0x10;

    /// <summary>A window's style's bit for the window showing itself, whatever its parents do.</summary>
    private const long Visible = 0x10000000;

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint window, int message, nint wParam, nint lParam);

    /// <summary>Whether a control's window shows itself, as its own style says: a window never shown (the designer's) holds
    /// controls that show though none of them is visible on any screen.</summary>
    public static bool Shows(Control control) => control.IsHandleCreated && (WindowLongs.Get(control.Handle, WindowLongs.Style) & Visible) != 0;

    /// <summary>A control's client area and all it holds into the picture at <paramref name="at"/>, as its window's corner:
    /// the control's own client area drawn alone (WM_PRINTCLIENT, its frame left out), then what it holds.</summary>
    public static void Client(Graphics drawing, Control control, Point at)
    {
        Point origin = control.PointToScreen(Point.Empty);
        origin.Offset(-at.X, -at.Y);
        Draw(drawing, control, origin, new Rectangle(at, control.ClientSize), alone: true);
        Bars(drawing, control, at);
    }

    /// <summary>The room a control's own scroll bars take beside its client area and under it; none for one that has none.</summary>
    public static Size BarsOf(Control control) => control is ScrollableControl scrolled
        ? new Size(scrolled.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0, scrolled.HorizontalScroll.Visible ? SystemInformation.HorizontalScrollBarHeight : 0) : Size.Empty;

    /// <summary>A control's own scroll bars, where its client area lies at <paramref name="at"/> in the picture: its frame drawn
    /// alone and the bars taken from it.</summary>
    private static void Bars(Graphics drawing, Control control, Point at)
    {
        Size bars = BarsOf(control);
        if (bars.IsEmpty)
        {
            return;
        }
        using Bitmap frame = new(Math.Max(1, control.Width), Math.Max(1, control.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        Printed(frame, control, Print, PrintFrame);
        Rectangle window = control.Parent?.RectangleToScreen(control.Bounds) ?? control.Bounds;
        Point client = control.PointToScreen(Point.Empty) - new Size(window.Location);
        Size inside = control.ClientSize;
        foreach (Rectangle bar in (Rectangle[])[new Rectangle(inside.Width, 0, bars.Width, inside.Height + bars.Height), new Rectangle(0, inside.Height, inside.Width, bars.Height)])
        {
            if (bar is { Width: > 0, Height: > 0 })
            {
                drawing.DrawImage(frame, new Rectangle(at + new Size(bar.Location), bar.Size), new Rectangle(client + new Size(bar.Location), bar.Size), GraphicsUnit.Pixel);
            }
        }
    }

    /// <summary>A window's own drawing of itself, or of what is asked of it (<paramref name="what"/>), onto a picture.</summary>
    private static void Printed(Bitmap picture, Control control, int message, int what)
    {
        using Graphics into = Graphics.FromImage(picture);
        nint device = into.GetHdc();
        try
        {
            SendMessage(control.Handle, message, device, what);
        }
        finally
        {
            into.ReleaseHdc(device);
        }
    }

    /// <summary>The edge the screen shows round a text box, a list, a tree, a list view or a simple combo box's list, over the
    /// plain one, or none, it prints.</summary>
    private static void Edge(Bitmap picture, Control control)
    {
        const int ClientEdge = 0x200, EditBorder = 6, Normal = 1, Disabled = 4, Breadth = 2;
        if (!Application.RenderWithVisualStyles || SystemInformation.HighContrast)
        {
            return;
        }
        using Graphics into = Graphics.FromImage(picture);
        if (control is ComboBox { DropDownStyle: ComboBoxStyle.Simple } combo)
        {
            if (ListOf(combo) is { Width: > 1, Height: > 1 } list)
            {
                Line(list);
            }
            return;
        }
        if (control is not (TextBox or MaskedTextBox or ListBox or ListView or TreeView) || (WindowLongs.Get(control.Handle, WindowLongs.ExtendedStyle) & ClientEdge) == 0)
        {
            return;
        }
        Rectangle whole = new(Point.Empty, control.Size);
        if (control is not TextBoxBase)
        {
            Line(whole);
            return;
        }
        VisualStyleElement edge = VisualStyleElement.CreateElement("EDIT", EditBorder, control.Enabled ? Normal : Disabled);
        if (VisualStyleRenderer.IsElementDefined(edge))
        {
            into.SetClip(Rectangle.Inflate(whole, -Breadth, -Breadth), System.Drawing.Drawing2D.CombineMode.Exclude);
            // Its corners let what is behind it through.
            using SolidBrush behind = new(control.Parent?.BackColor ?? SystemColors.Control);
            into.FillRectangle(behind, whole);
            new VisualStyleRenderer(edge).DrawBackground(into, whole);
        }

        void Line(Rectangle at)
        {
            using Pen line = new(ListEdge);
            into.DrawRectangle(line, at.X, at.Y, at.Width - 1, at.Height - 1);
        }
    }

    /// <summary>The line Windows 11 draws round a list, which no part of its theme is told with.</summary>
    private static readonly Color ListEdge = Color.FromArgb(0x82, 0x87, 0x90);

    /// <summary>A simple combo box's list, in the box's window.</summary>
    private static Rectangle? ListOf(ComboBox combo)
    {
        ComboParts parts = new() { Size = Marshal.SizeOf<ComboParts>() };
        if (GetComboBoxInfo(combo.Handle, ref parts) == 0 || GetWindowRect(parts.List, out Edges list) == 0)
        {
            return null;
        }
        Point corner = combo.PointToScreen(Point.Empty);
        return new Rectangle(list.Left - corner.X, list.Top - corner.Y, list.Right - list.Left, list.Bottom - list.Top);
    }

    /// <summary>RECT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Edges
    {
        public int Left, Top, Right, Bottom;
    }

    /// <summary>COMBOBOXINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ComboParts
    {
        public int Size;
        public Edges Item, Button;
        public int ButtonState;
        public nint Combo, Edit, List;
    }

    [LibraryImport("user32.dll")]
    private static partial int GetComboBoxInfo(nint combo, ref ComboParts parts);

    [LibraryImport("user32.dll")]
    private static partial int GetWindowRect(nint window, out Edges bounds);

    /// <summary>A control and what it holds into the picture, at its place from <paramref name="origin"/> (the screen's point
    /// at the picture's corner), clipped to <paramref name="clip"/> in the picture: the control drawn alone where it holds
    /// controls of Windows Forms' own, each of those drawn after it from the back to the front; with its own windows where it
    /// holds none (a combo box's edit box). <paramref name="alone"/> draws a control's client area alone, as a top level's.</summary>
    public static void Draw(Graphics drawing, Control control, Point origin, Rectangle clip, bool alone)
    {
        // A top level's client area is drawn as asked, shown or not: a menu open in a design never is.
        if (!alone && !Shows(control) || clip.Width < 1 || clip.Height < 1)
        {
            return;
        }
        Rectangle window = Window(control, origin, alone);
        Control[] held = [.. control.Controls.Cast<Control>().Where(Shows)];
        Draw(drawing, control, window, Rectangle.Intersect(clip, window), alone, held.Length > 0 ? 0 : PrintChildren);
        Point inside = control.PointToScreen(Point.Empty);
        Rectangle holds = Rectangle.Intersect(clip, new Rectangle(new Point(inside.X - origin.X, inside.Y - origin.Y), control.ClientSize));
        for (int i = held.Length - 1; i >= 0; i--)
        {
            Draw(drawing, held[i], origin, holds, alone: false);
        }
    }

    /// <summary>A control's window in the picture: its client area alone, or its window by its parent's.</summary>
    private static Rectangle Window(Control control, Point origin, bool alone)
    {
        if (alone || control.Parent is null)
        {
            Point client = control.PointToScreen(Point.Empty);
            return new Rectangle(new Point(client.X - origin.X, client.Y - origin.Y), control.ClientSize);
        }
        Point corner = control.Parent.PointToScreen(control.Location);
        return new Rectangle(new Point(corner.X - origin.X, corner.Y - origin.Y), control.Size);
    }

    /// <summary>One window's own drawing into its place, kept to the part shown: a client area alone (WM_PRINTCLIENT, drawn at
    /// its corner), else its frame too, with its own windows by <paramref name="children"/>.</summary>
    private static void Draw(Graphics drawing, Control control, Rectangle window, Rectangle shown, bool alone, int children)
    {
        if (shown.Width < 1 || shown.Height < 1)
        {
            return;
        }
        bool client = alone || control.Parent is null;
        using Bitmap own = new(Math.Max(1, window.Width), Math.Max(1, window.Height), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        Printed(own, control, client ? PrintClientOnly : Print, PrintClient | PrintBackground | (client ? 0 : PrintFrame | children));
        if (!client)
        {
            Edge(own, control);
        }
        Rectangle from = new(shown.X - window.X, shown.Y - window.Y, shown.Width, shown.Height);
        drawing.DrawImage(own, shown, from, GraphicsUnit.Pixel);
    }
}
