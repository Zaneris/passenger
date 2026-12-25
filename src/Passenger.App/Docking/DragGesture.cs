using Avalonia;
using Avalonia.Input;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>Where a drag would drop what it carries: the place to light up, in its overlay's coordinates, and what goes
/// there when there is a name to give; the overlay is the gesture's own unless another is named (a tab over another
/// window's editors lights up that window's).</summary>
public readonly record struct DropZone(Rect Place, Words? Name = null, DropOverlay? Overlay = null);

/// <summary>How far a press goes before it is a drag rather than a click, wherever something is dragged: a tool window, an
/// editor tab, the Explorer's rows, a Toolbox item, a form's component, a diagram's box or its view.</summary>
public static class DragGesture
{
    public const double Threshold = 6;

    /// <summary>Whether a pointer this far from its press has gone far enough to be a drag.</summary>
    public static bool Drags(Vector moved) => moved.Length >= Threshold;
}

/// <summary>Something pressed on to be dragged to a drop place (a tool window by its stripe button or header, an editor
/// tab): it is a drag, and no click, once the pointer has gone <see cref="DragGesture.Threshold"/> from the press; meanwhile the
/// overlay lights up the place under the pointer that <paramref name="placeAt"/> gives, and the release hands the point
/// to <paramref name="drop"/>, unless Escape ended it first (<see cref="HeldDrag"/>). Points are in
/// <paramref name="surface"/>'s coordinates, the overlay's own.</summary>
public sealed class DragGesture<T>(Visual surface, DropOverlay overlay, Func<T, Point, DropZone?> placeAt, Action<T, Point> drop)
{
    private (T Item, Point Start, IInputElement? Handle, bool Dragging)? pressed;
    private DropOverlay? lit;

    /// <summary>Whether Escape ended the drag whose button is still down, so its release drops nothing and is no click.</summary>
    private bool escaped;

    /// <summary>A left press on what may be dragged. The handle given takes the pointer until the release; a button,
    /// which takes it itself and is released by losing it, gives none.</summary>
    public void Begin(T item, PointerPressedEventArgs e, IInputElement? handle = null)
    {
        if (!e.GetCurrentPoint(surface).Properties.IsLeftButtonPressed)
        {
            return;
        }
        escaped = false;
        pressed = (item, e.GetPosition(surface), handle, false);
        if (handle is not null)
        {
            e.Pointer.Capture(handle);
        }
    }

    /// <summary>Moves a drag on; true once it has gone far enough to be one.</summary>
    public bool Continue(PointerEventArgs e)
    {
        if (pressed is not { } current)
        {
            return false;
        }
        Point at = e.GetPosition(surface);
        Vector moved = at - current.Start;
        if (!current.Dragging && !DragGesture.Drags(moved))
        {
            return false;
        }
        if (!current.Dragging)
        {
            pressed = current with { Dragging = true };
            HeldDrag.Begin(surface, () =>
            {
                Cancel();
                escaped = true;
            });
            DraggingChanged?.Invoke(this, (current.Item, true));
        }
        if (placeAt(current.Item, at) is { } place)
        {
            DropOverlay on = place.Overlay ?? overlay;
            if (lit != on)
            {
                lit?.Hide();
            }
            on.Show(place.Place, place.Name);
            lit = on;
        }
        else
        {
            Unlight();
        }
        return true;
    }

    /// <summary>Ends a press: dragged, what it carried is dropped where the pointer is. True when it was a drag, one Escape
    /// ended too, which a button then takes as no click.</summary>
    public bool End(PointerEventArgs e)
    {
        if (pressed is not { } current)
        {
            bool was = escaped;
            escaped = false;
            return was;
        }
        pressed = null;
        Unlight();
        if (current.Dragging)
        {
            drop(current.Item, e.GetPosition(surface));
            DraggingChanged?.Invoke(this, (current.Item, false));
        }
        if (current.Handle is not null)
        {
            e.Pointer.Capture(null);
        }
        return current.Dragging;
    }

    /// <summary>Forgets a press whose release was never seen (it went outside what takes the gesture's events), dropping nothing.</summary>
    public void Cancel()
    {
        (T Item, Point Start, IInputElement? Handle, bool Dragging)? was = pressed;
        pressed = null;
        escaped = false;
        Unlight();
        if (was is { Dragging: true } dragged)
        {
            DraggingChanged?.Invoke(this, (dragged.Item, false));
        }
    }

    /// <summary>A press became a drag (true), or a drag ended, dropped where it was let go or forgotten (false), with
    /// what it carries.</summary>
    public event EventHandler<(T Item, bool Dragging)>? DraggingChanged;

    private void Unlight()
    {
        lit?.Hide();
        lit = null;
    }
}
