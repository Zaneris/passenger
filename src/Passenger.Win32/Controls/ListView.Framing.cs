namespace Passenger.Win32;

/// <summary>A frame drawn with the mouse from where no item is: each item it touches is chosen while it does, by its picture or as far as its words go; with Control turned over instead,
/// and with Shift beside those that were. Past the list's edge it scrolls on. A press on a group's heading chooses the group.</summary>
internal sealed unsafe partial class ListView
{
    private const int FrameTimer = 43, FrameEvery = 15;

    /// <summary>What an item in the frame was before it came into it.</summary>
    private readonly Dictionary<int, bool> framed = [];

    /// <summary>Where the frame began and where it has come to, counted from the first item's corner, wherever the list has been scrolled since; null for none.</summary>
    private (Point From, Point To)? frame;

    private bool turnsOver;

    /// <summary>How far the list is scrolled, in pixels.</summary>
    private Point Past(ListViewLayout at) => Kind == ListViewStyle.List ? new Point(shownAcross * at.Cell.Width, 0) : new Point(shownAcross, Kind == ListViewStyle.Details && !at.IsGrouped ? shownDown * at.Cell.Height : shownDown);

    /// <summary>Holds the mouse from a press at a point where no item is, a frame coming up once it has gone some way.</summary>
    private Held Frame(Point at, bool control)
    {
        const int Far = 4;
        Point corner = Window.ClientCorner, press = new(at.X + corner.X, at.Y + corner.Y), past = Past(Layout), from = new(at.X + past.X, at.Y + past.Y);
        turnsOver = control;
        Held held = Holding.Wait(Window, press, right: false, drags: false, now =>
        {
            if (frame is null && Math.Abs(now.X - press.X) <= Far && Math.Abs(now.Y - press.Y) <= Far)
            {
                return;
            }
            if (frame is null)
            {
                Desk.Mine.Start(Window.Handle, FrameTimer, FrameEvery, 0);
            }
            Reach(from, new Point(now.X - corner.X, now.Y - corner.Y));
        });
        if (frame is not null)
        {
            Desk.Mine.Stop(Window.Handle, FrameTimer);
            frame = null;
            framed.Clear();
            Repaint();
        }
        return held;
    }

    /// <summary>The frame goes from where it began to a point of the list as it shows now.</summary>
    private void Reach(Point from, Point now)
    {
        ListViewLayout at = Layout;
        Point past = Past(at);
        frame = (from, new Point(now.X + past.X, now.Y + past.Y));
        Rect area = FrameNow(at);
        (int first, int last) = at.Within(area);
        HashSet<int> touched = [.. Enumerable.Range(first, Math.Max(0, last - first)).Select(at.At).Where(index => Touches(at, index, area))];
        foreach ((int index, bool was) in framed.Where(each => !touched.Contains(each.Key)).ToArray())
        {
            framed.Remove(index);
            // The program may have taken some out since, and may as it hears of each.
            if (Holds(index))
            {
                Set(index, was ? Selected : 0, Selected);
            }
        }
        foreach (int index in touched.Where(index => !framed.ContainsKey(index) && Holds(index)))
        {
            bool was = framed[index] = IsChosen(index);
            Set(index, turnsOver && was ? 0 : Selected, Selected);
        }
        Repaint();
    }

    private Rect FrameNow(ListViewLayout at)
    {
        ((Point from, Point to), Point past) = (frame!.Value, Past(at));
        return new Rect(Math.Min(from.X, to.X) - past.X, Math.Min(from.Y, to.Y) - past.Y, Math.Max(from.X, to.X) - past.X, Math.Max(from.Y, to.Y) - past.Y);
    }

    private bool Touches(ListViewLayout at, int index, Rect area)
    {
        const int Part = 4;
        (Rect whole, Rect icon, Rect label) = at.Of(index);
        // One in a cell comes into it only once a quarter of it is covered.
        int deep = Kind == ListViewStyle.Details ? 0 : (whole.Height + Part - 1) / Part;
        if (Kind == ListViewStyle.Details)
        {
            bool isWhole = (extended & ListViewStyle.FullRow) != 0;
            label.Right = isWhole ? at.Left + Columns.Sum(column => column.Width) : Math.Min(label.Right, label.Left + Face.Width(At(index).Cells[0], kerned: true) + (2 * FirstText));
        }
        else if (Kind == ListViewStyle.SmallIcons)
        {
            label.Right = Math.Min(label.Right, label.Left + at.WordsWidth(index));
        }
        return Meets(icon) || Meets(label);

        bool Meets(Rect part) => part.Left < area.Right && part.Right > area.Left && whole.Top + deep < area.Bottom && whole.Bottom - deep > area.Top && part.Top < area.Bottom && part.Bottom > area.Top && part.Width > 0;
    }

    /// <summary>The mouse rests past an edge: the list goes on a row that way, the frame with it.</summary>
    private void ReachOn()
    {
        if (frame is not { } now)
        {
            return;
        }
        (Point mouse, Point corner, ListViewLayout at) = (KeysNow.At, Window.ClientCorner, Layout);
        (int x, int y) = (mouse.X - corner.X, mouse.Y - corner.Y);
        int down = y < at.Header ? -1 : y >= Client.Height ? 1 : 0, across = x < 0 ? -1 : x >= Client.Width ? 1 : 0;
        if (Kind == ListViewStyle.List ? across != 0 : down != 0)
        {
            shownAcross += Kind == ListViewStyle.List ? across : 0;
            shownDown += Kind == ListViewStyle.List ? 0 : down * (Kind == ListViewStyle.Details && !at.IsGrouped ? 1 : at.Cell.Height);
            Moved();
            Reach(now.From, new Point(x, y));
        }
    }

    private void DrawFrame(DeviceContext context, ListViewLayout at)
    {
        if (frame is not null)
        {
            Rect area = FrameNow(at);
            (area.Right, area.Bottom) = (area.Right + 1, area.Bottom + 1);
            SystemCalls.DrawFocusRect(context.Handle, &area);
        }
    }

    /// <summary>Chooses a group, in the order it is seen, once the button is let go of on its heading: alone, or with Shift all from where choosing began to its end. The keys are at no
    /// item after that.</summary>
    private void ChooseGroup(int[] group, bool shift)
    {
        if (group.Length == 0)
        {
            return;
        }
        if (shift)
        {
            ChooseTo(group[^1], adds: false);
        }
        else
        {
            Let();
            foreach (int index in group.Where(index => Holds(index)))
            {
                Set(index, Selected, Selected);
            }
            anchor = group[0];
        }
        if (Holds(focused))
        {
            Set(focused, 0, Focused);
        }
    }
}
