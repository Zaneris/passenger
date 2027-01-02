using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>A list view's groups with all a program gives them: folded and not, with a subtitle, a footer, a link, a picture, and their words at the left, in the middle and at the right. Where each
/// part and the items stand, what lies under each point of a heading, what folds and unfolds one, and what is told of it.</summary>
internal static unsafe class GroupFolds
{
    private const uint GetGroupState = 0x105C, GetGroupRect = 0x1062, HitTest = 0x1012, SubItemHitTest = 0x1039, GetItemRect = 0x100E, FocusedGroup = 0x105D;

    private static readonly (string Name, Action<ListView> Does)[] Cases =
    [
        ("plain", _ => { }),
        ("open", list => Each(list, group => group.CollapsedState = ListViewGroupCollapsedState.Expanded)),
        ("first folded", list => { Each(list, group => group.CollapsedState = ListViewGroupCollapsedState.Expanded); list.Groups[0].CollapsedState = ListViewGroupCollapsedState.Collapsed; }),
        ("all folded", list => Each(list, group => group.CollapsedState = ListViewGroupCollapsedState.Collapsed)),
        ("subtitles", list => Each(list, group => group.Subtitle = "A subtitle")),
        ("footers", list => Each(list, group => group.Footer = "A footer")),
        ("links", list => Each(list, group => group.TaskLink = "A link")),
        ("small pictures", list => { list.GroupImageList!.ImageSize = new Size(16, 16); list.GroupImageList.Images.Add(new Bitmap(16, 16)); Each(list, group => group.TitleImageIndex = 0); }),
        ("large pictures", list => { list.GroupImageList!.ImageSize = new Size(48, 48); list.GroupImageList.Images.Add(new Bitmap(48, 48)); Each(list, group => group.TitleImageIndex = 0); }),
        ("in larger letters", list => { list.Font = new Font(list.Font.FontFamily, 14); Each(list, group => Everything(group, ListViewGroupCollapsedState.Expanded)); }),
        ("plain in larger letters", list => list.Font = new Font(list.Font.FontFamily, 14)),
        ("pictures", list => Each(list, group => group.TitleImageIndex = 0)),
        ("in the middle", list => Each(list, group => (group.HeaderAlignment, group.Footer, group.FooterAlignment) = (HorizontalAlignment.Center, "A footer", HorizontalAlignment.Center))),
        ("at the right", list => Each(list, group => (group.HeaderAlignment, group.Footer, group.FooterAlignment) = (HorizontalAlignment.Right, "A footer", HorizontalAlignment.Right))),
        ("everything", list => Each(list, group => Everything(group, ListViewGroupCollapsedState.Expanded))),
        ("everything, folded", list => Each(list, group => Everything(group, ListViewGroupCollapsedState.Collapsed))),
        ("everything in the middle", list => Each(list, group => { Everything(group, ListViewGroupCollapsedState.Expanded); (group.HeaderAlignment, group.FooterAlignment) = (HorizontalAlignment.Center, HorizontalAlignment.Center); })),
        ("everything at the right", list => Each(list, group => { Everything(group, ListViewGroupCollapsedState.Expanded); (group.HeaderAlignment, group.FooterAlignment) = (HorizontalAlignment.Right, HorizontalAlignment.Right); })),
    ];

    private static void Everything(ListViewGroup group, ListViewGroupCollapsedState state) =>
        (group.Subtitle, group.Footer, group.TaskLink, group.TitleImageIndex, group.CollapsedState) = ("A subtitle", "A footer", "A link", 0, state);

    private static void Each(ListView list, Action<ListViewGroup> does)
    {
        foreach (ListViewGroup group in list.Groups)
        {
            does(group);
        }
    }

    public static void Ask() => All(null, string.Empty);

    /// <summary>The same lists, each as it looks.</summary>
    public static void Pictures(string folder, string before) => All(folder, before);

    private static void All(string? folder, string before)
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(420, 520) };
        form.Show();
        foreach (View view in new[] { View.Details, View.LargeIcon, View.SmallIcon, View.Tile })
        {
            foreach ((string name, Action<ListView> does) in Cases)
            {
                using ImageList pictures = new() { ImageSize = new Size(32, 32), ColorDepth = ColorDepth.Depth32Bit };
                using Bitmap picture = new(32, 32);
                using (Graphics g = Graphics.FromImage(picture))
                {
                    g.Clear(Color.SteelBlue);
                }
                pictures.Images.Add(picture);
                using ListView list = Made(view, pictures);
                does(list);
                form.Controls.Add(list);
                Application.DoEvents();
                list.Refresh();
                if (folder is null)
                {
                    Of($"{view} {name}", list);
                }
                else
                {
                    Draw(list, Path.Combine(folder, $"{before}groups-{view}-{name.Replace(", ", "-").Replace(' ', '-')}.png"));
                }
                form.Controls.Clear();
            }
            if (folder is null)
            {
                Changed(form, view);
            }
        }
    }

    private static ListView Made(View view, ImageList pictures)
    {
        ListView list = new() { View = view, Bounds = new Rectangle(10, 10, 380, 480), GroupImageList = pictures };
        list.Columns.Add("Names", 150);
        list.Columns.Add("More", 100);
        for (int group = 0; group < 2; group++)
        {
            ListViewGroup made = new(group == 0 ? "The first group" : "The second");
            list.Groups.Add(made);
            for (int i = 0; i < 2; i++)
            {
                list.Items.Add(new ListViewItem([$"{group}{i}", "More"], made));
            }
        }
        return list;
    }

    private static string Said(RECT at) => $"{at.Left},{at.Top},{at.Right},{at.Bottom}";

    private static int Number(ListView list, int group) => (int)typeof(ListViewGroup).GetProperty("ID", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(list.Groups[group])!;

    private static string Items(ListView list) => string.Join(" | ", Enumerable.Range(0, list.Items.Count).Select(i =>
    {
        RECT at = new() { Left = 0 };
        nint answer = SendMessageW(list.Handle, GetItemRect, i, (nint)(&at));
        return $"{answer}: {Said(at)}";
    }));

    private static void Of(string name, ListView list)
    {
        Program.Tell($"{name}: the items", Items(list));
        for (int group = 0; group < 2; group++)
        {
            int id = Number(list, group);
            Program.Tell($"{name}: group {group}, its parts", string.Join(" | ", Enumerable.Range(0, 4).Select(part =>
            {
                RECT at = new() { Top = part };
                nint answer = SendMessageW(list.Handle, GetGroupRect, id, (nint)(&at));
                return $"{answer}: {Said(at)}";
            })));
            Program.Tell($"{name}: group {group}, its state", $"{SendMessageW(list.Handle, GetGroupState, id, 0xFFFF):X}");
        }
        if (list.View is View.SmallIcon or View.Tile)
        {
            return;
        }
        for (int y = 2; y < 160; y += 9)
        {
            List<string> told = [];
            for (int x = 0; x < 376; x++)
            {
                // Of an item and of nothing the same is told here: which part of one is asked of elsewhere.
                string under = $"{Under(list, x, y) >> 28:X}";
                if (told.Count == 0 || !told[^1].EndsWith($" {under}", StringComparison.Ordinal))
                {
                    told.Add($"{x} {under}");
                }
            }
            uint found = Under(list, 20, y) >> 28;
            (int answer, int item) = Answer(list, 20, y);
            Program.Tell($"{name}: under points {y} down, from", $"{string.Join(", ", told)}{(found is 1 or 2 ? $"; the answer is group {Enumerable.Range(0, 2).FirstOrDefault(each => Number(list, each) == answer, -1)}, item {(item == answer ? "the same" : $"{item}")}" : string.Empty)}");
        }
    }

    /// <summary>What is answered of a point, and the item told.</summary>
    private static (int Answer, int Item) Answer(ListView list, int x, int y)
    {
        int* asked = stackalloc int[6];
        (asked[0], asked[1]) = (x, y);
        int answer = (int)SendMessageW(list.Handle, HitTest, -1, (nint)asked);
        return (answer, asked[3]);
    }

    private static uint Under(ListView list, int x, int y)
    {
        int* asked = stackalloc int[6];
        (asked[0], asked[1]) = (x, y);
        SendMessageW(list.Handle, SubItemHitTest, -1, (nint)asked);
        return (uint)asked[2];
    }

    /// <summary>A list whose groups are changed once it stands there.</summary>
    private static void Changed(Form form, View view)
    {
        using ImageList pictures = new() { ImageSize = new Size(32, 32) };
        using ListView list = Made(view, pictures);
        form.Controls.Add(list);
        Application.DoEvents();
        ListViewGroup first = list.Groups[0];
        foreach ((string name, Action does) in new (string, Action)[]
        {
            ("folded", () => first.CollapsedState = ListViewGroupCollapsedState.Collapsed), ("unfolded", () => first.CollapsedState = ListViewGroupCollapsedState.Expanded),
            ("folded again", () => first.CollapsedState = ListViewGroupCollapsedState.Collapsed), ("an item added to it", () => list.Items.Add(new ListViewItem(["Another", "More"], first))),
            ("one of its items shown", () => list.EnsureVisible(1)), ("one of them chosen", () => list.Items[1].Selected = true), ("not to be folded", () => first.CollapsedState = ListViewGroupCollapsedState.Default),
            ("a subtitle", () => first.Subtitle = "A subtitle"), ("no subtitle", () => first.Subtitle = string.Empty), ("a footer", () => first.Footer = "A footer"), ("no footer", () => first.Footer = string.Empty),
        })
        {
            does();
            Application.DoEvents();
            Program.Tell($"{view} changed: {name}", $"state {State(list)}; items {Items(list)}");
        }
        form.Controls.Clear();
    }

    private static string State(ListView list) => $"{SendMessageW(list.Handle, GetGroupState, Number(list, 0), 0xFFFF):X}";

    /// <summary>Folded and unfolded by a person: a press on the arrow, a double click on the heading, the keys; and a press on the link. By the system's own mouse and keys.</summary>
    public static void AskByHand()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(420, 520), TopMost = true };
        form.Show();
        form.Activate();
        // The first press of all may go to bringing the window to the front: its list isn't told of.
        Gone(form, View.Details, "its arrow", (list, _) => Do(list, "its arrow"), times: 1, tells: false);
        foreach (View view in new[] { View.Details, View.LargeIcon })
        {
            foreach (string by in new[] { "its arrow", "a double click", "a press on its words", "its link", "a press on its arrow held and let go beside it" })
            {
                Gone(form, view, by, (list, time) => Do(list, by));
            }
            Gone(form, view, "the keys", (list, time) =>
            {
                if (time == 0)
                {
                    (list.Items[0].Focused, list.Items[0].Selected) = (true, true);
                    Typing.Key(0x26);
                    Typing.Pump();
                }
                Typing.Key(time == 1 ? (ushort)0x27 : (ushort)0x25);
            });
            Gone(form, view, "the keys over a folded one", (list, time) =>
            {
                if (time == 0)
                {
                    list.Groups[0].CollapsedState = ListViewGroupCollapsedState.Collapsed;
                    (list.Items[2].Focused, list.Items[2].Selected) = (true, true);
                }
                Typing.Key((ushort)(time switch { 0 => 0x26, 1 => 0x26, 2 => 0x28, 3 => 0x28, 4 => 0x24, _ => 0x23 }));
            }, times: 6);
        }
    }

    private static void Gone(Form form, View view, string by, Action<ListView, int> does, int times = 3, bool tells = true)
    {
        using ImageList pictures = new() { ImageSize = new Size(32, 32) };
        using ListView list = Made(view, pictures);
        List<string> heard = [];
        list.GroupCollapsedStateChanged += (_, e) => heard.Add($"changed {e.GroupIndex}");
        list.GroupTaskLinkClick += (_, e) => heard.Add($"link {e.GroupIndex}");
        list.ItemSelectionChanged += (_, e) => heard.Add($"{(e.IsSelected ? "+" : "-")}{e.ItemIndex}");
        Each(list, group => group.CollapsedState = ListViewGroupCollapsedState.Expanded);
        if (by == "its link")
        {
            Each(list, group => group.TaskLink = "A link");
        }
        form.Controls.Add(list);
        list.Focus();
        Typing.Pump();
        for (int time = 0; time < times; time++)
        {
            heard.Clear();
            does(list, time);
            Typing.Pump();
            // A press on a heading comes to something only once it can be no double click's first.
            Thread.Sleep(SystemInformation.DoubleClickTime + 50);
            Typing.Pump();
            if (!tells)
            {
                continue;
            }
            Program.Tell($"{view} by {by}, {time}", $"{list.Groups[0].CollapsedState}, state {State(list)}, at {list.FocusedItem?.Index ?? -1} of {SendMessageW(list.Handle, FocusedGroup, 0, 0)}, heard {string.Join(' ', heard)}; items {Items(list)}");
        }
        form.Controls.Clear();
    }

    private static void Do(ListView list, string by)
    {
        const int Down = 0x2, Up = 0x4;
        const uint Arrow = 0x40000000;
        RECT heading = new() { Top = 1 };
        SendMessageW(list.Handle, GetGroupRect, Number(list, 0), (nint)(&heading));
        // A link has no sign of its own: it ends a little before the arrow does.
        int y = (heading.Top + heading.Bottom) / 2, arrow = Enumerable.Range(0, heading.Right).FirstOrDefault(each => (Under(list, each, y) & Arrow) != 0, -1);
        int x = by is "a double click" or "a press on its words" ? heading.Left + 20 : by == "its link" ? arrow - 10 : arrow + 5;
        // All of it at once: with the button down a list waits for it to come up, and hands that wait for the list would wait for ever.
        Typing.MoveOver(list.Handle, x, y);
        Clicks.Mouse(Down);
        if (by.EndsWith("beside it", StringComparison.Ordinal))
        {
            Clicks.At(list.Handle, x - 100, y);
        }
        Clicks.Mouse(Up);
        if (by == "a double click")
        {
            Clicks.Mouse(Down);
            Clicks.Mouse(Up);
        }
    }

    private static void Draw(ListView list, string path)
    {
        using Bitmap taken = new(list.Width, list.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(taken))
        {
            nint context = g.GetHdc();
            PrintWindow(list.Handle, context, 2);
            g.ReleaseHdc(context);
        }
        taken.Save(path, ImageFormat.Png);
    }
}
