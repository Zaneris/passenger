using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The places, from the navigation history (<see cref="Navigation.Navigator"/>): Last and Next Edit Location
/// step through where the files were edited, Recent Locations lists the places left and edited with their lines of
/// code, and Recently Changed Files (Recent Files with Show edited only) the files edited.</summary>
public partial class MainWindow
{
    /// <summary>The places' actions, each declared on a line of its own as every action is: Last and Next Edit Location
    /// step as Back and Forward do through the history, alike only in shape, so kept apart.</summary>
    private void AddPlaces()
    {
        Add(A.LastEditLocation, ActionTitles.LastEditLocation, ActionGroups.Navigate, _ => navigator.StepEdits(-1), _ => navigator.WhyNotStepEdits(-1), ("Navigate", 3, 6));
        Add(A.NextEditLocation, ActionTitles.NextEditLocation, ActionGroups.Navigate, _ => navigator.StepEdits(1), _ => navigator.WhyNotStepEdits(1), ("Navigate", 3, 7));
        Add(A.RecentChangedFiles, ActionTitles.RecentChangedFiles, ActionGroups.Ide, _ => ShowRecentFiles(editedOnly: true), menu: ("View", 2, 1));
        Add(A.RecentLocations, ActionTitles.RecentLocations, ActionGroups.Ide, _ => ShowRecentLocations(), menu: ("View", 2, 2));
    }

    /// <summary>Recent Locations (<see cref="Navigation.Navigator.ShowRecentLocations"/>).</summary>
    public Navigation.RecentLocationsPopup ShowRecentLocations() => navigator.ShowRecentLocations();
}
