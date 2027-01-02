using System.Diagnostics;

namespace Passenger.Win32;

/// <summary>A menu of the system's opened, which has the thread's messages until something in it is taken or it is closed: a window's own under its icon, of which what is taken is
/// asked of the window as its title's buttons ask it (WM_SYSCOMMAND), and a control's, as a text box has one.</summary>
internal static class WindowMenu
{
    private const int Around = 3;

    /// <summary>What a window is told of an item beside how that stands (WM_MENUSELECT): it is its own menu's, lit, by the mouse, and one that opens another.</summary>
    private const int OfSystem = 0x2000, IsLit = 0x80, ByMouse = 0x8000, Opens = 0x10, None = 0xFFFF;

    /// <summary>The window whose own menu Alt+Minus opens, from the one with the keys: the inner one that is in, or the active one of its main window's.</summary>
    public static Window? MeantBy(Window window)
    {
        for (Window? each = window; each is not null; each = each.Parent)
        {
            if (MdiClient.Of(each) is not null)
            {
                return each;
            }
        }
        return window.Top.Children.Select(child => Builtin.Of<MdiClient>(child)?.Active).FirstOrDefault(active => active is not null);
    }

    /// <summary>Opens it under its icon. A press on that closes the window where it comes soon after the one that opened it: the two are a double click.</summary>
    public static void OpenUnder(Window window, bool byIcon = false)
    {
        Point mouse = Desk.Mine.Input.At;
        Point corner = window.ClientCorner;
        TimeSpan? pressedAway = Open(window, corner with { Y = corner.Y - 1 }, byKeys: !byIcon);
        Point now = Desk.Mine.Input.At;
        if (byIcon && pressedAway?.TotalMilliseconds <= ThreadInput.DoubleClickTime && !window.Destroyed && ChildFrame.IsOn(window, Hit.Close)
            && Math.Abs(now.X - mouse.X) <= ThreadInput.DoubleClickAcross && Math.Abs(now.Y - mouse.Y) <= ThreadInput.DoubleClickAcross)
        {
            Desk.Send(window, Wm.SystemCommand, SystemCommand.Close);
        }
    }

    /// <summary>Opens it with its corner at a point; how long it was open where a press beside it closed it.</summary>
    private static TimeSpan? Open(Window window, Point at, bool byKeys)
    {
        if (!window.Has(Style.SystemMenu) || Handles.Of<SystemMenu>(MenuCalls.GetSystemMenu(window.Handle, 0)) is not { Items.Count: > 0 } menu)
        {
            return null;
        }
        Desk.Send(window, Wm.EnterMenuLoop);
        Desk.Send(window, Wm.InitMenu, window.OwnMenu);
        Say(0, Opens | (byKeys ? 0 : ByMouse));
        Desk.Send(window, Wm.InitMenuPopup, window.OwnMenu, 1 << 16);
        Ended ended = Run(window, menu, at, byKeys, lightsFirst: byKeys, (item, byMouse) => Say(item.Id, ((item.How & (SystemMenu.Gray | SystemMenu.Off)) != 0 ? (int)(SystemMenu.Gray | SystemMenu.Off) : 0) | (byMouse ? ByMouse : 0)));
        if (!window.Destroyed)
        {
            Desk.Send(window, Wm.UninitMenuPopup, window.OwnMenu, 1 << 16);
            Desk.Send(window, Wm.MenuSelect, WindowKeeper.Pair(0, None));
            Desk.Send(window, Wm.ExitMenuLoop);
        }
        if (ended.Taken is { } taken && !window.Destroyed)
        {
            Desk.Send(window, Wm.SystemCommand, taken.Id, ended.Where);
        }
        else if (ended.Unknown is { } letter && !window.Destroyed)
        {
            // A letter of nothing in it may be one of the main window's menu.
            Desk.Send(window.Top, Wm.SystemCommand, SystemCommand.KeyMenu, letter);
        }
        return ended.IsClosed || ended.Taken is not null ? null : ended.Open;

        void Say(nint item, int how) => Desk.Send(window, Wm.MenuSelect, WindowKeeper.Pair((int)item, OfSystem | IsLit | how), window.OwnMenu);
    }

    /// <summary>Opens a control's menu with its corner at a point; the number of what is taken in it, 0 for nothing. By the keys its letters are marked and nothing is lit yet.</summary>
    public static int Take(Window window, SystemMenu menu, Point at, bool byKeys) => (int)(Run(window, menu, at, byKeys, lightsFirst: false, null).Taken?.Id ?? 0);

    /// <summary>How a menu ended: what was taken in it, and where the mouse took it, or else whether it was closed, by which letter where nothing in it has that, and after how long.</summary>
    private readonly record struct Ended(SystemMenu.Item? Taken, nint Where, bool IsClosed, char? Unknown, TimeSpan Open);

    private static Ended Run(Window window, SystemMenu menu, Point at, bool byKeys, bool lightsFirst, Action<SystemMenu.Item, bool>? told)
    {
        if (DropWindow.Of(window, DropWindow.OfMenu) is not { } drop || Builtin.Of<MenuRows>(Builtin.Part(drop.Window, MenuRows.ClassName, 1, 0)) is not { } rows)
        {
            return new Ended(null, 0, IsClosed: true, null, default);
        }
        long began = Stopwatch.GetTimestamp();
        (SystemMenu.Item Item, nint Where)? taken = null;
        TimeSpan open = default;
        rows.Told = told;
        rows.Taken = (item, byMouse) =>
        {
            taken = (item, byMouse ? WindowKeeper.Pair(Desk.Mine.Input.At.X, Desk.Mine.Input.At.Y) : 0);
            drop.Close();
        };
        Size room = rows.Begin(menu, byKeys);
        drop.Look = (rows.Look.Ground, rows.Look.Edge);
        drop.FitAt(at, at.Y, room.Width, room.Height, Around);
        WindowKeeper.Put(rows.Window, 0, new Rect(Around, Around, Around + room.Width, Around + room.Height), Place.NoZOrder | Place.NoActivate);
        drop.Show(null, () =>
        {
            // The wait for a message below ends with it, though the press that closed it is nobody's message.
            open = Stopwatch.GetElapsedTime(began);
            MessageCalls.PostMessageW(window.Handle, 0, 0, 0);
        });
        if (lightsFirst)
        {
            rows.LightFirst();
        }
        (bool isClosed, char? unknown) = Follow(window, drop, rows, Desk.Active);
        return new Ended(taken?.Item, taken?.Where ?? 0, isClosed, unknown, open);
    }

    /// <summary>Takes the thread's messages until the menu is gone; it goes too as another window comes in front. Whether it was closed here, not by a press, and the letter that did
    /// where nothing in it has that.</summary>
    private static unsafe (bool IsClosed, char? Unknown) Follow(Window window, DropWindow drop, MenuRows rows, nint front)
    {
        bool isClosed = false;
        char? unknown = null;
        while (Desk.Mine.Input.Dropped == drop)
        {
            Message message;
            if (MessageCalls.PeekMessageW(&message, 0, 0, 0, 0) == 0)
            {
                const int InMenu = 2;
                Desk.Send(window, Wm.EnterIdle, InMenu, drop.Window.Handle);
            }
            if (MessageCalls.GetMessageW(&message, 0, 0, 0) == 0)
            {
                Desk.Mine.Quit((int)message.W);
                Close();
                break;
            }
            bool isKey = message.Number is >= Wm.KeyDown and <= Wm.LastKey;
            if (message.Number is Wm.Char or Wm.SystemChar)
            {
                if (!rows.Letter((char)message.W))
                {
                    Desk.Send(window, Wm.MenuChar, WindowKeeper.Pair((int)message.W, OfSystem), window.OwnMenu);
                    unknown = (char)message.W;
                    Close();
                }
            }
            else if (!isKey || !Took((int)message.W, message.Number is Wm.KeyDown or Wm.SystemKeyDown))
            {
                MessageCalls.TranslateMessage(&message);
                if (!isKey)
                {
                    MessageCalls.DispatchMessageW(&message);
                }
            }
            if (Desk.Active != front)
            {
                Close();
            }
        }
        return (isClosed, unknown);

        void Close()
        {
            isClosed = true;
            drop.Close();
        }

        bool Took(int key, bool isDown)
        {
            if (!isDown)
            {
                return true;
            }
            switch (key)
            {
                case VirtualKey.Up or VirtualKey.Down:
                    rows.Step(key == VirtualKey.Up ? -1 : 1);
                    return true;
                case VirtualKey.Enter:
                    rows.TakeLit();
                    return true;
                case VirtualKey.Escape or VirtualKey.Alt or VirtualKey.F10:
                    Close();
                    return true;
                default:
                    return false;
            }
        }
    }
}
