using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What the boxes one types and chooses in do inside a toolbar and inside an open menu, by the system's own keys and mouse (SendInput): the text, the row chosen,
/// whether the list and the menu are open, which control has the keys, and the events in their order.</summary>
internal static class StripBoxes
{
    private const int Apart = 700;

    /// <summary>Until a list or a menu has opened.</summary>
    private const int Opens = 120;

    public static void Ask()
    {
        using Form form = new() { Text = "Strip boxes", StartPosition = FormStartPosition.Manual, Location = new Point(200, 120), ClientSize = new Size(600, 360), TopMost = true };
        ToolStrip tools = new() { Name = "tools", GripStyle = ToolStripGripStyle.Hidden };
        ToolStripButton push = new("Push") { Name = "push" }, last = new("Last") { Name = "last" };
        ToolStripComboBox typed = Combo("typed", ComboBoxStyle.DropDown), only = Combo("only", ComboBoxStyle.DropDownList), within = Combo("within", ComboBoxStyle.DropDownList);
        ToolStripTextBox find = Find("find"), inside = Find("inside");
        tools.Items.AddRange([push, typed, only, find, last]);
        MenuStrip menu = new() { Name = "menu" };
        ToolStripMenuItem view = new("&View") { Name = "view" }, plain = new("&Plain") { Name = "plain" }, after = new("&After") { Name = "after" };
        view.DropDownItems.AddRange([plain, within, inside, after]);
        menu.Items.Add(view);
        TextBox text = new() { Name = "text", Bounds = new Rectangle(10, 200, 150, 23) };
        form.Controls.AddRange([text, tools, menu]);
        form.MainMenuStrip = menu;
        Hears(text);
        view.DropDownOpened += (_, _) => Log.Add("opens:view");
        view.DropDownClosed += (_, _) => Log.Add("closes:view");
        foreach (ToolStripItem each in new ToolStripItem[] { push, last, plain, after })
        {
            each.Click += (_, _) => Log.Add($"does:{each.Name}");
        }
        form.Show();
        form.Activate();
        string Stands() => $"'{typed.Text}' {typed.SelectedIndex}{Is(typed)} '{only.Text}' {only.SelectedIndex}{Is(only)} '{find.Text}' menu {(view.DropDown.Visible ? "open" : "closed")} '{within.Text}' {within.SelectedIndex}{Is(within)} '{inside.Text}' keys {Keyed(form, typed, only, find, within, inside)}";
        On(text, Stands);
        InBar(typed, only, find, last, text);
        text.Focus();
        InMenu(view, within, inside, after);
    }

    private static string Is(ToolStripComboBox combo) => combo.DroppedDown ? " open" : "";

    private static string Keyed(Form form, params ToolStripControlHost[] hosts) => hosts.FirstOrDefault(host => host.Control.ContainsFocus)?.Name ?? (form.ContainsFocus ? form.ActiveControl?.Name ?? "the form" : "none");

    private static ToolStripComboBox Combo(string name, ComboBoxStyle style)
    {
        ToolStripComboBox made = new() { Name = name, DropDownStyle = style, AutoSize = false, Width = 90 };
        made.Items.AddRange(["Apple", "Banana", "Cherry", "Date"]);
        Hears(made.ComboBox);
        made.ComboBox.Name = name;
        made.DropDown += (_, _) => Log.Add($"opens:{name}");
        made.DropDownClosed += (_, _) => Log.Add($"closes:{name}");
        made.SelectedIndexChanged += (_, _) => Log.Add($"index:{made.SelectedIndex}");
        made.ComboBox.SelectionChangeCommitted += (_, _) => Log.Add($"committed:{made.SelectedIndex}");
        made.TextChanged += (_, _) => Log.Add($"text:{made.Text}");
        return made;
    }

    private static ToolStripTextBox Find(string name)
    {
        ToolStripTextBox made = new() { Name = name, AutoSize = false, Width = 80 };
        Hears(made.TextBox);
        made.TextBox.Name = name;
        made.TextChanged += (_, _) => Log.Add($"text:{made.Text}");
        return made;
    }

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void PressOn(ToolStripControlHost box, int across = 8)
    {
        Typing.MoveOver(box.Control.Handle, across, box.Control.Height / 2);
        Press();
        Typing.Pump(Opens);
    }

    private static void PressOn(ToolStripItem item)
    {
        Typing.MoveOver(item.Owner!.Handle, item.Bounds.X + 12, item.Bounds.Y + (item.Height / 2));
        Press();
        Typing.Pump(Opens);
    }

    private static void OnRow(ToolStripComboBox combo, int row)
    {
        Combos.OverRow(combo.ComboBox, row);
        Press();
        Typing.Pump(Opens);
    }

    private static void InBar(ToolStripComboBox typed, ToolStripComboBox only, ToolStripTextBox find, ToolStripButton last, TextBox text)
    {
        Alone("a press on the arrow of one typed in", () => PressOn(typed, typed.Width - 6));
        Step("a press on its second row", () => OnRow(typed, 1));
        Step("Down, closed", Down);
        Step("a letter typed", () => Typing.Type("x"));
        Step("F4", F4);
        Step("Down and Enter", Down, Enter);
        Step("Alt and Down", () => Typing.Key(Down, Alt));
        Step("Escape", Escape);
        Step("Escape, closed", Escape);
        typed.Focus();
        Step("Tab", Tab);
        Alone("a press on one only chosen in", () => PressOn(only));
        Step("the wheel over its list", () => { Combos.OverRow(only.ComboBox, 1); Typing.Turn(-120); });
        Step("a press on its third row", () => OnRow(only, 2));
        Step("a letter of a row", () => Typing.Type("a"));
        Step("Down, and Up twice", Down, Up, Up);
        Alone("a press on it, and one beside it", () => { PressOn(only); Typing.MoveOver(text.Handle, 20, 8); Press(); });
        Alone("a press on it, and one on a button of the bar", () => { PressOn(only); PressOn(last); });
        Alone("a press on the text box", () => PressOn(find));
        Step("typed", () => Typing.Type("ab"));
        Step("Enter", Enter);
        Step("Left, and Tab", Left, Tab);
        Alone("a press on the text box again", () => PressOn(find));
        Step("Escape in it", Escape);
    }

    private static void InMenu(ToolStripMenuItem view, ToolStripComboBox within, ToolStripTextBox inside, ToolStripMenuItem after)
    {
        Alone("a press on the menu", () => PressOn(view));
        Step("a press on the one in it", () => PressOn(within, within.Width - 6));
        Step("a press on its second row, in the menu", () => OnRow(within, 1));
        Step("Down in it", Down);
        Step("a press on the text box in it", () => PressOn(inside));
        Step("typed, in the menu", () => Typing.Type("cd"));
        Step("Back", Back);
        Step("Enter, in the menu", Enter);
        Step("Escape, in the menu", Escape);
        Step("Escape again", Escape);
        Alone("a press on the menu again", () => PressOn(view));
        Step("Down twice", Down, Down);
        Step("F4, in the menu", F4);
        Step("Down and Enter, in the menu", Down, Enter);
        Step("Down past them", Down, Down);
        Alone("a press on the last of it", () => { if (!view.DropDown.Visible) { PressOn(view); } PressOn(after); });
    }
}
