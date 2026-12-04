using Avalonia.Controls;
using Passenger.App.ToolWindows;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The Properties window, beside every design (<see cref="PropertiesView"/>): a form's chosen component's, the XAML
/// element at the caret's, a Godot scene's node's, a running app's element chosen in the Live Visual Tree. It is a window of its own, not a part of Structure's, so it stands as
/// tall as its place beside the design whatever else is open, and opens with the design rather than with the outline; a
/// design shows its list there as it is chosen and, the first time one does, shows the window beside it (<see cref="Docking.DockHost.Offer"/>).</summary>
public partial class MainWindow
{
    private void AddPropertiesWindow()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.Properties, ToolWindowTitles.Properties, IconKeys.Properties, () => new PropertiesView(), Docking.ToolAnchor.RightBottom)
        {
            Serves = ToolWindowServes.Designs,
            Action = A.ShowProperties,
        });
        Editors.ActiveChanged += (_, _) => FollowSceneProperties();
    }

    /// <summary>The Properties window's view, built as it is first shown or asked for.</summary>
    public PropertiesView PropertiesWindow => (PropertiesView)Dock[ToolWindowIds.Properties].Content;

    /// <summary>A design's list of properties shown in the Properties window, which shows itself beside the design the first
    /// time one is; a list the person only looks at (<paramref name="offer"/> false: a bare preview's) waits for the window to
    /// be shown.</summary>
    private void ShowProperties(Control list, bool offer = true)
    {
        PropertiesWindow.Show(list);
        if (offer)
        {
            Dock.Offer(ToolWindowIds.Properties);
        }
    }

    /// <summary>A design's list of properties let go of where the Properties window shows it.</summary>
    private void LetGoOfProperties(Control? list)
    {
        if (list is not null && Dock[ToolWindowIds.Properties].IsBuilt)
        {
            PropertiesWindow.LetGo(list);
        }
    }
}
