using System.Runtime.InteropServices;
using System.Text;

namespace Win32Asks;

/// <summary>Windows' functions of one byte a letter (their names end in A), as programs reach them that hand over an address and take the text apart themselves: what is written there,
/// how much of it, and nothing behind the room given.</summary>
internal static partial class OneByte
{
    private const string User = "user32.dll", Graphics = "gdi32.dll", Kernel = "kernel32.dll", Registry = "advapi32.dll";

    /// <summary>What lies in a place, and behind it, before anything is written there.</summary>
    private const byte Before = (byte)'#';

    private const string Word = "Gr\u00FC\u00DFe", OwnKey = @"Software\Win32AsksOneByte";

    [LibraryImport(Kernel, EntryPoint = "GetPrivateProfileSectionNamesA")]
    private static partial uint SectionNames(nint into, uint room, nint file);

    [LibraryImport(Kernel, EntryPoint = "GetPrivateProfileSectionA")]
    private static partial uint Section(nint section, nint into, uint room, nint file);

    [LibraryImport(Kernel, EntryPoint = "GetPrivateProfileStringA")]
    private static partial uint Value(nint section, nint key, nint otherwise, nint into, uint room, nint file);

    [LibraryImport(Kernel, EntryPoint = "GetPrivateProfileIntA")]
    private static partial uint Number(nint section, nint key, int otherwise, nint file);

    [LibraryImport(Kernel, EntryPoint = "WritePrivateProfileSectionA")]
    private static partial int WriteSection(nint section, nint lines, nint file);

    [LibraryImport(Kernel, EntryPoint = "lstrlenA")]
    private static partial int Length(nint text);

    [LibraryImport(Kernel, EntryPoint = "GetComputerNameA")]
    private static partial int ComputerName(nint into, ref int room);

    [LibraryImport(User, EntryPoint = "CreateWindowExA")]
    private static partial nint Create(uint extended, nint kind, nint name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport(User)]
    private static partial int DestroyWindow(nint window);

    [LibraryImport(User, EntryPoint = "GetWindowTextA")]
    private static partial int WindowText(nint window, nint into, int room);

    [LibraryImport(User, EntryPoint = "SetWindowTextA")]
    private static partial int Name(nint window, nint text);

    [LibraryImport(User, EntryPoint = "GetClassNameA")]
    private static partial int ClassName(nint window, nint into, int room);

    [LibraryImport(User, EntryPoint = "GetDlgItemTextA")]
    private static partial uint ItemText(nint window, int id, nint into, int room);

    [LibraryImport(User, EntryPoint = "SendMessageA")]
    private static partial nint Send(nint window, uint message, nint w, nint l);

    [LibraryImport(User, EntryPoint = "SendMessageW")]
    private static partial nint SendWide(nint window, uint message, nint w, nint l);

    [LibraryImport(User)]
    private static partial nint CreatePopupMenu();

    [LibraryImport(User)]
    private static partial int DestroyMenu(nint menu);

    [LibraryImport(User, EntryPoint = "AppendMenuA")]
    private static partial int Append(nint menu, uint how, nint id, nint text);

    [LibraryImport(User, EntryPoint = "GetMenuStringA")]
    private static partial int MenuText(nint menu, uint item, nint into, int room, uint how);

    [LibraryImport(User, EntryPoint = "GetMenuItemInfoA")]
    private static partial int MenuItem(nint menu, uint item, int byPlace, nint into);

    [LibraryImport(User, EntryPoint = "RegisterClipboardFormatA")]
    private static partial uint Register(nint name);

    [LibraryImport(User, EntryPoint = "GetClipboardFormatNameA")]
    private static partial int FormatName(uint format, nint into, int room);

    [LibraryImport(User, EntryPoint = "SystemParametersInfoA")]
    private static partial int Parameters(uint action, uint parameter, nint into, uint update);

    [LibraryImport(User)]
    private static partial nint MonitorFromWindow(nint window, uint otherwise);

    [LibraryImport(User, EntryPoint = "GetMonitorInfoA")]
    private static partial int Monitor(nint monitor, nint into);

    [LibraryImport(Graphics, EntryPoint = "CreateFontIndirectA")]
    private static partial nint Font(nint described);

    [LibraryImport(Graphics, EntryPoint = "GetObjectA")]
    private static partial int ObjectOf(nint handle, int room, nint into);

    [LibraryImport(Graphics, EntryPoint = "GetTextFaceA")]
    private static partial int Face(nint context, int room, nint into);

    [LibraryImport(Graphics, EntryPoint = "GetTextMetricsA")]
    private static partial int Metrics(nint context, nint into);

    [LibraryImport(Graphics, EntryPoint = "GetTextExtentPoint32A")]
    private static partial int Extent(nint context, nint text, int length, out long size);

    [LibraryImport(Graphics, EntryPoint = "GetTextExtentPoint32W", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int ExtentWide(nint context, string text, int length, out long size);

    [LibraryImport(Graphics)]
    private static partial nint CreateCompatibleDC(nint context);

    [LibraryImport(Graphics)]
    private static partial int DeleteDC(nint context);

    [LibraryImport(Graphics)]
    private static partial nint SelectObject(nint context, nint chosen);

    [LibraryImport(Graphics)]
    private static partial int DeleteObject(nint made);

    [LibraryImport(Registry, EntryPoint = "RegCreateKeyExA")]
    private static partial int CreateKey(nint key, nint name, int reserved, nint kind, int options, int access, nint security, out nint made, out int how);

    [LibraryImport(Registry, EntryPoint = "RegSetValueExA")]
    private static partial int SetValue(nint key, nint name, int reserved, int kind, nint data, int length);

    [LibraryImport(Registry, EntryPoint = "RegQueryValueExA")]
    private static partial int GetValue(nint key, nint name, nint reserved, out int kind, nint data, ref int length);

    [LibraryImport(Registry, EntryPoint = "RegEnumValueA")]
    private static partial int EachValue(nint key, int index, nint name, ref int room, nint reserved, out int kind, nint data, ref int length);

    [LibraryImport(Registry, EntryPoint = "RegEnumKeyExA")]
    private static partial int EachKey(nint key, int index, nint name, ref int room, nint reserved, nint kind, nint kindRoom, nint written);

    [LibraryImport(Registry)]
    private static partial int RegCloseKey(nint key);

    public static void Ask()
    {
        Files();
        WindowsOwn();
        Lists();
        Menus();
        Fonts();
        Values();
    }

    /// <summary>Lends a text for a call, a letter a byte.</summary>
    private static T With<T>(string? text, Func<nint, T> asks)
    {
        if (text is null)
        {
            return asks(0);
        }
        byte[] bytes = [.. Encoding.Latin1.GetBytes(text), 0, 0];
        nint at = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, at, bytes.Length);
        T told = asks(at);
        Marshal.FreeHGlobal(at);
        return told;
    }

    /// <summary>Has a place of just so many bytes written to, with as many again behind it that are to stay: what was answered, what lies there, and whether those did.</summary>
    private static string Written(int room, Func<nint, string> asks, byte[]? begins = null)
    {
        int behind = Math.Max(64, room * 2);
        byte[] bytes = new byte[room + behind];
        Array.Fill(bytes, Before);
        begins?.CopyTo(bytes, 0);
        nint at = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, at, bytes.Length);
        string told = asks(at);
        Marshal.Copy(at, bytes, 0, bytes.Length);
        Marshal.FreeHGlobal(at);
        return $"{told} {Shown(bytes.AsSpan(0, room))}{(bytes.AsSpan(room).IndexOfAnyExcept(Before) < 0 ? string.Empty : ", and behind it")}";
    }

    private static string Shown(ReadOnlySpan<byte> bytes) => string.Concat(bytes.ToArray().Select(each => each is > 32 and < 127 and not (byte)'|' ? ((char)each).ToString() : each == 0 ? "|" : $"<{each:X2}>"));

    private static void Files()
    {
        string folder = Directory.CreateTempSubdirectory("onebyte-").FullName, file = Path.Combine(folder, "own.ini");
        try
        {
            File.WriteAllBytes(file, Encoding.Latin1.GetBytes($"[First]\r\nplain=words\r\nown={Word}\r\nnumber=42\r\n[{Word}]\r\nx=1\r\n"));
            foreach (int room in new[] { 0, 1, 2, 5, 12, 13, 14, 20 })
            {
                Program.Tell($"file: the sections' names in {room}", With(file, of => Written(room, at => $"{SectionNames(at, (uint)room, of)}")));
                Program.Tell($"file: a value in {room}", With(file, of => With("First", section => With("own", key => With("none", none => Written(room, at => $"{Value(section, key, none, at, (uint)room, of)}"))))));
            }
            foreach (int room in new[] { 0, 3, 32, 33, 34, 40 })
            {
                Program.Tell($"file: a section in {room}", With(file, of => With("First", section => Written(room, at => $"{Section(section, at, (uint)room, of)}"))));
            }
            Program.Tell("file: a number", With(file, of => With("First", section => With("number", key => $"{Number(section, key, 7, of)}"))));
            Program.Tell("file: a section written", With(file, of => With("New", section => With($"a={Word}\0b=2\0", lines => $"{WriteSection(section, lines, of)}"))) + " " + Shown(File.ReadAllBytes(file)[^22..]));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
        Program.Tell("a text's length", With(Word, text => $"{Length(text)}"));
        int had = 1;
        string few = Written(1, at => $"{ComputerName(at, ref had)}");
        Program.Tell("the computer's name in 1", $"{few}, needs {(had == Environment.MachineName.Length + 1 ? "its length and an end" : "something else")}");
    }

    private static void WindowsOwn()
    {
        const uint GetText = 0xD, SetText = 0xC, GetLine = 0xC4, ReplaceSel = 0xC2, SetSel = 0xB1;
        const uint Child = 0x40000000, Lines = 0x4;
        nint top = With("Static", kind => With(Word, name => Create(0, kind, name, 0, 0, 0, 200, 100, 0, 0, 0, 0)));
        nint box = With("Edit", kind => With("one\r\ntwo", name => Create(0, kind, name, Child | Lines, 0, 0, 100, 50, top, 7, 0, 0)));
        try
        {
            foreach (int room in new[] { 0, 1, 3, 5, 6, 12 })
            {
                Program.Tell($"window: its text in {room}", Written(room, at => $"{WindowText(top, at, room)}"));
                Program.Tell($"window: its text by a message in {room}", Written(room, at => $"{Send(top, GetText, room, at)}"));
                Program.Tell($"window: its class in {room}", Written(room, at => $"{ClassName(top, at, room)}"));
                Program.Tell($"window: an item's text in {room}", Written(room, at => $"{ItemText(top, 7, at, room)}"));
            }
            foreach (int room in new[] { 2, 3, 4, 8 })
            {
                Program.Tell($"window: a line in {room}", Written(room, at => $"{Send(box, GetLine, 1, at)}", [(byte)room, 0]));
            }
            Program.Tell("window: named", $"{With("\u00C4rger", text => Name(top, text))} {Written(8, at => $"{WindowText(top, at, 8)}")}");
            Program.Tell("window: named by a message", $"{With(Word, text => Send(top, SetText, 0, text))} {Written(8, at => $"{WindowText(top, at, 8)}")}");
            Send(box, SetSel, 0, 3);
            With("\u00E4", text => Send(box, ReplaceSel, 0, text));
            Program.Tell("window: what is chosen replaced", Written(9, at => $"{WindowText(box, at, 9)}"));
        }
        finally
        {
            DestroyWindow(top);
        }
    }

    private static void Lists()
    {
        const uint Child = 0x40000000;
        nint top = With("Static", of => Create(0, of, 0, 0, 0, 0, 200, 200, 0, 0, 0, 0));
        foreach ((string kind, uint add, uint find, uint text, uint length, uint drawn) in new[] { ("ListBox", 0x180u, 0x18Fu, 0x189u, 0x18Au, 0x10u), ("ComboBox", 0x143u, 0x14Cu, 0x148u, 0x149u, 0x13u) })
        {
            nint list = With(kind, of => Create(0, of, 0, Child, 0, 0, 100, 100, top, 1, 0, 0)), own = With(kind, of => Create(0, of, 0, Child | drawn, 0, 0, 100, 100, top, 2, 0, 0));
            try
            {
                Program.Tell($"{kind}: added", $"{With("one", each => Send(list, add, 0, each))} {With(Word, each => Send(list, add, 0, each))}");
                Program.Tell($"{kind}: found", $"{With("Gr\u00FC", each => Send(list, find, -1, each))}");
                Program.Tell($"{kind}: an item", Written((int)Send(list, length, 1, 0) + 1, at => $"{Send(list, text, 1, at)}"));
                Program.Tell($"{kind}: one that isn't there", Written(4, at => $"{Send(list, text, 9, at)}"));
                // One the program draws itself, which keeps a number for each item.
                Program.Tell($"{kind}: a number", $"{Send(own, add, 0, 0x12345)} {Written(8, at => $"{Send(own, text, 0, at)}")}");
            }
            finally
            {
                DestroyWindow(list);
                DestroyWindow(own);
            }
        }
        DestroyWindow(top);
    }

    private static void Menus()
    {
        nint menu = CreatePopupMenu();
        Program.Tell("menu: added", $"{With(Word, text => Append(menu, 0, 5, text))} {With("two", text => Append(menu, 0, 6, text))} {Append(menu, 0x800, 0, 0)}");
        foreach (int room in new[] { 1, 3, 6, 9 })
        {
            Program.Tell($"menu: an item's text in {room}", Written(room, at => $"{MenuText(menu, 5, at, room, 0)}"));
            Program.Tell($"menu: all of an item in {room}", Written(room, at =>
            {
                // MENUITEMINFO, asked for its text (MIIM_STRING).
                const int Size = 80, TextAt = 56, LengthAt = 64;
                nint item = Marshal.AllocHGlobal(Size);
                Marshal.Copy(new byte[Size], 0, item, Size);
                Marshal.WriteInt32(item, Size);
                Marshal.WriteInt32(item, 4, 0x40);
                Marshal.WriteIntPtr(item, TextAt, at);
                Marshal.WriteInt32(item, LengthAt, room);
                string told = $"{MenuItem(menu, 0, 1, item)} {Marshal.ReadInt32(item, LengthAt)} {(Marshal.ReadIntPtr(item, TextAt) == at ? "its place" : "another place")}";
                Marshal.FreeHGlobal(item);
                return told;
            }));
        }
        DestroyMenu(menu);
        uint format = With("Win32Asks \u00E4", Register);
        foreach (int room in new[] { 1, 5, 12, 20 })
        {
            Program.Tell($"format: its name in {room}", Written(room, at => $"{FormatName(format, at, room)}"));
        }
    }

    private static void Fonts()
    {
        const int Described = 60, NameAt = 28, Measured = 56, LettersAt = 44;
        byte[] asked = new byte[Described];
        BitConverter.TryWriteBytes(asked, -20);
        BitConverter.TryWriteBytes(asked.AsSpan(16), 700);
        Encoding.ASCII.GetBytes("Arial").CopyTo(asked, NameAt);
        nint given = Marshal.AllocHGlobal(Described);
        Marshal.Copy(asked, 0, given, Described);
        nint font = Font(given), context = CreateCompatibleDC(0), was = SelectObject(context, font);
        Marshal.FreeHGlobal(given);
        Program.Tell("font: how large", $"{ObjectOf(font, 0, 0)}");
        foreach (int room in new[] { 4, 30, 60, 92 })
        {
            Program.Tell($"font: in {room}", Written(room, at => $"{ObjectOf(font, room, at)}"));
        }
        foreach (int room in new[] { 1, 3, 6, 9 })
        {
            Program.Tell($"font: its face in {room}", Written(room, at => $"{Face(context, room, at)}"));
        }
        byte[] letters = new byte[4];
        string measured = Written(Measured, at =>
        {
            string told = $"{Metrics(context, at)}";
            Marshal.Copy(at + LettersAt, letters, 0, letters.Length);
            return told;
        });
        Program.Tell("font: its measures", $"{measured[0]} {Convert.ToHexString(letters)}{(measured.EndsWith("behind it", StringComparison.Ordinal) ? ", and behind it" : string.Empty)}");
        Program.Tell("font: a text measured", $"{With(Word, text => Extent(context, text, 5, out long one) + (ExtentWide(context, Word, 5, out long two) == 1 && one == two ? " as the other" : " otherwise"))}");
        SelectObject(context, was);
        DeleteDC(context);
        DeleteObject(font);

        // NONCLIENTMETRICSA without its newest part, and with it.
        foreach (int room in new[] { 340, 344 })
        {
            byte[] says = BitConverter.GetBytes(room);
            string told = Written(room, at => $"{Parameters(0x29, (uint)room, at, 0)} {Marshal.ReadInt32(at)} {string.Join(' ', new[] { 24, 92, 160, 220, 280 }.Select(each => Marshal.PtrToStringAnsi(at + each + NameAt)))}", says);
            Program.Tell($"what frames are drawn with, in {room}", $"{told[..told.LastIndexOf(' ')]}{(told.EndsWith("behind it", StringComparison.Ordinal) ? ", and behind it" : string.Empty)}");
        }
        foreach (int room in new[] { 40, 72 })
        {
            string told = Written(room, at => $"{Monitor(MonitorFromWindow(0, 1), at)}", BitConverter.GetBytes(room));
            Program.Tell($"the screen in {room}", $"{told[0]} {(room == 72 ? told[told.IndexOf('\\', StringComparison.Ordinal)..] : string.Empty)}{(told.EndsWith("behind it", StringComparison.Ordinal) ? ", and behind it" : string.Empty)}");
        }
    }

    /// <summary>Under a key of its own, which is gone afterwards.</summary>
    private static void Values()
    {
        const int Text = 1, Bytes = 3, Number = 4, Several = 7, All = 0xF003F;
        nint user = unchecked((int)0x80000001);
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(OwnKey, throwOnMissingSubKey: false);
        nint key = 0;
        try
        {
            Program.Tell("registry: a key made", $"{With(OwnKey, name => CreateKey(user, name, 0, 0, 0, All, 0, out key, out _))}");
            Program.Tell("registry: a key in it", $"{With("K\u00E4se", name => CreateKey(key, name, 0, 0, 0, All, 0, out nint made, out _) + RegCloseKey(made))}");
            Program.Tell("registry: kept", string.Join(' ', With("t\u00E4xt", name => With(Word, data => SetValue(key, name, 0, Text, data, 6))), With("all", name => With("one\0t\u00FC\0", data => SetValue(key, name, 0, Several, data, 8))),
                With("bytes", name => With("abcd", data => SetValue(key, name, 0, Bytes, data, 4))), With("number", name => With("\x1\0\0\0", data => SetValue(key, name, 0, Number, data, 4)))));
            using (Microsoft.Win32.RegistryKey read = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(OwnKey)!)
            {
                Program.Tell("registry: as two bytes a letter", Shown(Encoding.Latin1.GetBytes($"{read.GetValue("t\u00E4xt")} {string.Join(',', (string[])read.GetValue("all")!)} {read.GetValue("number")} {string.Join(',', read.GetSubKeyNames())}")));
            }
            foreach ((string name, int room) in new[] { ("t\u00E4xt", 0), ("t\u00E4xt", 3), ("t\u00E4xt", 6), ("t\u00E4xt", 9), ("all", 8), ("bytes", 2), ("bytes", 4), ("none", 4) })
            {
                Program.Tell($"registry: {name.Replace('\u00E4', 'a')} in {room}", With(name, of => Written(room, at => Told(at, room, of))));
            }
            Program.Tell("registry: how long a text is", With("t\u00E4xt", of => Told(0, 50, of)));
            foreach ((int nameRoom, int room) in new[] { (4, 9), (5, 9), (5, 3) })
            {
                int length = nameRoom, data = room;
                Program.Tell($"registry: the first value, its name in {nameRoom}, it in {room}",
                    Written(nameRoom, name => Written(room, at => $"{EachValue(key, 0, name, ref length, 0, out int kind, at, ref data)}") + $" {(length, data)}"));
            }
            foreach (int room in new[] { 4, 5, 9 })
            {
                int length = room;
                Program.Tell($"registry: the first key's name in {room}", Written(room, name => $"{EachKey(key, 0, name, ref length, 0, 0, 0, 0)} {length}"));
            }
        }
        finally
        {
            _ = RegCloseKey(key);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(OwnKey, throwOnMissingSubKey: false);
        }

        string Told(nint at, int room, nint name)
        {
            int length = room, told = GetValue(key, name, 0, out int kind, at, ref length);
            return told == 2 ? "2" : $"{told} {kind} {length}";
        }
    }
}
