using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>Where a list view says that an item's cells lie (LVM_GETSUBITEMRECT), in each of its views and in tiles of several sizes: a screen reader is told of those with a place.</summary>
internal static unsafe class CellPlaces
{
    private const uint GetCellRect = 0x1038;

    public static void Ask()
    {
        using Form form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(700, 500) };
        foreach (bool isSeen in new[] { false, true })
        {
            if (isSeen)
            {
                form.Show();
            }
            foreach (View view in new[] { View.LargeIcon, View.SmallIcon, View.List, View.Details, View.Tile })
            {
                Of(form, $"{view}{(isSeen ? string.Empty : " never shown")}", view, Size.Empty, 3, 3);
            }
            if (!isSeen)
            {
                continue;
            }
            foreach (Size tile in new Size[] { new(100, 20), new(100, 40), new(100, 60), new(200, 33), new(200, 48), new(200, 90), new(300, 64) })
            {
                Of(form, $"tiles of {tile.Width},{tile.Height}", View.Tile, tile, 3, 3);
            }
            Of(form, "tiles of two cells under three columns", View.Tile, new Size(200, 90), 3, 2);
            Of(form, "tiles of three cells under two columns", View.Tile, new Size(200, 90), 2, 3);
            Of(form, "tiles with no columns", View.Tile, new Size(200, 90), 0, 3);
            foreach (Size tile in new Size[] { Size.Empty, new(100, 20), new(100, 40), new(100, 60), new(200, 33), new(200, 48), new(200, 90), new(300, 64) })
            {
                Of(form, $"drawn tiles of {tile.Width},{tile.Height}", View.Tile, tile, 3, 3, isDrawn: true);
            }
            Of(form, "drawn tiles of two cells under three columns", View.Tile, new Size(200, 90), 3, 2, isDrawn: true);
            Of(form, "drawn tiles of three cells under two columns", View.Tile, new Size(200, 90), 2, 3, isDrawn: true);
            Of(form, "drawn rows", View.Details, Size.Empty, 3, 3, isDrawn: true);
            Of(form, "drawn icons", View.LargeIcon, Size.Empty, 3, 3, isDrawn: true);
        }
    }

    private static void Of(Form form, string name, View view, Size tile, int columns, int cells, bool isDrawn = false)
    {
        foreach (bool pictured in new[] { false, true })
        {
            using ImageList pictures = new() { ImageSize = new Size(32, 32) };
            using Bitmap picture = new(32, 32);
            pictures.Images.Add(picture);
            using ListView list = new() { View = view, Size = new Size(600, 400) };
            if (pictured)
            {
                list.LargeImageList = pictures;
            }
            if (!tile.IsEmpty)
            {
                list.TileSize = tile;
            }
            for (int i = 0; i < columns; i++)
            {
                list.Columns.Add($"Column {i}", 80);
            }
            for (int i = 0; i < 2; i++)
            {
                list.Items.Add(new ListViewItem([.. new[] { "First", "The second", "3" }.Take(cells)], 0));
            }
            form.Controls.Add(list);
            _ = list.Handle;
            if (isDrawn)
            {
                Application.DoEvents();
                list.Refresh();
            }
            string called = $"{name}{(pictured ? " with pictures" : string.Empty)}";
            Program.Tell($"{called}: the items", string.Join(" | ", list.Items.Cast<ListViewItem>().Select(each => $"{each.Bounds.Left},{each.Bounds.Top},{each.Bounds.Right},{each.Bounds.Bottom}")));
            for (int cell = 0; cell <= 3; cell++)
            {
                Program.Tell($"{called}: cell {cell} of the second", string.Join(" | ", Enumerable.Range(0, 3).Select(part =>
                {
                    RECT at = new() { Left = part, Top = cell, Right = -7, Bottom = -7 };
                    nint answer = SendMessageW(list.Handle, GetCellRect, 1, (nint)(&at));
                    return $"{answer}: {at.Left},{at.Top},{at.Right},{at.Bottom}";
                })));
            }
            form.Controls.Clear();
        }
    }
}
