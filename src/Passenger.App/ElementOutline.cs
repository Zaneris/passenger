using Avalonia;
using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The accent outline a designer draws round the element chosen in its picture (the XAML preview's, a form's): a
/// frame standing outside the element's box, so it shows on an element drawn in the accent's own colour, letting the
/// pointer through to what is under it.</summary>
public sealed class ElementOutline : Border
{
    /// <summary>How far the outline stands outside the box it outlines.</summary>
    public const double Breadth = 2;

    public ElementOutline()
    {
        BorderThickness = new Thickness(Breadth);
        IsVisible = false;
        IsHitTestVisible = false;
        this.Bind(BorderBrushProperty, this.GetResourceObservable(TokenKeys.Accent));
    }

    /// <summary>Styled as the Border it is.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>Shows the outline round a box, in the coordinates of the canvas it is in.</summary>
    public void Around(Rect box)
    {
        Canvas.SetLeft(this, box.X - Breadth);
        Canvas.SetTop(this, box.Y - Breadth);
        Width = box.Width + (2 * Breadth);
        Height = box.Height + (2 * Breadth);
        IsVisible = true;
    }
}
