namespace Win32Asks;

/// <summary>Which of the messages every window gets each control of Windows Forms hears while its window is made, alone and in a form that shows: Windows Forms takes some of them for a sign, as that it is shown.</summary>
internal static class Making
{
    private static readonly List<string> Heard = [];

    private static readonly Dictionary<int, string> Names = new()
    {
        [0x1] = "create", [0x3] = "move", [0x5] = "size", [0x18] = "show", [0x24] = "minmax", [0x46] = "placing", [0x47] = "placed", [0x7C] = "restyling", [0x7D] = "restyled", [0x81] = "nccreate", [0x83] = "nccalc", [0x30] = "font", [0x210] = "parent",
    };

    private static void Hear(ref Message message)
    {
        if (Names.TryGetValue(message.Msg, out string? name))
        {
            Heard.Add(message.Msg == 0x18 ? $"{name} {message.WParam}" : name);
        }
    }

    private sealed class Plain : Control
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    private sealed class Tabs : TabControl
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    private sealed class Pressed : Button
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    private sealed class Listed : ListView
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    private sealed class Typed : TextBox
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    private sealed class Rows : ListBox
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    private sealed class Nodes : TreeView
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    private sealed class Done : ProgressBar
    {
        protected override void WndProc(ref Message m)
        {
            Hear(ref m);
            base.WndProc(ref m);
        }
    }

    public static void Ask()
    {
        foreach ((string name, Func<Control> makes) in new (string, Func<Control>)[]
        {
            ("a control", () => new Plain()), ("tabs", () => new Tabs()), ("tabs with pages", () => With(new Tabs())), ("tabs below", () => new Tabs { Alignment = TabAlignment.Bottom }), ("a button", () => new Pressed()), ("a list view", () => new Listed()),
            ("a text box", () => new Typed()), ("a list box", () => new Rows()), ("a tree", () => new Nodes()), ("a progress bar", () => new Done()),
        })
        {
            using Control alone = makes();
            Tell($"{name} alone", alone, () => _ = alone.Handle);
            Tell($"{name} alone, shown", alone, alone.Show);
            using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20) };
            form.Show();
            using Control within = makes();
            Tell($"{name} added to a form", within, () => form.Controls.Add(within));
            Tell($"{name} hidden", within, within.Hide);
            Tell($"{name} shown again", within, within.Show);
        }
    }

    private static TabControl With(TabControl tabs)
    {
        tabs.TabPages.AddRange([new TabPage("One"), new TabPage("Two")]);
        return tabs;
    }

    private static void Tell(string asked, Control control, Action does)
    {
        Heard.Clear();
        does();
        Program.Tell(asked, $"{string.Join(' ', Heard)}; created {control.Created}, handle {control.IsHandleCreated}, visible {control.Visible}");
    }
}
