using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Passenger.App;

/// <summary>A row of tabs wider than its room, scrolled across with no bar of its own: the mouse wheel turned up or down
/// over it moves it across as a sideways turn does, so tabs out of sight come into view without the list of them. No tab
/// is wider than the strip's sight: one longer narrows, its words ending in an ellipsis, so a tab brought into view stands
/// whole, never cut at the strip's end under the tools beside it.</summary>
public static class TabStrips
{
    /// <summary>How far a notch of the wheel moves a strip, as far as it scrolls the editor's lines.</summary>
    private const double WheelStep = 50;

    /// <summary>The scroller of a row of tabs: an items control's, each in its container, or a panel's, each its child.</summary>
    public static ScrollViewer ScrollingAcross(Control tabs)
    {
        ScrollViewer strip = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = tabs };
        // Seen before the scroller's own handling, which moves a strip only by a sideways turn.
        strip.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) => Turned(strip, e), RoutingStrategies.Tunnel);
        strip.PropertyChanged += (_, e) =>
        {
            if (e.Property == Visual.BoundsProperty || e.Property == ScrollViewer.HorizontalScrollBarVisibilityProperty)
            {
                HoldTabs(strip, tabs);
            }
        };
        switch (tabs)
        {
            case ItemsControl items:
                items.ContainerPrepared += (_, e) => HoldTab(strip, e.Container);
                break;
            case Panel row:
                row.Children.CollectionChanged += (_, _) => HoldTabs(strip, tabs);
                break;
        }
        return strip;
    }

    private static void HoldTabs(ScrollViewer strip, Control tabs)
    {
        IEnumerable<Control> each = tabs switch { ItemsControl items => items.GetRealizedContainers(), Panel row => row.Children, _ => [] };
        foreach (Control tab in each)
        {
            HoldTab(strip, tab);
        }
    }

    /// <summary>A tab held to the strip's sight, its margin in it; one down a strip that scrolls only up and down is as wide
    /// as the strip already.</summary>
    private static void HoldTab(ScrollViewer strip, Control tab)
    {
        double sight = strip.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled || strip.Bounds.Width <= 0 ? double.PositiveInfinity : strip.Bounds.Width;
        tab.MaxWidth = Math.Max(0, sight - tab.Margin.Left - tab.Margin.Right);
    }

    private static void Turned(ScrollViewer strip, PointerWheelEventArgs e)
    {
        double room = strip.Extent.Width - strip.Viewport.Width;
        if (strip.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled || room <= 0)
        {
            return;
        }
        double turn = Math.Abs(e.Delta.X) > Math.Abs(e.Delta.Y) ? e.Delta.X : e.Delta.Y;
        strip.Offset = strip.Offset.WithX(Math.Clamp(strip.Offset.X - turn * WheelStep, 0, room));
        e.Handled = true;
    }
}
