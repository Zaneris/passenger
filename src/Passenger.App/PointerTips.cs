using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>Where a tip at the pointer opens, every such tip's one way, installed once for all: below the pointer, clear of
/// its cursor, as Avalonia places one; and where no room is left below it (a control by a screen's foot), above the
/// control the pointer is on, clear of it, or a row's height above the pointer on a taller one, so a click as the tip
/// shows reaches the control. Avalonia's own turn upward keeps the offset downwards, laying the tip over the pointer
/// (AvaloniaUI/Avalonia#19829). A tip placed otherwise (above the status bar, beside a stripe) is left as it is. None
/// opens during a drag, nor while the wheel turns: a turn closes the one under the pointer, and once the wheel has rested as
/// long as a pointer does before a tip, that of what it brought there opens.</summary>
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

    /// <summary>A pointer's wait before a tip, which the wheel's rest takes in full, never the short one from a tip to the next: that
    /// would make and lay out a tip at every step down a list, ten times the step's own work.</summary>
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(ToolTip.ShowDelayProperty.GetDefaultValue(typeof(Control)));

    /// <summary>When the wheel last turned, null once it rested; and over what.</summary>
    private static long? turned;

    private static WeakReference<TopLevel>? turnedOver;

    /// <summary>How many tests hold the wheel's rest off (<see cref="HoldRest"/>).</summary>
    private static int held;

    /// <summary>The control whose tip the wheel's rest opened, closed as the pointer leaves it: the tooltip service goes by what it
    /// last heard of the pointer, before the wheel moved what lies under it.</summary>
    private static WeakReference<Control>? rested;

    private static readonly Debounce Rest = new(Wait, () =>
    {
        turned = null;
        if (turnedOver?.TryGetTarget(out TopLevel? top) == true && top.IsPointerOver && Pointers.TryGetValue(top, out StrongBox<Point>? at) && Under(top, at.Value) is { } host && !ToolTip.GetIsOpen(host))
        {
            rested = new WeakReference<Control>(host);
            ToolTip.SetIsOpen(host, true);
        }
        return Task.CompletedTask;
    }, unheld: "a tip follows the pointer, which a screenshot or a test holds still");

    /// <summary>For a test: the wheel's rest put off until let go, however long a step takes.</summary>
    public static IDisposable HoldRest()
    {
        held++;
        return new Both(Rest.HoldOpen(), new Held());
    }

    private sealed class Held : IDisposable
    {
        public void Dispose() => held--;
    }

    /// <summary>Whether the wheel turns, by the time since its last turn.</summary>
    private static bool Turns => turned is { } last && (held > 0 || Stopwatch.GetElapsedTime(last) < Wait);

    /// <summary>The control whose tip a pointer resting at a place shows, as the tooltip service finds it; null for none.</summary>
    private static Control? Under(TopLevel top, Point at) => (top.InputHitTest(at, enabledElementsOnly: false) as Visual)?.GetSelfAndVisualAncestors().OfType<Control>()
        .FirstOrDefault(c => ToolTip.GetTip(c) is not null && ToolTip.GetServiceEnabled(c) && (c.IsEffectivelyEnabled || ToolTip.GetShowOnDisabled(c)));

    public static void Install()
    {
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        // A popup drawn in its window's own layer (a window nobody sees draws its menus so) is no part of the window's route.
        InputElement.PointerMovedEvent.AddClassHandler<OverlayPopupHost>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        // A pen put down, or a press given by a program, comes with no move to its place before it.
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<OverlayPopupHost>(Stood, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerExitedEvent.AddClassHandler<TopLevel>((_, _) => CloseRested());
        InputElement.PointerWheelChangedEvent.AddClassHandler<TopLevel>(Turning, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerWheelChangedEvent.AddClassHandler<OverlayPopupHost>(Turning, RoutingStrategies.Tunnel, handledEventsToo: true);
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
            Point at = e.GetPosition(top);
            Pointers.GetValue(top, static _ => new StrongBox<Point>()).Value = at;
            // A press closes it as the service does its own.
            CloseRested(but: rested is null || e is PointerPressedEventArgs ? null : Under(top, at));
        }
    }

    /// <summary>Closes the tip the wheel's rest opened, unless it is that of what the pointer is on.</summary>
    private static void CloseRested(Control? but = null)
    {
        if (rested?.TryGetTarget(out Control? host) == true && host != but)
        {
            rested = null;
            ToolTip.SetIsOpen(host, false);
        }
    }

    private static void Turning(Visual over, PointerWheelEventArgs e)
    {
        if (TopLevel.GetTopLevel(over) is not { } top)
        {
            return;
        }
        Point at = e.GetPosition(top);
        Pointers.GetValue(top, static _ => new StrongBox<Point>()).Value = at;
        if (Under(top, at) is { } host && ToolTip.GetIsOpen(host))
        {
            ToolTip.SetIsOpen(host, false);
        }
        (turned, turnedOver, rested) = (Stopwatch.GetTimestamp(), new WeakReference<TopLevel>(top), null);
        Rest.Restart();
    }

    private static void Opening(Control host, CancelRoutedEventArgs e)
    {
        if (Turns)
        {
            e.Cancel = true;
            return;
        }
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
