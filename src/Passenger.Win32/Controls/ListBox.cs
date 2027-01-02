using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A list box: its rows' text and data, the chosen ones, in one column or as many as its height gives, each row drawn by
/// its holder where it asks.</summary>
internal sealed unsafe partial class ListBox(Window window) : SystemControl(window)
{
    private sealed class Row(string text, nint data, int height)
    {
        public string Text { get; } = text;
        public nint Data { get; set; } = data;
        public int Height { get; set; } = height;
        public bool Chosen { get; set; }
    }

    private const int DefaultHeight = 15, OwnColumnWidth = 120, TextLeft = 2;
    private const uint Line = 0xFF828790, White = 0xFFFFFFFF;

    private readonly List<Row> rows = [];

    /// <summary>The one row chosen where only one can be, or gone to where none can.</summary>
    private int current = -1;

    /// <summary>The row the keys are at, chosen or not, and the one that choosing several goes from.</summary>
    private int caret;
    private int anchor;

    private int first;

    /// <summary>How wide its holder says its rows are, and how far to the side it is scrolled.</summary>
    private int extent;
    private int across;

    private int height = DefaultHeight;
    private int columnWidth;

    /// <summary>Whether its style gave it a scroll bar, which then comes and goes as its rows need it.</summary>
    private readonly bool scrolls = window.Has(Style.VerticalScroll);

    private readonly bool scrollsAcross = window.Has(Style.HorizontalScroll) || window.Has(ListStyle.MultiColumn);

    protected override ControlEdge? Edge => Window.HasExtended(ExtendedStyle.ClientEdge) ? new ControlEdge(Line, White, Line) : null;

    private bool IsOwnerDrawn => (Window.Style & (ListStyle.OwnerDrawn | ListStyle.OwnerDrawnVariable)) != 0;

    private bool HasStrings => !IsOwnerDrawn || Window.Has(ListStyle.HasStrings);

    private bool IsMultiColumn => Window.Has(ListStyle.MultiColumn);

    private bool ChoosesNone => Window.Has(ListStyle.NoSelection);

    private bool ChoosesMany => (Window.Style & (ListStyle.MultipleSelection | ListStyle.ExtendedSelection)) != 0;

    /// <summary>How wide its columns are: where no program says so, fifteen letters of the system's old font, whatever its own is.</summary>
    private int ColumnWidth => columnWidth > 0 ? columnWidth : OwnColumnWidth;

    /// <summary>How many rows a column of several holds.</summary>
    private int PerColumn => Math.Max(1, Client.Height / height);

    protected override void FontChanged()
    {
        if (!IsOwnerDrawn)
        {
            height = Face.Height;
            rows.ForEach(row => row.Height = height);
            Resize();
        }
        Changed();
    }

    /// <summary>Asks for its size again, so it holds whole rows.</summary>
    private void Resize() => WindowKeeper.Put(Window, 0, Window.Bounds, Place.NoMove | Place.NoZOrder | Place.NoActivate);

    /// <summary>The height whole rows come to, where its style lets it cut none.</summary>
    private int Whole(int asked)
    {
        // By its style where it has no height yet, and no room for its edges.
        Rect around = Frames.Around(Window.Style, Window.ExtendedStyle);
        int edges = Math.Max(around.Top + around.Bottom, Window.Bounds.Height - Window.Client.Height);
        bool cuts = (Window.Style & (ListStyle.NotWholeRows | ListStyle.OwnerDrawnVariable)) != 0;
        return cuts || asked <= edges + height ? asked : edges + ((asked - edges) / height * height);
    }

    /// <summary>Its scroll bars there only while its rows run past it, unless its style keeps them.</summary>
    private void Changed()
    {
        bool kept = Window.Has(ListStyle.KeepsBar);
        if (!(scrolls && !IsMultiColumn) && !scrollsAcross)
        {
            Repaint();
            return;
        }
        (Extent? beside, Extent? down) = Settle(room => (!scrollsAcross ? null : IsMultiColumn ? ColumnsIn(room, kept) : new Extent(extent, room.Width),
            scrolls && !IsMultiColumn ? new Extent(rows.Count, FittingIn(room.Height), kept) : null));
        if (beside is { } wide)
        {
            across = IsMultiColumn ? across : wide.Within(across);
            Scrolls(upright: false, wide, IsMultiColumn ? first / PerColumn : across);
        }
        if (down is { } shown)
        {
            Scrolls(upright: true, shown, first);
        }
        Repaint();
    }

    /// <summary>Its rows in columns: the bar takes rows from each, and so may be what makes another one needed.</summary>
    private Extent ColumnsIn(Size room, bool kept)
    {
        int each = Math.Max(1, room.Height / height);
        return new Extent((rows.Count + each - 1) / each, Math.Max(1, room.Width / ColumnWidth), kept);
    }

    /// <summary>How many rows fit from the first shown, the last of them whole.</summary>
    private int Fitting => FittingIn(Client.Height);

    private int FittingIn(int room)
    {
        if (!Window.Has(ListStyle.OwnerDrawnVariable))
        {
            return Math.Max(1, room / height);
        }
        int at = rows.Count;
        while (at > 0 && room >= rows[at - 1].Height)
        {
            room -= rows[--at].Height;
        }
        return Math.Max(1, rows.Count - at);
    }

    private Rect RowAt(int index)
    {
        if (IsMultiColumn)
        {
            int x = ((index / PerColumn) - (first / PerColumn)) * ColumnWidth;
            int y = (index % PerColumn) * height;
            return new Rect(x, y, x + ColumnWidth, y + height);
        }
        int top = index >= first ? rows.Skip(first).Take(index - first).Sum(row => row.Height) : -rows.Skip(index).Take(first - index).Sum(row => row.Height);
        return new Rect(0, top, Client.Width, top + (index < rows.Count ? rows[index].Height : height));
    }

    private bool Holds(nint index) => index >= 0 && index < rows.Count;

    /// <summary>The next row behind one that begins with words, or is them whole, round again from the top; -1 where there is none, as for no words at all.</summary>
    public static int Find(string[] rows, string words, int after, bool whole)
    {
        if (words.Length == 0)
        {
            return -1;
        }
        int begins = after < 0 || after >= rows.Length ? 0 : after + 1;
        return Enumerable.Range(0, rows.Length).Select(by => (begins + by) % rows.Length)
            .FirstOrDefault(row => whole ? string.Equals(rows[row], words, StringComparison.CurrentCultureIgnoreCase) : rows[row].StartsWith(words, StringComparison.CurrentCultureIgnoreCase), -1);
    }

    private int Insert(int at, nint given)
    {
        Row row = HasStrings ? new Row(given == 0 ? string.Empty : new string((char*)given), 0, height) : new Row(string.Empty, given, height);
        at = at < 0 || at > rows.Count ? rows.Count : at;
        rows.Insert(at, row);
        current = current >= at ? current + 1 : current;
        if (Window.Has(ListStyle.OwnerDrawnVariable))
        {
            row.Height = Measure(at, row);
        }
        Changed();
        return at;
    }

    /// <summary>Asks its holder how high a row is (WM_MEASUREITEM).</summary>
    private int Measure(int index, Row? row)
    {
        MeasuringItem asked = new() { Kind = OwnerDrawn.ListBox, Id = (uint)Window.Id, Item = (uint)index, Width = (uint)Client.Width, Height = (uint)height, Data = row?.Data ?? 0 };
        Desk.Tell(Window, Wm.MeasureItem, Window.Id, (nint)(&asked));
        return Math.Max(1, (int)asked.Height);
    }

    private void Choose(int index, bool chosen)
    {
        foreach (Row row in index < 0 ? rows : [rows[index]])
        {
            row.Chosen = chosen;
        }
        if (chosen && index >= 0)
        {
            (caret, anchor) = (index, index);
            Reveal(caret);
        }
        Repaint();
    }

    private void ChooseAlone(int index)
    {
        rows.ForEach(row => row.Chosen = false);
        current = Holds(index) ? index : -1;
        if (current >= 0)
        {
            rows[current].Chosen = true;
            (caret, anchor) = (current, current);
            Reveal(caret);
        }
        Repaint();
    }

    private void Remove(int index)
    {
        rows.RemoveAt(index);
        current = current == index ? -1 : current > index ? current - 1 : current;
        ScrollTo(first);
        if (caret >= index && caret > 0)
        {
            caret--;
            Reveal(caret);
        }
        anchor = Math.Min(anchor, caret);
    }

    /// <summary>Scrolls no more than it must for a row to show whole.</summary>
    private void Reveal(int index)
    {
        if (!Holds(index))
        {
            return;
        }
        if (index < first)
        {
            ScrollTo(index);
        }
        else if (IsMultiColumn)
        {
            int column = index / PerColumn, last = Math.Max(1, Client.Width / ColumnWidth) - 1;
            if (column > (first / PerColumn) + last)
            {
                ScrollTo((column - last) * PerColumn);
            }
        }
        else if (RowAt(index).Bottom > Client.Height)
        {
            int top = index;
            for (int room = Client.Height - rows[index].Height; top > 0 && room >= rows[top - 1].Height; top--)
            {
                room -= rows[top - 1].Height;
            }
            ScrollTo(top);
        }
    }

    private void ScrollTo(int index)
    {
        first = IsMultiColumn ? Math.Clamp(index / PerColumn, 0, Math.Max(0, ((rows.Count + PerColumn - 1) / PerColumn) - Math.Max(1, Client.Width / ColumnWidth))) * PerColumn : Math.Clamp(index, 0, Math.Max(0, rows.Count - Fitting));
        Changed();
    }

    protected override bool KeepsShown => true;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        if (Used(message, w, l) is { } done)
        {
            return done;
        }
        switch (message)
        {
            case Wm.Create:
                if (IsMultiColumn)
                {
                    Window.Style &= ~Style.VerticalScroll;
                    WindowKeeper.Reframe(Window);
                }
                if (Window.Has(ListStyle.OwnerDrawn))
                {
                    height = Measure(0, null);
                    Resize();
                }
                Changed();
                return 0;
            case Wm.WindowPosChanging when ((Placing*)l)->Flags is var flags && (flags & Place.NoSize) == 0:
                ((Placing*)l)->Height = Whole(((Placing*)l)->Height);
                return 0;
            case Wm.Size:
                ScrollTo(first);
                return 0;
            case Lb.AddString:
                int at = Window.Has(ListStyle.Sort) && HasStrings && l != 0 ? Alphabet.Behind(rows, row => row.Text, new string((char*)l)) : -1;
                return Insert(at, l);
            case Lb.InsertString:
                return w > rows.Count ? Lb.Error : Insert((int)w, l);
            case Lb.DeleteString:
                if (!Holds(w))
                {
                    return Lb.Error;
                }
                Remove((int)w);
                return rows.Count;
            case Lb.ResetContent:
                rows.Clear();
                (current, caret, anchor, first, across) = (-1, 0, 0, 0, 0);
                Changed();
                return 0;
            case Lb.SetSel:
                if (!ChoosesMany || (l >= 0 && !Holds(l)))
                {
                    return Lb.Error;
                }
                Choose((int)l, w != 0);
                return 0;
            case Lb.SetCurSel:
                ChooseAlone((int)w);
                return current;
            case Lb.GetCurSel:
                return ChoosesMany ? caret : current;
            case Lb.GetCaretIndex:
                return caret;
            case Lb.SetCaretIndex when Holds(w):
                caret = (int)w;
                Reveal(caret);
                Repaint();
                return 0;
            case Lb.SetCaretIndex:
                return Lb.Error;
            case Lb.GetSel:
                return !Holds(w) ? Lb.Error : rows[(int)w].Chosen ? 1 : 0;
            case Lb.GetSelCount:
                return ChoosesMany ? rows.Count(row => row.Chosen) : Lb.Error;
            case Lb.GetSelItems:
                int[] chosen = [.. Enumerable.Range(0, rows.Count).Where(index => rows[index].Chosen).Take((int)w)];
                chosen.CopyTo(new Span<int>((int*)l, (int)w));
                return chosen.Length;
            case Lb.GetText when Holds(w) && !HasStrings:
                *(nint*)l = rows[(int)w].Data;
                return sizeof(nint);
            case Lb.GetText when Holds(w):
                return Strings.Put(rows[(int)w].Text, (char*)l, int.MaxValue);
            case Lb.GetTextLen when Holds(w):
                return rows[(int)w].Text.Length;
            case Lb.GetItemData when Holds(w):
                return rows[(int)w].Data;
            case Lb.SetItemData when Holds(w):
                rows[(int)w].Data = l;
                return 0;
            case Lb.GetText or Lb.GetTextLen or Lb.GetItemData or Lb.SetItemData:
                return Lb.Error;
            case Lb.GetCount:
                return rows.Count;
            case Lb.GetTopIndex:
                return first;
            case Lb.SetTopIndex:
                ScrollTo((int)w);
                return 0;
            case Lb.GetItemRect:
                // One out of sight has none.
                Rect asked = RowAt((int)w);
                bool seen = Holds(w) && asked.Bottom > 0 && asked.Top < Client.Height && asked.Right > 0 && asked.Left < Client.Width;
                *(Rect*)l = seen ? asked with { Right = asked.Right + across } : default;
                return seen ? 1 : Lb.Error;
            case Lb.SetItemHeight:
                if (Window.Has(ListStyle.OwnerDrawnVariable) && Holds(w))
                {
                    rows[(int)w].Height = (int)l;
                }
                else
                {
                    height = Math.Max(1, (int)l);
                    rows.ForEach(row => row.Height = height);
                    Resize();
                }
                Changed();
                return 0;
            case Lb.GetItemHeight:
                return Window.Has(ListStyle.OwnerDrawnVariable) && Holds(w) ? rows[(int)w].Height : height;
            case Lb.SetColumnWidth:
                columnWidth = (int)w;
                Changed();
                return 0;
            case Lb.ItemFromPoint:
                Point point = new((short)l, (short)(l >> 16));
                return Under(point) is { } under ? under : WindowKeeper.Pair(Nearest(point), 1);
            case Lb.FindString or Lb.SelectString or Lb.FindStringExact when HasStrings:
                int found = Find([.. rows.Select(row => row.Text)], new string((char*)l), (int)w, whole: message == Lb.FindStringExact);
                if (message == Lb.SelectString && found >= 0)
                {
                    ChooseAlone(found);
                }
                return found;
            case Lb.GetHorizontalExtent:
                return extent;
            case Lb.SetHorizontalExtent:
                // One in columns scrolls by those alone.
                extent = IsMultiColumn ? 0 : (int)w;
                Changed();
                return 0;
            case Lb.SetTabStops:
                stops = new ReadOnlySpan<int>((int*)l, l == 0 ? 0 : (int)w).ToArray();
                Repaint();
                return 1;
            case Lb.SetLocale:
                return 0;
            default:
                return null;
        }
    }

    /// <summary>The program's own tab stops, in quarters of a letter's width; none where it gave none.</summary>
    private int[] stops = [];

    /// <summary>Its tab stops for words so far from a row's left, where they are counted from.</summary>
    private TabStops Stops(int before)
    {
        const int Own = 32, Quarters = 4;
        int[] places = [.. stops.Select(Pixels)];
        return places.Length == 1 ? new TabStops(places[0], [], before) : new TabStops(Pixels(Own), places, before);

        int Pixels(int stop) => ((stop * Face.MiddleWidth) + (Quarters / 2)) / Quarters;
    }

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context, Window.IsEnabled ? Wm.ColorListBox : Wm.ColorStatic, SystemColor.Window));
        uint stands = Window.HasExtended(ExtendedStyle.Right) ? TextFormat.Right : 0;
        for (int i = first; i < rows.Count; i++)
        {
            Rect at = RowAt(i);
            at.Left -= across;
            bool isCaret = i == caret && (Desk.Focus == Window.Handle || (Picked is not null && rows[i].Chosen));
            if (IsMultiColumn ? at.Left >= Client.Width : at.Top >= Client.Height)
            {
                break;
            }
            if (IsOwnerDrawn)
            {
                Ask(context, OwnerDrawn.ListBox, i, (rows[i].Chosen ? OwnerDrawn.Selected : 0) | (isCaret ? OwnerDrawn.Focus : 0) | OwnersMarks, at, rows[i].Data);
                continue;
            }
            if (rows[i].Chosen)
            {
                context.Fill(at, SystemColors.Of(SystemColor.Highlight));
            }
            SKColor color = rows[i].Chosen ? SystemColors.Of(SystemColor.HighlightText) : Window.IsEnabled ? context.State.TextColor : SystemColors.Of(SystemColor.GrayText);
            uint tabs = Window.Has(ListStyle.UsesTabs) ? TextFormat.ExpandTabs : 0;
            Rect words = new(at.Left + (IsMultiColumn ? 0 : TextLeft), at.Top, at.Right - (stands == 0 ? 0 : TextLeft), at.Bottom);
            Write(context, rows[i].Text, words, TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | tabs | stands, color, tabs == 0 ? null : Stops(words.Left - at.Left));
            if (isCaret && (Picked is null ? MarksFocus : IsMarked))
            {
                MarkFocus(context, at);
            }
        }
    }
}
