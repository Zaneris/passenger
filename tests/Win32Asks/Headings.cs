using System.Data;

namespace Win32Asks;

/// <summary>How high a data grid makes its columns' headings by itself (ColumnHeadersHeightSizeMode.AutoSize) and its rows, by their fonts and how their words break in the
/// room there is, and how wide its columns by what they hold.</summary>
internal static class Headings
{
    public static void Ask()
    {
        foreach (DataGridViewColumnHeadersHeightSizeMode mode in new[] { DataGridViewColumnHeadersHeightSizeMode.EnableResizing, DataGridViewColumnHeadersHeightSizeMode.AutoSize })
        {
            foreach ((string name, Font? font) in new (string, Font?)[] { ("own font", null), ("Segoe UI 9", new Font("Segoe UI", 9)), ("Segoe UI 10 bold", new Font("Segoe UI", 10, FontStyle.Bold)), ("Microsoft Sans Serif 8.25", new Font("Microsoft Sans Serif", 8.25f)) })
            {
                foreach (int width in new[] { 40, 60, 80, 100, 140 })
                {
                    using Form form = new() { ClientSize = new Size(400, 200), ShowInTaskbar = false };
                    using DataGridView grid = Made(form, mode, font);
                    grid.Columns[1].Width = width;
                    form.Show();
                    Application.DoEvents();
                    Program.Tell($"headings {mode}, {name}, {width} wide", $"{grid.ColumnHeadersHeight} rows {grid.Rows[0].Height}");
                }
            }
        }
        foreach (DataGridViewAutoSizeColumnsMode columns in new[] { DataGridViewAutoSizeColumnsMode.Fill, DataGridViewAutoSizeColumnsMode.AllCells, DataGridViewAutoSizeColumnsMode.ColumnHeader, DataGridViewAutoSizeColumnsMode.DisplayedCells })
        {
            using Form form = new() { ClientSize = new Size(400, 200), ShowInTaskbar = false };
            using DataGridView grid = Made(form, DataGridViewColumnHeadersHeightSizeMode.AutoSize, null);
            (grid.AutoSizeColumnsMode, grid.AutoSizeRowsMode, grid.DefaultCellStyle.WrapMode) = (columns, DataGridViewAutoSizeRowsMode.AllCells, DataGridViewTriState.True);
            form.Show();
            Application.DoEvents();
            Program.Tell($"columns by {columns}", $"{string.Join(' ', grid.Columns.Cast<DataGridViewColumn>().Select(column => column.Width))} headings {grid.ColumnHeadersHeight} rows {string.Join(' ', grid.Rows.Cast<DataGridViewRow>().Select(row => row.Height))}");
        }
        Removed();
    }

    /// <summary>Which row a grid has as its current one, and which chosen, as the one before is taken out of what it is bound to: the last, the first, one between.</summary>
    private static void Removed()
    {
        foreach (int at in new[] { 4, 0, 2 })
        {
            using Form form = new() { ClientSize = new Size(300, 200), ShowInTaskbar = false };
            DataTable table = new() { Columns = { "Name" } };
            for (int i = 0; i < 5; i++)
            {
                table.Rows.Add($"row {i}");
            }
            using BindingSource source = new() { DataSource = table };
            using DataGridView grid = new() { Dock = DockStyle.Fill, DataSource = source, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, ReadOnly = true, AllowUserToAddRows = false };
            form.Controls.Add(grid);
            form.Show();
            Application.DoEvents();
            source.Position = at;
            Application.DoEvents();
            string before = Rows(grid);
            source.RemoveCurrent();
            Application.DoEvents();
            Program.Tell($"row {at} of five taken out", $"{before}, then {Rows(grid)} at {source.Position}");
        }
    }

    private static string Rows(DataGridView grid) => $"current {grid.CurrentCellAddress.Y} chosen {string.Join(',', grid.SelectedRows.Cast<DataGridViewRow>().Select(row => row.Index))}";

    private static DataGridView Made(Form form, DataGridViewColumnHeadersHeightSizeMode mode, Font? font)
    {
        DataGridView grid = new() { Dock = DockStyle.Fill, ColumnHeadersHeightSizeMode = mode };
        if (font is not null)
        {
            grid.ColumnHeadersDefaultCellStyle.Font = font;
        }
        form.Controls.Add(grid);
        grid.Columns.Add("id", "Id");
        grid.Columns.Add("when", "Created on date");
        grid.Columns.Add("what", "What");
        grid.Rows.Add("1", "2026-12-25", "A few words that are longer than their column");
        grid.Rows.Add("2", "2026-12-26", "Short");
        return grid;
    }
}
