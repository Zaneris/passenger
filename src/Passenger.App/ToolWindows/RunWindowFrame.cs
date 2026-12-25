using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Passenger.Core;

namespace Passenger.App.ToolWindows;

/// <summary>A window on the frame (<see cref="RunWindowFrame"/>), whose toolbar the main window greys as its actions are.</summary>
public interface IRunWindow
{
    /// <summary>The toolbar's buttons, each with the action it asks for.</summary>
    IReadOnlyList<(Button Button, string Action)> ToolbarActions { get; }

    /// <summary>What the actions act on changed: another row chosen, or the rows read again.</summary>
    event EventHandler? ActionsChanged;
}

/// <summary>The frame the windows that list a run's services (Containers, Aspire) are built on, one layout in both: their
/// toolbar of action buttons along the top (<see cref="ToolBars.Top"/>), the rows with their empty words over them, and
/// beside them (<see cref="PaneSplit"/>) the chosen row's tabs, those of <see cref="RunWindows.Tabs"/> the window has in
/// their order, each an action that Find Action reaches and a click runs, over the page the window shows; the tabs give
/// way where the pane is too narrow for them, those with no room behind Hidden Tabs (<see cref="ToolTabs.Row"/>).</summary>
public static class RunWindowFrame
{
    /// <summary>Builds the frame into <paramref name="window"/>: <paramref name="toolbar"/> along its top, <paramref name="rows"/>
    /// beside the tabs over <paramref name="page"/>, each tab named <c>{named}{Tab}Tab</c> and asking for its action
    /// (<paramref name="actionOf"/>) through <paramref name="request"/>. The tabs, keyed by their names.</summary>
    public static ToolTabs.Strip<string> Build(DockPanel window, Control toolbar, Control rows, Control page, IEnumerable<string> tabs,
        Func<string, string> actionOf, string named, Action<string> request)
    {
        window.Children.Add(ToolBars.Top(toolbar));
        ToolTabs.Strip<string> strip = new() { Margin = new Thickness(Gaps.Normal, 0) };
        HashSet<string> has = [.. tabs];
        foreach (string name in RunWindows.Tabs.Where(has.Contains))
        {
            ToggleButton tab = strip.Add(name, RunWindows.TitleOf(name), name: $"{named}{name.Replace(" ", string.Empty, StringComparison.Ordinal)}Tab");
            ActionButtons.Mark(tab, actionOf(name));
        }
        strip.Chosen += (_, name) => request(actionOf(name));
        Border tabBar = ToolBars.Top(strip);
        // A row's lone tab (an image's Details) shows no strip, and no empty bar in its place.
        tabBar.Bind(Visual.IsVisibleProperty, strip.GetObservable(Visual.IsVisibleProperty));
        DockPanel right = new() { Children = { tabBar, page } };
        window.Children.Add(new PaneSplit(rows, right, "2*,1,3*"));
        return strip;
    }

    /// <summary>The toolbar's row of buttons, each running one of the window's actions (<see cref="ToolButtons"/>), with what
    /// else the bar holds before them.</summary>
    public static ToolFlow Tools(params Control[] before)
    {
        ToolFlow tools = new() { Margin = new Thickness(Gaps.Small, Gaps.Hair) };
        tools.Children.AddRange(before);
        return tools;
    }
}
