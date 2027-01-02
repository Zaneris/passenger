using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>The name of what is dragged, with the place it would go to where it is over one ("Terminal: Right Top"), beside
/// the pointer wherever it goes, out of the window too: a popup of its own, over every window, which takes neither the
/// pointer nor the keys.</summary>
public sealed class DragName
{
    /// <summary>How far from the pointer the name stands, clear of its cursor.</summary>
    private const double Apart = 16;

    private readonly Control surface;
    private readonly TextBlock words = new() { Classes = { StyleClasses.Strong } };
    private readonly Popup popup;
    private Point pointer;

    /// <param name="surface">What the drag's points are in.</param>
    /// <param name="layer">What holds the popup, from which it takes its look.</param>
    public DragName(Control surface, Panel layer)
    {
        this.surface = surface;
        Border named = new() { Classes = { StyleClasses.Box }, Padding = new Thickness(Gaps.Normal, Gaps.Small), Child = words };
        named.Bind(Border.BackgroundProperty, named.GetResourceObservable(TokenKeys.Popup));
        popup = new Popup
        {
            Child = named,
            PlacementTarget = surface,
            // Avalonia keeps every other placement's rectangle within the surface, which a drag leaves.
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = Place,
            Topmost = true,
            IsHitTestVisible = false,
            Focusable = false,
        };
        layer.Children.Add(popup);
    }

    /// <summary>What it says now, or null while nothing is dragged.</summary>
    public string? Said => popup.IsOpen ? words.Text : null;

    /// <summary>Says a name beside a point of the surface.</summary>
    public void Show(Point at, Words name)
    {
        ShownWords.Set(words, TextBlock.TextProperty, name);
        pointer = at;
        // The popup is placed again as this changes, though its place is the callback's to say.
        popup.PlacementRect = new Rect(at, new Size(1, 1));
        if (!popup.IsOpen && TopLevel.GetTopLevel(surface) is not null)
        {
            popup.IsOpen = true;
        }
    }

    public void Hide() => popup.IsOpen = false;

    /// <summary>Below and right of the pointer, turned to its other side at a screen's edge, never slid under it.</summary>
    private void Place(CustomPopupPlacement placement)
    {
        if (TopLevel.GetTopLevel(surface) is not { } top || surface.TranslatePoint(pointer, top) is not { } at)
        {
            return;
        }
        placement.AnchorRectangle = new Rect(at, new Size(0, 0)).Inflate(Apart);
        placement.Anchor = PopupAnchor.BottomRight;
        placement.Gravity = PopupGravity.BottomRight;
        placement.ConstraintAdjustment = PopupPositionerConstraintAdjustment.FlipX | PopupPositionerConstraintAdjustment.FlipY;
        placement.Offset = default;
    }
}
