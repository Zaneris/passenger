namespace Passenger.Editor;

/// <summary>Keeps the row that matters in a view (the caret's line, a list's chosen row) in sight as the view's room
/// shrinks: a tool window opened under it, a theme's layout, the window made smaller. A row that was in sight whole is
/// followed only as far as it needs; one the person scrolled away from is left where it is, and so is a view whose room
/// grows.</summary>
public static class HeldInSight
{
    /// <summary>What a layout's rounding moves a place by at most.</summary>
    private const double Near = 0.5;

    /// <summary>Whether a row <paramref name="height"/> high at <paramref name="top"/> stands whole in a view scrolled to
    /// <paramref name="at"/> with so much room.</summary>
    public static bool Sees(double at, double top, double height, double room) => top >= at - Near && top + height <= at + room + Near;

    /// <summary>Where a view scrolled to <paramref name="at"/> stands to show that row whole at its foot in the room it has now:
    /// where it stood while the row is above its foot, and at the row's top where the room holds less than a row.</summary>
    public static double Follow(double at, double top, double height, double room) => Math.Min(top, Math.Max(at, top + height - room));
}
