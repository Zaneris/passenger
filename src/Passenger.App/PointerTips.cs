using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Where a tip at the pointer opens, every such tip's one way, installed once for all: below the pointer, clear of
/// its cursor, as Avalonia places one; and where no room is left below it (a control by a screen's foot), above the
/// control the pointer is on, clear of it, or a row's height above the pointer on a taller one, so a click as the tip
/// shows reaches the control. Avalonia's own turn upward keeps the offset downwards, laying the tip over the pointer
/// (AvaloniaUI/Avalonia#19829). A tip placed otherwise (above the status bar, beside a stripe) is left as it is. None
/// opens during a drag.</summary>
public static class PointerTips
{
    /// <summary>The room between a tip turned upward and what it stands above.</summary>
    public const double Above = Gaps.Small;

    /// <summary>Where the pointer last stood in each top level, in its own coordinates.</summary>
    private static readonly ConditionalWeakTable<TopLevel, StrongBox<Point>> Pointers = [];

    /// <summary>The part of a control a tip at the pointer stands clear of where the control draws rows of its own (a grid's
    /// row under the pointer), in its own coordinates; none for the control whole.</summary>
    public static readonly AttachedProperty<Rect?> OverProperty = AvaloniaProperty.RegisterAttached<Control, Rect?>("Over", typeof(PointerTips));

    /// <summary>The placement laid on a control while its tip shows, taken back as it closes.</summary>
    private static readonly ConditionalWeakTable<Control, IDisposable> Laid = [];

    public static void Install()
    {
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        // A popup drawn in its window's own layer (a window nobody sees draws its menus so) is no part of the window's route.
        InputElement.PointerMovedEvent.AddClassHandler<OverlayPopupHost>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        // A pen put down, or a press given by a program, comes with no move to its place before it.
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<OverlayPopupHost>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        ToolTip.ToolTipOpeningEvent.AddClassHandler<Control>(Opening);
        ToolTip.IsOpenProperty.Changed.AddClassHandler<Control>((host, change) =>
        {
            if (change.NewValue is false && Laid.TryGetValue(host, out IDisposable? laid))
            {
                Laid.Remove(host);
                laid.Dispose();
            }
        });
    }

    private static void Stood(Visual over, PointerEventArgs e)
    {
        if (TopLevel.GetTopLevel(over) is { } top)
        {
            Pointers.GetValue(top, static _ => new StrongBox<Point>()).Value = e.GetPosition(top);
        }
    }

    private static void Opening(Control host, CancelRoutedEventArgs e)
    {
        // A tip of what a drag passes over would lie over where it lands.
        if (HeldDrag.IsUnderWay(host))
        {
            e.Cancel = true;
            return;
        }
        if (e.Cancel || ToolTip.GetPlacement(host) != PlacementMode.Pointer || TopLevel.GetTopLevel(host) is not { } top
            || !Pointers.TryGetValue(top, out StrongBox<Point>? last) || top.TranslatePoint(last.Value, host) is not { } pointer)
        {
            return;
        }
        double below = ToolTip.GetVerticalOffset(host);
        CustomPopupPlacementCallback place = placement => Place(placement, host, pointer, below);
        IDisposable? placed = host.SetValue(ToolTip.PlacementProperty, PlacementMode.Custom, BindingPriority.Animation);
        IDisposable? called = host.SetValue(ToolTip.CustomPopupPlacementCallbackProperty, place, BindingPriority.Animation);
        Laid.AddOrUpdate(host, new Both(placed, called));
    }

    /// <summary>The tip anchored on a stretch from above the control (or a row's height above the pointer) down to the
    /// pointer's offset below it: hung below its foot where it fits, else turned upward to stand on its top.</summary>
    private static void Place(CustomPopupPlacement placement, Control host, Point pointer, double below)
    {
        // The control's bounds in the top level's coordinates, which the pointer in its own is scaled to.
        Rect bounds = placement.AnchorRectangle;
        double scaleX = host.Bounds.Width > 0 ? bounds.Width / host.Bounds.Width : 1;
        double scaleY = host.Bounds.Height > 0 ? bounds.Height / host.Bounds.Height : 1;
        Point at = new(bounds.X + (pointer.X * scaleX), bounds.Y + (pointer.Y * scaleY));
        double over = host.GetValue(OverProperty) is { } part ? bounds.Y + (part.Y * scaleY) : bounds.Top;
        double top = Math.Max(over, at.Y - (ListRow.Height * scaleY)) - Above;
        placement.AnchorRectangle = new Rect(at.X, top, 1, Math.Max(1, at.Y + below - top));
        placement.Anchor = PopupAnchor.BottomLeft;
        placement.Gravity = PopupGravity.BottomRight;
        placement.Offset = new Point(placement.Offset.X, 0);
    }

    private sealed class Both(IDisposable? first, IDisposable? second) : IDisposable
    {
        public void Dispose()
        {
            first?.Dispose();
            second?.Dispose();
        }
    }
}
