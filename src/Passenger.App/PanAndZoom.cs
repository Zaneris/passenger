using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Where a picture drawn once in its own units on a layer stands in the control showing it (a schema's diagram, the
/// dependency map): its zoom and its offset, the layer moved and scaled to them by its transform alone, so nothing is drawn
/// again. Zoom In and Zoom Out step as <see cref="ZoomedPicture"/>'s do, about the control's middle; the wheel pans it by
/// the window's rows as every view's notch moves (<see cref="WheelSteps"/>), and with the command key zooms it about the
/// pointer.</summary>
internal sealed class PanAndZoom(Control host, Visual layer, Action zoomed)
{
    public double Zoom { get; set; } = 1;

    public Vector Offset { get; set; }

    /// <summary>A point of the control in the picture's own units.</summary>
    public Point ToContent(Point at) => new((at.X - Offset.X) / Zoom, (at.Y - Offset.Y) / Zoom);

    /// <summary>The layer moved and scaled to where the picture stands.</summary>
    public void Place() => layer.RenderTransform = new MatrixTransform(Matrix.CreateScale(Zoom, Zoom) * Matrix.CreateTranslation(Offset.X, Offset.Y));

    public void ZoomIn() => ZoomAbout(ZoomedPicture.StepIn(Zoom), Middle);

    public void ZoomOut() => ZoomAbout(ZoomedPicture.StepOut(Zoom), Middle);

    public void ActualSize() => ZoomAbout(1, Middle);

    /// <summary>Zooms to <paramref name="to"/>, the picture's point under <paramref name="at"/> staying under it.</summary>
    public void ZoomAbout(double to, Point at)
    {
        Point on = ToContent(at);
        Zoom = Math.Clamp(to, 0.05, ZoomedPicture.Most);
        Offset = new Vector(at.X - (on.X * Zoom), at.Y - (on.Y * Zoom));
        Place();
        zoomed();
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

    private Point Middle => new(host.Bounds.Width / 2, host.Bounds.Height / 2);
}
