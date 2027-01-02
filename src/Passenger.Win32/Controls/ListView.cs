using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A list view: its columns, items and their cells, kept as its messages give them; where each lies and how it is drawn is
/// <see cref="ListViewLayout"/>'s and its drawing's.</summary>
internal sealed unsafe partial class ListView : SystemControl
{
    /// <summary>LVITEM, and LVCOLUMN beside it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Given
    {
        public uint Mask;
        public int Index, Cell;
        public uint State, StateMask;
        public char* Text;
        public int Room, Picture;
        public nint Data;
        public int Indent, Group;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GivenColumn
    {
        public uint Mask;
        public int Format, Width;
        public char* Text;
        public int Room, Cell, Picture, Order;
    }

    internal sealed class Item
    {
        public List<string> Cells { get; } = [string.Empty];
        public nint Data { get; set; }
        public int Picture { get; set; } = -1;
        public uint State { get; set; }
        public int Indent { get; set; }
        public int Group { get; set; } = -1;

        /// <summary>Where it stands in a list that doesn't arrange its items (<see cref="ListViewLayout.IsFree"/>), once it has a place there.</summary>
        public Point? Stands { get; set; }

        public string Text(int cell) => cell < Cells.Count ? Cells[cell] : string.Empty;

        /// <summary>The pictures and states cells beside its first have of their own, by their columns: few programs give any.</summary>
        private Dictionary<int, (int Picture, uint State)>? beside;

        public (int Picture, uint State) Of(int cell) => beside?.TryGetValue(cell, out (int, uint) held) == true ? held : (-1, 0);

        public void Keep(int cell, int picture, uint state) => (beside ??= [])[cell] = (picture, state);

        /// <summary>A column has come at a place (<paramref name="by"/> 1), or the one there has gone (-1): what stood behind it goes with its cells.</summary>
        public void Shift(int at, int by) => beside = beside?.Where(held => by > 0 || held.Key != at).ToDictionary(held => held.Key >= at ? held.Key + by : held.Key, held => held.Value);

        /// <summary>How wide its words are, and how large they are broken into two lines in so much room, once that was looked at.</summary>
        public int? Wide { get; set; }

        public (int Room, Rect Size)? Broken { get; set; }

        /// <summary>Whether it was drawn as a tile, by which the places of its cells are known.</summary>
        public bool IsDrawn { get; set; }

        /// <summary>Its words or their font are others: how large they are is looked at again.</summary>
        public void Measure() => (Wide, Broken) = (null, null);
    }

    internal sealed class Column
    {
        public string Text { get; set; } = string.Empty;
        public int Width { get; set; }
        public int Format { get; set; }
        public int Picture { get; set; } = -1;
    }

    /// <summary>An item's parts given (LVIF_), a column's (LVCF_), and the states an item keeps (LVIS_).</summary>
    private const uint HasText = 0x1, HasPicture = 0x2, HasData = 0x4, HasState = 0x8, HasIndent = 0x10, HasGroup = 0x100, HasFormat = 0x1, HasWidth = 0x2, HasTitle = 0x4, HasTitlePicture = 0x10, HasPlace = 0x20;

    public const uint Focused = 0x1, Selected = 0x2, StateMask = 0xF000;

    /// <summary>A check box's two states, in the place of a picture's number.</summary>
    private const uint Unchecked = 0x1000, Checked = 0x2000;

    private const uint Line = 0xFF828790, White = 0xFFFFFFFF;

    private static readonly nint CallBack = -1;

    private uint back = 0xFFFFFF, wordsBack = uint.MaxValue;
    private uint ink;
    private uint extended;
    private nint large;
    private nint small;
    private nint states;
    private int shownDown;
    private int shownAcross;

    /// <summary>How its items stand in the rooms it may have by its bars, until they or what they stand by are others.</summary>
    private readonly List<ListViewLayout> laid = [];

    /// <summary>Its headings, a window of their own over its first rows.</summary>
    private ListHeadings? heads;

    /// <summary>The columns in the order they stand, where a person or the program put them in another than their own.</summary>
    private int[] stands = [];

    /// <summary>Whether its window has had a size, as it has once it is made: a column that comes later says nothing of small icons any more.</summary>
    private bool hasStood;

    /// <summary>Whether its items stood as icons once, by which rows after that don't turn it.</summary>
    private bool hasBegun;

    /// <summary>Whether its items stood in rows before it showed them as icons, where Windows stands them a pixel or two aside.</summary>
    public bool IsTurned { get; private set; }

    public ListView(Window window) : base(window)
    {
        Kind = (window.Style & ListViewStyle.KindMask) switch { 1 => ListViewStyle.Details, 2 => ListViewStyle.SmallIcons, 3 => ListViewStyle.List, _ => ListViewStyle.LargeIcons };
    }

    public int Kind { get; private set; }

    public List<Item> Items { get; } = [];

    public List<Column> Columns { get; } = [];

    /// <summary>How wide its columns say a name's cell is where it shows none of them, by one that came, or was sized, while it stood so; 0 where none does.</summary>
    public int ColumnsMeasure { get; private set; }

    /// <summary>The same as it was in a list last, which a list seen otherwise has again as it comes back.</summary>
    private int listMeasure;

    /// <summary>A column of some width says how wide a cell is: the first in a list, the last that came before its window stood among small icons.</summary>
    private void TakeMeasure(int column, bool isNew)
    {
        int width = Columns[column].Width;
        bool counts = Kind == ListViewStyle.List ? column == 0 : Kind == ListViewStyle.SmallIcons && isNew && !hasStood;
        ColumnsMeasure = counts && width > 0 ? width : ColumnsMeasure;
        listMeasure = Kind == ListViewStyle.List ? ColumnsMeasure : listMeasure;
    }

    /// <summary>Its groups in their order, and whether its items stand in them.</summary>
    public List<Group> Groups { get; } = [];

    public bool IsGrouped { get; private set; }

    public bool HasChecks => (extended & ListViewStyle.CheckBoxes) != 0;

    public bool HasHeader => Kind == ListViewStyle.Details && !Window.Has(ListViewStyle.NoHeader);

    /// <summary>The pictures its items show as it stands: large ones, or small.</summary>
    public ImageList? Pictures => ImageList.Of(Kind is ListViewStyle.LargeIcons or ListViewStyle.Tiles ? large : small);

    public Face Shown => Face;

    /// <summary>How wide it is while it has no bar down.</summary>
    public int WidthWithoutBar => Client.Width + (Window.Has(Style.VerticalScroll) ? Frames.ScrollBar : 0);

    /// <summary>How high it is while it has no bar across.</summary>
    public int HeightWithoutBar => Client.Height + (Window.Has(Style.HorizontalScroll) ? Frames.ScrollBar : 0);

    /// <summary>How far down it is scrolled, by whole rows where it shows its columns; and how far across, by columns of a list.</summary>
    public int Position => shownDown;

    /// <summary>The first of its items that may show.</summary>
    public int FirstShown => Count == 0 ? 0 : Layout.Between(0, Client.Height).From;

    public int PositionAcross => shownAcross;

    protected override ControlEdge? Edge => Window.HasExtended(ExtendedStyle.ClientEdge) ? new ControlEdge(Line, Window.HasDarkTheme ? (uint)Contexts.ColorOf(back) : White, Line) : null;

    /// <summary>The cell a program gives each large icon; none for its picture's own.</summary>
    public Size? IconCell { get; private set; }

    private nint Space(nint given)
    {
        const nint Own = -1;
        Size before = IconCell ?? Layout.OwnIconCell;
        IconCell = (int)given == Own ? null : new Size((ushort)given, (ushort)(given >> 16));
        Changed();
        return WindowKeeper.Pair(before.Width, before.Height);
    }

    /// <summary>The cell a program gives each tile (LVM_SETTILEVIEWINFO), 0 across or down where it leaves that to the list.</summary>
    public Size TileCell { get; private set; }

    /// <summary>LVTILEVIEWINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct TilesAsked
    {
        public uint Size, Mask, Flags;
        public Size Tile;
        public int Lines;
        public Rect Margin;
    }

    private nint Tiled(TilesAsked* asked)
    {
        const uint HasSize = 0x1, FixedWidth = 0x1, FixedHeight = 0x2;
        if ((asked->Mask & HasSize) != 0)
        {
            TileCell = new Size((asked->Flags & FixedWidth) != 0 ? asked->Tile.Width : 0, (asked->Flags & FixedHeight) != 0 ? asked->Tile.Height : 0);
        }
        return Done(1);
    }

    private ListViewLayout Layout => LaidIn(new Size(Client.Width, Client.Height));

    private ListViewLayout LaidIn(Size room)
    {
        if (laid.Find(each => (each.Room.Width, each.Room.Height, each.High) == (room.Width, room.Height, HeightWithoutBar)) is { } held)
        {
            return held;
        }
        // With no bar, with one and with both.
        const int Rooms = 3;
        if (laid.Count == Rooms)
        {
            laid.RemoveAt(0);
        }
        laid.Add(new ListViewLayout(this, new Rect(0, 0, room.Width, room.Height)));
        return laid[^1];
    }

    /// <summary>How many items were looked at to stand them all and to find some among them, which a test holds to what was asked of it.</summary>
    internal int Steps { get; set; }

    /// <summary>How many of the items it holds are chosen.</summary>
    private int chosenCount;

    /// <summary>Its columns in the order they stand.</summary>
    public int[] Shows => stands.Length == Columns.Count ? stands : [.. Enumerable.Range(0, Columns.Count)];

    public bool DragsHeads => (extended & ListViewStyle.DragsHeads) != 0;

    /// <summary>The items a column is as wide as: those that show, where the program has them.</summary>
    public IEnumerable<Item> Measured => !IsAsked ? Items : Enumerable.Range(shownDown, Math.Max(0, Math.Min(Count - shownDown, Layout.Down.Page))).Select(At);

    private bool Holds(nint index) => index >= 0 && index < Count;

    /// <summary>Where a column begins, before its left side where it is scrolled across.</summary>
    public int LeftOf(int column) => -shownAcross + Shows.TakeWhile(each => each != column).Sum(each => Columns[each].Width);

    /// <summary>The columns stand in another order.</summary>
    public void Stand(int[] order)
    {
        stands = order;
        Changed();
    }

    /// <summary>A column is of another width or says something else.</summary>
    public void Resized()
    {
        Changed();
        Head();
    }

    public void PressHead(int column) => Tell(HeadPressed, -1, column);

    /// <summary>Its headings where they belong, or none.</summary>
    private void Head()
    {
        const nint HeadsId = 0;
        if (!HasHeader || Window.IsEnding)
        {
            if (heads is { } none)
            {
                WindowKeeper.Show(none.Window, false);
            }
            return;
        }
        if (heads is null && Builtin.Part(Window, "SysHeader32", HeadsId, 0) is { } made && Builtin.Of<ListHeadings>(made) is { } strip)
        {
            (heads, strip.List) = (strip, this);
            Desk.Send(made, Wm.SetFont, FontHandle);
        }
        if (heads is not { } held)
        {
            return;
        }
        Rect place = new(0, 0, Client.Width, Layout.Header);
        if (held.Window.Bounds is var now && (now.Width != place.Width || now.Height != place.Height))
        {
            WindowKeeper.Put(held.Window, 0, place, Win32.Place.NoZOrder | Win32.Place.NoActivate);
        }
        WindowKeeper.Show(held.Window, true);
        Painter.Invalidate(held.Window);
    }

    private static string TextAt(char* text) => text == null || (nint)text == CallBack ? string.Empty : new string(text);

    /// <summary>Its items or what they stand by are others.</summary>
    private void Changed()
    {
        laid.Clear();
        Moved();
        Head();
    }

    /// <summary>It is scrolled, or of another size: its items stand to one another as they did.</summary>
    private void Moved()
    {
        asked.Clear();
        Scroll();
        Slid();
        Repaint();
    }

    /// <summary>One of many items came or went. Where each stands by those before it that is looked at once for all, before anything is asked of it or drawn;
    /// but at once until it has the bar it is gone through by, as that takes room a program may measure itself by.</summary>
    private void Filled()
    {
        if (laid is [.., { HasMeasure: false }] && Window.Has(Kind == ListViewStyle.List ? Style.HorizontalScroll : Style.VerticalScroll))
        {
            Later();
            return;
        }
        Changed();
    }

    protected override void CatchUp() => Changed();

    /// <summary>What a program fills it by, each of which finds it as it is.</summary>
    protected override bool Fills(uint message) => message is Lvm.InsertItem or Lvm.SetItem or Lvm.SetItemText or Lvm.GetItemText or Lvm.SetItemState or Lvm.GetItemState or Lvm.GetItem or Lvm.DeleteItem or Lvm.GetItemCount or Lvm.GetNextItem or Lvm.GetSelectedCount
        or Lvm.FindItem or Lvm.SortItems or Lvm.HasGroup or Lvm.IsGroupViewEnabled or Lvm.GetSelectionMark or Lvm.GetView or Lvm.GetExtendedStyle or Lvm.GetTooltips or Lvm.GetCallbackMask or Wm.SetRedraw or Wm.GetFont || (message == Lvm.SetItemCount && !IsAsked);

    /// <summary>How far its items were moved to fit as it was scrolled last (<see cref="ListViewLayout.Shifted"/>).</summary>
    private Point shifted;

    /// <summary>Its scroll bars there only while its items run past it.</summary>
    private void Scroll()
    {
        ListViewLayout at = Layout;
        // What shows stays where it is as the items are moved otherwise to fit.
        (shownAcross, shownDown) = at.IsFree ? (shownAcross + shifted.X - at.Shifted.X, shownDown + shifted.Y - at.Shifted.Y) : (shownAcross, shownDown);
        shifted = at.Shifted;
        (Extent? beside, Extent? down) = Settle(room => LaidIn(room) is var laid ? (new Extent(laid.Across.Most, laid.Across.Page), new Extent(laid.Down.Most, laid.Down.Page)) : default);
        Scrolls(upright: false, beside!.Value, shownAcross = beside.Value.Within(shownAcross));
        Scrolls(upright: true, down!.Value, shownDown = down.Value.Within(shownDown));
    }

    protected override void FontChanged()
    {
        Items.ForEach(item => item.Measure());
        if (heads is { } held)
        {
            Desk.Send(held.Window, Wm.SetFont, FontHandle);
        }
        Changed();
    }

    /// <summary>Whether its cells beside the first have pictures of their own (LVS_EX_SUBITEMIMAGES).</summary>
    public bool HasCellPictures => (extended & ListViewStyle.CellPictures) != 0;

    /// <summary>What a program gives of an item (LVITEM), told in a structure of its own: kept apart from a tree view's. A cell beside the
    /// first has words, a picture and a state of its own; the rest is the item's, which one isn't given for it. Whether it was taken.</summary>
    private bool Take(Item item, Given* given)
    {
        bool isBeside = given->Cell > 0;
        if (isBeside && ((given->Mask & ~(HasText | HasPicture | HasState)) != 0 || ((given->Mask & HasPicture) != 0 && given->Cell >= Columns.Count)))
        {
            return false;
        }
        if ((given->Mask & HasText) != 0)
        {
            while (item.Cells.Count <= given->Cell)
            {
                item.Cells.Add(string.Empty);
            }
            item.Cells[given->Cell] = TextAt(given->Text);
            item.Measure();
        }
        if (isBeside)
        {
            (int picture, uint state) = item.Of(given->Cell);
            (int, uint) now = ((given->Mask & HasPicture) != 0 ? given->Picture : picture, (given->Mask & HasState) != 0 ? (state & ~given->StateMask) | (given->State & given->StateMask) : state);
            if (now != (picture, state))
            {
                item.Keep(given->Cell, now.Item1, now.Item2);
            }
            return true;
        }
        item.Picture = (given->Mask & HasPicture) != 0 ? given->Picture : item.Picture;
        item.Data = (given->Mask & HasData) != 0 ? given->Data : item.Data;
        item.Indent = (given->Mask & HasIndent) != 0 ? given->Indent : item.Indent;
        item.Group = (given->Mask & HasGroup) != 0 ? given->Group : item.Group;
        item.State = (given->Mask & HasState) != 0 ? (item.State & ~given->StateMask) | (given->State & given->StateMask) : item.State;
        return true;
    }

    private void Fill(Item item, uint state, Given* into)
    {
        if ((into->Mask & HasText) != 0 && into->Text != null)
        {
            Strings.Put(item.Text(into->Cell), into->Text, into->Room);
        }
        // A picture of a cell is told only where cells have any.
        into->Picture = (into->Mask & HasPicture) == 0 || (into->Cell > 0 && !HasCellPictures) ? into->Picture : into->Cell > 0 ? item.Of(into->Cell).Picture : item.Picture;
        into->Data = (into->Mask & HasData) != 0 ? item.Data : into->Data;
        into->Indent = (into->Mask & HasIndent) != 0 && into->Cell <= 0 ? item.Indent : into->Indent;
        into->State = (into->Mask & HasState) != 0 ? (into->Cell > 0 ? item.Of(into->Cell).State : state) & into->StateMask : into->State;
        into->Group = (into->Mask & HasGroup) != 0 ? item.Group : into->Group;
    }

    private static void Take(Column column, GivenColumn* given)
    {
        column.Text = (given->Mask & HasTitle) != 0 ? TextAt(given->Text) : column.Text;
        column.Width = (given->Mask & HasWidth) != 0 ? given->Width : column.Width;
        column.Format = (given->Mask & HasFormat) != 0 ? given->Format : column.Format;
        column.Picture = (given->Mask & HasTitlePicture) != 0 ? given->Picture : column.Picture;
    }

    private void Tell(int at, GivenColumn* into)
    {
        const int HasWords = 0x4000;
        Column column = Columns[at];
        if ((into->Mask & HasTitle) != 0 && into->Text != null && into->Room > 0)
        {
            Strings.Put(column.Text, into->Text, into->Room);
        }
        into->Width = (into->Mask & HasWidth) != 0 ? column.Width : into->Width;
        into->Format = (into->Mask & HasFormat) != 0 ? column.Format | HasWords : into->Format;
        into->Picture = (into->Mask & HasTitlePicture) != 0 ? Math.Max(0, column.Picture) : into->Picture;
        into->Order = (into->Mask & HasPlace) != 0 ? Array.IndexOf(Shows, at) : into->Order;
    }

    protected override bool KeepsShown => true;

    protected override nint? Answer(uint message, nint w, nint l) => Used(message, w, l) ?? message switch
    {
        Wm.Notify when ((Notice*)l)->What == EdgeTwice => Fit(l),
        Wm.Notify when ((Notice*)l)->What == ToolTips.AsksWords => TellOf(),
        Wm.Notify => 0,
        Wm.Size => Sized(),
        >= Lvm.InsertGroup and <= Lvm.HasGroup or Lvm.IsGroupViewEnabled or Lvm.GetGroupRect or Lvm.GetGroupState => AnswerGroups(message, w, l),
        Lvm.GetColumn or Lvm.SetColumnOrder or Lvm.GetColumnOrder or Lvm.InsertColumn or Lvm.SetColumn or Lvm.DeleteColumn or Lvm.GetColumnWidth or Lvm.SetColumnWidth or Lvm.GetStringWidth => AnswerColumns(message, w, l),
        Lvm.GetItemCount => Count,
        Lvm.SetItemCount when IsAsked => Recount((int)w),
        Lvm.GetNextItem => Next((int)w, (uint)l),
        Lvm.GetItemRect or Lvm.GetSubItemRect when Holds(w) && IsHidden((int)w) => 0,
        Lvm.GetItemRect when Holds(w) => Place(Layout.Of((int)w), (Rect*)l, ((Rect*)l)->Left, Kind == ListViewStyle.SmallIcons ? Layout.Box : 0),
        Lvm.GetSubItemRect when Holds(w) && ((Rect*)l)->Top > 0 && Kind is not (ListViewStyle.Details or ListViewStyle.Tiles) => 0,
        Lvm.GetSubItemRect when Holds(w) => Place(Layout.CellOf((int)w, ((Rect*)l)->Top), (Rect*)l, ((Rect*)l)->Left),
        Lvm.SetItemPosition when Holds(w) => Put((int)w, *(Point*)l),
        Lvm.SetItemPositionPacked when Holds(w) => Put((int)w, new Point((short)l, (short)(l >> 16))),
        Lvm.GetItemPosition when Holds(w) => Positioned((int)w, (Point*)l),
        Lvm.GetTopIndex => Kind == ListViewStyle.Details && !Layout.IsGrouped ? shownDown : Kind == ListViewStyle.List ? shownAcross * Layout.PerColumn : 0,
        Lvm.GetCountPerPage => Layout.Down.Page,
        Lvm.FindItem => Find((int)w, l),
        Lvm.GetSelectedCount => IsAsked ? askedChosen.Count : chosenCount,
        Lvm.GetItemState => Holds(w) ? (nint)(StateOf((int)w) & (uint)l) : 0,
        Lvm.HitTest or Lvm.SubItemHitTest => Under((int*)l, cells: message == Lvm.SubItemHitTest, groups: w == -1),
        Lvm.EnsureVisible => Showed((int)w),
        Lvm.Scroll => Scrolled((int)w, (int)l),
        Lvm.SetIconSpacing => Space(l),
        Lvm.SortItems => Sort(w, l),
        Lvm.EditLabel => Write((int)w),
        Lvm.CancelEditLabel => Unwrite(),
        Lvm.GetEditControl => writing?.Handle ?? 0,
        Lvm.GetHeader => heads?.Window.Handle ?? 0,
        Lvm.GetSelectionMark => anchor < 0 ? focused : anchor,
        Lvm.GetFocusedGroup => headed,
        Lvm.SetSelectionMark => anchor = Math.Max(0, (int)l),
        Lvm.GetView => Kind,
        Lvm.GetExtendedStyle => (nint)extended,
        Lvm.GetTooltips => GivenTips,
        Lvm.SetTooltips => TakeTips(w),
        // Windows Forms asks a tip's greatest width of the list itself as the tip comes, which has none.
        Ttm.SetMostAcross => 0,
        Lvm.GetCallbackMask or Lvm.SetCallbackMask => 0,
        Lvm.SetItemCount => 1, // how many are to come, of which nothing is seen yet
        Lvm.SetTileViewInfo => Tiled((TilesAsked*)l),
        Lvm.RedrawItems or Lvm.Update or Lvm.Arrange or Lvm.SetBackImage or Lvm.GetTileViewInfo or Lvm.SetInsertMark or Lvm.SetInsertMarkColor or Lvm.GetInsertMarkColor => Done(1),
        _ => AnswerItems(message, w, l),
    };

    private nint Sized()
    {
        hasStood = true;
        Moved();
        Head();
        return 0;
    }

    private nint Done(nint answer)
    {
        Changed();
        return answer;
    }

    /// <summary>The next item after one that has the states asked (LVNI_): selected, or with the keys.</summary>
    private int Next(int after, uint wanted)
    {
        if ((wanted & Focused) != 0)
        {
            return focused > after && ((wanted & Selected) == 0 || IsChosen(focused)) ? focused : -1;
        }
        if ((wanted & Selected) == 0)
        {
            return after + 1 < Count ? after + 1 : -1;
        }
        if (IsAsked || chosenCount == 0)
        {
            return IsAsked ? askedChosen.Next(after) : -1;
        }
        if (chosenCount == 1 && Holds(focused) && IsChosen(focused))
        {
            return focused > after ? focused : -1;
        }
        return after + 1 > Items.Count ? -1 : Items.FindIndex(after + 1, item => (item.State & Selected) != 0);
    }

    /// <summary>How many items there are now that its holder has: those chosen past the end are no more.</summary>
    private nint Recount(int count)
    {
        askedCount = Math.Max(0, count);
        askedChosen.Remove(askedCount, int.MaxValue - 1);
        focused = focused < askedCount ? focused : -1;
        return Done(1);
    }

    private nint Showed(int index)
    {
        Reveal(index);
        return Holds(index) ? 1 : 0;
    }

    /// <summary>Scrolls by so many pixels, or rows as many as they come to.</summary>
    private nint Scrolled(int x, int y)
    {
        ListViewLayout at = Layout;
        shownDown += Kind == ListViewStyle.Details && !at.IsGrouped ? (int)Math.Round(y / (double)at.Cell.Height, MidpointRounding.AwayFromZero) : y;
        shownAcross += Kind == ListViewStyle.List ? 0 : x;
        Moved();
        Head();
        return 1;
    }

    private nint Unwrite()
    {
        writing?.End(taken: false);
        return 1;
    }

    /// <summary>What the headings tell of an edge pressed twice (HDN_DIVIDERDBLCLICK): the column is as wide as its cells.</summary>
    private const int EdgeTwice = -325;

    private nint Fit(nint told)
    {
        int column = *(int*)(told + sizeof(Notice));
        if (column >= 0 && column < Columns.Count)
        {
            heads?.Size(column, Layout.Needed(column, heading: false));
        }
        return 0;
    }

    /// <summary>The item after one by its data or its words (LVFINDINFO: how, the words, the data); none is told as -1.</summary>
    private nint Find(int after, nint asked)
    {
        const uint ByData = 0x1, ByWords = 0x2, ByStart = 0x8, NearestTo = 0x40;
        uint how = *(uint*)asked;
        if ((how & NearestTo) != 0)
        {
            Towards* towards = (Towards*)asked;
            return Nearest(towards->At, (int)towards->Way);
        }
        nint data = ((nint*)asked)[2];
        string words = (how & (ByWords | ByStart)) != 0 ? TextAt(((char**)asked)[1]) : string.Empty;
        return IsAsked ? -1 : Items.FindIndex(Math.Min(after + 1, Items.Count), item => (how & ByData) != 0 ? item.Data == data
            : (how & ByStart) != 0 ? item.Cells[0].StartsWith(words, StringComparison.CurrentCultureIgnoreCase) : string.Equals(item.Cells[0], words, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>LVFINDINFO as it asks for the item nearest to a point, in the direction of a key.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Towards
    {
        public uint How;
        public nint Words, Data;
        public Point At;
        public uint Way;
    }

    /// <summary>The item whose corner is nearest to a point and lies no further aside of it than on, in the direction of a key; nearest of all for a key of no direction. Home and End are the first and
    /// the last, and so is one that stands alone. Only items in cells are found so.</summary>
    /// <param name="but">The one it is asked from, which isn't told itself.</param>
    private int Nearest(Point from, int key, int but = -1)
    {
        if (Kind is ListViewStyle.Details or ListViewStyle.List || Count == 0)
        {
            return -1;
        }
        if (Count == 1 || key is VirtualKey.Home or VirtualKey.End)
        {
            return key == VirtualKey.End ? Count - 1 : 0;
        }
        (int found, long least) = (-1, long.MaxValue);
        ListViewLayout at = Layout;
        for (int i = 0; i < Count; i++)
        {
            Rect whole = at.Of(i).Whole;
            (long across, long down) = (whole.Left - from.X, whole.Top - from.Y);
            bool isThere = key switch
            {
                VirtualKey.Left => -across >= Math.Abs(down), VirtualKey.Right => across >= Math.Abs(down), VirtualKey.Up => -down >= Math.Abs(across), VirtualKey.Down => down >= Math.Abs(across), _ => true,
            };
            long far = (across * across) + (down * down);
            (found, least) = isThere && i != but && far < least ? (i, far) : (found, least);
        }
        return found;
    }

    /// <summary>A part of an item's place: its whole, its icon or its label (LVIR_).</summary>
    /// <param name="box">The room of a box that is told as one with the picture.</param>
    private static nint Place((Rect Whole, Rect Icon, Rect Label) at, Rect* into, int part, int box = 0)
    {
        const int Icon = 1, Label = 2, Chosen = 3;
        *into = part switch { Icon => at.Icon with { Left = at.Icon.Left - box }, Label => at.Label, Chosen => new Rect(at.Icon.Left, at.Whole.Top, at.Label.Right, at.Whole.Bottom), _ => at.Whole };
        return 1;
    }

    /// <summary>Whether it arranges its items itself (LVS_AUTOARRANGE), which then stand nowhere else whatever a program says.</summary>
    public bool Arranges => Window.Has(ListViewStyle.Arranges);

    private nint Put(int index, Point at)
    {
        if (!Layout.IsFree)
        {
            return 1;
        }
        At(index).Stands = at;
        return Done(1);
    }

    /// <summary>Its items have no places of their own any more: another view is shown, or it arranges them from now on.</summary>
    private void Unplace() => Items.ForEach(item => item.Stands = null);

    private nint Positioned(int index, Point* into)
    {
        *into = Layout.CornerOf(index);
        return 1;
    }

    private nint? AnswerItems(uint message, nint w, nint l)
    {
        const int LargePictures = 0, StatePictures = 2, HeadingPicturesKind = 3;
        Given* given = (Given*)l;
        switch (message)
        {
            case Lvm.InsertItem:
                Item made = new();
                Take(made, given);
                // Its box is empty as it comes, which is told of any not given so: a tick is set after.
                uint ticked = HasChecks ? made.State & StateMask : 0;
                made.State = HasChecks ? (made.State & ~StateMask) | Unchecked : made.State;
                int at = SortedPlace(made) ?? Math.Clamp(given->Index, 0, Items.Count);
                Items.Insert(at, made);
                (focused, anchor) = ((made.State & Focused) != 0 ? at : focused >= at ? focused + 1 : focused, anchor >= at ? anchor + 1 : anchor);
                made.State &= ~Focused;
                chosenCount += (made.State & Selected) != 0 ? 1 : 0;
                Filled();
                if (HasChecks && ticked != Unchecked)
                {
                    Told begins = new() { Index = at, Now = Unchecked, Before = ticked, Changed = HasState, Data = made.Data };
                    Send(HasChanged, ref begins.Header);
                }
                if ((made.State & Selected) != 0)
                {
                    Told chosen = new() { Index = at, Now = Selected, Changed = HasState, Data = made.Data };
                    Send(HasChanged, ref chosen.Header);
                }
                return at;
            case Lvm.SetItem when given->Cell > 0 && Holds(given->Index) && !IsAsked:
                return Take(Items[given->Index], given) ? Done(1) : 0;
            case Lvm.SetItem when Holds(given->Index) && !IsAsked:
                uint mask = given->Mask;
                given->Mask &= ~HasState;
                Take(Items[given->Index], given);
                given->Mask = mask;
                if ((mask & HasState) != 0)
                {
                    Set(given->Index, given->State, given->StateMask);
                }
                Filled();
                return 1;
            case Lvm.GetItem when Holds(given->Index):
                Fill(At(given->Index), StateOf(given->Index), given);
                return 1;
            case Lvm.GetItemText when Holds(w) && given->Text != null && given->Room > 0:
                given->Mask = HasText;
                Fill(At((int)w), 0, given);
                return new ReadOnlySpan<char>(given->Text, given->Room).IndexOf('\0') is >= 0 and int length ? length : given->Room;
            case Lvm.SetItemText when Holds(w) && !IsAsked:
                (given->Mask, given->Index) = (HasText, (int)w);
                Take(Items[(int)w], given);
                Filled();
                return 1;
            case Lvm.SetItemState:
                SetStates((int)w, given->State, given->StateMask);
                return 1;
            case Lvm.DeleteItem when Holds(w) && !IsAsked:
                // Windows gives a label up as any item goes, and not as one comes: what is written is of the item that stands at its number then.
                writing?.End(taken: false);
                if (!Holds(w))
                {
                    return 0;
                }
                Set((int)w, 0, Selected | Focused);
                Items.RemoveAt((int)w);
                (focused, anchor) = (focused > (int)w ? focused - 1 : focused, anchor > (int)w ? anchor - 1 : anchor);
                Filled();
                return 1;
            case Lvm.DeleteAllItems:
                writing?.End(taken: false);
                Items.Clear();
                (focused, anchor, askedCount, chosenCount) = (-1, -1, 0, 0);
                askedChosen.Clear();
                return Done(1);
            case Lvm.SetItem or Lvm.GetItem or Lvm.GetItemText or Lvm.SetItemText or Lvm.DeleteItem or Lvm.GetItemRect or Lvm.GetSubItemRect or Lvm.GetItemPosition:
                return 0;
            case Lvm.SetBackColor:
                back = (uint)l;
                return Done(1);
            case Lvm.SetTextColor:
                ink = (uint)l;
                return Done(1);
            case Lvm.SetTextBackColor:
                wordsBack = (uint)l;
                return 1;
            case Lvm.GetBackColor:
                return (nint)back;
            case Lvm.GetTextColor:
                return (nint)ink;
            case Lvm.GetTextBackColor:
                return (nint)wordsBack;
            case Lvm.GetImageList:
                return w switch { LargePictures => large, StatePictures => states, 1 => small, _ => 0 };
            case Lvm.SetImageList:
                if (w == HeadingPicturesKind)
                {
                    (nint last, headingPictures) = (headingPictures, l);
                    return Done(last);
                }
                nint before = w switch { LargePictures => large, StatePictures => states, _ => small };
                (large, small, states) = w switch { LargePictures => (l, small, states), StatePictures => (large, small, l), _ => (large, l, states) };
                return Done(before);
            case Lvm.SetExtendedStyle:
                uint style = extended;
                extended = w == 0 ? (uint)l : (extended & ~(uint)w) | ((uint)l & (uint)w);
                foreach (Item item in HasChecks && (style & ListViewStyle.CheckBoxes) == 0 ? Items : [])
                {
                    item.State |= (item.State & StateMask) == 0 ? Unchecked : 0;
                }
                return Done((nint)style);
            case Lvm.SetView:
                writing?.End(taken: true);
                if ((int)w != Kind)
                {
                    Unplace();
                }
                hasBegun |= Kind is not (ListViewStyle.Details or ListViewStyle.List);
                (Kind, ColumnsMeasure, IsTurned) = ((int)w, (int)w == ListViewStyle.List ? listMeasure : 0, IsTurned || (!hasBegun && (int)w != Kind));
                return Done(1);
            default:
                return null;
        }
    }

    /// <summary>Where an item goes in a list that keeps itself sorted by its words; none in one that doesn't.</summary>
    private int? SortedPlace(Item made)
    {
        bool up = Window.Has(ListViewStyle.SortedUp), down = Window.Has(ListViewStyle.SortedDown);
        if (!up && !down)
        {
            return null;
        }
        return Alphabet.Behind(Items, item => item.Cells[0], made.Cells[0], backwards: !up);
    }

    /// <summary>The states of an item, or of all where none is named.</summary>
    private void SetStates(int index, uint state, uint mask)
    {
        if (index >= 0)
        {
            if (Holds(index))
            {
                Set(index, state, mask);
            }
        }
        else if ((mask & Selected) != 0 && (state & Selected) == 0)
        {
            Let();
        }
        else if (IsAsked && Count > 0)
        {
            askedChosen.Add(0, Count - 1);
            Repaint();
            Told all = new() { Index = -1, Now = Selected, Changed = HasState };
            Send(HasChanged, ref all.Header);
        }
        else
        {
            for (int i = 0; i < Count; i++)
            {
                Set(i, state, mask);
            }
        }
    }

    private nint? AnswerColumns(uint message, nint w, nint l)
    {
        bool known = w >= 0 && w < Columns.Count;
        switch (message)
        {
            case Lvm.InsertColumn:
                int at = Math.Clamp((int)w, 0, Columns.Count);
                Column made = new();
                Take(made, (GivenColumn*)l);
                Columns.Insert(at, made);
                // What its items say in a column goes with it.
                Items.ForEach(item =>
                {
                    item.Cells.InsertRange(Math.Min(at, item.Cells.Count), at > 0 && at < item.Cells.Count ? [string.Empty] : []);
                    item.Shift(at, at > 0 ? 1 : 0);
                });
                TakeMeasure(at, isNew: true);
                return Done(at);
            case Lvm.GetColumn when known:
                Tell((int)w, (GivenColumn*)l);
                return 1;
            case Lvm.SetColumn when known:
                Take(Columns[(int)w], (GivenColumn*)l);
                return Done(1);
            case Lvm.DeleteColumn when known:
                Columns.RemoveAt((int)w);
                foreach (Item item in Items)
                {
                    // The second's picture is the item's own where it comes first.
                    item.Picture = w == 0 && Columns.Count > 0 ? item.Of(1).Picture : item.Picture;
                    item.Shift(w == 0 ? 1 : (int)w, -1);
                }
                foreach (Item item in Items.Where(item => w < item.Cells.Count && item.Cells.Count > 1))
                {
                    item.Cells.RemoveAt((int)w);
                    item.Measure();
                }
                return Done(1);
            case Lvm.GetStringWidth:
                return Shown.Width(TextAt((char*)l), kerned: true);
            case Lvm.GetColumnWidth:
                return known ? Columns[(int)w].Width : Kind == ListViewStyle.List ? Layout.Cell.Width : 0;
            case Lvm.SetColumnWidth when known:
                // As wide as its cells (LVSCW_AUTOSIZE), or as its heading too where that is wider.
                const int ByHeading = -2;
                int asked = (short)l;
                int width = asked < 0 ? Layout.Needed((int)w, asked == ByHeading) : asked;
                if (heads is { } strip)
                {
                    strip.Size((int)w, width);
                }
                Columns[(int)w].Width = heads is null ? width : Columns[(int)w].Width;
                TakeMeasure((int)w, isNew: false);
                return Done(1);
            case Lvm.SetColumnOrder when w == Columns.Count:
                Stand([.. new ReadOnlySpan<int>((int*)l, (int)w)]);
                return 1;
            case Lvm.GetColumnOrder when w == Columns.Count:
                Shows.CopyTo(new Span<int>((int*)l, (int)w));
                return 1;
            default:
                return 0;
        }
    }
}
