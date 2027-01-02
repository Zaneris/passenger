using System.Globalization;
using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>The dialogs for a color and a font: what stands in them under each flag, by the numbers a program's hook finds it by, what the hook
/// hears, and what the program is given once a person has chosen. What they look like is each system's own.</summary>
internal static unsafe class Choosers
{
    private const uint InitDialog = 0x110, Command = 0x111, SetText = 0xC, CloseMessage = 0x10, GetCount = 0x146, GetCurSel = 0x147, GetItemText = 0x148, SetCurSel = 0x14E, GetItemData = 0x150, FindExact = 0x158, GetCheck = 0xF0, Click = 0xF5;
    private const int OkId = 1, CancelId = 2;

    /// <summary>Flags of a color's dialog (CC_) and of a font's (CF_).</summary>
    private const uint RgbInit = 0x1, FullOpen = 0x2, PreventFullOpen = 0x4, ShowsHelp = 0x8, ColorHook = 0x10, SolidColor = 0x80, AnyColor = 0x100;

    private const uint ScreenFonts = 0x1, FontHelp = 0x4, FontHook = 0x8, InitToFont = 0x40, UsesStyle = 0x80, Effects = 0x100, Applies = 0x200, AnsiOnly = 0x400, NoSimulations = 0x1000, LimitSize = 0x2000, FixedOnly = 0x4000,
        MustExist = 0x10000, ScalableOnly = 0x20000, TrueTypeOnly = 0x40000, NoFace = 0x80000, NoStyle = 0x100000, NoSize = 0x200000, SelectScript = 0x400000, NoScript = 0x800000, NoVertical = 0x1000000;

    /// <summary>A font's dialog's own parts: the names, the styles, the sizes, the colors and the scripts, struck out, underlined, and Apply.</summary>
    private const int Names = 0x470, Looks = 0x471, Sizes = 0x472, Colors = 0x473, Scripts = 0x474, StrikeOut = 0x410, Underline = 0x411, Apply = 0x402, Help = 0x40E;

    /// <summary>A color's dialog's own parts.</summary>
    private const int Hue = 703, Saturation = 704, Light = 705, Red = 706, Green = 707, Blue = 708, AddCustom = 712, OpensWhole = 719;

    [StructLayout(LayoutKind.Sequential)]
    private struct CHOOSECOLORW { public uint Size; public nint Owner, Instance; public uint Result; public uint* Custom; public uint Flags; public nint Data, Hook; public char* Template; }

    [StructLayout(LayoutKind.Sequential)]
    private struct CHOOSEFONTW
    {
        public uint Size;
        public nint Owner, Context;
        public LOGFONTW* Font;
        public int Points;
        public uint Flags, Color;
        public nint Data, Hook;
        public char* Template;
        public nint Instance;
        public char* Style;
        public ushort Type, Padding;
        public int Least, Most;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LOGFONTW { public int Height, Width, Escapement, Orientation, Weight; public byte Italic, Underline, StrikeOut, CharSet, OutPrecision, ClipPrecision, Quality, PitchAndFamily; public fixed char Face[32]; }

    [DllImport("comdlg32")]
    private static extern int ChooseColorW(CHOOSECOLORW* asked);

    [DllImport("comdlg32")]
    private static extern int ChooseFontW(CHOOSEFONTW* asked);

    [DllImport("comdlg32")]
    internal static extern uint CommDlgExtendedError();

    [DllImport("user32")]
    internal static extern nint SendDlgItemMessageW(nint dialog, int id, uint message, nint w, nint l);

    private static readonly uint ColorOk = RegisterWindowMessageW("commdlg_ColorOK"), SetRgb = RegisterWindowMessageW("commdlg_SetRGBColor"), HelpAsked = RegisterWindowMessageW("commdlg_help");
    internal static readonly List<string> Heard = [];
    private static readonly List<nint> Found = [];
    private static nint owner, asked, up;

    /// <summary>The hook, for what else asks with a dialog; the window that owns one; and what a dialog under way was asked with, as its hook is told.</summary>
    internal static nint Hook => (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Hooked;

    internal static nint Owner => owner;

    internal static void Asks(void* with) => asked = (nint)with;

    private static Action<nint>? does;

    /// <summary>How often the hook still refuses the color chosen.</summary>
    private static int refuses;

    /// <summary>Each message box a dialog shows over itself, which is told of and agreed to.</summary>
    internal static readonly List<string> Boxed = [];

    [UnmanagedCallersOnly]
    private static nint Hooked(nint window, uint message, nint w, nint l)
    {
        if (message == InitDialog)
        {
            Heard.Add($"INITDIALOG(first {IdOf(w)}, {(l == asked ? "what was asked" : "another")})");
        }
        else if (message == ColorOk)
        {
            Heard.Add($"ColorOK({(l == asked ? "what was asked" : "another")}, {Hex(((CHOOSECOLORW*)l)->Result)})");
            return refuses-- > 0 ? 1 : 0;
        }
        else if (message == Command && (int)(w & 0xFFFF) is OkId or CancelId or Apply or Help)
        {
            Heard.Add($"COMMAND({w:X})");
        }
        return 0;
    }

    [UnmanagedCallersOnly]
    private static nint Owned(nint window, uint message, nint w, nint l)
    {
        if (message == HelpAsked)
        {
            Heard.Add($"help asked of its owner({(w == up ? "the dialog" : "another")}, {(l == asked ? "what was asked" : "another")})");
        }
        return DefWindowProcW(window, message, w, l);
    }

    private static int IdOf(nint window) => window == 0 ? 0 : (int)GetWindowLongPtrW(window, -12);

    [UnmanagedCallersOnly]
    private static int Each(nint window, nint param)
    {
        Found.Add(window);
        return 1;
    }

    [UnmanagedCallersOnly]
    private static void Tick(nint window, uint message, nint id, uint time)
    {
        nint front = GetActiveWindow();
        if (front == 0 || front == owner || Windows.ClassOf(front) != "#32770" || IsWindowVisible(front) == 0)
        {
            return;
        }
        if (does is { } look)
        {
            (does, up) = (null, front);
            look(front);
        }
        else if (front != up)
        {
            Boxed.Add($"a box over it, buttons {string.Join(' ', Enumerable.Range(1, 7).Where(each => GetDlgItem(front, each) != 0))}");
            EndDialog(front, OkId);
        }
    }

    internal static int During(Func<int> ask, Action<nint> look)
    {
        const uint Often = 30;
        (does, up) = (look, 0);
        Heard.Clear();
        Boxed.Clear();
        nint timer = SetTimer(0, 0, Often, (nint)(delegate* unmanaged<nint, uint, nint, uint, void>)&Tick);
        int answer = ask();
        KillTimer(0, timer);
        return answer;
    }

    internal static void Press(nint dialog, int id) => SendMessageW(GetDlgItem(dialog, id), Click, 0, 0);

    internal static bool IsUp(nint dialog) => IsWindow(dialog) != 0 && IsWindowVisible(dialog) != 0;

    internal static void Write(nint dialog, int id, string text)
    {
        fixed (char* words = text)
        {
            SendMessageW(GetDlgItem(dialog, id), SetText, 0, (nint)words);
        }
    }

    internal static string Text(nint dialog, int id)
    {
        const int Room = 256;
        char* text = stackalloc char[Room];
        return new string(text, 0, GetWindowTextW(GetDlgItem(dialog, id), text, Room));
    }

    /// <summary>What stands in a dialog by its numbers, each with its class and whether a person sees and can use it.</summary>
    internal static string Parts(nint dialog)
    {
        const uint Visible = 0x10000000;
        Found.Clear();
        EnumChildWindows(dialog, (nint)(delegate* unmanaged<nint, nint, int>)&Each, 0);
        return string.Join(' ', Found.Where(part => GetParent(part) == dialog && IdOf(part) is not (-1 or 0xFFFF))
            .Select(part => $"{IdOf(part)}:{Windows.ClassOf(part)}{(((uint)GetWindowLongPtrW(part, -16) & Visible) == 0 ? "-hidden" : string.Empty)}{(IsWindowEnabled(part) == 0 ? "-off" : string.Empty)}").Order(StringComparer.Ordinal));
    }

    private static string Hex(uint color) => color.ToString("X6", CultureInfo.InvariantCulture);

    private static string Mixed(nint dialog) => $"{Text(dialog, Red)} {Text(dialog, Green)} {Text(dialog, Blue)}";

    private static string Toned(nint dialog) => $"{Text(dialog, Hue)} {Text(dialog, Saturation)} {Text(dialog, Light)}";

    private static void Color(string name, uint flags, uint initial, Action<nint> look, bool tellsCustom = false)
    {
        const int CustomColors = 16;
        uint* custom = stackalloc uint[CustomColors];
        for (uint i = 0; i < CustomColors; i++)
        {
            custom[i] = 0x100000 + i;
        }
        CHOOSECOLORW choosing = new() { Size = (uint)sizeof(CHOOSECOLORW), Owner = owner, Result = initial, Custom = custom, Flags = flags | ColorHook, Hook = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Hooked };
        asked = (nint)(&choosing);
        int answer = During(() => ChooseColorW((CHOOSECOLORW*)asked), look);
        Program.Tell(name, $"answers {answer} error {CommDlgExtendedError()} color {Hex(choosing.Result)} flags {choosing.Flags:X}");
        Program.Tell($"{name}, heard", string.Join(' ', Heard));
        if (tellsCustom)
        {
            Program.Tell($"{name}, custom colors", string.Join(' ', new ReadOnlySpan<uint>(custom, CustomColors).ToArray().Select(Hex)));
        }
    }

    internal static void WindowForOwner()
    {
        const uint Shown = 0x10CF0000;
        owner = CreateWindowExW(0, "STATIC", "owner", Shown, 200, 200, 500, 400, 0, 0, 0, 0);
        SetWindowLongPtrW(owner, -4, (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Owned);
    }

    public static void AskColors()
    {
        const uint First = 0x3264C8;
        WindowForOwner();
        foreach ((string name, uint flags) in new[] { ("no flag", 0u), ("full open", FullOpen), ("never full open", PreventFullOpen), ("both", FullOpen | PreventFullOpen), ("help", ShowsHelp), ("solid", SolidColor), ("any", AnyColor) })
        {
            Color(name, flags | RgbInit, First, dialog =>
            {
                Program.Tell($"{name}, parts", Parts(dialog));
                Press(dialog, OkId);
            });
        }
        Color("not told a color to begin with", FullOpen, First, dialog =>
        {
            Program.Tell("its red, green and blue when not told", Mixed(dialog));
            Press(dialog, OkId);
        });
        Color("a color with a high byte", RgbInit | FullOpen, 0xFF000000 | First, dialog => Press(dialog, OkId));
        Color("left", RgbInit | FullOpen, First, dialog =>
        {
            Write(dialog, Red, "9");
            Press(dialog, CancelId);
        }, tellsCustom: true);
        Color("closed", RgbInit, First, dialog => PostMessageW(dialog, CloseMessage, 0, 0));
        Color("typed in red, green and blue", RgbInit | FullOpen, 0, dialog =>
        {
            Write(dialog, Red, "10");
            Write(dialog, Green, "20");
            Write(dialog, Blue, "30");
            Program.Tell("its hue, saturation and light", Toned(dialog));
            Press(dialog, OkId);
        });
        Color("typed past the most", RgbInit | FullOpen, 0, dialog =>
        {
            Write(dialog, Red, "300");
            Write(dialog, Hue, "500");
            Program.Tell("what stands there then", $"red {Text(dialog, Red)} hue {Text(dialog, Hue)}");
            Write(dialog, Green, "x7");
            Program.Tell("and in green", $"\"{Text(dialog, Green)}\"");
            Write(dialog, Blue, string.Empty);
            Program.Tell("and in blue", $"\"{Text(dialog, Blue)}\"");
            Press(dialog, OkId);
        });
        Color("added to the custom colors", RgbInit | FullOpen, First, dialog =>
        {
            Press(dialog, AddCustom);
            Write(dialog, Red, "1");
            Write(dialog, Green, "2");
            Write(dialog, Blue, "3");
            Press(dialog, AddCustom);
            Press(dialog, OkId);
        }, tellsCustom: true);
        Color("added, then left", RgbInit | FullOpen, First, dialog =>
        {
            Press(dialog, AddCustom);
            Press(dialog, CancelId);
        }, tellsCustom: true);
        Color("opened whole", RgbInit, First, dialog =>
        {
            Press(dialog, OpensWhole);
            Program.Tell("opened whole, parts", Parts(dialog));
            Press(dialog, OkId);
        });
        refuses = 1;
        Color("refused once by the hook", RgbInit, First, dialog =>
        {
            Press(dialog, OkId);
            Program.Tell("refused, still up", IsUp(dialog));
            Press(dialog, OkId);
        });
        refuses = 0;
        Color("told a color by the hook's message", RgbInit | FullOpen, 0, dialog =>
        {
            SendMessageW(dialog, SetRgb, 0, 0x0A141E);
            Program.Tell("its red, green and blue when told", Mixed(dialog));
            Press(dialog, OkId);
        });
        Color("asked for help", RgbInit | ShowsHelp, 0, dialog =>
        {
            Press(dialog, Help);
            Press(dialog, CancelId);
        });
        Conversions();
        uint* sixteen = stackalloc uint[16];
        CHOOSECOLORW wrong = new() { Size = 8, Owner = owner, Custom = sixteen };
        Program.Tell("a structure of another size", $"{ChooseColorW(&wrong)} error {CommDlgExtendedError()}");
        wrong = new CHOOSECOLORW { Size = (uint)sizeof(CHOOSECOLORW), Owner = owner, Flags = ColorHook, Custom = sixteen };
        Program.Tell("a hook that is none", $"{ChooseColorW(&wrong)} error {CommDlgExtendedError()}");
        DestroyWindow(owner);
    }

    /// <summary>Each color's hue, saturation and light as the dialog says them, and the color each three of those come to.</summary>
    private static void Conversions() => Color("counted over", RgbInit | FullOpen, 0, dialog =>
    {
        const int Colors = 120, Tones = 160, Seed = 3535;
        Random random = new(Seed);
        foreach (uint color in new uint[] { 0, 0xFFFFFF, 0x0000FF, 0x00FF00, 0xFF0000, 0x808080, 0xC0C0C0, 0x000080 }.Concat(Enumerable.Range(0, Colors).Select(_ => (uint)random.Next(0x1000000)).ToArray()))
        {
            SendMessageW(dialog, SetRgb, 0, (nint)color);
            Program.Tell($"color {Hex(color)}", Toned(dialog));
        }
        foreach ((int h, int s, int l) in Enumerable.Range(0, Tones).Select(_ => (random.Next(240), random.Next(241), random.Next(241))).ToArray())
        {
            Write(dialog, Hue, $"{h}");
            Write(dialog, Saturation, $"{s}");
            Write(dialog, Light, $"{l}");
            Program.Tell($"hue {h} saturation {s} light {l}", $"{Mixed(dialog)}, still {Toned(dialog)}");
        }
        Press(dialog, CancelId);
    });

    private static string Of(LOGFONTW font) => $"\"{new string(font.Face)}\" height {font.Height} width {font.Width} turned {font.Escapement} {font.Orientation} weight {font.Weight} italic {font.Italic} underlined {font.Underline} struck {font.StrikeOut} set {font.CharSet} "
        + $"precision {font.OutPrecision} {font.ClipPrecision} quality {font.Quality} pitch {font.PitchAndFamily}";

    private static LOGFONTW Named(string face, int height, int weight = 400, bool italic = false, byte set = 0)
    {
        LOGFONTW font = new() { Height = height, Weight = weight, Italic = (byte)(italic ? 1 : 0), CharSet = set };
        face.AsSpan().CopyTo(new Span<char>(font.Face, 32));
        return font;
    }

    private static string Row(nint dialog, int id, int at)
    {
        const int Room = 256;
        char* text = stackalloc char[Room];
        text[0] = '\0';
        SendMessageW(GetDlgItem(dialog, id), GetItemText, at, (nint)text);
        return new string(text);
    }

    private static string Rows(nint dialog, int id) => string.Join('|', Enumerable.Range(0, (int)SendDlgItemMessageW(dialog, id, GetCount, 0, 0)).Select(at => Row(dialog, id, at)));

    private static string Shows(nint dialog) => $"\"{Text(dialog, Names)}\" \"{Text(dialog, Looks)}\" \"{Text(dialog, Sizes)}\"";

    /// <summary>Chooses a row of one of its lists as a person does: the list tells the dialog of it.</summary>
    private static void ChooseAt(nint dialog, int id, int at)
    {
        const int SelectionChanged = 1;
        SendDlgItemMessageW(dialog, id, SetCurSel, at, 0);
        SendMessageW(dialog, Command, id | (SelectionChanged << 16), GetDlgItem(dialog, id));
    }

    private static bool Choose(nint dialog, int id, string text)
    {
        fixed (char* words = text)
        {
            int at = (int)SendDlgItemMessageW(dialog, id, FindExact, -1, (nint)words);
            if (at >= 0)
            {
                ChooseAt(dialog, id, at);
            }
            return at >= 0;
        }
    }

    private static void Font(string name, uint flags, LOGFONTW initial, Action<nint> look, int least = 0, int most = 0, uint color = 0, string? style = null)
    {
        const int Room = 64;
        char* styled = stackalloc char[Room];
        (style ?? string.Empty).AsSpan().CopyTo(new Span<char>(styled, Room));
        CHOOSEFONTW choosing = new()
        {
            Size = (uint)sizeof(CHOOSEFONTW), Owner = owner, Font = &initial, Flags = flags | ScreenFonts | FontHook, Color = color, Hook = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Hooked, Style = styled, Least = least, Most = most,
        };
        asked = (nint)(&choosing);
        int answer = During(() => ChooseFontW((CHOOSEFONTW*)asked), look);
        Program.Tell(name, $"answers {answer} error {CommDlgExtendedError()} {Of(initial)} points {choosing.Points} type {choosing.Type:X} color {Hex(choosing.Color)}{(style is null ? string.Empty : $" style \"{new string(styled)}\"")}");
        Program.Tell($"{name}, heard", string.Join(' ', [.. Heard, .. Boxed]));
    }

    /// <summary>A form that owns the dialogs from now on: one is dark over a window that is, which a form of a dark program is and no plain window.</summary>
    internal static Form OwnedByForm()
    {
        Form form = new() { StartPosition = FormStartPosition.Manual, ShowInTaskbar = false };
        form.Show();
        owner = form.Handle;
        return form;
    }

    /// <summary>What both dialogs look like, their client areas alone, for a person to look at: they are drawn as Windows draws its newer ones.</summary>
    public static void Pictures(string into, bool dark)
    {
        string mode = dark ? "-dark" : string.Empty;
        using Form form = OwnedByForm();
        uint* custom = stackalloc uint[16];
        custom[0] = 0x3264C8;
        foreach ((string name, uint flags) in new[] { ("chooser-color", RgbInit), ("chooser-color-open", RgbInit | FullOpen | ShowsHelp) })
        {
            CHOOSECOLORW choosing = new() { Size = (uint)sizeof(CHOOSECOLORW), Owner = owner, Result = 0x3264C8, Custom = custom, Flags = flags };
            asked = (nint)(&choosing);
            During(() => ChooseColorW((CHOOSECOLORW*)asked), dialog => Shot(dialog, Path.Combine(into, name + mode + ".png")));
        }
        LOGFONTW arial = Named("Arial", -16);
        CHOOSEFONTW font = new() { Size = (uint)sizeof(CHOOSEFONTW), Owner = owner, Font = &arial, Flags = ScreenFonts | InitToFont | Effects | Applies | FontHelp };
        asked = (nint)(&font);
        During(() => ChooseFontW((CHOOSEFONTW*)asked), dialog => Shot(dialog, Path.Combine(into, $"chooser-font{mode}.png")));
    }

    internal static void Shot(nint dialog, string file)
    {
        using (Bitmap inside = Boxes.Inside(dialog))
        {
            inside.Save(file);
        }
        PostMessageW(dialog, Command, CancelId, 0);
    }

    /// <summary>Presses OK; a dialog that stays up then, which is told, is left.</summary>
    private static void Agree(nint dialog, string name)
    {
        Press(dialog, OkId);
        if (IsUp(dialog))
        {
            Program.Tell($"{name}, still up", Shows(dialog));
            PostMessageW(dialog, Command, CancelId, 0);
        }
    }

    public static void AskFonts()
    {
        LOGFONTW arial = Named("Arial", -16);
        WindowForOwner();
        foreach ((string name, uint flags) in new[]
        {
            ("no flag", 0u), ("effects", Effects), ("apply and help", Applies | FontHelp), ("no scripts", NoScript), ("its script alone", SelectScript), ("no face, style or size", NoFace | NoStyle | NoSize), ("everything", Effects | Applies | FontHelp),
        })
        {
            Font(name, flags | InitToFont, arial, dialog =>
            {
                Program.Tell($"{name}, parts", Parts(dialog));
                Program.Tell($"{name}, shows", Shows(dialog));
                Press(dialog, OkId);
            }, color: 0x0000FF);
        }
        Font("its lists", InitToFont | Effects, arial, dialog =>
        {
            Program.Tell("the looks of Arial", Rows(dialog, Looks));
            Program.Tell("the sizes of Arial", Rows(dialog, Sizes));
            Program.Tell("the numbers of its colors", string.Join(' ', Enumerable.Range(0, (int)SendDlgItemMessageW(dialog, Colors, GetCount, 0, 0)).Select(at => Hex((uint)SendDlgItemMessageW(dialog, Colors, GetItemData, at, 0)))));
            Program.Tell("the color chosen first", SendDlgItemMessageW(dialog, Colors, GetCurSel, 0, 0));
            Press(dialog, OkId);
        });
        Font("not told a font to begin with", Effects, default, dialog =>
        {
            Program.Tell("what it shows when not told", Shows(dialog));
            Agree(dialog, "not told a font to begin with");
        });
        foreach ((string look, string points) in new[] { ("Regular", "8"), ("Bold", "10"), ("Italic", "11"), ("Bold Italic", "12"), ("Bold", "8.25"), ("Regular", "9.75"), ("Regular", "72"), ("Regular", "1"), ("Regular", "0"), ("Regular", "-4"), ("Regular", "ten"), ("Regular", ""), ("Regular", "1638"), ("Regular", "5000") })
        {
            string name = $"Arial {look} {points}";
            Font(name, InitToFont, Named("Times New Roman", -13), dialog =>
            {
                Program.Tell($"{name}, is there", $"{Choose(dialog, Names, "Arial")} {Choose(dialog, Looks, look)}");
                Write(dialog, Sizes, points);
                Agree(dialog, name);
            });
        }
        Font("struck, underlined and of the tenth color", InitToFont | Effects, arial, dialog =>
        {
            const int Tenth = 9;
            Press(dialog, StrikeOut);
            Press(dialog, Underline);
            ChooseAt(dialog, Colors, Tenth);
            Press(dialog, OkId);
        });
        LOGFONTW drawn = arial;
        (drawn.Underline, drawn.StrikeOut) = (1, 1);
        Font("struck and underlined to begin with", InitToFont | Effects, drawn, dialog =>
        {
            Program.Tell("its boxes", $"{SendDlgItemMessageW(dialog, StrikeOut, GetCheck, 0, 0)} {SendDlgItemMessageW(dialog, Underline, GetCheck, 0, 0)}");
            Press(dialog, OkId);
        }, color: 0x123456);
        foreach ((int least, int most, string points) in new[] { (8, 20, "12"), (8, 20, "7"), (8, 20, "21"), (0, 20, "21"), (10, 0, "9"), (20, 10, "15") })
        {
            string name = $"held to {least} to {most}, {points}";
            Font(name, InitToFont | LimitSize, arial, dialog =>
            {
                Program.Tell($"{name}, the sizes", Rows(dialog, Sizes));
                Write(dialog, Sizes, points);
                Agree(dialog, name);
            }, least, most);
        }
        foreach ((string name, uint flags) in new[] { ("a face that isn't there", 0u), ("a face that isn't there and must be", MustExist) })
        {
            Font(name, InitToFont | flags, arial, dialog =>
            {
                Write(dialog, Names, "No such face");
                Agree(dialog, name);
            });
        }
        foreach ((string name, uint flags) in new[] { ("all", 0u), ("of one width", FixedOnly), ("no upright ones", NoVertical), ("scalable", ScalableOnly), ("TrueType", TrueTypeOnly), ("no symbols", AnsiOnly) })
        {
            Font($"faces {name}", InitToFont | flags, arial, dialog =>
            {
                string[] rows = Rows(dialog, Names).Split('|');
                Program.Tell($"faces {name}, which", string.Join(' ', new[] { "Arial", "Courier New", "Consolas", "@SimSun", "Wingdings", "Courier", "Segoe UI", "Segoe UI Semibold" }.Select(face => $"{face}:{(rows.Contains(face) ? "there" : "not")}")));
                Program.Tell($"faces {name}, in order", rows.SequenceEqual(rows.Order(StringComparer.CurrentCultureIgnoreCase)));
                Press(dialog, CancelId);
            });
        }
        Font("applied", InitToFont | Applies, arial, dialog =>
        {
            const uint GetFontNow = 0x401, SetFontNow = 0x465;
            Choose(dialog, Looks, "Bold");
            Press(dialog, Apply);
            LOGFONTW now = default, given = Named("Courier New", -20, 700, italic: true);
            SendMessageW(dialog, GetFontNow, 0, (nint)(&now));
            Program.Tell("the font it has now", Of(now));
            SendMessageW(dialog, SetFontNow, 0, (nint)(&given));
            Program.Tell("after it is given one", Shows(dialog));
            Press(dialog, OkId);
        });
        Font("asked for help", InitToFont | FontHelp, arial, dialog =>
        {
            Press(dialog, Help);
            Press(dialog, CancelId);
        });
        Font("left", InitToFont, arial, dialog =>
        {
            Choose(dialog, Looks, "Bold");
            Press(dialog, CancelId);
        });
        Font("by its style's name", UsesStyle | InitToFont, arial, dialog => Press(dialog, OkId), style: "Bold Italic");
        Font("no simulations", InitToFont | NoSimulations, arial, dialog => Press(dialog, OkId));
        foreach (LOGFONTW given in new[] { Named("Arial", 16), Named("Arial", 0), Named("No such face", -16), Named("Segoe UI", -12, 600), Named("Courier New", -13, 700), Named("Arial", -16, 550, italic: true), Named("Symbol", -16, set: 2), Named("Arial", -16, set: 204) })
        {
            string name = $"begun with {Of(given)}";
            Font(name, InitToFont, given, dialog =>
            {
                Program.Tell($"{name}, shows", Shows(dialog));
                Agree(dialog, name);
            });
        }
        CHOOSEFONTW wrong = new() { Size = 8, Owner = owner, Font = &arial };
        Program.Tell("a structure of another size", $"{ChooseFontW(&wrong)} error {CommDlgExtendedError()}");
        wrong = new CHOOSEFONTW { Size = (uint)sizeof(CHOOSEFONTW), Owner = owner, Font = &arial, Flags = ScreenFonts | FontHook };
        Program.Tell("a hook that is none", $"{ChooseFontW(&wrong)} error {CommDlgExtendedError()}");
        DestroyWindow(owner);
    }
}
