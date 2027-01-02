namespace Passenger.Win32;

/// <summary>What the system itself says of a part of one of its controls, from 1 on: an arrow, a page's way or the thumb of a bar. <paramref name="Place"/> is in the window's client area, and a scroll bar's part that
/// isn't seen has none.</summary>
/// <param name="Press">What its deed asks of the bar; null for the thumb, which has none.</param>
internal sealed record SystemPart(string Name, string? About, Rect? Place, Action? Press)
{
    public bool IsSeen => Place is { Width: > 0, Height: > 0 };
}

/// <summary>The parts of a scroll bar and of a track bar, as Windows numbers them (Win32Asks' parts). They are for an app that asks for its own bars' parts: who reads the screen is told of a bar as one
/// (<see cref="ScreenReader"/>) and never led into it, so their names are in English alone.</summary>
internal static class SystemParts
{
    private const int LineBack = 0, LineOn = 1, PageBack = 2, PageOn = 3;

    public static SystemPart[] Of(Window window) => window.State switch { ScrollBarControl bar => OfScrollBar(window, bar.Bar), TrackBar track => track.Parts, _ => [] };

    private static SystemPart[] OfScrollBar(Window window, ScrollBar bar)
    {
        bool isUpright = ScrollBarControl.IsUpright(window);
        int length = isUpright ? window.Client.Height : window.Client.Width, arrow = Math.Min(Frames.ScrollBar, length / 2);
        // One with nowhere to go is all thumb between its arrows, and one that is off has none.
        BarParts at = BarParts.Of(bar, length, drawn: true) ?? new BarParts(arrow, length - (2 * arrow), length - (2 * arrow), arrow);
        bool hasThumb = window.IsEnabled && at.HasThumb;
        (string line, string way, string back, string on) = isUpright ? ("line", "vertical", "up", "down") : ("column", "horizontal", "left", "right");
        return
        [
            new SystemPart(Named(line, back), $"Moves the {way} position {back} one {line}", Along(0, at.Arrow), Press(LineBack)),
            new SystemPart(Named("page", back), $"Moves the {way} position {back} a couple of {line}s", hasThumb && at.At > at.Arrow ? Along(at.Arrow, at.At) : null, Press(PageBack)),
            new SystemPart("Position", $"Indicates the current {way} position, and can be dragged to change it directly", hasThumb ? Along(at.At, at.At + at.Thumb) : null, null),
            new SystemPart(Named("page", on), $"Moves the {way} position {on} a couple of {line}s", hasThumb && at.At + at.Thumb < length - at.Arrow ? Along(at.At + at.Thumb, length - at.Arrow) : null, Press(PageOn)),
            new SystemPart(Named(line, on), $"Moves the {way} position {on} one {line}", Along(length - at.Arrow, length), Press(LineOn)),
        ];

        Rect Along(int from, int to) => isUpright ? new Rect(0, from, window.Client.Width, to) : new Rect(from, 0, to, window.Client.Height);

        Action Press(int what) => () => BarPress.Once(window, isUpright, what);
    }

    /// <summary>A part's name by what it moves by and where to, such as Column left.</summary>
    public static string Named(string by, string to) => $"{char.ToUpperInvariant(by[0])}{by[1..]} {to}";

    /// <summary>The part beside another: before it or after it, those that aren't seen passed over; 0 for none.</summary>
    public static int Beside(SystemPart[] parts, int part, int by)
    {
        for (int i = part - 1 + by; i >= 0 && i < parts.Length; i += by)
        {
            if (parts[i].IsSeen)
            {
                return i + 1;
            }
        }
        return 0;
    }
}
