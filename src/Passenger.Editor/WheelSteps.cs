using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace Passenger.Editor;

/// <summary>How far a turn of the wheel moves a view that scrolls by its rows, one rule for every such view (the code
/// editor's, so each editor, console and diff, the Terminal, a table, completion's list, a row of tabs): a notch moves the
/// lines the system says a notch moves (<see cref="InForce"/>, which the host reads from the system), whole rows of the
/// view's own, or a page where the system asks for one, and sideways its characters; with Shift held a vertical turn
/// moves sideways. A turn the platform measures itself moves as it says: a trackpad's pixels, a macOS mouse's lines as
/// the system speeds them.</summary>
public static class WheelSteps
{
    /// <summary>What a notch moves where the system says nothing of it.</summary>
    public static readonly WheelAsked Default = new(3, 3);

    /// <summary>What a notch moves now, <see cref="Default"/> until the host reads the system.</summary>
    public static WheelAsked InForce { get; set; } = Default;

    /// <summary>The columns and rows a turn moves a view whose cell is <paramref name="cell"/> and whose sight holds
    /// <paramref name="rowsInSight"/> rows, up and left positive as the wheel's delta is: a part of a notch or a
    /// trackpad's small turn a fraction, which the view adds up. A view that scrolls only up and down says so
    /// (<paramref name="across"/> false), and Shift leaves its turn as it is.</summary>
    public static Vector Rows(PointerWheelEventArgs e, Size cell, double rowsInSight, bool across = true)
    {
        Vector delta = e.Delta;
        Vector measured = e.PlatformDeltaInfo.Value;
        if (across && e.KeyModifiers.HasFlag(KeyModifiers.Shift) && delta.X == 0)
        {
            delta = new Vector(delta.Y, 0);
            measured = new Vector(measured.Y, 0);
        }
        return e.PlatformDeltaInfo.Unit switch
        {
            PointerWheelPlatformDeltaUnit.Pixels => new Vector(Signed(delta.X, measured.X) / cell.Width, Signed(delta.Y, measured.Y) / cell.Height),
            PointerWheelPlatformDeltaUnit.Lines => new Vector(Signed(delta.X, measured.X), Signed(delta.Y, measured.Y)),
            _ => new Vector(delta.X * InForce.Characters, delta.Y * (InForce.ByPage ? Math.Max(1, Math.Floor(rowsInSight) - 1) : InForce.Lines)),
        };
    }

    /// <summary>A platform's own measure of a turn with the direction the wheel's delta gives, as each platform signs its
    /// own measure its own way.</summary>
    private static double Signed(double delta, double measured) => Math.Sign(delta) * Math.Abs(measured);
}

/// <summary>What a notch of the wheel moves: <paramref name="Lines"/> rows, or a page less a row where
/// <paramref name="ByPage"/>, and sideways <paramref name="Characters"/> columns.</summary>
public readonly record struct WheelAsked(int Lines, int Characters, bool ByPage = false);
