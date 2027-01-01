namespace Passenger.Win32;

/// <summary>user32's functions that hand a text over, of one byte a letter: each is the one of two, its texts read and given as <see cref="OneByte"/> has them.</summary>
[Answers]
internal static unsafe class OneByteWindowCalls
{
    public static ushort RegisterClassA(ClassDescribed* described)
    {
        using Lent menu = Lent.Of((byte*)described->MenuName), name = Lent.Of((byte*)described->ClassName);
        ClassDescribed wide = *described;
        wide.MenuName = menu.At;
        wide.ClassName = name.At;
        return WindowCalls.RegisterClassW(&wide);
    }

    public static int UnregisterClassA(byte* name, nint instance)
    {
        using Lent named = Lent.Of(name);
        return WindowCalls.UnregisterClassW(named.At, instance);
    }

    public static int GetClassInfoA(nint instance, byte* name, ClassDescribed* into)
    {
        using Lent named = Lent.Of(name);
        int answered = WindowCalls.GetClassInfoW(instance, named.At, into);
        into->ClassName = answered != 0 ? (char*)name : into->ClassName;
        return answered;
    }

    public static nint CreateWindowExA(uint extended, byte* className, byte* name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter)
    {
        using Lent kind = Lent.Of(className), named = Lent.Of(name);
        return WindowCalls.CreateWindowExW(extended, kind.At, named.At, style, x, y, width, height, parent, menu, instance, parameter);
    }

    public static nint CreateMDIWindowA(byte* className, byte* title, uint style, int x, int y, int width, int height, nint client, nint instance, nint parameter)
    {
        using Lent kind = Lent.Of(className), named = Lent.Of(title);
        return MdiCalls.CreateMDIWindowW(kind.At, named.At, style, x, y, width, height, client, instance, parameter);
    }

    public static nint FindWindowA(byte* type, byte* title) => FindWindowExA(0, 0, type, title);

    public static nint FindWindowExA(nint holder, nint after, byte* type, byte* title)
    {
        using Lent kind = Lent.Of(type), named = Lent.Of(title);
        return WindowCalls.FindWindowExW(holder, after, kind.At, named.At);
    }

    public static int GetClassNameA(nint handle, [GivesText] byte* into, int room) => OneByte.Fill(into, room, (made, most) => WindowCalls.GetClassNameW(handle, made, most));

    public static int GetWindowTextA(nint handle, [GivesText] byte* into, int room) => OneByte.Fill(into, room, (made, most) => WindowCalls.GetWindowTextW(handle, made, most));

    [HandsOn]
    public static int SetWindowTextA(nint handle, byte* text)
    {
        using Lent given = Lent.Of(text);
        return WindowCalls.SetWindowTextW(handle, given.At);
    }

    public static uint GetDlgItemTextA(nint window, int id, [GivesText] byte* into, int most) => (uint)OneByte.Fill(into, most, (made, room) => (int)ByHandWindowCalls.GetDlgItemTextW(window, id, made, room));

    public static int SetDlgItemTextA(nint window, int id, byte* text)
    {
        using Lent given = Lent.Of(text);
        return ByHandWindowCalls.SetDlgItemTextW(window, id, given.At);
    }

    [HandsOn]
    public static int MessageBoxA(nint owner, byte* text, byte* caption, uint kind)
    {
        using Lent said = Lent.Of(text), titled = Lent.Of(caption);
        return SystemCalls.MessageBoxW(owner, said.At, titled.At, kind);
    }

    public static int AppendMenuA(nint menu, uint how, nint id, byte* text)
    {
        using Lent named = OfItem(how, text);
        return MenuCalls.AppendMenuW(menu, how, id, named.At);
    }

    public static int InsertMenuA(nint menu, uint before, uint how, nint id, byte* text)
    {
        using Lent named = OfItem(how, text);
        return MenuCalls.InsertMenuW(menu, before, how, id, named.At);
    }

    /// <summary>An item's text, which for a picture, one the program draws or a line is a number of its own.</summary>
    private static Lent OfItem(uint how, byte* text)
    {
        const uint Picture = 0x4, Drawn = 0x100;
        return (how & (Picture | Drawn | SystemMenu.Line)) != 0 ? default : Lent.Of(text);
    }

    public static int GetMenuStringA(nint menu, uint item, [GivesText] byte* into, int most, uint how) => OneByte.Fill(into, most, (made, room) => MenuCalls.GetMenuStringW(menu, item, made, room, how));

    public static int GetMenuItemInfoA(nint menu, uint item, int byPlace, MenuCalls.ItemDescribed* into)
    {
        const uint OldType = 0x10, Text = 0x40;
        byte* given = (byte*)into->Text;
        if (given == null || (into->Asked & (Text | OldType)) == 0)
        {
            return MenuCalls.GetMenuItemInfoW(menu, item, byPlace, into);
        }
        int answered = OneByte.Fill(given, (int)Math.Min(into->Length, int.MaxValue), (made, room) =>
        {
            into->Text = made;
            into->Length = (uint)room;
            return MenuCalls.GetMenuItemInfoW(menu, item, byPlace, into);
        });
        into->Text = (char*)given;
        return answered;
    }

    public static int GetMonitorInfoA(nint monitor, [GivesText] MonitorDescribed* into)
    {
        const int Plain = 40;
        MonitorDescribed told = new() { Size = (uint)sizeof(MonitorDescribed) };
        int answered = SystemCalls.GetMonitorInfoW(monitor, &told), size = LetteredShapes.Narrowed(sizeof(MonitorDescribed), LetteredShapes.Monitor);
        if (answered != 0)
        {
            told.Size = into->Size;
            LetteredShapes.Narrow(&told, sizeof(MonitorDescribed), LetteredShapes.Monitor, into, into->Size >= size ? size : Plain);
        }
        return answered;
    }

    /// <summary>Of all that is asked here only fonts have texts in them, alone or in what the system draws its frames and icons with.</summary>
    public static int SystemParametersInfoA(uint action, uint parameter, [HasText, GivesText] void* into, uint update)
    {
        const uint IconTitleFont = 0x1F, NonClientMetrics = 0x29, IconMetrics = 0x2D;
        const int IconsSize = 108;
        if (into == null || action is not (IconTitleFont or NonClientMetrics or IconMetrics))
        {
            return SystemCalls.SystemParametersInfoW(action, parameter, into, update);
        }
        byte* wide = stackalloc byte[sizeof(FrameMetrics)];
        (int size, LetteredShapes.Text[] texts) = action switch
        {
            IconTitleFont => (sizeof(FontDescribed), LetteredShapes.Font),
            IconMetrics => (IconsSize, LetteredShapes.Icons),
            _ => (sizeof(FrameMetrics), LetteredShapes.Frames),
        };
        // All but a font alone begin with how large the program says they are.
        uint says = action == IconTitleFont ? int.MaxValue : *(uint*)into;
        *(uint*)wide = (uint)size;
        int answered = SystemCalls.SystemParametersInfoW(action, parameter, wide, update);
        if (answered != 0)
        {
            *(uint*)wide = action == IconTitleFont ? *(uint*)wide : says;
            LetteredShapes.Narrow(wide, size, texts, into, (int)Math.Min(says, int.MaxValue));
        }
        return answered;
    }

    public static uint RegisterWindowMessageA(byte* name)
    {
        using Lent named = Lent.Of(name);
        return MessageCalls.RegisterWindowMessageW(named.At);
    }

    public static uint RegisterClipboardFormatA(byte* name) => RegisterWindowMessageA(name);

    /// <summary>Where there is room for an end alone not even that is written.</summary>
    public static int GetClipboardFormatNameA(uint format, [GivesText] byte* into, int room) => room <= 1 ? 0 : OneByte.Fill(into, room, (made, most) => MessageCalls.GetClipboardFormatNameW(format, made, most));
}
