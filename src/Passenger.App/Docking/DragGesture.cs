using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>Where a drag would drop what it carries: the place to light up, in its overlay's coordinates, or none for one no
/// overlay can light up (a window yet to be made), and what goes there by its name and the place's, said beside the
/// pointer; the overlay is the gesture's own unless another is named (a tab over another window's editors lights up that
/// window's).</summary>
public readonly record struct DropZone(Rect? Place, Words? Name = null, DropOverlay? Overlay = null)
{
    /// <summary>A line across a list or a strip where what is dropped goes in between two of its items, at
    /// <paramref name="at"/> along it: down <paramref name="across"/> where the items stand one under another, or over it.</summary>
    public static DropZone Between(Rect across, double at, bool down)
    {
        return new DropZone(down ? new Rect(across.X, at - (Thick / 2), across.Width, Thick) : new Rect(at - (Thick / 2), across.Y, Thick, across.Height));
    }

    /// <summary>How thick such a line's room is, its outline drawn inside it.</summary>
    public const double Thick = 6;
}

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
/// to <paramref name="drop"/>, unless Escape ended it first (<see cref="HeldDrag"/>). What has a name
/// (<paramref name="nameOf"/>) goes by it, or by its place's words, beside the pointer (<see cref="DragName"/>). Points are in
/// <paramref name="surface"/>'s coordinates, the overlay's own.</summary>
public sealed class DragGesture<T>(Control surface, DropOverlay overlay, Func<T, Point, DropZone?> placeAt, Action<T, Point> drop, Func<T, Words>? nameOf = null)
{
    private readonly DragName? named = nameOf is null ? null : new DragName(surface, overlay);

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
            Fade(current.Handle, true);
            DraggingChanged?.Invoke(this, (current.Item, true));
        }
        DropZone? zone = placeAt(current.Item, at);
        if (zone is { Place: { } place } shown)
        {
            DropOverlay on = shown.Overlay ?? overlay;
            if (lit != on)
            {
                lit?.Hide();
            }
            on.Show(place);
            lit = on;
        }
        else
        {
            Unlight();
        }
        named?.Show(at, zone?.Name ?? nameOf!(current.Item));
        return true;
    }

    /// <summary>What the pointer took hold of drawn faint while it is dragged, as what is about to go elsewhere.</summary>
    private static void Fade(IInputElement? handle, bool dragged)
    {
        if (handle is Visual held)
        {
            ListRow.Dim(held, dragged);
        }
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
            LetGo(current.Handle);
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
            LetGo(dragged.Handle);
            DraggingChanged?.Invoke(this, (dragged.Item, false));
        }
    }

    /// <summary>A press became a drag (true), or a drag ended, dropped where it was let go or forgotten (false), with
    /// what it carries.</summary>
    public event EventHandler<(T Item, bool Dragging)>? DraggingChanged;

    /// <summary>What was dragged is as it was, its name gone from beside the pointer.</summary>
    private void LetGo(IInputElement? handle)
    {
        named?.Hide();
        Fade(handle, false);
    }

    private void Unlight()
    {
        lit?.Hide();
        lit = null;
    }
}
