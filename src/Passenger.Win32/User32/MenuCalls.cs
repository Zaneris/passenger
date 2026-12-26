namespace Passenger.Win32;

/// <summary>A menu of Windows' own: its items in order. Windows Forms draws its menus itself, so none of these is shown; what a program does to a window's own menu
/// counts all the same, as closing that is turned off there is turned off for the window.</summary>
internal sealed class SystemMenu
{
    /// <summary>What an item is and how it stands (MF_).</summary>
    public const uint Gray = 1, Off = 2, Checked = 8, Within = 0x10, ByPlace = 0x400, Line = 0x800, OfSystem = 0x20000000;

    public sealed class Item(uint how, nint id, string text)
    {
        public uint How { get; set; } = how;
        public nint Id { get; } = id;
        public string Text { get; } = text;
    }

    public List<Item> Items { get; } = [];

    /// <summary>The one every window with a menu in its title has: as it was, moved, sized, small, large, and closed.</summary>
    /// <param name="isBack">Whether it is put back after the program changed it: then nothing in it is gray.</param>
    public static SystemMenu OfWindow(bool isBack)
    {
        const int Size = 0xF000, Move = 0xF010, Minimize = 0xF020, Maximize = 0xF030, Restore = 0xF120;
        SystemMenu made = new();
        made.Items.AddRange([new(OfSystem | (isBack ? 0 : Gray), Restore, "Restore"), new(0, Move, "Move"), new(0, Size, "Size"), new(OfSystem, Minimize, "Minimize"), new(OfSystem, Maximize, "Maximize"),
            new(Line | Gray | Off, 0, string.Empty), new(OfSystem, SystemCommand.Close, "Close")]);
        return made;
    }

    /// <summary>An item by its place, or by its number in the menu or one within it, with the menu it is in.</summary>
    public (SystemMenu In, Item Of)? Find(uint item, uint how)
    {
        if ((how & ByPlace) != 0)
        {
            return item < Items.Count ? (this, Items[(int)item]) : null;
        }
        foreach (Item each in Items)
        {
            if ((each.How & Within) != 0 ? Handles.Of<SystemMenu>(each.Id)?.Find(item, how) is { } inner : false)
            {
                return inner;
            }
            if ((each.How & (Within | Line)) == 0 && (uint)each.Id == item)
            {
                return (this, each);
            }
        }
        return null;
    }
}

/// <summary>user32's menus as programs change them by hand.</summary>
[Answers]
internal static unsafe class MenuCalls
{
    private const uint NoItem = 0xFFFFFFFF;

    private static SystemMenu? Of(nint menu)
    {
        SystemMenu? held = Handles.Of<SystemMenu>(menu);
        if (held is null)
        {
            LastError.Is(LastError.InvalidMenu);
        }
        return held;
    }

    /// <summary>Whether a person may close a window: its class lets it, and closing is neither gone from its menu nor turned off there.</summary>
    internal static bool MayClose(Window window)
    {
        const uint NoClose = 0x200;
        return (window.Class.Style & NoClose) == 0 && (Handles.Of<SystemMenu>(window.OwnMenu) is not { } menu || menu.Find(SystemCommand.Close, 0) is { Of.How: var how } && (how & (SystemMenu.Gray | SystemMenu.Off)) == 0);
    }

    public static nint CreateMenu() => Handles.Add(new SystemMenu());

    public static nint CreatePopupMenu() => Handles.Add(new SystemMenu());

    /// <summary>A window's own, made as it is first asked for; put back as the system has it where that is asked, which gives none.</summary>
    public static nint GetSystemMenu(nint handle, int revert)
    {
        if (Desk.Of(handle) is not { } window || !window.Has(Style.SystemMenu))
        {
            return 0;
        }
        if (revert != 0)
        {
            Handles.Remove(window.OwnMenu);
            window.OwnMenu = Handles.Add(SystemMenu.OfWindow(isBack: true));
            return 0;
        }
        return window.OwnMenu = window.OwnMenu != 0 ? window.OwnMenu : Handles.Add(SystemMenu.OfWindow(isBack: false));
    }

    public static nint GetMenu(nint window) => 0;

    [Same]
    public static int SetMenu(nint window, nint menu) => 1;

    [Same]
    public static int DrawMenuBar(nint window) => 1;

    /// <summary>Ends a menu, and those its items open.</summary>
    public static int DestroyMenu(nint menu)
    {
        if (Of(menu) is not { } held || !Handles.Remove(menu))
        {
            return 0;
        }
        foreach (SystemMenu.Item each in held.Items.Where(each => (each.How & SystemMenu.Within) != 0))
        {
            DestroyMenu(each.Id);
        }
        return 1;
    }

    public static int IsMenu(nint menu) => Handles.Of<SystemMenu>(menu) is null ? 0 : 1;

    public static int GetMenuItemCount(nint menu) => Of(menu)?.Items.Count ?? -1;

    /// <summary>An item's number; all ones for one that opens a menu, or that isn't there.</summary>
    public static uint GetMenuItemID(nint menu, int at) => at >= 0 && Of(menu)?.Find((uint)at, SystemMenu.ByPlace) is { Of: { } item } && (item.How & SystemMenu.Within) == 0 ? (uint)item.Id : NoItem;

    public static nint GetSubMenu(nint menu, int at) => at >= 0 && Of(menu)?.Find((uint)at, SystemMenu.ByPlace) is { Of: { } item } && (item.How & SystemMenu.Within) != 0 ? item.Id : 0;

    public static uint GetMenuState(nint menu, uint item, uint how)
    {
        if (Of(menu)?.Find(item, how) is not { Of: { } found })
        {
            return NoItem;
        }
        // One that opens a menu says how many that has, above how it stands.
        return (found.How & (0xFF | SystemMenu.Line | SystemMenu.OfSystem)) | ((found.How & SystemMenu.Within) != 0 ? (uint)(Handles.Of<SystemMenu>(found.Id)?.Items.Count ?? 0) << 8 : 0);
    }

    public static int GetMenuStringW(nint menu, uint item, char* into, int most, uint how)
    {
        string text = Of(menu)?.Find(item, how)?.Of.Text ?? string.Empty;
        return into == null || most == 0 ? text.Length : Strings.Put(text, into, most);
    }

    /// <summary>Turns an item on or off; how it stood before, all ones for none.</summary>
    public static int EnableMenuItem(nint menu, uint item, uint how) => (int)Stand(menu, item, how, SystemMenu.Gray | SystemMenu.Off);

    public static uint CheckMenuItem(nint menu, uint item, uint how) => Stand(menu, item, how, SystemMenu.Checked);

    private static uint Stand(nint menu, uint item, uint how, uint of)
    {
        if (Of(menu)?.Find(item, how) is not { Of: { } found })
        {
            return NoItem;
        }
        uint before = found.How & of;
        found.How = (found.How & ~of) | (how & of);
        return before;
    }

    public static int AppendMenuW(nint menu, uint how, nint id, char* text) => InsertMenuW(menu, NoItem, how | SystemMenu.ByPlace, id, text);

    /// <summary>Puts an item before another, or at the end where there is no such one.</summary>
    public static int InsertMenuW(nint menu, uint before, uint how, nint id, char* text)
    {
        const uint Drawn = 0x104;
        if (Of(menu) is not { } held)
        {
            return 0;
        }
        if (Desk.Tops.Any(top => top.OwnMenu == menu))
        {
            Failures.Tell("what the program adds to a window's own menu is kept but never shown: that menu is the system's here");
        }
        SystemMenu.Item made = new(how & ~SystemMenu.ByPlace, id, (how & (Drawn | SystemMenu.Line)) != 0 || text == null ? string.Empty : new string(text));
        made.How |= (how & SystemMenu.Line) != 0 ? SystemMenu.Gray | SystemMenu.Off : 0;
        (SystemMenu into, int at) = held.Find(before, how) is { } found ? (found.In, found.In.Items.IndexOf(found.Of)) : (held, held.Items.Count);
        into.Items.Insert(at, made);
        return 1;
    }

    public static int RemoveMenu(nint menu, uint item, uint how)
    {
        if (Of(menu) is not { } held)
        {
            return 0;
        }
        return held.Find(item, how) is { } found && found.In.Items.Remove(found.Of) ? 1 : 0;
    }

    /// <summary>Takes an item away, and the menu it opens with it.</summary>
    public static int DeleteMenu(nint menu, uint item, uint how)
    {
        if (Of(menu)?.Find(item, how) is { Of: { } found } && (found.How & SystemMenu.Within) != 0)
        {
            DestroyMenu(found.Id);
        }
        return RemoveMenu(menu, item, how);
    }
}
