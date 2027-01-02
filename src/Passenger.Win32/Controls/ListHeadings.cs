using System.Runtime.InteropServices;
using SkiaSharp;

namespace Passenger.Win32;

/// <summary>A list view's headings, a window in it: pressed, made wider or narrower at their edges, and dragged before one another where the list lets them be.</summary>
internal sealed unsafe class ListHeadings(Window window) : SystemControl(window)
{
    /// <summary>What it tells the list (HDN_, NM_).</summary>
    private const int Dragging = -310, Dragged = -311, Changing = -320, HasChanged = -321, EdgeTwice = -325, Sizing = -326, Sized = -327, LetGo = -16;

    /// <summary>How near to an edge the mouse takes it, on either side.</summary>
    private const int Near = 5;

    /// <summary>The parts of a heading given and asked for (HDI_), and the arrows that say a list is sorted by it (HDF_).</summary>
    private const uint HasWidth = 0x1, HasText = 0x2, HasFormat = 0x4, HasOrder = 0x80;
    private const int SortedUp = 0x400, SortedDown = 0x200, StandsMask = 0x3;

    /// <summary>HDITEM.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Given
    {
        public uint Mask;
        public int Width;
        public char* Text;
        public nint Picture;
        public int Room, Format;
        public nint Data;
        public int Image, Order;
    }

    /// <summary>NMHEADER.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Told
    {
        public Notice Header;
        public int Index, Button;
        public Given* Item;
    }

    private int? pressed;

    /// <summary>Where one that is dragged would stand, as the line there shows.</summary>
    private int? goesTo;

    public ListView List { get; set; } = null!;

    protected override bool TakesKeys => false;

    private nint Tell(int what, int index, Given given)
    {
        Told told = new() { Header = new Notice { From = Window.Handle, Id = Window.Id, What = what }, Index = index, Item = &given };
        return Desk.Send(List.Window, Wm.Notify, Window.Id, (nint)(&told));
    }

    /// <summary>The heading a point is on, and the one whose edge is there.</summary>
    private (int On, int Edge) Under(int x)
    {
        int[] shown = List.Shows;
        int on = shown.FirstOrDefault(each => x >= List.LeftOf(each) && x < RightOf(each), -1);
        return (on, shown.LastOrDefault(each => Math.Abs(x - RightOf(each)) <= Near, -1));
    }

    private int RightOf(int column) => List.LeftOf(column) + List.Columns[column].Width;

    private bool Holds(nint index) => index >= 0 && index < List.Columns.Count;

    protected override nint? Answer(uint message, nint w, nint l)
    {
        switch (message)
        {
            case Wm.LeftButtonDown:
                Press((short)l);
                return 0;
            case Wm.LeftButtonDoubleClick:
                PressTwice((short)l);
                return 0;
            case Wm.SetCursor:
                const nint SizesAcross = 32644;
                InputCalls.SetCursor(InputCalls.LoadCursorW(0, Under(KeysNow.At.X - Window.ClientCorner.X).Edge >= 0 ? SizesAcross : InputCalls.Arrow));
                return 1;
            case Hdm.GetItemCount:
                return List.Columns.Count;
            case Hdm.HitTest:
                const int Nowhere = 1, OnOne = 2, OnEdge = 4;
                (int on, int near) = Under(((int*)l)[0]);
                (((int*)l)[2], ((int*)l)[3]) = near >= 0 ? (OnEdge, near) : on >= 0 ? (OnOne, on) : (Nowhere, -1);
                return near >= 0 ? near : on;
            case Hdm.GetItemRect when Holds(w):
                *(Rect*)l = new Rect(List.LeftOf((int)w), 0, RightOf((int)w), Client.Height);
                return 1;
            case Hdm.GetItem or Hdm.SetItem when Holds(w):
                Take(List.Columns[(int)w], (Given*)l, gives: message == Hdm.SetItem);
                return 1;
            case Hdm.GetItemRect or Hdm.GetItem or Hdm.SetItem:
                return 0;
            default:
                return null;
        }
    }

    private void Take(ListView.Column column, Given* given, bool gives)
    {
        bool hasText = (given->Mask & HasText) != 0 && given->Text != null;
        if (gives)
        {
            column.Text = hasText ? new string(given->Text) : column.Text;
            column.Format = (given->Mask & HasFormat) != 0 ? given->Format : column.Format;
            column.Width = (given->Mask & HasWidth) != 0 ? given->Width : column.Width;
            List.Resized();
            return;
        }
        if (hasText)
        {
            Strings.Put(column.Text, given->Text, given->Room);
        }
        (given->Format, given->Width) = (column.Format, column.Width);
    }

    /// <summary>Gives a column a width, which the program hears of before and after and may refuse.</summary>
    public void Size(int column, int width)
    {
        Given given = new() { Mask = HasWidth, Width = Math.Max(0, width) };
        if (Tell(Changing, column, given) == 0 && Holds(column))
        {
            List.Columns[column].Width = given.Width;
            List.Resized();
            Tell(HasChanged, column, given);
        }
    }

    private void PressTwice(int x)
    {
        if (Under(x).Edge is not (>= 0 and int edge))
        {
            // The first press sorted already.
            return;
        }
        if (Tell(EdgeTwice, edge, default) == 0 && Holds(edge))
        {
            // The list has sized it, as it is asked by itself what is told here.
            List.Resized();
        }
    }

    private void Press(int x)
    {
        (int on, int edge) = Under(x);
        if (edge >= 0)
        {
            Drag(edge, x);
        }
        else if (on >= 0 && !List.Window.Has(ListViewStyle.HeadsAreNoButtons))
        {
            PressOn(on);
        }
    }

    private void Drag(int edge, int x)
    {
        int before = List.Columns[edge].Width, width = before, from = Window.ClientCorner.X + x;
        if (Tell(Sizing, edge, new Given { Mask = HasWidth, Width = before }) != 0)
        {
            return;
        }
        Holding.Wait(Window, KeysNow.At, right: false, drags: false, now => Size(edge, width = Math.Max(0, before + now.X - from)));
        if (Holds(edge))
        {
            Tell(Sized, edge, new Given { Mask = HasWidth, Width = width });
            Size(edge, width);
        }
    }

    private void PressOn(int heading)
    {
        Point corner = Window.ClientCorner, last = KeysNow.At;
        pressed = heading;
        Repaint();
        Held held = Holding.Wait(Window, last, right: false, drags: List.DragsHeads, now => last = now);
        Point let = new(last.X - corner.X, last.Y - corner.Y);
        if (held == Held.Dragged && Tell(Dragging, heading, new Given { Mask = HasOrder, Order = Array.IndexOf(List.Shows, heading) }) == 0)
        {
            Move(heading, corner);
        }
        else if (held == Held.Up && Client.Holds(let) && Under(let.X).On == heading)
        {
            List.PressHead(heading);
        }
        (pressed, goesTo) = (null, null);
        Repaint();
        Notice told = new() { From = Window.Handle, Id = Window.Id, What = LetGo };
        Desk.Send(List.Window, Wm.Notify, Window.Id, (nint)(&told));
    }

    private void Move(int heading, Point corner)
    {
        Held held = Holding.Wait(Window, KeysNow.At, right: false, drags: false, now =>
        {
            goesTo = PlaceAt(now.X - corner.X);
            Repaint();
        });
        if (held != Held.Up || (goesTo ?? PlaceAt(KeysNow.At.X - corner.X)) is var place && place < 0)
        {
            return;
        }
        int[] shown = List.Shows;
        int from = Array.IndexOf(shown, heading), to = place > from ? place - 1 : place;
        if (Tell(Dragged, heading, new Given { Mask = HasOrder, Order = to }) == 0 && to != from)
        {
            List<int> order = [.. shown];
            order.Remove(heading);
            order.Insert(to, heading);
            List.Stand([.. order]);
        }

        int PlaceAt(int x) => List.Shows.Count(each => x > List.LeftOf(each) + (List.Columns[each].Width / 2));
    }

    protected override void Draw(DeviceContext context)
    {
        const uint Line = 0xFFE5E5E5, Lit = 0xFFBCDCF4, Mark = 0xFF0078D7, Arrow = 0xFF5F5F5F;
        const int Inset = 6;
        bool dark = List.Window.HasDarkTheme;
        int[] shown = List.Shows;
        context.Fill(Client, dark ? new SKColor(DarkParts.Titles) : SKColors.White);
        foreach (int each in shown)
        {
            ListView.Column column = List.Columns[each];
            Rect at = new(List.LeftOf(each), 0, RightOf(each), Client.Height);
            if (pressed == each && !dark)
            {
                context.Fill(at, new SKColor(Lit));
            }
            context.Draw(canvas => Shapes.Box(canvas, new SKRect(at.Right - 1, 0, at.Right, at.Bottom), dark ? DarkParts.TitlesLine : Line));
            uint stands = (column.Format & StandsMask) switch { 1 => TextFormat.Right, 2 => TextFormat.Center, _ => 0 };
            Write(context, column.Text, new Rect(at.Left + Inset, 0, Math.Max(at.Left + Inset, at.Right - Inset), at.Bottom), TextFormat.SingleLine | TextFormat.VerticalCenter | TextFormat.NoPrefix | TextFormat.EndEllipsis | stands,
                dark ? new SKColor(DarkParts.Ink) : SystemColors.Of(SystemColor.WindowText));
            if ((column.Format & (SortedUp | SortedDown)) is not 0 and int sorted)
            {
                float middle = (at.Left + at.Right) / 2f, up = sorted == SortedUp ? 1.5f : -1.5f;
                context.Draw(canvas => Shapes.Line(canvas, dark ? DarkParts.Ink : Arrow, 1, [new(middle - 3, 3 + up), new(middle, 3 - up), new(middle + 3, 3 + up)]));
            }
        }
        if (goesTo is { } place && shown.Length > 0)
        {
            int x = place < shown.Length ? List.LeftOf(shown[place]) : RightOf(shown[^1]);
            context.Fill(new Rect(x - 1, 0, x + 1, Client.Height), new SKColor(Mark));
        }
    }
}
