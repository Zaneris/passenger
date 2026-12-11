using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A workspace dialog's list at its left, beside what it shows of the item chosen (Settings' pages, Run
/// Configurations' configurations): what stands over the list, the list under it, and a hairline after them in the
/// divider's colour, as wide as asked, docked at the dialog's left.</summary>
public static class DialogSide
{
    public static Border Of(Control top, Control list, double width)
    {
        DockPanel column = new() { Width = width };
        DockPanel.SetDock(top, Dock.Top);
        column.Children.Add(top);
        column.Children.Add(list);
        Border side = new() { BorderThickness = Hairlines.After, Child = column };
        side.Bind(Border.BorderBrushProperty, side.GetResourceObservable(TokenKeys.Divider));
        DockPanel.SetDock(side, Dock.Left);
        return side;
    }
}
