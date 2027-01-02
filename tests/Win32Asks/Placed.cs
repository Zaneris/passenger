using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>A list view that doesn't arrange its items (AutoArrange false), which stand where a program puts them: where that is, moved one at a time, over the edge, with others coming and going and the
/// view or the list's size changed; where the arrows go among them; and which is the nearest to a point, one item and then two moved a pixel at a time (<see cref="Nearest"/>).</summary>
internal static unsafe class Placed
{
    private const uint FindItem = 0x1053, SetPosition = 0x1031, GetPosition = 0x1010, GetRect = 0x100E;
    private const int About = 400, Far = 160;

    private static readonly (string Name, int Key)[] Ways = [("left", 0x25), ("up", 0x26), ("right", 0x27), ("down", 0x28)];

    /// <summary>LVFINDINFOW.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Sought
    {
        public uint Flags;
        public nint Text, Data;
        public int X, Y;
        public uint Way;
    }

    public static void Ask()
    {
        foreach (View view in new[] { View.LargeIcon, View.SmallIcon })
        {
            using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(900, 900) };
            ListView list = new() { View = view, AutoArrange = false, Dock = DockStyle.Fill };
            form.Controls.Add(list);
            form.Show();
            Alone(view, list);
            Two(view, list);
            Grid(view, list);
        }
        foreach (View view in new[] { View.LargeIcon, View.SmallIcon, View.Tile, View.List, View.Details })
        {
            Moved(view);
        }
    }

    private static string Stand(ListView list) => string.Join(" | ", list.Items.Cast<ListViewItem>().Select(each => $"{each.Position.X},{each.Position.Y} {each.Bounds.Left},{each.Bounds.Top},{each.Bounds.Right},{each.Bounds.Bottom}"));

    /// <summary>What a program moves by ListViewItem.Position, and what of it stays.</summary>
    private static void Moved(View view)
    {
        string name = $"{view}";
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(500, 400) };
        ListView list = new() { View = view, Size = new Size(300, 300), AutoArrange = false };
        list.Columns.Add("Names", 90);
        for (int i = 0; i < 4; i++)
        {
            list.Items.Add($"{i}");
        }
        form.Controls.Add(list);
        form.Show();
        Say("as they come");
        list.Items[1].Position = new Point(150, 120);
        Say("one put at 150,120");
        list.Items[3].Position = new Point(40, 180);
        Say("and another at 40,180");
        list.Items[0].Position = new Point(280, 290);
        Say("and one over the edge");
        Program.Tell($"{name}, moved: the item at 155,125 and at 45,185", $"{list.GetItemAt(155, 125)?.Index} {list.GetItemAt(45, 185)?.Index}");
        foreach ((string way, int key) in Ways.Concat([("home", 0x24), ("end", 0x23)]))
        {
            List<int> went = [];
            for (int i = 0; i < list.Items.Count; i++)
            {
                list.FocusedItem = list.Items[i];
                SendMessageW(list.Handle, 0x100, key, 1);
                went.Add(list.FocusedItem?.Index ?? -1);
            }
            Program.Tell($"{name}, moved: {way} from each", string.Join(' ', went));
        }
        list.Items.Add("4");
        Say("one more added");
        list.Items.RemoveAt(2);
        Say("the third taken away");
        list.Items[0].Text = "A longer name";
        Say("the first named anew");
        list.ArrangeIcons(ListViewAlignment.Default);
        Say("arranged");
        list.Items[1].Position = new Point(150, 120);
        list.View = view == View.Details ? View.List : View.Details;
        list.View = view;
        Say("moved again, and seen otherwise and back");
        list.Width = 200;
        Say("narrower");
        list.ArrangeIcons(ListViewAlignment.SnapToGrid);
        Say("snapped");
        list.AutoArrange = true;
        Say("arranging them from now on");

        void Say(string when) => Program.Tell($"{name}: {when}", $"{Stand(list)}; bars {(GetWindowLongPtrW(list.Handle, -16) >> 20) & 3}");
    }

    private static int Found(ListView list, int x, int y, int key)
    {
        const uint NearestTo = 0x40;
        Sought sought = new() { Flags = NearestTo, X = x, Y = y, Way = (uint)key };
        return (int)SendMessageW(list.Handle, FindItem, -1, (nint)(&sought));
    }

    private static void Put(ListView list, int item, int x, int y)
    {
        Point at = new(x, y);
        SendMessageW(list.Handle, SetPosition, item, (nint)(&at));
    }

    /// <summary>Whether what is asked holds, as the stretches of a line on which it does.</summary>
    private static string Where(Func<int, bool> holds)
    {
        List<string> told = [];
        int? began = null;
        for (int i = -Far; i <= Far + 1; i++)
        {
            bool isSo = i <= Far && holds(i);
            if (isSo && began is null)
            {
                began = i;
            }
            else if (!isSo && began is { } from)
            {
                told.Add(from == i - 1 ? $"{from}" : $"{(from == -Far ? "…" : $"{from}")} to {(i - 1 == Far ? "…" : $"{i - 1}")}");
                began = null;
            }
        }
        return told.Count == 0 ? "nowhere" : string.Join(", ", told);
    }

    private static void Alone(View view, ListView list)
    {
        list.Items.Clear();
        list.Items.Add("An item");
        Put(list, 0, About, About);
        Point at;
        SendMessageW(list.Handle, GetPosition, 0, (nint)(&at));
        RECT whole;
        whole.Left = 0;
        SendMessageW(list.Handle, GetRect, 0, (nint)(&whole));
        Program.Tell($"{view}: an item put at {About},{About}", $"is at {at.X},{at.Y}, its bounds {whole}");
        foreach ((string name, int key) in Ways)
        {
            foreach (int aside in new[] { -100, -40, -10, -1, 0, 1, 10, 40, 100 })
            {
                bool isAcross = key is 0x25 or 0x27;
                Program.Tell($"{view}: {name} of a point, an item {aside} aside is found", Where(along =>
                {
                    (int x, int y) = isAcross ? (About + along, About + aside) : (About + aside, About + along);
                    Put(list, 0, x, y);
                    return Found(list, About, About, key) == 0;
                }));
            }
        }
    }

    /// <summary>One stands sixty along the way, and another is moved at some distance aside of it.</summary>
    private static void Two(View view, ListView list)
    {
        const int Stands = 60;
        list.Items.Clear();
        list.Items.Add("One");
        list.Items.Add("Other");
        foreach ((string name, int key) in Ways)
        {
            (int x, int y) = key switch { 0x25 => (-1, 0), 0x26 => (0, -1), 0x27 => (1, 0), _ => (0, 1) };
            foreach (int oneAside in new[] { 0, 30 })
            {
                foreach (int aside in new[] { -60, -30, 0, 20, 45, 60, 90 })
                {
                    Put(list, 0, About + (x * Stands) + (y * oneAside), About + (y * Stands) + (x * oneAside));
                    Program.Tell($"{view}: {name}, one stands {Stands} on and {oneAside} aside, and another {aside} aside is the nearer", Where(along =>
                    {
                        Put(list, 1, About + (x * along) + (y * aside), About + (y * along) + (x * aside));
                        return Found(list, About, About, key) == 1;
                    }));
                }
            }
        }
    }

    /// <summary>Nine in three rows, from each one's own place.</summary>
    private static void Grid(View view, ListView list)
    {
        list.Items.Clear();
        for (int i = 0; i < 9; i++)
        {
            list.Items.Add($"{i}");
            Put(list, i, About + (i % 3 * 90), About + (i / 3 * 60));
        }
        foreach ((string name, int key) in Ways)
        {
            Program.Tell($"{view}: {name} in three rows of three", string.Join(' ', Enumerable.Range(0, 9).Select(i => Found(list, About + (i % 3 * 90), About + (i / 3 * 60), key))));
        }
    }
}
