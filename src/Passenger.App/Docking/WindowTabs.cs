using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>A tool window's tab, made one way at its place's foot among titled tabs (<see cref="ToolPane"/>) and along an edge
/// (<see cref="EdgeTabs"/>): its icon and its title as the window names itself now, the title run down a side where the
/// tab does, the chosen mark beside its ground, and a button of the title to a screen reader that Enter and Space press.
/// What a press and a drag of it do is its place's. UiRulesTests fails a window's tab made elsewhere.</summary>
internal static class WindowTabs
{
    /// <param name="down">Whether the tab runs down a side, its title turned.</param>
    /// <param name="open">What Enter and Space on the tab do.</param>
    public static Border Of(ToolWindow window, bool down, Action open)
    {
        RowIcon icon = new() { DataKey = window.Icon };
        TextBlock name = new() { Classes = { StyleClasses.TabName }, [ShownWords.TextProperty] = window.Title, VerticalAlignment = VerticalAlignment.Center };
        Control content = down
            ? new StackPanel { Spacing = Gaps.Small, HorizontalAlignment = HorizontalAlignment.Center, Children = { icon, new LayoutTransformControl { LayoutTransform = new RotateTransform(90), Child = name } } }
            : new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Small, VerticalAlignment = VerticalAlignment.Center, Children = { icon, name } };
        Border tab = new() { Classes = { StyleClasses.Tab }, Tag = window.Id, Focusable = true, [PressedKeys.LeavesKeysProperty] = true, [ShownWords.NameProperty] = window.Title };
        ChosenMark.Hold(tab, content);
        AutomationProperties.SetControlTypeOverride(tab, AutomationControlType.Button);
        tab.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space && e.KeyModifiers == KeyModifiers.None)
            {
                open();
                e.Handled = true;
            }
        };
        // Tool windows live as long as the dock, as their tabs do.
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ToolWindow.Title))
            {
                ShownWords.Set(name, TextBlock.TextProperty, window.Title);
                ShownWords.Set(tab, AutomationProperties.NameProperty, window.Title);
            }
        };
        return tab;
    }

    /// <summary>The window's tab a press or a right click landed in, its window's id its tag; null outside every one.</summary>
    public static Border? TabAt(object? source) =>
        source is Visual visual ? visual.GetVisualAncestors().Prepend(visual).OfType<Border>().FirstOrDefault(b => b.Classes.Contains(StyleClasses.Tab) && b.Tag is string) : null;
}
