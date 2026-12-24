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

        public string Text(int cell) => cell < Cells.Count ? Cells[cell] : string.Empty;
    }

    internal sealed class Column
    {
        public string Text { get; set; } = string.Empty;
        public int Width { get; set; }
        public int Format { get; set; }
        public int Picture { get; set; } = -1;
    }

    /// <summary>An item's parts given (LVIF_), a column's (LVCF_), and the states an item keeps (LVIS_).</summary>
    private const uint HasText = 0x1, HasPicture = 0x2, HasData = 0x4, HasState = 0x8, HasIndent = 0x10, HasGroup = 0x100, HasFormat = 0x1, HasWidth = 0x2, HasTitle = 0x4, HasTitlePicture = 0x10;

    public const uint Focused = 0x1, Selected = 0x2, StateMask = 0xF000;

    private const uint Line = 0xFF828790, White = 0xFFFFFFFF;

    private static readonly nint CallBack = -1;

    private uint back = 0xFFFFFF;
    private uint ink;
    private uint extended;
    private nint large;
    private nint small;
    private nint states;
    private int shownDown;
    private int shownAcross;
    private ListViewLayout? layout;

    public ListView(Window window) : base(window)
    {
        Kind = (window.Style & ListViewStyle.KindMask) switch { 1 => ListViewStyle.Details, 2 => ListViewStyle.SmallIcons, 3 => ListViewStyle.List, _ => ListViewStyle.LargeIcons };
    }

    public int Kind { get; private set; }

    public List<Item> Items { get; } = [];

    public List<Column> Columns { get; } = [];

    /// <summary>Its groups' headings by their numbers, in their order, and whether its items stand in them.</summary>
    public List<(int Id, string Heading)> Groups { get; } = [];

    public bool IsGrouped { get; private set; }

    public bool HasChecks => (extended & ListViewStyle.CheckBoxes) != 0;

    public bool HasHeader => Kind == ListViewStyle.Details && !Window.Has(ListViewStyle.NoHeader);

    /// <summary>The pictures its items show as it stands: large ones, or small.</summary>
    public ImageList? Pictures => ImageList.Of(Kind is ListViewStyle.LargeIcons or ListViewStyle.Tiles ? large : small);

    public Face Shown => Face;

    public Rect Room => Client;

    /// <summary>How far down it is scrolled, by whole rows where it shows its columns; and how far across, by columns of a list.</summary>
    public int Position => shownDown;

    public int PositionAcross => shownAcross;

    protected override ControlEdge? Edge => Window.HasExtended(ExtendedStyle.ClientEdge) ? new ControlEdge(Line, Window.HasDarkTheme ? (uint)Contexts.ColorOf(back) : White, Line) : null;

    private ListViewLayout Layout => layout ??= new ListViewLayout(this);

    private bool Holds(nint index) => index >= 0 && index < Items.Count;

    private static string TextAt(char* text) => text == null || (nint)text == CallBack ? string.Empty : new string(text);

    private void Changed()
    {
        layout = null;
        Scroll();
        Repaint();
    }

    /// <summary>Its scroll bars there only while its items run past it, the one across first as it takes room from the other.</summary>
    private void Scroll()
    {
        (int across, int page) = Layout.Across;
        shownAcross = Math.Clamp(shownAcross, 0, Math.Max(0, across - page));
        Scrolls(upright: false, across, page, shownAcross);
        layout = null;
        (int down, int pageDown) = Layout.Down;
        shownDown = Math.Clamp(shownDown, 0, Math.Max(0, down - pageDown));
        Scrolls(upright: true, down, pageDown, shownDown);
        layout = null;
    }

    protected override void FontChanged() => Changed();

    /// <summary>What a program gives of an item (LVITEM), told in a structure of its own: kept apart from a tree view's.</summary>
    private void Take(Item item, Given* given)
    {
        if ((given->Mask & HasText) != 0)
        {
            while (item.Cells.Count <= given->Cell)
            {
                item.Cells.Add(string.Empty);
            }
            item.Cells[given->Cell] = TextAt(given->Text);
        }
        item.Picture = (given->Mask & HasPicture) != 0 ? given->Picture : item.Picture;
        item.Data = (given->Mask & HasData) != 0 ? given->Data : item.Data;
        item.Indent = (given->Mask & HasIndent) != 0 ? given->Indent : item.Indent;
        item.Group = (given->Mask & HasGroup) != 0 ? given->Group : item.Group;
        item.State = (given->Mask & HasState) != 0 ? (item.State & ~given->StateMask) | (given->State & given->StateMask) : item.State;
    }

    private void Tell(Item item, Given* into)
    {
        if ((into->Mask & HasText) != 0 && into->Text != null)
        {
            Strings.Put(item.Text(into->Cell), into->Text, into->Room);
        }
        into->Picture = (into->Mask & HasPicture) != 0 ? item.Picture : into->Picture;
        into->Data = (into->Mask & HasData) != 0 ? item.Data : into->Data;
        into->State = (into->Mask & HasState) != 0 ? item.State & into->StateMask : into->State;
        into->Group = (into->Mask & HasGroup) != 0 ? item.Group : into->Group;
    }

    private static void Take(Column column, GivenColumn* given)
    {
        column.Text = (given->Mask & HasTitle) != 0 ? TextAt(given->Text) : column.Text;
        column.Width = (given->Mask & HasWidth) != 0 ? given->Width : column.Width;
        column.Format = (given->Mask & HasFormat) != 0 ? given->Format : column.Format;
        column.Picture = (given->Mask & HasTitlePicture) != 0 ? given->Picture : column.Picture;
    }

    protected override bool KeepsShown => true;

    protected override nint? Answer(uint message, nint w, nint l) => message switch
    {
        Wm.Size => Done(0),
        >= Lvm.InsertGroup and <= Lvm.HasGroup or Lvm.IsGroupViewEnabled => AnswerGroups(message, w, l),
        Lvm.SetColumnOrder or Lvm.InsertColumn or Lvm.SetColumn or Lvm.DeleteColumn or Lvm.GetColumnWidth or Lvm.SetColumnWidth => AnswerColumns(message, w, l),
        Lvm.GetItemCount => Items.Count,
        Lvm.GetNextItem => Next((int)w, (uint)l),
        Lvm.GetItemRect when Holds(w) => Place(Layout.Of((int)w), (Rect*)l, ((Rect*)l)->Left),
        Lvm.GetSubItemRect when Holds(w) => Place(Layout.CellOf((int)w, ((Rect*)l)->Top), (Rect*)l, ((Rect*)l)->Left),
        Lvm.GetItemPosition when Holds(w) => Positioned((int)w, (Point*)l),
        Lvm.GetTopIndex => Kind == ListViewStyle.Details ? shownDown : 0,
        Lvm.FindItem => Find((int)w, l),
        Lvm.GetSelectedCount => Items.Count(item => (item.State & Selected) != 0),
        Lvm.GetItemState => Holds(w) ? (nint)(Items[(int)w].State & (uint)l) : 0,
        Lvm.HitTest or Lvm.SubItemHitTest => Under((int*)l),
        Lvm.GetView => Kind,
        Lvm.GetExtendedStyle => (nint)extended,
        Lvm.GetHeader or Lvm.GetTooltips or Lvm.SetTooltips or Lvm.GetEditControl or Lvm.GetCallbackMask or Lvm.SetCallbackMask => 0,
        Lvm.SetItemCount or Lvm.RedrawItems or Lvm.Update or Lvm.Arrange or Lvm.EnsureVisible or Lvm.Scroll or Lvm.SortItems or Lvm.SetItemPosition or Lvm.SetSelectionMark or Lvm.SetBackImage or Lvm.SetTileViewInfo or Lvm.GetTileViewInfo
            or Lvm.SetInsertMark or Lvm.SetInsertMarkColor or Lvm.GetInsertMarkColor => Done(1),
        _ => AnswerItems(message, w, l),
    };

    private nint Done(nint answer)
    {
        Changed();
        return answer;
    }

    /// <summary>The next item after one that has the states asked (LVNI_): selected, or with the keys.</summary>
    private int Next(int after, uint asked) => Items.FindIndex(after + 1, item => (asked & (Focused | Selected)) == 0 || (item.State & asked & (Focused | Selected)) != 0);

    /// <summary>The item after one by its data or its words (LVFINDINFO: how, the words, the data); none is told as -1.</summary>
    private nint Find(int after, nint asked)
    {
        const uint ByData = 0x1, ByWords = 0x2, ByStart = 0x8;
        uint how = *(uint*)asked;
        nint data = ((nint*)asked)[2];
        string words = (how & (ByWords | ByStart)) != 0 ? TextAt(((char**)asked)[1]) : string.Empty;
        return Items.FindIndex(Math.Min(after + 1, Items.Count), item => (how & ByData) != 0 ? item.Data == data
            : (how & ByStart) != 0 ? item.Cells[0].StartsWith(words, StringComparison.CurrentCultureIgnoreCase) : string.Equals(item.Cells[0], words, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>A part of an item's place: its whole, its icon or its label (LVIR_).</summary>
    private static nint Place((Rect Whole, Rect Icon, Rect Label) at, Rect* into, int part)
    {
        const int Icon = 1, Label = 2, Chosen = 3;
        *into = part switch { Icon => at.Icon, Label => at.Label, Chosen => new Rect(at.Icon.Left, at.Whole.Top, at.Label.Right, at.Whole.Bottom), _ => at.Whole };
        return 1;
    }

    private nint Positioned(int index, Point* into)
    {
        Rect at = Layout.Of(index).Whole;
        *into = new Point(at.Left, at.Top);
        return 1;
    }

    /// <summary>The item under a point, its part told with it (LVHITTESTINFO: the point, the flags, the item).</summary>
    private nint Under(int* asked)
    {
        const int Nowhere = 1, OnLabel = 4;
        Point point = new(asked[0], asked[1]);
        int under = Enumerable.Range(0, Items.Count).FirstOrDefault(index => Layout.Of(index).Whole.Holds(point), -1);
        (asked[2], asked[3]) = (under < 0 ? Nowhere : OnLabel, under);
        return under;
    }

    private nint? AnswerItems(uint message, nint w, nint l)
    {
        const int LargePictures = 0, StatePictures = 2;
        Given* given = (Given*)l;
        switch (message)
        {
            case Lvm.InsertItem:
                int at = Math.Clamp(given->Index, 0, Items.Count);
                Item made = new();
                Take(made, given);
                Items.Insert(at, made);
                return Done(at);
            case Lvm.SetItem when Holds(given->Index):
                Take(Items[given->Index], given);
                return Done(1);
            case Lvm.GetItem when Holds(given->Index):
                Tell(Items[given->Index], given);
                return 1;
            case Lvm.SetItemText when Holds(w):
                (given->Mask, given->Index) = (HasText, (int)w);
                Take(Items[(int)w], given);
                return Done(1);
            case Lvm.SetItemState:
                foreach (Item item in (int)w < 0 ? Items : Holds(w) ? [Items[(int)w]] : (IEnumerable<Item>)[])
                {
                    item.State = (item.State & ~given->StateMask) | (given->State & given->StateMask);
                }
                return Done(1);
            case Lvm.DeleteItem when Holds(w):
                Items.RemoveAt((int)w);
                return Done(1);
            case Lvm.DeleteAllItems:
                Items.Clear();
                return Done(1);
            case Lvm.SetItem or Lvm.GetItem or Lvm.SetItemText or Lvm.DeleteItem or Lvm.GetItemRect or Lvm.GetSubItemRect or Lvm.GetItemPosition:
                return 0;
            case Lvm.SetBackColor:
                back = (uint)l;
                return Done(1);
            case Lvm.SetTextColor:
                ink = (uint)l;
                return Done(1);
            case Lvm.SetTextBackColor:
                return 1;
            case Lvm.SetImageList:
                nint before = w switch { LargePictures => large, StatePictures => states, _ => small };
                (large, small, states) = w switch { LargePictures => (l, small, states), StatePictures => (large, small, l), _ => (large, l, states) };
                return Done(before);
            case Lvm.SetExtendedStyle:
                uint style = extended;
                extended = w == 0 ? (uint)l : (extended & ~(uint)w) | ((uint)l & (uint)w);
                return Done((nint)style);
            case Lvm.SetView:
                Kind = (int)w;
                return Done(1);
            default:
                return null;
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
                return Done(at);
            case Lvm.SetColumn when known:
                Take(Columns[(int)w], (GivenColumn*)l);
                return Done(1);
            case Lvm.DeleteColumn when known:
                Columns.RemoveAt((int)w);
                return Done(1);
            case Lvm.GetColumnWidth:
                return known ? Columns[(int)w].Width : Kind == ListViewStyle.List ? Layout.Cell.Width : 0;
            case Lvm.SetColumnWidth when known:
                // As wide as its cells (LVSCW_AUTOSIZE), or as its heading too where that is wider.
                const int ByCells = -1, ByHeading = -2;
                int asked = (short)l;
                Columns[(int)w].Width = asked is ByCells or ByHeading ? Layout.Needed((int)w, asked == ByHeading) : asked;
                return Done(1);
            case Lvm.SetColumnOrder:
                return 1;
            default:
                return 0;
        }
    }

    /// <summary>LVGROUP: its size, its mask, its heading, and further on its number.</summary>
    private nint? AnswerGroups(uint message, nint w, nint l)
    {
        const int HeadingAt = 8, NumberAt = 36;
        const uint HasHeading = 1;
        switch (message)
        {
            case Lvm.InsertGroup or Lvm.SetGroupInfo:
                int id = message == Lvm.InsertGroup ? *(int*)(l + NumberAt) : (int)w;
                int at = Groups.FindIndex(group => group.Id == id);
                string heading = (*(uint*)(l + sizeof(int)) & HasHeading) != 0 ? TextAt(*(char**)(l + HeadingAt)) : at >= 0 ? Groups[at].Heading : string.Empty;
                if (message == Lvm.SetGroupInfo)
                {
                    if (at >= 0)
                    {
                        Groups[at] = (id, heading);
                    }
                    return Done(at >= 0 ? id : -1);
                }
                int place = (int)w < 0 || w > Groups.Count ? Groups.Count : (int)w;
                Groups.Insert(place, (id, heading));
                return Done(place);
            case Lvm.RemoveGroup:
                return Done(Groups.RemoveAll(group => group.Id == (int)w) > 0 ? w : -1);
            case Lvm.RemoveAllGroups:
                Groups.Clear();
                return Done(0);
            case Lvm.EnableGroupView:
                bool changes = IsGrouped != (w != 0);
                IsGrouped = w != 0;
                return Done(changes ? 1 : 0);
            case Lvm.HasGroup:
                return Groups.Any(group => group.Id == (int)w) ? 1 : 0;
            case Lvm.IsGroupViewEnabled:
                return IsGrouped ? 1 : 0;
            default:
                return null;
        }
    }
}
