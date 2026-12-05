namespace Passenger.Editor;

/// <summary>How fast autoscroll moves the text along one axis, from how far the pointer is from where the middle press
/// was: not at all within the still zone, so a hand at rest scrolls nothing, then faster the farther past it, slowly at
/// first for reading and quickly far out for crossing a long file.</summary>
public static class AutoscrollSpeed
{
    /// <summary>How far the pointer may stray from the press, either way along an axis, before that axis scrolls.</summary>
    public const double StillZone = 12;

    /// <summary>Units a second for each unit past the still zone, near it.</summary>
    private const double Near = 4;

    /// <summary>How much faster each unit past the still zone makes the next, so speed grows with the square far out.</summary>
    private const double Growth = 0.04;

    /// <summary>Units a second along an axis, toward the pointer, for its distance from the press along that axis.</summary>
    public static double Of(double distance)
    {
        double past = Math.Abs(distance) - StillZone;
        return past <= 0 ? 0 : Math.CopySign(past * (Near + (past * Growth)), distance);
    }
}
