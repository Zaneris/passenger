using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>The keys of a dialog, which a program's own loop hands to IsDialogMessage: where the focus goes from each control, what is pressed, and what is
/// left to the control itself. The window that holds them is a plain one, as such a loop may name any.</summary>
internal static unsafe class DialogKeys
{
    private const uint KeyDown = 0x100, KeyUp = 0x101, Character = 0x102, SystemKeyDown = 0x104, SystemCharacter = 0x106, Command = 0x111, Tab = 0x10000, Group = 0x20000, Child = 0x40000000, Visible = 0x10000000, Off = 0x08000000;

    /// <summary>What a key's own kind of message holds besides its number: with Alt, and let go.</summary>
    private const nint WithAlt = 0x20000000;

    private static readonly List<string> Heard = [];
    private static nint holder;

    [DllImport("user32")]
    private static extern int IsDialogMessageW(nint dialog, MSG* message);

    [DllImport("user32")]
    private static extern nint GetNextDlgTabItem(nint dialog, nint from, int back);

    [DllImport("user32")]
    private static extern nint GetNextDlgGroupItem(nint dialog, nint from, int back);

    [DllImport("user32")]
    private static extern nint SendDlgItemMessageW(nint dialog, int id, uint message, nint w, nint l);

    [DllImport("user32")]
    private static extern uint GetDlgItemInt(nint dialog, int id, int* read, int signed);

    [DllImport("user32")]
    private static extern int SetDlgItemInt(nint dialog, int id, uint number, int signed);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern int SetDlgItemTextW(nint dialog, int id, string text);

    [UnmanagedCallersOnly]
    private static nint Holds(nint window, uint message, nint w, nint l)
    {
        if (message == Command)
        {
            Heard.Add($"COMMAND({w >> 16 & 0xFFFF:X}:{w & 0xFFFF})");
        }
        return DefWindowProcW(window, message, w, l);
    }

    private static int IdOf(nint window) => window == 0 ? 0 : (int)GetWindowLongPtrW(window, -12);

    private static nint Add(string type, string text, int id, uint style, int at) => CreateWindowExW(0, type, text, style | Child | Visible, 10, 10 + (at * 24), 160, 22, holder, id, 0, 0);

    private static void Key(string name, int from, uint message, int key, nint held = 0, bool shift = false)
    {
        const int Shift = 0x10, Down = 0x80, Keys = 256;
        byte* state = stackalloc byte[Keys];
        GetKeyboardState(state);
        state[Shift] = (byte)(shift ? Down : 0);
        SetKeyboardState(state);
        SetFocus(GetDlgItem(holder, from));
        Heard.Clear();
        MSG told = new() { Hwnd = GetFocus(), Message = message, W = key, L = 1 | held };
        int answer = IsDialogMessageW(holder, &told);
        state[Shift] = 0;
        SetKeyboardState(state);
        Program.Tell($"{name} from {from}", $"{answer}, then {IdOf(GetFocus())} {string.Join(' ', Heard)}".TrimEnd());
        MSG left;
        while (PeekMessageW(&left, holder, KeyDown, SystemCharacter + 3, 1) != 0)
        {
        }
    }

    public static void Ask()
    {
        const int Ok = 1, Cancel = 2, First = 10, Second = 11, Radio = 20, Words = 30, Lines = 31, Named = 32, Disabled = 40, Hidden = 41, List = 50, Combo = 51;
        const uint DefaultPush = 1, RadioButton = 9, Multiline = 0x1004, WantsReturn = 0x1000, DropDownList = 3, Edge = 0x800000;
        const int TabKey = 9, Enter = 13, Escape = 27, Space = 32, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28;
        holder = CreateWindowExW(0, "STATIC", "holder", 0x10CF0000, 200, 200, 400, 500, 0, 0, 0, 0);
        SetWindowLongPtrW(holder, -4, (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&Holds);
        Add("Button", "&First", First, Tab | Group, 0);
        Add("Button", "&Second", Second, Tab, 1);
        for (int i = 0; i < 3; i++)
        {
            Add("Button", $"Radio &{i + 1}", Radio + i, RadioButton | (i == 0 ? Tab | Group : 0), 2 + i);
        }
        Add("Edit", "words", Words, Tab | Group | Edge, 5);
        Add("Edit", "lines", Lines, Tab | Edge | (Multiline & ~WantsReturn), 6);
        Add("Static", "&Named", 0xFFFF, 0, 7);
        Add("Edit", "named", Named, Tab | Edge, 8);
        Add("Button", "&Off", Disabled, Tab | Off, 9);
        ShowWindow(Add("Button", "&Hidden", Hidden, Tab, 10), 0);
        nint list = Add("ListBox", string.Empty, List, Tab | Edge, 11), combo = Add("ComboBox", string.Empty, Combo, Tab | DropDownList, 12);
        foreach (string row in new[] { "a", "b", "c" })
        {
            fixed (char* words = row)
            {
                SendMessageW(list, 0x180, 0, (nint)words);
                SendMessageW(combo, 0x143, 0, (nint)words);
            }
        }
        Add("Button", "OK", Ok, Tab | Group | DefaultPush, 13);
        Add("Button", "Cancel", Cancel, Tab, 14);
        int[] all = [First, Second, Radio, Radio + 1, Radio + 2, Words, Lines, Named, List, Combo, Ok, Cancel];
        foreach (int from in all)
        {
            Key("Tab", from, KeyDown, TabKey);
            Key("Shift+Tab", from, KeyDown, TabKey, shift: true);
            foreach ((string name, int key) in new[] { ("left", Left), ("up", Up), ("right", Right), ("down", Down) })
            {
                Key(name, from, KeyDown, key);
            }
            Key("Enter", from, KeyDown, Enter);
            Key("Escape", from, KeyDown, Escape);
            Key("Space", from, KeyDown, Space);
            Key("Space let go", from, KeyUp, Space);
            Key("the letter s", from, Character, 's');
            Key("the letter n", from, Character, 'n');
            Key("Alt with S", from, SystemCharacter, 's', WithAlt);
            Key("Alt with N", from, SystemCharacter, 'n', WithAlt);
            Key("Alt with O", from, SystemCharacter, 'o', WithAlt);
            Key("Alt with X", from, SystemCharacter, 'x', WithAlt);
            Program.Tell($"tab item after {from}", $"{IdOf(GetNextDlgTabItem(holder, GetDlgItem(holder, from), 0))}, before it {IdOf(GetNextDlgTabItem(holder, GetDlgItem(holder, from), 1))}");
            Program.Tell($"group item after {from}", $"{IdOf(GetNextDlgGroupItem(holder, GetDlgItem(holder, from), 0))}, before it {IdOf(GetNextDlgGroupItem(holder, GetDlgItem(holder, from), 1))}");
        }
        Program.Tell("the first tab item", $"{IdOf(GetNextDlgTabItem(holder, 0, 0))}, the last {IdOf(GetNextDlgTabItem(holder, 0, 1))}");
        foreach (int from in all)
        {
            Program.Tell($"the button that Enter presses, from {from}", Default(from));
        }
        MSG elsewhere = new() { Hwnd = 0, Message = KeyDown, W = TabKey };
        Program.Tell("a message of no window", IsDialogMessageW(holder, &elsewhere));
        elsewhere = new MSG { Hwnd = holder, Message = 0x401 };
        Program.Tell("a message that is no key", IsDialogMessageW(holder, &elsewhere));
        Program.Tell("a message to no dialog", IsDialogMessageW(0, &elsewhere));
        Program.Tell("sent to an item", $"{SendDlgItemMessageW(holder, List, 0x18B, 0, 0)}, to none {SendDlgItemMessageW(holder, 999, 0x18B, 0, 0)}");
        foreach (string text in new[] { "12", " 12", "12 ", "-5", "+5", "x", "", "12a", "4294967295", "4294967296", "2147483648", "-2147483648" })
        {
            SetDlgItemTextW(holder, Words, text);
            int read, plainRead;
            uint signed = GetDlgItemInt(holder, Words, &read, 1), plain = GetDlgItemInt(holder, Words, &plainRead, 0);
            Program.Tell($"the number of \"{text}\"", $"{(int)signed} {read}, without a sign {plain} {plainRead}");
        }
        char* number = stackalloc char[32];
        foreach ((uint value, int signed) in new[] { (7u, 0), (0xFFFFFFFFu, 0), (0xFFFFFFFFu, 1) })
        {
            SetDlgItemInt(holder, Words, value, signed);
            Program.Tell($"{value} written with {signed}", new string(number, 0, GetWindowTextW(GetDlgItem(holder, Words), number, 32)));
        }
        // A combo box whose list always stands open, as a font's dialog has three of.
        const int Open = 52;
        const uint Simple = 1;
        nint open = CreateWindowExW(0, "ComboBox", string.Empty, Child | Visible | Tab | Group | Simple, 200, 10, 100, 120, holder, Open, 0, 0);
        fixed (char* row = "a")
        {
            SendMessageW(open, 0x143, 0, (nint)row);
        }
        foreach ((string name, int key) in new[] { ("Tab", TabKey), ("Enter", Enter), ("Escape", Escape), ("left", Left), ("down", Down) })
        {
            Key(name, Open, KeyDown, key);
        }
        Key("Shift+Tab", Open, KeyDown, TabKey, shift: true);
        DestroyWindow(holder);
    }

    /// <summary>Which button is drawn as the default once a control has the focus by Tab: the one that has it, or OK again.</summary>
    private static string Default(int from)
    {
        const uint GetDefault = 0x400;
        SetFocus(GetDlgItem(holder, from));
        nint asked = SendMessageW(holder, GetDefault, 0, 0);
        string look = string.Join(' ', new[] { 10, 11, 1, 2 }.Select(id => $"{id}:{GetWindowLongPtrW(GetDlgItem(holder, id), -16) & 0xF}"));
        return $"{asked:X} styles {look}";
    }
}
