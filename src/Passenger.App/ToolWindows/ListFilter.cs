using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Passenger.App.ToolWindows;

/// <summary>A tool window's filter over the list it narrows, one piece in every tool window: its field a
/// <see cref="SearchBox.Finding"/> held to <see cref="SearchBox.InBar"/> in the window's bar (<see cref="ToolBars.Filter"/>
/// where it stands alone, <see cref="ToolBars.Flow"/> among other parts). Down gives the list the keys on its chosen row,
/// else the first it offers; Enter does that and then the list's action, or <see cref="ListActs.FilterEnter"/> where
/// accepting a search should open the source instead of sending a request. Escape empties
/// it and gives the list back its keys (on its chosen row, else its first), and with nothing in it is the window's, back to
/// the editor. Words typed on the list go on in the filter, which takes the keys. Where the filter leaves no row, the list's
/// empty state says nothing fits.</summary>
public static class ListFilter
{
    /// <summary>How near a name comes to a filter's words, the nearest first: the name itself, one beginning with them, any other.</summary>
    public static int Rank(string name, string typed) => name.Equals(typed, StringComparison.OrdinalIgnoreCase) ? 0 : name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 1 : 2;

    /// <summary>Gives <paramref name="filter"/> its keys over <paramref name="list"/>: <paramref name="first"/> the row the
    /// keys go to where none is chosen (else the first row), <paramref name="landing"/>, where the list follows the filter
    /// later than its text, runs what comes next once it has (at once where it already has).</summary>
    public static void Over(TextBox filter, ListBox list, Func<object?>? first = null, Action<Action>? landing = null) =>
        Over(filter, [list], () => list, first, landing);

    /// <summary>As <see cref="Over(TextBox, ListBox, Func{object?}?, Action{Action}?)"/>, for a filter over whichever of
    /// <paramref name="lists"/> <paramref name="shown"/> says it narrows now, while <paramref name="narrows"/> says it does any.</summary>
    public static void Over(TextBox filter, IReadOnlyList<ListBox> lists, Func<ListBox> shown, Func<object?>? first = null, Action<Action>? landing = null, Func<bool>? narrows = null)
    {
        filter.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.None || narrows?.Invoke() == false)
            {
                return;
            }
            switch (e.Key)
            {
                case Key.Down or Key.Enter:
                    Narrowed(shown(), e, e.Key == Key.Enter);
                    break;
                case Key.Escape when filter.Text is { Length: > 0 }:
                    Emptied(filter, e, () => ListKeys.Hold(shown(), chooseFirst: true));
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
                if (ReferenceEquals(e.Source, list) || (e.Source is Control row && ItemsControl.ItemsControlFromItemContainer(row) == list))
                {
                    GoesOnIn(filter, e);
                }
            }, RoutingStrategies.Tunnel);
        }
    }

    /// <summary>Gives <paramref name="filter"/> its keys over a grid of a tool window's rows (<see cref="Tables.CellGrid.Under"/>),
    /// as over a list: Down gives the grid the keys on its chosen row, else its first; Enter does that and acts on the row;
    /// Escape empties the filter and gives the grid back its keys; words typed on the grid go on in the filter.</summary>
    public static void Over(TextBox filter, Tables.CellGrid grid) => Over(filter, [grid], () => grid);

    /// <summary>As <see cref="Over(TextBox, Tables.CellGrid)"/>, for a filter over whichever of <paramref name="grids"/>
    /// <paramref name="shown"/> says it narrows now; <paramref name="landing"/>, where its rows follow the filter later than
    /// its text, runs what comes next once they have (at once where they already have); while <paramref name="narrows"/> says it
    /// narrows any.</summary>
    public static void Over(TextBox filter, IReadOnlyList<Tables.CellGrid> grids, Func<Tables.CellGrid> shown, Action<Action>? landing = null, Func<bool>? narrows = null)
    {
        filter.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.None || narrows?.Invoke() == false)
            {
                return;
            }
            switch (e.Key)
            {
                case Key.Down or Key.Enter when landing is not null || shown().Table is { RowCount: > 0 }:
                    e.Handled = true;
                    bool acts = e.Key == Key.Enter;
                    // The rows the filter names may be yet to come: the keys go to them once they have.
                    (landing ?? (then => then()))(() =>
                    {
                        Tables.CellGrid grid = shown();
                        if (grid.Table is { RowCount: > 0 })
                        {
                            grid.HoldKeys();
                            if (acts)
                            {
                                grid.ActOnChosen();
                            }
                        }
                    });
                    break;
                case Key.Escape when filter.Text is { Length: > 0 }:
                    Emptied(filter, e, () => shown().HoldKeys());
                    break;
            }
        }, RoutingStrategies.Tunnel);
        foreach (Tables.CellGrid grid in grids)
        {
            grid.AddHandler(InputElement.TextInputEvent, (_, e) => GoesOnIn(filter, e), RoutingStrategies.Tunnel);
        }
    }

    /// <summary>Gives a pane's own field its keys, one that stands in no window's bar (a query console's), over the grid or the list it
    /// narrows: <paramref name="grid"/> while <paramref name="narrowsGrid"/> says so, its rows following as <paramref name="landing"/>
    /// says, else <paramref name="list"/> while <paramref name="narrowsList"/> does.</summary>
    public static void Into(TextBox filter, Tables.CellGrid grid, Func<bool> narrowsGrid, Action<Action> landing, ListBox list, Func<bool> narrowsList)
    {
        Over(filter, [grid], () => grid, landing, narrowsGrid);
        Over(filter, [list], () => list, narrows: narrowsList);
    }

    /// <summary>Gives a pane's own field its keys over rows of controls, no list's (a package's projects): Down gives the first of
    /// <paramref name="rows"/> that takes the keys them.</summary>
    public static void Into(TextBox filter, Func<IEnumerable<Control>> rows) => filter.AddHandler(InputElement.KeyDownEvent, (_, e) =>
    {
        if (e is { Key: Key.Down, KeyModifiers: KeyModifiers.None }
            && rows().SelectMany(row => row.GetSelfAndVisualDescendants()).OfType<Control>().FirstOrDefault(c => c is { Focusable: true, IsEffectivelyVisible: true, IsEffectivelyEnabled: true }) is { } first)
        {
            first.Focus(NavigationMethod.Directional);
            e.Handled = true;
        }
    }, RoutingStrategies.Tunnel);

    /// <summary>Escape's emptied filter, the keys handed to its rows (<paramref name="hold"/>) once they have followed it,
    /// which they hear a moment after: on their chosen row, else their first.</summary>
    private static void Emptied(TextBox filter, KeyEventArgs e, Action hold)
    {
        e.Handled = true;
        filter.Text = string.Empty;
        UiThread.Post(() =>
        {
            if (filter.IsKeyboardFocusWithin)
            {
                hold();
            }
        });
    }

    /// <summary>Words typed on the rows go on in the filter, which takes the keys: words, not a Space that chooses a row,
    /// while the filter is there to take them.</summary>
    private static void GoesOnIn(TextBox filter, TextInputEventArgs e)
    {
        if (e.Text is { Length: > 0 } text && !char.IsWhiteSpace(text[0]) && !text.Any(char.IsControl) && filter.IsEffectivelyVisible && filter.IsEffectivelyEnabled)
        {
            filter.Focus();
            filter.Text = (filter.Text ?? string.Empty) + e.Text;
            filter.CaretIndex = filter.Text.Length;
            e.Handled = true;
        }
    }

    /// <summary>The list's chosen row, else <paramref name="first"/>'s, else its first, given the keys; and with
    /// <paramref name="acts"/>, its action for Enter from the filter run on it.</summary>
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
            ListKeys.EnterFromFilter(list);
        }
    }
}
