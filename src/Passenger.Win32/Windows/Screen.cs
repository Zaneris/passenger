namespace Passenger.Win32;

/// <summary>The screens the windows stand on, in units of 96 an inch: the system's own where it shows the windows, else one of a
/// size of its own, and the scale its pixels are drawn at.</summary>
internal static class Screen
{
    private const int FirstHandle = 0x10001;

    /// <summary>The height the taskbar takes of a screen of no system's.</summary>
    private const int Taskbar = 48;

    /// <summary>How far a window may be sized past the screens.</summary>
    private const int Past = 20;

    private static readonly ShownScreen[] Alone = [new(new Rect(0, 0, 1920, 1080), new Rect(0, 0, 1920, 1080 - Taskbar), 1)];

    public static IReadOnlyList<ShownScreen> All => WindowSystem.It?.Screens is { Count: > 0 } screens ? screens : Alone;

    public static ShownScreen Main => All[0];

    /// <summary>The main screen's size: every place a window is told of counts from its corner.</summary>
    public static int Width => Main.Whole.Width;

    public static int Height => Main.Whole.Height;

    /// <summary>All the screens together.</summary>
    public static Rect Together => All.Select(screen => screen.Whole).Aggregate((one, other) => new Rect(Math.Min(one.Left, other.Left), Math.Min(one.Top, other.Top), Math.Max(one.Right, other.Right), Math.Max(one.Bottom, other.Bottom)));

    /// <summary>How wide and how tall a window may be.</summary>
    public static int MostWidth => FormsScreen.MostWindow ?? Together.Width + Past;

    public static int MostHeight => FormsScreen.MostWindow ?? Together.Height + Past;

    /// <summary>How many pixels a top window draws for each of its units until the system says otherwise, across and down.</summary>
    public static float Scale => WindowSystem.It is null ? FormsScreen.Scale : Main.Scale;

    /// <summary>Where the next window goes that leaves its place to the system: each a title bar's height down and right of the one
    /// before, over again once a few stand so. Windows nobody sees all stand at the corner.</summary>
    public static Point Next()
    {
        const int Step = 26, Most = 8;
        if (WindowSystem.It is null)
        {
            return default;
        }
        int away = (((Interlocked.Increment(ref placed) - 1) % Most) + 1) * Step;
        return new Point(Main.Work.Left + away, Main.Work.Top + away);
    }

    private static int placed;

    /// <summary>A screen's own handle, as a monitor.</summary>
    public static nint HandleOf(int index) => FirstHandle + index;

    public static ShownScreen? Of(nint monitor) => All.ElementAtOrDefault((int)(monitor - FirstHandle)) is { Scale: > 0 } screen ? screen : null;

    /// <summary>The screen most of an area is on, or the nearest to it.</summary>
    public static int IndexOf(Rect area)
    {
        int best = 0;
        (long Shared, long Away) held = (-1, 0);
        for (int i = 0; i < All.Count; i++)
        {
            Rect screen = All[i].Whole;
            long shared = (long)Math.Max(0, Math.Min(area.Right, screen.Right) - Math.Max(area.Left, screen.Left)) * Math.Max(0, Math.Min(area.Bottom, screen.Bottom) - Math.Max(area.Top, screen.Top));
            (long across, long down) = (Math.Max(0, Math.Max(screen.Left - area.Right, area.Left - screen.Right)), Math.Max(0, Math.Max(screen.Top - area.Bottom, area.Top - screen.Bottom)));
            (long Shared, long Away) here = (shared, -((across * across) + (down * down)));
            if (here.CompareTo(held) > 0 || i == 0)
            {
                (best, held) = (i, here);
            }
        }
        return best;
    }
}
