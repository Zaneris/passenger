using System.Globalization;
using static Win32Asks.Native;
using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>Where the keys go in a list view whose items stand in groups, by the system's own keys (SendInput): from an item to the next, onto a group's heading, which chooses its items, and
/// on from there. Each way is gone in a list of its own, as a heading once gone to is kept.</summary>
internal static class GroupKeys
{
    private const ushort PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Space = 0x20, Enter = 0x0D, Shift = 0x10, Control = 0x11;

    /// <summary>How many items the groups have: the first two rows of icons, one none, and some items belong to no group.</summary>
    private static readonly int[] Sizes = [6, 0, 3, 5];

    /// <summary>The item a way begins at, and its keys.</summary>
    private static readonly (int From, string Keys)[] Ways =
    [
        (1, "Down Down Down Down Down Down Down"), (5, "Down Right Right"), (5, "Right Right Right Right"), (16, "Up Up Up Up Up Up Up Up Up"), (7, "Up Up Up Up Up"), (6, "Left Left"), (0, "Up Up Down"),
        (0, "Left Left Right"), (4, "Home Home"), (4, "End End"), (1, "PageDown PageDown"), (16, "PageUp PageUp"), (5, "Down Left"), (5, "Down Up"), (5, "Down Space"), (5, "Down Home"),
        (5, "Down End"), (5, "Down PageDown"), (5, "Down PageUp"), (5, "Down Enter"), (5, "Down K"), (5, "Down Shift+Down Shift+Down"), (5, "Down Shift+Right"), (5, "Down Control+Down Control+Space"),
        (1, "Shift+Down Shift+Down Shift+Down"), (7, "Shift+Up Shift+Up"), (4, "Shift+Right Shift+Right Shift+Right"), (1, "Control+Down Control+Down Control+Space Control+Down"), (5, "Control+Down Right"),
        (1, "Shift+End"), (8, "Shift+Home"), (-1, "Down Down"), (-1, "Right"), (-1, "Up"), (-1, "End"),
    ];

    public static void Ask()
    {
        using Form form = new() { Text = "Group keys", StartPosition = FormStartPosition.Manual, Location = new Point(200, 60), ClientSize = new Size(400, 620), TopMost = true };
        form.Show();
        form.Activate();
        foreach ((string name, View view, bool many, int height) in new[]
        {
            ("icons", View.LargeIcon, true, 600), ("small", View.SmallIcon, true, 600), ("tiles", View.Tile, true, 600), ("rows", View.Details, true, 600), ("one", View.LargeIcon, false, 600), ("low", View.LargeIcon, true, 150),
        })
        {
            Placed(form, name, view, many, height);
            foreach ((int from, string keys) in Ways)
            {
                Gone(form, name, view, many, height, from, keys);
            }
        }
    }

    /// <summary>Where its items stand, and how far it scrolls until one of them is in sight.</summary>
    private static void Placed(Form form, string name, View view, bool many, int height)
    {
        using ListView list = Made(form, name, view, many, height);
        string Said(Rectangle at) => $"{at.X},{at.Y} {at.Width}x{at.Height}";
        Program.Tell($"{name}: places", string.Join("; ", list.Items.Cast<ListViewItem>().Select(each => $"{each.Index} {Said(each.Bounds)} words {Said(each.GetBounds(ItemBoundsPortion.Label))}")));
        foreach (int item in new[] { 6, 7, 9, 11, 13, 0, 14 })
        {
            list.EnsureVisible(item);
            Program.Tell($"{name}: {item} in sight after the one before", $"down {-list.GetItemRect(0).Y}");
        }
        form.Controls.Remove(list);
    }

    private static ListView Made(Form form, string name, View view, bool many, int height)
    {
        ListView list = new() { Name = name, Bounds = new Rectangle(10, 10, 380, height), View = view, MultiSelect = many };
        list.Columns.Add("Name", 120);
        foreach (int size in Sizes)
        {
            ListViewGroup group = new($"Group {list.Groups.Count}");
            list.Groups.Add(group);
            for (int i = 0; i < size; i++)
            {
                list.Items.Add(new ListViewItem(Fruits[list.Items.Count % Fruits.Length], group));
            }
        }
        for (int i = 0; i < 3; i++)
        {
            list.Items.Add(new ListViewItem($"Of none {i}"));
        }
        list.ItemSelectionChanged += (_, told) => Log.Add($"{(told.IsSelected ? "+" : "-")}{told.ItemIndex}");
        form.Controls.Add(list);
        list.Focus();
        Typing.Pump();
        return list;
    }

    private static void Gone(Form form, string name, View view, bool many, int height, int from, string keys)
    {
        using ListView list = Made(form, name, view, many, height);
        if (from >= 0)
        {
            (list.Items[from].Selected, list.Items[from].Focused) = (true, true);
            _ = SendMessageW(list.Handle, SetMark, 0, from);
        }
        Typing.Pump();
        string gone = from < 0 ? "none" : $"{from}";
        foreach (string key in keys.Split(' '))
        {
            Log.Clear();
            string[] parts = key.Split('+');
            Typing.Key(Coded(parts[^1]), parts.Length < 2 ? [] : [parts[0] == "Shift" ? Shift : Control]);
            Typing.Pump();
            gone += $" {key}";
            Program.Tell($"{name}: {gone}", Stands(list));
        }
        form.Controls.Remove(list);
    }

    private const uint SetMark = 0x1043, Mark = 0x1042, FocusedGroup = 0x105D;

    private static string Stands(ListView list) => string.Create(CultureInfo.InvariantCulture,
        $"chosen {Views.Numbered(list)} at {list.FocusedItem?.Index ?? -1} group {SendMessageW(list.Handle, FocusedGroup, 0, 0)} from {SendMessageW(list.Handle, Mark, 0, 0)} down {-list.GetItemRect(0).Y}, heard {string.Join(' ', Log)}");

    private static ushort Coded(string key) => key switch
    {
        "PageUp" => PageUp, "PageDown" => PageDown, "End" => End, "Home" => Home, "Left" => Left, "Up" => Up, "Right" => Right, "Down" => Down, "Space" => Space, "Enter" => Enter, _ => key[0],
    };
}
