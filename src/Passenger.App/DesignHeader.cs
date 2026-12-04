using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The bar over a design (a form's, the XAML preview's): its title, what its designer is doing, its own choosers
/// beside them, and the buttons of the windows it works with (the Toolbox, Properties). What the designer says is said once:
/// here while the drawing shows, else in the drawing's place alone (<see cref="Say"/>).</summary>
public sealed class DesignHeader
{
    private readonly TextBlock status = new() { Classes = { StyleClasses.Muted, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <param name="windows">The actions showing the windows the design works with: <see cref="AppActions.ShowToolbox"/>,
    /// <see cref="AppActions.ShowProperties"/>.</param>
    /// <param name="request">Asks for one of them.</param>
    /// <param name="choosers">What follows the title, ahead of the status (a preview's size).</param>
    public DesignHeader(Words title, IEnumerable<string> windows, Action<string> request, params Control[] choosers)
    {
        StackPanel buttons = new() { [DockPanel.DockProperty] = Dock.Right, Orientation = Orientation.Horizontal };
        foreach (string action in windows)
        {
            buttons.Children.Add(action switch
            {
                AppActions.ShowToolbox => ToolButtons.Of(action, IconKeys.FormsApp, ToolWindowTitles.Toolbox, request),
                AppActions.ShowProperties => ToolButtons.Of(action, IconKeys.Properties, ToolWindowTitles.Properties, request),
                _ => throw new ArgumentException($"No window of a design's is shown by {action}", nameof(windows)),
            });
        }
        DockPanel row = new() { Margin = new Thickness(ListRow.TextStart, 0) };
        row.Children.Add(buttons);
        row.Children.Add(new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Normal, 0) });
        foreach (Control chooser in choosers)
        {
            DockPanel.SetDock(chooser, Dock.Right);
            row.Children.Add(chooser);
        }
        row.Children.Add(status);
        Bar = ToolWindows.ToolBars.OverEditor(row);
    }

    /// <summary>The bar, docked over the design.</summary>
    public Border Bar { get; }

    /// <summary>What the bar says the designer is doing; null while it says nothing.</summary>
    public string? Said => status.Text is { Length: > 0 } said ? said : null;

    /// <summary>What the designer is doing, said here only over a drawing (<paramref name="drawn"/>): without one, the
    /// drawing's place says it alone.</summary>
    public void Say(Words? said, bool drawn) => ShownWords.Set(status, TextBlock.TextProperty, drawn ? said : null);
}
