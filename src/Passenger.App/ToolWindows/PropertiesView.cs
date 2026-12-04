using Avalonia.Controls;
using Passenger.Core;

namespace Passenger.App.ToolWindows;

/// <summary>The Properties window: the properties of what is chosen in the design the person works in (a form's component,
/// the XAML element at the caret, a Godot scene's node) or in a running app's Live Visual Tree, each one's own list shown
/// in it as that one takes it
/// (<see cref="Show"/>) and let go of as it leaves (<see cref="LetGo"/>); with none, what would show here.</summary>
public sealed class PropertiesView : Panel
{
    private readonly ContentControl shown = new();
    private readonly EmptyState placeholder = new(ToolWindowWords.PropertiesShowHere);

    public PropertiesView()
    {
        Children.Add(shown);
        Children.Add(placeholder);
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Panel));
        Show(null);
    }

    /// <summary>The list shown, or null.</summary>
    public Control? Shown => shown.Content as Control;

    /// <summary>What the window says in place of a list; null while one shows.</summary>
    public string? Said => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>Shows a design's list of properties, or none.</summary>
    public void Show(Control? list)
    {
        shown.Content = list;
        shown.IsVisible = list is not null;
        placeholder.IsVisible = list is null;
    }

    /// <summary>A design's list let go of as what it lists is no longer the person's: none shows where it showed.</summary>
    public void LetGo(Control list)
    {
        if (Shown == list)
        {
            Show(null);
        }
    }
}
