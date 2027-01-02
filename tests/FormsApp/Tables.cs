namespace FormsApp;

/// <summary>A form a person goes through a list, a tree and a grid in, which says what is chosen, sorted, opened and written there, where they stand, and which
/// of them, a list box and a rich text box hears the wheel.</summary>
internal sealed class Tables : Form
{
    private readonly ListView list = new() { Name = "list", Bounds = new Rectangle(10, 10, 260, 130), View = View.Details, FullRowSelect = true };
    private readonly TreeView tree = new() { Name = "tree", Bounds = new Rectangle(280, 10, 160, 130), LabelEdit = true };
    private readonly DataGridView grid = new() { Name = "grid", Bounds = new Rectangle(10, 150, 260, 130), RowHeadersVisible = false, AllowUserToAddRows = false };

    public Tables()
    {
        (Text, StartPosition, Location, ClientSize) = ("Tables", FormStartPosition.Manual, new Point(500, 200), new Size(450, 290));
        list.Columns.Add("Name", 100);
        list.Columns.Add("Count", 80);
        string[] names = ["Pear", "Apple", "Lemon"];
        foreach (string name in names)
        {
            list.Items.Add(new ListViewItem([name, $"{name.Length}"]));
        }
        tree.Nodes.Add("Fruit").Nodes.Add("Pear");
        tree.Nodes.Add("Bread");
        grid.Columns.Add("name", "Name");
        grid.Columns.Add("count", "Count");
        grid.Rows.Add("Pear", "4");
        grid.Rows.Add("Apple", "5");
        ListBox few = new() { Name = "few", Bounds = new Rectangle(280, 150, 160, 60) };
        few.Items.Add("Pear");
        Controls.AddRange([list, tree, grid, few, new RichTextBox { Name = "note", Text = "Pear", Bounds = new Rectangle(280, 220, 160, 60) }]);
        foreach (Control each in Controls.Cast<Control>().Prepend(this))
        {
            each.MouseWheel += (_, _) => Program.Say($"{(each == this ? "form" : each.Name)} turned");
        }
        list.ColumnClick += (_, pressed) =>
        {
            list.ListViewItemSorter = Comparer<object>.Create((one, other) => string.CompareOrdinal(((ListViewItem)one).SubItems[pressed.Column].Text, ((ListViewItem)other).SubItems[pressed.Column].Text));
            list.Sort();
            Program.Say($"list sorted {string.Join(',', list.Items.Cast<ListViewItem>().Select(each => each.Text))}");
        };
        list.SelectedIndexChanged += (_, _) => Program.Say($"list has [{string.Join(',', list.SelectedItems.Cast<ListViewItem>().Select(each => each.Text))}]");
        list.ItemActivate += (_, _) => Program.Say($"list opens {list.FocusedItem?.Text}");
        tree.AfterSelect += (_, told) => Program.Say($"tree at {told.Node?.Text}");
        tree.AfterExpand += (_, told) => Program.Say($"tree opened {told.Node?.Text}");
        tree.AfterLabelEdit += (_, told) => Program.Say($"tree wrote [{told.Label}]");
        tree.KeyDown += (_, key) =>
        {
            if (key.KeyCode == Keys.F2)
            {
                tree.SelectedNode?.BeginEdit();
            }
        };
        grid.CellValueChanged += (_, told) => Program.Say($"grid {told.RowIndex}:{told.ColumnIndex} is [{grid[told.ColumnIndex, told.RowIndex].Value}]");
        grid.CurrentCellChanged += (_, _) => Program.Say($"grid at {grid.CurrentCell?.RowIndex}:{grid.CurrentCell?.ColumnIndex}");
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        foreach (Control each in Controls)
        {
            Rectangle at = RectangleToScreen(each.Bounds);
            Program.Say($"{each.Name} at {at.X},{at.Y},{at.Width},{at.Height}");
        }
        using (ListView tiles = new() { View = View.Tile, TileSize = new Size(160, 44), LargeImageList = new ImageList { ImageSize = new Size(32, 32) }, Bounds = new Rectangle(0, 0, 370, 180) })
        {
            tiles.Items.AddRange([.. "abc".Select(name => new ListViewItem($"{name}"))]);
            Controls.Add(tiles);
            Program.Say($"tiles {string.Join(' ', tiles.Items.Cast<ListViewItem>().Select(each => $"{each.Bounds.X},{each.Bounds.Y},{each.Bounds.Width},{each.Bounds.Height}"))}");
            tiles.View = View.LargeIcon;
            Program.Say($"icon hit [{tiles.HitTest(36, 10).Item?.Text}] and beside it [{tiles.HitTest(4, 10).Item?.Text}]");
        }
        Program.Say("tables there");
    }
}
