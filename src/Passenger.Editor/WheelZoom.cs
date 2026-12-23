using Avalonia.Input;
using Avalonia.Interactivity;

namespace Passenger.Editor;

/// <summary>The one way the mouse wheel turned with Ctrl (Cmd on macOS) and a trackpad's pinch change a text's size, over
/// the editor and over every view whose words grow with them: a notch of the wheel a point, a trackpad's small turns and a
/// pinch's steps added up until they make one. Without the key held the wheel scrolls as ever.</summary>
public sealed class WheelZoom
{
    /// <summary>The points a pinch spreading the fingers to twice their reach asks for.</summary>
    private const double PinchPoints = 10;

    /// <summary>What turns and pinches add up to, until they make a point.</summary>
    private double pending;

    /// <summary>Whether a turn of the wheel asks for a size rather than a scroll: Ctrl held, Cmd on macOS.</summary>
    public static bool Zooms(PointerWheelEventArgs e) => e.KeyModifiers.HasFlag(Keystroke.Command);

    /// <summary>The points a zooming turn asks for: none until the turns add up to one, below zero to make it smaller.</summary>
    public int Turned(PointerWheelEventArgs e) => Take(e.Delta.Y);

    /// <summary>The points a pinch's step asks for, as <see cref="Turned"/>.</summary>
    public int Pinched(PointerDeltaEventArgs e) => Take(e.Delta.X * PinchPoints);

    /// <summary>Has a view's zooming turns and pinches ask <paramref name="zoom"/> for points while <paramref name="zooms"/>
    /// says the wheel zooms (Settings' wheel zoom), before the view scrolls for them; its other turns scroll it.</summary>
    public static void Over(InputElement view, Func<bool> zooms, Action<int> zoom)
    {
        WheelZoom made = new();
        view.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
        {
            if (zooms() && Zooms(e))
            {
                Asked(made.Turned(e), zoom);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        view.AddHandler(InputElement.PointerTouchPadGestureMagnifyEvent, (_, e) =>
        {
            if (zooms())
            {
                Asked(made.Pinched(e), zoom);
                e.Handled = true;
            }
        });
    }

    private static void Asked(int points, Action<int> zoom)
    {
        if (points != 0)
        {
            zoom(points);
        }
    }

    private int Take(double more)
    {
        pending += more;
        int points = (int)Math.Truncate(pending);
        pending -= points;
        return points;
    }
}
