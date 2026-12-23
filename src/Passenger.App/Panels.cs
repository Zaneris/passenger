using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Passenger.App;

/// <summary>The window's panels, a tool window's place and an editor group each: where the theme gives room between them
/// (Passenger.PanelGap) each stands apart, the frame showing in that room and round them, with a line round it
/// (Passenger.PanelEdge) that its tabs hang from or stand on, the open one joined to it; without, as in Passenger's own theme,
/// two meet at a line's breadth and their grounds alone tell them apart.</summary>
public static class Panels
{
    /// <summary>The room between two panels, 0 where they meet: the theme's, which each window gives all it holds
    /// (Shell.axaml).</summary>
    public static readonly AttachedProperty<double> GapProperty = AvaloniaProperty.RegisterAttached<Control, double>("Gap", typeof(Panels), inherits: true);

    public static double GetGap(Control held) => held.GetValue(GapProperty);

    public static void SetGap(Control holder, double value) => holder.SetValue(GapProperty, value);

    /// <summary>The breadth of what stands between two panels: the theme's room, or a divider's line.</summary>
    public static double Between(Control held) => GetGap(held) is > 0 and double gap ? gap : Hairlines.Width;

    /// <summary>A grid of two panels keeps the breadth between them, given to <paramref name="hold"/> now and as the theme
    /// changes it, on the frame's ground where that shows.</summary>
    public static void Hold(Grid split, Action<double> hold)
    {
        void Follow()
        {
            split.Classes.Set(StyleClasses.Apart, GetGap(split) > 0);
            hold(Between(split));
        }
        Follow();
        split.PropertyChanged += (_, e) =>
        {
            if (e.Property == GapProperty)
            {
                Follow();
            }
        };
    }

    /// <summary>The line round a panel's page, laid over its outermost pixels so that it moves nothing and takes no
    /// pointer.</summary>
    public static Border Edge() => new() { Classes = { StyleClasses.PanelEdge }, BorderThickness = Hairlines.Round, IsHitTestVisible = false };

    /// <summary>The length of a panel's line its tabs stand on or hang from, in their strip behind them, so the open one
    /// covers its own.</summary>
    public static Border Line(VerticalAlignment side) => new() { Classes = { StyleClasses.PanelLine }, VerticalAlignment = side, IsHitTestVisible = false };
}
