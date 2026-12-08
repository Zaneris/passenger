using Avalonia.Controls;
using Passenger.App.ToolWindows;

namespace Passenger.App.Vcs;

/// <summary>Group By over a list of changed files (the Commit window's, a revision's files'), one button in every such
/// list's bar: a click opens its menu under it, Directory, ticked while the files are listed under their folders, which
/// asks for the Group by Directory action.</summary>
public sealed class GroupByButton
{
    private readonly Func<bool> grouped;
    private readonly Action<string> request;

    /// <param name="grouped">Whether the files are listed under their folders, read as the menu opens.</param>
    /// <param name="request">Asks for an IDE action by its id.</param>
    public GroupByButton(Func<bool> grouped, Action<string> request)
    {
        this.grouped = grouped;
        this.request = request;
        Button = ToolButtons.Of(IconKeys.GroupBy, ToolWindowWords.GroupBy, Open);
    }

    /// <summary>The button, for its owner's bar.</summary>
    public Button Button { get; }

    /// <summary>The menu while it is open, for a test to choose in.</summary>
    public ContextMenu? OpenMenu { get; private set; }

    private void Open()
    {
        OpenMenu?.Close();
        ContextMenu menu = new()
        {
            ItemsSource = (Control[])[ListMenus.Toggle(ToolWindowWords.ByDirectory, grouped(), _ => request(AppActions.GroupByDirectory), action: AppActions.GroupByDirectory)],
            Placement = PlacementMode.BottomEdgeAlignedLeft,
        };
        OpenMenu = menu;
        menu.Closed += (_, _) => OpenMenu = OpenMenu == menu ? null : OpenMenu;
        menu.Open(Button);
    }
}
