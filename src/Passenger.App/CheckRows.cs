using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A choice a list of check rows offers (<see cref="CheckRows.Of"/>): its name, what it is, whether it is
/// checked, and whether it can be.</summary>
public interface ICheckChoice
{
    string Name { get; }

    /// <summary>The project it stands for, whose kind its row draws before its name; null for a choice of anything else.</summary>
    ProjectModel? Project => null;

    /// <summary>The file it stands for where that is no project (an assembly), whose icon its row draws before its name.</summary>
    string? File => null;

    Words Detail { get; }

    bool CanChoose { get; }

    bool IsChosen { get; set; }
}

/// <summary>A choice a list of check rows offers, with what it stands for (a project or a backing service Add > Docker
/// Compose offers, a service project Add Aspire Orchestration does), checked while it is to be taken; one that cannot be
/// (a service the engine cannot run) is greyed, unchecked.</summary>
public sealed class CheckChoice(string name, Words detail, bool chosen, object value) : Observable, ICheckChoice
{
    private bool isChosen = chosen;

    private bool canChoose = true;

    public string Name { get; } = name;

    public ProjectModel? Project { get; init; } = value as ProjectModel;

    public Words Detail { get; } = detail;

    public bool CanChoose
    {
        get => canChoose;
        set
        {
            if (Set(ref canChoose, value) && !value)
            {
                IsChosen = false;
            }
        }
    }

    public object Value { get; } = value;

    public bool IsChosen
    {
        get => isChosen;
        set => Set(ref isChosen, value);
    }
}

/// <summary>A row a person checks or clears (Add Reference's projects, Add Docker Compose's services, Add Aspire
/// Orchestration's, a new repository's files), at least as tall as every list's row (<see cref="ListRow.Height"/>): its box
/// at its start, on its name's line, then what it names (a project or a file by its <see cref="ProjectLabel"/>), and what it is
/// beside the name where every row of its list has room for that, else under it, wrapping (<see cref="WrappingWords"/>), so
/// a longer language loses none of it.</summary>
public static class CheckRows
{
    /// <summary>A list of check rows over its choices, one row a choice: Space checks or clears the chosen row, Enter does
    /// what <paramref name="enter"/> does where given (the dialog's default button), a click on a box checks its own.</summary>
    public static ListBox List(IEnumerable<ICheckChoice> choices, Action? enter = null)
    {
        RowList list = new() { Classes = { StyleClasses.Tree }, ItemsSource = choices };
        ToolWindows.FlowsAlike alike = new();
        ReusedRows.Use(list, () => Of(alike));
        ListKeys.Act(list, new ListActs
        {
            Enter = enter,
            Keys = e =>
            {
                if (e.Key != Key.Space || e.KeyModifiers != KeyModifiers.None || list.SelectedItem is not ICheckChoice { CanChoose: true } choice)
                {
                    return false;
                }
                choice.IsChosen = !choice.IsChosen;
                return true;
            },
        });
        return list;
    }

    /// <summary>The box of a list's row (<see cref="List"/>) by its place, the row brought into view; null where it lists
    /// no row there.</summary>
    public static CheckBox? BoxOf(ListBox list, int at)
    {
        list.ScrollIntoView(at);
        list.UpdateLayout();
        return list.ContainerFromIndex(at)?.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault();
    }

    /// <summary>A row's box: as wide as its glyph and as tall as a row, its square in the middle of it, where a form's box
    /// is as tall as a field, whose square a row would show below its words.</summary>
    public static CheckBox Box() => new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        MinWidth = 0,
        Resources = { ["CheckBoxMinHeight"] = ListRow.Height },
    };

    /// <summary>A list's row for whichever choice the list hands its container: its box, which follows the choice while
    /// shown and checks the one it shows, never taking the keys from the list; its name; and what it is, muted. One that
    /// cannot be chosen is greyed, its box with it. Its name and what it is stand as in every row <paramref name="alike"/>.</summary>
    private static Control Of(ToolWindows.FlowsAlike alike)
    {
        CheckBox check = Box();
        check.Focusable = false;
        // On the name's line, whether or not the detail goes under it.
        check.VerticalAlignment = VerticalAlignment.Top;
        ProjectLabel name = new() { MinHeight = ListRow.Height };
        TextBlock detail = new WrappingWords { Classes = { StyleClasses.Muted, StyleClasses.Caption }, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(check, Dock.Left);
        // The detail goes under the name, as wide as the row, where a row of the list has no room for it beside.
        ToolWindows.ToolFlow words = new() { Alike = alike, Spacing = ListRow.Beside.Left, RowSpacing = 0, RoomUnder = Gaps.Small, VerticalAlignment = VerticalAlignment.Center, Children = { name, detail } };
        DockPanel row = new() { MinHeight = ListRow.Height, Margin = new Thickness(Gaps.Small, 0), Children = { check, words } };
        AutomationProperties.SetLabeledBy(row, name);
        RowPeer.Ticks(row, check);
        bool setting = false;
        check.IsCheckedChanged += (_, _) =>
        {
            if (!setting && row.DataContext is ICheckChoice choice)
            {
                choice.IsChosen = check.IsChecked == true;
            }
        };
        return row.Showing<ICheckChoice>(choice =>
        {
            setting = true;
            check.IsChecked = choice.IsChosen;
            check.IsEnabled = choice.CanChoose;
            setting = false;
            if (choice.File is { } file)
            {
                name.ShowFile(file, choice.Name);
            }
            else
            {
                name.Show(choice.Project, choice.Name);
            }
            ShownWords.Set(detail, TextBlock.TextProperty, choice.Detail);
            ListRow.Dim(row, !choice.CanChoose);
        });
    }
}
