using System.Globalization;
using static Win32Asks.Lists;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What Windows puts behind what is typed in a text box or a combo box that is to complete it (AutoCompleteMode), and the list of words under it, as a
/// person goes on by the system's own keys (SendInput). It does so in its own time, so of the events only what they come to is told, not when the keys came.</summary>
internal static unsafe class Completes
{
    /// <summary>How long the words take to come.</summary>
    private const int Settled = 60;

    private static readonly string[] Words = ["pear", "Peach", "plum", "apple", "Pineapple", "PEACH", "Papaya", "pea", "grape", "date", "peanut", "pepper", "persimmon", "pomelo", "pomegranate", "prune", "passion fruit"];

    /// <summary>What a thing told of without its keys: when those come beside it differs from one time to the next.</summary>
    private static readonly string[] Keys = ["update", "up:", "down:", "press:", "click", "mouse"];

    public static void Ask()
    {
        using Form form = new() { Text = "Completes", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 300), TopMost = true };
        Button agrees = new() { Name = "agrees", Text = "OK", Bounds = new Rectangle(10, 260, 75, 25) }, cancels = new() { Name = "cancels", Text = "Cancel", Bounds = new Rectangle(95, 260, 75, 25) };
        TextBox adds = Made("adds", 10, 10, AutoCompleteMode.Append), lists = Made("lists", 140, 10, AutoCompleteMode.Suggest), both = Made("both", 270, 10, AutoCompleteMode.SuggestAppend);
        ComboBox appends = Chooses("appends", 10, 40, AutoCompleteMode.Append), suggests = Chooses("suggests", 140, 40, AutoCompleteMode.SuggestAppend);
        TextBox none = new() { Name = "none", Bounds = new Rectangle(270, 40, 120, 23), AutoCompleteSource = AutoCompleteSource.CustomSource, AutoCompleteMode = AutoCompleteMode.SuggestAppend };
        form.Controls.AddRange([adds, lists, both, appends, suggests, none, agrees, cancels]);
        (form.AcceptButton, form.CancelButton) = (agrees, cancels);
        agrees.Click += (_, _) => Log.Add("agreed");
        cancels.Click += (_, _) => Log.Add("cancelled");
        foreach (Control each in form.Controls)
        {
            each.TextChanged += (_, _) => Log.Add($"text:{each.Text}");
            each.Enter += (_, _) => Log.Add($"enter:{each.Name}");
            each.Leave += (_, _) => Log.Add($"leave:{each.Name}");
        }
        foreach (ComboBox each in new[] { appends, suggests })
        {
            each.SelectedIndexChanged += (_, _) => Log.Add($"index:{each.SelectedIndex}");
            each.SelectionChangeCommitted += (_, _) => Log.Add($"committed:{each.SelectedIndex}");
            each.DropDown += (_, _) => Log.Add("opens");
            each.DropDownClosed += (_, _) => Log.Add("closes");
        }
        form.Show();
        form.Activate();
        foreach (Control each in new Control[] { adds, lists, both, appends, suggests })
        {
            Goes(each);
        }
        Mice(lists);
        On(none, () => Stands(none));
        Asked("typed where there are no words", () => Typing.Type("p"));
        Asked("words given since", () => { none.AutoCompleteCustomSource.AddRange(["papaya", "plum"]); none.Clear(); Typing.Pump(Settled); Log.Clear(); Typing.Type("p"); });
    }

    private static TextBox Made(string name, int x, int y, AutoCompleteMode mode)
    {
        TextBox made = new() { Name = name, Bounds = new Rectangle(x, y, 120, 23) };
        made.AutoCompleteCustomSource.AddRange(Words);
        (made.AutoCompleteSource, made.AutoCompleteMode) = (AutoCompleteSource.CustomSource, mode);
        return made;
    }

    private static ComboBox Chooses(string name, int x, int y, AutoCompleteMode mode)
    {
        ComboBox made = new() { Name = name, Bounds = new Rectangle(x, y, 120, 23) };
        made.Items.AddRange(Fruits);
        (made.AutoCompleteSource, made.AutoCompleteMode) = (AutoCompleteSource.ListItems, mode);
        return made;
    }

    private static (int Start, int Length) ChosenIn(Control each) => each is TextBox box ? (box.SelectionStart, box.SelectionLength) : each is ComboBox combo ? (combo.SelectionStart, combo.SelectionLength) : default;

    private static string Stands(Control each)
    {
        (int start, int length) = ChosenIn(each);
        return string.Create(CultureInfo.InvariantCulture, $"'{each.Text}' chosen {start}+{length}{(each is ComboBox combo ? $" row {combo.SelectedIndex}" : "")} {Listed(each)}{(each.Focused ? "" : " no keys")}");
    }

    /// <summary>The window its words are listed in, where it is from the box, and how many there are.</summary>
    private static string Listed(Control box)
    {
        const uint Root = 2, Child = 5;
        (uint count, uint next, nint from) = (0x1004, 0x100C, -1);
        const nint Chosen = 2;
        char* name = stackalloc char[64];
        for (nint top = GetWindow(GetAncestor(box.Handle, Root), 0); top != 0; top = GetWindow(top, 2))
        {
            int length = GetClassNameW(top, name, 64);
            RECT at;
            if (new string(name, 0, length) != "Auto-Suggest Dropdown" || IsWindowVisible(top) == 0 || GetWindowRect(top, &at) == 0)
            {
                continue;
            }
            // Windows' has a list view in it; here it is a list box.
            nint list = GetWindow(top, Child);
            while (list != 0 && !Windows.ClassOf(list).Contains("SysListView32", StringComparison.Ordinal) && !Windows.ClassOf(list).Contains("ComboLBox", StringComparison.Ordinal))
            {
                list = GetWindow(list, 2);
            }
            if (Windows.ClassOf(list).Contains("ComboLBox", StringComparison.Ordinal))
            {
                (count, next, from) = (0x18B, 0x188, 0);
            }
            Point corner = box.PointToScreen(Point.Empty);
            return $"listed {SendMessageW(list, count, 0, 0)} at {SendMessageW(list, next, from, from == 0 ? 0 : Chosen)} {at.Left - corner.X},{at.Top - corner.Y} {at.Right - at.Left} wide";
        }
        return "none listed";
    }

    private static void Asked(string asked, Action does) => Step(asked, () =>
    {
        does();
        Typing.Pump(Settled);
        Log.RemoveAll(each => Keys.Any(key => each.StartsWith(key, StringComparison.Ordinal)));
        // The same text told of several times in a row is how it is put there, not what comes of it.
        string[] once = [.. Log.Where((each, at) => at == 0 || each != Log[at - 1])];
        Log.Clear();
        Log.AddRange(once);
    });

    private static void Goes(Control box)
    {
        On(box, () => Stands(box));
        string first = box is ComboBox ? "b" : "p", second = box is ComboBox ? "l" : "e";
        Asked("a letter", () => Typing.Type(first));
        Asked("a second", () => Typing.Type(second));
        Asked("Backspace", () => Typing.Key(Back));
        Asked("the second again", () => Typing.Type(second));
        Asked("Down", () => Typing.Key(Down));
        Asked("Down again", () => Typing.Key(Down));
        Asked("Up", () => Typing.Key(Up));
        Asked("Up twice more", () => { Typing.Key(Up); Typing.Key(Up); });
        Asked("Escape", () => Typing.Key(Escape));
        Asked("Escape again", () => Typing.Key(Escape));
        Asked("anew, and a letter none goes on with", () => { Empty(); Typing.Type(first); Typing.Pump(Settled); Typing.Type("x"); });
        Asked("anew, and Enter", () => { Empty(); Typing.Type(first + second); Typing.Pump(Settled); Typing.Key(Enter); });
        Asked("Enter again", () => Typing.Key(Enter));
        Asked("anew, Down and Enter", () => { Empty(); Typing.Type(first + second); Typing.Pump(Settled); Typing.Key(Down); Typing.Key(Enter); });
        Asked("a letter typed over what is behind it", () => { Empty(); Typing.Type(first); Typing.Pump(Settled); Typing.Key(End); Typing.Key(Left); Typing.Type(second); });
        Asked("all but the whole typed", () => { Empty(); Typing.Type(box is ComboBox ? "blueberr" : "pepper"); });
        Asked("anew, and Tab", () => { Empty(); Typing.Type(first + second); Typing.Pump(Settled); Typing.Key(Tab); });
        box.Focus();
        Asked("the text set", () => box.Text = first);

        void Empty()
        {
            box.Text = string.Empty;
            Typing.Pump(Settled);
            Log.Clear();
        }
    }

    /// <summary>The words' list under the mouse.</summary>
    private static void Mice(TextBox lists)
    {
        On(lists, () => Stands(lists));
        Asked("typed for the mouse", () => { lists.Clear(); Typing.Type("p"); });
        Asked("the mouse over the third", () => Typing.MoveOver(lists.Handle, 30, 63));
        Asked("a press on it", () => Clicks.Hand(() => Press()));
        Asked("typed for a press beside it", () => { lists.Clear(); Typing.Type("p"); });
        Asked("a press beside it", () => { nint handle = lists.Handle; Clicks.Hand(() => { Typing.MoveOver(handle, -40, 150); Press(); }); });
    }
}
