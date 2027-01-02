using Avalonia.Controls;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A menu's item for one value among several (a branch, a run configuration, an encoding, a line separator, a
/// target framework): the current value checked and still enabled, never greyed, so it reads as the one in force;
/// choosing it again changes nothing. Shell.axaml draws the check as a ✓.</summary>
public static class MenuChoice
{
    public static MenuItem Of(object header, bool current, Action choose)
    {
        // A control of its own is shown as it is, words (a name as verbatim words) through ShownWords.
        MenuItem item = header is Control shown
            ? new() { ToggleType = MenuItemToggleType.Radio, IsChecked = current, Header = shown }
            : new() { ToggleType = MenuItemToggleType.Radio, IsChecked = current, [ShownWords.HeaderProperty] = header as Words ?? Words.Verbatim(header.ToString() ?? string.Empty) };
        item.Click += (_, _) =>
        {
            if (!current)
            {
                choose();
            }
        };
        return item;
    }

    /// <summary>One whose own menu holds what can be done with it (a branch in the branch widget), so choosing it opens
    /// that menu and nothing is done until one of its items is chosen, made as it first opens
    /// (<see cref="ToolWindows.ListMenus.MadeOnOpen"/>). Where given, <paramref name="detail"/> follows its name muted (a
    /// local branch's upstream), giving way first where the menu is narrow; a screen reader names it by its name alone.</summary>
    public static MenuItem Holding(Words name, bool current, Func<IReadOnlyList<Control>> items, Words? detail = null)
    {
        MenuItem item = new() { ToggleType = MenuItemToggleType.Radio, IsChecked = current };
        if (detail is null)
        {
            ShownWords.Set(item, MenuItem.HeaderProperty, name);
        }
        else
        {
            Detailed(item, name, detail);
        }
        return ToolWindows.ListMenus.MadeOnOpen(item, items);
    }

    /// <summary>An item's name followed by <paramref name="detail"/> muted, giving way first where the menu is narrow; for
    /// one <paramref name="gone"/> (a recent one gone from disk) the name muted and giving way, the detail saying so kept
    /// whole; for one <paramref name="refused"/>, the detail why, the name muted too. A screen reader names it by its name alone and hears the detail as its help.</summary>
    public static MenuItem Detailed(MenuItem item, Words name, Words detail, bool gone = false, bool refused = false)
    {
        TextBlock named = new() { [ShownWords.TextProperty] = name };
        TextBlock said = new()
        {
            [ShownWords.TextProperty] = detail,
            Classes = { StyleClasses.Caption, StyleClasses.Muted },
            Margin = new Avalonia.Thickness(Gaps.Normal, 0, 0, 0),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        named.Classes.Set(StyleClasses.Muted, gone || refused);
        if (gone)
        {
            named.TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis;
            ShrinkingRow.SetKeepsWidth(said, true);
        }
        item.Header = new ShrinkingRow { Children = { named, said } };
        ShownWords.Set(item, Avalonia.Automation.AutomationProperties.NameProperty, name);
        ShownWords.Set(item, Avalonia.Automation.AutomationProperties.HelpTextProperty, detail);
        return item;
    }

    /// <summary>The name an item is shown and heard by: its words, or the name given it where its header says more.</summary>
    public static string? NameOf(MenuItem item) => Avalonia.Automation.AutomationProperties.GetName(item) is { Length: > 0 } name ? name : item.Header as string;
}
