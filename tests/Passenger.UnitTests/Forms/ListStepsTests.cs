using Passenger.Win32;

namespace Passenger.UnitTests.Forms;

/// <summary>A list or a tree of a Windows Forms program with thousands of rows takes one more, and a key in the middle of them, for what that one costs: how many
/// rows it looks at is counted, in a small one and in one four times as large.</summary>
[Collection(nameof(WindowInputTests))]
public sealed unsafe class ListStepsTests
{
    private const uint Popup = 0x80000000, Visible = 0x10000000;
    private const int Few = 500, Many = 4 * Few;

    /// <summary>What a search by halves or a row more or fewer in sight may add where there are four times as many.</summary>
    private const int Halves = 40;

    [Fact]
    public void What_a_list_or_a_tree_looks_at_goes_by_what_is_asked_of_it_not_by_how_much_it_holds() => Alone(
        ("Filling it goes by how many are added", Filling_it_goes_by_how_many_are_added),
        ("A key in the middle costs as much among many as among few", A_key_in_the_middle_costs_as_much_among_many_as_among_few),
        ("Opening every node goes by how many there are", Opening_every_node_goes_by_how_many_there_are),
        ("Closing one and taking one away cost what those hold", Closing_one_and_taking_one_away_cost_what_those_hold),
        ("Numbers chosen in runs are those chosen one by one", Numbers_chosen_in_runs_are_those_chosen_one_by_one));

    /// <summary>The windows made, which end with the cases.</summary>
    private static readonly List<nint> Windows = [];

    private static void Alone(params (string Holds, Action Check)[] checks)
    {
        try
        {
            Cases.All(checks);
        }
        finally
        {
            Windows.ForEach(window => WindowCalls.DestroyWindow(window));
            Windows.Clear();
        }
    }

    private static readonly (string Name, uint Style)[] Views = [("large icons", 0), ("details", 1), ("small icons", 2), ("a list", 3)];

    private static void Filling_it_goes_by_how_many_are_added()
    {
        foreach ((string name, uint style) in Views)
        {
            HoldsToMeasure($"items added as {name}", FilledList(style, Few).Steps, FilledList(style, Many).Steps);
        }
        HoldsToMeasure("items added in groups, each looked for as Windows Forms does", FilledList(1, Few, grouped: true).Steps, FilledList(1, Many, grouped: true).Steps);
        HoldsToMeasure("nodes added to a tree", FilledTree(Few, 0).Tree.Steps, FilledTree(Many, 0).Tree.Steps);
        HoldsToMeasure("nodes added under others", FilledTree(Few / 10, 9).Tree.Steps, FilledTree(Many / 10, 9).Tree.Steps);
    }

    /// <summary>Four times as many may cost about four times as much, and nothing like four times four.</summary>
    private static void HoldsToMeasure(string what, int few, int many) =>
        Assert.True(many <= (few * 6) + Halves, $"{what}: {few} steps for {Few}, {many} for {Many}, so each added looks at those there already and thousands take minutes");

    private static void A_key_in_the_middle_costs_as_much_among_many_as_among_few()
    {
        foreach ((string name, uint style) in Views)
        {
            Alike($"Down in {name}", ListKey(FilledList(style, Few), Few), ListKey(FilledList(style, Many), Many));
        }
        Alike("Down in a tree", TreeKey(Few), TreeKey(Many));

        static int ListKey(ListView list, int count)
        {
            const uint Both = 3;
            byte* item = stackalloc byte[ItemSize];
            new Span<byte>(item, ItemSize).Clear();
            (*(uint*)(item + 12), *(uint*)(item + 16)) = (Both, Both);
            Desk.Send(list.Window, Lvm.SetItemState, count / 2, (nint)item);
            Desk.Send(list.Window, Lvm.EnsureVisible, count / 2);
            return Pressed(list.Window, () => list.Steps);
        }

        static int TreeKey(int count)
        {
            (TreeView tree, List<nint> nodes) = FilledTree(count, 0);
            Choose(tree, nodes[count / 2]);
            Pressed(tree.Window, () => tree.Steps);
            return Pressed(tree.Window, () => tree.Steps);
        }
    }

    private static void Alike(string what, int few, int many) => Assert.True(many <= few + Halves, $"{what}: {few} steps among {Few}, {many} among {Many}, so a key takes the longer the more rows there are");

    private static int Pressed(Window window, Func<int> steps)
    {
        int before = steps();
        Desk.Send(window, Wm.KeyDown, VirtualKey.Down);
        // What waits for the key to be drawn is part of it.
        Desk.Send(window, Wm.GetDialogCode);
        return steps() - before;
    }

    private static void Opening_every_node_goes_by_how_many_there_are()
    {
        HoldsToMeasure("every node opened", Opened(Few / 10), Opened(Many / 10));

        static int Opened(int tops)
        {
            (TreeView tree, List<nint> nodes) = FilledTree(tops, 9);
            int before = tree.Steps;
            foreach (nint each in nodes)
            {
                Desk.Send(tree.Window, Tvm.Expand, 2, each);
            }
            Desk.Send(tree.Window, Wm.GetDialogCode);
            int steps = tree.Steps - before;
            Assert.Equal(nodes[^1], LastShown(tree));
            return steps;
        }
    }

    private static void Closing_one_and_taking_one_away_cost_what_those_hold()
    {
        Alike("a node closed", Closed(Few / 10), Closed(Many / 10));
        Alike("the last node taken away", Gone(Few), Gone(Many));

        static int Closed(int tops)
        {
            (TreeView tree, List<nint> nodes) = FilledTree(tops, 9);
            foreach (nint each in nodes)
            {
                Desk.Send(tree.Window, Tvm.Expand, 2, each);
            }
            nint last = nodes[^10];
            Choose(tree, last);
            Desk.Send(tree.Window, Tvm.Expand, 1, last);
            Desk.Send(tree.Window, Tvm.Expand, 2, last);
            int before = tree.Steps;
            Desk.Send(tree.Window, Tvm.Expand, 1, last);
            Desk.Send(tree.Window, Wm.GetDialogCode);
            int steps = tree.Steps - before;
            Assert.Equal(last, LastShown(tree));
            return steps;
        }

        static int Gone(int count)
        {
            (TreeView tree, List<nint> nodes) = FilledTree(count, 0);
            Choose(tree, nodes[^1]);
            Desk.Send(tree.Window, Tvm.DeleteItem, 0, nodes[^1]);
            int before = tree.Steps;
            Desk.Send(tree.Window, Tvm.DeleteItem, 0, nodes[^2]);
            Desk.Send(tree.Window, Wm.GetDialogCode);
            int steps = tree.Steps - before;
            Assert.Equal(nodes[^3], LastShown(tree));
            return steps;
        }
    }

    /// <summary>The last node shown, gone to from the one chosen by the key that does.</summary>
    private static nint LastShown(TreeView tree)
    {
        const nint Chosen = 9;
        nint before = Desk.Send(tree.Window, Tvm.GetNextItem, Chosen);
        Desk.Send(tree.Window, Wm.KeyDown, VirtualKey.End);
        nint last = Desk.Send(tree.Window, Tvm.GetNextItem, Chosen);
        Choose(tree, before == 0 ? last : before);
        return last;
    }

    private static void Choose(TreeView tree, nint node)
    {
        const nint Caret = 9;
        Desk.Send(tree.Window, Tvm.SelectItem, Caret, node);
    }

    private static void Numbers_chosen_in_runs_are_those_chosen_one_by_one()
    {
        const int Seed = 3534, Numbers = 60, Rounds = 4000, Longest = 9;
        Random random = new(Seed);
        Runs runs = new();
        SortedSet<int> all = [];
        for (int round = 0; round < Rounds; round++)
        {
            int from = random.Next(Numbers), to = Math.Min(Numbers - 1, from + random.Next(Longest));
            if (random.Next(2) == 0)
            {
                runs.Add(from, to);
                all.UnionWith(Enumerable.Range(from, to - from + 1));
            }
            else
            {
                runs.Remove(from, to);
                all.ExceptWith(Enumerable.Range(from, to - from + 1));
            }
            int asked = random.Next(-1, Numbers);
            Assert.Equal((all.Count, all.Contains(asked), all.Where(each => each > asked).DefaultIfEmpty(-1).First()), (runs.Count, runs.Holds(asked), runs.Next(asked)));
        }
    }

    /// <summary>LVITEM and TVITEM by their bytes, as a program hands them over.</summary>
    private const int ItemSize = 88, WordsAt = 24;

    private static Window Made(string type, uint style)
    {
        fixed (char* name = type, text = string.Empty)
        {
            Windows.Add(WindowCalls.CreateWindowExW(0, name, text, Popup | Visible | style, 100, 100, 300, 200, 0, 0, 0, 0));
            return Desk.Of(Windows[^1])!;
        }
    }

    private static ListView FilledList(uint style, int count, bool grouped = false)
    {
        Window window = Made("SysListView32", style);
        byte* item = stackalloc byte[ItemSize];
        new Span<byte>(item, ItemSize).Clear();
        if (grouped)
        {
            Desk.Send(window, Lvm.EnableGroupView, 1);
            const int GroupSize = 152, HeadingAt = 8, NumberAt = 36;
            byte* group = stackalloc byte[GroupSize];
            new Span<byte>(group, GroupSize).Clear();
            fixed (char* heading = "All")
            {
                (*(int*)group, *(uint*)(group + 4), *(nint*)(group + HeadingAt), *(int*)(group + NumberAt)) = (GroupSize, 1, (nint)heading, 1);
                Desk.Send(window, Lvm.InsertGroup, -1, (nint)group);
            }
        }
        const uint HasText = 0x1, HasData = 0x4, HasGroup = 0x100;
        nint* sought = stackalloc nint[4];
        for (int i = 0; i < count; i++)
        {
            fixed (char* words = $"Item {i}")
            {
                (*(uint*)item, *(int*)(item + 4), *(nint*)(item + WordsAt), *(nint*)(item + 40), *(int*)(item + 52)) = (HasText | HasData | HasGroup, i, (nint)words, i, 1);
                Desk.Send(window, Lvm.InsertItem, 0, (nint)item);
                (sought[0], sought[1], sought[2]) = (1, 0, i); // by its data (LVFI_PARAM)
                Assert.Equal(i, Desk.Send(window, Lvm.FindItem, i - 1, (nint)sought));
            }
        }
        Assert.True(Desk.Send(window, Lvm.GetCountPerPage) >= 0);
        return Builtin.Of<ListView>(window)!;
    }

    private static (TreeView Tree, List<nint> Nodes) FilledTree(int tops, int under)
    {
        const uint Buttons = 0x7;
        const nint Last = -65534;
        Window window = Made("SysTreeView32", Buttons);
        List<nint> nodes = [];
        for (int i = 0; i < tops; i++)
        {
            nint top = Add(0, $"Node {i}");
            for (int n = 0; n < under; n++)
            {
                Add(top, $"Node {i} under {n}");
            }
        }
        Desk.Send(window, Wm.GetDialogCode);
        return (Builtin.Of<TreeView>(window)!, nodes);

        nint Add(nint holder, string words)
        {
            byte* given = stackalloc byte[ItemSize];
            new Span<byte>(given, ItemSize).Clear();
            fixed (char* text = words)
            {
                (*(nint*)given, *(nint*)(given + 8), *(uint*)(given + 16), *(nint*)(given + 16 + WordsAt)) = (holder, Last, 1, (nint)text);
                nodes.Add(Desk.Send(window, Tvm.InsertItem, 0, (nint)given));
            }
            return nodes[^1];
        }
    }
}
