using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;
using static Win32Asks.Lists;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What list views and trees do where the program changes what is in them while a person writes a label in them, or as it hears that one was. And a tree that isn't to scroll,
/// turned by the wheel and the keys.</summary>
internal static unsafe class Changes
{
    private static readonly string[] Letters = ["a", "b", "c", "d", "e", "f"];

    public static void Ask()
    {
        using Form form = new() { Text = "Changes", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 330), TopMost = true };
        form.Show();
        form.Activate();
        foreach (View view in new[] { View.Details, View.LargeIcon })
        {
            foreach ((string what, Action<ListView> does) in InList())
            {
                Labelled(form, view, what, does);
            }
        }
        ListReloads(form);
        foreach ((string what, Action<TreeView> does) in InTree())
        {
            Noded(form, what, does);
        }
        TreeReloads(form);
        Unscrolled(form);
    }

    private static (string, Action<ListView>)[] InList() =>
    [
        ("nothing", _ => { }), ("one put in above", view => view.Items.Insert(0, "new")), ("one put in below", view => view.Items.Insert(5, "new")), ("one above removed", view => view.Items.RemoveAt(0)),
        ("one below removed", view => view.Items.RemoveAt(4)), ("itself removed", view => view.Items.RemoveAt(2)), ("all removed", view => view.Items.Clear()),
        ("filled anew", view => { view.Items.Clear(); view.Items.AddRange([.. Letters.Select(each => new ListViewItem(each + each))]); }),
        ("sorted the other way", view => view.ListViewItemSorter = new Backwards()), ("its text set", view => view.Items[2].Text = "set"), ("another's text set", view => view.Items[1].Text = "set"),
        ("shown in another view", view => view.View = View.List), ("scrolled", view => view.EnsureVisible(view.Items.Count - 1)),
    ];

    private static (string, Action<TreeView>)[] InTree() =>
    [
        ("nothing", _ => { }), ("one put in above", tree => tree.Nodes.Insert(0, "new")), ("one above removed", tree => tree.Nodes.RemoveAt(0)), ("itself removed", tree => tree.Nodes[1].Nodes[1].Remove()),
        ("the one it is in removed", tree => tree.Nodes[1].Remove()), ("all removed", tree => tree.Nodes.Clear()),
        ("filled anew", tree => { tree.Nodes.Clear(); tree.Nodes.AddRange([.. Letters.Select(each => new TreeNode(each + each))]); }), ("sorted the other way", tree => tree.TreeViewNodeSorter = new Backwards()),
        ("its text set", tree => tree.Nodes[1].Nodes[1].Text = "set"), ("the one it is in closed", tree => tree.Nodes[1].Collapse()),
    ];

    private sealed class Backwards : IComparer
    {
        public int Compare(object? one, object? other) => string.CompareOrdinal(Of(other), Of(one));

        private static string Of(object? of) => of is ListViewItem item ? item.Text : ((TreeNode)of!).Text;
    }

    private static ListView Made(Form form, string name, View view)
    {
        ListView list = new() { Name = name, Bounds = new Rectangle(10, 10, 300, 240), View = view, LabelEdit = true };
        list.Columns.Add("Name", 90);
        list.Columns.Add("More", 60);
        list.Items.AddRange([.. Letters.Select(each => new ListViewItem([each, each]))]);
        form.Controls.Add(list);
        list.BeforeLabelEdit += (_, told) => Log.Add($"writes:{told.Item}");
        list.AfterLabelEdit += (_, told) => Log.Add($"wrote:{told.Item}:{told.Label ?? "nothing"}");
        list.ItemActivate += (_, _) => Log.Add($"activated:{string.Join(',', list.SelectedIndices.Cast<int>())}");
        return list;
    }

    private static string Writing(Control of, uint asks)
    {
        nint box = SendMessageW(of.Handle, asks, 0, 0);
        return box == 0 ? "no box" : $"a box '{TextOf(box)}'{(GetFocus() == box ? "" : " without the keys")}";
    }

    private static string TextOf(nint window)
    {
        const uint GetText = 0xD;
        char* text = stackalloc char[64];
        SendMessageW(window, GetText, 64, (nint)text);
        return new string(text);
    }

    [DllImport("user32.dll")]
    private static extern nint GetFocus();

    /// <summary>The third label begun and typed in, the list changed, and Enter.</summary>
    private static void Labelled(Form form, View view, string what, Action<ListView> does)
    {
        const uint EditControl = 0x1018;
        using ListView list = Made(form, $"label in {view}", view);
        On(list, () => $"{Writing(list, EditControl)}, {string.Join(',', list.Items.Cast<ListViewItem>().Select(each => each.Text))}");
        Log.Clear();
        list.Items[2].BeginEdit();
        Typing.Type("typed");
        Step($"{what} as the third is written", () => does(list));
        Step($"Enter after {what}", Enter);
    }

    /// <summary>All removed isn't asked: Windows Forms sets the words of an item that is gone then, and throws.</summary>
    private static void ListReloads(Form form)
    {
        const uint EditControl = 0x1018;
        foreach ((string what, Action<ListView> does) in InList().Where(each => each.Item1 is "itself removed" or "filled anew" or "one put in above" or "one above removed"))
        {
            using ListView list = Made(form, "told of a label", View.Details);
            On(list, () => $"{Writing(list, EditControl)}, {string.Join(',', list.Items.Cast<ListViewItem>().Select(each => each.Text))}");
            bool isDone = false;
            list.AfterLabelEdit += (_, _) => { if (!isDone) { isDone = true; does(list); } };
            list.Items[2].BeginEdit();
            Typing.Type("typed");
            Step($"{what} as its holder hears of it", Enter);
            Step($"Escape after {what} so", Escape);
        }
    }

    private static string Said(TreeNodeCollection nodes) => string.Join(',', nodes.Cast<TreeNode>().Select(each => each.Nodes.Count == 0 ? each.Text : $"{each.Text}({Said(each.Nodes)})"));

    private static TreeView Planted(Form form, string name)
    {
        TreeView tree = new() { Name = name, Bounds = new Rectangle(10, 10, 300, 240), LabelEdit = true };
        tree.Nodes.AddRange([new TreeNode("a"), new TreeNode("b", [new TreeNode("b1"), new TreeNode("b2"), new TreeNode("b3")]), new TreeNode("c")]);
        form.Controls.Add(tree);
        tree.ExpandAll();
        tree.BeforeLabelEdit += (_, told) => Log.Add($"writes:{told.Node?.Text}");
        tree.AfterLabelEdit += (_, told) => Log.Add($"wrote:{told.Node?.Text ?? "no node"}:{told.Label ?? "nothing"}");
        return tree;
    }

    private const uint TreeEditControl = 0x110F;

    private static void Noded(Form form, string what, Action<TreeView> does)
    {
        using TreeView tree = Planted(form, "label of a node");
        On(tree, () => $"{Writing(tree, TreeEditControl)}, {Said(tree.Nodes)}");
        tree.Nodes[1].Nodes[1].BeginEdit();
        Typing.Type("typed");
        Step($"{what} as one is written", () => does(tree));
        Step($"Enter after {what}", Enter);
    }

    private static void TreeReloads(Form form)
    {
        foreach ((string what, Action<TreeView> does) in InTree().Where(each => each.Item1 is not ("nothing" or "its text set")))
        {
            using TreeView tree = Planted(form, "told of a node's label");
            On(tree, () => $"{Writing(tree, TreeEditControl)}, {Said(tree.Nodes)}");
            // Windows ends a label again at every node put in, which its holder hears of again.
            bool isDone = false;
            tree.AfterLabelEdit += (_, _) => { if (!isDone) { isDone = true; does(tree); } };
            tree.Nodes[1].Nodes[1].BeginEdit();
            Typing.Type("typed");
            Step($"{what} as its holder hears of it", Enter);
            Step($"Escape after {what} so", Escape);
        }
    }

    /// <summary>More nodes than there is room for, in a tree that is not to scroll.</summary>
    private static void Unscrolled(Form form)
    {
        foreach (bool scrolls in new[] { false, true })
        {
            using TreeView tree = new() { Name = scrolls ? "a tree that scrolls" : "a tree that doesn't scroll", Bounds = new Rectangle(10, 10, 200, 120), Scrollable = scrolls };
            tree.Nodes.AddRange([.. Enumerable.Range(0, 30).Select(i => new TreeNode($"n{i}"))]);
            form.Controls.Add(tree);
            On(tree, () => $"top {tree.TopNode?.Text ?? "none"} at {tree.SelectedNode?.Text ?? "none"}, the first {(tree.Nodes[0].IsVisible ? "seen" : "not seen")}");
            Typing.MoveOver(tree.Handle, 30, 30);
            Step("the wheel up", () => Typing.Turn(120));
            Step("the wheel down", () => Typing.Turn(-120));
            Step("the wheel up again", () => Typing.Turn(120));
            Step("Control and Up", () => Typing.Key(Up, ControlKey));
            Step("Control and Down", () => Typing.Key(Down, ControlKey));
            Step("Control and PageDown", () => Typing.Key(PageDown, ControlKey));
            Step("Down", Down);
            Step("End", End);
            Step("the wheel up at the last", () => Typing.Turn(120));
            Step("Home", Home);
            Step("one below shown by the program", () => tree.Nodes[20].EnsureVisible());
            Step("one below made the first", () => tree.TopNode = tree.Nodes[10]);
        }
    }
}
