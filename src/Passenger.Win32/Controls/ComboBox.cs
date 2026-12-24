using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A combo box: its rows, the one chosen, its text in an edit box of its own or drawn, its arrow, and the list under it
/// where it always shows one.</summary>
internal sealed unsafe class ComboBox(Window window) : SystemControl(window)
{
    /// <summary>COMBOBOXINFO.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Described
    {
        public uint Size;
        public Rect Item, Button;
        public uint ButtonState;
        public nint Combo, Edit, List;
    }

    /// <summary>The line round its field and the width of its arrow, the field's own edges beside them, and the ids its edit box
    /// and its list have in it.</summary>
    private const int Inset = 3, Arrow = 17, OwnerEdges = 6;

    private const nint EditId = 1001, ListId = 1000;

    private readonly List<(string Text, nint Data)> rows = [];
    private int current = -1;
    private int rowHeight = 15;
    private int droppedWidth;
    private nint edit;
    private nint list;

    /// <summary>The height its holder gives its field (CB_SETITEMHEIGHT); none while its font does.</summary>
    private int? asked;

    private uint Kind => Window.Style & ComboStyle.KindMask;

    private bool IsOwnerDrawn => (Window.Style & (ComboStyle.OwnerDrawn | ComboStyle.OwnerDrawnVariable)) != 0;

    private bool HasStrings => !IsOwnerDrawn || Window.Has(ComboStyle.HasStrings);

    /// <summary>The whole height of its field: as high as its holder asks, else as its font needs.</summary>
    private int FieldHeight => asked is { } given ? given + OwnerEdges : Face.ComboHeight(Kind == ComboStyle.DropDownList);

    private bool Holds(nint index) => index >= 0 && index < rows.Count;

    protected override void FontChanged()
    {
        rowHeight = IsOwnerDrawn ? rowHeight : Face.Height;
        foreach (nint held in new[] { edit, list })
        {
            if (Desk.Of(held) is { } inner)
            {
                Desk.Send(inner, Wm.SetFont, FontHandle, 1);
            }
        }
        Resize();
        LayOut();
    }

    /// <summary>Asks for its size again, as its field's height changed.</summary>
    private void Resize() => WindowKeeper.Put(Window, 0, Window.Bounds, Place.NoMove | Place.NoZOrder | Place.NoActivate);

    /// <summary>Its edit box in its field, and its list under it.</summary>
    private void LayOut()
    {
        bool simple = Kind == ComboStyle.Simple;
        if (Desk.Of(edit) is { } text)
        {
            WindowKeeper.Put(text, 0, new Rect(Inset, Inset, Math.Max(Inset, Client.Width - Inset - (simple ? 0 : Arrow)), Math.Max(Inset, FieldHeight - Inset)), Place.NoZOrder | Place.NoActivate);
        }
        if (Desk.Of(list) is { } under)
        {
            WindowKeeper.Put(under, 0, new Rect(0, FieldHeight, Client.Width, Math.Max(FieldHeight, Client.Height)), Place.NoZOrder | Place.NoActivate);
        }
    }

    private nint Make(string className, nint id, uint style, uint extended)
    {
        fixed (char* name = className)
        {
            return WindowKeeper.Create(Builtin.Classes[className], string.Empty, new Creating { Class = name, Style = Style.Child | Style.Visible | style, ExtendedStyle = extended, Parent = Window.Handle, Menu = id })?.Handle ?? 0;
        }
    }

    private void Begin()
    {
        // The scroll bar asked for is its list's.
        Window.Style &= ~Style.VerticalScroll;
        if (IsOwnerDrawn)
        {
            MeasuringItem field = new() { Kind = OwnerDrawn.ComboBox, Id = (uint)Window.Id, Item = uint.MaxValue, Width = (uint)Client.Width, Height = (uint)rowHeight };
            Desk.Tell(Window, Wm.MeasureItem, Window.Id, (nint)(&field));
            rowHeight = Math.Max(1, (int)field.Height);
            asked = rowHeight;
        }
        if (Kind == ComboStyle.Simple)
        {
            const uint InCombo = 0x8000, Tells = 1;
            uint style = InCombo | Tells | ListStyle.HasStrings | (IsOwnerDrawn ? ListStyle.OwnerDrawn : 0) | (Window.Has(ComboStyle.NotWholeRows) ? ListStyle.NotWholeRows : 0);
            list = Make("ComboLBox", ListId, Style.ClipSiblings | Style.VerticalScroll | style, ExtendedStyle.ClientEdge);
        }
        if (Kind != ComboStyle.DropDownList)
        {
            // Selected text kept hidden or shown, and letters as typed (ES_NOHIDESEL, ES_OEMCONVERT's neighbor).
            const uint KeepsSelection = 0x100, Combo = 0x200;
            edit = Make("Edit", EditId, EditStyle.AutoScrollAcross | KeepsSelection | Combo, 0);
        }
        if (!Window.IsEnabled)
        {
            EnableInner(false);
        }
        Resize();
        LayOut();
    }

    private void EnableInner(bool enabled)
    {
        foreach (nint held in new[] { edit, list })
        {
            if (Desk.Of(held) is { } inner)
            {
                WindowKeeper.Enable(inner, enabled);
            }
        }
    }

    private void Choose(int index)
    {
        current = Holds(index) ? index : -1;
        fixed (char* text = current >= 0 ? rows[current].Text : string.Empty)
        {
            SendTo(edit, Wm.SetText, 0, (nint)text);
        }
        SendTo(list, Lb.SetCurSel, current, 0);
        Repaint();
    }

    private static nint SendTo(nint handle, uint message, nint w, nint l) => Desk.Of(handle) is { } window ? Desk.Send(window, message, w, l) : 0;

    private int Insert(int at, nint given)
    {
        (string, nint) row = HasStrings ? (given == 0 ? string.Empty : new string((char*)given), 0) : (string.Empty, given);
        at = at < 0 || at > rows.Count ? rows.Count : at;
        rows.Insert(at, row);
        SendTo(list, Lb.InsertString, at, given);
        return at;
    }

    protected override bool KeepsShown => true;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.Create:
                Begin();
                return 0;
            case Wm.NcCalcSize:
                return 0;
            case Wm.WindowPosChanging when (((Placing*)l)->Flags & Place.NoSize) == 0 && Kind != ComboStyle.Simple:
                // What its holder asks is the height of its list dropped: its own is its field's.
                ((Placing*)l)->Height = FieldHeight;
                return 0;
            case Wm.Size:
                LayOut();
                Repaint();
                return 0;
            case Cb.AddString:
                string added = HasStrings && l != 0 ? new string((char*)l) : string.Empty;
                return Insert(Window.Has(ComboStyle.Sort) && HasStrings ? rows.FindIndex(row => string.Compare(row.Text, added, StringComparison.CurrentCultureIgnoreCase) > 0) : -1, l);
            case Cb.InsertString:
                return w > rows.Count ? Lb.Error : Insert((int)w, l);
            case Cb.DeleteString when Holds(w):
                rows.RemoveAt((int)w);
                current = current == (int)w ? -1 : current > (int)w ? current - 1 : current;
                SendTo(list, Lb.DeleteString, w, 0);
                return rows.Count;
            case Cb.ResetContent:
                rows.Clear();
                SendTo(list, Lb.ResetContent, 0, 0);
                Choose(-1);
                return 0;
            case Cb.GetCount:
                return rows.Count;
            case Cb.GetCurSel:
                return current;
            case Cb.SetCurSel:
                Choose((int)w);
                return current;
            case Cb.GetText when Holds(w):
                return Strings.Put(rows[(int)w].Text, (char*)l, int.MaxValue);
            case Cb.GetTextLen when Holds(w):
                return rows[(int)w].Text.Length;
            case Cb.GetItemData when Holds(w):
                return rows[(int)w].Data;
            case Cb.SetItemData when Holds(w):
                rows[(int)w] = (rows[(int)w].Text, l);
                return 0;
            case Cb.DeleteString or Cb.GetText or Cb.GetTextLen or Cb.GetItemData or Cb.SetItemData:
                return Lb.Error;
            case Cb.SetItemHeight:
                if ((int)w == -1)
                {
                    asked = (int)l;
                    Resize();
                    LayOut();
                }
                else
                {
                    rowHeight = (int)l;
                    SendTo(list, Lb.SetItemHeight, w, l);
                }
                return 0;
            case Cb.GetItemHeight:
                return (int)w == -1 ? asked ?? Face.Height : rowHeight;
            case Cb.GetDroppedWidth:
                return Math.Max(droppedWidth, Window.Bounds.Width);
            case Cb.SetDroppedWidth:
                droppedWidth = (int)w;
                return Math.Max(droppedWidth, Window.Bounds.Width);
            case Cb.GetDroppedRect:
                (int x, int y) = (Window.Corner.X, Window.Corner.Y);
                *(Rect*)l = new Rect(x, y, x + Window.Bounds.Width, y + FieldHeight);
                return 1;
            case Cb.LimitText:
                SendTo(edit, Em.LimitText, w, 0);
                return 1;
            case Cb.GetEditSel:
                return SendTo(edit, Em.GetSel, w, l);
            case Cb.SetEditSel:
                SendTo(edit, Em.SetSel, (short)l, (short)(l >> 16));
                return edit == 0 ? Lb.Error : 1;
            case Cb.SetCueBanner:
                return SendTo(edit, Em.SetCueBanner, w, l);
            case Cb.GetDroppedState or Cb.ShowDropDown or Cb.SetTopIndex or Cb.SetMinVisible:
                // Its list is never dropped, as nobody opens it.
                return message == Cb.SetMinVisible ? 1 : 0;
            case Wm.SetText or Wm.GetText or Wm.GetTextLength when edit != 0:
                return SendTo(edit, message, w, l);
            case Wm.GetText or Wm.GetTextLength:
                string text = Holds(current) ? rows[current].Text : string.Empty;
                return message == Wm.GetTextLength ? text.Length : Strings.Put(text, (char*)l, (int)w);
            case Wm.Command when l == edit && edit != 0:
                if ((w >> 16) is EditStyle.Changed or EditStyle.Updated)
                {
                    Tell((w >> 16) == EditStyle.Changed ? ComboStyle.EditChanged : ComboStyle.EditUpdated);
                }
                return 0;
            case Wm.Command when l == list && list != 0:
                Choose((int)SendTo(list, Lb.GetCurSel, 0, 0));
                Tell(ComboStyle.SelectionChanged);
                return 0;
            case Wm.ColorStatic:
                // A greyed one's field keeps its ground.
                return SystemColors.Brush(SystemColor.Window);
            case Wm.ColorEdit or Wm.ColorListBox:
                return Desk.Tell(Window, message, w, l);
            case Wm.Enable:
                EnableInner(w != 0);
                Repaint();
                return 0;
            case Wm.DrawItem or Wm.MeasureItem:
                return DrawListed(message, l);
            default:
                return null;
        }
    }

    /// <summary>A row of its list drawn or measured by its holder, as one of its own.</summary>
    private nint DrawListed(uint message, nint l)
    {
        // Both structures begin with the kind and the id.
        (((uint*)l)[0], ((uint*)l)[1]) = (OwnerDrawn.ComboBox, (uint)Window.Id);
        if (message == Wm.DrawItem)
        {
            DrawingItem* item = (DrawingItem*)l;
            (item->Window, item->Data) = (Window.Handle, Holds((nint)item->Item) ? rows[(int)item->Item].Data : 0);
        }
        return Desk.Tell(Window, message, Window.Id, l);
    }

    /// <summary>Where its field, its arrow, its edit box and its list are (GetComboBoxInfo).</summary>
    public void Describe(Described* into)
    {
        Rect field = new(0, 0, Client.Width, Math.Min(Client.Height, FieldHeight));
        *into = new Described { Size = into->Size, Combo = Window.Handle, Edit = edit, List = list, Item = new Rect(Inset, Inset, field.Right - Inset - Arrow, field.Bottom - Inset), Button = new Rect(field.Right - Arrow - 1, 1, field.Right - 1, field.Bottom - 1) };
    }

    protected override void Draw(DeviceContext context)
    {
        const string Theme = "COMBOBOX";
        const int Normal = 1, Down = 3, Disabled = 4, BorderPart = 4, ReadOnlyPart = 5;
        bool chosenOnly = Kind == ComboStyle.DropDownList;
        // One whose list always shows is drawn as one opened.
        int state = !Window.IsEnabled ? Disabled : Kind == ComboStyle.Simple ? Down : Normal;
        Rect field = new(0, 0, Client.Width, Math.Min(Client.Height, FieldHeight));
        GdiBrush behind = Ground(context, Wm.ColorStatic, SystemColor.ButtonFace);
        context.Fill(Client, behind);
        GdiBrush ground = Ground(context, Wm.ColorEdit, SystemColor.Window);
        context.Draw(canvas =>
        {
            PartDrawing.Draw(canvas, Theme, chosenOnly ? ReadOnlyPart : BorderPart, state, field, Window.HasDarkTheme);
            if (!chosenOnly)
            {
                using SKPaint paint = ground.Paint();
                SKRect inner = field;
                inner.Inflate(-1.5f, -1.5f);
                canvas.DrawRect(inner, paint);
            }
            if (Kind != ComboStyle.Simple)
            {
                if (Window.HasDarkTheme && !chosenOnly)
                {
                    Shapes.Box(canvas, new SKRect(field.Right - Arrow - 1, 1, field.Right - 1, field.Bottom - 1), DarkParts.ButtonGround);
                }
                Shapes.Chevron(canvas, new Rect(field.Right - Arrow - 1, 0, field.Right - 1, field.Bottom), (Window.HasDarkTheme, Window.IsEnabled) switch { (true, true) => DarkParts.Chevron, (true, false) => DarkParts.OffChevron, (false, true) => 0xFF6E6E6E, _ => 0xFFBFBFBF }, 1.1f);
            }
        });
        if (chosenOnly && current >= 0)
        {
            DrawChosen(context, new Rect(Inset, Inset, field.Right - Arrow - Inset, field.Bottom - Inset));
        }
    }

    private void DrawChosen(DeviceContext context, Rect at)
    {
        if (IsOwnerDrawn)
        {
            context.State.TextColor = SystemColors.Of(SystemColor.WindowText);
            Ask(context, OwnerDrawn.ComboBox, current, OwnerDrawn.ComboBoxEdit, at, rows[current].Data);
            return;
        }
        const int Indent = 1;
        Write(context, rows[current].Text, new Rect(at.Left + Indent, at.Top, at.Right, at.Bottom), TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix, Window.HasDarkTheme ? new SKColor(Window.IsEnabled ? DarkParts.Ink : DarkParts.OffInk) : SystemColors.Of(Window.IsEnabled ? SystemColor.WindowText : SystemColor.GrayText));
    }
}
