namespace FormsApp;

/// <summary>A form with thousands of rows in a list, a grid and a tree, each on a tab of its own, and a label that has whoever reads the screen hear it.</summary>
internal sealed class Many : Form
{
    private const int Rows = 5000;

    public Many()
    {
        (Text, StartPosition, Location, ClientSize) = ("Many", FormStartPosition.Manual, new Point(500, 200), new Size(500, 330));
        ListView goods = new() { AccessibleName = "Goods", View = View.Details, FullRowSelect = true, Bounds = new Rectangle(5, 5, 250, 220) }, ticks = new() { AccessibleName = "Ticks", View = View.List, CheckBoxes = true, Bounds = new Rectangle(265, 5, 200, 220) };
        goods.Columns.Add("Name", 100);
        goods.Columns.Add("Count", 80);
        goods.Items.AddRange([.. Enumerable.Range(1, Rows).Select(row => new ListViewItem([$"Good {row}", $"{row}"]))]);
        ticks.Items.AddRange([new ListViewItem("One") { Checked = true }, new ListViewItem("Two")]);
        DataGridView stock = new() { AccessibleName = "Stock", AllowUserToAddRows = false, Bounds = new Rectangle(5, 5, 460, 220) };
        stock.Columns.Add("name", "Name");
        stock.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Sold" });
        stock.RowTemplate = new Counted();
        stock.RowCount = Rows;
        for (int row = 0; row < Rows; row++)
        {
            (stock[0, row].Value, stock[1, row].Value) = ($"Item {row + 1}", false);
        }
        TreeView places = new() { AccessibleName = "Places", Bounds = new Rectangle(5, 5, 300, 220) };
        places.Nodes.Add("World").Nodes.AddRange([.. Enumerable.Range(1, Rows).Select(row => new TreeNode($"Place {row}"))]);
        places.Nodes[0].Expand();
        TabControl tabs = new() { Bounds = new Rectangle(10, 10, 480, 265) };
        tabs.TabPages.AddRange([Page("Lists", goods, ticks), Page("Grid", stock), Page("Tree", places)]);
        Label told = new() { AutoSize = true, Location = new Point(10, 290), LiveSetting = System.Windows.Forms.Automation.AutomationLiveSetting.Polite };
        Controls.AddRange([tabs, told]);
        tabs.SelectedIndexChanged += (_, _) =>
        {
            told.Text = $"{tabs.SelectedTab?.Text} chosen";
            Program.Say($"tab {tabs.SelectedTab?.Text}");
        };
        stock.CurrentCellDirtyStateChanged += (_, _) => Program.Say($"sold {stock.CurrentCell?.EditedFormattedValue}");
    }

    /// <summary>How many of the grid's rows a reader was ever told by: what is said of a row begins with this.</summary>
    public static int Told { get; private set; }

    private sealed class Counted : DataGridViewRow
    {
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            Told++;
            return base.CreateAccessibilityInstance();
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Program.Say("many there");
    }

    private static TabPage Page(string name, params Control[] held)
    {
        TabPage page = new(name);
        page.Controls.AddRange(held);
        return page;
    }
}
