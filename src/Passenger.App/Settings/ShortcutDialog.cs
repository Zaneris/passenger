using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>A shortcut dialog's frame (Add Keyboard Shortcut, Add Mouse Shortcut): the action and where it is, the field the
/// shortcut is given in, and below it the actions the shortcut is "Already assigned to". OK closes it with the shortcut once
/// there is one (<see cref="Chosen"/>), saying "Take It from Save" where another action has it, so nothing is asked again;
/// Cancel or Escape with null.</summary>
public abstract class ShortcutDialog : IdeWindow
{
    /// <summary>The widest OK's words stand beside Cancel, an action's long name ending in an ellipsis, whole in its tip.</summary>
    private const double WidestTake = 260;

    private readonly TextBlock taking = new() { MaxWidth = WidestTake, TextTrimming = TextTrimming.CharacterEllipsis, [ShownWords.TextProperty] = SharedWords.Ok };
    private readonly StackPanel conflictsList = new() { Spacing = Gaps.Hair };
    private readonly DockPanel conflictsPanel = new() { IsVisible = false, Margin = new Thickness(0, Gaps.Tight, 0, 0) };

    protected ShortcutDialog(Words title)
    {
        ShownWords.Set(this, TitleProperty, title);
        DialogWidths.Fix(this, DialogWidths.Question);

        OkButton = DialogFooter.Default(taking);
        ToolButtons.Grey(OkButton, SettingsWords.NoShortcutGiven);
        OkButton.Click += (_, _) =>
        {
            if (Chosen is { } chosen)
            {
                Close(chosen);
            }
        };

        PathIcon warning = Banner.WarningMark();
        DockPanel.SetDock(warning, Dock.Left);
        conflictsPanel.Children.Add(warning);
        conflictsPanel.Children.Add(new StackPanel
        {
            Spacing = Gaps.Tight,
            Children = { new TextBlock { [ShownWords.TextProperty] = SettingsWords.AlreadyAssigned }, new ScrollViewer { MaxHeight = 120, Content = conflictsList } },
        });
    }

    /// <summary>Keeps the shortcut, taking it from the actions that have it, which it names; enabled once there is one.</summary>
    public Button OkButton { get; }

    /// <summary>What OK says it does.</summary>
    public string? OkSaid => taking.Text;

    /// <summary>The actions the shortcut is already assigned to, each as it is listed ("Comment in Main Menu | Code").</summary>
    public IReadOnlyList<string> Conflicts => [.. conflictsList.Children.OfType<Panel>()
        .Select(row => string.Concat(row.Children.OfType<TextBlock>().Select(t => t.Text)))];

    /// <summary>The shortcut OK closes the dialog with, or null while there is none.</summary>
    protected abstract object? Chosen { get; }

    /// <summary>Lays the dialog out: the action it is for, then the <paramref name="field"/> its shortcut is given in.</summary>
    protected void Frame(Words action, Words where, Control field) => Content = DialogFooter.Page(new StackPanel
    {
        [DialogFooter.InsetProperty] = true,
        Spacing = FormRows.Between,
        Children = { Named(action, where), field, conflictsPanel },
    }, DialogFooter.OkCancel(OkButton, () => Close(null)));

    /// <summary>The shortcut changed: OK takes it where there is one, and the actions it is already assigned to are listed.</summary>
    protected void ShortcutChanged(IReadOnlyList<(Words Title, Words Where)> conflicts)
    {
        ToolButtons.Grey(OkButton, Chosen is null ? SettingsWords.NoShortcutGiven : null);
        conflictsList.Children.Clear();
        foreach ((Words title, Words where) in conflicts)
        {
            conflictsList.Children.Add(Named(title, where));
        }
        conflictsPanel.IsVisible = conflictsList.Children.Count > 0;
        ShownWords.Set(taking, TextBlock.TextProperty, conflicts switch
        {
            [] => SharedWords.Ok,
            [var only] => SettingsWords.TakeItFrom(only.Title),
            _ => SettingsWords.TakeItFromActions(conflicts.Count),
        });
    }

    /// <summary>An action as the dialog names one: its name, then where it is, greyed ("Comment in Main Menu |
    /// Code").</summary>
    private static DockPanel Named(Words title, Words where)
    {
        TextBlock name = new() { [ShownWords.TextProperty] = title };
        TextBlock place = new() { [ShownWords.TextProperty] = SettingsWords.InPlace(where), TextTrimming = TextTrimming.CharacterEllipsis };
        place.Classes.Add(StyleClasses.Muted);
        DockPanel.SetDock(name, Dock.Left);
        return new DockPanel { Children = { name, place } };
    }
}
