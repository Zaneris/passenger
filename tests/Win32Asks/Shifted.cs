using System.Globalization;
using System.Runtime.InteropServices;
using static Win32Asks.Lists;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What a list view does where its items or its columns are others than a moment ago: as a button is held down on one, beside columns of no
/// width, and as a column comes or goes.</summary>
internal static unsafe class Shifted
{
    private static readonly string[] Letters = ["a", "b", "c", "d", "e", "f"];

    public static void Ask()
    {
        using Form form = new() { Text = "Shifted", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 330), TopMost = true };
        form.Show();
        form.Activate();
        Narrow(form);
        Rows(form);
        Columns(form);
        HeldDown(form);
    }

    private static ListView Made(Form form, string name, View view, int count = 6)
    {
        ListView list = new() { Name = name, Bounds = new Rectangle(10, 10, 300, 240), View = view };
        list.Columns.Add("Name", 90);
        list.Columns.Add("More", 60);
        list.Items.AddRange([.. Enumerable.Range(0, count).Select(i => new ListViewItem([Letters[i % 6] + (i < 6 ? "" : $"{i}"), $"{i}"]))]);
        form.Controls.Add(list);
        list.ItemCheck += (_, told) => Log.Add($"check:{told.Index}:{told.NewValue}");
        list.ItemChecked += (_, told) => Log.Add($"checked:{told.Item.Index}:{told.Item.Checked}");
        list.ItemActivate += (_, _) => Log.Add($"activated:{string.Join(',', list.SelectedIndices.Cast<int>())}");
        return list;
    }

    /// <summary>How far apart small icons and a list's columns stand beside columns of each width, which those views show nothing of: columns there before the window is and after, and one
    /// sized then.</summary>
    private static void Narrow(Form form)
    {
        foreach (View view in new[] { View.SmallIcon, View.List })
        {
            foreach (bool isAfter in new[] { false, true })
            {
                foreach (int[] widths in new int[][] { [90, 60], [90, 0], [0], [0, 90], [130], [130, 200], [60, 90, 40] })
                {
                    using ListView list = new() { Name = $"{view} beside {string.Join(' ', widths)}, {(isAfter ? "after" : "before")}", Bounds = new Rectangle(10, 10, 380, 60), View = view };
                    form.Controls.AddRange(isAfter ? [list] : []);
                    Array.ForEach(widths, width => list.Columns.Add("One", width));
                    list.Items.AddRange([.. Letters.Select(each => new ListViewItem(each))]);
                    form.Controls.AddRange(isAfter ? [] : [list]);
                    Typing.Pump();
                    Program.Tell(list.Name, Stand(list));
                    list.Columns[0].Width = 70;
                    Program.Tell($"{list.Name}, the first made 70", Stand(list));
                    list.Columns[^1].Width = 0;
                    Program.Tell($"{list.Name}, the last made 0", Stand(list));
                    list.Columns[^1].Width = 110;
                    Program.Tell($"{list.Name}, the last made 110", Stand(list));
                }
            }
        }

        static string Stand(ListView list) => string.Join(' ', new[] { 0, 1, 4 }.Select(i => list.GetItemRect(i)).Select(at => $"{at.X},{at.Y} {at.Width}x{at.Height}"));
    }

    /// <summary>How many a list has under one another by how high it is, with few that need no bar below and with many that do, and with none of its columns' widths set.</summary>
    private static void Rows(Form form)
    {
        foreach (int count in new[] { 2, 6, 40 })
        {
            foreach (int width in new[] { 0, 60, 90, 200 })
            {
                List<string> told = [];
                foreach (int high in new[] { 30, 40, 52, 53, 60, 69, 70, 84, 100, 117, 150, 200 })
                {
                    using ListView list = new() { Bounds = new Rectangle(10, 10, 380, high), View = View.List };
                    Array.ForEach(width == 0 ? [] : new[] { width }, each => list.Columns.Add("One", each));
                    list.Items.AddRange([.. Enumerable.Range(0, count).Select(i => new ListViewItem(Letters[i % 6]))]);
                    form.Controls.Add(list);
                    Typing.Pump();
                    int first = list.GetItemRect(0).X, rows = Enumerable.Range(0, count).TakeWhile(i => list.GetItemRect(i).X == first).Count();
                    told.Add($"{high}: {rows} in {list.ClientSize.Width}x{list.ClientSize.Height}");
                }
                Program.Tell($"List of {count} as wide as {width}", string.Join("; ", told));
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Cell
    {
        public uint Mask;
        public int Item, Sub;
        public uint State, StateMask;
        public char* Text;
        public int Room, Image;
        public nint Parameter;
        public int Indent, Group;
        public uint ColumnCount;
        public nint Columns, Formats;
        public int GroupIndex;
    }

    /// <summary>What stands in the cells as the system has it, and the columns' order, as a column comes or goes.</summary>
    private static void Columns(Form form)
    {
        using ListView list = new() { Name = "columns", Bounds = new Rectangle(10, 10, 300, 240), View = View.Details, AllowColumnReorder = true };
        form.Controls.Add(list);
        list.Columns.AddRange([new ColumnHeader { Text = "A" }, new ColumnHeader { Text = "B" }, new ColumnHeader { Text = "C" }]);
        list.Items.Add(new ListViewItem(["a", "b", "c"]));
        On(list, () => $"{string.Join(',', Enumerable.Range(0, 5).Select(i => TextAt(list, i)))} shown {string.Join(',', list.Columns.Cast<ColumnHeader>().OrderBy(each => each.DisplayIndex).Select(each => each.Text))}");
        Step("as made", () => { });
        Step("the last dragged to the front", () => list.Columns[2].DisplayIndex = 0);
        Step("one put at the end", () => list.Columns.Add("D"));
        Step("one put in second", () => list.Columns.Insert(1, "E"));
        Step("the second taken out", () => list.Columns.RemoveAt(1));
        Step("the first taken out", () => list.Columns.RemoveAt(0));
    }

    private static string TextAt(ListView list, int sub)
    {
        const uint GetItemText = 0x1073;
        char* text = stackalloc char[32];
        Cell cell = new() { Sub = sub, Text = text, Room = 32 };
        SendMessageW(list.Handle, GetItemText, 0, (nint)(&cell));
        return new string(text) is { Length: > 0 } said ? said : "-";
    }

    /// <summary>A press on the third one's box and on the third, another put in first before the button goes up.</summary>
    private static void HeldDown(Form form)
    {
        foreach ((string what, bool checks, Action<ListView> does) in new (string, bool, Action<ListView>)[]
                 {
                     ("nothing", true, _ => { }), ("nothing", false, _ => { }),
                     ("one put in first", true, list => list.Items.Insert(0, "new")), ("the first removed", true, list => list.Items.RemoveAt(0)), ("it removed", true, list => list.Items.RemoveAt(2)),
                     ("one put in first", false, list => list.Items.Insert(0, "new")), ("the first removed", false, list => list.Items.RemoveAt(0)), ("it removed", false, list => list.Items.RemoveAt(2)),
                 })
        {
            using ListView list = Made(form, checks ? "pressed on its box" : "opened by a press", View.Details);
            (list.CheckBoxes, list.Activation) = (checks, checks ? ItemActivation.Standard : ItemActivation.OneClick);
            On(list, () => string.Create(CultureInfo.InvariantCulture, $"checked {string.Join(',', list.CheckedIndices.Cast<int>())} chosen {string.Join(',', list.SelectedIndices.Cast<int>())}"));
            nint handle = list.Handle;
            Rectangle at = list.GetItemRect(2);
            int across = checks ? at.X + 8 : list.GetItemRect(2, ItemBoundsPortion.Label).X + 6, down = at.Y + (at.Height / 2);
            Step($"{what} before the button goes up", () => Clicks.Hand(() =>
            {
                Typing.MoveOver(handle, across, down);
                Thread.Sleep(50);
                Typing.Button(LeftDown);
                Thread.Sleep(50);
                // Windows holds the list's thread in a loop of its own while the button is down, which sent messages get through to.
                list.Invoke(() => does(list));
                Thread.Sleep(50);
                Typing.Button(LeftUp);
            }));
        }
        using ListView boxes = Made(form, "pressed on its box", View.Details);
        boxes.CheckBoxes = true;
        boxes.Click += (_, _) => Log.Add("click");
        On(boxes, () => $"chosen {string.Join(',', boxes.SelectedIndices.Cast<int>())}");
        nint pressed = boxes.Handle;
        foreach ((int row, int held) in new[] { 60, 120, 200, 350, 600, 1000 }.Index())
        {
            Rectangle at = boxes.GetItemRect((row + 1) % 6);
            Step($"held for {held}", () => Clicks.Hand(() =>
            {
                Typing.MoveOver(pressed, at.X + 8, at.Y + (at.Height / 2));
                Thread.Sleep(700);
                Typing.Button(LeftDown);
                Thread.Sleep(held);
                boxes.Invoke(() => Log.Add("up"));
                Typing.Button(LeftUp);
            }));
        }
    }
}
