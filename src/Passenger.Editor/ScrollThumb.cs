using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace Passenger.Editor;

/// <summary>Every scrollbar's thumb (the host's ScrollBar theme), dragged one way: its track's value is the value at the
/// press moved by how far the pointer has gone along the track since, measured where the track stands, which the drag never
/// moves, so the thumb stays under the pointer to the release however the moves fall between layouts, and a move across
/// the bar alone moves nothing. Its track leaves the thumb's drag to it (IgnoreThumbDrag), and lays it out again as the
/// view alone changes: Avalonia's own does so only for the range and the value.</summary>
public sealed class ScrollThumb : Thumb
{
    static ScrollThumb() => Track.ViewportSizeProperty.Changed.AddClassHandler<Track>((track, _) => track.InvalidateArrange());

    /// <summary>Where the pointer was pressed, in its track's place, and the track's value then; null between drags.</summary>
    private (Point At, double Value)? pressed;

    protected override Type StyleKeyOverride => typeof(Thumb);

    /// <summary>The value a drag along <paramref name="track"/> comes to: <paramref name="from"/>, its value at the press,
    /// moved by <paramref name="moved"/>, how far the pointer has gone since, within the track's range; null while the track
    /// has nothing to scroll.</summary>
    public static double? DraggedTo(Track track, double from, Vector moved)
    {
        double value = from + track.ValueFromDistance(moved.X, moved.Y);
        return double.IsFinite(value) ? Math.Max(track.Minimum, Math.Min(track.Maximum, value)) : null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        pressed = Parent is Track track ? (e.GetPosition(track), track.Value) : null;
        base.OnPointerPressed(e);
    }

    /// <summary>The value set before the drag's step is told, so what hears the step reads where it went.</summary>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pressed is { } press && Parent is Track track && DraggedTo(track, press.Value, e.GetPosition(track) - press.At) is { } value)
        {
            track.SetCurrentValue(Track.ValueProperty, value);
        }
        base.OnPointerMoved(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        pressed = null;
        base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        pressed = null;
        base.OnPointerCaptureLost(e);
    }
}
