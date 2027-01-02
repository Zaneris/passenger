using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace FormsApp;

/// <summary>A window partly seen through over another, each saying where it is pressed: cut to a shape, by a color that stands for none, or as a picture with a see-through of its own
/// at each pixel. Its left third and its corners are clear in all of them.</summary>
internal static unsafe partial class SeenThrough
{
    private static readonly Rectangle Behind = new(600, 200, 300, 200), Over = new(640, 220, 180, 80);

    private static Form? shown;

    /// <summary>The window of a kind, or none any more.</summary>
    public static void Do(string kind)
    {
        shown?.Close();
        shown = null;
        if (kind == "none")
        {
            Program.Say("none there");
            return;
        }
        Form behind = Made(new Form(), "behind", kind, Behind, Color.Lime);
        Form over = Made(kind == "picture" ? new Layered() : new Form(), "over", kind, Over, kind == "color" ? Color.Magenta : Color.Blue);
        if (kind == "shape")
        {
            using GraphicsPath right = new();
            right.AddRectangle(new Rectangle(Over.Width / 3, 0, Over.Width - (Over.Width / 3), Over.Height));
            over.Region = new Region(right);
        }
        if (kind == "color")
        {
            over.TransparencyKey = Color.Magenta;
            over.Paint += (_, e) => e.Graphics.FillRectangle(Brushes.Blue, Over.Width / 3, 0, Over.Width, Over.Height);
        }
        behind.Show();
        over.Show(behind);
        if (kind == "picture")
        {
            Give(over);
        }
        // It owns the other, which goes with it.
        shown = behind;
        Program.Say($"{kind} there");
    }

    /// <summary>One by a title of its kind's own: those of the kind before may still be on the screen, in the same places and colors, once the program has closed them.</summary>
    private static Form Made(Form form, string name, string kind, Rectangle at, Color ground)
    {
        (form.Text, form.FormBorderStyle, form.StartPosition, form.Bounds, form.BackColor, form.ShowInTaskbar) = ($"{name} {kind}", FormBorderStyle.None, FormStartPosition.Manual, at, ground, false);
        form.MouseDown += (_, press) => Program.Say($"{name} pressed at {press.X},{press.Y}");
        return form;
    }

    private sealed class Layered : Form
    {
        protected override CreateParams CreateParams
        {
            get
            {
                const int LayeredStyle = 0x80000;
                CreateParams made = base.CreateParams;
                made.ExStyle |= LayeredStyle;
                return made;
            }
        }
    }

    /// <summary>A picture whose left third is clear, whose middle is half so, and the rest solid.</summary>
    private static void Give(Form form)
    {
        const uint ByPixel = 2;
        using Bitmap picture = new(Over.Width, Over.Height);
        using (Graphics into = Graphics.FromImage(picture))
        {
            using SolidBrush half = new(Color.FromArgb(128, Color.Blue));
            into.FillRectangle(half, Over.Width / 3, 0, Over.Width / 3, Over.Height);
            into.FillRectangle(Brushes.Blue, Over.Width * 2 / 3, 0, Over.Width / 3, Over.Height);
        }
        nint context = CreateCompatibleDC(0), held = picture.GetHbitmap(Color.FromArgb(0)), before = SelectObject(context, held);
        (Size size, Point from) = (Over.Size, Point.Empty);
        Blending blend = new() { Whole = byte.MaxValue, ByPixel = 1 };
        Program.Say($"given {UpdateLayeredWindow(form.Handle, 0, null, &size, context, &from, 0, &blend, ByPixel)}");
        SelectObject(context, before);
        DeleteObject(held);
        DeleteDC(context);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blending
    {
        public byte Does, Flags, Whole, ByPixel;
    }

    [LibraryImport("user32")] private static partial int UpdateLayeredWindow(nint window, nint screen, Point* to, Size* size, nint source, Point* from, uint key, Blending* blend, uint does);

    [LibraryImport("gdi32")] private static partial nint CreateCompatibleDC(nint context);

    [LibraryImport("gdi32")] private static partial nint SelectObject(nint context, nint thing);

    [LibraryImport("gdi32")] private static partial int DeleteDC(nint context);

    [LibraryImport("gdi32")] private static partial int DeleteObject(nint thing);
}
