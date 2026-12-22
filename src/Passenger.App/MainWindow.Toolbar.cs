using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The toolbar where the person or the theme has it in a row (<see cref="ToolbarPlace"/>): the buttons people reach
/// for from the left, New Item, Open, Save, Undo and Redo among them, those with no room behind More. It stands in a row of
/// its own under the title bar, which keeps the menus, the search, the solution's name and Settings; or, where the system has
/// the menus in a bar of its own (macOS), in the title bar itself, the search, the name and Settings at its right. Each button
/// is the one the title bar holds otherwise, moved, so what it says, shows and greys is one.</summary>
public partial class MainWindow
{
    /// <summary>The title bar's height with the toolbar's row under it, less than with the toolbar on it.</summary>
    private const double TitleBarOverRow = 36;

    /// <summary>The room between the row and the search kept clear on macOS's one bar, however narrow: what moves the window.</summary>
    private const double BarRoom = 48;

    /// <summary>The least the run configuration's name narrows to in the row before a button beside it goes behind More.</summary>
    private const double RowConfigurationLeast = 120;

    /// <summary>The least the build configuration's does: Debug and Release whole, as a letter or two of either say nothing.</summary>
    private const double RowBuildLeast = 88;

    /// <summary>The row, made as it is first asked for.</summary>
    private ShrinkingRow? tools;

    private Button? moreTools;
    private readonly PassingTool hotReloadPlace = new();
    private readonly TitleSearch searchPlace = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gaps.Small, 0) };

    /// <summary>The title bar's two groups as the window's XAML gives them.</summary>
    private (Control[] Start, Control[] End, double Height, double BuildLeast, double RunLeast)? barGroups;

    /// <summary>Whether the toolbar stands in a row.</summary>
    public bool ToolbarInRow { get; private set; }

    /// <summary>The row's buttons with no room, which More lists.</summary>
    public IReadOnlyList<Control> ToolsGone => ToolbarInRow ? tools!.GoneWhole : [];

    /// <summary>The toolbar where the settings or the theme have it.</summary>
    private void FollowToolbar(AppSettings next)
    {
        bool row = next.ToolbarAt() == ToolbarPlace.Row;
        if (row == ToolbarInRow)
        {
            return;
        }
        ToolbarInRow = row;
        barGroups ??= ([.. ToolbarStart.Children], [.. ToolbarEnd.Children], Toolbar.Height, ShrinkingRow.GetLeast(BuildConfigButton), ShrinkingRow.GetLeast(RunConfigButton));
        tools ??= MadeTools();
        foreach (Panel holder in (Panel[])[ToolbarStart, ToolbarEnd, tools])
        {
            foreach (Control held in holder.Children)
            {
                ShrinkingRow.Bring(held);
            }
            holder.Children.Clear();
        }
        searchPlace.Child = null;
        hotReloadPlace.Button = null;
        // On the one bar the row takes the start group's place, and stands under the bar otherwise.
        bool inBar = row && SystemMenuBar;
        ToolRowHost.Children.Remove(tools);
        ToolbarContent.Children.Remove(tools);
        ToolbarContent.Children.Remove(ToolbarStart);
        // First, so Tab goes along the bar as it reads.
        ToolbarContent.Children.Insert(0, inBar ? tools : ToolbarStart);
        ToolbarContent.KeepsStartWhole = inBar;
        ToolbarEnd.Margin = new Thickness(inBar ? BarRoom : 0, 0, 0, 0);
        if (row)
        {
            // The gaps between its buttons, and one greyed, take a press as the buttons do: beside them alone the row moves the window.
            tools.Background = inBar ? null : Brushes.Transparent;
            if (!inBar)
            {
                ToolRowHost.Children.Insert(0, tools);
            }
            FillTools(tools);
            searchPlace.Child = SearchButton;
            Control[] named = [searchPlace, ProjectButton];
            ToolbarStart.Children.AddRange(inBar ? [] : SystemMenuBar ? named : [titleMark ??= MadeMark(), MainMenuPlace, .. named]);
            ToolbarEnd.Children.AddRange(inBar ? [.. named, SettingsButton] : [SettingsButton]);
        }
        else
        {
            ToolbarStart.Children.AddRange(barGroups.Value.Start);
            ToolbarEnd.Children.AddRange(barGroups.Value.End);
        }
        ToolRow.IsVisible = row && !inBar;
        ShowBarHeight();
        ShrinkingRow.SetLeast(BuildConfigButton, row ? RowBuildLeast : barGroups.Value.BuildLeast);
        ShrinkingRow.SetLeast(RunConfigButton, row ? RowConfigurationLeast : barGroups.Value.RunLeast);
        // The branch goes behind More first, as the status bar names it too.
        foreach (Button going in (Button[])[BranchButton, ProfileButton, BuildButton])
        {
            ShrinkingRow.SetGoesWhole(going, row);
        }
        // What Run builds and where it runs stay, before a button whose key everyone knows.
        foreach (Button staying in (Button[])[BuildConfigButton, RunTargetButton])
        {
            ShrinkingRow.SetGoesWhole(staying, !row);
        }
        ToolButtons.Word(RunButton, row ? ActionTitles.RunProgram : null);
        ShrinkingRow.SetKeepsWidth(RunButton, row);
        ToolButtons.Word(SearchButton, row ? WindowWords.SearchField : null);
        SearchButton.Classes.Set(StyleClasses.SearchField, row);
        foreach (Button choice in (Button[])[ProjectButton, BuildConfigButton, RunConfigButton, RunTargetButton])
        {
            choice.Classes.Set(StyleClasses.Boxed, row);
        }
        // Two boxes side by side stand as far apart as controls in a row do, the row's own hair between buttons in it.
        BuildConfigButton.Margin = new Thickness(0, 0, row ? Gaps.Small : 0, 0);
        RunTargetButton.Margin = new Thickness(row ? Gaps.Small : 0, 0, 0, 0);
        ShowProjectBadge();
        MergeTitleBar(TitleBarMerged);
        ShowChosenConfiguration(session.Configurations);
        // The row's own buttons as their actions stand, once a window being made has them all.
        UiThread.Post(FollowActionButtons);
    }

    /// <summary>Passenger's mark before the menus, where a window's icon stands on its title bar: a part of the bar, so a drag
    /// from it moves the window.</summary>
    private Image? titleMark;

    private static Image MadeMark()
    {
        using Stream file = AssetLoader.Open(new Uri("avares://Passenger/Assets/passenger.png"));
        Image mark = new() { Classes = { StyleClasses.TitleMark }, Source = Bitmap.DecodeToWidth(file, TitleMarkPixels), IsHitTestVisible = false };
        AutomationProperties.SetAccessibilityView(mark, AccessibilityView.Raw);
        return mark;
    }

    /// <summary>The mark's picture's width: its 18 units on a screen at 300%.</summary>
    private const int TitleMarkPixels = 54;

    /// <summary>The solution's initials beside its name on the title bar, but with the toolbar's row under it, where the
    /// name stands alone.</summary>
    private void ShowProjectBadge() => ProjectBadge.IsVisible = session.Folder is not null && !ToolbarInRow;

    /// <summary>Shows the toolbar's buttons, or hides them while the first start's question lies over the window.</summary>
    private void ShowToolbar(bool shown)
    {
        ToolbarStart.IsVisible = shown;
        ToolbarEnd.IsVisible = shown;
        tools?.IsVisible = shown;
        ShowBarHeight();
    }

    /// <summary>The title bar's height as the toolbar stands; one height while the first start's question lies under it, which
    /// stands still as a theme is chosen there.</summary>
    private void ShowBarHeight()
    {
        if (barGroups is { } groups)
        {
            Toolbar.Height = ToolbarInRow && !SystemMenuBar && firstStart is null ? TitleBarOverRow : groups.Height;
        }
    }

    /// <summary>The row's own buttons beside those the title bar has, each its action's.</summary>
    private readonly Button newItemButton = new() { Name = "NewItemButton" };

    private readonly Button openFileButton = new() { Name = "OpenFileButton" };
    private readonly Button saveButton = new() { Name = "SaveButton" };
    private readonly Button saveAllButton = new() { Name = "SaveAllButton" };
    private readonly Button undoButton = new() { Name = "UndoButton" };
    private readonly Button redoButton = new() { Name = "RedoButton" };

    /// <summary>The row, with More after its last button in sight, a press on a button leaving the keys where they are, and
    /// Left and Right taking them along it as Tab does, once Next Region gave them to it.</summary>
    private ShrinkingRow MadeTools()
    {
        Button more = null!;
        more = ToolButtons.Of(IconKeys.More, ToolWindowWords.More,
            () => ToolColumn.ShowMore(more, tools!.GoneWhole.OfType<Button>().Where(b => b.IsVisible), PlacementMode.BottomEdgeAlignedRight));
        more.Name = "MoreToolsButton";
        more.Focusable = true;
        more.VerticalAlignment = VerticalAlignment.Center;
        moreTools = more;
        foreach ((Button button, string icon, string action) in (ReadOnlySpan<(Button, string, string)>)
        [
            (newItemButton, IconKeys.NewItem, AppActions.NewItem), (openFileButton, IconKeys.FolderOpen, AppActions.OpenFile), (saveButton, IconKeys.Save, AppActions.Save),
            (saveAllButton, IconKeys.SaveAll, AppActions.SaveAll), (undoButton, IconKeys.Undo, EditorActions.Undo), (redoButton, IconKeys.Redo, EditorActions.Redo),
        ])
        {
            ShrinkingRow.SetGoesWhole(button, true);
            ActionButtons.Bind(ToolButtons.Give(button, icon, actions![action]!.Title.TrimmedEnd('…'), keys: true), action, actions, asked => Request(asked));
        }
        // Save greys as its file is saved, which moves no caret.
        Editors.Opened += (_, document) => document.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Workspace.OpenDocument.IsModified))
            {
                followCaret?.Ask();
            }
        };
        ShrinkingRow row = new() { Name = "ToolbarTools", Spacing = Gaps.Hair, Lister = more, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetControlTypeOverride(row, AutomationControlType.ToolBar);
        row[ShownWords.NameProperty] = WindowWords.ToolbarRegion;
        WindowDecorationProperties.SetElementRole(row, WindowDecorationsElementRole.User);
        row.AddHandler(PointerPressedEvent, LeaveKeys, RoutingStrategies.Tunnel, handledEventsToo: true);
        row.AddHandler(KeyDownEvent, (_, e) => RowKeys.Step(row, [.. row.Children.Select(c => c is PassingTool place ? place.Button : c).OfType<Button>(), more], e), RoutingStrategies.Bubble);
        return row;
    }

    /// <summary>The row's buttons in their order, in groups a rule apart, each rule gone with the group after it.</summary>
    private void FillTools(ShrinkingRow row)
    {
        Button[][] groups =
        [
            [BackButton, ForwardButton],
            [newItemButton, openFileButton, saveButton, saveAllButton],
            [undoButton, redoButton],
            [BuildConfigButton, RunConfigButton, RunTargetButton, RunButton, DebugButton, ProfileButton, StopButton, BuildButton],
            [BranchButton],
        ];
        // Undo goes as Redo does, never one of the two alone.
        ShrinkingRow.SetGoesWith(undoButton, redoButton);
        // Run, Debug, Stop and what they run stay however narrow the window.
        Button[] stay = [BuildConfigButton, RunConfigButton, RunTargetButton, RunButton, DebugButton, StopButton];
        hotReloadPlace.Button = HotReloadButton;
        foreach (Button[] group in groups)
        {
            if (row.Children.Count > 0)
            {
                Control rule = group.Contains(BranchButton) ? hotReloadPlace : ToolBars.Rule();
                if (group.All(b => !stay.Contains(b)))
                {
                    ShrinkingRow.SetGoesWith(rule, ShrinkingRow.GetGoesWith(group[0]) ?? group[0]);
                }
                row.Children.Add(rule);
            }
            row.Children.AddRange(group);
        }
    }

    /// <summary>A press on one of the row's buttons leaves the keys where they are, so what is undone, saved or run is what
    /// the person works in and they type on: the button takes none until the press has passed.</summary>
    private static void LeaveKeys(object? sender, PointerPressedEventArgs e)
    {
        if ((e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is { Focusable: true, IsKeyboardFocusWithin: false } pressed)
        {
            pressed.Focusable = false;
            UiThread.Post(() => pressed.Focusable = true);
        }
    }

    /// <summary>Where a toolbar widget's menu opens: at the widget, or, gone whole where the bar has no room, at the row's More,
    /// or on the title bar at the button beside it.</summary>
    private Button Standing(Button widget, Button beside) => !ShrinkingRow.HasGone(widget) ? widget : ToolbarInRow ? moreTools! : beside;
}
