using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Passenger.Editor;

/// <summary>A drag under way, which Escape ends as though it had never begun: what it carries is back where it was, and
/// letting go of the button does nothing. Whatever is dragged in a window begins one as it takes the pointer's moves (a tab,
/// a row, a diagram's box, a column's edge); it is over as the button is let go, and a window has one at a time. The key is
/// taken before anything else hears it, so it closes no dialog under the drag.</summary>
public sealed class HeldDrag
{
    private static readonly AttachedProperty<HeldDrag?> CurrentProperty =
        AvaloniaProperty.RegisterAttached<HeldDrag, TopLevel, HeldDrag?>("Current");

    private readonly TopLevel window;
    private readonly Action abandon;

    private HeldDrag(TopLevel window, Action abandon)
    {
        this.window = window;
        this.abandon = abandon;
        window.GetValue(CurrentProperty)?.Over();
        window.SetValue(CurrentProperty, this);
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.PointerReleasedEvent, OnPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.PointerMovedEvent, OnPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>A drag begun in the window <paramref name="on"/> stands in; <paramref name="abandon"/> puts back what it
    /// moved and forgets the press.</summary>
    public static void Begin(Visual on, Action abandon)
    {
        if (TopLevel.GetTopLevel(on) is { } window)
        {
            _ = new HeldDrag(window, abandon);
        }
    }

    /// <summary>Whether something is dragged in the window a control stands in.</summary>
    public static bool IsUnderWay(Visual on) => TopLevel.GetTopLevel(on)?.GetValue(CurrentProperty) is not null;

    /// <summary>Whether a key was Escape with a drag under way in a window, which it ended: a window that takes its keys
    /// itself asks before it does.</summary>
    public static bool Ends(TopLevel window, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None || window.GetValue(CurrentProperty) is not { } drag)
        {
            return false;
        }
        drag.Over();
        drag.abandon();
        return true;
    }

    private void Over()
    {
        window.ClearValue(CurrentProperty);
        window.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
        window.RemoveHandler(InputElement.PointerReleasedEvent, OnPointer);
        window.RemoveHandler(InputElement.PointerMovedEvent, OnPointer);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e) => e.Handled |= Ends(window, e);

    /// <summary>The button let go, or let go where the window did not hear it: Escape is the window's again.</summary>
    private void OnPointer(object? sender, PointerEventArgs e)
    {
        PointerPointProperties held = e.GetCurrentPoint(window).Properties;
        if (!held.IsLeftButtonPressed)
        {
            Over();
        }
    }
}
