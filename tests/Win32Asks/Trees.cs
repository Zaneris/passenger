using System.Globalization;
using System.Runtime.InteropServices;
using static Win32Asks.Native;
using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What Windows Forms' tree views choose, open and tell their program of as a person uses them by the system's own keys and mouse (SendInput), the mouse
/// from a thread of its own as in <see cref="Views"/>.</summary>
internal static class Trees
{
    private const ushort F2 = 0x71, Multiply = 0x6A, Add = 0x6B, Subtract = 0x6D;
    private const int Apart = 700, LettersApart = 3000, Dragged = 24, Writes = 90;

    public static void Ask()
    {
        using Form form = new() { Text = "Trees", StartPosition = FormStartPosition.Manual, Location = new Point(200, 100), ClientSize = new Size(520, 300), TopMost = true };
        TreeView tree = Made("tree", new Rectangle(10, 10, 160, 130));
        TreeView checks = Made("checks", new Rectangle(180, 10, 160, 130));
        checks.CheckBoxes = true;
        TreeView written = Made("written", new Rectangle(350, 10, 160, 130));
        written.LabelEdit = true;
        TreeView rows = Made("rows", new Rectangle(10, 150, 160, 130));
        (rows.FullRowSelect, rows.ShowLines) = (true, false);
        TreeView[] all = [tree, checks, written, rows];
        form.Controls.AddRange(all);
        foreach (TreeView each in all)
        {
            Hears(each);
            each.BeforeSelect += (_, told) => Log.Add($"choosing:{told.Node?.Text}:{told.Action}");
            each.AfterSelect += (_, told) => Log.Add($"chosen:{told.Node?.Text}:{told.Action}");
            each.BeforeExpand += (_, told) => Log.Add($"opening:{told.Node?.Text}:{told.Action}");
            each.AfterExpand += (_, told) => Log.Add($"opened:{told.Node?.Text}:{told.Action}");
            each.BeforeCollapse += (_, told) => Log.Add($"closing:{told.Node?.Text}:{told.Action}");
            each.AfterCollapse += (_, told) => Log.Add($"closed:{told.Node?.Text}:{told.Action}");
            each.BeforeCheck += (_, told) => Log.Add($"checking:{told.Node?.Text}:{told.Action}");
            each.AfterCheck += (_, told) => Log.Add($"checked:{told.Node?.Text}:{told.Action}");
            each.NodeMouseClick += (_, told) => Log.Add($"node click:{told.Node?.Text}:{told.Button}");
            each.NodeMouseDoubleClick += (_, told) => Log.Add($"node doubleclick:{told.Node?.Text}");
            each.ItemDrag += (_, told) => Log.Add($"drag:{((TreeNode)told.Item!).Text}:{told.Button}");
            each.BeforeLabelEdit += (_, told) => Log.Add($"writes:{told.Node?.Text}");
            each.AfterLabelEdit += (_, told) => Log.Add($"wrote:{told.Node?.Text}:{told.Label ?? "nothing"}");
        }
        form.Show();
        form.Activate();
        Keys(tree);
        Mice(tree);
        Checks(checks);
        Written(written);
        Rows(rows);
        TreeView many = new() { Name = "many", Bounds = new Rectangle(180, 150, 160, 130) };
        form.Controls.Add(many);
        many.AfterSelect += (_, told) => Log.Add($"chosen:{told.Node?.Text}:{told.Action}");
        Now(many);
        foreach (int count in new[] { 4, 250 })
        {
            Step($"{count} nodes cleared, the second chosen", () =>
            {
                many.Nodes.AddRange([.. Enumerable.Range(1, count).Select(each => new TreeNode($"Node {each}"))]);
                many.SelectedNode = many.Nodes[1];
                Log.Clear();
                many.Nodes.Clear();
                Typing.Pump();
                (int heard, string? last) = (Log.Count, Log.LastOrDefault());
                Log.Clear();
                Log.Add($"{heard} heard, {last ?? "none"} last");
            });
        }
        rows.SelectedNode = null;
        Now(rows);
        Step("nodes added by their letters among those put anywhere", () => Log.Add(string.Join(' ', new[] { "zay", "cazb", "azmb", "z", "", "xbyc", "aczbyd" }.Select(each => Among(rows, each)))));
    }

    /// <summary>TVINSERTSTRUCT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct Added
    {
        public nint Parent, After;
        public uint Mask;
        public nint Node;
        public uint State, StateMask;
        public char* Text;
        public int Room, Picture, ChosenPicture, HasNodes;
        public nint Data;
    }

    /// <summary>Nodes of one letter each put as they come, and one behind them that goes by its letters (TVI_SORT, which Windows Forms never asks for): how they stand.</summary>
    private static unsafe string Among(TreeView tree, string letters)
    {
        const uint Inserts = 0x1132, Goes = 0x110A, Reads = 0x113E, HasText = 1, HasHandle = 0x10;
        const nint Root = -0x10000, Last = -0xFFFE, Sorted = -0xFFFD, Clears = 0x1101;
        SendMessageW(tree.Handle, (uint)Clears, 0, Root);
        char* text = stackalloc char[8];
        foreach (char each in letters + "m")
        {
            (text[0], text[1]) = (each, '\0');
            Added added = new() { Parent = Root, After = each == 'm' ? Sorted : Last, Mask = HasText, Text = text };
            SendMessageW(tree.Handle, Inserts, 0, (nint)(&added));
        }
        string stands = string.Empty;
        for (nint node = SendMessageW(tree.Handle, Goes, 0, 0); node != 0; node = SendMessageW(tree.Handle, Goes, 1, node))
        {
            Added read = new() { Mask = HasText | HasHandle, Node = node, Text = text, Room = 8 };
            SendMessageW(tree.Handle, Reads, 0, (nint)(&read.Mask));
            stands += read.Text[0];
        }
        return stands;
    }

    private static TreeView Made(string name, Rectangle at)
    {
        TreeView made = new() { Name = name, Bounds = at };
        for (int i = 0; i < 6; i++)
        {
            TreeNode node = made.Nodes.Add(Fruits[i]);
            for (int j = 0; j < i % 3; j++)
            {
                node.Nodes.Add($"{Fruits[i]} {j + 1}").Nodes.Add($"{Fruits[i]} {j + 1} deep");
            }
        }
        return made;
    }

    private static string Stands(TreeView tree)
    {
        const uint Writing = 0x110F;
        List<string> open = [], marked = [];
        Walk(tree.Nodes);
        return string.Create(CultureInfo.InvariantCulture, $"at {tree.SelectedNode?.Text ?? "none"} top {tree.TopNode?.Text} open {string.Join(',', open)}{(tree.CheckBoxes ? $" checked {string.Join(',', marked)}" : "")}{(tree.LabelEdit && SendMessageW(tree.Handle, Writing, 0, 0) != 0 ? " writing" : "")}{(tree.ContainsFocus ? "" : " no keys")}");

        void Walk(TreeNodeCollection nodes)
        {
            foreach (TreeNode node in nodes)
            {
                if (node.IsExpanded)
                {
                    open.Add(node.Text);
                }
                if (node.Checked)
                {
                    marked.Add(node.Text);
                }
                Walk(node.Nodes);
            }
        }
    }

    private static void Now(TreeView tree) => Lists.On(tree, () => Stands(tree));

    private static void Mouse(TreeView tree, uint down, uint up, params Point[] places)
    {
        nint handle = tree.Handle;
        Clicks.Hand(() =>
        {
            Typing.MoveOver(handle, places[0].X, places[0].Y);
            Typing.Button(down);
            foreach (Point place in places.Skip(1))
            {
                Typing.MoveOver(handle, place.X, place.Y);
            }
            Typing.Button(up);
        });
    }

    private static void Click(TreeView tree, Point place) => Mouse(tree, LeftDown, LeftUp, place);

    /// <summary>Two presses right after one another, as a person's double click is.</summary>
    private static void Twice(TreeView tree, Point place)
    {
        nint handle = tree.Handle;
        Clicks.Hand(() =>
        {
            Typing.MoveOver(handle, place.X, place.Y);
            Clicks.Press();
            Clicks.Press();
        });
    }

    private static Point On(TreeNode node) => new(node.Bounds.X + 6, node.Bounds.Y + 7);

    /// <summary>On the button that opens a node, before its words.</summary>
    private static Point Opener(TreeNode node) => new(node.Bounds.X - 13, node.Bounds.Y + 8);

    private static Point Box(TreeNode node) => new(node.Bounds.X - 8, node.Bounds.Y + 7);

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void Keys(TreeView tree)
    {
        Now(tree);
        Step("the keys come", () => { });
        Step("Down", Down);
        Step("Right on one with a node", Right);
        Step("Right again", Right);
        Step("Right once more", Right);
        Step("Left", Left);
        Step("Left again", Left);
        Step("Left once more", Left);
        Step("Down twice", Down, Down);
        Step("Up", Up);
        Step("plus", Add);
        Step("minus", Subtract);
        Step("star", Multiply);
        Step("End", End);
        Step("PageUp", PageUp);
        Step("Home", Home);
        Step("PageDown", PageDown);
        Step("Down with Control", () => Typing.Key(Down, ControlKey));
        Step("Up with Control", () => Typing.Key(Up, ControlKey));
        Step("Backspace", Back);
        Step("Space", Space);
        Step("Enter", Enter);
        Step("Escape", Escape);
        Step("F2", F2);
        Thread.Sleep(LettersApart);
        Step("b", () => Typing.Type("b"));
        Step("b again at once", () => Typing.Type("b"));
        Thread.Sleep(LettersApart);
        Step("b l u typed", () => Typing.Type("blu"));
        Thread.Sleep(LettersApart);
        Step("a letter none begins with", () => Typing.Type("z"));
        Step("chosen by the program", () => tree.SelectedNode = tree.Nodes[1].Nodes[0].Nodes[0]);
        Step("its holder closed", () => tree.Nodes[1].Collapse());
        Step("opened by the program", () => tree.Nodes[1].Expand());
        Step("all opened", tree.ExpandAll);
        Step("the last brought in sight", () => tree.Nodes[5].EnsureVisible());
        Step("all closed", tree.CollapseAll);
        Step("the chosen removed", () => { tree.SelectedNode = tree.Nodes[1].Nodes[0]; Log.Clear(); tree.SelectedNode!.Remove(); });
    }

    private static void Mice(TreeView tree)
    {
        TreeNode first = tree.Nodes[0], second = tree.Nodes[2], third = tree.Nodes[3];
        tree.CollapseAll();
        tree.TopNode = first;
        Now(tree);
        Alone("a press on the first", () => Click(tree, On(first)));
        Alone("a press on the button of one", () => Click(tree, Opener(second)));
        Alone("a press on it again", () => Click(tree, Opener(second)));
        Alone("a double click on them", () => Twice(tree, On(second)));
        Alone("a double click on them again", () => Twice(tree, On(second)));
        Alone("a double click on the button", () => Twice(tree, Opener(second)));
        Alone("a double click on one with nothing under it", () => Twice(tree, On(third)));
        Alone("a press beside the first's words", () => Click(tree, new Point(130, On(first).Y)));
        Alone("the right button on another", () => Mouse(tree, RightDown, RightUp, On(third)));
        Alone("the right button on it with a menu", () =>
        {
            using ContextMenuStrip menu = new();
            menu.Items.Add("One");
            menu.Opening += (_, told) => { Log.Add("menu"); told.Cancel = true; };
            tree.ContextMenuStrip = menu;
            Mouse(tree, RightDown, RightUp, On(third));
            tree.ContextMenuStrip = null;
        });
        Alone("dragged from the first", () => Mouse(tree, LeftDown, LeftUp, On(first), On(first) + new Size(0, Dragged), On(first) + new Size(4, Dragged)));
        Step("the wheel", () => { tree.ExpandAll(); first.EnsureVisible(); Log.Clear(); Typing.MoveOver(tree.Handle, 40, 40); Typing.Turn(-120); });
        Step("the wheel back", () => Typing.Turn(120));
        Step("its bar's lower arrow", () => { (int x, int y) = (tree.ClientSize.Width + 8, tree.ClientSize.Height - 5); nint handle = tree.Handle; Clicks.Hand(() => { Typing.MoveOver(handle, x, y); Press(); }); });
        TreeViewCancelEventHandler refuses = (_, told) => told.Cancel = true;
        tree.CollapseAll();
        tree.TopNode = first;
        tree.BeforeSelect += refuses;
        Alone("a press on one the program refuses", () => Click(tree, On(second)));
        tree.BeforeSelect -= refuses;
        tree.BeforeExpand += refuses;
        Alone("one the program keeps closed", () => Click(tree, Opener(second)));
        tree.BeforeExpand -= refuses;
    }

    private static void Checks(TreeView checks)
    {
        Now(checks);
        Step("Down", Down);
        Step("Space", Space);
        Step("Space again", Space);
        Step("a press on the first's box", () => Click(checks, Box(checks.Nodes[0])));
        Alone("a press on its words", () => Click(checks, On(checks.Nodes[0])));
        Alone("a double click on its words", () => Twice(checks, On(checks.Nodes[0])));
        Step("checked by the program", () => checks.Nodes[2].Checked = true);
    }

    private static void Written(TreeView written)
    {
        Now(written);
        Step("a press on the second", () => Click(written, On(written.Nodes[1])));
        Alone("a press on it again", () => { Click(written, On(written.Nodes[1])); Typing.Pump(Writes); });
        Step("typed in it", () => Typing.Type("new"));
        Step("Enter", Enter);
        Step("begun by the program", () => written.Nodes[2].BeginEdit());
        Step("where it stands", () => Log.Add(Place(written)));
        Step("typed in it, and Escape", () => { Typing.Type("gone"); Typing.Key(Escape); });
        Step("begun again", () => written.Nodes[2].BeginEdit());
        Step("Right and a letter", () => { Typing.Key(Right); Typing.Type("s"); });
        Step("where it stands now", () => Log.Add(Place(written)));
        Step("a press on the first", () => Click(written, On(written.Nodes[0])));
        Step("begun once more", () => written.Nodes[3].BeginEdit());
        Step("the keys go elsewhere", () => { Typing.Type("left"); written.FindForm()!.ActiveControl = null; });
        Step("what they say", () => Log.Add(string.Join(',', written.Nodes.Cast<TreeNode>().Select(each => each.Text))));
        written.Nodes[2].Text = "A name of many words";
        Step("one letter in it, and what shows of the name behind it", () => Log.Add(Views.Behind(written, () => written.Nodes[2].BeginEdit(), written.Nodes[2].Bounds, 0x110F)));
        written.HideSelection = false;
        written.SelectedNode = written.Nodes[1];
        written.FindForm()!.ActiveControl = null;
        Step("one chosen shows so while the keys are elsewhere", () => Log.Add(Views.Reach(written, written.Nodes[1].Bounds)));
        written.Nodes[1].BackColor = Color.Yellow;
        Step("one of a color of its own too", () => Log.Add(Views.Reach(written, written.Nodes[1].Bounds)));
        written.Nodes[1].BackColor = Color.Empty;
        written.HideSelection = true;
        Step("and not where the tree hides it", () => Log.Add(Views.Reach(written, written.Nodes[1].Bounds)));
    }

    private static string Place(TreeView written)
    {
        const uint Writing = 0x110F;
        return Views.PlaceOf(written, SendMessageW(written.Handle, Writing, 0, 0));
    }

    private static void Rows(TreeView rows)
    {
        Now(rows);
        Step("a press beside the second's words", () => Click(rows, new Point(140, On(rows.Nodes[1]).Y)));
        Alone("a press before them", () => Click(rows, new Point(3, On(rows.Nodes[2]).Y)));
    }
}
