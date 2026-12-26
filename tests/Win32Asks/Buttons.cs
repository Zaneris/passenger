using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What Windows Forms' buttons, check boxes and radio buttons do and tell their program of as a person uses them by the system's own keys and mouse (SendInput): each
/// drawn by Windows Forms and by Windows itself (FlatStyle.System), by its letter, by Tab and the arrows, and let go of beside it.</summary>
internal static class Buttons
{
    private const int Apart = 700;

    public static void Ask()
    {
        foreach (FlatStyle style in new[] { FlatStyle.Standard, FlatStyle.System })
        {
            string kind = style == FlatStyle.System ? "system " : string.Empty;
            using Form form = new() { Text = "Buttons", StartPosition = FormStartPosition.Manual, Location = new Point(200, 120), ClientSize = new Size(560, 300), TopMost = true };
            TextBox text = new() { Name = $"{kind}text", Bounds = new Rectangle(10, 10, 120, 23) };
            Button plain = new() { Name = $"{kind}plain", Text = "&Plain", Bounds = new Rectangle(140, 10, 90, 25) }, off = new() { Name = $"{kind}off", Text = "O&ff", Enabled = false, Bounds = new Rectangle(240, 10, 90, 25) };
            Button agrees = new() { Name = $"{kind}agrees", Text = "&OK", Bounds = new Rectangle(10, 260, 75, 25) }, cancels = new() { Name = $"{kind}cancels", Text = "Cancel", Bounds = new Rectangle(95, 260, 75, 25) };
            CheckBox check = new() { Name = $"{kind}check", Text = "&Check", Bounds = new Rectangle(10, 50, 110, 24) }, three = new() { Name = $"{kind}three", Text = "&Three", ThreeState = true, Bounds = new Rectangle(130, 50, 110, 24) };
            CheckBox itself = new() { Name = $"{kind}itself", Text = "B&y itself", AutoCheck = false, Bounds = new Rectangle(250, 50, 110, 24) }, pressed = new() { Name = $"{kind}pressed", Text = "Pre&ssed", Appearance = Appearance.Button, Bounds = new Rectangle(370, 50, 90, 25) };
            GroupBox group = new() { Name = $"{kind}group", Text = "&Group", Bounds = new Rectangle(10, 90, 260, 110) };
            RadioButton first = new() { Name = $"{kind}first", Text = "First &1", Bounds = new Rectangle(10, 20, 110, 24) }, second = new() { Name = $"{kind}second", Text = "Second &2", Bounds = new Rectangle(10, 48, 110, 24) };
            RadioButton third = new() { Name = $"{kind}third", Text = "Third &3", Bounds = new Rectangle(10, 76, 110, 24), Enabled = false }, last = new() { Name = $"{kind}last", Text = "Last &4", Bounds = new Rectangle(130, 20, 110, 24) };
            group.Controls.AddRange([first, second, third, last]);
            RadioButton alone = new() { Name = $"{kind}alone", Text = "Alone", AutoCheck = false, Bounds = new Rectangle(290, 100, 110, 24) };
            ButtonBase[] all = [plain, off, check, three, itself, pressed, first, second, third, last, alone, agrees, cancels];
            form.Controls.AddRange([text, plain, off, check, three, itself, pressed, group, alone, agrees, cancels]);
            (form.AcceptButton, form.CancelButton) = (agrees, cancels);
            Hears(text);
            foreach (ButtonBase each in all)
            {
                each.FlatStyle = style;
                Hears(each);
                each.Click += (_, _) => Log.Add($"does:{each.Name}");
                each.LostFocus += (_, _) => Log.Add("no keys");
            }
            foreach (CheckBox each in new[] { check, three, itself, pressed })
            {
                each.CheckedChanged += (_, _) => Log.Add($"checked:{each.Checked}");
                each.CheckStateChanged += (_, _) => Log.Add($"state:{each.CheckState}");
            }
            foreach (RadioButton each in new[] { first, second, third, last, alone })
            {
                each.CheckedChanged += (_, _) => Log.Add($"{each.Name}:{each.Checked}");
            }
            form.Show();
            form.Activate();
            Pushes(text, plain, off, agrees);
            foreach (CheckBox each in new[] { check, three, itself, pressed })
            {
                Marks(each);
            }
            Chooses(first, second, last, alone, plain);
        }
    }

    private static string Focus(Form form) => form.ActiveControl is { } with ? $"keys at {(with is ContainerControl inner ? inner.ActiveControl?.Name : with.Name)}" : "keys nowhere";

    private static void Over(Control on, int beside = 0) => Typing.MoveOver(on.Handle, (on.ClientSize.Width / 3) + beside, on.ClientSize.Height / 2);

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void Mouse(Control on)
    {
        Alone("a press on it", () => { Over(on); Press(); });
        Alone("a press held on it", () => { Over(on); Typing.Button(LeftDown); });
        Step("dragged off it", () => Over(on, 400));
        Step("and back", () => Over(on));
        Step("off it again, and let go", () => { Over(on, 400); Typing.Button(LeftUp); });
        Alone("two presses at once", () => { Over(on); Press(); Press(); });
        Alone("the right button on it", () => { Over(on); Press(RightDown, RightUp); });
    }

    private static void Pushes(TextBox text, Button plain, Button off, Button agrees)
    {
        Form form = plain.FindForm()!;
        On(text, () => Focus(form));
        Step("Enter", Enter);
        Step("Escape", Escape);
        Step("Tab", Tab);
        On(plain, () => Focus(form));
        Step("Space held", () => { Typing.Send(Space, up: false); Typing.Pump(); });
        Step("Space let go", () => Typing.Send(Space, up: true));
        Step("Space held and Escape", () => { Typing.Send(Space, up: false); Typing.Key(Escape); Typing.Send(Space, up: true); });
        Step("Space held and Tab", () => { Typing.Send(Space, up: false); Typing.Key(Tab); Typing.Send(Space, up: true); });
        On(plain, () => Focus(form));
        Step("Enter", Enter);
        Step("Escape", Escape);
        Step("a letter", () => Typing.Type("x"));
        Step("its letter without Alt", () => Typing.Type("p"));
        Step("Right", Right);
        Step("Left", Left);
        Step("Tab with Shift", () => Typing.Key(Tab, Shift));
        Step("its letter with Alt", () => Typing.Key('P', Alt));
        Step("a disabled one's letter with Alt", () => Typing.Key('F', Alt));
        Step("OK's letter with Alt", () => Typing.Key('O', Alt));
        Mouse(plain);
        Alone("a press on a disabled one", () => { Over(off); Press(); });
        Step("disabled with the keys in it", () => plain.Enabled = false);
        Step("enabled again", () => plain.Enabled = true);
        Step("done by the program", agrees.PerformClick);
    }

    private static void Marks(CheckBox check)
    {
        Form form = check.FindForm()!;
        On(check, () => $"{check.CheckState} {Focus(form)}");
        Step("Space", Space);
        Step("Space again", Space);
        Step("Space a third time", Space);
        Step("Enter", Enter);
        Step("plus", () => Typing.Type("+"));
        Step("minus", () => Typing.Type("-"));
        Step("Down", Down);
        On(check, () => $"{check.CheckState} {Focus(form)}");
        Step("its letter with Alt", () => Typing.Key(check.Text[check.Text.IndexOf('&') + 1] is var letter ? char.ToUpperInvariant(letter) : ' ', Alt));
        Step("checked by the program", () => check.Checked = !check.Checked);
        Mouse(check);
    }

    private static void Chooses(RadioButton first, RadioButton second, RadioButton last, RadioButton alone, Button plain)
    {
        Form form = first.FindForm()!;
        string Stands() => $"{(first.Checked ? 1 : 0)}{(second.Checked ? 1 : 0)}{(last.Checked ? 1 : 0)}{(alone.Checked ? 1 : 0)} stops {(first.TabStop ? 1 : 0)}{(second.TabStop ? 1 : 0)}{(last.TabStop ? 1 : 0)} {Focus(form)}";
        On(first, Stands);
        Step("the keys in the first", () => { });
        Step("Down", Down);
        Step("Down past a disabled one", Down);
        Step("Down past the end", Down);
        Step("Up before the first", Up);
        Step("Left", Left);
        Step("Right", Right);
        Step("Space", Space);
        Step("Enter", Enter);
        Step("a letter with Alt", () => Typing.Key('2', Alt));
        Step("a letter without it", () => Typing.Type("1"));
        Step("the group's letter with Alt", () => Typing.Key('G', Alt));
        Step("Tab", Tab);
        Step("Tab with Shift", () => Typing.Key(Tab, Shift));
        On(plain, Stands);
        Step("chosen by the program", () => last.Checked = true);
        Step("Tab until in the group", () => { for (int i = 0; i < 6 && form.ActiveControl != last; i++) { Typing.Key(Tab); Typing.Pump(); } Log.Clear(); });
        On(second, Stands);
        Mouse(second);
        On(alone, Stands);
        Step("Space in one that doesn't choose itself", Space);
        Alone("a press on it", () => { Over(alone); Press(); });
    }
}
