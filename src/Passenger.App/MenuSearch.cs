using Avalonia.Controls;
using Avalonia.Input;

namespace Passenger.App;

/// <summary>A menu's search, for one listing many named things (the branch menu's branches): letters typed while it has
/// the keys narrow it to the items its listing makes of them, which say at their top what was found
/// (<see cref="DropDownSearch.Said"/>), the first that runs taking the keys (<see cref="LettersTyped"/>).</summary>
public static class MenuSearch
{
    /// <summary>Lists <paramref name="menu"/>'s items as <paramref name="listed"/> makes them of what is typed, nothing typed
    /// to begin with.</summary>
    public static void Attach(ContextMenu menu, Func<string, IReadOnlyList<Control>> listed)
    {
        Show(string.Empty, given: false);
        _ = new LettersTyped(menu, typed => Show(typed, given: true));

        // Listed again, the items that had the keys are gone: the first left takes them, as the menu opened takes none.
        void Show(string typed, bool given)
        {
            menu.Items.Clear();
            foreach (Control item in listed(typed))
            {
                menu.Items.Add(item);
            }
            if (given && menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.IsEnabled) is { } first)
            {
                first.Focus(NavigationMethod.Directional);
            }
        }
    }
}
