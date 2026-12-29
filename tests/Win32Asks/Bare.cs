using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>A form that a person sizes and that has no title bar, as many apps draw their own: no caption and no box of buttons, its border still the system's. Where its parts are, and what of
/// its border is seen, over a form of another color.</summary>
internal static unsafe partial class Bare
{
    [LibraryImport("dwmapi")] private static partial int DwmGetWindowAttribute(nint window, int which, RECT* into, int size);

    private sealed class Taken : Form
    {
        protected override void WndProc(ref Message m)
        {
            const int NcCalcSize = 0x83;
            if (m.Msg == NcCalcSize && m.WParam != 0)
            {
                // The border is the form's own then, as many a designed form does it.
                return;
            }
            base.WndProc(ref m);
        }
    }

    public static void Ask()
    {
        using Form behind = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 100, 500, 400), BackColor = Color.Lime };
        behind.Show();
        Typing.Pump(300);
        RECT stands;
        Scale = DwmGetWindowAttribute(behind.Handle, 9, &stands, sizeof(RECT)) == 0 && stands.Left > 0 ? stands.Left / 100.0 : 1;
        foreach ((string name, Form form, FormBorderStyle border) in new (string, Form, FormBorderStyle)[]
        {
            ("sizable", new Form(), FormBorderStyle.Sizable), ("fixed", new Form(), FormBorderStyle.FixedSingle), ("a dialog's", new Form(), FormBorderStyle.FixedDialog), ("a tool's", new Form(), FormBorderStyle.SizableToolWindow),
            ("with its border taken", new Taken(), FormBorderStyle.Sizable), ("none", new Form(), FormBorderStyle.None),
        })
        {
            using (form)
            {
                (form.Text, form.ControlBox, form.FormBorderStyle, form.StartPosition, form.Bounds, form.BackColor) = (string.Empty, false, border, FormStartPosition.Manual, new Rectangle(200, 200, 300, 200), Color.Blue);
                form.Show();
                form.Activate();
                Typing.Pump(300);
                RECT whole;
                _ = GetWindowRect(form.Handle, &whole);
                Rectangle client = form.RectangleToScreen(form.ClientRectangle);
                Program.Tell($"{name}: where", $"window {whole}, client {client}");
                Program.Tell($"{name}: from the left", Colors(whole.Left - 1, 300, 1, 0));
                Program.Tell($"{name}: from the top", Colors(350, whole.Top - 1, 0, 1));
                Program.Tell($"{name}: from the right", Colors(whole.Right, 300, -1, 0));
                Program.Tell($"{name}: from the foot", Colors(350, whole.Bottom, 0, -1));
            }
        }
    }

    /// <summary>How many of the screen's pixels there are to one of the program's: where the system has a window whose place is known.</summary>
    private static double Scale = 1;

    /// <summary>The screen's colors from a point on, one after another: behind it in a shadow too, which each desktop draws in its own way or not at all.</summary>
    private static string Colors(int x, int y, int across, int down)
    {
        const int Many = 12;
        using Bitmap one = new(1, 1);
        using Graphics into = Graphics.FromImage(one);
        List<string> all = [];
        for (int i = 0; i < Many; i++)
        {
            // In the screen's pixels, of which there are more to a point where it is scaled.
            into.CopyFromScreen((int)(((x + (across * i)) + 0.5) * Scale), (int)(((y + (down * i)) + 0.5) * Scale), 0, 0, one.Size);
            all.Add(one.GetPixel(0, 0) switch { { R: 0, B: 0 } => "behind", { R: 0, G: 0, B: 255 } => "form", { R: > 0 } c when c.R == c.B && c.G > c.R => "a line over it", Color c => $"{c.R:X2}{c.G:X2}{c.B:X2}" });
        }
        return string.Join(' ', all);
    }
}
