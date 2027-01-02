namespace Passenger.Win32;

/// <summary>user32's windows inside a window: what the system does with a message their frame or one of them leaves to it, the keys that are
/// theirs, and windows laid out together.</summary>
[Answers]
internal static unsafe class MdiCalls
{
    public static nint DefFrameProcW(nint handle, nint client, uint message, nint w, nint l)
    {
        if (Desk.Of(handle) is not { } frame)
        {
            return 0;
        }
        if (Builtin.Of<MdiClient>(Desk.Of(client)) is not { } holder)
        {
            return DefaultProcedure.Answer(frame, message, w, l);
        }
        switch (message)
        {
            case Wm.SetText:
                holder.Title = l == 0 ? string.Empty : new string((char*)l);
                holder.ShowTitle();
                return 1;
            case Wm.SetFocus:
                Desk.FocusOn(client);
                return 0;
            case Wm.NcActivate:
                Desk.Send(holder.Window, message, w, l);
                break;
            case Wm.Size when w != Small:
                WindowCalls.MoveWindow(client, 0, 0, (short)l, (short)(l >> 16), 1);
                break;
        }
        return DefaultProcedure.Answer(frame, message, w, l);
    }

    /// <summary>WM_SIZE's word for a window that is made small.</summary>
    private const nint Small = 1;

    public static nint DefMDIChildProcW(nint handle, uint message, nint w, nint l)
    {
        if (Desk.Of(handle) is not { } window)
        {
            return 0;
        }
        if (MdiClient.Of(window) is not { } holder)
        {
            return DefaultProcedure.Answer(window, message, w, l);
        }
        switch (message)
        {
            case Wm.Close:
                Desk.Send(holder.Window, MdiMessage.Destroy, handle);
                return 0;
            case Wm.SetFocus:
                holder.Activate(window);
                break;
            case Wm.ChildActivate:
                holder.Activate(window);
                return 0;
            case Wm.SetText:
                nint set = DefaultProcedure.Answer(window, message, w, l);
                holder.ShowTitle();
                return set;
            case Wm.Size:
                holder.Sized(window, window.Has(Style.Minimize) ? ShownState.Minimized : window.Has(Style.Maximize) ? ShownState.Maximized : ShownState.Normal);
                break;
            case Wm.WindowPosChanged when (((Placing*)l)->Flags & (Place.NoMove | Place.NoSize)) != (Place.NoMove | Place.NoSize):
                holder.BarsLater();
                break;
            case Wm.SystemCommand when ((int)w & SystemCommand.Mask) is SystemCommand.NextWindow or SystemCommand.PreviousWindow:
                Desk.Send(holder.Window, MdiMessage.Next, handle, ((int)w & SystemCommand.Mask) == SystemCommand.PreviousWindow ? 1 : 0);
                return 0;
        }
        return DefaultProcedure.Answer(window, message, w, l);
    }

    /// <summary>The keys that are a frame's: Control+F4 closes the active child, Control+F6 and Control+Tab go on to the next, with Shift back.</summary>
    public static int TranslateMDISysAccel(nint client, Message* message)
    {
        if (message->Number != Wm.KeyDown || Builtin.Of<MdiClient>(Desk.Of(client))?.Active is not { } child || InputCalls.GetKeyState(VirtualKey.Control) >= 0 || InputCalls.GetKeyState(VirtualKey.Alt) < 0)
        {
            return 0;
        }
        int command = (int)message->W switch
        {
            VirtualKey.F4 => SystemCommand.Close, VirtualKey.F6 or VirtualKey.Tab => InputCalls.GetKeyState(VirtualKey.Shift) < 0 ? SystemCommand.PreviousWindow : SystemCommand.NextWindow, _ => 0,
        };
        if (command == 0)
        {
            return 0;
        }
        Desk.Send(child, Wm.SystemCommand, command, message->W);
        return 1;
    }

    public static nint CreateMDIWindowW(char* className, char* title, uint style, int x, int y, int width, int height, nint client, nint instance, nint parameter) =>
        WindowCalls.CreateWindowExW(ExtendedStyle.OfMdi, className, title, style, x, y, width, height, client, 0, instance, parameter);

    public static ushort CascadeWindows(nint holder, uint how, Rect* within, uint count, nint* windows) => (ushort)Arranging.Cascade(Among(holder, count, windows), how, Within(holder, within));

    public static ushort TileWindows(nint holder, uint how, Rect* within, uint count, nint* windows) => (ushort)Arranging.Tile(Among(holder, count, windows), how, Within(holder, within));

    /// <summary>The small windows in another put in rows; how high a row is.</summary>
    public static uint ArrangeIconicWindows(nint holder) => Desk.Of(holder) is { } held && ChildStand.ArrangeSmall(held) > 0 ? ChildStand.SmallHeight : 0u;

    private static IEnumerable<Window> Among(nint holder, uint count, nint* windows)
    {
        if (windows == null)
        {
            return Desk.Of(holder) is { } held && held != Desk.Desktop ? [.. held.Children] : [.. Desk.Tops];
        }
        List<Window> named = [];
        for (uint i = 0; i < count; i++)
        {
            if (Desk.Of(windows[i]) is { } window)
            {
                named.Add(window);
            }
        }
        return named;
    }

    private static Rect Within(nint holder, Rect* within) => within != null ? *within : Desk.Of(holder) is { } held && held != Desk.Desktop ? new Rect(0, 0, held.Client.Width, held.Client.Height) : Screen.Main.Work;
}
