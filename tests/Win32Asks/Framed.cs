using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What a frame drawn with the mouse over a list view's items chooses, in each view and with Control and Shift, as it grows, shrinks and leaves the list; and what a press
/// on a group's heading does, by the system's own mouse (SendInput) from a thread of its own.</summary>
internal static unsafe class Framed
{
    private const int Steps = 6;

    public static void Ask()
    {
        using Form form = new() { Text = "Framed", StartPosition = FormStartPosition.Manual, Location = new Point(200, 60), ClientSize = new Size(620, 700), TopMost = true };
        ListView icons = Views.Made("icons", new Rectangle(10, 10, 290, 180), View.LargeIcon), small = Views.Made("small", new Rectangle(310, 10, 290, 180), View.SmallIcon);
        ListView tiles = Views.Made("tiles", new Rectangle(10, 200, 290, 180), View.Tile), listed = Views.Made("listed", new Rectangle(310, 200, 290, 110), View.List);
        ListView rows = Views.Made("rows", new Rectangle(10, 390, 290, 130), View.Details), whole = Views.Made("whole", new Rectangle(310, 390, 290, 130), View.Details);
        ListView one = Views.Made("one", new Rectangle(310, 320, 290, 60), View.SmallIcon), grouped = Views.Made("grouped", new Rectangle(10, 530, 290, 160), View.Details);
        ListView together = Views.Made("together", new Rectangle(310, 530, 290, 160), View.LargeIcon);
        whole.FullRowSelect = true;
        one.MultiSelect = false;
        foreach (ListView each in new[] { grouped, together })
        {
            each.Groups.AddRange([new ListViewGroup("First"), new ListViewGroup("Second")]);
            foreach (ListViewItem item in each.Items)
            {
                item.Group = each.Groups[item.Index < 3 ? 0 : 1];
            }
        }
        ListView[] all = [icons, small, tiles, listed, rows, whole, one, grouped, together];
        form.Controls.AddRange(all);
        foreach (ListView each in all)
        {
            Hears(each);
            each.ItemSelectionChanged += (_, told) => Log.Add($"{(told.IsSelected ? "chosen" : "let go")}:{told.ItemIndex}");
            each.ItemDrag += (_, _) => Log.Add("drags");
        }
        form.Show();
        form.Activate();
        // Each on its way over the items comes when the hand is there, which is another moment each time: what is chosen in the end is told, and as the hand rests.
        Tidies = () => Log.RemoveAll(each => each.StartsWith("chosen:", StringComparison.Ordinal) || each.StartsWith("let go:", StringComparison.Ordinal));
        foreach (ListView each in new[] { icons, small, tiles, listed })
        {
            Over(each);
        }
        InRows(rows);
        InRows(whole);
        Views.Now(one);
        Views.Alone("a frame over two where one may be chosen", () => Drawn(one, Beside(one), Corner(one, 1)));
        Heads(grouped);
        Heads(together);
        Tidies = () => { };
    }

    /// <summary>The room at the right of a list's items, where no item is.</summary>
    private static Point Beside(ListView view) => new(view.ClientSize.Width - 4, view.ClientSize.Height - 4);

    private static Point Corner(ListView view, int item)
    {
        Rectangle at = view.GetItemRect(item);
        return new Point(at.X + (at.Width / 2), at.Y + (at.Height / 2));
    }

    /// <summary>A hand's way from one place to another by others, a step at a time, and what is chosen before the button goes up.</summary>
    private static void Drawn(ListView view, params Point[] places)
    {
        nint handle = view.Handle;
        Clicks.Hand(() =>
        {
            Typing.MoveOver(handle, places[0].X, places[0].Y);
            Typing.Button(LeftDown);
            for (int i = 1; i < places.Length; i++)
            {
                for (int step = 1; step <= Steps; step++)
                {
                    Typing.MoveOver(handle, places[i - 1].X + ((places[i].X - places[i - 1].X) * step / Steps), places[i - 1].Y + ((places[i].Y - places[i - 1].Y) * step / Steps));
                    Thread.Sleep(20);
                }
                Thread.Sleep(100);
                Log.Add($"[{string.Join(',', Chosen(view))}]");
            }
            Typing.Button(LeftUp);
        });
    }

    private static IEnumerable<int> Chosen(ListView view)
    {
        const uint Next = 0x100C, Selected = 0x2;
        for (nint at = Native.SendMessageW(view.Handle, Next, -1, (nint)Selected); at >= 0; at = Native.SendMessageW(view.Handle, Next, at, (nint)Selected))
        {
            yield return (int)at;
        }
    }

    private static void Over(ListView view)
    {
        Views.Now(view);
        Point empty = view.View == View.List ? new Point(view.GetItemRect(3).Right + 3, view.ClientSize.Height - 2) : Beside(view);
        Views.Alone("a frame drawn to the middle of the second", () => Drawn(view, empty, Corner(view, 1)));
        Views.Alone("to the first and back to the third", () => Drawn(view, empty, Corner(view, 0), Corner(view, 2)));
        Views.Alone("to the first and back to where it began", () => Drawn(view, empty, Corner(view, 0), empty));
        Views.Alone("with Control over one chosen", () => { view.SelectedIndices.Clear(); view.Items[1].Selected = true; Held(ControlKey, () => Drawn(view, empty, Corner(view, 0))); });
        Views.Alone("with Shift over others than the chosen", () => { view.SelectedIndices.Clear(); view.Items[0].Selected = true; Held(Shift, () => Drawn(view, empty, Corner(view, 2))); });
        Views.Alone("over the edge of the list", () => Drawn(view, empty, new Point(-20, -20)));
        Views.Alone("a press where nothing is", () => Views.Click(view, empty));
    }

    private static void InRows(ListView view)
    {
        Views.Now(view);
        int Row(int item) => view.GetItemRect(item).Y + 8;
        Views.Alone("a frame drawn from beside the second to the fourth's words", () => Drawn(view, new Point(220, Row(1)), new Point(30, Row(3))));
        Views.Alone("from beside the fourth to beside the second", () => Drawn(view, new Point(220, Row(3)), new Point(170, Row(1))));
        Views.Alone("from the second's other cell to the third's", () => Drawn(view, new Point(130, Row(1)), new Point(110, Row(2))));
        Views.Alone("to beside the words of the fourth, in their cell", () => Drawn(view, new Point(220, Row(1)), new Point(80, Row(3))));
        Views.Alone("to the other cell of the fourth", () => Drawn(view, new Point(220, Row(1)), new Point(130, Row(3))));
        Views.Alone("with Control over the first three, one chosen", () => { view.SelectedIndices.Clear(); view.Items[1].Selected = true; Held(ControlKey, () => Drawn(view, new Point(220, Row(0)), new Point(30, Row(2)))); });
        Drawn(view, new Point(220, Row(1)), new Point(30, view.ClientSize.Height + 30));
        Step("below the list for a while, which scrolled it and chose past what it showed", () => Log.Add($"{view.TopItem!.Index > 0} {view.SelectedIndices.Contains(1)}"));
        view.SelectedIndices.Clear();
        view.TopItem = view.Items[0];
        Views.Alone("from the second's words", () => Drawn(view, new Point(20, Row(1)), new Point(20, Row(3))));
    }

    /// <summary>A heading's place in the list, as the system says it (LVM_GETGROUPRECT).</summary>
    private static Rectangle HeadOf(ListView view, int group)
    {
        const uint GroupRect = 0x1062;
        const int Header = 1;
        Native.RECT at = new() { Top = Header };
        int id = (int)typeof(ListViewGroup).GetProperty("ID", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(view.Groups[group])!;
        Native.SendMessageW(view.Handle, GroupRect, id, (nint)(&at));
        return Rectangle.FromLTRB(at.Left, at.Top, at.Right, at.Bottom);
    }

    private static void Heads(ListView view)
    {
        Views.Now(view);
        Rectangle first = HeadOf(view, 0), second = HeadOf(view, 1);
        Step("its headings", () => Log.Add($"{first} {second}"));
        Point words = new(second.X + 20, second.Bottom - 12), line = new(second.Right - 20, second.Bottom - 12);
        void Pressed(string asked, Action does) => Views.Alone(asked, () => { does(); Typing.Pump(120); });
        Pressed("a press on the second heading's words", () => Views.Click(view, words));
        Pressed("a press on the first heading's words", () => Views.Click(view, new Point(first.X + 20, first.Bottom - 12)));
        Pressed("a press on the second's line", () => Views.Click(view, line));
        Pressed("one item chosen by the program", () => { view.SelectedIndices.Clear(); view.Items[1].Selected = true; });
        Pressed("on the second's with Control", () => Held(ControlKey, () => Views.Click(view, words)));
        Pressed("on the second's again with Control", () => Held(ControlKey, () => Views.Click(view, words)));
        Pressed("one item chosen by the program again", () => { view.SelectedIndices.Clear(); view.Items[1].Selected = true; });
        Pressed("on the second's with Shift", () => Held(Shift, () => Views.Click(view, words)));
        Pressed("the right button on the first's", () => Views.Mouse(view, RightDown, RightUp, new Point(first.X + 20, first.Bottom - 12)));
    }
}
