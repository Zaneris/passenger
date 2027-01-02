using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Which item of a list of icons is the nearest to a point in a direction (LVM_FINDITEM with LVFI_NEARESTXY), by which Windows Forms finds the neighbors of an item whose tip it shows from the
/// keyboard: from points all over a list that arranges its items itself, in each view, and where it says that they stand.</summary>
internal static unsafe class Nearest
{
    private const uint FindItem = 0x1053;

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
        foreach (View view in new[] { View.LargeIcon, View.SmallIcon, View.Tile, View.List, View.Details })
        {
            Arranged(view);
            Pictured(view);
        }
    }

    private static string Stand(ListView list) => string.Join(" | ", list.Items.Cast<ListViewItem>().Select(each => $"{each.Position.X},{each.Position.Y} {each.Bounds.Left},{each.Bounds.Top},{each.Bounds.Right},{each.Bounds.Bottom}"));

    /// <summary>Where items with a picture, and with a box to tick, are said to stand.</summary>
    private static void Pictured(View view)
    {
        foreach (bool ticks in new[] { false, true })
        {
            if (ticks && view == View.Tile)
            {
                continue;
            }
            using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(500, 300) };
            using ImageList large = new() { ImageSize = new Size(32, 32) }, small = new() { ImageSize = new Size(16, 16) };
            using Bitmap picture = new(32, 32);
            large.Images.Add(picture);
            small.Images.Add(picture);
            ListView list = new() { View = view, Size = new Size(400, 200), LargeImageList = large, SmallImageList = small, CheckBoxes = ticks };
            list.Columns.Add("Names", 90);
            for (int i = 0; i < 3; i++)
            {
                list.Items.Add($"{i}", 0);
            }
            form.Controls.Add(list);
            form.Show();
            Program.Tell($"{view} with pictures{(ticks ? " and boxes" : string.Empty)}: where they stand", Stand(list));
        }
    }

    /// <summary>Eleven as the list arranges them, from each one's place and from the middle of its bounds, then from points all over them; where they stand once a program has moved some; and one that stands alone.</summary>
    private static void Arranged(View view)
    {
        const int Many = 11;
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(400, 300) };
        ListView list = new() { View = view, Size = new Size(220, 200) };
        list.Columns.Add("Names", 90);
        for (int i = 0; i < Many; i++)
        {
            list.Items.Add($"{i}");
        }
        form.Controls.Add(list);
        form.Show();
        Program.Tell($"{view} arranged: where they stand", Stand(list));
        foreach ((string name, int key) in Ways.Concat([("page up", 0x21), ("page down", 0x22), ("end", 0x23), ("home", 0x24), ("a key that is none", 0x41)]))
        {
            Program.Tell($"{view} arranged: {name} of each one's place", string.Join(' ', list.Items.Cast<ListViewItem>().Select(each => Found(list, each.Position.X, each.Position.Y, key))));
            Program.Tell($"{view} arranged: {name} of each one's middle", string.Join(' ', list.Items.Cast<ListViewItem>().Select(each => Found(list, (each.Bounds.Left + each.Bounds.Right) / 2, (each.Bounds.Top + each.Bounds.Bottom) / 2, key))));
        }
        if (view is not (View.List or View.Details))
        {
            foreach ((string name, int key) in Ways)
            {
                for (int y = -30; y < 240; y += 37)
                {
                    Program.Tell($"{view} arranged: {name} of points {y} down", string.Join(' ', Enumerable.Range(0, 24).Select(i => Found(list, (i * 13) - 30, y, key))));
                }
            }
        }
        (list.Items[1].Position, list.Items[3].Position) = (new Point(150, 120), new Point(40, 180));
        Program.Tell($"{view} arranged: where they stand, two of them moved by the program", Stand(list));
        while (list.Items.Count > 1)
        {
            list.Items.RemoveAt(1);
        }
        Program.Tell($"{view}: one alone, from before it and after it", string.Join(' ', Ways.Select(way => $"{Found(list, -50, -50, way.Key)},{Found(list, 300, 300, way.Key)}")));
        list.Items.Clear();
        Program.Tell($"{view}: none", string.Join(' ', Ways.Select(way => Found(list, 0, 0, way.Key))));
    }

    private static int Found(ListView list, int x, int y, int key)
    {
        const uint NearestTo = 0x40;
        Sought sought = new() { Flags = NearestTo, X = x, Y = y, Way = (uint)key };
        return (int)SendMessageW(list.Handle, FindItem, -1, (nint)(&sought));
    }
}
