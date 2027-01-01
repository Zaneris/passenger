namespace FormsApp;

/// <summary>The controls most forms are made of, for who reads the screen: named by their own words, by the label before them or by what the app says of them, with a
/// control of the app's own and one whose accessible object throws.</summary>
internal sealed class Spoken : Form
{
    private readonly ListBox fruits = new() { Name = "fruits", Bounds = new Rectangle(230, 40, 120, 80), IntegralHeight = false };

    public Spoken()
    {
        (Text, StartPosition, Location, ClientSize, AutoScaleMode) = ("Spoken", FormStartPosition.Manual, new Point(80, 60), new Size(380, 295), AutoScaleMode.None);
        Button save = new() { Text = "&Save", Bounds = new Rectangle(10, 40, 90, 25) }, asks = new() { Text = "Asks", Bounds = new Rectangle(110, 40, 90, 25) };
        CheckBox loud = new() { Text = "&Loud", Bounds = new Rectangle(10, 70, 90, 22) };
        RadioButton small = new() { Text = "Small", Checked = true, Bounds = new Rectangle(110, 70, 60, 22) }, large = new() { Text = "Large", Bounds = new Rectangle(110, 92, 60, 22) };
        TextBox name = new() { Text = "Ada", Bounds = new Rectangle(90, 120, 110, 23) }, secret = new() { Text = "hidden", UseSystemPasswordChar = true, Bounds = new Rectangle(90, 150, 110, 23) };
        ComboBox color = new() { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(90, 180, 110, 23) };
        color.Items.AddRange(["Red", "Green", "Blue"]);
        color.SelectedIndex = 0;
        for (int i = 1; i <= 1000; i++)
        {
            fruits.Items.Add($"Fruit {i}");
        }
        MenuStrip menu = new();
        ToolStripMenuItem file = new("&Things"), open = new("&Open…");
        file.DropDownItems.AddRange([open, new ToolStripMenuItem("Gone") { Enabled = false }]);
        menu.Items.Add(file);
        MainMenuStrip = menu;
        Controls.AddRange(
        [
            save, asks, loud, small, large, Label("&Name:", 120), name, Label("Password:", 150), secret, Label("Color:", 180), color, new Label { Text = "Fruits:", Bounds = new Rectangle(230, 24, 80, 16) }, fruits,
            new Dial { AccessibleName = "Loudness", AccessibleRole = AccessibleRole.Slider, AccessibleDescription = "How loud it plays", Bounds = new Rectangle(230, 130, 60, 60) },
            new Broken { Bounds = new Rectangle(300, 130, 60, 60) }, menu,
        ]);
        save.Click += (_, _) => Program.Say("saved");
        asks.Click += (_, _) => Program.Say($"answered {MessageBox.Show(this, "Keep the changes?", "Spoken", MessageBoxButtons.YesNo, MessageBoxIcon.Question)}");
        Button picks = new() { Text = "Picks", Bounds = new Rectangle(10, 262, 90, 25) };
        picks.Click += (_, _) => Program.Say($"picked {TaskDialog.ShowDialog(this, Way())}");
        Controls.Add(picks);
        loud.CheckedChanged += (_, _) => Program.Say($"loud {loud.Checked}");
        large.CheckedChanged += (_, _) => Program.Say($"large {large.Checked}");
        name.TextChanged += (_, _) => Program.Say($"name [{name.Text}]");
        color.SelectedIndexChanged += (_, _) => Program.Say($"color {color.Text}");
        fruits.SelectedIndexChanged += (_, _) => Program.Say($"fruit {fruits.Text}");
        fruits.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.F5)
            {
                fruits.Items.Insert(0, "Fruit 0");
                Program.Say("fruit put in");
            }
        };
        open.Click += (_, _) => Program.Say("opened");
        TabControl tabs = new() { Bounds = new Rectangle(10, 205, 340, 50) };
        TabPage unseen = new("Unseen");
        tabs.TabPages.AddRange([new TabPage("Seen"), unseen]);
        Controls.Add(tabs);
        // What only a reader could have had made or done, as nobody goes to that page nor leaves the box.
        unseen.HandleCreated += (_, _) => Program.Say("changed: a page nobody went to was made");
        secret.Validating += (_, _) => Program.Say("changed: a box nobody left was looked at");
        Shown += (_, _) => Program.Say("spoken there");
    }

    private TreeView? tree;

    /// <summary>A tree of three nodes, for a reader to go to the first of.</summary>
    public void Grow()
    {
        tree = new TreeView { Bounds = new Rectangle(300, 200, 75, 90), AccessibleName = "Places" };
        tree.Nodes.AddRange([new TreeNode("Nearby"), new TreeNode("Halfway"), new TreeNode("Faraway")]);
        Controls.Add(tree);
        tree.BringToFront();
        Program.Say("grown");
    }

    /// <summary>Two more at the menu's end, or the last of them taken out.</summary>
    public void Lengthen(bool isMore)
    {
        ToolStripItemCollection items = MainMenuStrip!.Items;
        if (isMore)
        {
            foreach (string name in new[] { "Notes", "Extra" })
            {
                items.Add(name, null, (_, _) => Program.Say($"item {name}"));
            }
        }
        else
        {
            items.RemoveAt(items.Count - 1);
        }
        Program.Say($"items {items.Count}");
    }

    /// <summary>Takes the second node out, which nothing may hold on to then.</summary>
    public void Cut()
    {
        WeakReference node = Taken();
        for (int i = 0; i < 20 && node.IsAlive; i++)
        {
            Application.DoEvents();
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        Program.Say($"cut, {(node.IsAlive ? "still held" : "gone")}");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference Taken()
    {
        WeakReference node = new(tree!.Nodes[1]);
        tree.Nodes.RemoveAt(1);
        return node;
    }

    private static Label Label(string words, int down) => new() { Text = words, Bounds = new Rectangle(10, down, 75, 20) };

    private static TaskDialogPage Way() => new()
    {
        Caption = "Spoken", Heading = "Which way?", Text = "There are two.", Buttons = { new TaskDialogCommandLinkButton("Left", "By the sea"), new TaskDialogCommandLinkButton("Right") },
        Expander = new TaskDialogExpander("Both are open.") { CollapsedButtonText = "More", ExpandedButtonText = "Less" },
    };

    /// <summary>A control the app draws itself, whose value is its own.</summary>
    private sealed class Dial : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() => new Says(this);

        private sealed class Says(Dial dial) : ControlAccessibleObject(dial)
        {
            public override string Value => "7";
        }
    }

    /// <summary>One whose author left a mistake in what it says of itself.</summary>
    private sealed class Broken : Control
    {
        protected override AccessibleObject CreateAccessibilityInstance() => new Says(this);

        private sealed class Says(Broken broken) : ControlAccessibleObject(broken)
        {
            public override string Name => throw new InvalidOperationException("the app's own mistake");

            public override AccessibleRole Role => throw new InvalidOperationException("the app's own mistake");
        }
    }
}
