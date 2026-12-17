using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A list box: its rows' text and data, the chosen ones, in one column or as many as its height gives, each row drawn by
/// its holder where it asks.</summary>
internal sealed unsafe class ListBox(Window window) : SystemControl(window)
{
    private sealed class Row(string text, nint data, int height)
    {
        public string Text { get; } = text;
        public nint Data { get; set; } = data;
        public int Height { get; set; } = height;
        public bool Chosen { get; set; }
    }

    private const int DefaultHeight = 15, TextLeft = 2;
    private const uint Line = 0xFF828790, White = 0xFFFFFFFF;

    private readonly List<Row> rows = [];
    private int current = -1;
    private int first;
    private int height = DefaultHeight;
    private int columnWidth;

    /// <summary>Whether its style gave it a scroll bar, which then comes and goes as its rows need it.</summary>
    private readonly bool scrolls = window.Has(Style.VerticalScroll);

    private readonly bool scrollsAcross = window.Has(Style.HorizontalScroll) || window.Has(ListStyle.MultiColumn);

    protected override ControlEdge? Edge => Window.HasExtended(ExtendedStyle.ClientEdge) ? new ControlEdge(Line, White, Line) : null;

    private bool IsOwnerDrawn => (Window.Style & (ListStyle.OwnerDrawn | ListStyle.OwnerDrawnVariable)) != 0;

    private bool HasStrings => !IsOwnerDrawn || Window.Has(ListStyle.HasStrings);

    private bool IsMultiColumn => Window.Has(ListStyle.MultiColumn);

    private bool ChoosesMany => (Window.Style & (ListStyle.MultipleSelection | ListStyle.ExtendedSelection)) != 0;

    private int ColumnWidth => columnWidth > 0 ? columnWidth : DefaultHeight * Face.AverageWidth;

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
        int edges = Window.Bounds.Height - Window.Client.Height;
        bool cuts = (Window.Style & (ListStyle.NotWholeRows | ListStyle.OwnerDrawnVariable)) != 0;
        return cuts || asked <= edges + height ? asked : edges + ((asked - edges) / height * height);
    }

    /// <summary>Its scroll bars there only while its rows run past it, unless its style keeps them.</summary>
    private void Changed()
    {
        bool kept = Window.Has(ListStyle.KeepsBar);
        if (IsMultiColumn)
        {
            if (scrollsAcross)
            {
                // The bar takes rows from each column, and so may be what makes another column needed.
                int columns = (rows.Count + PerColumn - 1) / PerColumn;
                Scrolls(upright: false, columns, Math.Max(1, Client.Width / ColumnWidth), first / PerColumn, kept);
            }
        }
        else if (scrolls)
        {
            Scrolls(upright: true, rows.Count, Fitting, first, kept);
        }
        Repaint();
    }

    /// <summary>How many rows fit from the first shown, the last of them whole.</summary>
    private int Fitting
    {
        get
        {
            if (!Window.Has(ListStyle.OwnerDrawnVariable))
            {
                return Math.Max(1, Client.Height / height);
            }
            (int at, int room) = (rows.Count, Client.Height);
            while (at > 0 && room >= rows[at - 1].Height)
            {
                room -= rows[--at].Height;
            }
            return Math.Max(1, rows.Count - at);
        }
    }

    private Rect RowAt(int index)
    {
        if (IsMultiColumn)
        {
            int x = ((index - first) / PerColumn) * ColumnWidth;
            int y = (index % PerColumn) * height;
            return new Rect(x, y, x + ColumnWidth, y + height);
        }
        int top = index >= first ? rows.Skip(first).Take(index - first).Sum(row => row.Height) : -rows.Skip(index).Take(first - index).Sum(row => row.Height);
        return new Rect(0, top, Client.Width, top + (index < rows.Count ? rows[index].Height : height));
    }

    private bool Holds(nint index) => index >= 0 && index < rows.Count;

    private int Insert(int at, nint given)
    {
        Row row = HasStrings ? new Row(given == 0 ? string.Empty : new string((char*)given), 0, height) : new Row(string.Empty, given, height);
        at = at < 0 || at > rows.Count ? rows.Count : at;
        rows.Insert(at, row);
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
        Repaint();
    }

    private void ChooseAlone(int index)
    {
        rows.ForEach(row => row.Chosen = false);
        current = Holds(index) ? index : -1;
        if (current >= 0)
        {
            rows[current].Chosen = true;
            if (RowAt(current) is var row && (row.Top < 0 || row.Bottom > Client.Height))
            {
                ScrollTo(row.Top < 0 ? current : current - Fitting + 1);
            }
        }
        Repaint();
    }

    private void ScrollTo(int index)
    {
        first = IsMultiColumn ? index / PerColumn * PerColumn : Math.Clamp(index, 0, Math.Max(0, rows.Count - Fitting));
        Changed();
    }

    protected override bool KeepsShown => true;

    protected override nint? Answer(uint message, nint w, nint l)
    {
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
                int at = Window.Has(ListStyle.Sort) && HasStrings && l != 0 ? rows.FindIndex(row => string.Compare(row.Text, new string((char*)l), StringComparison.CurrentCultureIgnoreCase) > 0) : -1;
                return Insert(at, l);
            case Lb.InsertString:
                return w > rows.Count ? Lb.Error : Insert((int)w, l);
            case Lb.DeleteString:
                if (!Holds(w))
                {
                    return Lb.Error;
                }
                rows.RemoveAt((int)w);
                current = current == (int)w ? -1 : current > (int)w ? current - 1 : current;
                ScrollTo(first);
                return rows.Count;
            case Lb.ResetContent:
                rows.Clear();
                (current, first) = (-1, 0);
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
            case Lb.GetCurSel or Lb.GetCaretIndex:
                return current;
            case Lb.SetCaretIndex:
                current = (int)w;
                return 0;
            case Lb.GetSel:
                return !Holds(w) ? Lb.Error : rows[(int)w].Chosen ? 1 : 0;
            case Lb.GetSelCount:
                return ChoosesMany ? rows.Count(row => row.Chosen) : Lb.Error;
            case Lb.GetSelItems:
                int[] chosen = [.. Enumerable.Range(0, rows.Count).Where(index => rows[index].Chosen).Take((int)w)];
                chosen.CopyTo(new Span<int>((int*)l, (int)w));
                return chosen.Length;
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
                *(Rect*)l = seen ? asked : default;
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
                int under = Enumerable.Range(first, Math.Max(0, rows.Count - first)).FirstOrDefault(index => RowAt(index).Holds(point), -1);
                return under >= 0 ? under : WindowKeeper.Pair(Math.Max(0, rows.Count - 1), 1);
            case Lb.FindStringExact:
                string wanted = new((char*)l);
                return rows.FindIndex(row => string.Equals(row.Text, wanted, StringComparison.CurrentCultureIgnoreCase));
            case Lb.SetHorizontalExtent or Lb.SetTabStops or Lb.SetLocale:
                return 0;
            case Wm.LeftButtonDown when !Window.Has(ListStyle.NoSelection):
                int pressed = (int)(Answer(Lb.ItemFromPoint, 0, l) ?? 0);
                if (Holds(pressed))
                {
                    ChooseAlone(pressed);
                    Tell(ListStyle.SelectionChanged);
                }
                return 0;
            default:
                return null;
        }
    }

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context, Window.IsEnabled ? Wm.ColorListBox : Wm.ColorStatic, SystemColor.Window));
        for (int i = first; i < rows.Count; i++)
        {
            Rect at = RowAt(i);
            if (IsMultiColumn ? at.Left >= Client.Width : at.Top >= Client.Height)
            {
                break;
            }
            if (IsOwnerDrawn)
            {
                Ask(context, OwnerDrawn.ListBox, i, rows[i].Chosen ? OwnerDrawn.Selected : 0, at, rows[i].Data);
                continue;
            }
            if (rows[i].Chosen)
            {
                context.Fill(at, SystemColors.Of(SystemColor.Highlight));
            }
            SKColor color = rows[i].Chosen ? SystemColors.Of(SystemColor.HighlightText) : Window.IsEnabled ? context.State.TextColor : SystemColors.Of(SystemColor.GrayText);
            uint tabs = Window.Has(ListStyle.UsesTabs) ? TextFormat.ExpandTabs : 0;
            Write(context, rows[i].Text, new Rect(at.Left + (IsMultiColumn ? 0 : TextLeft), at.Top, at.Right, at.Bottom), TextFormat.SingleLine | TextFormat.NoPrefix | tabs, color);
        }
    }
}
