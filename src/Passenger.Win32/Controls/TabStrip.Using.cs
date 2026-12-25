namespace Passenger.Win32;

/// <summary>What a person does with a tab control: a press on a tab, and the keys that go along them. Its holder is asked before another tab is
/// chosen, and told after.</summary>
internal sealed unsafe partial class TabStrip
{
    private const int NoTab = -1;

    /// <summary>The arrows at the end of tabs there is no room for, side by side: as large as Windows' are.</summary>
    private const int ArrowsWide = 38, ArrowsHigh = 19;

    /// <summary>The tab the keys went to where tabs are buttons: there Space or Enter chooses it.</summary>
    private int focused = NoTab;

    private int KeysAt => HasButtons && Holds(focused) ? focused : current;

    /// <summary>The button the mouse went down on.</summary>
    private int pressed = NoTab;

    /// <summary>The first tab shown where they are scrolled, and the arrows that do so.</summary>
    private int first;
    private Window? arrows;

    /// <summary>How far the tabs are scrolled away.</summary>
    private int Gone => first > 0 && first < tabs.Count ? tabs[first].At - Beside : 0;

    protected override bool HasTips => Window.Has(TabStyle.TellsOfTabs);

    protected override nint? PartAt(Point at) => TabAt(at) is >= 0 and int tab ? tab : null;

    private nint? Used(uint message, nint w, nint l)
    {
        const int WantsArrows = 0x1;
        switch (message)
        {
            case Wm.GetDialogCode:
                return WantsArrows;
            case Wm.NcHitTest:
                // Beside its tabs the mouse is whoever's it stands on.
                Point corner = Window.ClientCorner;
                return TabAt(new Point((short)l - corner.X, (short)(l >> 16) - corner.Y)) == NoTab ? Hit.Transparent : null;
            case Wm.LeftButtonDown or Wm.LeftButtonDoubleClick:
                int on = TabAt(new Point((short)l, (short)(l >> 16)));
                if (HasButtons)
                {
                    pressed = on;
                }
                else
                {
                    Choose(on);
                }
                return 0;
            case Wm.LeftButtonUp when HasButtons:
                Choose(TabAt(new Point((short)l, (short)(l >> 16))) is var over && over == pressed ? over : NoTab);
                pressed = NoTab;
                return 0;
            case Wm.KeyDown when HasButtons && (int)w is VirtualKey.Space or VirtualKey.Enter:
                Choose(KeysAt);
                return 0;
            case Wm.KeyDown:
                Go((int)w switch
                {
                    VirtualKey.Home => 0, VirtualKey.End => tabs.Count - 1,
                    VirtualKey.Left when !IsUpright => KeysAt - 1, VirtualKey.Right when !IsUpright => KeysAt + 1, VirtualKey.Up when IsUpright => KeysAt - 1, VirtualKey.Down when IsUpright => KeysAt + 1,
                    VirtualKey.Up or VirtualKey.Right => Beyond(1), VirtualKey.Down or VirtualKey.Left => Beyond(-1), _ => NoTab,
                });
                return 0;
            case Wm.SetFocus or Wm.KillFocus:
                Repaint();
                return 0;
            case Tcm.HitTest:
                const uint Nowhere = 0x1, OnLabel = 0x4;
                int under = TabAt(*(Point*)l);
                *(uint*)(l + sizeof(Point)) = under == NoTab ? Nowhere : OnLabel;
                return under;
            default:
                return null;
        }
    }

    private int TabAt(Point at) => tabs.FindIndex(tab => PlaceOf(tab) is var place && at.X >= place.Left && at.X < place.Right && at.Y >= place.Top && at.Y < place.Bottom);

    /// <summary>The tab over the one the keys are at, some rows on, or the nearest to that.</summary>
    private int Beyond(int by)
    {
        if (!Holds(KeysAt) || rows < 2)
        {
            return NoTab;
        }
        Tab from = tabs[KeysAt];
        int middle = from.At + (from.Length / 2);
        return tabs.Index().Where(tab => tab.Item.Row == from.Row - by).OrderBy(tab => middle < tab.Item.At ? tab.Item.At - middle : Math.Max(0, middle - tab.Item.At - tab.Item.Length + 1)).Select(tab => tab.Index).FirstOrDefault(NoTab);
    }

    /// <summary>The keys go to a tab, which chooses it where tabs aren't buttons.</summary>
    private void Go(int index)
    {
        if (!HasButtons)
        {
            Choose(index);
        }
        else if (Holds(index))
        {
            focused = index;
            Reveal(index);
        }
    }

    private void Choose(int index)
    {
        if (!Holds(index) || index == current || Notice.Tell(Window, Notice.TabChanging) != 0)
        {
            return;
        }
        (current, focused) = (index, index);
        LayOut();
        Reveal(index);
        Notice.Tell(Window, Notice.TabChanged);
    }

    /// <summary>The farthest its tabs are scrolled: until the last of them is whole before the arrows.</summary>
    private int LastFirst => tabs.FindIndex(tab => tabs[^1].At + tabs[^1].Length - tab.At + Beside <= Client.Width - ArrowsWide) is var fits and >= 0 ? fits : Math.Max(0, tabs.Count - 1);

    /// <summary>Tabs in one row that is too long are scrolled by two arrows at its end, which come and go as they are needed.</summary>
    private void Fit()
    {
        if (IsUpright || Window.Has(TabStyle.Multiline) || tabs.Count == 0 || tabs[^1].At + tabs[^1].Length <= Client.Width)
        {
            first = 0;
            if (arrows is { Destroyed: false } there)
            {
                WindowCalls.DestroyWindow(there.Handle);
            }
            arrows = null;
            return;
        }
        arrows ??= Builtin.Part(Window, "msctls_updown32", 1, UpDown.AcrossStyle);
        if (Builtin.Of<UpDown>(arrows) is { } steps)
        {
            steps.Steps ??= by => To(first + by);
        }
        (int left, int down) = (Client.Width - ArrowsWide, IsFar ? Client.Height - Depth : Depth - ArrowsHigh);
        WindowKeeper.Put(arrows!, 0, new Rect(left, down, left + ArrowsWide, down + ArrowsHigh), Place.NoZOrder | Place.NoActivate);
        first = Math.Clamp(first, 0, LastFirst);
    }

    private void To(int tab)
    {
        first = Math.Clamp(tab, 0, LastFirst);
        Repaint();
    }

    /// <summary>Scrolls no more than it must for a tab to be whole in sight.</summary>
    private void Reveal(int index)
    {
        if (arrows is null || !Holds(index))
        {
            return;
        }
        int ends = tabs[index].At + tabs[index].Length;
        To(index < first ? index : Math.Max(first, tabs.FindIndex(tab => ends - tab.At + Beside <= Client.Width - ArrowsWide) is var fits and >= 0 ? fits : index));
    }
}
