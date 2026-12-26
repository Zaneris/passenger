using SkiaSharp;

namespace Passenger.Win32;

/// <summary>The bar under a main window's title that Windows gives one with no menu of its own while a window in it is large: that one's icon at
/// the left, and at the right the buttons to make it small, itself again, and to close it. White in a dark app too.</summary>
internal static class ChildMenuBar
{
    public const int Height = 20;

    private const int ButtonSize = 18, Step = 19, IconAt = 7, IconSize = 16;

    /// <summary>The large window a main one shows the bar for; none where it has a menu that shows as much, or none is large.</summary>
    public static Window? Of(Window window) => window.Parent is null && window.Menu != 0 ? window.Children.Select(child => Builtin.Of<MdiClient>(child)?.Filling).FirstOrDefault(filling => filling is not null) : null;

    private static IEnumerable<(int Part, Rect Place)> Buttons(Window window)
    {
        (int right, int top) = (window.Client.Right - 1, window.Client.Top - Height + 1);
        foreach ((int part, int number) in new[] { (Hit.Close, 0), (Hit.Largest, 1), (Hit.Smallest, 2) })
        {
            int left = right - ButtonSize - (number * Step);
            yield return (part, new Rect(left, top, left + ButtonSize, top + ButtonSize));
        }
    }

    /// <summary>Which of its buttons, or its icon, a point of the window is on; none for the rest of the bar and what is not the bar.</summary>
    public static int? PartAt(Window window, Point at)
    {
        if (Of(window) is not { } filling || !filling.Has(Style.SystemMenu) || at.Y < window.Client.Top - Height || at.Y >= window.Client.Top)
        {
            return null;
        }
        return at.X >= window.Client.Left + IconAt && at.X < window.Client.Left + IconAt + IconSize ? Hit.OwnMenu : Buttons(window).Where(button => button.Place.Holds(at)).Select(button => (int?)button.Part).FirstOrDefault();
    }

    /// <summary>A press on the bar, done to the large window as its own title's button would.</summary>
    public static void Press(Window window, Point at, bool twice)
    {
        if (Of(window) is not { } filling || PartAt(window, new Point(at.X - window.Corner.X, at.Y - window.Corner.Y)) is not { } part)
        {
            return;
        }
        if (part == Hit.OwnMenu ? twice && ChildFrame.IsOn(filling, Hit.Close) : ChildFrame.IsOn(filling, part) && ChildPress.IsHeld(window, part, PartAt))
        {
            Desk.Send(filling, Wm.SystemCommand, part switch { Hit.Smallest => SystemCommand.Minimize, Hit.Largest => SystemCommand.Restore, _ => SystemCommand.Close });
        }
    }

    public static void Draw(SKCanvas canvas, Window window, Window filling)
    {
        const uint White = 0xFFFFFFFF, Foot = 0xFFF2F2F2, Last = 0xFFF0F0F0, Line = 0xFFE5E5E5, HotLine = 0xFFCCCCCC, PressedLine = 0xFF999999, Sign = 0xFF7A8896, Off = 0xFFC3CAD1;
        (int left, int top, int right) = (window.Client.Left, window.Client.Top - Height, window.Client.Right);
        Shapes.Box(canvas, new SKRect(left, top, right, top + Height), White);
        Shapes.Box(canvas, new SKRect(left, top + Height - 2, right, top + Height - 1), Foot);
        Shapes.Box(canvas, new SKRect(left, top + Height - 1, right, top + Height), Last);
        ChildFrame.DrawIcon(canvas, filling, new Rect(left + IconAt, top + 1, left + IconAt + IconSize, top + 1 + IconSize));
        if (!filling.Has(Style.SystemMenu))
        {
            return;
        }
        foreach ((int part, Rect place) in Buttons(window))
        {
            bool isPressed = window.PressedPart == part, isHot = window.HotPart == part && window.PressedPart is null;
            (uint ground, uint line) = isPressed ? (HotLine, PressedLine) : isHot ? (Line, HotLine) : (White, Line);
            const float Round = 1.5f;
            SKRect all = place;
            Shapes.Rounded(canvas, all, Round, ground, line, line);
            ClassicMarks.Caption(canvas, new Rect(place.Left + 1, place.Top + 1, place.Right - 1, place.Bottom - 1), part switch { Hit.Smallest => ClassicMarks.Small, Hit.Largest => ClassicMarks.Itself, _ => ClassicMarks.Closes }, ChildFrame.IsOn(filling, part) ? Sign : Off);
        }
    }
}
