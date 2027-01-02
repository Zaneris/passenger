using SkiaSharp;

namespace Passenger.Win32;

/// <summary>What the system does with a message a window leaves to it (DefWindowProc).</summary>
internal static unsafe class DefaultProcedure
{
    /// <summary>WM_MOUSEACTIVATE's yes.</summary>
    private const int Activates = 1;

    /// <summary>Whether the key that opens a menu went down and no other has since.</summary>
    [ThreadStatic] private static bool opensMenu;

    /// <summary>A key goes down, and one that waits to open a menu opens none: said here as a text box takes most keys itself, and its keys never come this far.</summary>
    public static void KeyWent() => opensMenu = false;

    public static nint Answer(Window window, uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.NcCreate:
                return 1;
            case Wm.NcCalcSize when window.IsChild && window.Has(Style.Minimize):
                Rect* small = (Rect*)l;
                (small->Right, small->Bottom) = (small->Left, small->Top);
                return 0;
            case Wm.NcCalcSize:
                *(Rect*)l = Frames.Inner(*(Rect*)l, window.Style, window.ExtendedStyle);
                ((Rect*)l)->Top += ChildMenuBar.Of(window) is null ? 0 : ChildMenuBar.Height;
                return 0;
            case Wm.SetText:
                // A window of Windows' holds no longer one, and has none then: what people type in, and what files are shown in, keep their own.
                const int Most = ushort.MaxValue;
                string text = l == 0 ? string.Empty : new string((char*)l);
                window.Text = text.Length > Most ? string.Empty : text;
                window.FrameWaits |= window.IsShown && window.Has(Style.Caption);
                Shown.Follow(window);
                return 1;
            case Wm.GetText:
                return Strings.Put(window.Text, (char*)l, (int)w);
            case Wm.GetTextLength:
                return window.Text.Length;
            case Wm.SetRedraw:
                // As Windows does it: a window whose changes are not drawn is one not visible, its style alone saying so.
                window.Style = w != 0 ? window.Style | Style.Visible : window.Style & ~Style.Visible;
                return 0;
            case Wm.WindowPosChanging:
                Placing* changing = (Placing*)l;
                if ((changing->Flags & Place.NoSize) == 0 && WindowKeeper.IsHeldToLimits(window))
                {
                    WindowKeeper.Limit(window, ref changing->Width, ref changing->Height);
                }
                return 0;
            case Wm.WindowPosChanged:
                Placed(window, ((Placing*)l)->Flags);
                return 0;
            case Wm.Paint:
                Painting painting;
                PaintCalls.BeginPaint(window.Handle, &painting);
                PaintCalls.EndPaint(window.Handle, &painting);
                return 0;
            case Wm.EraseBackground or Wm.IconEraseBackground:
                return Erase(window, w);
            case Wm.NcPaint:
                Frames.Draw(window);
                return 0;
            case Wm.NcActivate:
                window.IsLit = w != 0;
                window.FrameWaits |= window.IsVisible;
                return 1;
            case Wm.Activate:
                if ((w & 0xFFFF) != 0 && !window.Has(Style.Minimize))
                {
                    Desk.FocusOn(window.Handle);
                }
                return 0;
            case Wm.Print:
                return Print(window, w, (uint)l);
            case Wm.SystemCommand:
                return HookCalls.May(HookCalls.Commands, w, l) ? Command(window, (int)w & 0xFFFF, l) : 0;
            case Wm.QueryEndSession:
                return 1;
            case Wm.Close:
                WindowCalls.DestroyWindow(window.Handle);
                return 0;
            case Wm.ColorEdit or Wm.ColorListBox:
                return Colors(w, SystemColor.Window);
            case Wm.ColorButton or Wm.ColorDialog or Wm.ColorScrollBar or Wm.ColorStatic:
                return Colors(w, SystemColor.ButtonFace);
            case Wm.NcHitTest:
                return Frames.HitAt(window, new Point((short)l, (short)(l >> 16)));
            case Wm.MouseActivate:
                return window.Parent is { } holder && Desk.Send(holder, message, w, l) is not 0 and nint does ? does : Activates;
            case Wm.NcLeftButtonDown or Wm.NcLeftButtonDoubleClick when (int)w is Hit.Across or Hit.Down:
                bool upright = (int)w == Hit.Down;
                BarPress.Take(window, window.Bars[upright ? 1 : 0], upright, () => Frames.BarOf(window, upright), window, 0, new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.NcLeftButtonDown or Wm.NcLeftButtonDoubleClick when (int)w == Hit.MenuBar:
                ChildMenuBar.Press(window, new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.NcMouseMove:
                Point on = new((short)l - window.Corner.X, (short)(l >> 16) - window.Corner.Y);
                Desk.Mine.Input.Heat(window, window.Parent is null ? ChildMenuBar.PartAt(window, on) : ChildFrame.PartAt(window, on));
                return 0;
            case Wm.NcLeftButtonDown or Wm.NcLeftButtonDoubleClick when ChildPress.Takes(window, (int)w):
                ChildPress.Press(window, (int)w, new Point((short)l, (short)(l >> 16)), twice: message == Wm.NcLeftButtonDoubleClick);
                return 0;
            case Wm.NcLeftButtonDown when window.Parent is null && (short)w is Hit.Title:
                return Desk.Send(window, Wm.SystemCommand, SystemCommand.Move + Hit.Title, l);
            case Wm.NcLeftButtonDown when (short)w is >= Hit.Left and <= Hit.FootRight && SizedBy(window) is { } sized:
                return Desk.Send(sized, Wm.SystemCommand, SystemCommand.Size | ((short)w - Hit.Left + 1), l);
            case Wm.NcLeftButtonDoubleClick when window.Parent is null && (short)w is Hit.Title && window.Has(Style.MaximizeBox):
                return Desk.Send(window, Wm.SystemCommand, window.Has(Style.Maximize) ? SystemCommand.Restore : SystemCommand.Maximize, l);
            case Wm.SetCursor:
                return SetCursor(window, w, l);
            case Wm.CancelMode:
                if (Desk.Capture == window.Handle)
                {
                    Desk.CaptureBy(0);
                }
                return 0;
            case Wm.MouseWheel or Wm.MouseWheelAcross:
                return window.Parent is { } under ? Desk.Send(under, message, w, l) : 0;
            case Wm.RightButtonUp:
                Desk.Send(window, Wm.ContextMenu, window.Handle, WindowKeeper.Pair(window.ClientCorner.X + (short)l, window.ClientCorner.Y + (short)(l >> 16)));
                return 0;
            case Wm.NcRightButtonUp:
                Desk.Send(window, Wm.ContextMenu, window.Handle, l);
                return 0;
            case Wm.ContextMenu when BarPress.OwnAt(window, l) is { } down:
                BarPress.Offer(window, window.Bars[down ? 1 : 0], down, Frames.BarOf(window, down), window, 0, new Point((short)l, (short)(l >> 16)));
                return 0;
            case Wm.ContextMenu or Wm.Help:
                return window.Parent is { } around ? Desk.Send(around, message, w, l) : 0;
            case Wm.KeyDown or Wm.SystemKeyDown or Wm.KeyUp or Wm.SystemKeyUp or Wm.SystemChar:
                Key(window, message, (int)w, withAlt: (l & (1 << 29)) != 0);
                return 0;
            case Wm.ChangeMarks or Wm.UpdateMarks or Wm.QueryMarks:
                return Marks.Answer(window, message, w);
            case Wm.KeyToItem or Wm.CharToItem:
                return -1;
            case Wm.SetIcon:
                return SetIcon(window, w, l);
            case Wm.GetIcon:
                return w == LargeIcon ? window.LargeIcon : window.SmallIcon;
            default:
                return 0;
        }
    }

    /// <summary>The top window a press on an edge sizes: its own, or that of a part without edges to size it by, as a status bar's grip; null for none.</summary>
    private static Window? SizedBy(Window window) => window.Parent is null ? window : !window.Has(Style.SizeFrame) && window.Top.Has(Style.SizeFrame) ? window.Top : null;

    private const nint LargeIcon = 1;

    private static nint SetIcon(Window window, nint which, nint icon)
    {
        nint before = which == LargeIcon ? window.LargeIcon : window.SmallIcon;
        (window.LargeIcon, window.SmallIcon) = which == LargeIcon ? (icon, window.SmallIcon) : (window.LargeIcon, icon);
        Shown.Icon(window);
        return before;
    }

    /// <summary>What a top window's frame or the system's keys ask of it.</summary>
    private static nint Command(Window window, int command, nint with)
    {
        const int Maximized = 3, Minimized = 6, Restored = 9;
        switch (command & SystemCommand.Mask)
        {
            case SystemCommand.Move or SystemCommand.Size when (command & ~SystemCommand.Mask) is not 0 and int by && window is { Parent: null, IsVisible: true } && Desk.Mine.Input.GiveUpPress():
                // The person holds it, by a bar of the program's own: the system takes it along, as by its title bar.
                Desk.CaptureBy(0);
                WindowSystem.It?.TakeAlong(window.Handle, (command & SystemCommand.Mask) == SystemCommand.Move ? 0 : by);
                return 0;
            case SystemCommand.Move or SystemCommand.Size:
                ChildPress.Drag(window, command);
                return 0;
            case SystemCommand.KeyMenu when with == '-' && WindowMenu.MeantBy(window) is { } meant:
                WindowMenu.OpenUnder(meant);
                return 0;
            case SystemCommand.MouseMenu:
                WindowMenu.OpenUnder(window, byIcon: true);
                return 0;
            case SystemCommand.Close:
                return Desk.Send(window, Wm.Close);
            case SystemCommand.Minimize or SystemCommand.Maximize or SystemCommand.Restore:
                int asked = command & SystemCommand.Mask;
                WindowCalls.ShowWindow(window.Handle, asked == SystemCommand.Minimize ? Minimized : asked == SystemCommand.Maximize ? Maximized : Restored);
                return 0;
            default:
                return 0;
        }
    }

    /// <summary>The mouse's look over a window: its holders' to say first, then its class's own over its client area, an arrow over the
    /// rest.</summary>
    private static nint SetCursor(Window window, nint over, nint where)
    {
        if (window.Parent is { } holder && Desk.Send(holder, Wm.SetCursor, over, where) != 0)
        {
            return 1;
        }
        const nint Falling = 32642, Rising = 32643, Across = 32644, Down = 32645;
        bool isClient = (short)where == Hit.Client;
        if (isClient && (Desk.Of(over) ?? window).Class.Cursor == 0)
        {
            return 0;
        }
        if ((short)where == Hit.Error && (uint)(where >> 16) is Wm.LeftButtonDown or Wm.RightButtonDown or Wm.MiddleButtonDown)
        {
            // A form that waits for its dialog says so to whoever presses it.
            SystemCalls.MessageBeep(0);
        }
        InputCalls.SetCursor(isClient ? (Desk.Of(over) ?? window).Class.Cursor : InputCalls.LoadCursorW(0, (short)where switch
        {
            Hit.Left or Hit.Right => Across, Hit.Top or Hit.Foot => Down, Hit.TopLeft or Hit.FootRight => Falling, Hit.TopRight or Hit.FootLeft => Rising, _ => InputCalls.Arrow,
        }));
        return isClient ? 0 : 1;
    }

    /// <summary>The keys the system takes: Alt+F4 closes, the menu key and Shift+F10 ask for a menu where the keys are, Alt or F10 alone,
    /// and Alt with a letter, for the window's own.</summary>
    private static void Key(Window window, uint message, int key, bool withAlt)
    {
        switch (message)
        {
            case Wm.SystemChar when withAlt && key != VirtualKey.Enter:
                Desk.Send(window, Wm.SystemCommand, SystemCommand.KeyMenu, key);
                break;
            case Wm.SystemKeyDown or Wm.KeyDown:
                opensMenu = message == Wm.SystemKeyDown && key is VirtualKey.Alt or VirtualKey.F10 && InputCalls.GetKeyState(VirtualKey.Shift) >= 0;
                if (message == Wm.SystemKeyDown && key == VirtualKey.F4 && MenuCalls.MayClose(window.Top))
                {
                    Desk.Send(window.Top, Wm.SystemCommand, SystemCommand.Close);
                }
                else if (key == VirtualKey.F10 && InputCalls.GetKeyState(VirtualKey.Shift) < 0)
                {
                    Desk.Send(window, Wm.ContextMenu, window.Handle, -1);
                }
                else if (key == VirtualKey.F1)
                {
                    HelpFor.Ask(window, window, (int)window.Id);
                }
                break;
            case Wm.KeyUp when key == VirtualKey.Menu:
                Desk.Send(window, Wm.ContextMenu, window.Handle, -1);
                break;
            case Wm.KeyUp or Wm.SystemKeyUp when opensMenu && key is VirtualKey.Alt or VirtualKey.F10:
                opensMenu = false;
                Desk.Send(window.Top, Wm.SystemCommand, SystemCommand.KeyMenu);
                break;
        }
    }

    /// <summary>Where a window went and what size it is now, said as messages of their own.</summary>
    private static void Placed(Window window, uint flags)
    {
        if ((flags & Place.NoClientMove) == 0)
        {
            Desk.Send(window, Wm.Move, 0, WindowKeeper.Pair(window.Bounds.Left + window.Client.Left, window.Bounds.Top + window.Client.Top));
        }
        if ((flags & Place.NoClientSize) == 0)
        {
            Desk.Send(window, Wm.Size, SizedAs(window), WindowKeeper.Pair(window.Client.Width, window.Client.Height));
        }
    }

    /// <summary>How a window stands, as WM_SIZE says it: at its own size, as an icon, or over the whole screen.</summary>
    public static nint SizedAs(Window window)
    {
        const int Restored = 0, Minimized = 1, Maximized = 2;
        return window.Has(Style.Minimize) ? Minimized : window.Has(Style.Maximize) ? Maximized : Restored;
    }

    private static nint Erase(Window window, nint context)
    {
        if (DeviceContext.Of(context) is not { } held || SystemColors.BrushOf(window.Class.Background) is not { } brush)
        {
            return 0;
        }
        held.Fill(new Rect(0, 0, window.Client.Width, window.Client.Height), brush);
        return 1;
    }

    /// <summary>The colors a control is drawn in where its holder names none, and the brush of its ground.</summary>
    private static nint Colors(nint context, int ground)
    {
        if (DeviceContext.Of(context) is { State: { } state })
        {
            (state.TextColor, state.BackColor) = (SystemColors.Of(SystemColor.WindowText), SystemColors.Of(ground));
        }
        return SystemColors.Brush(ground);
    }

    /// <summary>WM_PRINT: a window's frame, ground, client area and children drawn on a device context of another's.</summary>
    public static nint Print(Window window, nint context, uint parts, ControlEdge? edge = null)
    {
        if (DeviceContext.Of(context) is not { } held || ((parts & PrintPart.CheckVisible) != 0 && !window.IsShown))
        {
            return 0;
        }
        if ((parts & PrintPart.Frame) != 0)
        {
            Frames.Draw(window, held, edge);
        }
        int saved = held.Save();
        Shift(held, window.Client.Left, window.Client.Top);
        held.ClipTo(new Rect(0, 0, window.Client.Width, window.Client.Height));
        if ((parts & PrintPart.Background) != 0)
        {
            Desk.Send(window, Wm.EraseBackground, context);
        }
        if ((parts & PrintPart.Client) != 0)
        {
            Desk.Send(window, Wm.PrintClient, context, (nint)parts);
        }
        if ((parts & PrintPart.Children) != 0)
        {
            foreach (Window child in window.Children.AsEnumerable().Reverse().Where(child => child.IsVisible).ToArray())
            {
                int each = held.Save();
                Shift(held, child.Bounds.Left, child.Bounds.Top);
                Desk.Send(child, Wm.Print, context, (nint)parts);
                held.Restore(each);
            }
        }
        held.Restore(saved);
        return 0;

        static void Shift(DeviceContext context, int x, int y) => context.State.Viewport = new Point(context.State.Viewport.X + x, context.State.Viewport.Y + y);
    }
}
