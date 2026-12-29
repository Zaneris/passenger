namespace Passenger.Win32;

/// <summary>Whether a window marks what the keys are at and the letters that Alt goes by, which a person who uses the mouse isn't shown (WM_CHANGEUISTATE and its like). A top window and
/// all within it go together: a change is asked of any of them, goes up to the top one and from there is told to each. As Windows does it, asked of it.</summary>
internal static class Marks
{
    /// <summary>What is not marked (UISF_).</summary>
    public const int Focus = 0x1, Letters = 0x2;

    private const int Set = 1, Clear = 2, Begin = 3;

    /// <summary>What Windows itself does with one of the three messages.</summary>
    public static nint Answer(Window window, uint message, nint w)
    {
        if (message == Wm.QueryMarks)
        {
            return window.Unmarked;
        }
        (int how, int which) = ((int)w & 0xFFFF, (int)(w >> 16) & 0xFFFF);
        if (how == Begin)
        {
            (how, which) = (Desk.Mine.Input.IsByKeys ? Clear : Set, Focus | Letters);
        }
        int after = how switch { Set => window.Unmarked | which, Clear => window.Unmarked & ~which, _ => window.Unmarked };
        if (message == Wm.ChangeMarks)
        {
            if (after != window.Unmarked)
            {
                Desk.Send(window.Parent ?? window, window.Parent is null ? Wm.UpdateMarks : Wm.ChangeMarks, window.Parent is null ? As(how, which) : w);
            }
            return 0;
        }
        if (after != window.Unmarked && window.State is SystemControl)
        {
            Painter.Invalidate(window);
        }
        window.Unmarked = after;
        foreach (Window child in window.Children.ToArray())
        {
            Desk.Send(child, Wm.UpdateMarks, As(how, which));
        }
        return 0;
    }

    /// <summary>A dialog begins as it was come to: marked by a key, unmarked by the mouse.</summary>
    public static void Start(Window dialog) => Desk.Send(dialog, Wm.ChangeMarks, As(Begin, 0));

    /// <summary>A key of a dialog's own marks from then on what it goes by.</summary>
    public static void Show(Window window, int which) => Desk.Send(window, Wm.ChangeMarks, As(Clear, which));

    private static nint As(int how, int which) => how | (which << 16);
}
