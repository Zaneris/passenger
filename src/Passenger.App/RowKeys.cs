using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>Left and Right along a row of buttons, the one way a dialog's footer and the toolbar's row have them: the keys go
/// to the next button as they stand on screen, a greyed one passed over, round from one end to the other as the menu bar's
/// titles go; as by an arrow, its ring showing, pressing nothing. Up and Down too where the row stands one under another.
/// Only from a button of the row, so a field, list or drop-down keeps its arrows.</summary>
public static class RowKeys
{
    /// <summary>Takes the keys along <paramref name="buttons"/>, a row's in their order, as a key pressed in it asks.</summary>
    public static void Step(Control row, IEnumerable<Button> buttons, KeyEventArgs e, bool stacked = false)
    {
        int step = e.KeyModifiers != KeyModifiers.None ? 0 : e.Key switch
        {
            Key.Left => -1,
            Key.Right => 1,
            Key.Up when stacked => -1,
            Key.Down when stacked => 1,
            _ => 0,
        };
        if (step == 0 || e.Source is not Button from)
        {
            return;
        }
        // A row read right to left stands mirrored, its first button at the right.
        if (e.Key is Key.Left or Key.Right && row.FlowDirection == FlowDirection.RightToLeft)
        {
            step = -step;
        }
        Button[] stops = [.. buttons.Where(b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Focusable && KeyboardNavigation.GetIsTabStop(b))];
        int at = Array.IndexOf(stops, from);
        if (at >= 0 && stops.Length > 1 && stops[(at + step + stops.Length) % stops.Length].Focus(NavigationMethod.Directional))
        {
            e.Handled = true;
        }
    }
}
