using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A program that hands a function of one byte a letter a place for a text says how many bytes it has: every function that fills one in is given just that many here, with more behind
/// them that are watched. What lies there is the program's other memory, which was written over while such a function was the one of two bytes (#4015).</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class OneByteRoomTests : IDisposable
{
    private const byte Watched = 0xA5;
    private const int Behind = 4096;

    /// <summary>A text with letters that are not of ASCII, one byte each on the page, two in UTF-8.</summary>
    private const string Word = "Gr\u00FC\u00DFe";

    private readonly string folder = Directory.CreateTempSubdirectory("one-byte").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>The functions of one byte a letter that only read a text, or open a dialog a person answers.</summary>
    private static readonly string[] Reading =
    [
        "AppendMenuA", "ChooseColorA", "ChooseFontA", "CreateDCA", "CreateFontIndirectA", "CreateICA", "CreateMDIWindowA", "CreateWindowExA", "DispatchMessageA", "DrawTextA", "DrawTextExA", "ExtTextOutA",
        "ExtractAssociatedIconA", "ExtractIconExA", "FindWindowA", "FindWindowExA", "FormatMessageA", "GdipCreateFontFromLogfontA", "GetClassInfoA", "GetDriveTypeA", "GetModuleHandleA", "GetPrivateProfileIntA",
        "GetTabbedTextExtentA", "GetTextExtentExPointA", "GetTextExtentPoint32A", "HtmlHelpA", "InsertMenuA", "LoadLibraryA", "LoadLibraryExA", "MessageBoxA", "OpenPrinterA", "PageSetupDlgA", "PrintDlgA",
        "PrintDlgExA", "RegConnectRegistryA", "RegCreateKeyExA", "RegDeleteKeyExA", "RegDeleteTreeA", "RegDeleteValueA", "RegLoadMUIStringA", "RegOpenKeyExA", "RegQueryInfoKeyA", "RegSetValueExA",
        "RegisterClassA", "RegisterClipboardFormatA", "RegisterWindowMessageA", "ResetDCA", "SHDefExtractIconA", "SHFileOperationA", "SetDlgItemTextA", "SetDllDirectoryA", "SetWindowTextA", "Shell_NotifyIconA",
        "StartDocA", "TabbedTextOutA", "TextOutA", "UnregisterClassA", "WritePrivateProfileSectionA", "WritePrivateProfileStringA", "lstrlenA",
    ];

    [Fact]
    public void A_text_is_given_within_the_room_there_is_for_it()
    {
        (string Name, Action Check)[] filling =
        [
            ("GetPrivateProfileSectionNamesA", () => Files((file, _) => new Filled("First\0" + Word + "\0", (at, room) => (int)ProfileCalls.GetPrivateProfileSectionNamesA(at, (uint)room, file)))),
            ("GetPrivateProfileSectionA", () => Files((file, section) => new Filled($"own={Word}\0", (at, room) => (int)ProfileCalls.GetPrivateProfileSectionA(section, at, (uint)room, file)))),
            ("GetPrivateProfileStringA", () => Files((file, section) => new Filled(Word, (at, room) => Lend("own", key => (int)ProfileCalls.GetPrivateProfileStringA(section, (byte*)key, null, at, (uint)room, file))))),
            ("GetWindowTextA", () => InWindow("Edit", 0, box => Fills(new Filled(Word, (at, room) => OneByteWindowCalls.GetWindowTextA(box, at, room))))),
            ("GetClassNameA", () => InWindow("Edit", 0, box => Fills(new Filled("Edit", (at, room) => OneByteWindowCalls.GetClassNameA(box, at, room))))),
            ("GetDlgItemTextA", () => InWindow("Edit", 0, box => Fills(new Filled(Word, (at, room) => (int)OneByteWindowCalls.GetDlgItemTextA(WindowCalls.GetParent(box), 7, at, room))))),
            ("SendMessageA", Messages),
            ("SendDlgItemMessageA", () => InWindow("Edit", 0, box => Fills(new Filled(Word, (at, room) => (int)OneByteMessageCalls.SendDlgItemMessageA(WindowCalls.GetParent(box), 7, Wm.GetText, room, (nint)at))))),
            ("SendMessageTimeoutA", () => InWindow("Edit", 0, box => Fills(new Filled(Word, (at, room) => (int)OneByteMessageCalls.SendMessageTimeoutA(box, Wm.GetText, room, (nint)at, 0, 100, null))))),
            ("SendMessageCallbackA", () => InWindow("Edit", 0, box => Fills(new Filled(Word, (at, room) => OneByteMessageCalls.SendMessageCallbackA(box, Wm.GetText, room, (nint)at, &Hear, 0))))),
            ("GetMenuStringA", () => InMenu(menu => Fills(new Filled(Word, (at, room) => OneByteWindowCalls.GetMenuStringA(menu, 5, at, room, 0))))),
            ("GetMenuItemInfoA", () => InMenu(menu => Fills(new Filled(Word, (at, room) =>
            {
                MenuCalls.ItemDescribed item = new() { Size = (uint)sizeof(MenuCalls.ItemDescribed), Asked = 0x40, Text = (char*)at, Length = (uint)room };
                return OneByteWindowCalls.GetMenuItemInfoA(menu, 5, 0, &item);
            })))),
            ("GetClipboardFormatNameA", () =>
            {
                uint format = (uint)Lend(Word, name => (int)OneByteWindowCalls.RegisterClipboardFormatA((byte*)name));
                Fills(new Filled(Word, (at, room) => OneByteWindowCalls.GetClipboardFormatNameA(format, at, room), LeastRoom: 2));
            }),
            ("GetMonitorInfoA", () => Shape(72, at => OneByteWindowCalls.GetMonitorInfoA(Screen.HandleOf(0), (MonitorDescribed*)at), 40, @"\\.\DISPLAY1")),
            ("SystemParametersInfoA", () =>
            {
                Shape(344, at => OneByteWindowCalls.SystemParametersInfoA(0x29, 344, at, 0), 24 + 28, "Segoe UI");
                Shape(340, at => OneByteWindowCalls.SystemParametersInfoA(0x29, 340, at, 0), 280 + 28, "Segoe UI");
                Shape(76, at => OneByteWindowCalls.SystemParametersInfoA(0x2D, 76, at, 0), 16 + 28, "Segoe UI");
                Shape(60, at => OneByteWindowCalls.SystemParametersInfoA(0x1F, 60, at, 0), 28, "Segoe UI");
            }),
            ("GetObjectA", () => WithFont((font, _) => Shape(60, at => OneByteDrawingCalls.GetObjectA(font, 60, at), 28, "Arial"))),
            ("GetTextFaceA", () => WithFont((_, context) => Fills(new Filled("Arial", (at, room) => OneByteDrawingCalls.GetTextFaceA(context, room, at))))),
            ("GetTextMetricsA", () => WithFont((_, context) => Shape(56, at => OneByteDrawingCalls.GetTextMetricsA(context, (TextMetrics*)at), 45, "\u00FF\u001F "))),
            ("EnumFontFamiliesExA", () => Assert.Equal(1, OneByteDrawingCalls.EnumFontFamiliesExA(0, null, &Told, 0, 0))),
            ("EnumFontFamiliesA", () => Lend("Arial", family => Same(1, OneByteDrawingCalls.EnumFontFamiliesA(0, (byte*)family, &Told, 0)))),
            ("GdipGetLogFontA", () => WithFont((font, _) =>
            {
                FontDescribed described = FontDescribed.Of("Arial", -20, 400, italic: false);
                byte* narrow = stackalloc byte[60];
                LetteredShapes.Give(described, narrow);
                nint* made = stackalloc nint[1];
                Assert.Equal(0, FontCalls.GdipCreateFontFromLogfontA(0, (FontDescribed*)narrow, made));
                Shape(60, at => 1 - FontCalls.GdipGetLogFontA(*made, 0, (FontDescribed*)at), 28, "Arial");
                FontCalls.GdipDeleteFont(*made);
            })),
            ("GetComputerNameA", () => Named(Environment.MachineName, (at, room) => OneByteSystemCalls.GetComputerNameA(at, (int*)room))),
            ("GetUserNameA", () => Named(Environment.UserName, OneByteSystemCalls.GetUserNameA)),
            ("GetDefaultPrinterA", () => Named(Printers.Default!.Name, OneByteSystemCalls.GetDefaultPrinterA)),
            ("GetModuleFileNameA", () => Fills(new Filled(null, (at, room) => (int)OneByteSystemCalls.GetModuleFileNameA(0, at, (uint)room)))),
            ("GetVersionExA", () =>
            {
                Shape(148, at => OneByteSystemCalls.GetVersionExA((MachineCalls.Version*)at), 20, string.Empty);
                Shape(156, at => OneByteSystemCalls.GetVersionExA((MachineCalls.Version*)at), 20, string.Empty);
            }),
            ("EnumPrintersA", EachPrinter),
            ("DeviceCapabilitiesA", () => Lend(Printers.Default!.Name, name =>
            {
                int papers = OneByteSystemCalls.DeviceCapabilitiesA((byte*)name, null, 16, null, null);
                return Shape(papers * 64, at => OneByteSystemCalls.DeviceCapabilitiesA((byte*)name, null, 16, at, null), 0, Printers.Default.Papers[0].Name);
            })),
            ("DocumentPropertiesA", () => Lend(Printers.Default!.Name, name =>
            {
                int size = OneByteSystemCalls.DocumentPropertiesA(0, 0, (byte*)name, null, null, 0);
                Assert.Equal(size, OneByteSystemCalls.DeviceCapabilitiesA((byte*)name, null, 8, null, null));
                return Shape(size, at => OneByteSystemCalls.DocumentPropertiesA(0, 0, (byte*)name, (PrintMode*)at, null, 2), 0, Printers.Default.Name);
            })),
            ("RegEnumKeyExA", () => InRegistry(key => Fills(new Filled(null, (at, room) => OneByteRegistryCalls.RegEnumKeyExA(Machine, 0, at, &room, null, null, null, null))))),
            ("RegEnumValueA", () => InRegistry(key => Fills(new Filled(null, (at, room) =>
            {
                int* rooms = stackalloc int[2] { room, room };
                return Watch(room, data => OneByteRegistryCalls.RegEnumValueA(key, 0, at, rooms, 0, null, data, rooms + 1)).Told;
            })))),
            ("RegQueryValueExA", () => InRegistry(key => Lend("ProductName", name =>
            {
                uint needed = 0;
                uint* length = stackalloc uint[1];
                Assert.Equal(0, OneByteRegistryCalls.RegQueryValueExA(key, (byte*)name, null, null, null, &needed));
                Assert.Equal((uint)RuntimeInformation.OSDescription.Length + 1, needed);
                foreach (uint room in (uint[])[0, 1, needed - 1, needed, needed + 9])
                {
                    *length = room;
                    (int told, byte[] given) = Watch((int)room, at => OneByteRegistryCalls.RegQueryValueExA(key, (byte*)name, null, null, at, length));
                    Assert.Equal((room < needed ? 234 : 0, needed), (told, *length));
                    Assert.Equal(room < needed ? string.Empty : RuntimeInformation.OSDescription, TextIn(given, 0, room < needed));
                }
                return 0;
            }))),
            ("DragQueryFileA", () =>
            {
                nint files = Dropped.Of([$"/{Word}"]);
                Fills(new Filled("/" + Word, (at, room) => (int)OneByteShellCalls.DragQueryFileA(files, 0, at, (uint)room)));
                KernelCalls.GlobalFree(files);
            }),
            ("SHGetFileInfoA", () => Lend("/a/own.zzz", file => Shape(360, at => (int)OneByteShellCalls.SHGetFileInfoA((byte*)file, 0, (MachineCalls.FileTold*)at, 360, 0x210), 16, "own.zzz"))),
        ];
        Cases.All([.. filling, ("each function is either of these or only reads", () => Assert.Equal(typeof(Entries).GetMethods(BindingFlags.Public | BindingFlags.Static).Select(each => each.Name)
            .Where(name => name.EndsWith('A') && typeof(Entries).GetMethod(name[..^1] + "W") is not null).Order(StringComparer.Ordinal), filling.Select(each => each.Name).Concat(Reading).Order(StringComparer.Ordinal)))]);
    }

    /// <summary>.NET reads what it turns itself as UTF-8, for which it makes three bytes' room a letter, and in place within a structure the one it says: a text too long for that ends in a whole letter (#4302).</summary>
    [Fact]
    public void A_text_that_NET_reads_back_itself_is_whole_in_the_room_it_makes_for_it()
    {
        const int NameAt = 16, NameRoom = 260, Shown = 360;
        string file = new string('\u00FC', 200) + ".zzz";
        Cases.All(
        [
            ("a place of its own", () => InWindow("Edit", 0, box =>
            {
                foreach (int room in (int[])[1, 2, 3, Word.Length, Word.Length + 1, 100])
                {
                    (int told, byte[] given) = Watch(room * 3, at => Turned(at, () => OneByteWindowCalls.GetWindowTextA(box, at, room)));
                    string whole = Word[..Math.Min(Word.Length, room - 1)];
                    Assert.Equal((whole.Length, whole), (told, Encoding.UTF8.GetString(given, 0, Array.IndexOf(given, (byte)0))));
                }
            })),
            ("a value of the registry's", () => InRegistry(key => Lend("ProductName", name =>
            {
                uint length = 200;
                uint* room = &length;
                (int told, byte[] given) = Watch(600, at => Turned(at, () => OneByteRegistryCalls.RegQueryValueExA(key, (byte*)name, null, null, at, room)));
                Assert.Equal((0, RuntimeInformation.OSDescription), (told, Encoding.UTF8.GetString(given, 0, Array.IndexOf(given, (byte)0))));
                return 0;
            }))),
            ("a place within a structure", () => Lend(file, name =>
            {
                (int told, byte[] given) = Watch(Shown, at => Turned(at, () => (int)OneByteShellCalls.SHGetFileInfoA((byte*)name, 0, (MachineCalls.FileTold*)at, Shown, 0x210)));
                Assert.NotEqual(0, told);
                Assert.Equal(new string('\u00FC', (NameRoom - 1) / 2), Encoding.UTF8.GetString(given, NameAt, Array.IndexOf(given, (byte)0, NameAt) - NameAt));
                return 0;
            })),
        ]);

        static int Turned(byte* place, Func<int> asks)
        {
            OneByte.Turned = ((nint)place, 0);
            try
            {
                return asks();
            }
            finally
            {
                OneByte.Turned = default;
            }
        }
    }

    /// <summary>A printer's settings and names lie in memory of the program's that outlives the dialog, and are handed in again: their texts are of one byte there, all else nearer for it.</summary>
    [Fact]
    public void A_printer_chosen_is_kept_in_letters_of_one_byte_and_taken_back_so()
    {
        PrintingAsked asked = new() { Size = (uint)sizeof(PrintingAsked), Flags = PrintingAsked.OnlyDefault };
        Assert.Equal(1, OneByteDialogCalls.PrintDlgA(&asked));
        Holds(asked.Mode, asked.Names);
        (nint mode, asked.Flags) = (asked.Mode, 0u);
        PageAsked page = new() { Size = (uint)sizeof(PageAsked), Flags = PageAsked.OnlyDefault };
        Assert.Equal(1, OneByteDialogCalls.PageSetupDlgA(&page));
        Holds(page.Mode, page.Names);
        PrintMode read = LetteredShapes.ModeOf((void*)KernelCalls.GlobalLock(mode));
        Assert.Equal(Printers.Default!.Name, new string(read.Device));
        Assert.Equal(PrintMode.Of(Printers.Default).PaperKind, read.PaperKind);
        foreach (nint each in (nint[])[asked.Mode, asked.Names, page.Mode, page.Names])
        {
            Assert.Equal(0, KernelCalls.GlobalFree(each));
        }

        static void Holds(nint mode, nint names)
        {
            const int SizeAt = 36, Size = 156;
            Assert.Equal((nuint)Size, KernelCalls.GlobalSize(mode));
            byte* settings = (byte*)KernelCalls.GlobalLock(mode), held = (byte*)KernelCalls.GlobalLock(names);
            Assert.Equal(Size, *(ushort*)(settings + SizeAt));
            Assert.Equal(Printers.Default!.Name, OneByte.Read(settings));
            Assert.Equal((SpoolCalls.Driver, Printers.Default.Name), (OneByte.Read(held + *(ushort*)held), OneByte.Read(held + ((ushort*)held)[1])));
        }
    }

    [Fact]
    public void Files_named_one_after_the_other_are_each_found()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the function itself");
        string[] own = [Path.Combine(folder, "one.txt"), Path.Combine(folder, "two.txt")];
        string into = Path.Combine(folder, Word);
        Directory.CreateDirectory(into);
        Array.ForEach(own, each => File.WriteAllText(each, each));
        const uint Copies = 2;
        const ushort Quietly = 0x4 | 0x10 | 0x400;
        fixed (byte* from = (byte[])[.. Encoding.UTF8.GetBytes(string.Join('\0', own)), 0, 0], to = (byte[])[.. Encoding.UTF8.GetBytes(into), 0, 0])
        {
            FileOperation asked = new() { Kind = Copies, From = (char*)from, To = (char*)to, Flags = Quietly };
            Assert.Equal(0, OneByteShellCalls.SHFileOperationA(&asked));
        }
        Assert.Equal(own.Select(Path.GetFileName).Order(StringComparer.Ordinal), Directory.GetFiles(into).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_structure_is_the_same_once_it_went_to_one_byte_a_letter_and_back()
    {
        IconAsked asked = new() { Size = (uint)sizeof(IconAsked), Window = 0x12345678, Id = 7, State = 3, Version = 4, Kind = 1, NoteIcon = 99 };
        Strings.Put(Word, asked.Tip, 128);
        Strings.Put("a text", asked.Text, 256);
        Strings.Put("its title", asked.Title, 64);
        byte* narrow = stackalloc byte[528], all = (byte*)&asked;
        IconAsked back;
        LetteredShapes.Narrow(&asked, sizeof(IconAsked), LetteredShapes.Icon, narrow, 528);
        LetteredShapes.Widen(narrow, 528, LetteredShapes.Icon, &back, sizeof(IconAsked));
        Assert.Equal(Word, OneByte.Read(narrow + 40));
        Assert.Equal(new ReadOnlySpan<byte>(all, sizeof(IconAsked)), new ReadOnlySpan<byte>(&back, sizeof(IconAsked)));
    }

    private delegate int Fill(byte* at, int room);

    private delegate int FillNamed(byte* at, uint* room);

    /// <summary>What a function writes in a place of a size, and how: null where its text is the machine's own.</summary>
    private sealed record Filled(string? Text, Fill Asks, int LeastRoom = 1);

    /// <summary>Asks a function for its text in places of every size that matters, each watched behind.</summary>
    private static void Fills(Filled filled)
    {
        int length = filled.Text?.Length ?? 40;
        foreach (int room in (int[])[0, 1, 2, 3, length - 1, length, length + 1, length + 2, 400])
        {
            (_, byte[] given) = Watch(room, at => filled.Asks(at, room));
            if (filled.Text is { } text && room >= Math.Max(filled.LeastRoom, 1) && !text.Contains('\0', StringComparison.Ordinal))
            {
                Assert.Equal(text[..Math.Min(text.Length, room - 1)], TextIn(given, 0, false));
            }
            if (filled.Text is { } several && room == 400)
            {
                Assert.Equal(several, Encoding.Latin1.GetString(given, 0, several.Length));
            }
        }
    }

    private static void Named(string text, FillNamed asks)
    {
        uint* most = stackalloc uint[1] { 1 };
        Watch(1, at => asks(at, most));
        Assert.Equal((uint)text.Length + 1, *most);
        foreach (int room in (int[])[text.Length, text.Length + 1, text.Length + 20])
        {
            *most = (uint)room;
            (int told, byte[] given) = Watch(room, at => asks(at, most));
            Assert.Equal(room > text.Length, told != 0);
            Assert.Equal(room > text.Length ? text : string.Empty, TextIn(given, 0, told == 0));
        }
    }

    private delegate int FillShape(byte* at);

    /// <summary>A structure, which says its size in its first number, and a text in it.</summary>
    private static int Shape(int size, FillShape asks, int textAt, string text)
    {
        (int told, byte[] given) = Watch(size, at =>
        {
            *(int*)at = size;
            return asks(at);
        });
        Assert.True(told > 0, "nothing is told");
        Assert.Equal(text, TextIn(given, textAt, false));
        return told;
    }

    /// <summary>Calls a function with a place of just so many bytes; what it answered and wrote, once all behind is seen to be as it was.</summary>
    private static (int Told, byte[] Given) Watch(int room, FillShape asks)
    {
        byte* place = (byte*)NativeMemory.Alloc((nuint)(room + Behind));
        try
        {
            new Span<byte>(place, room + Behind).Fill(Watched);
            int told = asks(place);
            int over = new ReadOnlySpan<byte>(place + room, Behind).IndexOfAnyExcept(Watched);
            Assert.True(over < 0, $"with room for {room} bytes one is written {over} behind them, which is other memory of the program's");
            return (told, new ReadOnlySpan<byte>(place, room).ToArray());
        }
        finally
        {
            NativeMemory.Free(place);
        }
    }

    private static string TextIn(byte[] given, int at, bool isNone)
    {
        if (isNone)
        {
            return string.Empty;
        }
        int end = Array.IndexOf(given, (byte)0, at);
        Assert.True(end >= 0, "the text has no end");
        return Encoding.Latin1.GetString(given, at, end - at);
    }

    private static int Lend(string text, Func<nint, int> asks)
    {
        fixed (byte* at = (byte[])[.. Encoding.Latin1.GetBytes(text), 0])
        {
            return asks((nint)at);
        }
    }

    private static int Same(int expected, int actual)
    {
        Assert.Equal(expected, actual);
        return actual;
    }

    private delegate Filled OfFile(byte* file, byte* section);

    private void Files(OfFile filled)
    {
        string file = Path.Combine(folder, "own.ini");
        File.WriteAllBytes(file, Encoding.Latin1.GetBytes($"[First]\r\nown={Word}\r\n[{Word}]\r\n"));
        Lend(file, path => Lend("First", section =>
        {
            Fills(filled((byte*)path, (byte*)section));
            return 0;
        }));
    }

    private static void InWindow(string kind, uint style, Action<nint> asks)
    {
        const uint Child = 0x40000000;
        nint top = Lend2("Static", string.Empty, (of, name) => OneByteWindowCalls.CreateWindowExA(0, (byte*)of, (byte*)name, 0x80000000, 0, 0, 200, 100, 0, 0, 0, 0));
        nint box = Lend2(kind, Word, (of, name) => OneByteWindowCalls.CreateWindowExA(0, (byte*)of, (byte*)name, Child | style, 0, 0, 100, 50, top, 7, 0, 0));
        try
        {
            Assert.True(box != 0, $"no window of the class {kind}");
            asks(box);
        }
        finally
        {
            WindowCalls.DestroyWindow(top);
        }
    }

    private static nint Lend2(string one, string two, Func<nint, nint, nint> asks)
    {
        fixed (byte* first = (byte[])[.. Encoding.Latin1.GetBytes(one), 0], second = (byte[])[.. Encoding.Latin1.GetBytes(two), 0])
        {
            return asks((nint)first, (nint)second);
        }
    }

    private static void Messages()
    {
        InWindow("Edit", EditStyle.Multiline, box =>
        {
            Fills(new Filled(Word, (at, room) => (int)OneByteMessageCalls.SendMessageA(box, Wm.GetText, room, (nint)at)));
            foreach (ushort room in (ushort[])[2, 3, 5, 6, 40])
            {
                (int told, byte[] line) = Watch(room, at =>
                {
                    *(ushort*)at = room;
                    return (int)OneByteMessageCalls.SendMessageA(box, Em.GetLine, 0, (nint)at);
                });
                Assert.Equal(Word[..Math.Min(room, Word.Length)], Encoding.Latin1.GetString(line, 0, told));
            }
        });
        foreach ((string kind, uint add, uint get) in new[] { ("ListBox", Lb.AddString, Lb.GetText), ("ComboBox", Cb.AddString, Cb.GetText) })
        {
            InWindow(kind, 0, list =>
            {
                Lend(Word, text => (int)OneByteMessageCalls.SendMessageA(list, add, 0, text));
                (int told, byte[] given) = Watch(Word.Length + 1, at => (int)OneByteMessageCalls.SendMessageA(list, get, 0, (nint)at));
                Assert.Equal((Word.Length, Word), (told, TextIn(given, 0, false)));
            });
            // One that is drawn by the program keeps a number, which is no text to be read.
            InWindow(kind, 0x10, list =>
            {
                const nint Number = 0x12345;
                OneByteMessageCalls.SendMessageA(list, add, 0, Number);
                Assert.Equal(Number, BitConverter.ToInt64(Watch(sizeof(nint), at => (int)OneByteMessageCalls.SendMessageA(list, get, 0, (nint)at)).Given));
            });
        }
    }

    private static void InMenu(Action<nint> asks)
    {
        nint menu = MenuCalls.CreatePopupMenu();
        Lend(Word, text => OneByteWindowCalls.AppendMenuA(menu, 0, 5, (byte*)text));
        asks(menu);
        MenuCalls.DestroyMenu(menu);
    }

    private static void WithFont(Action<nint, nint> asks)
    {
        FontDescribed described = FontDescribed.Of("Arial", -20, 400, italic: false);
        nint font = Contexts.CreateFontIndirectW(&described), context = Contexts.CreateCompatibleDC(0), was = Contexts.SelectObject(context, font);
        try
        {
            asks(font, context);
        }
        finally
        {
            Contexts.SelectObject(context, was);
            Contexts.DeleteDC(context);
            Contexts.DeleteObject(font);
        }
    }

    private static void EachPrinter()
    {
        uint* told = stackalloc uint[2];
        foreach (uint level in (uint[])[1, 4, 5])
        {
            OneByteSystemCalls.EnumPrintersA(2, null, level, null, 0, told, told + 1);
            uint needed = *told;
            int nameAt = level == 1 ? 2 * sizeof(nint) : 0;
            Watch((int)needed, at =>
            {
                Assert.Equal(1, OneByteSystemCalls.EnumPrintersA(2, null, level, at, needed, told, told + 1));
                Assert.Equal(Printers.All[0].Name, Encoding.Latin1.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(*(byte**)(at + nameAt))));
                return 1;
            });
        }
    }

    private const nint Machine = unchecked((int)0x80000002);

    /// <summary>A key Windows has of itself, which nothing here writes to.</summary>
    private static void InRegistry(Action<nint> asks)
    {
        nint key = 0;
        nint at = (nint)(&key);
        Lend(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", name => Same(0, OneByteRegistryCalls.RegOpenKeyExA(Machine, (byte*)name, 0, 0x20019, (nint*)at)));
        asks(key);
        RegistryCalls.RegCloseKey(key);
    }

    [UnmanagedCallersOnly]
    private static int Told(FontTold* told, MetricsTold* metrics, uint kind, nint given)
    {
        byte* at = (byte*)told;
        string face = Encoding.Latin1.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(at + 28)), whole = Encoding.Latin1.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(at + 60)),
            style = Encoding.Latin1.GetString(MemoryMarshal.CreateReadOnlySpanFromNullTerminated(at + 124));
        return face.Length is > 0 and < 32 && whole.StartsWith(face, StringComparison.Ordinal) && style.Length > 0 && ((byte*)metrics)[47] == ' ' ? 1 : 0;
    }

    [UnmanagedCallersOnly]
    private static void Hear(nint window, uint message, nint given, nint answer)
    {
    }
}
