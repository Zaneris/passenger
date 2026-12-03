using Avalonia.Controls;
using Passenger.App.ToolWindows;

namespace Passenger.App.Tables;

/// <summary>A grid's page in an editor tab, one way for every grid there (a table's data, a console's results, a CSV's or a
/// workbook's table): its bars stacked over it, each a bar over an editor on a tool window's ground (<see cref="Bar"/>), and
/// the grid, or what holds it, under them edge to edge, never framed. UiRulesTests fails a grid of an editor tab framed or
/// under a bar of another kind.</summary>
public static class TablePage
{
    /// <summary>One of a grid's bars: its buttons, choices, tabs or words over the grid.</summary>
    public static Border Bar(Control content) => ToolBars.OverEditor(content);

    /// <summary>A grid's whole page: <paramref name="over"/> stacked at its top in order (its bars, a banner, a summary), and
    /// <paramref name="body"/> in the rest, edge to edge.</summary>
    public static DockPanel Of(Control body, params Control[] over)
    {
        DockPanel page = new();
        foreach (Control part in over)
        {
            DockPanel.SetDock(part, Dock.Top);
            page.Children.Add(part);
        }
        page.Children.Add(body);
        return page;
    }
}
