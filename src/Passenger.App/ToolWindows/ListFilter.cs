using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Passenger.App.ToolWindows;

/// <summary>A tool window's filter over the list it narrows, one piece in every tool window: its field a
/// <see cref="SearchBox.Finding"/> held to <see cref="SearchBox.InBar"/> in the window's bar (<see cref="ToolBars.Filter"/>
/// where it stands alone, <see cref="ToolBars.Flow"/> among other parts). Down gives the list the keys on its chosen row,
/// else the first it offers; Enter does that and then what the list's Enter does (<see cref="ListKeys.Act"/>); Escape empties
/// it and gives the list back its keys (on its chosen row, else its first), and with nothing in it is the window's, back to
/// the editor. Words typed on the list go on in the filter, which takes the keys. Where the filter leaves no row, the list's
/// empty state says nothing fits.</summary>
public static class ListFilter
{
    /// <summary>Gives <paramref name="filter"/> its keys over <paramref name="list"/>: <paramref name="first"/> the row the
    /// keys go to where none is chosen (else the first row), <paramref name="landing"/>, where the list follows the filter
    /// later than its text, runs what comes next once it has (at once where it already has).</summary>
    public static void Over(TextBox filter, ListBox list, Func<object?>? first = null, Action<Action>? landing = null) =>
        Over(filter, [list], () => list, first, landing);

    /// <summary>As <see cref="Over(TextBox, ListBox, Func{object?}?, Action{Action}?)"/>, for a filter over whichever of
    /// <paramref name="lists"/> <paramref name="shown"/> says it narrows now.</summary>
    public static void Over(TextBox filter, IReadOnlyList<ListBox> lists, Func<ListBox> shown, Func<object?>? first = null, Action<Action>? landing = null)
    {
        filter.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.None)
            {
                return;
            }
            switch (e.Key)
            {
                case Key.Down or Key.Enter:
                    Narrowed(shown(), e, e.Key == Key.Enter);
                    break;
                case Key.Escape when filter.Text is { Length: > 0 }:
                    e.Handled = true;
                    filter.Text = string.Empty;
                    // Once the list has followed the emptied filter, which it hears a moment after: on its chosen row, else its first.
                    UiThread.Post(() =>
                    {
                        if (filter.IsKeyboardFocusWithin)
                        {
                            ListKeys.Hold(shown(), chooseFirst: true);
                        }
                    });
                    break;
            }
        }, RoutingStrategies.Tunnel);

        void Narrowed(ListBox list, KeyEventArgs e, bool acts)
        {
            if (landing is null && list.ItemCount == 0)
            {
                return;
            }
            e.Handled = true;
            if (landing is null)
            {
                Take(list, first, acts);
                return;
            }
            // The rows the filter names may be yet to come: the keys go to them once they have.
            landing(() => Take(shown(), first, acts));
        }

        foreach (ListBox list in lists)
        {
            list.AddHandler(InputElement.TextInputEvent, (_, e) =>
            {
                if (Typed(list, filter, e))
                {
                    filter.Focus();
                    filter.Text = (filter.Text ?? string.Empty) + e.Text;
                    filter.CaretIndex = filter.Text.Length;
                    e.Handled = true;
                }
            }, RoutingStrategies.Tunnel);
        }
    }

    /// <summary>Gives <paramref name="filter"/> its keys over a grid of a tool window's rows (<see cref="Tables.CellGrid.Under"/>),
    /// as over a list: Down gives the grid the keys on its chosen row, else its first; Enter does that and acts on the row;
    /// Escape empties the filter and gives the grid back its keys; words typed on the grid go on in the filter.</summary>
    public static void Over(TextBox filter, Tables.CellGrid grid)
    {
        filter.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.None)
            {
                return;
            }
            switch (e.Key)
            {
                case Key.Down or Key.Enter when grid.Table is { RowCount: > 0 }:
                    e.Handled = true;
                    grid.HoldKeys();
                    if (e.Key == Key.Enter)
                    {
                        grid.ActOnChosen();
                    }
                    break;
                case Key.Escape when filter.Text is { Length: > 0 }:
                    e.Handled = true;
                    filter.Text = string.Empty;
                    // Once the grid has followed the emptied filter, which it hears a moment after.
                    UiThread.Post(() =>
                    {
                        if (filter.IsKeyboardFocusWithin)
                        {
                            grid.HoldKeys();
                        }
                    });
                    break;
            }
        }, RoutingStrategies.Tunnel);
        grid.AddHandler(InputElement.TextInputEvent, (_, e) =>
        {
            if (e.Text is { Length: > 0 } text && !char.IsWhiteSpace(text[0]) && !text.Any(char.IsControl) && filter.IsEffectivelyVisible && filter.IsEffectivelyEnabled)
            {
                filter.Focus();
                filter.Text = (filter.Text ?? string.Empty) + e.Text;
                filter.CaretIndex = filter.Text.Length;
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>Whether text typed on the list is the filter's: words, not a Space that chooses a row, typed on the list or
    /// a row of it rather than a field of a row's own, while the filter is there to take them.</summary>
    private static bool Typed(ListBox list, TextBox filter, TextInputEventArgs e) =>
        e.Text is { Length: > 0 } text && !char.IsWhiteSpace(text[0]) && !text.Any(char.IsControl)
        && (ReferenceEquals(e.Source, list) || (e.Source is Control row && ItemsControl.ItemsControlFromItemContainer(row) == list))
        && filter.IsEffectivelyVisible && filter.IsEffectivelyEnabled;

    /// <summary>The list's chosen row, else <paramref name="first"/>'s, else its first, given the keys; and with
    /// <paramref name="acts"/>, what the list's Enter does done on it.</summary>
    private static void Take(ListBox list, Func<object?>? first, bool acts)
    {
        if (list.ItemCount == 0)
        {
            return;
        }
        if (list.SelectedItem is null && first?.Invoke() is { } row)
        {
            list.SelectedItem = row;
        }
        ListKeys.Hold(list, chooseFirst: true);
        if (acts)
        {
            ListKeys.Enter(list);
        }
    }
}
