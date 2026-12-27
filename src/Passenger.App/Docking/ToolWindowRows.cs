using Avalonia.Controls;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Docking;

/// <summary>A tool window as a list of them has it: whether it is on the bar (its stripe, or its place's tabs), which its tick
/// says, and what choosing it does.</summary>
public sealed record ToolWindowRow(ToolWindow Window, bool OnBar, Action Choose);

/// <summary>The one maker of every list of the tool windows: More Tool Windows (the ⋮ on the bar or in a row of tabs), View |
/// Tool Windows, and a right click on the bar or beside the tabs. Each names every window that serves the open folder, on the
/// bar or off it, by name, a tick saying which are on it. A row opens its window, which joins the bar and stays until it is
/// closed; a right click's rows are switches, which put it on the bar, hidden, or take it off.</summary>
public static class ToolWindowRows
{
    public static IReadOnlyList<ToolWindowRow> Of(DockHost dock, bool switches = false) =>
        [.. dock.Served.OrderBy(window => window.Title.Shown, Collation.Shown).Select(window =>
        {
            bool onBar = window.IsOnStripe;
            return new ToolWindowRow(window, onBar, switches ? () => dock.SetOnStripe(window.Id, !onBar) : () => dock.Activate(window.Id));
        })];

    /// <summary>A menu of them, each with its icon, its keys and, muted beside its name, what it is for.</summary>
    internal static ContextMenu Menu(DockHost dock, bool switches = false) => new()
    {
        ItemsSource = (Control[])[.. Of(dock, switches).Select(row => MenuChoice.Detailed(
            ListMenus.Toggle(row.Window.Title, row.OnBar, _ => row.Choose(), icon: row.Window.Icon, action: row.Window.Action), row.Window.Title, row.Window.Purpose))],
    };
}
