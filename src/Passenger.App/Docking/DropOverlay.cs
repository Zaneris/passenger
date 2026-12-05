using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>The layer over a frame (the tool windows', the editors') that lights up where a drag would drop what it
/// carries: an accent outline over the place, naming what goes there when there is a name to give, on a popup's ground in
/// its middle, so the name reads clear of the tabs and words under it. It takes no pointer, and stands above the hairline
/// dividers, which stand above the panes.</summary>
public sealed class DropOverlay : Canvas
{
    // Ringed as broad as the focus ring, which marks where the keys go as this marks where the drop would.
    private readonly Border zone = new() { BorderThickness = new Thickness(FocusRing.RingWidth), Classes = { StyleClasses.Box } };
    private readonly WrappingWords label = new() { Classes = { StyleClasses.Strong }, TextAlignment = TextAlignment.Center };
    private readonly Border named = new()
    {
        Classes = { StyleClasses.Box },
        Padding = new Thickness(Gaps.Wide, Gaps.Normal),
        Margin = new Thickness(Gaps.Normal),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };

    public DropOverlay()
    {
        IsHitTestVisible = false;
        IsVisible = false;
        ZIndex = 2;
        named.Child = label;
        named.Bind(Border.BackgroundProperty, named.GetResourceObservable(TokenKeys.Popup));
        zone.Child = named;
        zone.Bind(Border.BorderBrushProperty, zone.GetResourceObservable(TokenKeys.Accent));
        zone.Bind(Border.BackgroundProperty, zone.GetResourceObservable(TokenKeys.DropZone));
        Children.Add(zone);
    }

    /// <summary>Lights up a place, in the overlay's own coordinates, its outline drawn just inside it.</summary>
    public void Show(Rect place, Words? name)
    {
        SetLeft(zone, place.X + 2);
        SetTop(zone, place.Y + 2);
        zone.Width = Math.Max(0, place.Width - 4);
        zone.Height = Math.Max(0, place.Height - 4);
        ShownWords.Set(label, TextBlock.TextProperty, name);
        named.IsVisible = name is not null;
        IsVisible = true;
    }

    public void Hide() => IsVisible = false;
}
