using System.Diagnostics;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>How long it takes, in milliseconds, to fill lists, trees and grids with as many rows as a business has, and to go through them by a key and the bar.
/// Nothing holds these: they are read by whoever changes how such a control keeps its rows, on Windows and here.</summary>
internal static class Loads
{
    private const int Many = 20_000, Some = 5_000, Nodes = 10_000, Asked = 1_000_000, Keys = 20;

    private static Form form = null!;

    /// <summary>Lists in groups and sorted by the program alone, as Windows takes minutes for some of the others.</summary>
    public static void AskGroups()
    {
        using Form made = Shown();
        Grouped(quiet: true);
        Grouped(quiet: false);
    }

    private static Form Shown()
    {
        form = new Form { Text = "Loads", StartPosition = FormStartPosition.Manual, Location = new Point(200, 100), ClientSize = new Size(600, 500), TopMost = true };
        form.Show();
        form.Activate();
        return form;
    }

    public static void Ask()
    {
        using Form made = Shown();
        foreach (bool quiet in new[] { true, false })
        {
            Trees(quiet);
            Details(quiet);
            Icons(quiet);
            Sorted(quiet);
            Grouped(quiet);
            Boxes(quiet);
        }
        Virtual();
        Grid();
    }

    private static void Time(string what, Action does)
    {
        Program.At = what;
        Stopwatch passed = Stopwatch.StartNew();
        does();
        double done = passed.Elapsed.TotalMilliseconds;
        Application.DoEvents();
        Program.Tell(what, $"{done:F0} and shown after {passed.Elapsed.TotalMilliseconds:F0}");
    }

    private static T Put<T>(T control) where T : Control
    {
        control.Dock = DockStyle.Fill;
        form.Controls.Add(control);
        control.Focus();
        Application.DoEvents();
        return control;
    }

    /// <summary>So many presses of a key, the control drawn after each; what one takes.</summary>
    private static void Key(string what, Control control, ushort key)
    {
        Program.At = what;
        Stopwatch passed = Stopwatch.StartNew();
        for (int i = 0; i < Keys; i++)
        {
            SendMessageW(control.Handle, 0x100, key, 0);
            Application.DoEvents();
        }
        Program.Tell(what, $"{passed.Elapsed.TotalMilliseconds / Keys:F2} each");
    }

    /// <summary>The bar dragged down in so many steps, each drawn; what one takes, and where it ends.</summary>
    private static void Dragged(string what, Control control)
    {
        const uint Scrolls = 0x115;
        const nint PageDown = 3, Bottom = 7;
        Program.At = what;
        Stopwatch passed = Stopwatch.StartNew();
        for (int i = 0; i < Keys; i++)
        {
            SendMessageW(control.Handle, Scrolls, i % 2 == 0 ? PageDown : Bottom, 0);
            Application.DoEvents();
        }
        Program.Tell(what, $"{passed.Elapsed.TotalMilliseconds / Keys:F2} each");
    }

    private static string How(bool quiet) => quiet ? "updates held" : "updates shown";

    private static void Trees(bool quiet)
    {
        using TreeView tree = Put(new TreeView());
        Time($"tree: {Nodes} nodes added, {How(quiet)}", () =>
        {
            if (quiet)
            {
                tree.BeginUpdate();
            }
            for (int i = 0; i < Nodes / 10; i++)
            {
                TreeNode top = tree.Nodes.Add($"Node {i}");
                for (int n = 1; n < 10; n++)
                {
                    top.Nodes.Add($"Node {i} under {n}");
                }
            }
            if (quiet)
            {
                tree.EndUpdate();
            }
        });
        Time($"tree: all opened, {How(quiet)}", tree.ExpandAll);
        tree.SelectedNode = tree.Nodes[Nodes / 20];
        Key($"tree: a key down in the middle, {How(quiet)}", tree, 0x28);
        Dragged($"tree: scrolled, {How(quiet)}", tree);
        Time($"tree: {Nodes / 2} beside one another, {How(quiet)}", () =>
        {
            tree.Nodes.Clear();
            if (quiet)
            {
                tree.BeginUpdate();
            }
            for (int i = 0; i < Nodes / 2; i++)
            {
                tree.Nodes.Add($"Node {i}");
            }
            if (quiet)
            {
                tree.EndUpdate();
            }
        });
        Time($"tree: emptied, {How(quiet)}", tree.Nodes.Clear);
    }

    private static void Fill(ListView list, int count, bool quiet)
    {
        if (quiet)
        {
            list.BeginUpdate();
        }
        for (int i = 0; i < count; i++)
        {
            list.Items.Add(new ListViewItem([$"Item {i * 7919 % count}", $"{i}", "A third"]));
        }
        if (quiet)
        {
            list.EndUpdate();
        }
    }

    private static ListView Listed(View view)
    {
        ListView list = new() { View = view, FullRowSelect = true };
        list.Columns.Add("One", 200);
        list.Columns.Add("Two", 100);
        list.Columns.Add("Three", 100);
        return Put(list);
    }

    private static void Details(bool quiet)
    {
        using ListView list = Listed(View.Details);
        Time($"details: {Many} items added, {How(quiet)}", () => Fill(list, Many, quiet));
        list.Items[Many / 2].Selected = true;
        list.Items[Many / 2].Focused = true;
        list.EnsureVisible(Many / 2);
        Key($"details: a key down in the middle, {How(quiet)}", list, 0x28);
        Dragged($"details: scrolled, {How(quiet)}", list);
        int changes = 0;
        list.SelectedIndexChanged += (_, _) => changes++;
        Time($"details: all chosen, {How(quiet)}", () =>
        {
            foreach (ListViewItem each in list.Items)
            {
                each.Selected = true;
            }
        });
        Time($"details: how many are chosen, {How(quiet)}", () => changes += list.SelectedItems.Count);
        Key($"details: a key down with all chosen before, {How(quiet)}", list, 0x28);
        Time($"details: emptied, {How(quiet)}", list.Items.Clear);
        Time($"details: {Many} items added together", () => list.Items.AddRange([.. Enumerable.Range(0, Many).Select(i => new ListViewItem([$"Item {i}", $"{i}", "A third"]))]));
    }

    private static void Icons(bool quiet)
    {
        foreach (View view in new[] { View.SmallIcon, View.List, View.LargeIcon })
        {
            using ListView list = Listed(view);
            Time($"{view}: {Some} items added, {How(quiet)}", () => Fill(list, Some, quiet));
            list.Items[Some / 2].Selected = true;
            list.Items[Some / 2].Focused = true;
            list.EnsureVisible(Some / 2);
            Key($"{view}: a key down in the middle, {How(quiet)}", list, 0x28);
        }
    }

    private static void Sorted(bool quiet)
    {
        ListView sorted = new() { View = View.Details, Sorting = SortOrder.Ascending };
        sorted.Columns.Add("One", 200);
        using ListView list = Put(sorted);
        Time($"sorted: {Some} items added, {How(quiet)}", () => Fill(list, Some, quiet));
    }

    /// <summary>In groups, as a mail program's days are, and sorted by the program's own word, which Windows Forms asks again for each one added.</summary>
    private static void Grouped(bool quiet)
    {
        using ListView list = Listed(View.Details);
        ListViewGroup[] groups = [new("First"), new("Second"), new("Third")];
        list.Groups.AddRange(groups);
        Add(Some);
        Time($"grouped: emptied, {How(quiet)}", list.Items.Clear);
        list.ListViewItemSorter = Comparer<object>.Create((one, other) => string.CompareOrdinal(((ListViewItem)one).Text, ((ListViewItem)other).Text));
        Add(Some / 5);
        list.Items.Clear();
        Add(Some);

        void Add(int count) => Time($"grouped: {count} items added{(list.ListViewItemSorter is null ? "" : ", sorted by the program")}, {How(quiet)}", () =>
        {
            if (quiet)
            {
                list.BeginUpdate();
            }
            for (int i = 0; i < count; i++)
            {
                list.Items.Add(new ListViewItem([$"Item {i * 7919 % count}", $"{i}", "A third"]) { Group = groups[i % groups.Length] });
            }
            if (quiet)
            {
                list.EndUpdate();
            }
        });
    }

    private static void Boxes(bool quiet)
    {
        foreach (bool isSorted in new[] { false, true })
        {
            using ListBox box = Put(new ListBox { Sorted = isSorted });
            Time($"list box{(isSorted ? ", sorted" : "")}: {Many} rows added, {How(quiet)}", () =>
            {
                if (quiet)
                {
                    box.BeginUpdate();
                }
                for (int i = 0; i < Many; i++)
                {
                    box.Items.Add($"Row {i * 7919 % Many}");
                }
                if (quiet)
                {
                    box.EndUpdate();
                }
            });
            box.SelectedIndex = Many / 2;
            Key($"list box{(isSorted ? ", sorted" : "")}: a key down in the middle, {How(quiet)}", box, 0x28);
        }
    }

    private static void Virtual()
    {
        ListView made = new() { View = View.Details, VirtualMode = true, FullRowSelect = true };
        made.Columns.Add("One", 200);
        int asked = 0;
        made.RetrieveVirtualItem += (_, item) => (asked, item.Item) = (asked + 1, new ListViewItem($"Row {item.ItemIndex}"));
        using ListView list = Put(made);
        Time($"asked: {Asked} rows told of", () => list.VirtualListSize = Asked);
        list.SelectedIndices.Add(0);
        list.FocusedItem = list.Items[0];
        asked = 0;
        Key("asked: a key down", list, 0x28);
        Dragged("asked: scrolled", list);
        Key("asked: End", list, 0x23);
        Program.Tell("asked: rows its program was asked for", $"{asked}");
    }

    private static void Grid()
    {
        using DataGridView grid = Put(new DataGridView { AllowUserToAddRows = false });
        for (int column = 0; column < 5; column++)
        {
            grid.Columns.Add($"c{column}", $"Column {column}");
        }
        Time($"grid: {Many} rows added", () =>
        {
            for (int i = 0; i < Many; i++)
            {
                grid.Rows.Add($"{i}", "Two", "Three", "Four", "Five");
            }
        });
        grid.CurrentCell = grid[0, Many / 2];
        Key("grid: a key down in the middle", grid, 0x28);
        Program.At = "grid: scrolled";
        Stopwatch passed = Stopwatch.StartNew();
        for (int i = 0; i < Keys; i++)
        {
            grid.FirstDisplayedScrollingRowIndex = i * (Many / Keys);
            Application.DoEvents();
        }
        Program.Tell("grid: scrolled", $"{passed.Elapsed.TotalMilliseconds / Keys:F2} each");
    }
}
