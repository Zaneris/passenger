namespace Passenger.Win32;

/// <summary>Where a list view's items lie, as Windows 11 stands them: one under another with their cells in columns, or side by
/// side in cells of one size, under their groups' headings where they stand in groups.</summary>
internal sealed class ListViewLayout
{
    /// <summary>What an item in columns leaves round its text, and a heading; the room between icons, a tile's width beside its
    /// picture and a check box's; and what a group's heading takes.</summary>
    private const int RowEdges = 4, HeaderEdges = 4, LeastHeader = 24, CellInset = 4, IconRoom = 43, IconEdge = 4, LabelEdges = 2, TileEdge = 6, TileGap = 2, CheckRoom = 16, Pitch = 96, Letters = 16, ListEdges = 8, TileBeside = 4, HeadingEdges = 6,
        GroupGap = 3, GroupsBelow = 24;

    private readonly ListView list;
    private readonly (Rect Whole, Rect Icon, Rect Label)[] places;
    private readonly Size picture;

    public ListViewLayout(ListView list)
    {
        this.list = list;
        picture = list.Pictures is { } held ? new Size(held.Width, held.Height) : default;
        int line = list.Shown.Height;
        // As wide as sixteen letters beside a picture, and where there is none as that is in the system's own font.
        int narrow = picture.Width == 0 ? Pitch : (Letters * list.Shown.AverageWidth) + picture.Width;
        Cell = list.Kind switch
        {
            ListViewStyle.LargeIcons => new Size(picture.Width + IconRoom, picture.Height + IconRoom),
            ListViewStyle.SmallIcons => new Size(list.Columns.Count > 0 ? list.Columns[^1].Width : narrow, Math.Max(line + RowEdges, picture.Height + 1)),
            ListViewStyle.List => new Size(list.Columns.Count > 0 ? list.Columns[0].Width : Enumerable.Range(0, list.Items.Count).Select(index => SmallWidth(index) + ListEdges).Append(narrow).Max(), Math.Max(line + 1, picture.Height + 1)),
            ListViewStyle.Tiles => new Size(picture.Width + TileEdge + TileWords(line) + TileBeside, Math.Max((2 * line) + LabelEdges, picture.Height + LabelEdges) + TileGap),
            _ => new Size(list.Columns.Sum(column => column.Width), Math.Max(line + RowEdges, picture.Height + 1)),
        };
        Header = list.HasHeader ? Math.Max(LeastHeader, line + HeaderEdges) : 0;
        places = new (Rect, Rect, Rect)[list.Items.Count];
        int left = list.Kind == ListViewStyle.List ? 0 : -list.PositionAcross;
        Down = Stand();
        Across = list.Kind switch
        {
            ListViewStyle.List => ((list.Items.Count + PerColumn - 1) / PerColumn, PerRow), ListViewStyle.Details => (Cell.Width, list.Room.Width),
            _ => (list.Items.Count > 0 && Cell.Width > list.Room.Width ? Cell.Width : 0, list.Room.Width),
        };
        if (left != 0)
        {
            Left = left;
            for (int i = 0; i < places.Length; i++)
            {
                places[i] = (places[i].Whole.Offset(left, 0), places[i].Icon.Offset(left, 0), places[i].Label.Offset(left, 0));
            }
        }
    }

    /// <summary>The cell each item has, or a whole row's.</summary>
    public Size Cell { get; }

    /// <summary>How high its columns' headings are; nothing where it shows none.</summary>
    public int Header { get; }

    /// <summary>Where its first column begins: before its left side where it is scrolled across.</summary>
    public int Left { get; }

    /// <summary>How far its items run down and across and how much of that shows at once: in rows, in columns of rows, or in
    /// pixels.</summary>
    public (int Most, int Page) Down { get; }

    public (int Most, int Page) Across { get; }

    /// <summary>Each group's heading and where it stands.</summary>
    public List<(string Text, Rect Place)> Headings { get; } = [];

    public (Rect Whole, Rect Icon, Rect Label) Of(int index) => places[index];

    /// <summary>How wide a tile's words may be in a font so high: as Windows has it at four sizes, and between them in proportion.</summary>
    private static int TileWords(int line)
    {
        ReadOnlySpan<(int Line, int Width)> measured = [(13, 158), (15, 218), (21, 278), (24, 318)];
        int next = 1;
        while (next < measured.Length - 1 && measured[next].Line < line)
        {
            next++;
        }
        ((int from, int narrow), (int to, int wide)) = (measured[next - 1], measured[next]);
        return Math.Max(narrow / 2, narrow + ((line - from) * (wide - narrow) / (to - from)));
    }

    /// <summary>How many items stand side by side, and how many under one another, where they fill it in cells.</summary>
    private int PerRow => Math.Max(1, list.Room.Width / Math.Max(1, Cell.Width));

    private int PerColumn => Math.Max(1, list.Room.Height / Math.Max(1, Cell.Height));

    private (int Most, int Page) Stand()
    {
        bool isGrouped = list.IsGrouped && list.Groups.Count > 0 && list.Kind != ListViewStyle.List;
        if (isGrouped)
        {
            return StandInGroups();
        }
        int[] all = [.. Enumerable.Range(0, list.Items.Count)];
        switch (list.Kind)
        {
            case ListViewStyle.Details:
                for (int i = 0; i < all.Length; i++)
                {
                    places[i] = RowAt(i, Header + ((i - list.Position) * Cell.Height));
                }
                return (all.Length, Math.Max(1, (list.Room.Height - Header) / Cell.Height));
            case ListViewStyle.List:
                for (int i = 0; i < all.Length; i++)
                {
                    places[i] = SmallAt(i, (i / PerColumn - list.PositionAcross) * Cell.Width, i % PerColumn * Cell.Height, Cell.Width);
                }
                return (0, 1);
            default:
                return (StandInCells(all, -list.Position) + list.Position, list.Room.Height);
        }
    }

    /// <summary>Stands items in rows of cells from a place down; where the next would begin.</summary>
    private int StandInCells(int[] items, int top)
    {
        // Tiles under a heading stand two pixels in and close to it.
        bool grouped = list.Kind == ListViewStyle.Tiles && Headings.Count > 0;
        (int column, int y) = (0, top - (grouped ? 1 : 0));
        foreach (int index in items)
        {
            int taken = list.Kind == ListViewStyle.SmallIcons ? Math.Max(1, (SmallWidth(index) + Cell.Width - 1) / Cell.Width) : 1;
            if (column > 0 && column + taken > PerRow)
            {
                (column, y) = (0, y + Cell.Height);
            }
            int x = column * Cell.Width;
            places[index] = list.Kind switch { ListViewStyle.LargeIcons => LargeAt(index, x, y), ListViewStyle.Tiles => TileAt(x + (grouped ? TileGap : 0), y + TileGap), _ => SmallAt(index, x + (picture.Width == 0 ? LabelEdges : 0), y + LabelEdges, SmallWidth(index)) };
            column += taken;
        }
        return items.Length == 0 ? top : y + Cell.Height + (grouped ? 1 : 0);
    }

    private (int Most, int Page) StandInGroups()
    {
        int y = Header - list.Position;
        int[] loose = [.. Enumerable.Range(0, list.Items.Count).Where(index => !list.Groups.Any(group => group.Id == list.Items[index].Group))];
        foreach ((string heading, int[] items) in list.Groups.Select(group => (group.Heading, Enumerable.Range(0, list.Items.Count).Where(index => list.Items[index].Group == group.Id).ToArray())).Append((string.Empty, loose)))
        {
            if (items.Length == 0)
            {
                continue;
            }
            int under = y + list.Shown.Height + HeadingEdges;
            Headings.Add((heading, new Rect(0, y, list.Room.Width, under)));
            y = under;
            if (list.Kind == ListViewStyle.Details)
            {
                foreach (int index in items)
                {
                    // Rows in groups stand a pixel apart.
                    places[index] = RowAt(index, y);
                    y += Cell.Height + 1;
                }
            }
            else
            {
                y = StandInCells(items, y);
            }
            y += GroupGap;
        }
        return (y + list.Position + GroupsBelow - Header, list.Room.Height - Header);
    }

    private (Rect, Rect, Rect) RowAt(int index, int y)
    {
        Item(index, out int indent);
        int first = list.Columns.Count > 0 ? list.Columns[0].Width : 0;
        int icon = CellInset + indent + (list.HasChecks ? CheckRoom : 0);
        Rect picture = new(icon, y, icon + this.picture.Width, y + Cell.Height);
        return (new Rect(0, y, Cell.Width, y + Cell.Height), picture, new Rect(picture.Right, y, Math.Max(picture.Right, first), y + Cell.Height));
    }

    private void Item(int index, out int indent) => indent = list.Items[index].Indent * picture.Width;

    private int LabelWidth(int index) => list.Shown.Width(list.Items[index].Cells[0], kerned: true) + IconEdge;

    private int SmallWidth(int index) => picture.Width + LabelWidth(index);

    private (Rect, Rect, Rect) SmallAt(int index, int x, int y, int width)
    {
        Rect whole = new(x, y, x + width, y + Cell.Height);
        return (whole, new Rect(x, y, x + picture.Width, whole.Bottom), new Rect(x + picture.Width, y, whole.Right, whole.Bottom));
    }

    /// <summary>An icon over its label, two lines of it at most.</summary>
    private (Rect, Rect, Rect) LargeAt(int index, int x, int y)
    {
        (int room, int top) = (Cell.Width - 1, y + picture.Height + IconEdge + 1);
        Rect words = LabelLines(list.Items[index].Cells[0], room - IconEdge);
        (int width, int height) = (Math.Min(room - IconEdge, words.Width + IconEdge), words.Height + LabelEdges);
        Rect label = new(x + ((room - width) / 2), top, x + ((room - width) / 2) + width, top + height);
        return (new Rect(x, y, x + room, label.Bottom), new Rect(x, y, x + room, y + picture.Height + IconEdge), label);
    }

    /// <summary>The size a label's words take, broken into two lines at most.</summary>
    private Rect LabelLines(string text, int room)
    {
        Lines words = new(list.Shown, text, new Rect(0, 0, room, 0), TextFormat.WordBreak | TextFormat.NoPrefix | TextFormat.CalculateOnly);
        return new Rect(0, 0, Math.Min(words.WordsWidth, room), Math.Min(words.Height, 2 * list.Shown.Height));
    }

    private (Rect, Rect, Rect) TileAt(int x, int y)
    {
        int icon = picture.Width + TileEdge;
        Rect whole = new(x, y, x + Cell.Width - TileBeside, y + Cell.Height - TileGap);
        return (whole, new Rect(x, y, x + icon, whole.Bottom), new Rect(x + icon, y, whole.Right, whole.Bottom));
    }

    /// <summary>A cell of an item's row: the first is the item's own, as wide as its whole.</summary>
    public (Rect Whole, Rect Icon, Rect Label) CellOf(int index, int cell)
    {
        (Rect whole, Rect icon, Rect label) = places[index];
        if (cell <= 0 || cell >= list.Columns.Count)
        {
            return (whole, icon, label);
        }
        int left = Left + list.Columns.Take(cell).Sum(column => column.Width);
        Rect at = new(left, whole.Top, left + list.Columns[cell].Width, whole.Bottom);
        return (at, new Rect(at.Left, at.Top, at.Left, at.Bottom), at);
    }

    /// <summary>The width a column needs for its cells, and for its heading where asked.</summary>
    public int Needed(int column, bool heading)
    {
        const int Beside = 12;
        int cells = list.Items.Select(item => list.Shown.Width(item.Text(column), kerned: true)).DefaultIfEmpty().Max() + Beside;
        int first = column == 0 ? picture.Width + (list.HasChecks ? CheckRoom : 0) : 0;
        int title = heading ? list.Shown.Width(list.Columns[column].Text, kerned: true) + Beside : 0;
        return Math.Max(cells + first, title);
    }
}
