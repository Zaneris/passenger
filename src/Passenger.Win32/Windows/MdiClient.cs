using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>The window an app's windows inside its main one stand in (MDICLIENT): which of them is active, and what becomes of the
/// others as one is opened, chosen, made large or small, or closed, each told in the order Windows tells it (tests/Win32Asks' mdi).</summary>
internal sealed unsafe partial class MdiClient(Window window) : SystemControl(window)
{
    /// <summary>The style by which a child has the styles it is asked for alone (MDIS_ALLCHILDSTYLES), and what any other is given.</summary>
    private const uint AnyStyles = 1, Given = Style.Child | Style.Visible | Style.ClipSiblings | Style.Caption | Style.SystemMenu | Style.SizeFrame | Style.MinimizeBox | Style.MaximizeBox;

    /// <summary>The active child, and the one that is large; either may have ended since.</summary>
    private nint active, large;

    private uint firstId;

    /// <summary>How many children were made here, by which the next that leaves its place to the system stands.</summary>
    private int made;

    /// <summary>The frame's own title, which it shows with a large child's behind it.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>CLIENTCREATESTRUCT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ClientAsked
    {
        public nint WindowMenu;
        public uint FirstChild;
    }

    /// <summary>MDICREATESTRUCTW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct ChildAsked
    {
        public char* Class, Title;
        public nint Owner;
        public int X, Y, Width, Height;
        public uint Style;
        public nint Parameter;
    }

    /// <summary>The one a window stands in as a child of its kind (WS_EX_MDICHILD); none for any other window.</summary>
    public static MdiClient? Of(Window window) => window.HasExtended(ExtendedStyle.OfMdi) ? Builtin.Of<MdiClient>(window.Parent) : null;

    public Window? Active => Desk.Of(active);

    /// <summary>The child that is large, over all others, once it is the active one.</summary>
    public Window? Filling => large == active ? Desk.Of(large) : null;

    protected override bool TakesKeys => false;

    protected override void Draw(DeviceContext context) => context.Fill(Client, Ground(context, Wm.ColorStatic, SystemColor.AppWorkspace));

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.NcCreate:
                Title = Window.Parent?.Text ?? string.Empty;
                TakeBars();
                return 1;
            case Wm.Create:
                firstId = ((Creating*)l)->Parameter is not 0 and nint given ? ((ClientAsked*)given)->FirstChild : 0;
                return 0;
            case Wm.Size:
                if (Desk.Of(large) is { } filling)
                {
                    WindowKeeper.Put(filling, 0, ChildStand.Over(Window, filling), Place.NoZOrder | Place.NoActivate);
                }
                BarsLater();
                return 0;
            case Wm.SetFocus:
                if (Active is { } keys && !keys.Has(Style.Minimize))
                {
                    Desk.FocusOn(keys.Handle);
                }
                return 0;
            case Wm.NcActivate:
                if (Active is { } lit)
                {
                    Desk.Send(lit, message, w, l);
                }
                return 1;
            case Wm.ParentNotify when (uint)(w & 0xFFFF) is Wm.LeftButtonDown or Wm.RightButtonDown or Wm.MiddleButtonDown:
                if (Window.Children.FirstOrDefault(child => child is { IsVisible: true, IsEnabled: true } && child.Bounds.Holds(new Point((short)l, (short)(l >> 16)))) is { } pressed && pressed.Handle != active)
                {
                    ToTop(pressed);
                }
                return 0;
            case Wm.HorizontalScroll or Wm.VerticalScroll:
                Scroll(upright: message == Wm.VerticalScroll, (int)(w & 0xFFFF), (int)(w >> 16) & 0xFFFF);
                return 0;
            case MdiMessage.CountBars:
                CountBars();
                return 0;
            case MdiMessage.Create:
                ChildAsked asked = *(ChildAsked*)l;
                return WindowCalls.CreateWindowExW(ExtendedStyle.OfMdi, asked.Class, asked.Title, asked.Style, asked.X, asked.Y, asked.Width, asked.Height, Window.Handle, 0, asked.Owner, l);
            case MdiMessage.GetActive:
                if (l != 0)
                {
                    *(int*)l = Desk.Of(active)?.Has(Style.Maximize) == true ? 1 : 0;
                }
                return active;
            case MdiMessage.SetMenu:
                return SetMenu(w);
            case MdiMessage.Next:
                Next(Child(w) ?? Active, back: l != 0);
                return 0;
            case MdiMessage.Cascade or MdiMessage.Tile:
                return Arrange(message == MdiMessage.Tile, (uint)w);
            case MdiMessage.ArrangeIcons:
                ChildStand.ArrangeSmall(Window);
                return 0;
            case MdiMessage.Activate or MdiMessage.Destroy or MdiMessage.Maximize or MdiMessage.Restore:
                return Child(w) is { } child ? Do(message, child) : 0;
            default:
                return null;
        }
    }

    private Window? Child(nint handle) => Desk.Of(handle) is { } child && child.Parent == Window ? child : null;

    private nint Do(uint message, Window child)
    {
        switch (message)
        {
            case MdiMessage.Activate when child.Handle != active:
                ToTop(child);
                break;
            case MdiMessage.Maximize:
                ChildStand.Show(child, ChildStand.Large);
                break;
            case MdiMessage.Restore:
                ChildStand.Show(child, ChildStand.Restored);
                break;
            case MdiMessage.Destroy:
                Close(child);
                break;
        }
        return 0;
    }

    /// <summary>Brings a child to the front, by which it becomes the active one.</summary>
    private static void ToTop(Window child) => WindowKeeper.Put(child, Place.Top, default, Place.NoMove | Place.NoSize);

    /// <summary>What a child about to be made is given: its styles, its number, and its place and size where it leaves them to the system.</summary>
    public void Ready(ref Creating asked)
    {
        if (Desk.Of(large) is { } filling)
        {
            ChildStand.Show(filling, ChildStand.Restored);
        }
        asked.Style |= Window.Has(AnyStyles) ? Style.Child | Style.ClipSiblings : Given;
        asked.Menu = (nint)firstId + Window.Children.Count;
        (Point at, Size size) = Arranging.Cascaded(new Size(Window.Client.Width, Window.Client.Height), made++);
        (asked.X, asked.Y) = asked.X == WindowKeeper.Default ? (at.X, at.Y) : (asked.X, asked.Y);
        (asked.Width, asked.Height) = (asked.Width == WindowKeeper.Default ? size.Width : asked.Width, asked.Height == WindowKeeper.Default ? size.Height : asked.Height);
    }

    /// <summary>A child was made, and is active from now on where it shows.</summary>
    public void Came(Window child)
    {
        Desk.Send(Window, MdiMessage.RefreshMenu);
        if (child.IsVisible && !child.Has(Style.Minimize))
        {
            ToTop(child);
        }
        BarsLater();
    }

    /// <summary>A child is the active one from now on, the one before told first; a large one's place is its own then.</summary>
    public void Activate(Window child)
    {
        if (child.Handle == active || !child.IsVisible || !child.IsEnabled)
        {
            return;
        }
        Window? before = Active;
        bool fills = child.Handle == large;
        if (before is not null)
        {
            Desk.Send(before, Wm.NcActivate, 0);
            Desk.Send(before, MdiMessage.Activate, before.Handle, child.Handle);
        }
        active = child.Handle;
        if (before is not null && before.Handle == large && !child.Has(Style.Maximize))
        {
            ChildStand.Show(child, ChildStand.Large);
        }
        WindowKeeper.Put(child, Place.Top, default, Place.NoMove | Place.NoSize | Place.NoActivate);
        if (Desk.Active == Window.Top.Handle)
        {
            Desk.Send(child, Wm.NcActivate, 1);
            TakeFocus();
        }
        Desk.Send(child, MdiMessage.Activate, before?.Handle ?? 0, child.Handle);
        if (fills)
        {
            TellFrame();
        }
    }

    /// <summary>The keys to this window, which gives them on to the active child.</summary>
    private void TakeFocus()
    {
        if (Desk.Focus == Window.Handle)
        {
            Desk.Send(Window, Wm.SetFocus, Window.Handle);
        }
        else
        {
            Desk.FocusOn(Window.Handle);
        }
    }

    /// <summary>The child behind one, or the one in front of it, over again at the end; none where no other shows.</summary>
    private Window? Beside(Window child, bool back)
    {
        List<Window> order = [.. Window.Children];
        int at = order.IndexOf(child), step = back ? -1 : 1;
        return Enumerable.Range(1, Math.Max(0, order.Count - 1)).Select(away => order[(((at + (away * step)) % order.Count) + order.Count) % order.Count]).FirstOrDefault(other => other is { IsVisible: true, IsEnabled: true });
    }

    /// <summary>Goes on to the next child, the one left going behind all others, or back to the last of them.</summary>
    public void Next(Window? from, bool back)
    {
        if (from is null || Beside(from, back) is not { } next)
        {
            return;
        }
        bool isLeft = from.Handle == active;
        ToTop(next);
        if (isLeft && !back)
        {
            WindowKeeper.Put(from, Place.Bottom, default, Place.NoMove | Place.NoSize | Place.NoActivate);
        }
    }

    /// <summary>Closes a child, the next one active in its stead.</summary>
    private void Close(Window child)
    {
        if (child.Handle == active)
        {
            Next(child, back: false);
        }
        if (child.Handle == active)
        {
            WindowKeeper.Show(child, shown: false);
            if (large == active)
            {
                large = 0;
                TellFrame();
                TellFrame();
            }
            Desk.Send(child, Wm.NcActivate, 0);
            Desk.Send(child, MdiMessage.Activate, child.Handle);
            active = 0;
            Desk.FocusOn(Window.Handle);
        }
        Desk.Send(Window, MdiMessage.RefreshMenu);
        nint id = child.Id;
        WindowKeeper.Destroy(child);
        foreach (Window other in Window.Children.Where(other => other.Id > id))
        {
            other.Id--;
        }
        BarsLater();
    }

    /// <summary>A child is another size: one just made large takes the place of the one that was, and the frame says whose window fills it.</summary>
    public void Sized(Window child, ShownState state)
    {
        if (state == ShownState.Maximized && large != child.Handle)
        {
            Window? before = Desk.Of(large);
            large = child.Handle;
            if (before is not null)
            {
                ChildStand.PutBack(before);
            }
            TellFrame();
        }
        else if (state != ShownState.Maximized && large == child.Handle)
        {
            large = 0;
            TellFrame();
        }
        bool wasSmall = child.IsTakenSmall;
        child.IsTakenSmall = state == ShownState.Minimized;
        if (wasSmall && !child.IsTakenSmall && child.Handle == active)
        {
            Desk.FocusOn(child.Handle);
        }
        BarsLater();
    }

    /// <summary>Has the frame show its title, with the large child's behind it while there is one.</summary>
    public void ShowTitle()
    {
        if (Window.Parent is not { } frame)
        {
            return;
        }
        string shown = Desk.Of(large) is { Text.Length: > 0 } filling ? $"{Title} - [{filling.Text}]" : Title;
        if (frame.Text != shown)
        {
            fixed (char* text = shown)
            {
                DefaultProcedure.Answer(frame, Wm.SetText, 0, (nint)text);
            }
        }
    }

    private void TellFrame()
    {
        ShowTitle();
        if (Window.Parent is { } frame)
        {
            WindowKeeper.Reframe(frame);
        }
    }

    /// <summary>The menu an app has its frame show (WM_MDISETMENU); the one before.</summary>
    private nint SetMenu(nint menu)
    {
        if (Window.Parent is not { } frame)
        {
            return 0;
        }
        nint before = frame.Menu;
        frame.Menu = menu;
        return before;
    }
}

/// <summary>What the window that holds an app's windows is asked, and tells them (WM_MDI).</summary>
internal static class MdiMessage
{
    public const uint Create = 0x220, Destroy = 0x221, Activate = 0x222, Restore = 0x223, Next = 0x224, Maximize = 0x225, Tile = 0x226, Cascade = 0x227, ArrangeIcons = 0x228, GetActive = 0x229, SetMenu = 0x230, RefreshMenu = 0x234, CountBars = 0x3F;
}
