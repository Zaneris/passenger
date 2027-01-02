using System.Runtime.InteropServices;
using Passenger.WinFormsDesigner;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What stands in the title bar of a form with each border, as its buttons, icon and text are turned on and off: what the designer draws one by (<see cref="FormTitle"/>).</summary>
internal static unsafe partial class Titles
{
    private const uint BarAsked = 0x33F;

    [StructLayout(LayoutKind.Sequential)]
    private struct BarInfo
    {
        public int Size;
        public RECT Bar;
        public fixed uint States[6];
        public fixed int Places[24];
    }

    [LibraryImport("user32", EntryPoint = "SendMessageW")] private static partial nint SendMessage(nint window, uint message, nint w, nint l);

    private static readonly (string Name, Action<Form> Does)[] Ways =
    [
        ("as it is", _ => { }),
        ("no control box", form => form.ControlBox = false),
        ("no minimize", form => form.MinimizeBox = false),
        ("no maximize", form => form.MaximizeBox = false),
        ("neither", form => (form.MinimizeBox, form.MaximizeBox) = (false, false)),
        ("neither, and help", form => (form.MinimizeBox, form.MaximizeBox, form.HelpButton) = (false, false, true)),
        ("help beside them", form => form.HelpButton = true),
        ("no icon shown", form => form.ShowIcon = false),
        ("an icon of its own", form => form.Icon = SystemIcons.Information),
        ("no text", form => form.Text = string.Empty),
        ("no text, no control box", form => (form.Text, form.ControlBox) = (string.Empty, false)),
        ("from the right", form => (form.RightToLeft, form.RightToLeftLayout) = (RightToLeft.Yes, true)),
    ];

    public static void Ask()
    {
        foreach (FormBorderStyle border in Enum.GetValues<FormBorderStyle>())
        {
            foreach ((string name, Action<Form> does) in Ways)
            {
                using Form form = Made(border, does);
                form.Show();
                Application.DoEvents();
                Program.Tell($"{border}, {name}", OperatingSystem.IsWindows() ? Seen(form) : FormTitle.Of(form) is { } title ? Of(title) : "no bar");
            }
        }
        foreach (bool box in new[] { true, false })
        {
            Closed(box);
        }
    }

    /// <summary>By what a form is still closed where it has no button for it: a key, what the taskbar and the system's own menu send, and the app itself.</summary>
    private static void Closed(bool box)
    {
        const uint KeyDown = 0x104, SystemCommand = 0x112, CloseMessage = 0x10;
        const nint F4 = 0x73, WithAlt = 0x203E0001, CloseCommand = 0xF060;
        string which = box ? "a control box" : "no control box";
        foreach ((string by, Action<Form> does) in new (string, Action<Form>)[]
        {
            ("Alt and F4", form => SendMessage(form.Handle, KeyDown, F4, WithAlt)), ("the system's command to close", form => SendMessage(form.Handle, SystemCommand, CloseCommand, 0)),
            ("the message to close", form => SendMessage(form.Handle, CloseMessage, 0, 0)), ("the app's own call", form => form.Close()),
        })
        {
            using Form form = Made(FormBorderStyle.Sizable, made => made.ControlBox = box);
            List<string> heard = [];
            form.FormClosing += (_, closing) => heard.Add($"{closing.CloseReason}");
            form.FormClosed += (_, _) => heard.Add("closed");
            form.Show();
            Application.DoEvents();
            does(form);
            Application.DoEvents();
            Program.Tell($"closed by {by}, {which}", heard.Count == 0 ? "nothing" : string.Join(' ', heard));
        }
        using Form pressed = Made(FormBorderStyle.Sizable, made => made.ControlBox = box);
        pressed.Show();
        Application.DoEvents();
        if (OperatingSystem.IsWindows())
        {
            // Where the button that closes stands or stood; a frame off Windows is the system's own.
            Program.Tell($"# a press where the button is, {which}", $"part {SendMessage(pressed.Handle, 0x84, 0, ((pressed.Top + 15) << 16) | (pressed.Right - 32))}");
        }
    }

    private static Form Made(FormBorderStyle border, Action<Form> does)
    {
        Form form = new() { Text = "Orders", FormBorderStyle = border, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(40, 40, 320, 120), ShowInTaskbar = false };
        does(form);
        return form;
    }

    private static string Of(FormTitle title) => $"icon {title.HasIcon}, minimize {title.Minimize}, maximize {title.Maximize}, help {title.Help}, close {title.Close}";

    /// <summary>What Windows has there, by what it says of each button and where it says the bar begins.</summary>
    private static string Seen(Form form)
    {
        const int Minimize = 2, Maximize = 3, Help = 4, Close = 5, IconSize = 16, Caption = 0xC00000;
        if ((Passenger.Core.WindowLongs.Get(form.Handle, Passenger.Core.WindowLongs.Style) & Caption) != Caption)
        {
            return "no bar";
        }
        BarInfo bar = new() { Size = sizeof(BarInfo) };
        SendMessage(form.Handle, BarAsked, 0, (nint)(&bar));
        RECT at = bar.Bar;
        RECT whole;
        GetWindowRect(form.Handle, &whole);
        // The bar Windows tells of begins behind the icon.
        int side = (form.Width - form.ClientSize.Width) / 2;
        bool icon = (form.RightToLeftLayout ? whole.Right - at.Right : at.Left - whole.Left) >= side + IconSize;
        Point client = form.PointToScreen(Point.Empty) - new Size(whole.Left, whole.Top);
        Program.Tell("# places", $"bar {at.Left - whole.Left},{at.Top - whole.Top} to {at.Right - whole.Left},{at.Bottom - whole.Top}, client {client.X},{client.Y}; "
            + $"{Place(bar, Minimize, whole)}; {Place(bar, Maximize, whole)}; {Place(bar, Help, whole)}; {Place(bar, Close, whole)}");
        return $"icon {icon}, minimize {State(bar, Minimize)}, maximize {State(bar, Maximize)}, help {State(bar, Help)}, close {State(bar, Close)}";
    }

    private static string Place(BarInfo bar, int part, RECT whole) => $"{bar.Places[part * 4] - whole.Left},{bar.Places[(part * 4) + 1] - whole.Top} to {bar.Places[(part * 4) + 2] - whole.Left},{bar.Places[(part * 4) + 3] - whole.Top}";

    private static string State(BarInfo bar, int part)
    {
        const uint Unavailable = 1, Invisible = 0x8000, Offscreen = 0x10000;
        uint state = bar.States[part];
        return (state & (Invisible | Offscreen)) != 0 ? "None" : (state & Unavailable) != 0 ? "Greyed" : "There";
    }

    private static readonly (FormBorderStyle Border, string Name)[] Pictured =
    [
        (FormBorderStyle.Sizable, "as it is"), (FormBorderStyle.Sizable, "no minimize"), (FormBorderStyle.Sizable, "no maximize"), (FormBorderStyle.Sizable, "no control box"), (FormBorderStyle.Sizable, "from the right"),
        (FormBorderStyle.FixedDialog, "neither, and help"), (FormBorderStyle.FixedSingle, "as it is"), (FormBorderStyle.Fixed3D, "as it is"), (FormBorderStyle.FixedToolWindow, "as it is"), (FormBorderStyle.SizableToolWindow, "as it is"),
    ];

    /// <summary>The same forms shown beside each other for as long as a desktop's picture of them takes.</summary>
    public static void Show()
    {
        const int Columns = 3, Across = 350, Down = 190, Left = 30, Top = 60, Turns = 400, Step = 50;
        Form[] shown = [.. Pictured.Select((each, i) =>
        {
            Form form = Made(each.Border, Ways.First(way => way.Name == each.Name).Does);
            form.Location = new Point(Left + (i % Columns * Across), Top + (i / Columns * Down));
            form.Show();
            return form;
        })];
        shown[0].Activate();
        for (int i = 0; i < Turns; i++)
        {
            Application.DoEvents();
            Thread.Sleep(Step);
        }
        Array.ForEach(shown, form => form.Dispose());
    }

    /// <summary>Some of them as the desktop shows them, and as the designer draws them.</summary>
    public static void Pictures(string into, string before)
    {
        const int Settled = 40, Step = 25;
        foreach ((FormBorderStyle border, string name) in Pictured)
        {
            using Form form = Made(border, Ways.First(way => way.Name == name).Does);
            form.Show();
            string file = $"{before}title-{border}-{name.Replace(", ", "-", StringComparison.Ordinal).Replace(' ', '-')}.png";
            if (TitleBar.Of(form) is { } bar)
            {
                using Bitmap drawn = new(form.ClientSize.Width, bar.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(drawn))
                {
                    bar.Draw(g, drawn.Width);
                }
                drawn.Save(Path.Combine(into, "drawn-" + file));
            }
            if (!OperatingSystem.IsWindows())
            {
                continue;
            }
            form.Activate();
            for (int i = 0; i < Settled; i++)
            {
                Application.DoEvents();
                Thread.Sleep(Step);
            }
            using Bitmap picture = new(form.Width, form.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(picture))
            {
                nint device = g.GetHdc();
                PrintWindow(form.Handle, device, 2);
                g.ReleaseHdc(device);
            }
            picture.Save(Path.Combine(into, file));
        }
    }
}
