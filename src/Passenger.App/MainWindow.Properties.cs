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
            Purpose = ToolWindowPurposes.Properties,
            Serves = ToolWindowServes.Designs,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithFiles,
            Action = A.ShowProperties,
        });
        Docking.ToolWindow shown = Dock[ToolWindowIds.Properties];
        shown.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Docking.ToolWindow.IsShown) && shown.IsShown)
            {
                PropertiesSeen();
            }
        };
        Editors.ActiveChanged += (_, _) => FollowSceneProperties();
        Editors.Closed += (_, document) =>
        {
            listedFor.Remove(document);
            LeaveProperties();
        };
    }

    /// <summary>The Properties window's view, built as it is first shown or asked for.</summary>
    public PropertiesView PropertiesWindow => (PropertiesView)Dock[ToolWindowIds.Properties].Content;

    /// <summary>A design's list of properties shown in the Properties window, which shows itself beside the design the first
    /// time one is; a list the person only looks at (<paramref name="offer"/> false: a bare preview's) waits for the window to
    /// be shown. One of a program <paramref name="running"/> is no open file's.</summary>
    private void ShowProperties(Control list, bool offer = true, bool running = false)
    {
        PropertiesWindow.Show(list);
        if (offer)
        {
            if (!running && Editors.Active is { } shown)
            {
                listedFor.Add(shown);
            }
            Dock.Offer(ToolWindowIds.Properties);
        }
    }

    /// <summary>A design's list of properties let go of where the Properties window shows it.</summary>
    private void LetGoOfProperties(Control? list)
    {
        if (list is not null && Dock[ToolWindowIds.Properties].IsBuilt)
        {
            PropertiesWindow.LetGo(list);
            LeaveProperties();
        }
    }

    /// <summary>The open files whose design the Properties window came for: it stays while one is open, however the person goes
    /// between a form and its code.</summary>
    private readonly HashSet<Workspace.OpenDocument> listedFor = [];

    /// <summary>The Properties window goes back where it came by itself, nothing listed in it and no design open any more.</summary>
    private void LeaveProperties()
    {
        if (listedFor.Count == 0 && Dock[ToolWindowIds.Properties] is { IsBuilt: true } && PropertiesWindow.Shown is null)
        {
            Dock.Go(ToolWindowIds.Properties);
        }
    }
}
