namespace Passenger.Win32;

/// <summary>Windows laid out together (CascadeWindows, TileWindows): over each other, each a title bar's height down and right of the one
/// before, or beside each other in columns, the front one first.</summary>
internal static class Arranging
{
    private const int Step = 26;

    /// <summary>What passes over a window that is off (MDITILE_SKIPDISABLED), and what tiles in rows before columns (MDITILE_HORIZONTAL).</summary>
    private const uint SkipDisabled = 2, InRows = 1;

    /// <summary>Where the window of a number stands among those over each other, and how large it is: as many steps as three of them go into the height.</summary>
    public static (Point At, Size Size) Cascaded(Size room, int number)
    {
        int steps = Math.Max(0, room.Height / (3 * Step));
        int away = number % (steps + 1) * Step;
        return (new Point(away, away), new Size(Math.Max(0, room.Width - (steps * Step)), Math.Max(0, room.Height - (steps * Step))));
    }

    private static Window[] Among(IEnumerable<Window> windows, uint how) => [.. windows.Where(each => each.IsVisible && !each.Has(Style.Minimize) && (each.IsEnabled || (how & SkipDisabled) == 0))];

    public static int Cascade(IEnumerable<Window> windows, uint how, Rect within)
    {
        Window[] all = [.. Among(windows, how).Reverse()];
        Put(all, [.. all.Select((_, number) =>
        {
            (Point at, Size size) = Cascaded(new Size(within.Width, within.Height), number);
            return new Rect(within.Left + at.X, within.Top + at.Y, within.Left + at.X + size.Width, within.Top + at.Y + size.Height);
        })]);
        return all.Length;
    }

    public static int Tile(IEnumerable<Window> windows, uint how, Rect within)
    {
        Window[] all = Among(windows, how);
        if (all.Length == 0)
        {
            return 0;
        }
        int root = (int)Math.Sqrt(all.Length), columns = (how & InRows) != 0 ? root : all.Length / root;
        List<Rect> places = [];
        for (int column = 0; column < columns; column++)
        {
            // The last columns hold one more each until all have their place.
            int rows = (all.Length / columns) + (column >= columns - (all.Length % columns) ? 1 : 0);
            (int width, int height) = (within.Width / columns, within.Height / rows);
            for (int row = 0; row < rows; row++)
            {
                (int left, int top) = (within.Left + (column * width), within.Top + (row * height));
                places.Add(new Rect(left, top, left + width, top + height));
            }
        }
        Put(all, places);
        return all.Length;
    }

    private static void Put(Window[] all, IReadOnlyList<Rect> places)
    {
        Move[] moves = [.. all.Select((each, number) => new Move(each, 0, places[number], Place.NoZOrder | Place.NoActivate | (each.Has(Style.SizeFrame) ? 0 : Place.NoSize)))];
        Array.ForEach(moves, move => move.Do());
        Array.ForEach(moves, move => move.Tell());
    }
}
