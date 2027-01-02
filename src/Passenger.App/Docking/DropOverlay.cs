using Avalonia;
using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>The layer over a frame (the tool windows', the editors') that lights up where a drag would drop what it
/// carries: an accent outline over the place, whose name the pointer carries (<see cref="DragName"/>). It takes no pointer,
/// and stands above the hairline dividers, which stand above the panes.</summary>
public sealed class DropOverlay : Canvas
{
    // Ringed as broad as the focus ring, which marks where the keys go as this marks where the drop would.
    private readonly Border zone = new() { BorderThickness = new Thickness(FocusRing.RingWidth), Classes = { StyleClasses.Box } };

    private IDisposable ground;
    private bool isLine;

    public DropOverlay()
    {
        IsHitTestVisible = false;
        IsVisible = false;
        ZIndex = 2;
        zone.Bind(Border.BorderBrushProperty, zone.GetResourceObservable(TokenKeys.Accent));
        ground = zone.Bind(Border.BackgroundProperty, zone.GetResourceObservable(TokenKeys.DropZone));
        Children.Add(zone);
    }

    /// <summary>Lights up a place, in the overlay's own coordinates, its outline drawn just inside it; a line between two items
    /// (<see cref="DropZone.Between"/>) is the accent alone, as an outline has no room in it and would draw nothing.</summary>
    public void Show(Rect place)
    {
        bool line = Math.Min(place.Width, place.Height) <= DropZone.Thick;
        if (line != isLine)
        {
            isLine = line;
            zone.BorderThickness = new Thickness(line ? 0 : FocusRing.RingWidth);
            zone.Classes.Set(StyleClasses.Box, !line);
            ground.Dispose();
            ground = zone.Bind(Border.BackgroundProperty, zone.GetResourceObservable(line ? TokenKeys.Accent : TokenKeys.DropZone));
        }
        SetLeft(zone, place.X + 2);
        SetTop(zone, place.Y + 2);
        zone.Width = Math.Max(0, place.Width - 4);
        zone.Height = Math.Max(0, place.Height - 4);
        IsVisible = true;
    }

    public void Hide() => IsVisible = false;
}
