using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Which scroll bars come where each takes the room that makes the other needed, by sizes a few pixels apart; and which are left once what was held is less again.</summary>
internal static class Settled
{
    public static void Ask()
    {
        using Form form = new() { Text = "Settled", StartPosition = FormStartPosition.Manual, Location = new Point(200, 60), ClientSize = new Size(620, 400) };
        form.Show();
        string[] names = [.. Enumerable.Range(0, 60).Select(each => $"Number {each}")];
        (string Name, Func<Control> Made)[] kinds =
        [
            ("small of 6", () => Viewed(View.SmallIcon, names[..6])), ("small of 9", () => Viewed(View.SmallIcon, names[..9])), ("large of 6", () => Viewed(View.LargeIcon, names[..6])),
            ("rows", () => Viewed(View.Details, names[..6])), ("tree", () => With(new TreeView(), tree => tree.Nodes.AddRange([.. names[..6].Select(each => new TreeNode(each + " and some more words"))]))),
            ("list", () => With(new ListBox { HorizontalScrollbar = true, IntegralHeight = false }, list => list.Items.AddRange([.. names[..6].Select(each => each + " and some more words")]))),
            ("columns", () => With(new ListBox { MultiColumn = true, IntegralHeight = false }, list => list.Items.AddRange([.. names[..12]]))),
        ];
        foreach ((string name, Func<Control> made) in kinds)
        {
            foreach (int height in new[] { 46, 62, 80, 98, 116, 134 })
            {
                List<string> told = [];
                for (int width = 96; width <= 340; width += 7)
                {
                    using Control control = made();
                    control.Bounds = new Rectangle(12, 12, width, height);
                    form.Controls.Add(control);
                    Application.DoEvents();
                    told.Add(Bars(control));
                }
                Program.Tell($"{name} {height} high, 96 to 340 wide", string.Join(' ', told));
            }
        }
        // To the pixel, where small and large pictures need a bar, and where their items stand.
        foreach ((View view, int count) in new[] { (View.SmallIcon, 6), (View.SmallIcon, 9), (View.LargeIcon, 2), (View.LargeIcon, 4) })
        {
            using ListView list = Viewed(view, names[..count]);
            form.Controls.Add(list);
            foreach ((string side, bool isWide) in new[] { ("high, 340 wide", false), ("high, 100 wide", false), ("wide, 300 high", true), ("wide, 60 high", true) })
            {
                int other = int.Parse(side.Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
                List<string> told = [];
                string last = string.Empty;
                for (int size = 40; size <= 330; size++)
                {
                    list.Bounds = isWide ? new Rectangle(12, 12, size, other) : new Rectangle(12, 12, other, size);
                    Application.DoEvents();
                    if (Bars(list) is var now && now != last)
                    {
                        told.Add($"{now} from {size}");
                        last = now;
                    }
                }
                Program.Tell($"{view} of {count} by its size, {side}", string.Join(", ", told));
            }
            list.Bounds = new Rectangle(12, 12, 340, 300);
            Application.DoEvents();
            Program.Tell($"{view} of {count}, where the first, the second and the last stand", string.Join(' ', new[] { 0, 1, count - 1 }.Select(at => $"{list.GetItemRect(at)}")));
        }
        // How wide a list's columns are where no program says so, and as its font changes.
        foreach ((string family, float size) in new[] { ("Segoe UI", 9f), ("Segoe UI", 14f), ("Tahoma", 8.25f), ("Microsoft Sans Serif", 8.25f), ("Consolas", 11f), ("Arial", 20f) })
        {
            using Font font = new(family, size), other = new("Segoe UI", 9f);
            using ListBox list = With(new ListBox { MultiColumn = true, IntegralHeight = false, Font = font, Bounds = new Rectangle(12, 12, 340, 62) }, made => made.Items.AddRange([.. names[..12]]));
            form.Controls.Add(list);
            Application.DoEvents();
            string made = $"{list.GetItemRectangle(0)}";
            list.Font = other;
            Application.DoEvents();
            string changed = $"{list.GetItemRectangle(0)}";
            list.Font = font;
            Application.DoEvents();
            Program.Tell($"columns of no width in {family} {size.ToString(System.Globalization.CultureInfo.InvariantCulture)}", $"{made}, in Segoe UI 9 {changed}, and back {list.GetItemRectangle(0)}");
        }
        // One control made narrower and wider again: what it had before is not to decide.
        foreach ((string name, Func<Control> made) in kinds)
        {
            using Control control = made();
            control.Bounds = new Rectangle(12, 12, 340, 62);
            form.Controls.Add(control);
            List<string> told = [];
            foreach (int width in new[] { 340, 200, 120, 200, 313, 306, 299, 306, 313, 340 })
            {
                control.Width = width;
                Application.DoEvents();
                told.Add(Bars(control));
            }
            Program.Tell($"{name} made narrower and wider again", string.Join(' ', told));
        }
    }

    private static ListView Viewed(View view, string[] names)
    {
        ListView made = new() { View = view, SmallImageList = new ImageList { ImageSize = new Size(16, 16) }, LargeImageList = new ImageList { ImageSize = new Size(32, 32) } };
        made.Columns.Add("One", 160);
        made.Items.AddRange([.. names.Select(each => new ListViewItem(each))]);
        return made;
    }

    private static T With<T>(T made, Action<T> does)
    {
        does(made);
        return made;
    }

    /// <summary>The bars a control has by its style: across, down, both or none.</summary>
    private static string Bars(Control control)
    {
        const int Styles = -16;
        long style = GetWindowLongPtrW(control.Handle, Styles);
        return ((style & 0x100000) != 0, (style & 0x200000) != 0) switch { (true, true) => "both", (true, false) => "across", (false, true) => "down", _ => "none" };
    }
}
