using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A tree view: its nodes under one another, the open ones' shown, with their lines, buttons, check boxes and
/// pictures.</summary>
internal sealed unsafe partial class TreeView(Window window) : SystemControl(window)
{
    /// <summary>TVITEM.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Given
    {
        public uint Mask;
        public nint Node;
        public uint State, StateMask;
        public char* Text;
        public int Room, Picture, ChosenPicture, HasNodes;
        public nint Data;
    }

    private sealed class Node
    {
        public nint Handle { get; init; }
        public string Text
        {
            get;
            set => (field, Width) = (value, null);
        } = string.Empty;

        /// <summary>How wide its words are, once that was looked at.</summary>
        public int? Width { get; set; }

        /// <summary>Its row among those shown, right as far down as they are numbered.</summary>
        public int Row { get; set; }

        /// <summary>How far to the side it reached as it came to be shown.</summary>
        public int Reach { get; set; }

        public Node? Parent { get; init; }
        public List<Node> Nodes { get; } = [];

        /// <summary>Whether they stand by their words, as they do until one is put or named otherwise.</summary>
        public bool IsSorted { get; set; } = true;

        public nint Data { get; set; }
        public int Picture { get; set; }
        public int ChosenPicture { get; set; }
        public uint State { get; set; }

        public bool IsOpen => Parent is null || (State & Expanded) != 0;
    }

    /// <summary>A node's parts given (TVIF_) and its states (TVIS_).</summary>
    private const uint HasText = 0x1, HasPicture = 0x2, HasData = 0x4, HasState = 0x8, HasHandle = 0x10, HasChosenPicture = 0x20, HasAnyNodes = 0x40;

    private const uint Selected = 0x2, Expanded = 0x20, OpenedOnce = 0x40, StateMask = 0xF000;

    private const int DefaultIndent = 19, TextInset = 3, TextEdges = 4, PictureGap = 3, RowEdges = 3, CheckSize = 13, CheckRoom = 13, ButtonSize = 9;

    private const uint Line = 0xFF828790, White = 0xFFFFFFFF, DefaultColor = 0xFFFFFFFF, Dots = 0xFF6D6D6D;

    private static readonly nint First = -65535, Last = -65534, Sorted = -65533;

    private readonly Node root = new();
    private readonly Dictionary<nint, Node> nodes = [];
    private nint next;
    private nint chosen;
    private uint back = DefaultColor;
    private uint ink = DefaultColor;

    /// <summary>CLR_DEFAULT, the color lines are told to have until one is given.</summary>
    private const uint DefaultLines = 0xFF000000;

    private uint lines = DefaultLines;
    private uint extended;
    private int indent = DefaultIndent;
    private int? askedHeight;
    private nint pictures;
    private nint states;
    private int position;

    /// <summary>How far to the side it is scrolled.</summary>
    private int across;

    /// <summary>The nodes shown, once somebody asked for them, and how many of them know their rows.</summary>
    private List<(Node Node, int Depth)>? shownNow;
    private int numbered;

    /// <summary>How many nodes are shown and how far they reach, which are right whether they are listed or not.</summary>
    private int shownCount;
    private readonly Reaches reaches = new();

    /// <summary>How many nodes were looked at to list them, to find one and to see how wide they are, which a test holds to what was asked of it.</summary>
    internal int Steps { get; private set; }

    protected override ControlEdge? Edge => Window.HasExtended(ExtendedStyle.ClientEdge) ? new ControlEdge(Line, Window.HasDarkTheme ? (uint)Contexts.ColorOf(back) : White, Line) : null;

    /// <summary>How high a row is: as its holder asks, else its words and their room, an even number where its style asks none other.</summary>
    private int RowHeight
    {
        get
        {
            int needed = askedHeight ?? Math.Max(Face.Height + RowEdges, ImageList.Of(pictures)?.Height ?? 0);
            return Window.Has(TreeStyle.AnyHeight) || askedHeight is not null ? Math.Max(1, needed) : needed & ~1;
        }
    }

    /// <summary>The nodes shown, each with how deep it lies.</summary>
    private List<(Node Node, int Depth)> Shown
    {
        get
        {
            if (shownNow is { } held)
            {
                return held;
            }
            numbered = 0;
            return shownNow = Under(root, 0);
        }
    }

    /// <summary>The nodes that show under an open one, however deep, that one so deep itself.</summary>
    private List<(Node Node, int Depth)> Under(Node node, int depth)
    {
        List<(Node, int)> shown = [];
        Add(node, depth);
        return shown;

        void Add(Node holder, int deep)
        {
            foreach (Node each in holder.Nodes)
            {
                Steps++;
                shown.Add((each, deep));
                if (each.IsOpen)
                {
                    Add(each, deep + 1);
                }
            }
        }
    }

    /// <summary>How deep a node lies, from none of those at the root.</summary>
    private int DepthOf(Node node)
    {
        int depth = 0;
        for (Node? at = node.Parent; at is not null && at != root; at = at.Parent)
        {
            depth++;
        }
        return depth;
    }

    /// <summary>The nodes in view and those they are in, by the way to what each is in ("2/14", its place among its siblings after that of each it is in, from 1): its places there.</summary>
    public ILookup<string, int> InView()
    {
        HashSet<(string Way, int Place)> found = [];
        foreach ((Node shown, _) in Shown.Skip(position).Take(Page + 1))
        {
            Stack<int> places = new();
            for (Node node = shown; node.Parent is { } parent; node = parent)
            {
                places.Push(parent.Nodes.IndexOf(node) + 1);
            }
            string way = string.Empty;
            foreach (int place in places)
            {
                found.Add((way, place));
                way = way.Length == 0 ? $"{place}" : $"{way}/{place}";
            }
        }
        return found.OrderBy(each => each.Place).ToLookup(each => each.Way, each => each.Place, StringComparer.Ordinal);
    }

    /// <summary>Whether all a node lies in is open.</summary>
    private bool IsShown(Node node)
    {
        for (Node? at = node.Parent; at is not null; at = at.Parent)
        {
            if (!at.IsOpen)
            {
                return false;
            }
        }
        return true;
    }

    private static string TextAt(char* text) => text == null || (nint)text == -1 ? string.Empty : new string(text);

    private bool HasStem => Window.Has(TreeStyle.LinesAtRoot);

    private int LeftOf(int depth) => (depth + (HasStem ? 1 : 0)) * indent;

    /// <summary>Where a node's words are in its row, its check box and its picture before them.</summary>
    private Rect TextPlace(Node node, int depth, int top)
    {
        int left = LeftOf(depth) - across + TextInset + (HasCheck(node) ? CheckRoom : 0) + (ImageList.Of(pictures) is { } held ? held.Width + PictureGap : 0);
        return new Rect(left, top, left + (node.Width ??= Face.Width(node.Text, kerned: true)) + TextEdges, top + RowHeight);
    }

    private bool HasCheck(Node node) => (node.State & StateMask) != 0 && (Window.Has(TreeStyle.CheckBoxes) || states != 0);

    /// <summary>Counts a node in that is shown now, by how far to the side it reaches.</summary>
    private void Reach(Node node, int depth)
    {
        Steps++;
        node.Reach = TextPlace(node, depth, 0).Right + across;
        reaches.Add(node.Reach);
    }

    /// <summary>What its nodes stand by is other for all of them.</summary>
    private void Changed()
    {
        shownNow = null;
        reaches.Clear();
        shownCount = Shown.Count;
        foreach ((Node node, int depth) in Shown)
        {
            Reach(node, depth);
        }
        Moved();
    }

    /// <summary>Nodes come to be shown under one, or right after it: their rows and how far they reach are added to the others'.</summary>
    private void Came(List<(Node Node, int Depth)> some, int row)
    {
        shownCount += some.Count;
        some.ForEach(each => Reach(each.Node, each.Depth));
        if (shownNow is { } held && row >= 0)
        {
            held.InsertRange(row, some);
            numbered = Math.Min(numbered, row);
        }
        else
        {
            shownNow = null;
        }
        Moved();
    }

    /// <summary>Some nodes from a row on show no more.</summary>
    private void Went(List<(Node Node, int Depth)> some, int row)
    {
        shownCount -= some.Count;
        some.ForEach(each => reaches.Remove(each.Node.Reach));
        if (shownNow is { } held && row >= 0)
        {
            held.RemoveRange(row, some.Count);
            numbered = Math.Min(numbered, row);
        }
        else
        {
            shownNow = null;
        }
        Moved();
    }

    /// <summary>A node says something else, or has a box before it.</summary>
    private void Renamed(Node node)
    {
        if (IsShown(node))
        {
            reaches.Remove(node.Reach);
            Reach(node, DepthOf(node));
            Moved();
        }
    }

    /// <summary>It is scrolled or of another size, or as many nodes more or fewer are shown as were counted.</summary>
    private void Moved()
    {
        if (Window.Has(TreeStyle.NoScroll))
        {
            // It never leaves its first row, whatever asks it to.
            (position, across) = (0, 0);
        }
        else
        {
            (Extent? beside, Extent? down) = Settle(room => (Window.Has(TreeStyle.NoScrollAcross) ? null : new Extent(reaches.Farthest, room.Width), new Extent(shownCount, PageIn(room.Height))));
            if (beside is { } wide)
            {
                Scrolls(upright: false, wide, across = wide.Within(across));
            }
            Scrolls(upright: true, down!.Value, position = down.Value.Within(position));
        }
        Slid();
        Repaint();
    }

    protected override void FontChanged()
    {
        foreach (Node node in nodes.Values)
        {
            node.Width = null;
        }
        Changed();
    }

    /// <summary>What a program gives of a node (TVITEM), told in a structure of its own: kept apart from a list view's.</summary>
    private void Take(Node node, Given* given)
    {
        node.Text = (given->Mask & HasText) != 0 ? TextAt(given->Text) : node.Text;
        node.Picture = (given->Mask & HasPicture) != 0 ? given->Picture : node.Picture;
        node.ChosenPicture = (given->Mask & HasChosenPicture) != 0 ? given->ChosenPicture : node.ChosenPicture;
        node.Data = (given->Mask & HasData) != 0 ? given->Data : node.Data;
        node.State = (given->Mask & HasState) != 0 ? (node.State & ~given->StateMask) | (given->State & given->StateMask) : node.State;
    }

    /// <summary>TVINSERTSTRUCT: the node it goes under, the one it comes after, and what it is.</summary>
    private nint Insert(nint l)
    {
        // Windows takes the label being written as a node comes, and gives it up as one goes.
        writing?.End(taken: true);
        Node parent = nodes.GetValueOrDefault(*(nint*)l) ?? root;
        nint after = ((nint*)l)[1];
        Given* given = (Given*)(l + (2 * sizeof(nint)));
        const uint Unchecked = 0x1000;
        Node made = new() { Handle = ++next << 4, Parent = parent, State = Window.Has(TreeStyle.CheckBoxes) ? Unchecked : 0 };
        Take(made, given);
        int at = after == First ? 0 : after == Last ? parent.Nodes.Count
            : after == Sorted ? Alphabet.Behind(parent.Nodes, each => each.Text, made.Text, isSorted: parent.IsSorted) : parent.Nodes.FindLastIndex(each => each.Handle == after) + 1;
        at = at == 0 && after != First && after != Sorted ? parent.Nodes.Count : at;
        int row = shownNow is null || !parent.IsOpen || !IsShown(parent) ? -1 : at > 0 ? EndOf(parent.Nodes[at - 1]) : RowOf(parent) + 1;
        parent.Nodes.Insert(at, made);
        parent.IsSorted = (parent.IsSorted || parent.Nodes.Count == 1) && (at == 0 || Alphabet.Order(parent.Nodes[at - 1].Text, made.Text) <= 0) && (at + 1 == parent.Nodes.Count || Alphabet.Order(made.Text, parent.Nodes[at + 1].Text) <= 0);
        nodes[made.Handle] = made;
        if (parent.IsOpen && IsShown(parent))
        {
            Came([(made, DepthOf(made))], row);
        }
        else
        {
            Repaint();
        }
        return made.Handle;
    }

    /// <summary>The row after a node and all that show under it.</summary>
    private int EndOf(Node node) => RowOf(node) + 1 + (node.IsOpen ? Under(node, 0).Count : 0);

    /// <summary>A node and all under it are no more.</summary>
    private void Delete(Node gone)
    {
        if (Chosen is { } was && (was == gone || Lies(was, gone)))
        {
            Choose(Beside(gone), ByProgram);
        }
        bool isShown = IsShown(gone);
        int row = isShown && shownNow is not null ? RowOf(gone) : -1, depth = DepthOf(gone);
        List<(Node, int)> all = [(gone, depth)];
        if (gone.IsOpen)
        {
            all.AddRange(Under(gone, depth + 1));
        }
        Forget(gone);
        List<Node> siblings = gone.Parent!.Nodes;
        siblings.RemoveAt(siblings.LastIndexOf(gone));
        if (isShown)
        {
            Went(all, row);
        }
        else
        {
            Repaint();
        }
    }

    /// <summary>The node chosen in place of one that goes: the next beside it, the one before it, or the one it lies in.</summary>
    private Node? Beside(Node gone)
    {
        List<Node> siblings = gone.Parent!.Nodes;
        int at = siblings.LastIndexOf(gone);
        return at + 1 < siblings.Count ? siblings[at + 1] : at > 0 ? siblings[at - 1] : gone.Parent == root ? null : gone.Parent;
    }

    private void Forget(Node node)
    {
        node.Nodes.ForEach(Forget);
        nodes.Remove(node.Handle);
        chosen = chosen == node.Handle ? 0 : chosen;
    }

    private nint Next(nint which, nint from)
    {
        const int Root = 0, After = 1, Before = 2, Parent = 3, Child = 4, FirstShown = 5, NextShown = 6, PreviousShown = 7, Chosen = 9;
        Node? node = nodes.GetValueOrDefault(from);
        List<Node> siblings = (node?.Parent ?? root).Nodes;
        int at = node is null || which is not (After or Before) ? -1 : siblings.IndexOf(node);
        int shown = which is NextShown or PreviousShown && node is not null ? RowOf(node) : -1;
        return which switch
        {
            Root => root.Nodes.FirstOrDefault()?.Handle ?? 0,
            After => at >= 0 && at + 1 < siblings.Count ? siblings[at + 1].Handle : 0,
            Before => at > 0 ? siblings[at - 1].Handle : 0,
            Parent => node?.Parent?.Handle ?? 0,
            Child => (node ?? root).Nodes.FirstOrDefault()?.Handle ?? 0,
            FirstShown => position < Shown.Count ? Shown[position].Node.Handle : 0,
            NextShown => shown >= 0 && shown + 1 < Shown.Count ? Shown[shown + 1].Node.Handle : 0,
            PreviousShown => shown > 0 ? Shown[shown - 1].Node.Handle : 0,
            Chosen => chosen,
            _ => 0,
        };
    }

    protected override bool KeepsShown => true;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        if (Used(message, w, l) is { } done)
        {
            return done;
        }
        switch (message)
        {
            case Wm.Size:
                Moved();
                return 0;
            case Tvm.InsertItem:
                return Insert(l);
            case Tvm.DeleteItem:
                const nint Root = -0x10000;
                writing?.End(taken: false);
                if (nodes.TryGetValue(l, out Node? gone))
                {
                    Delete(gone);
                }
                else if (l is not (0 or Root))
                {
                    return 0;
                }
                else
                {
                    root.Nodes.ForEach(Forget);
                    root.Nodes.Clear();
                    Changed();
                }
                return 1;
            case Tvm.Expand when nodes.TryGetValue(l, out Node? opened):
                const int Mask = 3;
                bool opens = (w & Mask) == (int)Opens || ((w & Mask) != (int)Closes && !opened.IsOpen);
                Turn(opened, opens, tells: opens && (opened.State & OpenedOnce) == 0);
                return 1;
            case Tvm.GetCount:
                return nodes.Count;
            case Tvm.GetNextItem:
                return Next(w, l);
            case Tvm.SelectItem:
                const int Caret = 9, FirstOfAll = 5;
                if (w == FirstOfAll && nodes.TryGetValue(l, out Node? leads))
                {
                    position = Math.Max(0, RowOf(leads));
                    Moved();
                    return 1;
                }
                return w != Caret || Choose(nodes.GetValueOrDefault(l), ByProgram) ? 1 : 0;
            case Tvm.SetItem when nodes.TryGetValue(((Given*)l)->Node, out Node? set):
                bool wasOpen = set.IsOpen;
                Take(set, (Given*)l);
                if (set.IsOpen != wasOpen)
                {
                    Changed();
                }
                else
                {
                    Renamed(set);
                }
                return 1;
            case Tvm.GetItem when nodes.TryGetValue(((Given*)l)->Node, out Node? asked):
                Tell(asked, (Given*)l);
                return 1;
            case Tvm.GetItemRect:
                int row = nodes.TryGetValue(*(nint*)l, out Node? placed) ? RowOf(placed) : -1;
                int top = (row - position) * RowHeight;
                // One scrolled past or not reached yet has its place as well, above the tree or below it.
                if (row < 0)
                {
                    return 0;
                }
                *(Rect*)l = w != 0 ? TextPlace(Shown[row].Node, Shown[row].Depth, top) : new Rect(0, top, Client.Width, top + RowHeight);
                return 1;
            case Tvm.HitTest:
                // TVHITTESTINFO: the point, the flags, the node.
                (Node? under, int part) = Hits(*(Point*)l);
                (((int*)l)[2], ((nint*)l)[2]) = (part, under?.Handle ?? 0);
                return under?.Handle ?? 0;
            case Tvm.GetVisibleCount:
                return Client.Height / RowHeight;
            case Tvm.GetIndent:
                return indent;
            case Tvm.SetIndent:
                indent = Math.Max(ButtonSize, (int)w);
                Changed();
                return 0;
            case Tvm.GetItemHeight:
                return RowHeight;
            case Tvm.SetItemHeight:
                int before = RowHeight;
                askedHeight = (int)w > 0 ? (int)w : null;
                Changed();
                return before;
            case Tvm.SetImageList or Tvm.GetImageList:
                const int Ordinary = 0;
                nint held = w == Ordinary ? pictures : states;
                if (message == Tvm.SetImageList)
                {
                    (pictures, states) = w == Ordinary ? (l, states) : (pictures, l);
                    indent = Math.Max(DefaultIndent, (ImageList.Of(pictures)?.Width ?? 0) + PictureGap);
                    Changed();
                }
                return held;
            case Tvm.SetBackColor:
                return Colored(ref back, l);
            case Tvm.SetTextColor:
                return Colored(ref ink, l);
            case Tvm.SetLineColor:
                return Colored(ref lines, l);
            case Tvm.GetLineColor:
                return (nint)lines;
            case Tvm.SetExtendedStyle:
                uint style = extended;
                extended = w == 0 ? (uint)l : (extended & ~(uint)w) | ((uint)l & (uint)w);
                return (nint)style;
            case Tvm.GetExtendedStyle:
                return (nint)extended;
            case Tvm.EnsureVisible when nodes.TryGetValue(l, out Node? seen):
                OpenAround(seen);
                Reveal(seen);
                return 1;
            case Tvm.EditLabel when nodes.TryGetValue(l, out Node? written):
                return Write(written);
            case Tvm.EndEditLabel:
                writing?.End(taken: w == 0);
                return 1;
            case Tvm.GetEditControl:
                return writing?.Handle ?? 0;
            case Tvm.GetTooltips:
                return GivenTips;
            case Tvm.SetTooltips:
                return TakeTips(w);
            case Tvm.EnsureVisible or Tvm.EditLabel or Tvm.SetItem or Tvm.GetItem or Tvm.Expand:
                return 0;
            default:
                return null;
        }
    }

    private nint Colored(ref uint held, nint color)
    {
        uint before = held;
        held = (uint)color;
        Repaint();
        return (nint)before;
    }

    private void Tell(Node node, Given* into)
    {
        if ((into->Mask & HasText) != 0 && into->Text != null)
        {
            Strings.Put(node.Text, into->Text, into->Room);
        }
        // Only what is asked for is told, and the rest stays as the program has it; its state and the program's own are told whatever is asked.
        into->Data = node.Data;
        into->State = node.State | (node.Handle == chosen ? Selected : 0);
        into->Picture = (into->Mask & HasPicture) != 0 ? node.Picture : into->Picture;
        into->ChosenPicture = (into->Mask & HasChosenPicture) != 0 ? node.ChosenPicture : into->ChosenPicture;
        into->HasNodes = (into->Mask & HasAnyNodes) != 0 ? node.Nodes.Count > 0 ? 1 : 0 : into->HasNodes;
        into->Mask |= HasHandle;
    }

    protected override void Draw(DeviceContext context)
    {
        SKColor ground = back == DefaultColor ? SystemColors.Of(SystemColor.Window) : Contexts.ColorOf(back);
        context.Fill(Client, ground);
        CustomDrawing told = new() { Context = context.Handle, Area = Client };
        nint asked = CustomDrawing.Tell(Window, ref told, CustomDrawing.Before);
        if ((asked & CustomDrawing.Skips) != 0)
        {
            return;
        }
        List<(Node Node, int Depth)> shown = Shown;
        for (int i = position; i < shown.Count && (i - position) * RowHeight < Client.Height; i++)
        {
            DrawRow(context, shown[i].Node, shown[i].Depth, (i - position) * RowHeight, (asked & CustomDrawing.TellsItems) != 0);
        }
    }

    private void DrawRow(DeviceContext context, Node node, int depth, int top, bool tells)
    {
        bool isChosen = node.Handle == chosen;
        bool lit = isChosen && (Desk.Focus == Window.Handle || writing is not null);
        uint state = (isChosen ? CustomDrawing.Selected : 0) | (lit ? CustomDrawing.Focused : 0);
        int saved = context.Save();
        uint plain = Contexts.ReferenceOf(ink == DefaultColor ? SystemColors.Of(SystemColor.WindowText) : Contexts.ColorOf(ink));
        uint ground = Contexts.ReferenceOf(back == DefaultColor ? SystemColors.Of(SystemColor.Window) : Contexts.ColorOf(back));
        CustomDrawing told = new()
        {
            Context = context.Handle, Area = new Rect(0, top, Client.Width, top + RowHeight), Spec = node.Handle, State = state, Data = node.Data, Color = lit ? Contexts.ReferenceOf(SystemColors.Of(SystemColor.HighlightText)) : plain,
            Back = lit ? Contexts.ReferenceOf(SystemColors.Of(SystemColor.Highlight)) : ground, Place = depth,
        };
        nint asked = tells ? CustomDrawing.Tell(Window, ref told, CustomDrawing.Item | CustomDrawing.Before) : 0;
        if ((asked & CustomDrawing.Skips) == 0)
        {
            DrawStem(context, node, depth, top);
            DrawPictures(context, node, depth, top, isChosen);
            // Nothing of a label shows beside the box it is written in.
            if (node.Handle != writes)
            {
                DrawWords(context, node, TextPlace(node, depth, top), !Window.IsEnabled || (isChosen && !lit && Window.Has(TreeStyle.KeepsChosen)) ? SystemColors.Of(SystemColor.ButtonFace) : told.Back != ground ? Contexts.ColorOf(told.Back) : null, Contexts.ColorOf(told.Color));
            }
            if ((asked & CustomDrawing.TellsAfter) != 0)
            {
                CustomDrawing.Tell(Window, ref told, CustomDrawing.Item | CustomDrawing.After);
            }
        }
        context.Restore(saved);
    }

    private void DrawWords(DeviceContext context, Node node, Rect at, SKColor? ground, SKColor color)
    {
        const int Beside = 2;
        bool hasKeys = Desk.Focus == Window.Handle || writing is not null;
        if (Window.HasDarkTheme && Window.IsEnabled && node.Handle == chosen && (hasKeys || Window.Has(TreeStyle.KeepsChosen)))
        {
            (uint fill, uint edge) = DarkParts.Chosen(inTree: true, hasKeys);
            context.Draw(canvas => Shapes.Box(canvas, new SKRect(at.Left - Beside, at.Top, at.Right + Beside, at.Bottom), fill, edge));
        }
        else if (ground is { } shown)
        {
            context.Fill(at, shown);
        }
        context.State.TextColor = Window.IsEnabled ? color : SystemColors.Of(SystemColor.GrayText);
        new Lines(context.Font.Face, node.Text, new Rect(at.Left + 2, at.Top, at.Right, at.Bottom), TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.NoClip | ReadsAs).Draw(context);
        if (node.Handle == chosen && MarksFocus && !Window.HasDarkTheme)
        {
            MarkFocus(context, at, ground);
        }
    }

    /// <summary>The dotted lines from a node to those round it, and the button that opens it.</summary>
    private void DrawStem(DeviceContext context, Node node, int depth, int top) => context.Draw(canvas =>
    {
        SKColor color = lines is DefaultColor or DefaultLines ? new SKColor(Dots) : Contexts.ColorOf(lines);
        using SKPaint dots = new() { Color = color, Style = SKPaintStyle.Stroke, PathEffect = SKPathEffect.CreateDash([1, 1], 0) };
        float middle = top + (RowHeight / 2) + 1.5f;
        int left = LeftOf(depth) - across;
        if (Window.Has(TreeStyle.Lines))
        {
            if (LeftOf(depth) > 0)
            {
                float stem = StemOf(depth) - across;
                bool isFirst = node.Parent == root && root.Nodes[0] == node;
                bool isLast = node.Parent!.Nodes[^1] == node;
                canvas.DrawLine(stem, middle, left + TextInset, middle, dots);
                canvas.DrawLine(stem, isFirst ? middle : top, stem, isLast ? middle : top + RowHeight, dots);
            }
            // A line past it for each node it lies under that has more after it.
            int above = depth - 1;
            for (Node? at = node.Parent; at is { Parent: { } holder }; at = holder, above--)
            {
                if (holder.Nodes[^1] != at && LeftOf(above) > 0)
                {
                    canvas.DrawLine(StemOf(above) - across, top, StemOf(above) - across, top + RowHeight, dots);
                }
            }
        }
        if (Window.Has(TreeStyle.Buttons) && node.Nodes.Count > 0 && LeftOf(depth) > 0)
        {
            float x = StemOf(depth) - across - (ButtonSize / 2f);
            SKRect button = new(x, middle - (ButtonSize / 2f), x + ButtonSize, middle + (ButtonSize / 2f));
            if (Window.HasDarkTheme)
            {
                BarDrawing.Branch(canvas, node.IsOpen, DarkParts.Ink, button);
            }
            else
            {
                PartDrawing.Glyph(canvas, button, closed: !node.IsOpen);
            }
        }
    });

    private float StemOf(int depth) => LeftOf(depth) - (indent / 2) + 2.5f;

    private void DrawPictures(DeviceContext context, Node node, int depth, int top, bool isChosen)
    {
        const int StateShift = 12, Unchecked = 1, Checked = 5, CheckPart = 3;
        int x = LeftOf(depth) - across + TextInset;
        if (HasCheck(node))
        {
            int state = (int)((node.State & StateMask) >> StateShift);
            int y = top + ((RowHeight - CheckSize) / 2);
            if (ImageList.Of(states) is { } own && own.Holds(state))
            {
                context.Draw(canvas => own.Draw(canvas, state, SKRect.Create(x, top + ((RowHeight - own.Height) / 2), own.Width, own.Height)));
            }
            else
            {
                context.Draw(canvas => PartDrawing.Draw(canvas, "BUTTON", CheckPart, state > 1 ? Checked : Unchecked, SKRect.Create(x, y, CheckSize, CheckSize), Window.HasDarkTheme));
            }
            x += CheckRoom;
        }
        if (ImageList.Of(pictures) is { } held)
        {
            int picture = isChosen ? node.ChosenPicture : node.Picture;
            context.Draw(canvas => held.Draw(canvas, picture, SKRect.Create(x, top + ((RowHeight - held.Height) / 2), held.Width, held.Height)));
        }
    }
}
