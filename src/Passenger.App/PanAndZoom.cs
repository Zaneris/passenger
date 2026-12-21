using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Where a picture drawn once in its own units on a layer stands in the control showing it (a schema's diagram, the
/// dependency map): its zoom and its offset, the layer moved and scaled to them by its transform alone, so nothing is drawn
/// again. The wheel pans it by the window's rows as every view's notch moves (<see cref="WheelSteps"/>), and with the command
/// key zooms it about the pointer; every zoom keeps what is <paramref name="drawn"/> in view.</summary>
public sealed class PanAndZoom(Control host, Visual layer, Func<Rect> drawn, Action zoomed)
{
    public double Zoom { get; set; } = 1;

    public Vector Offset { get; set; }

    /// <summary>A point of the control in the picture's own units.</summary>
    public Point ToContent(Point at) => new((at.X - Offset.X) / Zoom, (at.Y - Offset.Y) / Zoom);

    /// <summary>The layer moved and scaled to where the picture stands.</summary>
    public void Place() => layer.RenderTransform = new MatrixTransform(Matrix.CreateScale(Zoom, Zoom) * Matrix.CreateTranslation(Offset.X, Offset.Y));

    /// <summary>Zooms to <paramref name="to"/>, the picture's point under <paramref name="at"/> staying under it as far as
    /// the drawing stays in view: one smaller than the control within it, a margin in from its sides, a larger one covering
    /// it, so no zoom leaves the control empty.</summary>
    public void ZoomAbout(double to, Point at)
    {
        Point on = ToContent(at);
        Zoom = Math.Clamp(to, 0.05, ZoomedPicture.Most);
        Offset = new Vector(at.X - (on.X * Zoom), at.Y - (on.Y * Zoom));
        Rect whole = drawn();
        if (whole.Width > 0 && host.Bounds.Width > 0)
        {
            Offset += new Vector(Kept((whole.X * Zoom) + Offset.X, whole.Width * Zoom, host.Bounds.Width),
                Kept((whole.Y * Zoom) + Offset.Y, whole.Height * Zoom, host.Bounds.Height));
        }
        Place();
        zoomed();
    }

    /// <summary>How far a drawing's stretch along one side moves to be kept in view, as <see cref="ZoomAbout"/> keeps it.</summary>
    private static double Kept(double start, double length, double room)
    {
        (double least, double most) = (Gaps.Wide, room - Gaps.Wide);
        return length <= most - least
            ? start < least ? least - start : start + length > most ? most - (start + length) : 0
            : start > least ? least - start : start + length < most ? most - (start + length) : 0;
    }

    /// <summary>The wheel turned over the control: it pans the picture, or with the command key zooms it about the pointer.</summary>
    public void Wheel(PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & Keystroke.Command) != 0)
        {
            ZoomAbout(Zoom * Math.Pow(1.2, e.Delta.Y), e.GetPosition(host));
        }
        else
        {
            Offset += WheelSteps.Rows(e, new Size(ListRow.Height, ListRow.Height), host.Bounds.Height / ListRow.Height) * ListRow.Height;
            Place();
        }
        e.Handled = true;
    }
}
