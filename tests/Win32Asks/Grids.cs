using System.Globalization;
using static Win32Asks.Lists;

namespace Win32Asks;

/// <summary>What Windows Forms' data grid and property grid hold and tell their program of as a person uses them by the system's own keys and mouse (SendInput).
/// Both are Windows Forms' own code, so what differs is one of the functions or controls under them. Nothing is copied: the clipboard is the person's.</summary>
internal static class Grids
{
    private const ushort F2 = 0x71, Delete = 0x2E;
    private const int Apart = 700, Settled = 60;

    public static void Ask()
    {
        using Form form = new() { Text = "Grids", StartPosition = FormStartPosition.Manual, Location = new Point(150, 60), ClientSize = new Size(700, 460), TopMost = true };
        DataGridView grid = new() { Name = "grid", Bounds = new Rectangle(10, 10, 440, 180), RowHeadersWidth = 30, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2 };
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "Name", Width = 90 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Count", HeaderText = "Count", Width = 60, ValueType = typeof(int) });
        DataGridViewComboBoxColumn kinds = new() { Name = "Kind", HeaderText = "Kind", Width = 90 };
        kinds.Items.AddRange("Fresh", "Dried", "Frozen");
        grid.Columns.Add(kinds);
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Sold", HeaderText = "Sold", Width = 50 });
        grid.Columns.Add(new DataGridViewButtonColumn { Name = "More", HeaderText = "More", Width = 60, Text = "More", UseColumnTextForButtonValue = true });
        for (int i = 0; i < 12; i++)
        {
            grid.Rows.Add(Fruits[i], i * 7 % 12, i % 2 == 0 ? "Fresh" : "Dried", i % 3 == 0);
        }
        DataGridView rows = new() { Name = "rows", Bounds = new Rectangle(10, 200, 440, 120), RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, ReadOnly = true, AllowUserToAddRows = false };
        rows.Columns.Add("Name", "Name");
        rows.Columns.Add("Size", "Size");
        for (int i = 0; i < Fruits.Length; i++)
        {
            rows.Rows.Add(Fruits[i], i * 10);
        }
        Settings settings = new();
        PropertyGrid properties = new() { Name = "properties", Bounds = new Rectangle(460, 10, 230, 310), SelectedObject = settings, PropertySort = PropertySort.Alphabetical, HelpVisible = false, ToolbarVisible = false };
        form.Controls.AddRange([grid, rows, properties]);
        foreach (DataGridView each in new[] { grid, rows })
        {
            Hears(each);
            each.CurrentCellChanged += (_, _) => Log.Add($"cell:{Cell(each)}");
            each.SelectionChanged += (_, _) => Log.Add("selection");
            each.CellClick += (_, told) => Log.Add($"cell click:{told.RowIndex}:{told.ColumnIndex}");
            each.CellContentClick += (_, told) => Log.Add($"content click:{told.RowIndex}:{told.ColumnIndex}");
            each.CellDoubleClick += (_, told) => Log.Add($"cell doubleclick:{told.RowIndex}:{told.ColumnIndex}");
            each.CellBeginEdit += (_, told) => Log.Add($"writes:{told.RowIndex}:{told.ColumnIndex}");
            each.CellEndEdit += (_, told) => Log.Add($"wrote:{told.RowIndex}:{told.ColumnIndex}");
            each.CellValidating += (_, told) => Log.Add($"validating:{told.RowIndex}:{told.ColumnIndex}:{told.FormattedValue}");
            each.CellValueChanged += (_, told) => Log.Add($"value:{told.RowIndex}:{told.ColumnIndex}");
            each.CurrentCellDirtyStateChanged += (_, _) => Log.Add($"dirty:{each.IsCurrentCellDirty}");
            each.ColumnHeaderMouseClick += (_, told) => Log.Add($"heading:{told.ColumnIndex}");
            each.ColumnWidthChanged += (_, told) => Log.Add($"width:{told.Column.Index}:{told.Column.Width}");
            each.Sorted += (_, _) => Log.Add($"sorted:{each.SortedColumn?.Index}:{each.SortOrder}");
            each.UserAddedRow += (_, _) => Log.Add("row added");
            each.UserDeletedRow += (_, _) => Log.Add("row deleted");
            each.DataError += (_, told) => Log.Add($"error:{told.RowIndex}:{told.ColumnIndex}:{told.Context}");
        }
        grid.EditingControlShowing += (_, told) => Log.Add($"box:{told.Control.GetType().Name}");
        properties.PropertyValueChanged += (_, told) => Log.Add($"value:{told.ChangedItem?.Label}:{told.OldValue}");
        properties.SelectedGridItemChanged += (_, told) => Log.Add($"item:{told.NewSelection?.Label}");
        form.Show();
        form.Activate();
        Keys(grid);
        Mice(grid);
        Whole(rows);
        Properties(properties, settings);
        properties.Visible = false;
        Sideways(form, properties.Bounds);
    }

    /// <summary>A grid wider than its window, and whether each way sideways is seen: its cells are moved by a region's own parts.</summary>
    private static void Sideways(Form form, Rectangle at)
    {
        const int Columns = 8, Rows = 4, Wide = 70, Notch = -120, Far = 60;
        const ushort Rightwards = 0x27;
        DataGridView wide = new() { Name = "wide", Bounds = at, RowHeadersWidth = 30, ReadOnly = true, AllowUserToAddRows = false };
        for (int i = 0; i < Columns; i++)
        {
            wide.Columns.Add($"Column{i}", $"Column {i}");
            wide.Columns[i].Width = Wide;
        }
        for (int i = 0; i < Rows; i++)
        {
            wide.Rows.Add([.. Enumerable.Range(0, Columns).Select(column => $"{i}.{column}")]);
        }
        bool isPainted = false;
        form.Controls.Add(wide);
        wide.Paint += (_, _) => isPainted = true;
        wide.Scroll += (_, told) => Log.Add($"scroll:{told.ScrollOrientation}");
        On(wide, () => $"at {Cell(wide)} from {wide.HorizontalScrollingOffset}, the first {wide.FirstDisplayedScrollingColumnIndex}, {(isPainted ? "painted" : "not painted")}");
        HScrollBar bar = wide.Controls.OfType<HScrollBar>().First();
        Moved("End", () => Typing.Key(End));
        Moved("Home", () => Typing.Key(Home));
        Moved("Right to a column half in sight", () => Array.ForEach(new[] { Rightwards, Rightwards }, key => Typing.Key(key)));
        Moved("the wheel with Shift", () =>
        {
            Typing.MoveOver(wide.Handle, Far, Far);
            Held(Shift, () => Typing.Turn(Notch));
        });
        // A bar holds its thread from the press on until it is let go of, so the hand is another's.
        (nint handle, int right, int middle) = (bar.Handle, bar.Width - 5, bar.Height / 2);
        Moved("a press on the bar's arrow", () => Clicks.Hand(() =>
        {
            Typing.MoveOver(handle, right, middle);
            Press();
        }));
        Moved("the bar's thumb", () => Clicks.Hand(() =>
        {
            Typing.MoveOver(handle, right / 2, middle);
            Typing.Button(LeftDown);
            Clicks.Step(() => Typing.MoveOver(handle, (right / 2) - Far, middle), () => Log.Count);
            Typing.Button(LeftUp);
        }));

        void Moved(string asked, Action does) => Alone(asked, () =>
        {
            isPainted = false;
            does();
        });
    }

    internal enum Kind
    {
        Fresh, Dried, Frozen,
    }

    /// <summary>What the property grid shows.</summary>
    internal sealed class Settings
    {
        public string Caption { get; set; } = "Caption";

        public int Count { get; set; } = 3;

        public bool Enabled { get; set; }

        public Kind Kind { get; set; }

        public Size Room { get; set; } = new(10, 20);

        public Color Shade { get; set; } = Color.Red;

        public override string ToString() => $"{Caption} {Count} {Enabled} {Kind} {Room.Width}x{Room.Height} {Shade.Name}";
    }

    private static string Cell(DataGridView grid) => grid.CurrentCell is { } cell ? $"{cell.RowIndex}:{cell.ColumnIndex}" : "none";

    private static string Stands(DataGridView grid)
    {
        string box = grid.EditingControl switch { null => "", ComboBox combo => $" writing '{combo.Text}'{(combo.DroppedDown ? " open" : "")}", TextBox text => $" writing '{text.Text}' {text.SelectionStart}+{text.SelectionLength}", Control other => $" writing '{other.Text}'" };
        string chosen = grid.SelectionMode == DataGridViewSelectionMode.FullRowSelect ? $"rows {string.Join(',', grid.SelectedRows.Cast<DataGridViewRow>().Select(row => row.Index).Order())}" : $"cells {string.Join(',', grid.SelectedCells.Cast<DataGridViewCell>().OrderBy(cell => cell.RowIndex).ThenBy(cell => cell.ColumnIndex).Select(cell => $"{cell.RowIndex}:{cell.ColumnIndex}"))}";
        return string.Create(CultureInfo.InvariantCulture, $"at {Cell(grid)} '{grid.CurrentCell?.Value}' {chosen} top {grid.FirstDisplayedScrollingRowIndex} of {grid.Rows.Count}{(grid.IsCurrentCellDirty ? " dirty" : "")}{box}{(grid.ContainsFocus ? "" : " no keys")}");
    }

    private static void Now(DataGridView grid) => On(grid, () => Stands(grid));

    private static Point Middle(DataGridView grid, int row, int column)
    {
        Rectangle at = grid.GetCellDisplayRectangle(column, row, cutOverflow: true);
        return new Point(at.X + (at.Width / 2), at.Y + (at.Height / 2));
    }

    private static void PressAt(Control control, Point at)
    {
        Typing.MoveOver(control.Handle, at.X, at.Y);
        Press();
    }

    /// <summary>Two presses right after one another, as a person's double click is.</summary>
    private static void PressTwiceAt(Control control, Point at)
    {
        Typing.MoveOver(control.Handle, at.X, at.Y);
        Clicks.Press();
        Clicks.Press();
    }

    private static void Alone(string asked, Action does)
    {
        Thread.Sleep(Apart);
        Step(asked, does);
    }

    private static void Keys(DataGridView grid)
    {
        Now(grid);
        Step("the keys come", () => { });
        Step("Right", Right);
        Step("Down", Down);
        Step("Tab", Tab);
        Step("Tab back", () => Typing.Key(Tab, Shift));
        Step("End", End);
        Step("Home", Home);
        Step("End with Control", () => Typing.Key(End, ControlKey));
        Step("Home with Control", () => Typing.Key(Home, ControlKey));
        Step("PageDown", PageDown);
        Step("PageUp", PageUp);
        Step("Down twice with Shift", () => { Typing.Key(Down, Shift); Typing.Key(Down, Shift); });
        Step("Up", Up);
        Step("a letter", () => Typing.Type("n"));
        Step("two more", () => Typing.Type("ew"));
        Step("Enter", Enter);
        Step("F2", F2);
        Step("End in it, and a letter", () => { Typing.Key(End); Typing.Type("x"); });
        Step("Escape", Escape);
        Step("typed over, and Tab", () => { Typing.Type("fig"); Typing.Key(Tab); });
        Step("a number typed, and Down", () => { Typing.Type("42"); Typing.Key(Down); });
        Step("no number typed, and Enter", () => { Typing.Type("abc"); Typing.Key(Enter); });
        Step("Escape out of it", Escape);
        Step("to the kinds, and F2", Right, F2);
        Step("Down in it", Down);
        Step("F4 in it", F4);
        Step("Down and Enter there", Down, Enter);
        Step("Enter", Enter);
        Step("to the marks, and Space", Right, Space);
        Step("Space again", Space);
        Step("Up from it", Up);
        Step("to the button, and Space", Right, Space);
        Step("the last row", () => { Typing.Key(End, ControlKey); Typing.Key(Home); });
        Step("typed in it", () => Typing.Type("pear"));
        Step("Enter there", Enter);
        Step("Delete with a cell chosen", Delete);
    }

    private static void Mice(DataGridView grid)
    {
        grid.FirstDisplayedScrollingRowIndex = 0;
        Now(grid);
        Alone("a press on a cell", () => PressAt(grid, Middle(grid, 1, 0)));
        Alone("a press on it again", () => PressAt(grid, Middle(grid, 1, 0)));
        Alone("a double click on another", () => PressTwiceAt(grid, Middle(grid, 2, 0)));
        Step("typed in it", () => Typing.Type("plum"));
        Alone("a press on another cell", () => PressAt(grid, Middle(grid, 3, 1)));
        Alone("a press on a mark", () => PressAt(grid, Middle(grid, 1, 3)));
        Alone("a press on it once more", () => PressAt(grid, Middle(grid, 1, 3)));
        Alone("a press on a button", () => PressAt(grid, Middle(grid, 2, 4)));
        Alone("a press on a kind's arrow", () => { Rectangle at = grid.GetCellDisplayRectangle(2, 1, cutOverflow: true); PressAt(grid, new Point(at.Right - 9, at.Y + 11)); Typing.Pump(Settled); });
        Alone("a press on it once more there", () => { Rectangle at = grid.GetCellDisplayRectangle(2, 1, cutOverflow: true); PressAt(grid, new Point(at.Right - 9, at.Y + 11)); Typing.Pump(Settled); });
        Step("Down and Enter", Down, Enter);
        Alone("a press on a cell with Shift", () => { PressAt(grid, Middle(grid, 0, 0)); Thread.Sleep(Apart); Held(Shift, () => PressAt(grid, Middle(grid, 2, 1))); });
        Alone("a press on another with Control", () => Held(ControlKey, () => PressAt(grid, Middle(grid, 3, 3))));
        Alone("dragged over four", () => { Point from = Middle(grid, 0, 0), to = Middle(grid, 1, 1); Typing.MoveOver(grid.Handle, from.X, from.Y); Typing.Button(LeftDown); Typing.MoveOver(grid.Handle, to.X, to.Y); Typing.Button(LeftUp); });
        Alone("a press on a row's heading", () => PressAt(grid, Middle(grid, 2, -1)));
        Step("Delete", Delete);
        Alone("a press on a heading", () => PressAt(grid, Middle(grid, -1, 1)));
        Alone("a press on it again, turned round", () => PressAt(grid, Middle(grid, -1, 1)));
        Alone("a column made wider", () =>
        {
            Rectangle at = grid.GetCellDisplayRectangle(0, -1, cutOverflow: true);
            Typing.MoveOver(grid.Handle, at.Right - 1, at.Y + 10);
            Typing.Button(LeftDown);
            Typing.MoveOver(grid.Handle, at.Right + 10, at.Y + 10);
            Typing.MoveOver(grid.Handle, at.Right + 29, at.Y + 10);
            Typing.Button(LeftUp);
        });
        Alone("a double click on its edge", () => { Rectangle at = grid.GetCellDisplayRectangle(0, -1, cutOverflow: true); PressTwiceAt(grid, new Point(at.Right - 1, at.Y + 10)); });
        Alone("the wheel", () => { Point at = Middle(grid, 1, 0); Typing.MoveOver(grid.Handle, at.X, at.Y); Typing.Turn(-120); });
        Step("the wheel back", () => Typing.Turn(120));
        Step("its bar's lower arrow", () => { (int x, int y) = (grid.Width - 9, grid.Height - 9); nint handle = grid.Handle; Clicks.Hand(() => { Typing.MoveOver(handle, x, y); Press(); }); });
        Alone("the right button on a cell", () => { Point at = Middle(grid, 3, 0); Typing.MoveOver(grid.Handle, at.X, at.Y); Press(RightDown, RightUp); });
    }

    private static void Whole(DataGridView rows)
    {
        Now(rows);
        Step("Down", Down);
        Step("Down with Shift", () => Typing.Key(Down, Shift));
        Step("Enter", Enter);
        Step("a letter", () => Typing.Type("b"));
        Alone("a press on the first", () => PressAt(rows, Middle(rows, 2, 1)));
        Alone("a press on the third with Shift", () => Held(Shift, () => PressAt(rows, Middle(rows, 3, 0))));
        Alone("a press on the second with Control", () => Held(ControlKey, () => PressAt(rows, Middle(rows, 2, 0))));
        Alone("a double click on it", () => PressTwiceAt(rows, Middle(rows, 2, 0)));
        Step("End with Control", () => Typing.Key(End, ControlKey));
        Step("Control+A", () => Typing.Key('A', ControlKey));
        VScrollBar bar = rows.Controls.OfType<VScrollBar>().First();
        Step("where its bar stands at its start, its end and in between", () =>
        {
            foreach (ushort key in new[] { Home, End, PageUp })
            {
                Typing.Key(key, ControlKey);
                Typing.Pump();
                Log.Add($"bar {bar.Bounds.Size} {rows.ClientSize.Width - bar.Right} from the right, {bar.Top} down, at {bar.Value}");
            }
        });
    }

    private static void Properties(PropertyGrid properties, Settings settings)
    {
        const int Row = 18;
        Control list = properties.Controls.Cast<Control>().First(each => each.GetType().Name == "PropertyGridView");
        On(properties, () => $"{settings} at {properties.SelectedGridItem?.Label}");
        Alone("a press on the first name", () => PressAt(list, new Point(40, 9)));
        Step("Down", Down);
        Step("typed, and Enter", () => { Typing.Type("8"); Typing.Key(Enter); });
        Alone("a press on the first value", () => PressAt(list, new Point(160, 9)));
        Step("typed over it, and Enter", () => { Typing.Key('A', ControlKey); Typing.Type("new"); Typing.Key(Enter); });
        Step("typed, and Escape", () => { Typing.Type("x"); Typing.Key(Escape); });
        Alone("a double click on a yes or no", () => PressTwiceAt(list, new Point(40, 9 + (2 * Row))));
        Alone("a press on a kind", () => PressAt(list, new Point(160, 9 + (3 * Row))));
        // The grid waits in a loop of its own while what it opened is open.
        Step("Alt+Down, Down and Enter", () => Clicks.Hand(() => { Typing.Key(Down, Alt); Typing.Pump(Settled); Typing.Key(Down); Typing.Key(Enter); }));
        Alone("a press on a size's opener", () => PressAt(list, new Point(8, 9 + (4 * Row))));
        Alone("a press on its width's value", () => PressAt(list, new Point(160, 9 + (6 * Row))));
        Step("typed over it, and Enter there", () => { Typing.Key('A', ControlKey); Typing.Type("77"); Typing.Key(Enter); });
    }
}
