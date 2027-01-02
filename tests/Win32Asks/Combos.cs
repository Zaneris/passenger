using System.Globalization;
using System.Runtime.InteropServices;
using static Win32Asks.Native;
using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What Windows Forms' combo boxes hold, choose, open and tell their program of as a person uses them by the system's own keys and mouse (SendInput):
/// after each step the text, what of it is chosen, the row chosen, whether its list is open with the row lit in it, and the events in their order.</summary>
internal static unsafe class Combos
{
    private const int Apart = 700, LettersApart = 3000;

    /// <summary>How long a list takes to have come up, or a mouse to be let go of over one that has.</summary>
    private const int Settled = 60;

    /// <summary>Until a list the mouse is held beside has come to its end.</summary>
    private const int Long = 200;

    /// <summary>COMBOBOXINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Described
    {
        public uint Size;
        public RECT Item, Button;
        public uint ButtonState;
        public nint Combo, Edit, List;
    }

    public static void Ask()
    {
        using Form form = new() { Text = "Combos", StartPosition = FormStartPosition.Manual, Location = new Point(200, 120), ClientSize = new Size(560, 330), TopMost = true };
        Button agrees = new() { Name = "agrees", Text = "OK", Bounds = new Rectangle(10, 290, 75, 25) }, cancels = new() { Name = "cancels", Text = "Cancel", Bounds = new Rectangle(95, 290, 75, 25) };
        ComboBox typed = new() { Name = "typed", Bounds = new Rectangle(10, 10, 120, 23) };
        ComboBox only = new() { Name = "only", Bounds = new Rectangle(140, 10, 120, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        ComboBox simple = new() { Name = "simple", Bounds = new Rectangle(270, 10, 120, 110), DropDownStyle = ComboBoxStyle.Simple };
        ComboBox few = new() { Name = "few", Bounds = new Rectangle(400, 10, 120, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        ComboBox empty = new() { Name = "empty", Bounds = new Rectangle(10, 130, 120, 23) };
        ComboBox filled = new() { Name = "filled", Bounds = new Rectangle(140, 130, 120, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        ComboBox drawn = new() { Name = "drawn", Bounds = new Rectangle(270, 130, 120, 23), DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawVariable };
        ComboBox finds = new() { Name = "finds", Bounds = new Rectangle(140, 160, 120, 23), DropDownStyle = ComboBoxStyle.DropDownList, AutoCompleteSource = AutoCompleteSource.ListItems, AutoCompleteMode = AutoCompleteMode.Append };
        ComboBox large = new() { Name = "large", Bounds = new Rectangle(270, 160, 120, 23), DropDownWidth = 200, MaxDropDownItems = 4 };
        ComboBox high = new() { Name = "high", Bounds = new Rectangle(400, 160, 120, 23), DropDownHeight = 200, IntegralHeight = false };
        ComboBox many = new() { Name = "many", Bounds = new Rectangle(10, 190, 120, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        ComboBox several = new() { Name = "several", Bounds = new Rectangle(140, 190, 120, 23) };
        ComboBox[] all = [typed, only, simple, few, empty, filled, drawn, finds, large, high, many, several];
        form.Controls.AddRange([.. all, agrees, cancels]);
        (form.AcceptButton, form.CancelButton) = (agrees, cancels);
        agrees.Click += (_, _) => Log.Add("agreed");
        cancels.Click += (_, _) => Log.Add("cancelled");
        drawn.MeasureItem += (_, asked) => asked.ItemHeight = asked.Index % 2 == 0 ? 15 : 30;
        foreach (ComboBox each in all)
        {
            Hears(each);
            each.DropDown += (_, _) => Log.Add("opens");
            each.DropDownClosed += (_, _) => Log.Add("closes");
            each.SelectedIndexChanged += (_, _) => Log.Add($"index:{each.SelectedIndex}");
            each.SelectionChangeCommitted += (_, _) => Log.Add($"committed:{each.SelectedIndex}");
            each.TextChanged += (_, _) => Log.Add($"text:{each.Text}");
            each.TextUpdate += (_, _) => Log.Add("update");
            each.Items.AddRange(each == empty || each == filled ? [] : each == few ? ["One", "Two", "Three"] : each == many || each == several ? [.. Enumerable.Range(1, 60).Select(row => $"Row {row}")] : Fruits);
        }
        filled.DropDown += (_, _) =>
        {
            filled.Items.Clear();
            filled.Items.AddRange(["One", "Two", "Three", "Four"]);
        };
        form.Show();
        form.Activate();
        Typed(typed, few);
        Only(only);
        Simple(simple);
        Few(few, typed);
        Kinds(empty, filled, drawn, large, high);
        Finds(finds);
        Many(many, several);
        Asked(only, 0x14C, 0x14D, 0x158);
        Asked(typed, 0x14C, 0x14D, 0x158);
        Below(form, typed);
        Codes heard = new();
        heard.AssignHandle(form.Handle);
        foreach (ComboBox each in new[] { typed, only, simple })
        {
            Coded(each, few);
        }
        heard.ReleaseHandle();
    }

    /// <summary>What a box tells its holder as the keys come and go, by the numbers of what it tells (CBN_).</summary>
    private static void Coded(ComboBox combo, Control beside)
    {
        beside.Focus();
        Now(combo);
        beside.Focus();
        Step("the keys come, by its codes", () => combo.Focus());
        Step("the keys go, by its codes", () => beside.Focus());
        combo.Focus();
        Step("another row by a key, and the keys go, by its codes", () => { Typing.Key(Down); beside.Focus(); });
        if (combo.DropDownStyle != ComboBoxStyle.Simple)
        {
            combo.Focus();
            Step("opened, and the keys go, by its codes", () => { combo.DroppedDown = true; Typing.Pump(Settled); beside.Focus(); });
        }
    }

    /// <summary>A form's messages, of which what its boxes tell it is kept.</summary>
    private sealed class Codes : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            const int Command = 0x111;
            if (m.Msg == Command && FromHandle(m.LParam) is not null && Control.FromHandle(m.LParam) is ComboBox)
            {
                Log.Add($"code:{(m.WParam >> 16) & 0xFFFF}");
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>What a program's own messages find, which Windows Forms never sends: a row that begins with words, the same chosen, and one that is them whole.</summary>
    private static void Asked(ComboBox combo, uint begins, uint chooses, uint whole)
    {
        Now(combo);
        combo.SelectedIndex = 0;
        foreach ((string how, uint message, int after, string words) in new[]
        {
            ("begins, from the top", begins, -1, "bl"), ("begins, behind a row", begins, 3, "bl"), ("begins, round again", begins, 19, "BLACK"), ("begins with none", begins, -1, "zz"), ("begins with nothing", begins, 2, ""), ("whole", whole, -1, "lime"),
            ("whole, a part", whole, -1, "lim"), ("chosen", chooses, -1, "me"), ("chosen again", chooses, 15, "me"), ("chosen, none", chooses, -1, "zz"),
        })
        {
            Step($"a row found by the program: {how}", () => { fixed (char* text = words) { Log.Add($"{SendMessageW(combo.Handle, message, after, (nint)text)}"); } });
        }
    }

    /// <summary>The window of its list.</summary>
    internal static nint ListOf(ComboBox combo) => Of(combo).List;

    private static Described Of(ComboBox combo)
    {
        Described into = new() { Size = (uint)sizeof(Described) };
        GetComboBoxInfo(combo.Handle, &into);
        return into;
    }

    private static string Stands(ComboBox combo)
    {
        const uint Current = 0x188, First = 0x18E;
        nint list = Of(combo).List;
        string open = combo.DroppedDown ? $"open at {SendMessageW(list, Current, 0, 0)} from {SendMessageW(list, First, 0, 0)}" : "closed";
        return string.Create(CultureInfo.InvariantCulture, $"'{combo.Text}' chosen {(combo.DropDownStyle == ComboBoxStyle.DropDownList ? "" : $"{combo.SelectionStart}+{combo.SelectionLength} ")}row {combo.SelectedIndex} {open}{(combo.Focused ? "" : " no keys")}");
    }

    private static void Now(ComboBox combo)
    {
        On(combo, () => Stands(combo));
        Typing.Pump();
    }

    /// <summary>Where its list is, from its own corner.</summary>
    private static string Place(ComboBox combo)
    {
        RECT at;
        nint list = Of(combo).List;
        if (IsWindowVisible(list) == 0 || GetWindowRect(list, &at) == 0)
        {
            return "none";
        }
        Point corner = combo.PointToScreen(Point.Empty);
        RECT inner;
        GetClientRect(list, &inner);
        return $"{at.Left - corner.X},{at.Top - corner.Y} {at.Right - at.Left}x{at.Bottom - at.Top} within {inner.Right}x{inner.Bottom}";
    }

    private static void OverArrow(ComboBox combo) => Typing.MoveOver(combo.Handle, combo.Width - 9, 11);

    /// <summary>On a row that shows in its open list, counted from the first that does.</summary>
    internal static void OverRow(ComboBox combo, int row)
    {
        const uint Height = 0x1A1;
        nint list = Of(combo).List;
        Typing.MoveOver(list, 30, (int)((SendMessageW(list, Height, 0, 0) * row) + 7));
    }

    private static void Open(ComboBox combo)
    {
        combo.DroppedDown = true;
        Typing.Pump(Settled);
        Log.Clear();
    }

    private static void Close(ComboBox combo)
    {
        combo.DroppedDown = false;
        Typing.Pump();
        Log.Clear();
    }

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void Typed(ComboBox typed, ComboBox few)
    {
        Now(few);
        On(few, () => Stands(typed));
        Step("the keys come by Tab", () => { typed.Text = "before"; Log.Clear(); Typing.Key(Tab, Shift); Typing.Key(Tab, Shift); Typing.Key(Tab, Shift); });
        Now(typed);
        typed.Text = string.Empty;
        Step("typed", () => Typing.Type("lime"));
        Step("Down, its text a row's", Down);
        Step("Down", Down);
        Step("Up", Up);
        Step("PageDown", PageDown);
        Step("PageUp", PageUp);
        Step("Home", Home);
        Step("End", End);
        Step("a letter behind it", () => Typing.Type("s"));
        Step("Down, its text no row's", Down);
        Step("Backspace on what is chosen", Back);
        Step("Down with nothing in it", Down);
        Step("Up at the first row", Up);
        Step("Enter while it is closed", Enter);
        Step("Escape while it is closed", Escape);
        Step("F4", F4);
        Step("where its list is", () => Log.Add(Place(typed)));
        Step("Down in it", Down);
        Step("PageDown in it", PageDown);
        Step("End in it", End);
        Step("Escape in it", Escape);
        Step("Alt+Down", () => Typing.Key(Down, Alt));
        Step("Down twice in it", Down, Down);
        Step("Enter in it", Enter);
        Step("F4 again", F4);
        Step("Down and F4", Down, F4);
        Step("Alt+Down again", () => Typing.Key(Down, Alt));
        Step("Down and Alt+Up", () => { Typing.Key(Down); Typing.Key(Up, Alt); });
        Step("typed with its list open", () => { typed.Text = string.Empty; Open(typed); Typing.Type("bl"); });
        Step("Down after that", Down);
        Step("Escape after that", Escape);
        Step("a row's words typed, then opened", () => { typed.Text = string.Empty; Typing.Type("man"); Typing.Key(F4); });
        Step("Enter there with nothing done", Enter);
        Step("opened, a row down, and Tab", () => { typed.Focus(); Typing.Pump(); Log.Clear(); Typing.Key(F4); Typing.Key(Down); Typing.Key(Tab); });
        Now(typed);
        typed.SelectedIndex = 2;
        Step("a press on its arrow", () => { OverArrow(typed); Press(); Typing.Pump(Settled); });
        Step("the mouse over the fourth shown", () => OverRow(typed, 3));
        Step("the mouse beside it", () => Typing.MoveOver(typed.Handle, 60, -30));
        Step("a press on the second shown", () => { OverRow(typed, 1); Press(); });
        Alone("a press on its arrow, and on it again", () => { OverArrow(typed); Press(); Typing.Pump(Settled); Thread.Sleep(Apart); Press(); });
        Alone("pressed on its arrow and held", () => { OverArrow(typed); Typing.Button(LeftDown); Typing.Pump(Settled); });
        Step("dragged into its list", () => { OverRow(typed, 2); Typing.Pump(); OverRow(typed, 3); });
        Step("let go there", () => Typing.Button(LeftUp));
        Alone("a press on its text while it is open", () => { Open(typed); Typing.MoveOver(typed.Handle, 40, 11); Press(); });
        Close(typed);
        Alone("two presses on its text", () => { typed.Focus(); Typing.MoveOver(typed.Handle, 20, 11); Press(); Press(); });
        Alone("a press beside its list", () => { Open(typed); Typing.MoveOver(few.Handle, 20, 11); Press(); });
        Step("another press there", () => { Typing.Pump(Settled); Thread.Sleep(Apart); Press(); });
        Close(few);
        Now(typed);
        Step("the wheel while it is closed", () => { Typing.MoveOver(typed.Handle, 40, 11); Typing.Turn(-120); });
        Step("the wheel back", () => Typing.Turn(120));
        Step("the wheel over its list", () => { Open(typed); OverRow(typed, 2); Typing.Turn(-120); });
        Step("its bar's lower arrow", () => { RECT inner; GetClientRect(Of(typed).List, &inner); (int right, int foot) = (inner.Right, inner.Bottom); nint list = Of(typed).List; Clicks.Hand(() => { Typing.MoveOver(list, right + 8, foot - 5); Press(); }); });
        Step("Escape after the wheel and the bar", Escape);
        Step("opened by the program", () => typed.DroppedDown = true);
        Step("closed by the program", () => typed.DroppedDown = false);
        Step("chosen by the program while it is open", () => { Open(typed); typed.SelectedIndex = 9; });
        Step("Enter there", Enter);
        Step("the keys go while it is open", () => { Open(typed); few.Focus(); });
    }

    private static void Only(ComboBox only)
    {
        Now(only);
        Step("Down with none chosen", Down);
        Step("Down", Down);
        Step("Right", Right);
        Step("Left", Left);
        Step("Up at the first", () => { Typing.Key(Home); Log.Clear(); Typing.Key(Up); });
        Step("PageDown", PageDown);
        Step("End", End);
        Step("Home", Home);
        Step("Space", Space);
        Step("Enter while it is closed", Enter);
        only.DroppedDown = false;
        only.Focus();
        Thread.Sleep(LettersApart);
        Step("b", () => Typing.Type("b"));
        Step("b again at once", () => Typing.Type("b"));
        Thread.Sleep(LettersApart);
        Step("b l u typed", () => Typing.Type("blu"));
        Thread.Sleep(LettersApart);
        Step("a press on it", () => { Typing.MoveOver(only.Handle, 40, 11); Press(); Typing.Pump(Settled); });
        Step("where its list is", () => Log.Add(Place(only)));
        Step("a letter in it", () => Typing.Type("c"));
        Step("Home in it", Home);
        Step("Right in it", Right);
        Step("Space in it", Space);
        Step("Escape in it", Escape);
        Step("a row chosen by the mouse", () => { Open(only); OverRow(only, 4); Press(); });
        Step("the same row chosen again", () => { int at = only.SelectedIndex; Open(only); int top = (int)SendMessageW(Of(only).List, 0x18E, 0, 0); OverRow(only, at - top); Press(); });
        Alone("a press on it twice", () => { Typing.MoveOver(only.Handle, 40, 11); Press(); Press(); Typing.Pump(Settled); });
        Close(only);
        Step("opened, over a row, and Enter", () => { Open(only); OverRow(only, 1); Typing.Key(Enter); });
        Step("opened, over a row, and Escape", () => { Open(only); OverRow(only, 2); Typing.Key(Escape); });
        Step("opened, and dragged below its list", () => { Open(only); OverRow(only, 2); Typing.Button(LeftDown); OverRow(only, 12); Typing.Pump(Long); });
        Step("let go there", () => Typing.Button(LeftUp));
        Close(only);
        Step("the wheel while it is closed", () => { only.SelectedIndex = 4; Log.Clear(); Typing.MoveOver(only.Handle, 40, 11); Typing.Turn(-120); });
        Step("the wheel twice", () => { Typing.Turn(-120); Typing.Turn(-120); });
        Step("the right button", () => Press(RightDown, RightUp));
    }

    private static void Simple(ComboBox simple)
    {
        Step("a press on a row of one without the keys", () => { Typing.MoveOver(Of(simple).List, 30, 22); Press(); });
        simple.SelectedIndex = -1;
        Now(simple);
        Step("typed", () => Typing.Type("ma"));
        Step("Down", Down);
        Step("Down again", Down);
        Step("PageDown", PageDown);
        Step("F4", F4);
        nint list = Of(simple).List;
        Step("a press on a row", () => { Typing.MoveOver(list, 30, 22); Press(); });
        Alone("two presses on another", () => { Typing.MoveOver(list, 30, 37); Press(); Press(); });
        Alone("pressed on one and dragged over two more", () => { Typing.MoveOver(list, 30, 7); Typing.Button(LeftDown); Typing.MoveOver(list, 30, 37); Typing.Button(LeftUp); });
        Step("a letter after it", () => Typing.Type("x"));
    }

    private static void Few(ComboBox few, ComboBox typed)
    {
        Now(few);
        few.SelectedIndex = 0;
        Step("PageDown", PageDown);
        Step("Down at the last", Down);
        Step("the wheel up twice", () => { Typing.MoveOver(few.Handle, 40, 11); Typing.Turn(120); Typing.Turn(120); });
        Step("opened", F4);
        Step("where its list is", () => Log.Add(Place(few)));
        Step("a letter in it", () => Typing.Type("t"));
        Step("closed by F4", F4);
        Step("opened, and its rows put anew", () => { Open(few); few.Items.Clear(); few.Items.AddRange(["Four", "Five"]); });
        Step("Down there", Down);
        Step("Enter there", Enter);
        Step("the row chosen removed", () => few.Items.RemoveAt(few.SelectedIndex));
        Step("off", () => few.Enabled = false);
        few.Enabled = true;
        typed.Focus();
    }

    private static void Kinds(ComboBox empty, ComboBox filled, ComboBox drawn, ComboBox large, ComboBox high)
    {
        Now(empty);
        Step("Down with no rows", Down);
        Step("opened with no rows", F4);
        Step("where its list is", () => Log.Add(Place(empty)));
        Step("closed", Escape);
        Now(filled);
        Step("opened by F4, which fills it", F4);
        Step("where its list is", () => Log.Add(Place(filled)));
        Step("Down and Enter", Down, Enter);
        Step("opened and filled again", F4);
        Step("Escape", Escape);
        Now(drawn);
        Step("Down twice", Down, Down);
        Step("opened", F4);
        Step("where its list is", () => Log.Add(Place(drawn)));
        Step("a press on its third row", () => { Typing.MoveOver(Of(drawn).List, 30, 52); Press(); });
        Typing.MoveOver(large.Handle, 60, -120);
        Now(large);
        Step("opened", F4);
        Step("where its list is", () => Log.Add(Place(large)));
        Step("closed", F4);
        Now(high);
        Step("opened", F4);
        Step("where its list is", () => Log.Add(Place(high)));
        Step("closed", F4);
    }

    /// <summary>One that finds a row by several letters typed one after another.</summary>
    private static void Finds(ComboBox finds)
    {
        Now(finds);
        Step("b l u typed", () => Typing.Type("blu"));
        Thread.Sleep(LettersApart);
        Step("c", () => Typing.Type("c"));
        Step("c again at once", () => Typing.Type("c"));
    }

    /// <summary>More rows than their lists show.</summary>
    private static void Many(ComboBox many, ComboBox several)
    {
        Now(many);
        many.SelectedIndex = 40;
        Step("PageUp", PageUp);
        Step("opened", F4);
        // Whether that is under the box or over it is the screen's affair.
        Step("how large its list is", () => Log.Add(Place(many)[Place(many).IndexOf(' ', StringComparison.Ordinal)..]));
        Step("Down in it", Down);
        Step("PageDown in it", PageDown);
        Step("PageUp in it", PageUp);
        Step("Home in it", Home);
        Step("End in it", End);
        // Windows passes over the first notch once the mouse has come there.
        OverRow(many, 3);
        Typing.Turn(120);
        Typing.Key(End);
        Step("the wheel three times in it", () => { Typing.Turn(120); Typing.Turn(120); Typing.Turn(120); });
        Step("the wheel down in it", () => Typing.Turn(-120));
        Step("its bar's upper arrow", () => { nint list = Of(many).List; RECT inner; GetClientRect(list, &inner); int right = inner.Right; Clicks.Hand(() => { Typing.MoveOver(list, right + 8, 5); Press(); }); });
        Step("a press on its third shown", () => { OverRow(many, 2); Press(); });
        Step("opened near its end", () => { many.SelectedIndex = 58; Log.Clear(); Typing.Key(F4); });
        Step("Escape", Escape);
        Now(several);
        Step("typed, then opened", () => { Typing.Type("row 3"); Typing.Key(F4); });
        Step("typed on in it", () => { Typing.Key(Back); Typing.Type("row 5"); });
        Step("Enter in it", Enter);
        Step("a part typed in it, and Escape", () => { several.SelectedIndex = 1; Open(several); Typing.Key(Back); Typing.Type("row 4"); Typing.Key(Back); Typing.Key(Escape); });
        Step("what no row begins with typed in it, and Escape", () => { several.SelectedIndex = 1; Open(several); Typing.Key(Back); Typing.Type("xy"); Typing.Key(Escape); });
        Step("a row typed in it, and Tab", () => { several.SelectedIndex = 1; Open(several); Typing.Key(Back); Typing.Type("row 7"); Typing.Key(Tab); });
        Now(several);
        Step("opened, over a row, and Enter", () => { several.SelectedIndex = 4; Open(several); OverRow(several, 2); Typing.Key(Enter); });
        Step("opened, over a row, and Down", () => { Open(several); OverRow(several, 4); Typing.Key(Down); });
        Step("Escape after that", Escape);
    }

    /// <summary>With no room under it, its list stands over it.</summary>
    private static void Below(Form form, ComboBox typed)
    {
        form.Location = new Point(200, Screen.PrimaryScreen!.WorkingArea.Bottom - 60);
        Now(typed);
        Step("opened at the screen's foot", F4);
        Step("where its list is there", () => Log.Add(Place(typed)));
        Step("closed there", F4);
    }
}
