using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a person does in a list view and what its holder hears of it, each as Windows told tests/Win32Asks' views: the keys, the letters, the mouse on an item,
/// on its check box and beside them all, the wheel, and a label written in its place.</summary>
internal sealed unsafe partial class ListView
{
    /// <summary>What it tells its holder of (LVN_, NM_).</summary>
    private const int ToldOfSoon = -113, Changing = -100, HasChanged = -101, HeadPressed = -108, Dragging = -109, DraggingRight = -111, Opened = -114, RangeChanged = -115, KeyPressed = -155, Writes = -175, Wrote = -176, AsksItem = -177, AsksFind = -179, AsksTip = -158,
        Pressed = -2, PressedTwice = -3, Entered = -4, PressedRight = -5, GotKeys = -7, LostKeys = -8;

    /// <summary>The timer after which a label pressed again is written in, by the number Windows Forms knows it by.</summary>
    private const int WritesTimer = 42, HeadingTimer = 44;

    /// <summary>How long letters typed one after another are looked for together, in milliseconds.</summary>
    private const int Together = 1000;

    private const int RowsEachNotch = 3;

    /// <summary>What of an item a point is on (LVHT_).</summary>
    private const int Nowhere = 1, OnIcon = 2, OnLabel = 4, OnCheck = 8;

    /// <summary>NMLISTVIEW, and what NMITEMACTIVATE has behind it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Told
    {
        public Notice Header;
        public int Index, Cell;
        public uint Now, Before, Changed;
        public Point At;
        public nint Data;
        public uint Keys;
    }

    /// <summary>NMLVDISPINFO, with the room of what an item has behind its group.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Asking
    {
        public Notice Header;
        public Given Item;
        private fixed long rest[5];
    }

    /// <summary>NMLVFINDITEM.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Finding
    {
        public Notice Header;
        public nint From;
        public uint How;
        public char* Words;
        public nint Data;
        public Point At;
        public uint Way;
    }

    /// <summary>NMLVGETINFOTIP.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Tipping
    {
        public Notice Header;
        public uint Flags;
        public char* Words;
        public int Room, Index, Cell;
        public nint Data;
    }

    /// <summary>NMLVODSTATECHANGE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Range
    {
        public Notice Header;
        public int From, To;
        public uint Now, Before;
    }

    /// <summary>NMLVKEYDOWN, which has no room between its parts.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Keyed
    {
        public Notice Header;
        public ushort Key;
        public uint Flags;
    }

    /// <summary>NMLVCACHEHINT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Soon
    {
        public Notice Header;
        public int From, To;
    }

    /// <summary>Tells a holder that has the items which are about to be asked for, as one that reads them from a database reads them at once.</summary>
    private void TellSoon(int from, int to)
    {
        if (IsAsked && from < to)
        {
            Soon soon = new() { From = from, To = to - 1 };
            Send(ToldOfSoon, ref soon.Header);
        }
    }

    /// <summary>How many items there are where its holder has them (LVS_OWNERDATA), which of them are chosen, all it keeps of them, and those asked for since it last changed.</summary>
    private int askedCount;
    private readonly Runs askedChosen = new();
    private readonly Dictionary<int, Item> asked = [];

    /// <summary>The item the keys are at, and the one that choosing several goes from; -1 for none yet.</summary>
    private int focused = -1;
    private int anchor = -1;

    private int turned;
    private string typed = string.Empty;
    private long typedAt;

    private LabelBox? writing;
    private int writes = -1;

    /// <summary>Whether the program has the items, and is asked for each that is needed.</summary>
    public bool IsAsked => Window.Has(ListViewStyle.AsksForItems);

    private bool ChoosesOne => Window.Has(ListViewStyle.OneOnly);

    private bool IsLooking => typed.Length > 0 && Ticks.Now - typedAt < Together;

    public int Count => IsAsked ? askedCount : Items.Count;

    /// <summary>An item, asked of its holder where that has them.</summary>
    public Item At(int index)
    {
        if (!IsAsked)
        {
            return Items[index];
        }
        if (!asked.TryGetValue(index, out Item? held))
        {
            asked[index] = held = Ask(index);
        }
        held.State = (askedChosen.Holds(index) ? Selected : 0) | (held.State & StateMask);
        return held;
    }

    private Item Ask(int index)
    {
        const int Room = 1024;
        Item made = new();
        char* text = stackalloc char[Room];
        // Side by side they show their names alone, and a program's item may have no other cell.
        int cells = Kind is ListViewStyle.Details or ListViewStyle.Tiles ? Math.Max(1, Columns.Count) : 1;
        for (int cell = 0; cell < cells; cell++)
        {
            text[0] = '\0';
            Asking asks = new() { Item = new Given { Mask = HasText | (cell == 0 ? HasPicture | HasState | HasIndent : 0), Index = index, Cell = cell, StateMask = StateMask, Text = text, Room = Room, Picture = -1 } };
            Send(AsksItem, ref asks.Header);
            if (cell > 0)
            {
                made.Cells.Add(string.Empty);
            }
            else
            {
                (made.Picture, made.Indent, made.State) = (asks.Item.Picture, asks.Item.Indent, asks.Item.State & StateMask);
            }
            made.Cells[cell] = TextAt(asks.Item.Text);
        }
        return made;
    }

    /// <summary>Tells its holder, by a structure that begins with who tells it.</summary>
    private nint Send(int what, ref Notice header)
    {
        header = new Notice { From = Window.Handle, Id = Window.Id, What = what };
        fixed (Notice* told = &header)
        {
            return Desk.Tell(Window, Wm.Notify, Window.Id, (nint)told);
        }
    }

    private nint Tell(int what, int index, int cell = 0, Point at = default)
    {
        Told told = new() { Index = index, Cell = cell, At = at, Data = !IsAsked && Holds(index) ? Items[index].Data : 0 };
        return Send(what, ref told.Header);
    }

    private uint StateOf(int index) => (IsAsked ? askedChosen.Holds(index) ? Selected : 0 : Items[index].State & ~Focused) | (index == focused ? Focused : 0);

    private bool IsChosen(int index) => (StateOf(index) & Selected) != 0;

    /// <summary>Gives an item a state, told of before and after; its holder may refuse it.</summary>
    private void Set(int index, uint state, uint mask)
    {
        if ((state & mask & Focused) != 0 && focused != index && Holds(focused))
        {
            Set(focused, 0, Focused);
        }
        if (ChoosesOne && (state & mask & Selected) != 0)
        {
            Let(but: index);
        }
        uint before = StateOf(index), now = (before & ~mask) | (state & mask);
        if (now == before)
        {
            return;
        }
        Told told = new() { Index = index, Now = now, Before = before, Changed = HasState, Data = IsAsked ? 0 : Items[index].Data };
        if (Send(Changing, ref told.Header) != 0 || !Holds(index))
        {
            return;
        }
        focused = (now & Focused) != 0 ? index : focused == index ? -1 : focused;
        headed = focused >= 0 ? -1 : headed;
        Keep(index, now & ~Focused);
        Repaint();
        Send(HasChanged, ref told.Header);
    }

    private void Keep(int index, uint state)
    {
        if (!IsAsked)
        {
            chosenCount += ((state & Selected) != 0 ? 1 : 0) - ((Items[index].State & Selected) != 0 ? 1 : 0);
            Items[index].State = state;
        }
        else if ((state & Selected) != 0)
        {
            askedChosen.Add(index, index);
        }
        else
        {
            askedChosen.Remove(index, index);
        }
    }

    /// <summary>Lets go of the items chosen, the one the keys are at first. Those a program has are let go of all at once.</summary>
    private void Let(int but = -1)
    {
        if (IsAsked)
        {
            if (askedChosen.Count > (askedChosen.Holds(but) ? 1 : 0))
            {
                askedChosen.Clear();
                Repaint();
                Told told = new() { Index = -1, Before = Selected, Changed = HasState };
                Send(HasChanged, ref told.Header);
            }
            return;
        }
        if (Holds(focused) && focused != but)
        {
            Set(focused, 0, Selected);
        }
        for (int i = 0; i < Items.Count && chosenCount > (Holds(but) && IsChosen(but) ? 1 : 0); i++)
        {
            Steps++;
            if (i != but && (Items[i].State & Selected) != 0)
            {
                Set(i, 0, Selected);
            }
        }
    }

    private void ChooseAlone(int index, bool again = false)
    {
        Let(but: again ? -1 : index);
        if (Holds(index))
        {
            Set(index, Selected | Focused, Selected | Focused);
            anchor = index;
        }
    }

    /// <summary>All from where choosing began to an item, and no other unless they are added.</summary>
    private void ChooseTo(int index, bool adds)
    {
        ListViewLayout at = Layout;
        (int one, int other) = (at.PlaceOf(Math.Clamp(anchor, 0, Count - 1)), at.PlaceOf(index));
        (int from, int to) = (Math.Min(one, other), Math.Max(one, other));
        if (IsAsked)
        {
            if (!adds)
            {
                Let();
            }
            Set(index, Focused, Focused);
            askedChosen.Add(from, to);
            Repaint();
            Range told = new() { From = from, To = to, Now = Selected };
            Send(RangeChanged, ref told.Header);
            return;
        }
        int[] within = [.. Enumerable.Range(from, to - from + 1).Select(at.At).Order()];
        HashSet<int> kept = [.. within];
        List<int> others = [];
        for (int i = 0, left = adds ? 0 : chosenCount - within.Count(IsChosen); i < Items.Count && others.Count < left; i++)
        {
            Steps++;
            if (!kept.Contains(i) && (Items[i].State & Selected) != 0)
            {
                others.Add(i);
            }
        }
        // Each is told as it comes among them all, whether it is let go or chosen.
        foreach (int i in others.Concat(within).Order())
        {
            uint keys = i == index ? Focused : 0;
            if (Holds(i))
            {
                Set(i, kept.Contains(i) ? Selected | keys : 0, Selected | keys);
            }
        }
    }

    /// <summary>Scrolls no more than it must for an item to show whole.</summary>
    private void Reveal(int index)
    {
        if (!Holds(index))
        {
            return;
        }
        ListViewLayout at = Layout;
        if (Kind == ListViewStyle.List)
        {
            int column = index / at.PerColumn;
            shownAcross = column < shownAcross ? column : column >= shownAcross + at.PerRow ? column - at.PerRow + 1 : shownAcross;
        }
        else if (Kind == ListViewStyle.Details && !at.IsGrouped)
        {
            int page = at.Down.Page;
            shownDown = index < shownDown ? index : index >= shownDown + page ? index - page + 1 : shownDown;
        }
        else
        {
            Rect whole = at.Of(index).Whole;
            // Up at the very first row the heading over it comes in sight with it.
            int above = at.IsGrouped && at.RowOf(at.PlaceOf(index)) == 0 ? at.Blocks(0).Head.Height : 0;
            shownDown += whole.Top < at.Header + above ? whole.Top - above - at.Header : Math.Max(0, whole.Bottom - Client.Height);
            shownAcross += !at.IsFree ? 0 : whole.Left < 0 ? whole.Left : Math.Max(0, whole.Right - Client.Width);
        }
        Moved();
    }

    protected override bool HasTips => (extended & ListViewStyle.TellsOfItems) != 0;

    protected override nint? PartAt(Point at) => Hits(at).Item is >= 0 and int item ? item : null;

    /// <summary>Whether an item's name is longer than its column shows; its tip says the whole of it where the program says nothing else.</summary>
    private bool IsCut(int index)
    {
        return Kind == ListViewStyle.Details && Columns.Count > 0 && Layout.Of(index).Label.Left + (2 * FirstText) + Shown.Width(At(index).Cells[0], kerned: true) > LeftOf(0) + Columns[0].Width;
    }

    /// <summary>The words of the tip of the item under the mouse, its holder asked for them (LVN_GETINFOTIP).</summary>
    private nint TellOf()
    {
        const int Room = 1024;
        Point corner = Window.ClientCorner, mouse = Desk.Mine.Input.At;
        if (PartAt(new Point(mouse.X - corner.X, mouse.Y - corner.Y)) is not { } item)
        {
            return 0;
        }
        char* words = stackalloc char[Room];
        string name = IsCut((int)item) ? At((int)item).Cells[0] : string.Empty;
        int length = Math.Min(name.Length, Room - 1);
        name.AsSpan(0, length).CopyTo(new Span<char>(words, Room));
        words[length] = '\0';
        Tipping told = new() { Words = words, Room = Room, Index = (int)item };
        Send(AsksTip, ref told.Header);
        ToolTips.Say(TextAt(words));
        return 1;
    }

    private nint? Used(uint message, nint w, nint l)
    {
        Point point = new((short)l, (short)(l >> 16));
        switch (message)
        {
            case Wm.SetFocus or Wm.KillFocus:
                Desk.Mine.Stop(Window.Handle, WritesTimer);
                Repaint();
                Tell(message == Wm.SetFocus ? GotKeys : LostKeys, -1);
                return 0;
            case Wm.GetDialogCode:
                const int WantsArrows = 0x1, WantsCharacters = 0x80;
                return WantsArrows | WantsCharacters;
            case Wm.KeyDown:
                Desk.Mine.Stop(Window.Handle, WritesTimer);
                Keyed keyed = new() { Key = (ushort)w };
                Send(KeyPressed, ref keyed.Header);
                Key((int)w);
                return 0;
            case Wm.Char:
                Type((char)w);
                return 0;
            case Wm.MouseMove when (extended & ListViewStyle.ChoosesByRest) != 0:
                Follow(Hits(point).Item);
                return null;
            case Wm.MouseHover when (extended & ListViewStyle.ChoosesByRest) != 0:
                RestsOn(Hits(point).Item);
                return 0;
            case Wm.LeftButtonDown or Wm.RightButtonDown:
                Press(point, right: message == Wm.RightButtonDown);
                return 0;
            case Wm.LeftButtonDoubleClick:
                PressTwice(point);
                return 0;
            case Wm.MouseWheel when !IsHeldDown(VirtualKey.Control):
                Turn((short)(w >> 16));
                return 0;
            case Wm.VerticalScroll:
                ScrollDown((int)w & 0xFFFF, (int)(w >> 16) & 0xFFFF);
                return 0;
            case Wm.HorizontalScroll:
                ScrollAcross((int)w & 0xFFFF, (int)(w >> 16) & 0xFFFF);
                return 0;
            case Wm.Timer when w == FrameTimer:
                ReachOn();
                return 0;
            case Wm.StyleChanged:
                if (Arranges)
                {
                    Unplace();
                }
                Changed();
                return null;
            case Wm.Timer when w == HeadingTimer:
                Desk.Mine.Stop(Window.Handle, HeadingTimer);
                pressed?.Invoke();
                pressed = null;
                return 0;
            case Wm.Timer when w == WritesTimer:
                Desk.Mine.Stop(Window.Handle, WritesTimer);
                WriteWherePressed();
                return 0;
            case Wm.Command when writing is { } box && l == box.Handle:
                box.Hear((int)(w >> 16) & 0xFFFF);
                return 0;
            default:
                return null;
        }
    }

    private static bool IsHeldDown(int key) => InputCalls.GetKeyState(key) < 0;

    private void Key(int key)
    {
        if (Count == 0)
        {
            return;
        }
        bool shift = IsHeldDown(VirtualKey.Shift) && !ChoosesOne, control = IsHeldDown(VirtualKey.Control);
        switch (key)
        {
            case VirtualKey.Space when control && Holds(focused):
                Set(focused, IsChosen(focused) ? 0 : Selected, Selected);
                anchor = focused;
                return;
            case VirtualKey.Space when Holds(focused) && !IsLooking:
                if (HasChecks)
                {
                    Check(focused);
                }
                else
                {
                    Set(focused, Selected, Selected);
                }
                return;
            case VirtualKey.Enter:
                // It opens whether one is chosen or not, and where the keys are at none.
                Tell(Entered, focused);
                Tell(Opened, focused);
                return;
            case VirtualKey.Left or VirtualKey.Right when Kind == ListViewStyle.Details:
                ScrollAcross(key == VirtualKey.Left ? 0 : 1, 0);
                return;
        }
        if (Layout.IsGrouped)
        {
            KeyInGroups(key, shift, control && !ChoosesOne);
            return;
        }
        if (Next(key) is not { } to || to == focused)
        {
            return;
        }
        if (shift)
        {
            ChooseTo(to, adds: control);
        }
        else if (control)
        {
            Set(to, Focused, Focused);
        }
        else
        {
            ChooseAlone(to);
        }
        Reveal(to);
    }

    /// <summary>The item a key goes to; none for one that goes to no item.</summary>
    private int? Next(int key)
    {
        ListViewLayout at = Layout;
        int here = Holds(focused) ? at.PlaceOf(focused) : -1, last = Count - 1;
        if (at.IsFree && here >= 0 && Count > 0)
        {
            return NextFreely(at, key);
        }
        if (key == VirtualKey.End && Kind == ListViewStyle.LargeIcons && here >= 0)
        {
            // Among large pictures the end is the last row, below where the keys are.
            return Beside(at, at.Rows - 1);
        }
        if (key is VirtualKey.Home or VirtualKey.End)
        {
            return at.At(key == VirtualKey.Home ? 0 : last);
        }
        if (key is not (VirtualKey.PageUp or VirtualKey.PageDown or >= VirtualKey.Left and <= VirtualKey.Down))
        {
            return null;
        }
        if (here < 0)
        {
            return at.At(0);
        }
        bool pages = key is VirtualKey.PageUp or VirtualKey.PageDown, upright = key is VirtualKey.Up or VirtualKey.Down;
        int way = key is VirtualKey.PageUp or VirtualKey.Left or VirtualKey.Up ? -1 : 1;
        if (Kind is not (ListViewStyle.Details or ListViewStyle.List))
        {
            return !pages && !upright ? Ordered(here + way) : InCells(at, way, pages);
        }
        if (Kind == ListViewStyle.List)
        {
            int to = here + (way * (pages ? at.PerColumn * at.PerRow : upright ? 1 : at.PerColumn));
            return !pages && (to < 0 || to > last) ? focused : Ordered(to);
        }
        if (!pages)
        {
            return Ordered(here + way);
        }
        // First to the last row that shows, or the first, and from there by a page.
        int page = at.Down.Page, lowest = Math.Min(last, shownDown + page - 1);
        return way < 0 ? Ordered(here > shownDown && here <= lowest ? shownDown : here - page + 1) : Ordered(here >= shownDown && here < lowest ? lowest : here + page - 1);

        int Ordered(int place) => at.At(Math.Clamp(place, 0, last));
    }

    /// <summary>Among items that stand anywhere: the nearest in the direction of the key, and for Home and End the uppermost and the lowest.</summary>
    private int? NextFreely(ListViewLayout at, int key)
    {
        Rect from = at.Of(focused).Whole;
        return key switch
        {
            VirtualKey.Home => Enumerable.Range(0, Count).MinBy(item => at.Of(item).Whole.Top),
            VirtualKey.End => Enumerable.Range(0, Count).MaxBy(item => at.Of(item).Whole.Top),
            >= VirtualKey.Left and <= VirtualKey.Down => Nearest(new Point(from.Left, from.Top), key, but: focused) is >= 0 and int found ? found : focused,
            VirtualKey.PageUp or VirtualKey.PageDown => focused,
            _ => null,
        };
    }

    /// <summary>In rows of cells: the item nearest across in the next row, or in the row a page away, and the last one where that is past them all.</summary>
    private int InCells(ListViewLayout at, int way, bool pages)
    {
        Rect from = at.Of(focused).Whole;
        int row = at.RowOf(at.PlaceOf(focused)), wanted = at.TopOf(row) + (way * Client.Height), goes = pages ? at.Nearest(wanted) : row + way;
        if (goes < 0 || goes >= at.Rows)
        {
            return focused;
        }
        int lastItem = at.At(Count - 1);
        return pages && way > 0 && wanted - at.TopOf(row) + from.Top > at.Of(lastItem).Whole.Bottom ? lastItem : Beside(at, goes);
    }

    /// <summary>The item of a row of cells nearest across to the one the keys are at.</summary>
    private int Beside(ListViewLayout at, int row) => Beside(at, focused, row);

    private static int Beside(ListViewLayout at, int here, int row)
    {
        int left = at.Of(here).Whole.Left;
        (int from, int to) = at.InRow(row);
        return Enumerable.Range(from, to - from).Select(at.At).MinBy(item => Math.Abs(at.Of(item).Whole.Left - left));
    }

    /// <summary>The next item that begins with what is typed, round again from the top; the same letter over and over goes from one to the next.</summary>
    private void Type(char letter)
    {
        if (letter < ' ' || Count == 0 || (letter == ' ' && !IsLooking))
        {
            return;
        }
        typed = IsLooking ? typed + letter : letter.ToString();
        typedAt = Ticks.Now;
        bool same = typed.All(each => char.ToUpperInvariant(each) == char.ToUpperInvariant(typed[0]));
        string words = same ? typed[..1] : typed;
        int begins = Math.Max(0, focused + (same ? 1 : 0));
        int found = IsAsked ? AskToFind(words, begins)
            : Enumerable.Range(0, Count).Select(by => (begins + by) % Count).FirstOrDefault(item => Items[item].Cells[0].StartsWith(words, StringComparison.CurrentCultureIgnoreCase), -1);
        if (Holds(found))
        {
            ChooseAlone(found, again: true);
            Reveal(found);
        }
    }

    private int AskToFind(string words, int begins)
    {
        const uint ByWords = 0x2, ByStart = 0x8, RoundAgain = 0x20;
        fixed (char* text = words)
        {
            Finding finding = new() { From = begins, How = ByWords | ByStart | RoundAgain, Words = text };
            return (int)Send(AsksFind, ref finding.Header);
        }
    }

    /// <summary>The item under a point, what of it, and which of its cells: only its words, its picture and its box are it, unless its whole row is.</summary>
    private (int Item, int Part, int Cell) Hits(Point at, bool cells = false)
    {
        ListViewLayout layout = Layout;
        int item = at.Y < layout.Header || !Client.Holds(at) ? -1 : layout.Under(at);
        if (item < 0)
        {
            return (-1, Nowhere, 0);
        }
        (_, Rect icon, Rect label) = layout.Of(item);
        if (Kind is ListViewStyle.List or ListViewStyle.SmallIcons or ListViewStyle.LargeIcons)
        {
            (Rect box, icon, label) = layout.Pressed(item);
            if (box.Holds(at))
            {
                return (item, OnCheck, 0);
            }
        }
        else if (HasChecks && at.X >= icon.Left - ListViewLayout.CheckRoom && at.X < icon.Left - ListViewLayout.CheckRoom + ListViewLayout.CheckSize)
        {
            return (item, OnCheck, 0);
        }
        if (at.X >= icon.Left && at.X < icon.Right && at.Y < icon.Bottom)
        {
            return (item, OnIcon, 0);
        }
        if (Kind != ListViewStyle.Details)
        {
            // A tile is pressed on its words, as wide as it is.
            label.Right = Kind == ListViewStyle.Tiles ? layout.Shines(item).Right : label.Right;
            return label.Holds(at) ? (item, OnLabel, 0) : (cells && Kind == ListViewStyle.List ? item : -1, Nowhere, 0);
        }
        int cell = Enumerable.Range(0, Columns.Count).FirstOrDefault(each => at.X >= LeftOf(each) && at.X < LeftOf(each) + Columns[each].Width, -1);
        const int BesideName = 8;
        bool isWords = cell == 0 && at.X < Math.Min(label.Right, label.Left + Face.Width(At(item).Cells[0], kerned: true) + BesideName), isFull = (extended & ListViewStyle.FullRow) != 0;
        return cell < 0 || (!isWords && !cells && !isFull) ? (-1, Nowhere, 0) : (item, cell == 0 && !isWords && !isFull ? Nowhere : OnLabel, cell);
    }

    /// <summary>LVHITTESTINFO: the point, what is there, the item, and its cell where that is asked for.</summary>
    private nint Under(int* given, bool cells, bool groups)
    {
        if (groups && Layout.IsGrouped && UnderGroup(new Point(given[0], given[1])) is (var sign, var number))
        {
            (given[2], given[3]) = (unchecked((int)sign), number);
            return number;
        }
        // Beside a name in a column of names Windows tells the item too, on no part of it.
        (int item, int part, int cell) = Hits(new Point(given[0], given[1]), cells || Kind == ListViewStyle.List);
        (given[2], given[3]) = (part, item);
        if (cells)
        {
            given[4] = cell;
        }
        return item;
    }

    private void Check(int index)
    {
        Set(index, (StateOf(index) & StateMask) == Checked ? Unchecked : Checked, StateMask);
    }

    private void PressTwice(Point at)
    {
        Desk.Mine.Stop(Window.Handle, WritesTimer);
        Desk.Mine.Stop(Window.Handle, HeadingTimer);
        pressed = null;
        (int item, int part, int cell) = Hits(at);
        if (item < 0 && Layout.HeadedBy(at) is { } headedBy && Groups.ElementAtOrDefault(headedBy.Group) is { } folds)
        {
            Fold(folds, !folds.IsFolded);
        }
        Tell(PressedTwice, item, cell, at);
        if (Holds(item) && part == OnCheck)
        {
            Check(item);
        }
        else if (Holds(item))
        {
            Tell(Opened, item, cell, at);
        }
    }

    private void Press(Point at, bool right)
    {
        (int item, int part, int cell) = Hits(at);
        bool shift = IsHeldDown(VirtualKey.Shift) && !ChoosesOne, control = IsHeldDown(VirtualKey.Control) && !ChoosesOne;
        // One of several chosen is alone only once the button goes up, as they may be dragged together.
        bool waits = item >= 0 && !shift && !control && IsChosen(item), isAgain = waits && item == focused && !right;
        int[] group = item < 0 && !ChoosesOne ? Layout.Headed(at) : [];
        if (part == OnCheck && !right)
        {
            // A box is checked as the button goes down, whatever becomes of the list until it comes up.
            Tell(Pressed, item, cell, at);
            if (!Window.Destroyed && Holds(item))
            {
                Check(item);
            }
            return;
        }
        if (part != OnCheck && !(right && group.Length > 0))
        {
            Choose(item, shift, control, waits);
        }
        Held held = item < 0 && !right && !ChoosesOne && group.Length == 0 ? Frame(at, control)
            : Holding.Wait(Window, new Point(at.X + Window.ClientCorner.X, at.Y + Window.ClientCorner.Y), right, drags: item >= 0 || (ChoosesOne && !right));
        if (Window.Destroyed || held == Held.Lost)
        {
            return;
        }
        if (held == Held.Dragged && item < 0)
        {
            // Where one may be chosen no frame is drawn, and the list lets go of the mouse.
            Desk.Send(Window, Wm.LeftButtonUp, 0, WindowKeeper.Pair(at.X, at.Y));
            return;
        }
        if (held == Held.Dragged)
        {
            Tell(right ? DraggingRight : Dragging, item, cell, at);
            return;
        }
        if (waits && part != OnCheck && Holds(item))
        {
            ChooseAlone(item);
        }
        Tell(right ? PressedRight : Pressed, item, cell, at);
        if (!right && item < 0 && Layout.HeadedBy(at) is { } on && Groups.ElementAtOrDefault(on.Group) is { } named)
        {
            PressHeading(named, on.Head, at, group, shift);
        }
        if (right)
        {
            Desk.Send(Window, Wm.ContextMenu, Window.Handle, WindowKeeper.Pair(KeysNow.At.X, KeysNow.At.Y));
        }
        else if (Holds(item) && (extended & ListViewStyle.OpensByOne) != 0)
        {
            Tell(Opened, item, cell, at);
        }
        else if (isAgain && part == OnLabel && cell == 0 && Window.Has(ListViewStyle.EditsLabels))
        {
            Desk.Mine.Start(Window.Handle, WritesTimer, ThreadInput.DoubleClickTime, 0);
        }
    }

    /// <summary>The item the mouse is on, in a list that chooses what it rests on.</summary>
    private int followed = -1;

    private void Follow(int item)
    {
        if (item != followed)
        {
            followed = item;
            Desk.Mine.Input.Track(Window, leaving: false, resting: true, ThreadInput.HoverTime);
        }
    }

    /// <summary>Chooses what the mouse rested on as a press would, the keys coming to the list with it.</summary>
    private void RestsOn(int item)
    {
        if (item >= 0 && !IsChosen(item))
        {
            InputCalls.SetFocus(Window.Handle);
            Choose(item, IsHeldDown(VirtualKey.Shift) && !ChoosesOne, IsHeldDown(VirtualKey.Control) && !ChoosesOne, waits: false);
        }
    }

    private void Choose(int item, bool shift, bool control, bool waits)
    {
        if (item < 0)
        {
            if (!shift && !control)
            {
                Let();
            }
        }
        else if (shift)
        {
            ChooseTo(item, adds: control);
        }
        else if (control)
        {
            Set(item, Focused | (IsChosen(item) ? 0 : Selected), Focused | Selected);
            anchor = item;
        }
        else if (waits)
        {
            Set(item, Focused, Focused);
        }
        else
        {
            ChooseAlone(item);
        }
    }

    /// <summary>Writes in the label that was pressed again, if the mouse is still on it.</summary>
    private void WriteWherePressed()
    {
        Point now = new(KeysNow.At.X - Window.ClientCorner.X, KeysNow.At.Y - Window.ClientCorner.Y);
        (int item, int part, int cell) = Hits(now);
        if (item == focused && Holds(item) && part == OnLabel && cell == 0)
        {
            Write(item);
        }
    }

    /// <summary>A label written in: the item is chosen beside those that are, and its holder may refuse it.</summary>
    private nint Write(int index)
    {
        writing?.End(taken: true);
        if (!Holds(index) || !Window.Has(ListViewStyle.EditsLabels))
        {
            return 0;
        }
        InputCalls.SetFocus(Window.Handle);
        Set(index, Selected | Focused, Selected | Focused);
        Reveal(index);
        Rect label = Layout.Of(index).Label;
        if (LabelBox.Over(Window, FontHandle, At(index).Cells[0], label with { Left = label.Left - FirstText }, Written) is not { } box)
        {
            return 0;
        }
        (writing, writes) = (box, index);
        Asking asks = new() { Item = new Given { Mask = HasText, Index = index } };
        if (Send(Writes, ref asks.Header) != 0)
        {
            (writing, writes) = (null, -1);
            box.End(taken: false);
            return 0;
        }
        box.Begin();
        Repaint();
        return box.Handle;
    }

    /// <summary>The label written, or none where that was given up: its holder says whether the item takes it.</summary>
    private void Written(string? words)
    {
        if (writing is not { } ended)
        {
            return;
        }
        int index = writes;
        fixed (char* text = words)
        {
            Asking asks = new() { Item = new Given { Mask = words is null ? 0 : HasText, Index = index, Text = text, Room = (words?.Length ?? 0) + 1 } };
            bool takes = Send(Wrote, ref asks.Header) != 0;
            // Its holder may have had another label begun meanwhile.
            (writing, writes) = writing == ended ? (null, -1) : (writing, writes);
            Repaint();
            if (takes && words is not null && !IsAsked && Holds(index))
            {
                Items[index].Cells[0] = words;
                Items[index].Measure();
                Changed();
            }
        }
    }

    /// <summary>The wheel by its notches, which is the list's own also where there is nothing to scroll.</summary>
    private void Turn(int by)
    {
        const int Notch = 120;
        turned += by;
        int notches = turned / Notch;
        turned -= notches * Notch;
        ListViewLayout at = Layout;
        if (Kind == ListViewStyle.List)
        {
            shownAcross -= notches;
        }
        else
        {
            shownDown -= notches * (Kind != ListViewStyle.Details ? at.Cell.Height : at.IsGrouped ? RowsEachNotch * at.Cell.Height : RowsEachNotch);
        }
        Moved();
    }

    private void ScrollDown(int what, int where)
    {
        ListViewLayout at = Layout;
        int step = Kind == ListViewStyle.Details && !at.IsGrouped ? 1 : at.Cell.Height, page = at.Down.Page;
        shownDown = what switch { 0 => shownDown - step, 1 => shownDown + step, 2 => shownDown - page, 3 => shownDown + page, 4 or 5 => Window.Bars[1].Dragged ?? where, 6 => 0, 7 => at.Down.Most, _ => shownDown };
        Moved();
    }

    private void ScrollAcross(int what, int where)
    {
        const int Step = 6;
        ListViewLayout at = Layout;
        int step = Kind == ListViewStyle.List ? 1 : Step, page = at.Across.Page;
        shownAcross = what switch { 0 => shownAcross - step, 1 => shownAcross + step, 2 => shownAcross - page, 3 => shownAcross + page, 4 or 5 => Window.Bars[0].Dragged ?? where, 6 => 0, 7 => at.Across.Most, _ => shownAcross };
        Moved();
        Head();
    }

    /// <summary>Its items in the order a program's own comparison of their data gives (LVM_SORTITEMS); the one the keys are at stays that one.</summary>
    private nint Sort(nint given, nint compares)
    {
        delegate* unmanaged<nint, nint, nint, int> call = (delegate* unmanaged<nint, nint, nint, int>)compares;
        if (compares == 0 || IsAsked)
        {
            return 0;
        }
        writing?.End(taken: false);
        (Item? keys, Item? began) = (Holds(focused) ? Items[focused] : null, Holds(anchor) ? Items[anchor] : null);
        int Compared(Item one, Item other)
        {
            Steps++;
            try
            {
                return call(one.Data, other.Data, given);
            }
            catch (Exception thrown) when (Failures.Theirs(thrown))
            {
                throw;
            }
        }

        // Windows Forms has them sorted again for each one added: those that stand so already are only looked through, and the few behind them put in their places.
        const int Few = 8;
        int kept = Math.Min(1, Items.Count);
        while (kept < Items.Count && Compared(Items[kept - 1], Items[kept]) <= 0)
        {
            kept++;
        }
        if (Items.Count - kept > Few)
        {
            Item[] sorted = [.. Items.Order(Comparer<Item>.Create(Compared))];
            Items.Clear();
            Items.AddRange(sorted);
        }
        for (; kept < Items.Count && Items.Count - kept <= Few; kept++)
        {
            Item next = Items[kept];
            (int low, int high) = (0, kept);
            while (low < high)
            {
                int middle = (low + high) / 2;
                (low, high) = Compared(Items[middle], next) <= 0 ? (middle + 1, high) : (low, middle);
            }
            Items.RemoveAt(kept);
            Items.Insert(low, next);
        }
        (focused, anchor) = (keys is null ? -1 : Items.IndexOf(keys), began is null ? -1 : Items.IndexOf(began));
        Filled();
        return 1;
    }
}
