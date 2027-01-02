namespace Passenger.Win32;

/// <summary>Where a list view's items lie, as Windows 11 stands them: one under another with their cells in columns, or side by
/// side in cells of one size, under their groups' headings where they stand in groups.</summary>
internal sealed class ListViewLayout
{
    /// <summary>What an item in columns leaves round its text, and a heading; the room between icons, a tile's width beside its
    /// picture and a check box's; and what a group's heading takes.</summary>
    private const int RowEdges = 4, HeaderEdges = 4, LeastHeader = 24, CellInset = 4, IconRoom = 43, IconEdge = 4, LabelEdges = 2, TileEdge = 6, TileGap = 2, Pitch = 96, Letters = 16, ListEdges = 8, TileBeside = 4, HeadingEdges = 6, HeadingLine = 15,
        GroupGap = 3, GroupsBelow = 24, PictureEdges = 4;

    /// <summary>The room of a check box before an item's picture.</summary>
    public const int CheckRoom = 16, CheckSize = 13;

    /// <summary>What a tile leaves free after its words.</summary>
    public const int TileEnd = 2;

    private readonly ListView list;

    /// <summary>Where each item lies while nothing is scrolled; none where they all stand in one measure, each worked out as it is asked for.</summary>
    private readonly (Rect Whole, Rect Icon, Rect Label)[] places;

    /// <summary>The rows they stand in there from the top down: how far down each is, and the first item in it, by its place among them.</summary>
    private readonly List<(int Top, int First)> rows = [];

    private readonly List<Block> blocks = [];

    /// <summary>A group that has items: its place among all groups, those of its items counted as they are seen, its heading, where it would end open (Bottom), where what lies under its items begins (Foot) and the next group (Ends).</summary>
    public readonly record struct Block(int Group, int From, int To, Rect Head, int Bottom, int Foot, int Ends, bool IsFolded)
    {
        public Block Scrolled(int by) => this with { Head = Head.Offset(0, -by), Bottom = Bottom - by, Foot = Foot - by, Ends = Ends - by };
    }
    private readonly Size picture;

    /// <summary>The items as a person sees them, and the place of each in that; none where that is their own order.</summary>
    private int[]? order;
    private int[]? placeOf;

    public ListViewLayout(ListView list, Rect room)
    {
        this.list = list;
        (Room, High) = (room, list.HeightWithoutBar);
        picture = list.Pictures is { } held ? new Size(held.Width, held.Height) : default;
        int line = list.Shown.Height;
        // As wide as sixteen letters beside a picture, and where there is none as that is in the system's own font.
        int narrow = picture.Width == 0 ? Pitch : (Letters * list.Shown.AverageWidth) + picture.Width;
        Size tile = new(picture.Width + TileEdge + TileWords(line) + TileBeside, Math.Max((2 * line) + LabelEdges, picture.Height + LabelEdges) + TileGap);
        Cell = list.Kind switch
        {
            ListViewStyle.LargeIcons => (list.IconCell ?? OwnIconCell) is var own ? new Size(own.Width + Box, own.Height) : default,
            ListViewStyle.SmallIcons => new Size(list.ColumnsMeasure > 0 ? list.ColumnsMeasure : narrow, Math.Max(line + RowEdges, picture.Height + 1)),
            ListViewStyle.List => new Size(list.ColumnsMeasure > 0 ? list.ColumnsMeasure : list.IsAsked ? narrow : WidestLabel(narrow), Math.Max(line + 1, picture.Height + 1)),
            ListViewStyle.Tiles => new Size(list.TileCell.Width > 0 ? list.TileCell.Width : tile.Width, list.TileCell.Height > 0 ? list.TileCell.Height : tile.Height),
            _ => new Size(list.Columns.Sum(column => column.Width), Math.Max(line + RowEdges, picture.Height + 1)),
        };
        Header = list.HasHeader ? Math.Max(LeastHeader, line + HeaderEdges) : 0;
        IsGrouped = list.IsGrouped && list.Groups.Count > 0 && list.Kind != ListViewStyle.List;
        Seen = list.Count;
        places = new (Rect, Rect, Rect)[HasRows || HasCells || list.Kind == ListViewStyle.List ? 0 : list.Count];
        Down = Stand();
        Across = list.Kind switch
        {
            ListViewStyle.List => ((list.Count + PerColumn - 1) / PerColumn, PerRow), ListViewStyle.Details => (Cell.Width, Room.Width),
            // Their cells may be wider than they are, and those alone ask for no bar.
            ListViewStyle.SmallIcons or ListViewStyle.LargeIcons => (Furthest(place => place.Right) is var end && end > Room.Width ? end : 0, Room.Width),
            _ when IsFree => (Furthest(place => place.Right) is var end && end > Room.Width ? end : 0, Room.Width),
            _ => (list.Count > 0 && Cell.Width > Room.Width ? Cell.Width : 0, Room.Width),
        };
    }

    /// <summary>The room before an item's picture, or beside it, for its box to tick, where it stands in a cell.</summary>
    public int Box => list.HasChecks && list.Kind is ListViewStyle.List or ListViewStyle.SmallIcons or ListViewStyle.LargeIcons ? CheckRoom : 0;

    /// <summary>The cell of an icon where the program gave none.</summary>
    public Size OwnIconCell => new(picture.Width + IconRoom, picture.Height + IconRoom);

    /// <summary>The room it was made for; for another one another is made.</summary>
    public Rect Room { get; }

    /// <summary>The cell each item has, or a whole row's.</summary>
    public Size Cell { get; }

    /// <summary>How high its columns' headings are; nothing where it shows none.</summary>
    public int Header { get; }

    /// <summary>Where its first column begins: before its left side where it is scrolled across.</summary>
    public int Left => list.Kind == ListViewStyle.List ? 0 : -list.PositionAcross;

    /// <summary>How far its items run down and across and how much of that shows at once: in rows, in columns of rows, or in
    /// pixels.</summary>
    public (int Most, int Page) Down { get; }

    public (int Most, int Page) Across { get; }

    /// <summary>The groups whose heading or footer shows, where they stand now.</summary>
    public IEnumerable<Block> BlocksInSight => blocks.Select(each => each.Scrolled(list.Position)).Where(each => each.Ends > Header && each.Head.Top < Room.Height);

    /// <summary>The group whose heading a point is on.</summary>
    public Block? HeadedBy(Point at) => at.Y < Header || blocks.FindIndex(each => each.Scrolled(list.Position).Head.Holds(at)) is not (>= 0 and int block) ? null : blocks[block].Scrolled(list.Position);

    /// <summary>The items of the group whose heading a point is on; none where it is on none.</summary>
    public int[] Headed(Point at) => HeadedBy(at) is { } block ? [.. Enumerable.Range(block.From, block.To - block.From).Select(At)] : [];

    /// <summary>A group as it stands now, by its place among them; none for one with no items.</summary>
    public Block? BlockIn(int group) => BlockOf(group) is >= 0 and int block ? blocks[block].Scrolled(list.Position) : null;

    /// <summary>The groups that have items, in the order they are seen: how many, each as it lies while nothing is scrolled, the one a place is in, and the one of a group, -1 for none.</summary>
    public int BlockCount => blocks.Count;

    public Block Blocks(int block) => blocks[block];

    public int BlockAt(int place) => blocks.FindIndex(each => place >= each.From && place < each.To);

    public int BlockOf(int group) => blocks.FindIndex(each => each.Group == group);

    /// <summary>Whether its items stand under their groups' headings.</summary>
    public bool IsGrouped { get; }

    /// <summary>Whether each item stands where its number says, and by nothing of those before it.</summary>
    public bool HasMeasure => HasRows || HasCells || (list.Kind == ListViewStyle.List && list.ColumnsMeasure > 0);

    /// <summary>Whether they are rows one under another, of one height.</summary>
    private bool HasRows => list.Kind == ListViewStyle.Details && !IsGrouped;

    /// <summary>Whether each has a cell of its own by its number, its words asked for only where they are needed: those the program has, which may be a hundred thousand.</summary>
    private bool HasCells => list.IsAsked && !IsGrouped && list.Kind is ListViewStyle.LargeIcons or ListViewStyle.SmallIcons or ListViewStyle.Tiles;

    /// <summary>How many it stands, and which it stands at a place, counted as a person sees them.</summary>
    public int Count => list.Count;

    /// <summary>How many of them show, those of folded groups counted after all others.</summary>
    public int Seen { get; private set; }

    public int At(int place) => order is null ? place : order[place];

    public int PlaceOf(int index) => placeOf is null ? index : placeOf[index];

    public (Rect Whole, Rect Icon, Rect Label) Of(int index)
    {
        if (HasRows)
        {
            return Moved(RowAt(index, Header + ((index - list.Position) * Cell.Height)), Left, 0);
        }
        if (HasCells)
        {
            return Moved(CellAt(index, index % PerRow * Cell.Width, index / PerRow * Cell.Height, grouped: false), Left, -list.Position);
        }
        return list.Kind == ListViewStyle.List ? SmallAt(((index / PerColumn) - list.PositionAcross) * Cell.Width, index % PerColumn * Cell.Height, Cell.Width) : Moved(places[index], Left, -list.Position);
    }

    /// <summary>Where an item is said to stand: at its picture's corner, or where that would be; at its cell's for a small one.</summary>
    public Point CornerOf(int index) => IsFree && list.At(index).Stands is { } stands ? stands : CornerIn(Of(index));

    private Point CornerIn((Rect Whole, Rect Icon, Rect Label) at)
    {
        (Rect whole, Rect icon, _) = at;
        return list.Kind switch
        {
            ListViewStyle.LargeIcons => new Point(whole.Left + ((whole.Width - Box - picture.Width) / 2), whole.Top + LabelEdges),
            ListViewStyle.Tiles => new Point(whole.Left + (IsFree ? 0 : TileGap), whole.Top - 1),
            ListViewStyle.Details or ListViewStyle.List => new Point(icon.Left, whole.Top),
            ListViewStyle.SmallIcons when HasEdges => new Point(whole.Left - (picture.Width + Box == 0 ? LabelEdges : 0), whole.Top - LabelEdges),
            _ => new Point(whole.Left, whole.Top),
        };
    }

    /// <summary>Whether small pictures stand a little inside their cells.</summary>
    private bool HasEdges => !(list.IsTurned || IsGrouped || HasCells);

    private static (Rect, Rect, Rect) Moved((Rect Whole, Rect Icon, Rect Label) at, int x, int y) => (at.Whole.Offset(x, y), at.Icon.Offset(x, y), at.Label.Offset(x, y));

    /// <summary>The places of the items that may show between two heights, and a row more on each side; those of a list across it all.</summary>
    public (int From, int To) Between(int top, int bottom)
    {
        if (HasRows)
        {
            return (Math.Clamp(list.Position + ((top - Header) / Cell.Height), 0, Count), Math.Clamp(list.Position + ((bottom - Header) / Cell.Height) + 1, 0, Count));
        }
        if (list.Kind == ListViewStyle.List)
        {
            return (Math.Min(Count, list.PositionAcross * PerColumn), Math.Min(Count, (list.PositionAcross + (Room.Width / Math.Max(1, Cell.Width)) + 1) * PerColumn));
        }
        if (HasCells)
        {
            // None but those in sight, as each is asked for.
            int high = Math.Max(1, Cell.Height), first = Math.Max(0, top + list.Position) / high, last = Math.Max(first + 1, (bottom + list.Position + high - 1) / high);
            return (Math.Min(Count, first * PerRow), Math.Min(Count, last * PerRow));
        }
        int from = Math.Max(0, RowBefore(top + list.Position) - 1), to = RowBefore(bottom + list.Position) + 1;
        return rows.Count == 0 ? (0, 0) : (rows[from].First, to < rows.Count ? rows[to].First : Seen);
    }

    /// <summary>The places of the items that an area may touch, those the list is scrolled past too.</summary>
    public (int From, int To) Within(Rect area)
    {
        if (list.Kind == ListViewStyle.List)
        {
            int wide = Math.Max(1, Cell.Width);
            return (Math.Clamp((list.PositionAcross + (area.Left / wide) - 1) * PerColumn, 0, Count), Math.Clamp((list.PositionAcross + (area.Right / wide) + 1) * PerColumn, 0, Count));
        }
        return Between(area.Top - Cell.Height, area.Bottom);
    }

    /// <summary>The last row that begins no lower than a height.</summary>
    public int RowBefore(int top)
    {
        (int low, int high) = (0, rows.Count);
        while (low < high)
        {
            int middle = (low + high) / 2;
            list.Steps++;
            (low, high) = rows[middle].Top <= top ? (middle + 1, high) : (low, middle);
        }
        return Math.Max(0, low - 1);
    }

    /// <summary>The item a point is on, anywhere across its row or its cell; none where there is none.</summary>
    public int Under(Point at)
    {
        if (HasRows)
        {
            int row = list.Position + ((at.Y - Header) / Cell.Height);
            return at.Y >= Header && row < Count ? row : -1;
        }
        if (list.Kind == ListViewStyle.List)
        {
            int down = at.Y / Cell.Height, held = ((list.PositionAcross + (at.X / Math.Max(1, Cell.Width))) * PerColumn) + down;
            return at.X >= 0 && at.Y >= 0 && down < PerColumn && held < Count ? held : -1;
        }
        (int from, int to) = Between(at.Y, at.Y);
        for (int place = from; place < to; place++)
        {
            Rect whole = Of(At(place)).Whole;
            if (list.Kind == ListViewStyle.Details ? at.Y >= whole.Top && at.Y < whole.Bottom : whole.Holds(at))
            {
                return At(place);
            }
        }
        return -1;
    }

    /// <summary>How many rows of cells there are, the row a place is in, and the places in one.</summary>
    public int Rows => rows.Count;

    public int RowOf(int place)
    {
        (int low, int high) = (0, rows.Count);
        while (low < high)
        {
            int middle = (low + high) / 2;
            list.Steps++;
            (low, high) = rows[middle].First <= place ? (middle + 1, high) : (low, middle);
        }
        return low - 1;
    }

    public (int From, int To) InRow(int row) => (rows[row].First, row + 1 < rows.Count ? rows[row + 1].First : Seen);

    /// <summary>The row nearest to a height, as it lies while nothing is scrolled.</summary>
    public int Nearest(int top)
    {
        int before = RowBefore(top);
        return before + 1 < rows.Count && rows[before + 1].Top - top < Math.Abs(top - rows[before].Top) ? before + 1 : before;
    }

    public int TopOf(int row) => rows[row].Top;

    /// <summary>How wide a tile's words may be in a font so high: as Windows has it at four sizes, between them in proportion and no wider than at the largest.</summary>
    private static int TileWords(int line)
    {
        ReadOnlySpan<(int Line, int Width)> measured = [(13, 158), (15, 218), (21, 278), (24, 318)];
        int next = 1;
        while (next < measured.Length - 1 && measured[next].Line < line)
        {
            next++;
        }
        ((int from, int narrow), (int to, int wide)) = (measured[next - 1], measured[next]);
        return Math.Clamp(narrow + ((line - from) * (wide - narrow) / (to - from)), narrow / 2, measured[^1].Width);
    }

    /// <summary>How many items stand side by side, and how many under one another, where they fill it in cells.</summary>
    public int PerRow => Math.Max(1, (Room.Width - (IsGrouped && list.Kind == ListViewStyle.SmallIcons && Room.Width == list.WidthWithoutBar ? Frames.ScrollBar : 0)) / Math.Max(1, Cell.Width));

    /// <summary>How high the view is while it has no bar across.</summary>
    public int High { get; }

    /// <summary>In a list those there is room for over its bar, which is left free where it has none too.</summary>
    public int PerColumn => Math.Max(1, (list.Kind == ListViewStyle.List ? High - Frames.ScrollBar : Room.Height) / Math.Max(1, Cell.Height));

    private (int Most, int Page) Stand()
    {
        if (IsGrouped)
        {
            return StandInGroups();
        }
        if (HasRows)
        {
            return (list.Count, Math.Max(1, (Room.Height - Header) / Cell.Height));
        }
        if (list.Kind == ListViewStyle.List)
        {
            return (0, 1);
        }
        int foot = IsFree ? StandFreely() : StandInCells(0, list.Count, 0);
        // Pictures end with the last label, and not with its cell.
        return (list.Kind switch { _ when HasCells => foot, ListViewStyle.LargeIcons when list.Count > 0 => Furthest(place => place.Bottom) + LabelEdges, ListViewStyle.SmallIcons => Furthest(place => place.Bottom), _ => foot }, Room.Height);
    }

    /// <summary>Whether each item stands where the program put it, and keeps its place whatever becomes of the others, in a list that doesn't arrange them.</summary>
    public bool IsFree => !list.Arranges && !list.IsAsked && !IsGrouped && list.Kind is ListViewStyle.LargeIcons or ListViewStyle.SmallIcons or ListViewStyle.Tiles;

    /// <summary>How far those are moved to fit (<see cref="StandFreely"/>).</summary>
    public Point Shifted { get; private set; }

    /// <summary>Stands each item at its place, and one that has none yet in the first cell nobody stands in, which is its own from then on. Where they don't all fit in the view, they are
    /// moved to the left or up as far as it takes, or as there is room; how far down they go.</summary>
    private int StandFreely()
    {
        List<Rect> taken = [];
        for (int i = 0; i < list.Count; i++)
        {
            list.Steps++;
            if (list.At(i).Stands is { } stands)
            {
                (Rect, Rect, Rect) cell = CellAt(i, 0, 0, grouped: false);
                Point corner = CornerIn(cell);
                places[i] = Moved(cell, stands.X - corner.X, stands.Y - corner.Y);
                taken.Add(places[i].Whole);
            }
        }
        (int put, int next) = (taken.Count, 0);
        for (int i = 0; i < list.Count; i++)
        {
            if (list.At(i).Stands is not null)
            {
                continue;
            }
            do
            {
                places[i] = CellAt(i, next % PerRow * Cell.Width, next / PerRow * Cell.Height, grouped: false);
                next++;
            }
            while (taken.Exists(each => Meet(each, places[i].Whole)));
            list.At(i).Stands = CornerIn(places[i]);
            // Of those in cells only the last may reach into the next.
            taken.RemoveRange(put, taken.Count - put);
            taken.Add(places[i].Whole);
        }
        rows.Add((int.MinValue, 0));
        if (places.Length == 0)
        {
            return 0;
        }
        int beside = list.Kind == ListViewStyle.Tiles ? TileBeside : 0, within = list.Kind == ListViewStyle.SmallIcons ? LabelEdges : 0;
        int left = Math.Max(0, Math.Min(places.Min(place => place.Whole.Left) - within, Furthest(place => place.Right) - Room.Width));
        int top = Math.Max(0, Math.Min(places.Min(place => place.Whole.Top) - within, Furthest(place => place.Bottom) + beside - Room.Height));
        Shifted = new Point(left, top);
        for (int i = 0; i < places.Length; i++)
        {
            places[i] = Moved(places[i], -left, -top);
        }
        return Furthest(place => place.Bottom) + beside;

        static bool Meet(Rect one, Rect other) => one.Left < other.Right && other.Left < one.Right && one.Top < other.Bottom && other.Top < one.Bottom;
    }

    /// <summary>How far its items reach to a side; small pictures in no groups need a little more than that.</summary>
    private int Furthest(Func<Rect, int> side)
    {
        const int PastSmall = 4;
        return places.Length == 0 ? 0 : places.Max(place => side(place.Whole)) + (list.Kind == ListViewStyle.SmallIcons && !IsGrouped ? PastSmall : 0);
    }

    /// <summary>Stands the items from one place to another in rows of cells, from a height down; where the next would begin.</summary>
    private int StandInCells(int from, int to, int top)
    {
        // Tiles under a heading stand two pixels in and close to it.
        bool grouped = list.Kind == ListViewStyle.Tiles && IsGrouped;
        (int column, int y) = (0, top - (grouped ? 1 : 0));
        for (int place = from; place < to; place++)
        {
            int index = At(place);
            list.Steps++;
            int taken = list.Kind == ListViewStyle.SmallIcons && !HasCells ? Math.Max(1, (SmallWidth(index) + Cell.Width - 1) / Cell.Width) : 1;
            // One wider than the room left in its row begins there still, and runs past it.
            if (column >= PerRow)
            {
                (column, y) = (0, y + Cell.Height);
            }
            if (column == 0)
            {
                rows.Add((y, place));
            }
            if (!HasCells)
            {
                places[index] = CellAt(index, column * Cell.Width, y, grouped);
            }
            column += taken;
        }
        return from == to ? top : y + Cell.Height + (grouped ? 1 : 0);
    }

    /// <summary>An item in the cell that begins at a place.</summary>
    private (Rect, Rect, Rect) CellAt(int index, int x, int y, bool grouped) => list.Kind switch
    {
        ListViewStyle.LargeIcons => LargeAt(index, x, y),
        ListViewStyle.Tiles => TileAt(x + (grouped || list.IsTurned || IsFree ? TileGap : 0), y + (list.IsTurned ? 1 : TileGap)),
        _ => !HasEdges ? SmallAt(x, y, SmallWidth(index)) : SmallAt(x + (picture.Width + Box == 0 ? LabelEdges : 0), y + LabelEdges, SmallWidth(index)),
    };

    private (int Most, int Page) StandInGroups()
    {
        Dictionary<int, int> known = [];
        for (int i = 0; i < list.Groups.Count; i++)
        {
            known.TryAdd(list.Groups[i].Id, i);
        }
        // Those of no group stand last, and after them those that don't show.
        bool[] folded = [.. list.Groups.Select(group => group.IsFolded), false];
        int[] groupOf = [.. Enumerable.Range(0, list.Count).Select(index => known.GetValueOrDefault(list.At(index).Group, list.Groups.Count))];
        order = [.. Enumerable.Range(0, list.Count).OrderBy(index => folded[groupOf[index]]).ThenBy(index => groupOf[index])];
        placeOf = new int[order.Length];
        for (int place = 0; place < order.Length; place++)
        {
            placeOf[order[place]] = place;
        }
        Dictionary<int, (int From, int To)> held = [];
        for (int from = 0, to; from < order.Length; from = to)
        {
            int group = groupOf[order[from]];
            for (to = from + 1; to < order.Length && groupOf[order[to]] == group; to++)
            {
            }
            held[group] = (from, to);
        }
        Seen = held.Where(each => !folded[each.Key]).Select(each => each.Value.To).DefaultIfEmpty().Max();
        int y = Header;
        foreach ((int group, (int from, int to)) in held.OrderBy(each => each.Key))
        {
            ListView.Group? of = group < list.Groups.Count ? list.Groups[group] : null;
            int pictured = of is not null && list.HeadingPictures is { } pictures && pictures.Holds(of.Picture) ? pictures.Height + PictureEdges : 0;
            // Each of its lines has the same height in any font.
            int foot = of is { Footer.Length: > 0 } ? HeadingLine : 0, lines = of is { Subtitle.Length: > 0 } ? 2 : 1, stood = rows.Count;
            int under = y + Math.Max((lines * HeadingLine) + HeadingEdges, pictured), ends = (list.Kind == ListViewStyle.Details ? StandInRows(from, to, under) : StandInCells(from, to, under)) + GroupGap + foot;
            blocks.Add(new Block(group, from, to, new Rect(0, y, Room.Width, under), ends, folded[group] ? under : ends - foot - GroupGap, folded[group] ? under + foot : ends, folded[group]));
            y = ends;
            if (folded[group])
            {
                // How far it would go is told of it still.
                y = under + foot;
                rows.RemoveRange(stood, rows.Count - stood);
                for (int place = from; place < to; place++)
                {
                    places[order[place]] = default;
                }
            }
        }
        return (y + GroupsBelow - Header, Room.Height - Header);
    }

    /// <summary>Stands items in rows one under another, a pixel apart as rows in groups are; where the next would begin.</summary>
    private int StandInRows(int from, int to, int y)
    {
        for (int place = from; place < to; place++)
        {
            places[order![place]] = RowAt(order[place], y);
            rows.Add((y, place));
            y += Cell.Height + 1;
            list.Steps++;
        }
        return y;
    }

    private (Rect, Rect, Rect) RowAt(int index, int y)
    {
        // Its label is the first column's, which need not stand first.
        int from = list.Columns.Count > 0 ? list.LeftOf(0) - Left : 0, first = from + (list.Columns.Count > 0 ? list.Columns[0].Width : 0);
        int icon = from + CellInset + (list.At(index).Indent * this.picture.Width) + (list.HasChecks ? CheckRoom : 0);
        Rect picture = new(icon, y, icon + this.picture.Width, y + Cell.Height);
        return (new Rect(0, y, Cell.Width, y + Cell.Height), picture, new Rect(picture.Right, y, Math.Max(picture.Right, first), y + Cell.Height));
    }

    private int LabelWidth(int index) => (list.At(index).Wide ??= list.Shown.Width(list.At(index).Cells[0], kerned: true)) + IconEdge;

    /// <summary>How wide an item's words are.</summary>
    public int WordsWidth(int index) => LabelWidth(index) - IconEdge;

    private int WidestLabel(int least)
    {
        for (int index = 0; index < list.Count; index++)
        {
            least = Math.Max(least, SmallWidth(index) + ListEdges);
            list.Steps++;
        }
        return least;
    }

    private int SmallWidth(int index) => Box + picture.Width + LabelWidth(index);

    private (Rect, Rect, Rect) SmallAt(int x, int y, int width)
    {
        Rect whole = new(x, y, x + width, y + Cell.Height);
        int icon = x + Box, label = icon + picture.Width;
        return (whole, new Rect(icon, y, label, whole.Bottom), new Rect(label, y, whole.Right, whole.Bottom));
    }

    /// <summary>An icon over its label, two lines of it at most.</summary>
    private (Rect, Rect, Rect) LargeAt(int index, int x, int y)
    {
        int high = Math.Max(picture.Height, Box > 0 ? CheckSize : 0) + IconEdge;
        (int room, int top) = (Cell.Width - 1, y + high + 1);
        // The box makes a cell wider, and not the name in it.
        int widest = room - Box - IconEdge;
        Rect words = LabelLines(list.At(index), widest);
        (int width, int height) = (Math.Min(widest, words.Width + IconEdge), words.Height + LabelEdges);
        Rect label = new(x + ((room - width) / 2), top, x + ((room - width) / 2) + width, top + height);
        return (new Rect(x, y, x + room, label.Bottom), new Rect(x, y, x + room, y + high), label);
    }

    /// <summary>The size a label's words take, broken into two lines at most.</summary>
    private Rect LabelLines(ListView.Item item, int room)
    {
        if (item.Broken is var (before, size) && before == room)
        {
            return size;
        }
        Lines words = new(list.Shown, item.Cells[0], new Rect(0, 0, room, 0), TextFormat.WordBreak | TextFormat.NoPrefix | TextFormat.CalculateOnly);
        size = new Rect(0, 0, Math.Min(words.WordsWidth, room), Math.Min(words.Height, 2 * list.Shown.Height));
        item.Broken = (room, size);
        return size;
    }

    private (Rect, Rect, Rect) TileAt(int x, int y)
    {
        int icon = picture.Width + TileEdge;
        Rect whole = new(x, y, x + Cell.Width - TileBeside, y + Cell.Height - TileGap);
        return (whole, new Rect(x, y, x + icon, whole.Bottom), new Rect(x + icon, y, whole.Right, whole.Bottom));
    }

    /// <summary>What of an item in a cell can be pressed: its box, its picture with a little beside it, and its name as far as its words go.</summary>
    public (Rect Box, Rect Icon, Rect Label) Pressed(int index)
    {
        const int Shifted = 3, BesidePicture = 8;
        (_, Rect icon, Rect label) = Of(index);
        switch (list.Kind)
        {
            case ListViewStyle.LargeIcons:
                int from = icon.Left + ((icon.Width - picture.Width - Box) / 2), down = icon.Top + ((icon.Height - CheckSize) / 2);
                Rect box = Box == 0 ? default : new Rect(from, down, from + CheckSize, down + CheckSize);
                return (box, new Rect(Math.Max(icon.Left, from + Box - BesidePicture), icon.Top, Math.Min(icon.Right, from + Box + picture.Width + BesidePicture), label.Top), label);
            case ListViewStyle.List:
                // With a box all that comes after it is pressed a little before where it shows.
                int begins = icon.Left - (Box > 0 ? Shifted : 0), name = begins + picture.Width;
                return (icon with { Left = icon.Left - Box, Right = begins }, icon with { Left = begins, Right = name }, label with { Left = name, Right = Math.Min(label.Right, name + LabelWidth(index)) });
            default:
                return (icon with { Left = icon.Left - Box, Right = icon.Left }, icon, label);
        }
    }

    /// <summary>What the ground of one chosen fills: its label, or where that has room for more than its words those and a little beside them.</summary>
    public Rect Shines(int index)
    {
        const int BesideRow = 8, BesideName = 4;
        Rect label = Of(index).Label;
        int words = WordsWidth(index);
        return list.Kind switch
        {
            ListViewStyle.Details => label with { Right = Math.Min(label.Right, label.Left + words + BesideRow) },
            ListViewStyle.List => label with { Right = Math.Min(label.Right, label.Left + words + BesideName) },
            ListViewStyle.Tiles => Tile(),
            _ => label,
        };

        Rect Tile()
        {
            (int down, int name, int under) = LinesOf(index);
            int widest = list.At(index).Cells.Take(list.Columns.Count).Skip(1).Select(cell => list.Shown.Width(cell, kerned: true)).Append(words).Max(), top = label.Top + down;
            return new Rect(label.Left, top, Math.Min(label.Right - TileEnd, label.Left + widest), top + ((name + under) * list.Shown.Height));
        }
    }

    /// <summary>How the words of a tile stand: how far down its label they begin, how many lines its name has, two at most, and how many of its other cells show under that, a line each.
    /// They stand in the middle, or where they are too many from the top, as many as there is room for.</summary>
    public (int Down, int Name, int Under) LinesOf(int index)
    {
        const int MostOfName = 2;
        Rect label = Of(index).Label;
        List<string> cells = list.At(index).Cells;
        int line = list.Shown.Height, others = Math.Max(0, Math.Min(cells.Count, list.Columns.Count) - 1);
        int name = Math.Clamp(new Lines(list.Shown, cells[0], new Rect(0, 0, label.Width - TileEnd, 0), TextFormat.WordBreak | TextFormat.NoPrefix | TextFormat.CalculateOnly).Height / line, 1, MostOfName);
        int down = Math.Max(0, (label.Height - ((name + others) * line)) / 2);
        return (down, name, Math.Clamp(((label.Height - down) / line) - name, 0, others));
    }

    /// <summary>A cell of an item's row: the first is the item's own, as wide as its whole.</summary>
    public (Rect Whole, Rect Icon, Rect Label) CellOf(int index, int cell)
    {
        (Rect whole, Rect icon, Rect label) = Of(index);
        if (cell <= 0)
        {
            return (whole, icon, label);
        }
        if (list.Kind == ListViewStyle.Tiles)
        {
            return InTile(index, cell, label);
        }
        // One there is no column for has no room, at the list's own edge.
        (int left, int wide) = cell < list.Columns.Count ? (list.LeftOf(cell), list.Columns[cell].Width) : (0, 0);
        Rect at = new(left, whole.Top, left + wide, whole.Bottom);
        return (cell < list.Columns.Count ? at : default, new Rect(at.Left, at.Top, at.Left + (list.HasCellPictures ? picture.Width : 0), at.Bottom), at);
    }

    /// <summary>A cell under a tile's name, as wide as its words. As on Windows it has a place only once it was drawn, and none where there is no room for it: its parts are then a point
    /// at the corner of the words, or nowhere for one that isn't the tile's.</summary>
    private (Rect Whole, Rect Icon, Rect Label) InTile(int index, int cell, Rect label)
    {
        const int MostOfName = 2;
        ListView.Item item = list.At(index);
        int line = list.Shown.Height;
        bool isOne = cell < Math.Min(item.Cells.Count, list.Columns.Count);
        Rect none = (item.IsDrawn ? (label.Height / line) - MostOfName < cell : isOne) ? new Rect(label.Left, label.Top, label.Left, label.Top) : default;
        (int down, int name, int under) = LinesOf(index);
        if (!item.IsDrawn || !isOne || cell > under)
        {
            return (default, none, none);
        }
        int top = label.Top + down + ((name + cell - 1) * line);
        Rect at = new(label.Left, top, Math.Min(label.Right, label.Left + list.Shown.Width(item.Cells[cell], kerned: true)), top + line);
        return (at, at, at);
    }

    /// <summary>The width a column needs for its cells, and for its heading where asked, which has the last one fill what the others leave.</summary>
    public int Needed(int column, bool heading)
    {
        const int Beside = 12, BesideFirst = 8, Least = 25;
        int cells = list.Measured.Select(item => list.Shown.Width(item.Text(column), kerned: true)).DefaultIfEmpty().Max() + (column == 0 ? BesideFirst : Beside);
        int first = column == 0 ? picture.Width + (list.HasChecks ? CheckRoom : 0) : 0;
        int title = heading ? list.Shown.Width(list.Columns[column].Text, kerned: true) + Beside : 0;
        int left = heading && list.Shows is [.., var last] && last == column ? Room.Width - list.Columns.Where((_, other) => other != column).Sum(other => other.Width) : 0;
        return Math.Max(Least, Math.Max(cells + first, Math.Max(title, left)));
    }
}
