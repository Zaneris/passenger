using System.Runtime.InteropServices;
using Passenger.WindowsForms;

namespace Passenger.Win32;

/// <summary>A menu of Windows' own: its items in order. Windows Forms draws its menus itself, so none of these is shown but the own one of a window within another
/// (WindowMenu); what a program does to a top window's counts all the same, as closing that is turned off there is turned off for the window.</summary>
internal sealed class SystemMenu
{
    /// <summary>What an item is and how it stands (MF_).</summary>
    public const uint Gray = 1, Off = 2, Checked = 8, ByItself = 0x1000, Within = 0x10, ByPlace = 0x400, Line = 0x800, OfSystem = 0x20000000;

    /// <param name="how">What it is and how it stands.</param>
    /// <param name="id">What it asks of its window.</param>
    /// <param name="text">Its words, and after a tab its keys, as a program may read them.</param>
    /// <param name="keys">Those keys as Windows Forms numbers them, for one the system made; 0 for a program's.</param>
    public sealed class Item(uint how, nint id, string text, int keys = 0)
    {
        /// <summary>Its words, and its keys as they are shown, where it has any: a Mac's own signs for the system's, a program's as it wrote them.</summary>
        public string[] Shown => keys != 0 && KeySigns.AreShown ? [Text.Split('\t')[0], KeySigns.Of(keys, key => $"F{key - KeySigns.F4 + 4}")] : Text.Split('\t');

        public uint How { get; set; } = how;
        public nint Id { get; } = id;
        public string Text { get; } = text;
    }

    public List<Item> Items { get; } = [];

    /// <summary>The one every window with a menu in its title has: as it was, moved, sized, small, large, and closed.</summary>
    /// <param name="isBack">Whether it is put back after the program changed it: then nothing in it is gray.</param>
    /// <param name="isChild">Whether it is one's that stands in another, which it goes on to the next from.</param>
    public static SystemMenu OfWindow(bool isBack, bool isChild = false)
    {
        SystemMenu made = new();
        made.Items.AddRange([new(OfSystem | (isBack ? 0 : Gray), SystemCommand.Restore, BoxWords.Of(BoxWords.MenuRestore)), new(0, SystemCommand.Move, BoxWords.Of(BoxWords.MenuMove)), new(0, SystemCommand.Size, BoxWords.Of(BoxWords.MenuSize)), new(OfSystem, SystemCommand.Minimize, BoxWords.Of(BoxWords.MenuMinimize)),
            new(OfSystem, SystemCommand.Maximize, BoxWords.Of(BoxWords.MenuMaximize)), new(Line | Gray | Off, 0, string.Empty), new(OfSystem, SystemCommand.Close, BoxWords.Of(BoxWords.MenuClose) + (isChild ? "\tCtrl+F4" : "\tAlt+F4"), (isChild ? KeySigns.Control : KeySigns.Alt) | KeySigns.F4)]);
        if (isChild)
        {
            made.Items.AddRange([new(Line | Gray | Off, 0, string.Empty), new(0, SystemCommand.NextWindow, BoxWords.Of(BoxWords.MenuNext) + "\tCtrl+F6", KeySigns.Control | KeySigns.F6)]);
        }
        return made;
    }

    /// <summary>Has the items of a window within another say what can be done with it as it stands: large, small or as itself.</summary>
    public void Stands(Window window)
    {
        const uint Both = Gray | Off;
        (bool large, bool small, bool toLarge, bool toSmall) = (window.Has(Style.Maximize), window.Has(Style.Minimize), window.Has(Style.MaximizeBox), window.Has(Style.MinimizeBox));
        if (window.HasExtended(ExtendedStyle.DialogFrame))
        {
            // A dialog's says no more than which of them a double click is.
            Set(SystemCommand.Restore, small ? ByItself : 0);
            Set(SystemCommand.Minimize, Gray);
            Set(SystemCommand.Close, large ? ByItself : 0);
            return;
        }
        Set(SystemCommand.Restore, large && !toLarge ? Both : small ? ByItself : 0);
        Set(SystemCommand.Move, large && toLarge ? Both : 0);
        Set(SystemCommand.Size, small || (large && (toLarge || !window.Has(Style.SizeFrame))) ? Both : 0);
        Set(SystemCommand.Minimize, small || (large && !toSmall) ? Both : large ? 0 : Gray);
        Set(SystemCommand.Maximize, large || (small && !toLarge) ? Both : 0);
        Set(SystemCommand.Close, large ? ByItself : 0);

        void Set(int id, uint how)
        {
            if (Items.Find(item => item.Id == id) is { } item)
            {
                item.How = (item.How & ~(Both | ByItself)) | how;
            }
        }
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
            window.OwnMenu = Handles.Add(SystemMenu.OfWindow(isBack: true, isChild: MdiClient.Of(window) is not null));
            Stands(window);
            return 0;
        }
        if (window.OwnMenu == 0)
        {
            window.OwnMenu = Handles.Add(SystemMenu.OfWindow(isBack: false, isChild: MdiClient.Of(window) is not null));
            Stands(window);
        }
        return window.OwnMenu;
    }

    /// <summary>The menu of a window within another says how that stands now, once there is one.</summary>
    internal static void Stands(Window window)
    {
        if (window.Parent is not null)
        {
            Handles.Of<SystemMenu>(window.OwnMenu)?.Stands(window);
        }
    }

    /// <summary>MENUITEMINFOW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ItemDescribed
    {
        public uint Size, Asked, Type, State, Id;
        public nint Opens, WhenChecked, WhenNot;
        public nuint Data;
        public char* Text;
        public uint Length;
        public nint Picture;
    }

    /// <summary>What a program asks of an item (MIIM_): its state, number, the menu it opens, its text, its kind, and the system's sign for one of its own.</summary>
    public static int GetMenuItemInfoW(nint menu, uint item, int byPlace, ItemDescribed* into)
    {
        const uint State = 0x1, Number = 0x2, Opens = 0x4, OldType = 0x10, Text = 0x40, Picture = 0x80, Type = 0x100;
        if (Of(menu)?.Find(item, byPlace != 0 ? SystemMenu.ByPlace : 0) is not { Of: { } found })
        {
            return 0;
        }
        uint asked = into->Asked;
        bool opens = (found.How & SystemMenu.Within) != 0;
        into->State = (asked & State) != 0 ? found.How & (SystemMenu.Gray | SystemMenu.Off | SystemMenu.Checked | SystemMenu.ByItself) : into->State;
        into->Id = (asked & Number) != 0 ? (uint)found.Id : into->Id;
        into->Opens = (asked & Opens) != 0 ? opens ? found.Id : 0 : into->Opens;
        into->Type = (asked & (Type | OldType)) != 0 ? found.How & SystemMenu.Line : into->Type;
        into->Picture = (asked & Picture) != 0 ? SignOf(found) : into->Picture;
        if ((asked & (Text | OldType)) != 0)
        {
            into->Length = into->Text == null ? (uint)found.Text.Length : (uint)Strings.Put(found.Text, into->Text, (int)into->Length);
        }
        return 1;
    }

    /// <summary>The system's own sign beside an item (HBMMENU_POPUP); none for any but those of a window's own menu.</summary>
    private static nint SignOf(SystemMenu.Item item) => (item.How & SystemMenu.OfSystem) == 0 ? 0 : (int)item.Id switch
    {
        SystemCommand.Close => 8, SystemCommand.Restore => 9, SystemCommand.Maximize => 10, SystemCommand.Minimize => 11, _ => 0,
    };

    public static nint GetMenu(nint window) => Desk.Of(window)?.Menu ?? 0;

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
        return (found.How & (0xFF | SystemMenu.Line | SystemMenu.OfSystem | SystemMenu.ByItself)) | ((found.How & SystemMenu.Within) != 0 ? (uint)(Handles.Of<SystemMenu>(found.Id)?.Items.Count ?? 0) << 8 : 0);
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
