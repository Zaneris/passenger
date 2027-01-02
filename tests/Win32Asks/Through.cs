using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Windows partly seen through: cut to a shape (Form.Region), by a color that is none (Form.TransparencyKey), and as a picture with a see-through of its own at each pixel
/// (UpdateLayeredWindow). Which window a point of each is on, and who hears a press there.</summary>
internal static unsafe partial class Through
{
    private const int Left = 240, Top = 220, Wide = 120, High = 80;
    private const uint Alpha = 2, Key = 1, Opaque = 4;
    private static readonly Color Behind = Color.FromArgb(0, 160, 0), Own = Color.FromArgb(0, 0, 200);
    private static readonly List<string> Heard = [];

    [StructLayout(LayoutKind.Sequential)]
    private struct Extent
    {
        public int Wide, High;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blend
    {
        public byte Does, Flags, Whole, Kind;
    }

    [LibraryImport("user32")] private static partial nint WindowFromPoint(POINT point);

    [LibraryImport("user32", SetLastError = true)] private static partial int UpdateLayeredWindow(nint window, nint screen, POINT* to, Extent* size, nint from, POINT* at, uint key, Blend* blend, uint does);

    [LibraryImport("user32", SetLastError = true)] private static partial int SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint does);

    [LibraryImport("gdi32")] private static partial nint CreateCompatibleDC(nint context);

    [LibraryImport("gdi32")] private static partial nint SelectObject(nint context, nint thing);

    [LibraryImport("gdi32")] private static partial int DeleteDC(nint context);

    [LibraryImport("gdi32")] private static partial int DeleteObject(nint thing);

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

    public static void Ask()
    {
        using Form behind = Made(new Form(), "behind", new Rectangle(200, 200, 300, 200), Behind);
        Hears(behind);
        behind.Show();
        using (Form shaped = Made(new Form(), "shaped", new Rectangle(Left, Top, Wide, High), Own))
        {
            using GraphicsPath round = new();
            round.AddEllipse(0, 0, Wide, High);
            shaped.Region = new Region(round);
            Shown(shaped, "a shape");
            shaped.Region = null;
            Points(shaped, "the shape taken back");
        }
        using (Form keyed = Made(new Form(), "keyed", new Rectangle(Left, Top, Wide, High), Color.Magenta))
        {
            keyed.TransparencyKey = Color.Magenta;
            keyed.Controls.Add(new Panel { Name = "panel", BackColor = Own, Bounds = new Rectangle(40, 20, 40, 40) });
            Hears(keyed.Controls[0]);
            Shown(keyed, "a color for none");
            keyed.Opacity = 0.5;
            Points(keyed, "half seen through besides");
            keyed.Opacity = 1;
            keyed.TransparencyKey = Color.Empty;
            Points(keyed, "the color taken back");
        }
        using (Form layered = Made(new Layered(), "layered", new Rectangle(Left, Top, Wide, High), Own))
        {
            Hears(layered);
            layered.Show();
            Windows.Pump();
            Points(layered, "layered, and nothing given yet");
            Given(layered, "a picture", new Rectangle(Left, Top, Wide, High), 255, Alpha);
            Points(layered, "a picture");
            Presses(layered, "a picture");
            layered.BackColor = Color.Yellow;
            layered.Invalidate();
            Points(layered, "the form painted since");
            Given(layered, "half of all of it", new Rectangle(Left, Top, Wide, High), 128, Alpha);
            Points(layered, "half of all of it");
            Given(layered, "elsewhere and smaller", new Rectangle(Left + 10, Top + 10, 60, 40), 255, Alpha);
            Points(layered, "elsewhere and smaller");
            Given(layered, "where it is", null, 255, Alpha);
            Points(layered, "where it is");
            Given(layered, "opaque", new Rectangle(Left, Top, Wide, High), 255, Opaque);
            Points(layered, "opaque");
            Given(layered, "with a color for none", new Rectangle(Left, Top, Wide, High), 255, Key);
            Points(layered, "with a color for none");
            foreach ((string asked, Point from, Size size) in Beside)
            {
                Given(layered, asked, new Rectangle(new Point(Left, Top), size), 255, Alpha, from, isRed: asked != "the first again");
                Points(layered, asked);
            }
            Given(layered, "whole once more", new Rectangle(Left, Top, Wide, High), 255, Key);
            layered.Hide();
            layered.Show();
            Points(layered, "shown again");
            Program.Tell("then by SetLayeredWindowAttributes", $"{SetLayeredWindowAttributes(layered.Handle, 0, 200, Alpha)}");
            Given(layered, "after that", new Rectangle(Left, Top, Wide, High), 255, Alpha);
        }
        using (Form plain = Made(new Form(), "plain", new Rectangle(Left, Top, Wide, High), Own))
        {
            plain.Show();
            Given(plain, "a window not layered", new Rectangle(Left, Top, Wide, High), 255, Alpha);
        }
    }

    /// <summary>From where in a picture, and how large: beside it on each side, in part and whole, and as large as nothing.</summary>
    private static readonly (string Asked, Point From, Size Size)[] Beside =
    [
        ("another, whole", new Point(0, 0), new Size(Wide, High)),
        ("a part of it", new Point(20, 20), new Size(Wide - 20, High - 20)),
        ("the first again", new Point(0, 0), new Size(Wide, High)),
        ("from a point before it", new Point(-1, -1), new Size(Wide, High)),
        ("from far before it", new Point(-1000, -1000), new Size(Wide, High)),
        ("from a point within, past its end", new Point(20, 20), new Size(Wide, High)),
        ("from past its end", new Point(Wide, High), new Size(Wide, High)),
        ("larger than it is", new Point(0, 0), new Size(Wide * 2, High)),
        ("of no width", new Point(0, 0), new Size(0, High)),
        ("of no size", new Point(0, 0), new Size(0, 0)),
        ("of less than none", new Point(0, 0), new Size(-10, -10)),
    ];

    private static Form Made(Form form, string name, Rectangle at, Color ground)
    {
        (form.Name, form.Text, form.FormBorderStyle, form.StartPosition, form.Bounds, form.BackColor, form.TopMost, form.ShowInTaskbar) = (name, name, FormBorderStyle.None, FormStartPosition.Manual, at, ground, true, false);
        return form;
    }

    private static void Hears(Control control) => control.MouseDown += (_, at) => Heard.Add($"{control.Name} {at.X},{at.Y}");

    private static void Shown(Form form, string asked)
    {
        Hears(form);
        form.Show();
        Windows.Pump();
        Points(form, asked);
        Presses(form, asked);
    }

    /// <summary>The corner, a sixth, the middle and the far side: whose each is.</summary>
    private static readonly Point[] At = [new(3, 3), new(20, 40), new(60, 40), new(100, 40)];

    private static void Points(Form form, string asked)
    {
        Windows.Pump();
        List<string> told = [];
        foreach (Point at in At)
        {
            string on = Control.FromHandle(WindowFromPoint(new POINT { X = Left + at.X, Y = Top + at.Y }))?.Name ?? "nobody's";
            told.Add($"{at.X} {on}");
        }
        Program.Tell(asked, $"{string.Join(", ", told)}; at {form.Bounds}");
    }

    private static void Presses(Form form, string asked)
    {
        foreach (Point at in At)
        {
            Heard.Clear();
            Typing.MoveOver(form.Handle, at.X, at.Y);
            Lists.Press();
            Typing.Pump(20);
            Program.Tell($"{asked}, pressed at {at.X}", string.Join(' ', Heard));
            form.Activate();
        }
    }

    /// <summary>A third each clear, half seen through and whole, given as the window's picture.</summary>
    private static void Given(Form form, string asked, Rectangle? place, byte whole, uint does, Point at = default, bool isRed = false)
    {
        (int wide, int high) = place is { } size ? (size.Width, size.Height) : (Wide, High);
        using Bitmap picture = isRed ? new Bitmap(Wide, High) : new Bitmap(wide, high);
        using (Graphics into = Graphics.FromImage(picture))
        {
            into.Clear(isRed ? Color.Red : Color.Transparent);
            using SolidBrush half = new(Color.FromArgb(128, 200, 0, 0)), all = new(Color.FromArgb(200, 0, 0));
            if (!isRed)
            {
                into.FillRectangle(half, wide / 3, 0, wide / 3, high);
                into.FillRectangle(all, wide * 2 / 3, 0, wide - (wide * 2 / 3), high);
            }
        }
        nint context = CreateCompatibleDC(0), held = picture.GetHbitmap(Color.FromArgb(0)), before = SelectObject(context, held);
        POINT from = new() { X = at.X, Y = at.Y }, to = new() { X = place?.X ?? 0, Y = place?.Y ?? 0 };
        Extent extent = new() { Wide = wide, High = high };
        Blend blend = new() { Whole = whole, Kind = 1 };
        Marshal.SetLastPInvokeError(0);
        int did = UpdateLayeredWindow(form.Handle, 0, place is null ? null : &to, place is null ? null : &extent, context, &from, 0, &blend, does);
        int error = did == 0 ? Marshal.GetLastPInvokeError() : 0;
        RECT stands;
        _ = GetWindowRect(form.Handle, &stands);
        Program.Tell($"given {asked}", $"{did} {error}, at {stands}");
        SelectObject(context, before);
        DeleteObject(held);
        DeleteDC(context);
    }
}
