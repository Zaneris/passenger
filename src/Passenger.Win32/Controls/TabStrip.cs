using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A tab control: its tabs in a row or several at one of its sides, and the room its pages have.</summary>
internal sealed unsafe partial class TabStrip(Window window) : SystemControl(window)
{
    /// <summary>TCITEM.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public uint Mask, State, StateMask;
        public char* Text;
        public int Room, Picture;
        public nint Data;
    }

    private sealed class Tab
    {
        public string Text { get; set; } = string.Empty;
        public int Picture { get; set; } = -1;
        public nint Data { get; set; }

        /// <summary>What a program has said of it beside that it is the chosen one (TCIS_).</summary>
        public uint State { get; set; }

        /// <summary>Where it stands along its row, and which row.</summary>
        public int At { get; set; }
        public int Length { get; set; }
        public int Row { get; set; }
    }

    private const uint HasText = 1, HasPicture = 2, HasData = 8, HasState = 0x10, IsPressed = 1, IsLit = 2;

    /// <summary>The strip's room before its first tab and round its pages, between buttons, and the room of an upright tab's or a
    /// button's own edges.</summary>
    private const int Beside = 2, Pane = 4, ButtonGap = 3, FlatGap = 10, ButtonEdge = 2, PictureGap = 6, PictureEdges = 3, LeastCharacters = 6, WideAtFirst = 96;

    private readonly List<Tab> tabs = [];
    private int current = -1;
    private Size padding = new(6, 3);

    private int OwnLeast => (LeastCharacters * Face.AverageWidth) + (2 * padding.Width);

    /// <summary>The least width a program gives its tabs; none for that of six letters.</summary>
    private int? leastWidth;
    private Size fixedSize = new(WideAtFirst, 0);
    private uint extended = window.Has(TabStyle.FlatButtons) ? 1u : 0;
    private nint pictures;
    private int rows = 1;

    private bool IsUpright => Window.Has(TabStyle.Upright);

    private bool IsFar => Window.Has(TabStyle.AtBottom);

    private bool HasButtons => Window.Has(TabStyle.Buttons);

    private ImageList? Pictures => ImageList.Of(pictures);

    /// <summary>How long its strip is, and how deep a row of it: as deep as its words, or as its program has it.</summary>
    private int Room => IsUpright ? Client.Height : Client.Width;

    private int Depth => fixedSize.Height > 0 && Window.Has(TabStyle.FixedWidth) ? fixedSize.Height
        : fixedSize.Height > 0 ? fixedSize.Height : Math.Max(Face.Height + (2 * padding.Height) + (HasButtons || IsUpright ? ButtonEdge : -1), Pictures is { } held ? held.Height + PictureEdges : 0);

    private int Gap => !HasButtons ? 0 : Window.Has(TabStyle.FlatButtons) ? FlatGap : ButtonGap;

    /// <summary>How deep all its rows are, from the control's side to where its page's frame begins.</summary>
    private int Strip => tabs.Count == 0 ? 0 : HasButtons ? rows * (Depth + ButtonGap) - ButtonGap : Beside + (rows * Depth);

    private int LengthOf(Tab tab)
    {
        if (Window.Has(TabStyle.FixedWidth) && fixedSize.Width > 0)
        {
            return fixedSize.Width;
        }
        int picture = Pictures is { } held && held.Holds(tab.Picture) ? held.Width + PictureGap : 0;
        int least = leastWidth ?? OwnLeast;
        return Math.Max(least, Face.Width(tab.Text, kerned: !IsUpright) + (2 * padding.Width) + picture);
    }

    /// <summary>Stands its tabs in rows, the chosen one's row nearest its page.</summary>
    private void LayOut()
    {
        (int at, int row, int start) = (Beside, 0, 0);
        for (int i = 0; i < tabs.Count; i++)
        {
            int length = LengthOf(tabs[i]);
            if (Window.Has(TabStyle.Multiline) && i > start && at + length > Room - Beside)
            {
                Fill(start, i);
                (at, row, start) = (Beside, row + 1, i);
            }
            (tabs[i].At, tabs[i].Length, tabs[i].Row) = (at, length, row);
            at += length + Gap;
        }
        rows = row + 1;
        if (rows > 1)
        {
            Fill(start, tabs.Count);
        }
        int chosen = current >= 0 && current < tabs.Count && !HasButtons ? tabs[current].Row : rows - 1;
        foreach (Tab tab in tabs)
        {
            tab.Row = (tab.Row - chosen - 1 + rows) % rows;
        }
        Fit();
        Repaint();
    }

    /// <summary>Lengthens a row's tabs to its whole length, where its style does.</summary>
    private void Fill(int from, int to)
    {
        if (Window.Has(TabStyle.RaggedRight) || Window.Has(TabStyle.FixedWidth) || to <= from)
        {
            return;
        }
        int spare = Room - Beside - tabs[to - 1].At - tabs[to - 1].Length;
        for (int i = from; i < to && spare > 0; i++)
        {
            tabs[i].At += spare * (i - from) / (to - from);
            tabs[i].Length += (spare * (i - from + 1) / (to - from)) - (spare * (i - from) / (to - from));
        }
    }

    private Rect PlaceOf(Tab tab)
    {
        int at = tab.At - Gone;
        int row = tab.Row * (Depth + (HasButtons ? ButtonGap : 0));
        int across = IsFar ? (IsUpright ? Client.Width : Client.Height) - Beside - row - Depth : (HasButtons ? 0 : Beside) + row;
        return IsUpright ? new Rect(across, at, across + Depth, at + tab.Length) : new Rect(at, across, at + tab.Length, across + Depth);
    }

    /// <summary>Chooses a tab for its program, which is told nothing, or none by -1; one past the last is refused. The one before.</summary>
    private int Put(int tab)
    {
        if (tab >= tabs.Count)
        {
            return -1;
        }
        int before = current;
        if (Holds(before))
        {
            tabs[before].State &= ~IsPressed;
        }
        current = Holds(tab) ? tab : -1;
        // Among buttons the keys stay where they were taken apart from the chosen one.
        focused = HasButtons && focused != before ? focused : current;
        LayOut();
        Reveal(current);
        return before;
    }

    private uint StateOf(int tab) => tabs[tab].State | (tab == current || (HasButtons && tab == focused) ? IsPressed : 0);

    private bool Holds(nint index) => index >= 0 && index < tabs.Count;

    protected override void FontChanged() => LayOut();

    protected override bool KeepsShown => true;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.Create:
                // A themed one's tabs light up under the pointer, asked or not; and it makes itself visible here, so nobody is told that it is shown then.
                WindowKeeper.Restyle(Window, extended: false, Window.Style | TabStyle.FollowsMouse | (((Creating*)l)->Style & Style.Visible));
                Repaint();
                return 0;
            case Wm.Size:
                LayOut();
                return 0;
            case Tcm.InsertItem or Tcm.SetItem:
                Item* item = (Item*)l;
                if (message == Tcm.SetItem && !Holds(w))
                {
                    return 0;
                }
                int at = Math.Clamp((int)w, 0, tabs.Count);
                if (message == Tcm.InsertItem)
                {
                    tabs.Insert(at, new Tab());
                    focused = current < 0 ? 0 : at <= focused ? focused + 1 : focused;
                    current = current < 0 ? 0 : at <= current ? current + 1 : current;
                }
                Tab tab = tabs[at];
                tab.Text = (item->Mask & HasText) != 0 && item->Text != null ? new string(item->Text) : tab.Text;
                tab.Picture = (item->Mask & HasPicture) != 0 ? item->Picture : tab.Picture;
                tab.Data = (item->Mask & HasData) != 0 ? item->Data : tab.Data;
                if (message == Tcm.SetItem && (item->Mask & HasState) != 0)
                {
                    tab.State = (StateOf(at) & ~item->StateMask) | (item->State & item->StateMask);
                    if (at == current && (tab.State & IsPressed) == 0)
                    {
                        (current, focused) = (-1, -1);
                        tabs.ForEach(each => each.State &= HasButtons ? ~IsPressed : uint.MaxValue);
                    }
                }
                LayOut();
                return message == Tcm.InsertItem ? at : 1;
            case Tcm.GetItem when Holds(w):
                Item* told = (Item*)l;
                if ((told->Mask & HasText) != 0)
                {
                    Strings.Put(tabs[(int)w].Text, told->Text, told->Room);
                }
                told->Picture = (told->Mask & HasPicture) != 0 ? tabs[(int)w].Picture : told->Picture;
                told->Data = (told->Mask & HasData) != 0 ? tabs[(int)w].Data : told->Data;
                told->State = (told->Mask & HasState) != 0 ? StateOf((int)w) & told->StateMask : told->State;
                return 1;
            case Tcm.DeleteItem when Holds(w):
                tabs.RemoveAt((int)w);
                current = current == (int)w ? -1 : current > (int)w ? current - 1 : current;
                LayOut();
                return 1;
            case Tcm.DeleteAllItems:
                tabs.Clear();
                current = -1;
                LayOut();
                return 1;
            case Tcm.GetItem or Tcm.DeleteItem:
                return 0;
            case Tcm.GetItemCount:
                return tabs.Count;
            case Tcm.GetItemRect:
                // Without the tab it says how deep one is alone.
                *(Rect*)l = Holds(w) ? PlaceOf(tabs[(int)w]) : IsUpright ? new Rect(0, 0, Depth, 0) : new Rect(0, 0, 0, Depth);
                return Holds(w) ? 1 : 0;
            case Tcm.GetCurSel:
                return current;
            case Tcm.SetCurSel:
                return Put((int)w);
            case Tcm.GetCurFocus:
                return focused;
            case Tcm.SetCurFocus when HasButtons:
                focused = Holds(w) ? (int)w : focused;
                Repaint();
                return 0;
            case Tcm.SetCurFocus:
                Put((int)w);
                return 0;
            case Tcm.HighlightItem when Holds(w):
                tabs[(int)w].State = (short)l != 0 ? tabs[(int)w].State | IsLit : tabs[(int)w].State & ~IsLit;
                Repaint();
                return 1;
            case Tcm.HighlightItem:
                return 0;
            case Tcm.GetImageList:
                return pictures;
            case Tcm.GetExtendedStyle:
                return (nint)extended;
            case Tcm.SetExtendedStyle:
                uint beyond = extended;
                extended = w == 0 ? (uint)l : (extended & ~(uint)w) | ((uint)l & (uint)w);
                return (nint)beyond;
            case Tcm.GetRowCount:
                return tabs.Count == 0 ? 0 : rows;
            case Tcm.SetItemSize:
                Size sizeBefore = fixedSize;
                fixedSize = new Size((short)l, (short)(l >> 16));
                LayOut();
                return WindowKeeper.Pair(sizeBefore.Width, sizeBefore.Height);
            case Tcm.SetPadding:
                padding = new Size((short)l, (short)(l >> 16));
                LayOut();
                return 0;
            case Tcm.SetLeastWidth:
                (int leastBefore, leastWidth) = (leastWidth ?? OwnLeast, (int)l < 0 ? null : (int)l);
                LayOut();
                return leastBefore;
            case Tcm.SetImageList:
                nint listBefore = pictures;
                pictures = l;
                LayOut();
                return listBefore;
            case Tcm.AdjustRect:
                Rect* area = (Rect*)l;
                *area = Adjusted(*area, w != 0 ? -1 : 1);
                return 0;
            case Tcm.GetTooltips:
                return GivenTips;
            case Tcm.SetTooltips:
                return TakeTips(w);
            default:
                return Used(message, w, l);
        }
    }

    /// <summary>A control's whole as the room its page has, or a page's as the control it needs.</summary>
    private Rect Adjusted(Rect area, int by)
    {
        int strip = tabs.Count == 0 ? Pane : HasButtons ? Strip + Pane : Strip + Beside;
        (int left, int top, int right, int bottom) = (IsUpright, IsFar) switch { (false, false) => (Pane, strip, Pane, Pane), (false, true) => (Pane, Pane, Pane, strip), (true, false) => (strip, Pane, Pane, Pane), _ => (Pane, Pane, strip, Pane) };
        return new Rect(area.Left + (left * by), area.Top + (top * by), area.Right - (right * by), area.Bottom - (bottom * by));
    }

    protected override void Draw(DeviceContext context)
    {
        context.Fill(Client, Ground(context, Wm.ColorButton, SystemColor.ButtonFace));
        // The theme has tabs at the top alone; those at another side take its look turned, those upright the one before it.
        if (!HasButtons)
        {
            DrawPane(context);
        }
        for (int i = tabs.Count - 1; i >= 0; i--)
        {
            if (i != current)
            {
                DrawTab(context, i);
            }
        }
        if (Holds(current))
        {
            DrawTab(context, current);
        }
    }

    /// <summary>A page's line, its ground, and that of a tab not chosen.</summary>
    private (uint Line, uint Page, uint Shade) Colors => Window.HasDarkTheme ? (DarkParts.PageLine, DarkParts.Ground, DarkParts.Ground) : (0xFFE5E5E5, 0xFFF9F9F9, 0xFFF3F3F3);

    private void DrawPane(DeviceContext context)
    {
        int strip = Strip;
        Rect pane = (IsUpright, IsFar) switch
        {
            (false, false) => new Rect(0, strip, Client.Width, Client.Height), (false, true) => new Rect(0, 0, Client.Width, Client.Height - strip), (true, false) => new Rect(strip, 0, Client.Width, Client.Height),
            _ => new Rect(0, 0, Client.Width - strip, Client.Height),
        };
        if (IsUpright)
        {
            ClassicEdge.Raised(context, pane);
            return;
        }
        context.Draw(canvas =>
        {
            Shapes.Box(canvas, pane, Colors.Shade);
            Shapes.Box(canvas, new SKRect(pane.Left, pane.Top, pane.Right - 2, pane.Bottom - 1), Colors.Page, Colors.Line);
        });
    }

    private void DrawTab(DeviceContext context, int index)
    {
        Tab tab = tabs[index];
        bool chosen = index == current;
        Rect at = PlaceOf(tab);
        if (Window.Has(TabStyle.OwnerDrawn))
        {
            DrawByOwner(context, index, at);
            return;
        }
        if (HasButtons)
        {
            DrawButton(context, at, chosen);
        }
        else if (IsUpright)
        {
            ClassicEdge.Tab(context, chosen ? new Rect(at.Left - (IsFar ? Beside : 0), at.Top - Beside, at.Right + (IsFar ? 0 : Beside), at.Bottom + Beside) : at, IsFar);
        }
        else
        {
            Rect shape = chosen ? new Rect(at.Left - Beside, at.Top - Beside, at.Right + Beside, at.Bottom + Beside) : new Rect(at.Left - 1, at.Top, at.Right, at.Bottom + 1);
            context.Draw(canvas =>
            {
                Shapes.Box(canvas, shape, chosen ? Colors.Page : Colors.Shade, Colors.Line);
                if (chosen && !Window.HasDarkTheme)
                {
                    // Its foot is open to its page, but not in the dark theme.
                    Shapes.Box(canvas, IsFar ? new SKRect(shape.Left + 1, shape.Top, shape.Right - 1, shape.Top + 1) : new SKRect(shape.Left + 1, shape.Bottom - 1, shape.Right - 1, shape.Bottom), Colors.Page);
                }
            });
        }
        DrawLabel(context, tab, at, chosen);
        if (index == KeysAt && MarksFocus)
        {
            MarkFocus(context, new Rect(at.Left + 1, at.Top + 1, at.Right - 1, at.Bottom - 1));
        }
    }

    private void DrawButton(DeviceContext context, Rect at, bool chosen)
    {
        if (chosen)
        {
            ClassicEdge.Sunken(context, at);
            context.Draw(canvas => canvas.DrawRect(new SKRect(at.Left + Beside, at.Top + Beside, at.Right - Beside, at.Bottom - Beside), ClassicEdge.Dither));
        }
        else if (!Window.Has(TabStyle.FlatButtons))
        {
            ClassicEdge.Raised(context, at);
        }
    }

    private unsafe void DrawByOwner(DeviceContext context, int index, Rect at)
    {
        const uint TabKind = 101;
        int saved = context.Save();
        DrawingItem asked = new() { Kind = TabKind, Id = (uint)Window.Id, Item = (uint)index, Action = OwnerDrawn.DrawEntire, State = index == current ? OwnerDrawn.Selected : 0, Window = Window.Handle, Context = context.Handle, Area = at, Data = tabs[index].Data };
        Desk.Tell(Window, Wm.DrawItem, Window.Id, (nint)(&asked));
        context.Restore(saved);
    }

    private void DrawLabel(DeviceContext context, Tab tab, Rect at, bool chosen)
    {
        // Tabs along a side and a chosen button are light in a dark app too, as Windows has no others.
        SKColor ink = Window.HasDarkTheme && !IsUpright && !(HasButtons && chosen) ? new SKColor(Window.IsEnabled ? DarkParts.Ink : DarkParts.OffInk) : SystemColors.Of(SystemColor.ButtonText);
        ImageList? held = Pictures is { } list && list.Holds(tab.Picture) ? list : null;
        int width = Face.Width(tab.Text, kerned: true) + (held is null ? 0 : held.Width + PictureGap);
        (int length, int depth) = IsUpright ? (at.Height, at.Width) : (at.Width, at.Height);
        int lifted = chosen ? -1 : 1;
        // Words stand at their tab's beginning: an upright tab's is its top, though they read from below.
        int start = Window.Has(TabStyle.FixedWidth) ? (length - width) / 2 : IsUpright && !IsFar ? length - width - padding.Width : padding.Width;
        int down = ((depth - Face.Height) / 2) + (HasButtons ? (chosen ? 0 : -1) : IsFar ? 1 - lifted : lifted);
        context.Draw(canvas =>
        {
            canvas.Save();
            if (IsUpright)
            {
                canvas.Translate(at.Left, at.Bottom);
                canvas.RotateDegrees(IsFar ? 90 : -90);
                canvas.Translate(IsFar ? -at.Height : 0, IsFar ? -at.Width : 0);
            }
            else
            {
                canvas.Translate(at.Left, at.Top);
            }
            int x = start;
            if (held is not null)
            {
                held.Draw(canvas, tab.Picture, SKRect.Create(x, (depth - held.Height) / 2, held.Width, held.Height));
                x += held.Width + PictureGap;
            }
            using SKPaint paint = new() { IsAntialias = true, Color = ink };
            Face.Draw(canvas, tab.Text, x, down + Face.Ascent, paint, kerned: true, IsUpright ? SKFontEdging.Antialias : TextCalls.Edging(context), ReadsAs != 0);
            canvas.Restore();
        });
    }
}
