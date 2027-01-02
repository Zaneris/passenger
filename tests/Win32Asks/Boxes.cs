using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Message boxes: what stands in each kind and where, and what each way a person answers one comes to. A timer looks at
/// the box while it is up, as it runs its own loop on the thread that asks.</summary>
internal static unsafe class Boxes
{
    private const uint Visible = 0x10000000, Overlapped = 0x00CF0000, KeyDown = 0x100, KeyUp = 0x101, Close = 0x10, Command = 0x111, Click = 0xF5, DefaultOf = 0x400, GetFont = 0x31, SystemCommand = 0x112;
    private const uint Character = 0x102;
    private const int Enter = 0xD, Escape = 0x1B, Space = 0x20, Tab = 0x9, Left = 0x25, Right = 0x27;

    private static readonly List<nint> Found = [];
    private static nint owner, seen;
    private static Action<nint>? looks;

    /// <summary>What ends a box nothing has ended, and when.</summary>
    private static Action? late;
    private static long until;

    [UnmanagedCallersOnly]
    private static void Tick(nint window, uint message, nint id, uint time)
    {
        if (late is { } end && Environment.TickCount64 >= until)
        {
            late = null;
            end();
            return;
        }
        nint box = GetActiveWindow();
        if (looks is { } look && box != 0 && box != owner && box != seen && Windows.ClassOf(box) == "#32770" && IsWindowVisible(box) != 0)
        {
            seen = box;
            looks = null;
            look(box);
        }
    }

    private static int Up(string? text, string? caption, uint kind, nint over, Action<nint> look)
    {
        const uint Often = 30;
        (looks, seen) = (look, 0);
        nint timer = SetTimer(0, 0, Often, (nint)(delegate* unmanaged<nint, uint, nint, uint, void>)&Tick);
        int answer = MessageBoxW(over, text, caption, kind);
        KillTimer(0, timer);
        return answer;
    }

    /// <summary>What a box is that something else brings up, over a window of its own: told as those asked for here are, and then ended with an answer. Nothing where none comes.</summary>
    public static List<string> Of(nint over, Action does, int answer)
    {
        const uint Often = 30;
        List<string> told = [];
        owner = over;
        (looks, seen) = (box =>
        {
            told.Add(Whole(box));
            Found.Clear();
            EnumChildWindows(box, (nint)(delegate* unmanaged<nint, nint, int>)&Each, 0);
            told.AddRange(Found.Select(part => $"{Part(box, part)}{Picture(part)}"));
            EndDialog(box, answer);
        }, 0);
        nint timer = SetTimer(0, 0, Often, (nint)(delegate* unmanaged<nint, uint, nint, uint, void>)&Tick);
        does();
        KillTimer(0, timer);
        looks = null;
        return told;
    }

    /// <summary>Which of the system's own pictures a part shows, by the color most of it has: the disc of a question is blue, the triangle of a warning amber.</summary>
    private static string Picture(nint part)
    {
        const uint GetIcon = 0x171;
        const float ToRed = 20, ToAmber = 70, FromBlue = 180, ToBlue = 250;
        nint shown = Windows.ClassOf(part) == "Static" ? SendMessageW(part, GetIcon, 0, 0) : 0;
        if (shown == 0)
        {
            return string.Empty;
        }
        using Bitmap picture = Icon.FromHandle(shown).ToBitmap();
        string most = Enumerable.Range(0, picture.Width * picture.Height).Select(at => picture.GetPixel(at % picture.Width, at / picture.Width)).Where(color => color is { A: > 200 } && color.GetSaturation() > 0.5f)
            .GroupBy(color => color.GetHue() switch { < ToRed => "red", < ToAmber => "amber", > FromBlue and < ToBlue => "blue", _ => "another" }).MaxBy(each => each.Count())?.Key ?? "none";
        return $" picture {most}";
    }

    [UnmanagedCallersOnly]
    private static int Each(nint window, nint param)
    {
        Found.Add(window);
        return 1;
    }

    private static string Text(nint window)
    {
        const int Room = 512;
        char* text = stackalloc char[Room];
        return new string(text, 0, GetWindowTextW(window, text, Room)).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
    }

    private static int Id(nint window) => (int)GetWindowLongPtrW(window, -12);

    private static string Styles(nint window) => $"style {(uint)GetWindowLongPtrW(window, -16):X} ex {(uint)GetWindowLongPtrW(window, -20):X}";

    private static string Whole(nint box)
    {
        RECT place, client;
        GetWindowRect(box, &place);
        GetClientRect(box, &client);
        return $"\"{Text(box)}\" {place.Right - place.Left}x{place.Bottom - place.Top} client {client.Right}x{client.Bottom} {Styles(box)} owner {(GetWindow(box, 4) == owner ? "its" : "none")}"
            + $" default {SendMessageW(box, DefaultOf, 0, 0) & 0xFFFF} focus {Id(GetFocus())}";
    }

    private static string Part(nint box, nint part)
    {
        RECT place;
        GetWindowRect(part, &place);
        MapWindowPoints(0, box, (POINT*)&place, 2);
        return $"{Windows.ClassOf(part)} {Id(part)} \"{Text(part)}\" {place} {Styles(part)} font {(SendMessageW(part, GetFont, 0, 0) is not 0 and nint font ? Font.FromHfont(font) : "none")}";
    }

    /// <summary>A control that writes down what a change of its theme brings.</summary>
    private sealed class Themed : Control
    {
        public List<string> Heard { get; } = [];

        protected override void WndProc(ref Message m)
        {
            const int ThemeChanged = 0x31A;
            if (m.Msg == ThemeChanged)
            {
                Heard.Add($"THEMECHANGED({m.WParam:X},{m.LParam:X})");
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>A box over a form of an app that is dark by its own word (Application.SetColorMode), whatever the system is: the grounds of
    /// its text and of its buttons. The rest of a process is dark from then on, so this is asked in one of its own.</summary>
    public static void AskDark()
    {
        Application.SetColorMode(SystemColorMode.Dark);
        using Form form = new() { Text = "dark", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), Size = new Size(400, 300) };
        form.Show();
        Application.DoEvents();
        owner = form.Handle;
        Program.Tell("the app is dark", Application.IsDarkModeEnabled);
        Themed told = new() { Parent = form, Size = new Size(50, 20) };
        foreach (string? theme in new[] { "DarkMode_Explorer", "DarkMode_Explorer", " ", null })
        {
            told.Heard.Clear();
            SetWindowTheme(told.Handle, theme, null);
            Application.DoEvents();
            Program.Tell($"a control given the theme \"{theme}\" hears", string.Join(' ', told.Heard));
        }
        Program.Tell("the ground of its form", Color.FromArgb(form.BackColor.ToArgb()));
        Up("Text", "Title", 1, owner, box =>
        {
            using Bitmap inside = Inside(box);
            Program.Tell("the ground of a box's text there", inside.GetPixel(2, 2));
            Program.Tell("the ground of its buttons there", inside.GetPixel(2, inside.Height - 3));
            EndDialog(box, 1);
        });
    }

    /// <summary>What a box of each kind looks like, its client area alone, as its frame is the system's.</summary>
    public static void Pictures(string into, bool dark)
    {
        using Form? form = dark ? new Form { Text = "dark", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200) } : null;
        form?.Show();
        Application.DoEvents();
        owner = form?.Handle ?? 0;
        foreach ((string name, string text, uint kind) in new[] { ("box-long", string.Join(' ', Enumerable.Repeat("The file is open in another program, which has not saved it yet.", 5)), 0x31u), ("box-ok", "The file was saved.", 0u), ("box-question", "Do you want to save\nwhat you changed?", 0x23u), ("box-warning", "The disk is nearly full.", 0x31u), ("box-stop", "It could not be opened.", 0x15u), ("box-information", "Done.", 0x40u), ("box-abort", "It could not be written.", 0x12u), ("box-continue", "It could not be read.", 0x36u) })
        {
            Up(text, "Title", kind, owner, box =>
            {
                using Bitmap inside = Inside(box);
                inside.Save(Path.Combine(into, $"{(dark ? "dark-" : string.Empty)}{name}.png"));
                EndDialog(box, 1);
            });
        }
    }

    /// <summary>A window's client area as it draws itself.</summary>
    public static Bitmap Inside(nint box)
    {
        const int Settled = 300, Whole = 2;
        RECT place, client;
        POINT corner = default;
        GetWindowRect(box, &place);
        GetClientRect(box, &client);
        ClientToScreen(box, &corner);
        Thread.Sleep(OperatingSystem.IsWindows() ? Settled : 0);
        using Bitmap whole = new(place.Right - place.Left, place.Bottom - place.Top);
        using (Graphics g = Graphics.FromImage(whole))
        {
            nint device = g.GetHdc();
            PrintWindow(box, device, Whole);
            g.ReleaseHdc(device);
        }
        return whole.Clone(new Rectangle(corner.X - place.Left, corner.Y - place.Top, client.Right, client.Bottom), whole.PixelFormat);
    }

    private static void Stands(string name, string? text, string? caption, uint kind, bool owned = true)
    {
        const int Own = 77;
        List<string> told = [];
        int answer = Up(text, caption, kind, owned ? owner : 0, box =>
        {
            told.Add(Whole(box));
            Found.Clear();
            EnumChildWindows(box, (nint)(delegate* unmanaged<nint, nint, int>)&Each, 0);
            told.AddRange(Found.Select(part => Part(box, part)));
            EndDialog(box, Own);
        });
        for (int i = 0; i < told.Count; i++)
        {
            Program.Tell(i == 0 ? name : $"{name}, part {i}", told[i]);
        }
        Program.Tell($"{name}, ended with 77", answer);
    }

    /// <summary>What a box answers once something is done to it; "stays" where it is still up a while later.</summary>
    private static void Answers(string name, uint kind, Action<nint> does)
    {
        const int Late = 400, Stays = 99;
        int answer = Up("Text", "Title", kind, owner, box =>
        {
            does(box);
            late = () => EndDialog(box, Stays);
            until = Environment.TickCount64 + Late;
        });
        late = null;
        Program.Tell(name, answer == Stays ? "stays" : answer);
    }

    private static void Key(int key)
    {
        PostMessageW(GetFocus(), KeyDown, key, 1);
        PostMessageW(GetFocus(), KeyUp, key, unchecked((nint)0xC0000001));
    }

    public static void Ask()
    {
        const uint Stop = 0x10, Question = 0x20, Warning = 0x30, Information = 0x40, Second = 0x100, Third = 0x200, Help = 0x4000, Topmost = 0x40000, RightAligned = 0x80000, RightToLeft = 0x100000;
        string goesOn = string.Join(' ', Enumerable.Repeat("words in a line that goes on", 12));
        owner = CreateWindowExW(0, "STATIC", "owner", Overlapped | Visible, 200, 200, 500, 400, 0, 0, 0, 0);
        Stands("a word", "Text", "Title", 0);
        Stands("no caption", "Text", null, 0);
        Stands("no text", null, "Title", 0);
        Stands("empty", "", "", 0);
        Stands("no owner", "Text", "Title", 0, owned: false);
        Stands("two lines", "One\nTwo and more", "Title", 0);
        Stands("lines as Windows ends them", "One\r\nTwo\r\n\r\nFour", "Title", 0);
        Stands("a long title", "Text", "A title that is a good deal longer than the text below it is or the buttons are", 0);
        foreach (int letters in new[] { 8, 12, 16, 20, 24 })
        {
            Stands($"a title of {letters} letters", "Text", new string('m', letters), 0);
        }
        using (Font text = new("Segoe UI", 11, GraphicsUnit.Pixel))
        {
            foreach (string words in new[] { "Text", "Three", "words in a line that goes on", "words in a line that goes on words in a line that goes on", new string('m', 20) })
            {
                Program.Tell($"how wide \"{words}\" is", TextRenderer.MeasureText(words, text, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width);
            }
            Program.Tell("how wide a title of 20 letters is", TextRenderer.MeasureText(new string('m', 20), SystemFonts.CaptionFont, Size.Empty, TextFormatFlags.NoPadding).Width);
        }
        Stands("a long line", goesOn, "Title", 0);
        Stands("a word past any line", new string('m', 300), "Title", 0);
        Stands("an ampersand", "Save & close", "This & that", 0);
        foreach ((string name, uint kind) in new[] { ("OK Cancel", 1u), ("Abort Retry Ignore", 2u), ("Yes No Cancel", 3u), ("Yes No", 4u), ("Retry Cancel", 5u), ("Cancel Try Continue", 6u), ("OK Help", Help), ("Yes No Cancel Help", 3 | Help) })
        {
            Stands(name, "Text", "Title", kind);
        }
        foreach ((string name, uint kind) in new[] { ("stop", Stop), ("question", Question), ("warning", Warning), ("information", Information) })
        {
            Stands(name, "Text", "Title", kind);
        }
        Stands("a warning over four lines", "One\nTwo\nThree\nFour", "Title", Warning);
        Stands("a long question", goesOn, "Title", Question | 4);
        Stands("the second is the default", "Text", "Title", 3 | Second);
        Stands("the third is the default", "Text", "Title", 3 | Third);
        Stands("a third of two", "Text", "Title", 4 | Third);
        Stands("above all", "Text", "Title", Topmost);
        Stands("to the right", "Text", "Title", RightAligned);
        Stands("from the right", "Text", "Title", RightToLeft | 4 | Warning);

        Answers("Enter", 3, _ => Key(Enter));
        Answers("Enter on the second", 3 | Second, _ => Key(Enter));
        Answers("Space", 4, _ => Key(Space));
        Answers("Escape with a Cancel", 3, _ => Key(Escape));
        Answers("Escape with OK alone", 0, _ => Key(Escape));
        Answers("Escape on Yes No", 4, _ => Key(Escape));
        Answers("Escape on Abort Retry Ignore", 2, _ => Key(Escape));
        Answers("the letter N", 3, _ => Key('N'));
        // What a Russian keyboard's N key types, in a box of English words.
        Answers("a letter that none of them marks", 3, _ => PostMessageW(GetFocus(), Character, 'т', 1));
        Answers("Tab, then Enter", 3, _ => { Key(Tab); Key(Enter); });
        Answers("right, then Enter", 3, _ => { Key(Right); Key(Enter); });
        Answers("left, then Enter", 3, _ => { Key(Left); Key(Enter); });
        Answers("closed with a Cancel", 3, box => PostMessageW(box, SystemCommand, 0xF060, 0));
        Answers("closed with OK alone", 0, box => PostMessageW(box, SystemCommand, 0xF060, 0));
        Answers("closed on Yes No", 4, box => PostMessageW(box, SystemCommand, 0xF060, 0));
        Answers("told to close on Yes No", 4, box => PostMessageW(box, Close, 0, 0));
        Answers("a click on No", 3, box => PostMessageW(GetDlgItem(box, 7), Click, 0, 0));
        Answers("a command no button has", 3, box => PostMessageW(box, Command, 5, 0));
        Answers("Quit while it is up", 3, _ => PostQuitMessage(5));
        Program.Tell("its owner after that", $"enabled {IsWindowEnabled(owner)}");
        EnableWindow(owner, 1);
        MSG quit;
        Program.Tell("Quit after it", PeekMessageW(&quit, 0, 0x12, 0x12, 1) != 0 ? $"still told {quit.W}" : "gone");

        int within = -1;
        Up("Text", "Title", 0, owner, box =>
        {
            within = IsWindowEnabled(owner);
            EndDialog(box, 1);
        });
        Program.Tell("its owner takes the keys", $"while it is up {within}, after it {IsWindowEnabled(owner)}, in front after it {GetActiveWindow() == owner}");
        EnableWindow(owner, 0);
        Up("Text", "Title", 0, owner, box => EndDialog(box, 1));
        Program.Tell("an owner disabled before", $"after it {IsWindowEnabled(owner)}");
        DestroyWindow(owner);
        Program.Tell("an owner that is gone", Up("Text", "Title", 0, owner, box => EndDialog(box, 1)));
    }
}
