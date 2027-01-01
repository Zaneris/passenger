using System.Runtime.InteropServices;

namespace Passenger.Win32;

/// <summary>What a person does in a tree view and what its holder hears of it, each as Windows told tests/Win32Asks' trees: the keys that go through its nodes and
/// open them, the letters, the mouse on a node's words and on its button, the wheel, and a label written in its place.</summary>
internal sealed unsafe partial class TreeView
{
    /// <summary>What it tells its holder of (TVN_, NM_).</summary>
    private const int Choosing = -450, HasChosen = -451, Opening = -454, HasOpened = -455, Dragging = -456, DraggingRight = -457, Writes = -459, Wrote = -460, KeyPressed = -412, Pressed = -2, PressedTwice = -3, Entered = -4, PressedRight = -5,
        GotKeys = -7, LostKeys = -8;

    /// <summary>What chose a node (TVC_), and what is done with one (TVE_).</summary>
    private const uint ByProgram = 0, ByMouse = 1, ByKeys = 2, Closes = 1, Opens = 2;

    /// <summary>Where on a node a point is (TVHT_).</summary>
    private const int Nowhere = 0x1, OnPicture = 0x2, OnWords = 0x4, OnIndent = 0x8, OnButton = 0x10, OnRight = 0x20, OnCheck = 0x40, OnNode = OnPicture | OnWords | OnCheck;

    /// <summary>The timer after which a label pressed again is written in, by the number Windows Forms knows it by.</summary>
    private const int WritesTimer = 42;

    /// <summary>How long letters typed one after another are looked for together, in milliseconds.</summary>
    private const int Together = 1000;

    private const int RowsEachNotch = 3;

    /// <summary>NMTREEVIEW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Told
    {
        public Notice Header;
        public uint Does;
        public Given Before, Now;
        public Point At;
    }

    /// <summary>NMTVDISPINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Asking
    {
        public Notice Header;
        public Given Item;
    }

    /// <summary>NMTVKEYDOWN, which has no room between its parts.</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Keyed
    {
        public Notice Header;
        public ushort Key;
        public uint Flags;
    }

    private int turned;
    private string typed = string.Empty;
    private long typedAt;

    private LabelBox? writing;
    private nint writes;

    private Node? Chosen => nodes.GetValueOrDefault(chosen);

    private bool IsLooking => typed.Length > 0 && Ticks.Now - typedAt < Together;

    private static bool IsHeldDown(int key) => InputCalls.GetKeyState(key) < 0;

    /// <summary>Tells its holder, by a structure that begins with who tells it.</summary>
    private nint Send(int what, ref Notice header)
    {
        header = new Notice { From = Window.Handle, Id = Window.Id, What = what };
        fixed (Notice* told = &header)
        {
            return Desk.Tell(Window, Wm.Notify, Window.Id, (nint)told);
        }
    }

    private nint Tell(int what, uint does, Node? before, Node? now, Point at = default)
    {
        Told told = new() { Does = does, Before = Said(before), Now = Said(now), At = at };
        return Send(what, ref told.Header);

        Given Said(Node? node) => node is null ? default : new Given { Mask = HasHandle | HasState | HasData, Node = node.Handle, State = node.State | (node.Handle == chosen ? Selected : 0), StateMask = uint.MaxValue, Data = node.Data };
    }

    protected override bool HasTips => Window.Has(TreeStyle.TellsOfNodes);

    protected override nint? PartAt(Point at) => Hits(at) is ({ } node, var part) && (part & OnNode) != 0 ? node.Handle : null;

    private nint? Used(uint message, nint w, nint l)
    {
        Point point = new((short)l, (short)(l >> 16));
        switch (message)
        {
            case Wm.SetFocus or Wm.KillFocus:
                Desk.Mine.Stop(Window.Handle, WritesTimer);
                if (message == Wm.SetFocus && Chosen is null && Shown.Count > 0)
                {
                    Choose(Shown[Math.Min(position, Shown.Count - 1)].Node, ByProgram);
                }
                Repaint();
                Notice.Tell(Window, message == Wm.SetFocus ? GotKeys : LostKeys);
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
            case Wm.Timer when w == WritesTimer:
                Desk.Mine.Stop(Window.Handle, WritesTimer);
                if (Hits(new Point(KeysNow.At.X - Window.ClientCorner.X, KeysNow.At.Y - Window.ClientCorner.Y)) is ({ } still, OnWords) && still.Handle == chosen)
                {
                    Write(still);
                }
                return 0;
            case Wm.Command when writing is { } box && l == box.Handle:
                box.Hear((int)(w >> 16) & 0xFFFF);
                return 0;
            default:
                return null;
        }
    }

    /// <summary>The node chosen, told of before, where its holder may refuse it, and after; those it lies in are opened for it. Whether it is chosen now.</summary>
    private bool Choose(Node? node, uint by)
    {
        Node? before = Chosen;
        if (node == before)
        {
            return true;
        }
        if (Tell(Choosing, by, before, node) != 0)
        {
            return false;
        }
        for (Node? holder = node?.Parent; holder is not null && holder != root; holder = holder.Parent)
        {
            if (!holder.IsOpen)
            {
                OpenAround(node!);
                break;
            }
        }
        chosen = node?.Handle ?? 0;
        Repaint();
        Tell(HasChosen, by, before, node);
        if (node is not null && nodes.ContainsKey(node.Handle))
        {
            Reveal(node);
        }
        return true;
    }

    /// <summary>Opens those a node lies in, the outermost first.</summary>
    private void OpenAround(Node node)
    {
        List<Node> holders = [];
        for (Node? holder = node.Parent; holder is not null && holder != root; holder = holder.Parent)
        {
            holders.Insert(0, holder);
        }
        foreach (Node holder in holders.Where(holder => !holder.IsOpen))
        {
            Turn(holder, open: true, tells: true);
        }
    }

    /// <summary>Opens a node or closes it; its holder may refuse it where it is told. One that closes over the chosen node is chosen itself.</summary>
    private void Turn(Node node, bool open, bool tells)
    {
        if (node.IsOpen == open || node.Nodes.Count == 0)
        {
            return;
        }
        uint does = open ? Opens : Closes;
        if (tells && Tell(Opening, does, null, node) != 0)
        {
            return;
        }
        if (node.IsOpen == open || !nodes.ContainsKey(node.Handle))
        {
            return; // whoever was told did it itself, or took it away
        }
        int row = RowOf(node) + 1;
        node.State = open ? node.State | Expanded | OpenedOnce : node.State & ~Expanded;
        if (row > 0)
        {
            List<(Node, int)> under = Under(node, DepthOf(node) + 1);
            if (open)
            {
                Came(under, row);
            }
            else
            {
                Went(under, row);
            }
        }
        else
        {
            Repaint();
        }
        if (!open && Chosen is { } inside && Lies(inside, node))
        {
            if (tells)
            {
                Choose(node, ByProgram);
            }
            else
            {
                // Closed by the program, it goes there with nobody told.
                chosen = node.Handle;
                Reveal(node);
            }
        }
        if (tells)
        {
            Tell(HasOpened, does, null, node);
        }
        if (open)
        {
            RevealUnder(node);
        }
    }

    private static bool Lies(Node inside, Node holder)
    {
        for (Node? at = inside.Parent; at is not null; at = at.Parent)
        {
            if (at == holder)
            {
                return true;
            }
        }
        return false;
    }

    private int Page => PageIn(Client.Height);

    private int PageIn(int height) => Math.Max(1, height / Math.Max(1, RowHeight));

    /// <summary>The row a node is in; -1 where it is not shown. They are numbered as far down as somebody asked, and anew from where one came or went.</summary>
    private int RowOf(Node node)
    {
        if (node == root || !IsShown(node))
        {
            return -1;
        }
        List<(Node Node, int Depth)> shown = Shown;
        if (node.Row < numbered && shown[node.Row].Node == node)
        {
            return node.Row;
        }
        while (numbered < shown.Count)
        {
            Node at = shown[numbered].Node;
            at.Row = numbered++;
            Steps++;
            if (at == node)
            {
                return at.Row;
            }
        }
        return -1;
    }

    /// <summary>Scrolls no more than it must for a node to show.</summary>
    private void Reveal(Node node)
    {
        int row = RowOf(node);
        if (row >= 0)
        {
            position = row < position ? row : row >= position + Page ? row - Page + 1 : position;
            Moved();
        }
    }

    /// <summary>Scrolls for the nodes under one just opened to show, as many as may with that one in sight.</summary>
    private void RevealUnder(Node node)
    {
        int row = RowOf(node), last = EndOf(node) - 1;
        if (row >= 0 && last >= position + Page)
        {
            position = Math.Min(row, last - Page + 1);
            Moved();
        }
    }

    private void Key(int key)
    {
        List<(Node Node, int Depth)> shown = Shown;
        if (shown.Count == 0)
        {
            return;
        }
        Node? at = Chosen;
        int row = at is null ? -1 : RowOf(at), last = shown.Count - 1, page = Math.Max(1, Page - 1);
        if (IsHeldDown(VirtualKey.Control) && key is VirtualKey.Up or VirtualKey.Down or VirtualKey.PageUp or VirtualKey.PageDown or VirtualKey.Home or VirtualKey.End or VirtualKey.Left or VirtualKey.Right)
        {
            Scroll(key);
            return;
        }
        int? to = key switch { VirtualKey.Up => row - 1, VirtualKey.Down => row + 1, VirtualKey.PageUp => row - page, VirtualKey.PageDown => row + page, VirtualKey.Home => 0, VirtualKey.End => last, _ => null };
        if (to is { } goes)
        {
            Choose(shown[Math.Clamp(goes, 0, last)].Node, ByKeys);
            return;
        }
        switch (key)
        {
            case VirtualKey.Enter:
                Notice.Tell(Window, Entered);
                break;
            case VirtualKey.Add or VirtualKey.Subtract when at is not null:
                Turn(at, open: key == VirtualKey.Add, tells: true);
                break;
            case VirtualKey.Multiply when at is not null:
                OpenAll(at);
                break;
            case VirtualKey.Right when at is not null && at.Nodes.Count > 0 && !at.IsOpen:
                Turn(at, open: true, tells: true);
                break;
            case VirtualKey.Right when at is { Nodes.Count: > 0 }:
                Choose(at.Nodes[0], ByKeys);
                break;
            case VirtualKey.Left when at is { Nodes.Count: > 0, IsOpen: true }:
                Turn(at, open: false, tells: true);
                break;
            case VirtualKey.Left or VirtualKey.Backspace when at?.Parent is { } holder && holder != root:
                Choose(holder, ByKeys);
                break;
        }
    }

    private void OpenAll(Node node)
    {
        Turn(node, open: true, tells: true);
        foreach (Node each in node.Nodes.ToArray())
        {
            OpenAll(each);
        }
    }

    /// <summary>The keys with Control scroll and choose nothing.</summary>
    private void Scroll(int key)
    {
        if (key is VirtualKey.Left or VirtualKey.Right)
        {
            ScrollAcross(key == VirtualKey.Left ? 0 : 1, 0);
            return;
        }
        ScrollDown(key switch { VirtualKey.Up => 0, VirtualKey.Down => 1, VirtualKey.PageUp => 2, VirtualKey.PageDown => 3, VirtualKey.Home => 6, _ => 7 }, 0);
    }

    /// <summary>The next node shown that begins with what is typed, round again from the top; the same letter over and over goes from one to the next.</summary>
    private void Type(char letter)
    {
        List<(Node Node, int Depth)> shown = Shown;
        if (letter <= ' ' && (letter != ' ' || !IsLooking) || shown.Count == 0)
        {
            return;
        }
        typed = IsLooking ? typed + letter : letter.ToString();
        typedAt = Ticks.Now;
        bool same = typed.All(each => char.ToUpperInvariant(each) == char.ToUpperInvariant(typed[0]));
        string words = same ? typed[..1] : typed;
        int begins = Math.Max(0, (Chosen is { } at ? RowOf(at) : 0) + (same ? 1 : 0));
        Node? found = Enumerable.Range(0, shown.Count).Select(by => shown[(begins + by) % shown.Count].Node).FirstOrDefault(node => node.Text.StartsWith(words, StringComparison.CurrentCultureIgnoreCase));
        if (found is not null)
        {
            Choose(found, ByKeys);
        }
    }

    /// <summary>The node whose row a point is in, and where on that.</summary>
    private (Node? Node, int Part) Hits(Point at)
    {
        const int Above = 0x100, Below = 0x200, OnFarSide = 0x400, OnNearSide = 0x800;
        int beside = (at.Y < 0 ? Above : at.Y > Client.Height ? Below : 0) | (at.X < 0 ? OnNearSide : at.X > Client.Width ? OnFarSide : 0);
        if (beside != 0)
        {
            return (null, beside);
        }
        List<(Node Node, int Depth)> shown = Shown;
        int row = at.Y >= Client.Height ? -1 : position + (at.Y / RowHeight);
        if (row < 0 || row >= shown.Count)
        {
            return (null, Nowhere);
        }
        (Node node, int depth) = shown[row];
        Rect words = TextPlace(node, depth, 0);
        int left = LeftOf(depth) - across, checks = left + TextInset, pictured = checks + (HasCheck(node) ? CheckRoom : 0);
        int part = at.X >= words.Right ? OnRight : at.X >= words.Left ? OnWords : at.X >= pictured ? OnPicture : at.X >= checks && HasCheck(node) ? OnCheck
            : Window.Has(TreeStyle.Buttons) && node.Nodes.Count > 0 && depth + (HasStem ? 1 : 0) > 0 && at.X >= left - indent && at.X < left ? OnButton : OnIndent;
        return (node, part);
    }

    private bool IsPressedOn(int part) => (part & OnNode) != 0 || Window.Has(TreeStyle.FullRow) && !Window.Has(TreeStyle.Lines) && part == OnRight;

    private void Press(Point at, bool right)
    {
        (Node? node, int part) = Hits(at);
        if (node is not null && part == OnButton && !right)
        {
            Turn(node, open: !node.IsOpen, tells: true);
            return;
        }
        if (node is null || (!right && !IsPressedOn(part)))
        {
            return;
        }
        bool isAgain = node.Handle == chosen;
        Held held = Holding.Wait(Window, new Point(at.X + Window.ClientCorner.X, at.Y + Window.ClientCorner.Y), right, drags: true);
        if (Window.Destroyed || held == Held.Lost)
        {
            return;
        }
        if (held == Held.Dragged)
        {
            Tell(right ? DraggingRight : Dragging, ByProgram, null, node, at);
            return;
        }
        nint handled = Notice.Tell(Window, right ? PressedRight : Pressed);
        if (right)
        {
            if (handled == 0)
            {
                Desk.Send(Window, Wm.ContextMenu, Window.Handle, WindowKeeper.Pair(KeysNow.At.X, KeysNow.At.Y));
            }
            return;
        }
        if (!nodes.ContainsKey(node.Handle))
        {
            return;
        }
        if (!isAgain)
        {
            Choose(node, ByMouse);
        }
        else if (part == OnWords && Window.Has(TreeStyle.EditsLabels))
        {
            Desk.Mine.Start(Window.Handle, WritesTimer, ThreadInput.DoubleClickTime, 0);
        }
    }

    private void PressTwice(Point at)
    {
        Desk.Mine.Stop(Window.Handle, WritesTimer);
        (Node? node, int part) = Hits(at);
        if (node is not null && part == OnButton)
        {
            Turn(node, open: !node.IsOpen, tells: true);
            return;
        }
        if (Notice.Tell(Window, PressedTwice) == 0 && node is not null && (part & (OnWords | OnPicture)) != 0 && nodes.ContainsKey(node.Handle))
        {
            Turn(node, open: !node.IsOpen, tells: true);
        }
    }

    /// <summary>A label written in: its node is chosen, and its holder may refuse it.</summary>
    private nint Write(Node node)
    {
        const int Before = 3;
        writing?.End(taken: true);
        if (!Window.Has(TreeStyle.EditsLabels))
        {
            return 0;
        }
        InputCalls.SetFocus(Window.Handle);
        Reveal(node);
        (Node _, int depth) = Shown[RowOf(node)];
        Rect words = TextPlace(node, depth, (RowOf(node) - position) * RowHeight);
        if (LabelBox.Over(Window, FontHandle, node.Text, words with { Left = words.Left - Before, Top = words.Top - 1 }, Written) is not { } box)
        {
            return 0;
        }
        (writing, writes) = (box, node.Handle);
        Asking asks = new() { Item = new Given { Mask = HasText | HasHandle, Node = node.Handle, Data = node.Data } };
        if (Send(Writes, ref asks.Header) != 0)
        {
            (writing, writes) = (null, 0);
            box.End(taken: false);
            return 0;
        }
        box.Begin();
        Repaint();
        return box.Handle;
    }

    /// <summary>The label written, or none where that was given up: its holder says whether the node takes it.</summary>
    private void Written(string? words)
    {
        if (writing is not { } ended)
        {
            return;
        }
        fixed (char* text = words)
        {
            Node? node = nodes.GetValueOrDefault(writes);
            Asking asks = new() { Item = new Given { Mask = HasHandle | (words is null ? 0 : HasText), Node = writes, Text = text, Room = (words?.Length ?? 0) + 1, Data = node?.Data ?? 0 } };
            bool takes = Send(Wrote, ref asks.Header) != 0;
            // Its holder may have had another label begun meanwhile, or the node taken out.
            (writing, writes) = writing == ended ? (null, 0) : (writing, writes);
            Repaint();
            if (takes && words is not null && node is not null && nodes.ContainsKey(node.Handle))
            {
                node.Text = words;
                Renamed(node);
            }
        }
    }

    /// <summary>The wheel by its notches, which is the tree's own also where there is nothing to scroll.</summary>
    private void Turn(int by)
    {
        const int Notch = 120;
        turned += by;
        int rows = turned * RowsEachNotch / Notch;
        turned -= rows * Notch / RowsEachNotch;
        if (Shown.Count > Page)
        {
            position -= rows;
            Moved();
        }
    }

    private void ScrollDown(int what, int where)
    {
        int page = Math.Max(1, Page - 1);
        position = what switch { 0 => position - 1, 1 => position + 1, 2 => position - page, 3 => position + page, 4 or 5 => Window.Bars[1].Dragged ?? where, 6 => 0, 7 => shownCount, _ => position };
        Moved();
    }

    private void ScrollAcross(int what, int where)
    {
        const int Step = 5;
        across = what switch { 0 => across - Step, 1 => across + Step, 2 => across - Client.Width, 3 => across + Client.Width, 4 or 5 => Window.Bars[0].Dragged ?? where, 6 => 0, 7 => reaches.Farthest, _ => across };
        Moved();
    }
}
