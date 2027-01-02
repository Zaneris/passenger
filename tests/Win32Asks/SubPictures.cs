using System.Runtime.InteropServices;
using static Win32Asks.Native;

namespace Win32Asks;

/// <summary>What a list view keeps of what a program gives one of an item's cells by hand, and what it shows: a picture of the cell's own, and what is the item's alone.</summary>
internal static unsafe class SubPictures
{
    private const uint HasText = 0x1, HasPicture = 0x2, HasData = 0x4, HasState = 0x8, HasIndent = 0x10, Get = 0x104B, Set = 0x104C, SetStyle = 0x1036, CellRect = 0x1038, InsertColumn = 0x1061, DeleteColumn = 0x101C, OfCells = 0x2;

    public static void Ask()
    {
        Form form = new() { Text = "Pictures", StartPosition = FormStartPosition.Manual, Location = new Point(200, 200), ClientSize = new Size(420, 160), TopMost = true };
        using ImageList pictures = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        foreach (Color color in new[] { Color.Red, Color.Lime, Color.Blue })
        {
            Bitmap one = new(16, 16);
            using (Graphics g = Graphics.FromImage(one))
            {
                g.Clear(color);
            }
            pictures.Images.Add(one);
        }
        form.Show();
        foreach (bool? asked in new bool?[] { null, false, true })
        {
            // The first list of a program is answered of only once it has been shown: it is asked nothing.
            bool shows = asked == true;
            // Let go of by nobody: Windows Forms fails as it unhooks items a program told its list otherwise of.
            ListView list = new() { Bounds = new Rectangle(10, 10, 390, 120), View = View.Details, SmallImageList = pictures, FullRowSelect = true };
            list.Columns.AddRange([new ColumnHeader { Width = 120 }, new ColumnHeader { Width = 120 }, new ColumnHeader { Width = 120, TextAlign = HorizontalAlignment.Right }]);
            list.Items.AddRange([new ListViewItem(["one", "two", "three"], 0), new ListViewItem(["four", "five", "six"])]);
            form.Controls.Add(list);
            string named = shows ? "pictures of cells shown" : "pictures of cells not asked for";
            SendMessageW(list.Handle, SetStyle, (nint)OfCells, shows ? (nint)OfCells : 0);
            Rectangle[] rows = [RowOf(list, 0), RowOf(list, 1)];
            void Tell(string what, int cells = 3)
            {
                list.Update();
                Application.DoEvents();
                Program.Tell($"{named}: {what}", string.Join(" | ", Enumerable.Range(0, 2).Select(row => $"{string.Join(' ', Enumerable.Range(0, cells).Select(cell => Told(list, row, cell)))} shows {Shown(list, rows[row])}")));
            }
            if (asked is null)
            {
                list.Update();
                Application.DoEvents();
                form.Controls.Remove(list);
                continue;
            }
            Tell("as made");
            Tell($"a picture set on the second cell {Give(list, 0, 1, HasPicture, 2)}");
            Tell($"one on the third {Give(list, 0, 2, HasPicture, 1)}");
            Tell($"one on a cell of an item with none {Give(list, 1, 1, HasPicture, 1)}");
            Tell($"taken off the second {Give(list, 0, 1, HasPicture, -1)}");
            Tell($"a picture and words on the second {Give(list, 0, 1, HasPicture | HasText, 1)}");
            // Windows Forms finds its item by this, and so it is put back before anything else.
            Cell kept = new() { Mask = HasData };
            SendMessageW(list.Handle, Get, 0, (nint)(&kept));
            nint given = Give(list, 0, 1, HasData, 7);
            Cell held = new() { Mask = HasData }, of = new() { Mask = HasData, Sub = 1 };
            SendMessageW(list.Handle, Get, 0, (nint)(&held));
            SendMessageW(list.Handle, Get, 0, (nint)(&of));
            SendMessageW(list.Handle, Set, 0, (nint)(&kept));
            Program.Tell($"{named}: a number on the second", $"{given}: the item's {(held.Parameter == kept.Parameter ? "as it was" : $"{held.Parameter}")}, the cell's {(of.Parameter == kept.Parameter ? "the item's" : $"{of.Parameter}")}");
            Tell($"room before the second {Give(list, 0, 1, HasIndent, 2)}");
            Tell($"a state on the second {Give(list, 0, 1, HasState, 2)}");
            Tell($"another for the item {Give(list, 0, 0, HasPicture, 2)}");
            Tell($"one on a cell there is no column for {Give(list, 0, 5, HasPicture, 1)}");
            Give(list, 0, 2, HasPicture | HasState, 0);
            Column made = new() { Mask = 0x2 | 0x8, Width = 50, Cell = 1 };
            Tell($"a column put in before the second {SendMessageW(list.Handle, InsertColumn, 1, (nint)(&made))}", cells: 4);
            Tell($"and taken out {SendMessageW(list.Handle, DeleteColumn, 1, 0)}");
            Tell($"one put in before the first {SendMessageW(list.Handle, InsertColumn, 0, (nint)(&made))}", cells: 4);
            Tell($"the second taken out then {SendMessageW(list.Handle, DeleteColumn, 1, 0)}");
            Tell($"the first taken out {SendMessageW(list.Handle, DeleteColumn, 0, 0)}", cells: 2);
            Tell($"the last taken out {SendMessageW(list.Handle, DeleteColumn, 1, 0)}", cells: 2);
            Give(list, 0, 0, HasPicture, 2);
            Tell($"and the only one left {SendMessageW(list.Handle, DeleteColumn, 0, 0)}", cells: 1);
            form.Controls.Remove(list);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Column
    {
        public uint Mask;
        public int Format, Width;
        public nint Text;
        public int Room, Cell, Picture, Order, Least, Default, Ideal;
    }

    private static Rectangle RowOf(ListView list, int item)
    {
        int* at = stackalloc int[4];
        at[0] = 0;
        SendMessageW(list.Handle, 0x100E, item, (nint)at);
        return Rectangle.FromLTRB(at[0], at[1], at[2], at[3]);
    }

    private static nint Give(ListView list, int item, int sub, uint mask, int number)
    {
        fixed (char* words = "given")
        {
            Cell cell = new() { Mask = mask, Item = item, Sub = sub, Text = words, Image = number, Parameter = number, Indent = number, State = 2, StateMask = 2 };
            return SendMessageW(list.Handle, Set, 0, (nint)(&cell));
        }
    }

    /// <summary>What a cell is told to have, and where its picture and its words have their room.</summary>
    private static string Told(ListView list, int item, int sub)
    {
        char* text = stackalloc char[32];
        Cell cell = new() { Mask = HasPicture | HasData | HasIndent | HasState | HasText, Item = item, Sub = sub, StateMask = 0xFFFF, Image = -9, Parameter = -9, Indent = -9, Text = text, Room = 32 };
        nint answered = SendMessageW(list.Handle, Get, 0, (nint)(&cell));
        string Place(int part)
        {
            int* at = stackalloc int[4];
            (at[0], at[1]) = (part, sub);
            SendMessageW(list.Handle, CellRect, item, (nint)at);
            return $"{at[0]}-{at[2]}";
        }
        // Windows Forms numbers its items by this.
        return $"{answered}:'{new string(cell.Text)}' picture {cell.Image} number {(cell.Parameter is > 0 and < 100 ? "its own" : $"{cell.Parameter}")} in {cell.Indent} state {cell.State:X} at {(sub == 0 ? "" : $"{Place(1)} {Place(2)}")}";
    }

    /// <summary>Where each color and the first dark letter begin in a row.</summary>
    private static string Shown(ListView list, Rectangle row)
    {
        using Bitmap drawn = new(list.Width, list.Height);
        list.DrawToBitmap(drawn, new Rectangle(0, 0, list.Width, list.Height));
        int edge = (list.Width - list.ClientSize.Width) / 2, y = row.Y + edge + (row.Height / 2);
        List<string> runs = [];
        string before = string.Empty;
        for (int x = edge; x < 364; x++)
        {
            Color at = drawn.GetPixel(x, y);
            // No letter's edge is as full as these.
            string now = (at.R, at.G, at.B) switch { (255, 0, 0) => "red", (0, 255, 0) => "green", (0, 0, 255) => "blue", _ => string.Empty };
            if (now != before && now.Length > 0)
            {
                runs.Add($"{now} {x - edge}");
            }
            before = now;
        }
        return runs.Count == 0 ? "none" : string.Join(' ', runs);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Cell
    {
        public uint Mask;
        public int Item, Sub;
        public uint State, StateMask;
        public char* Text;
        public int Room, Image;
        public nint Parameter;
        public int Indent, Group;
        public uint ColumnCount;
        public nint Columns, Formats;
        public int GroupIndex;
    }
}
