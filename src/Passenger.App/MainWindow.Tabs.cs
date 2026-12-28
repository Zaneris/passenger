using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The editor tab actions, in Window > Editor Tabs and each tab's own menu: the next and previous tab, Pin
/// Tab, the closes (the tab, the others, all, all but pinned, those to one side), Reopen Closed Tab, the splits and
/// Unsplit, and a tab moved to the opposite group or a window of its own. From a tab's menu they act on that tab, else
/// on the one the active group shows; Restore Default Layout is beside them, in Window > Layout Settings. A tab's menu
/// also copies its file's path and shows it in the file manager or a terminal; a double-click on a tab hides the tool
/// windows, or brings them back.</summary>
public partial class MainWindow
{
    /// <summary>The tabs a group's strip hides, listed under its button, every other open tab found once a name is typed; the
    /// one chosen gone to, in this group where it has it.</summary>
    private void ShowHiddenTabs(EditorGroup group)
    {
        List<OpenDocument> hidden = [.. group.HiddenTabs.Select(tab => tab.Document)];
        if (hidden.Count == 0)
        {
            return;
        }
        List<OpenDocument> inSight = [.. group.Tabs.Concat(Editors.Groups.SelectMany(g => g.Tabs)).Select(tab => tab.Document).Distinct().Except(hidden)];
        Button button = group.HiddenTabsButton;
        // Its right edge under the button's, at the strip's end.
        Avalonia.Point? under = popups.PointIn(button, new Avalonia.Point(button.Bounds.Width - PopupFrame.Medium, button.Bounds.Height));
        popups.Show(new HiddenTabsPopup(hidden, inSight, Folder, Editors.ListedTitle), chosen =>
        {
            if (chosen is not null && group.Has(chosen.Document))
            {
                group.GoTo(chosen.Document);
            }
            else if (chosen is not null && Editors.HasTab(chosen.Document))
            {
                Editors.Activate(chosen.Document);
            }
        }, under);
    }

    private const string TabsMenu = "Window/Editor Tabs";

    /// <summary>A tab's menu items, in their order: the file's path and Open In as the Explorer's row has them, an HTML
    /// page's browser too.</summary>
    private static MenuEntry[] TabMenuItems(OpenDocument file) => file.Tool is not null
        ? Items(A.CloseTab, A.CloseOtherTabs, A.CloseAllTabs, null, A.MoveToOppositeGroup, null, A.DockToolWindow)
        :
    [
        .. Items(A.CloseTab, A.CloseOtherTabs, A.CloseAllTabs, A.CloseUnpinned, A.CloseTabsLeft, A.CloseTabsRight, null,
            A.SplitRight, A.SplitDown, A.MoveToOppositeGroup, A.Unsplit, A.UnsplitAll, null,
            A.PinTab, A.OpenInNewWindow, null,
            A.CopyPath),
        new MenuEntry(null, "Open In", Languages.Language.ForPath(file.Path) == Languages.Language.Html
            ? Items(A.RevealInFileManager, A.OpenInTerminal, A.OpenInBrowser)
            : Items(A.RevealInFileManager, A.OpenInTerminal)),
        .. Items(null, A.ReopenClosedTab),
    ];

    private void AddTabActions()
    {
        Editors.TabMenuOpening += (_, opening) => FillTabMenu(opening);
        Editors.MaximizeRequested += (_, _) => Request(A.HideAllToolWindows);
        Editors.CloseOthersRequested += (_, tab) => Request(A.CloseOtherTabs, TabContext(tab.Group, tab.File));
        Editors.HiddenTabsRequested += (_, group) => ShowHiddenTabs(group);
        // Run from the terminal too, as its shells are tabs of their own.
        actions!.Add(new IdeAction(A.NextTab, ActionTitles.NextTab, ActionGroups.EditorTabs, c => StepTab(c, 1)) { WhyNot = WhyNotStepTab, Menus = [new MenuPlace(TabsMenu, 0, 0)], FromTerminal = true });
        actions.Add(new IdeAction(A.PreviousTab, ActionTitles.PreviousTab, ActionGroups.EditorTabs, c => StepTab(c, -1)) { WhyNot = WhyNotStepTab, Menus = [new MenuPlace(TabsMenu, 0, 1)], FromTerminal = true });
        actions!.Add(new IdeAction(A.PinTab, ActionTitles.PinTab, ActionGroups.EditorTabs, c => TabOf(c)!.Value.Group.Pin(TabOf(c)!.Value.File, !Pinned(c)))
        {
            WhyNot = Refusals.NeedsTab,
            Menus = [new MenuPlace(TabsMenu, 0, 2)],
            TitleIn = c => Pinned(c) ? ActionTitles.UnpinTab : ActionTitles.PinTab,
        });

        // The split worked in loses its tab; the file stays open in any other.
        actions.Add(new IdeAction(A.CloseTab, ActionTitles.CloseTab, ActionGroups.Ide, c => Editors.CloseTab(TabOf(c)!.Value.Group, TabOf(c)!.Value.File))
        {
            WhyNot = Refusals.NeedsTab,
            Menus = [new MenuPlace("File", 1, 2), new MenuPlace(TabsMenu, 1, 0)],
            TitleIn = c => c.Tab is null ? ActionTitles.CloseTab : ActionTitles.CloseTabInMenu,
        });
        Tab(A.CloseOtherTabs, ActionTitles.CloseOtherTabs, c => Editors.CloseOthers(TabOf(c)!.Value.Group, TabOf(c)!.Value.File),
            c => Closes(c, (tab, _) => tab.Document != TabOf(c)!.Value.File, WindowWords.NoOtherUnpinnedTab), (1, 1));
        Tab(A.CloseAllTabs, ActionTitles.CloseAllTabs, c => Editors.CloseAllTabs(TabOf(c)!.Value.Group), c => Closes(c, (_, _) => true, WindowWords.EveryTabPinned), (1, 2));
        Tab(A.CloseUnpinned, ActionTitles.CloseUnpinned, c => Editors.CloseUnpinned(c.Tab?.Group),
            c => Refusals.NeedsTab(c) ?? ((c.Tab is { } tab ? [tab.Group] : Editors.Groups).Any(g => EditorArea.Unpinned(g, (_, _) => true).Count > 0) ? null : WindowWords.EveryTabPinned), (1, 3));
        Tab(A.CloseTabsLeft, ActionTitles.CloseTabsLeft, c => Editors.CloseToSide(TabOf(c)!.Value.Group, TabOf(c)!.Value.File, left: true),
            c => Closes(c, (_, index) => index < IndexOf(c), WindowWords.NoUnpinnedTabLeft), (1, 4));
        Tab(A.CloseTabsRight, ActionTitles.CloseTabsRight, c => Editors.CloseToSide(TabOf(c)!.Value.Group, TabOf(c)!.Value.File, left: false),
            c => Closes(c, (_, index) => index > IndexOf(c), WindowWords.NoUnpinnedTabRight), (1, 5));

        Tab(A.ReopenClosedTab, ActionTitles.ReopenClosedTab, _ =>
        {
            if (Editors.ReopenClosedTab() is { } why)
            {
                status.Text = why;
            }
        }, _ => Editors.CanReopen ? null : WindowWords.NoTabClosed, (2, 0));
        // Found by older names too.
        Tab(A.SplitRight, ActionTitles.SplitRight, c => Editors.Split(TabOf(c)!.Value.Group, TabOf(c)!.Value.File, Orientation.Horizontal, move: false), Splits, (2, 1), ["Split Vertically"]);
        Tab(A.SplitDown, ActionTitles.SplitDown, c => Editors.Split(TabOf(c)!.Value.Group, TabOf(c)!.Value.File, Orientation.Vertical, move: false), Splits, (2, 2), ["Split Horizontally"]);
        Tab(A.Unsplit, ActionTitles.Unsplit, c => Editors.Unsplit(GroupOf(c), all: false), NotSplit, (2, 3));
        Tab(A.UnsplitAll, ActionTitles.UnsplitAll, c => Editors.Unsplit(GroupOf(c), all: true), NotSplit, (2, 4));
        Tab(A.NextSplit, ActionTitles.NextSplit, _ => Editors.StepSplit(1), _ => NotSplit(null), (2, 5), ["Next Splitter"]);
        Tab(A.PreviousSplit, ActionTitles.PreviousSplit, _ => Editors.StepSplit(-1), _ => NotSplit(null), (2, 6), ["Previous Splitter"]);

        // The Window menu keeps these two after its Editor Tabs.
        Add(A.MoveToOppositeGroup, ActionTitles.MoveToOppositeGroup, ActionGroups.EditorTabs, c => Editors.MoveToOpposite(TabOf(c)!.Value.Group, TabOf(c)!.Value.File), c => Refusals.NeedsTab(c) ?? NotSplit(c), ("Window", 2, 0));
        Add(A.OpenInNewWindow, ActionTitles.OpenInNewWindow, ActionGroups.EditorTabs, c => Editors.OpenInNewWindow(TabOf(c)!.Value.Group, TabOf(c)!.Value.File), Refusals.NeedsTab, ("Window", 2, 1));

        actions.Add(new IdeAction(A.RestoreDefaultLayout, ActionTitles.RestoreDefaultLayout, ActionGroups.ToolWindows, _ => RestoreDefaultLayout())
        {
            Menus = [new MenuPlace("Window/Layout Settings", 0, 0)],
            FromTerminal = true,
        });

        Words? Closes(ActionContext c, Func<EditorTab, int, bool> which, Words none) =>
            Refusals.NeedsTab(c) ?? (EditorArea.Unpinned(TabOf(c)!.Value.Group, which).Count > 0 ? null : none);

        int IndexOf(ActionContext c) => TabOf(c)!.Value.Group.Tabs.Select(t => t.Document).ToList().IndexOf(TabOf(c)!.Value.File);

        Words? NotSplit(ActionContext? c) => Editors.IsSplit(c is null ? Editors.ActiveGroup : GroupOf(c)) ? null : WindowWords.EditorNotSplit;

        // A tool window's view stands in one place, so its tab moves between groups but is never shown twice.
        Words? Splits(ActionContext c) => Refusals.NeedsTab(c) ?? (TabOf(c)?.File.Tool is { } tool ? WindowWords.ShownInOnePlace(tool.Window.Title) : null);
    }

    /// <summary>Restore Default Layout: the default laid in the window and made the whole of the person's layout, what
    /// other windows changed of it too.</summary>
    private void RestoreDefaultLayout()
    {
        laid = null;
        Dock.RestoreDefault();
    }

    /// <summary>The theme's default layout as the dock's default, once every tool window is added: what the window opens on
    /// where no layout is kept, and what Restore Default Layout goes back to; and the arrangement it gives where the person
    /// set none. Told again as a theme being fetched comes, whose layout may be none.</summary>
    private void FollowThemeLayout()
    {
        EventHandler follow = (_, _) =>
        {
            UseThemeLayout();
            FollowArrangement(settingsStore.Effective);
        };
        follow(null, EventArgs.Empty);
        Themes.LayoutChanged += follow;
        Themes.SaidChanged += follow;
        Closed += (_, _) =>
        {
            Themes.LayoutChanged -= follow;
            Themes.SaidChanged -= follow;
        };
    }

    private void UseThemeLayout() => Dock.UseDefault(Themes.Layout, Themes.LaysChosen);

    /// <summary>The window's arrangement in force, the person's where they set it, else the theme's: how the main menu stands
    /// and where the toolbar does, where the editor's tabs stand, how the tool windows are named and whether one closed leaves its stripe; and the
    /// person's own, when the side areas run the whole height.</summary>
    private void FollowArrangement(AppSettings next)
    {
        FollowMainMenu(next);
        FollowToolbar(next);
        Editors.TabsPlace = next.TabsPlace();
        Dock.TitledTabs = next.ToolWindowsAs() == ToolWindowLook.TitledTabs;
        Dock.ClosesOffStripe = next.ClosedWindows() == ClosedToolWindows.LeaveStripe;
        Dock.Wide = next.WideLayout;
    }

    /// <summary>The tab an action acts on: the one whose menu it was chosen from, else the one the active group shows.</summary>
    private (EditorGroup Group, OpenDocument File)? TabOf(ActionContext context) =>
        context.Tab ?? (context.Shown is { } shown ? (Editors.ActiveGroup, shown) : null);

    private EditorGroup GroupOf(ActionContext context) => context.Tab?.Group ?? Editors.ActiveGroup;

    private bool Pinned(ActionContext context) => TabOf(context) is { } tab && tab.Group.IsPinned(tab.File);

    /// <summary>A tab action listed in Window > Editor Tabs at a place.</summary>
    private void Tab(string id, Words title, Action<ActionContext> run, Func<ActionContext, Words?> whyNot, (int Group, int Order) at, IReadOnlyList<string>? words = null) =>
        Add(id, title, ActionGroups.EditorTabs, run, whyNot, (TabsMenu, at.Group, at.Order), words);

    /// <summary>Next Tab (1) or Previous Tab (-1): the tabs of what has the keys stepped (<see cref="TabsWithKeys"/>), the
    /// keys kept in its window, else the active group's.</summary>
    private void StepTab(ActionContext context, int step)
    {
        if (TabsWithKeys(context) is not { } tabs)
        {
            Editors.Cycle(step);
            return;
        }
        // What had the keys may have gone with the tab it was on: the window's view takes them again.
        if (tabs.StepTab(step) && context.ToolWindow is { } tool && TopLevel.GetTopLevel(tool.Content)?.FocusManager?.GetFocusedElement() is not Visual { IsEffectivelyVisible: true })
        {
            tool.TakeKeys();
        }
    }

    private Words? WhyNotStepTab(ActionContext context) => TabsWithKeys(context) is null ? Refusals.NeedsTab(context) : null;

    /// <summary>The tabs of what has the keys: those of the nearest part holding them (the Terminal's shells), else the
    /// first of the tool window with them, its header's before its view's; null where the editors have them.</summary>
    private static ToolTabs.ITabbed? TabsWithKeys(ActionContext context)
    {
        for (Visual? at = context.Focused as Visual; at is not null; at = at.GetVisualParent())
        {
            if (at is ToolTabs.ITabbed tabbed)
            {
                return tabbed;
            }
        }
        return context.ToolWindow is { IsBuilt: true } tool
            ? new[] { tool.HeaderTools, tool.Content }.OfType<Control>().SelectMany(part => part.GetVisualDescendants().Prepend(part)).OfType<ToolTabs.ITabbed>()
                .FirstOrDefault(tabs => tabs is Visual { IsEffectivelyVisible: true })
            : null;
    }

    /// <summary>The tab menu, its items run on the tab it opened on.</summary>
    private void FillTabMenu(TabMenu opening)
    {
        ActionContext context = TabContext(opening.Group, opening.Document);
        opening.Menu.ItemsSource = TabMenuItems(opening.Document).Select(entry => FlyoutEntry(entry, context)).ToList();
    }

    /// <summary>Where a tab action runs on one tab of a group, whatever is shown or has the keys when it runs.</summary>
    private ActionContext TabContext(EditorGroup group, OpenDocument file) =>
        new(file, group.Editor, null, null, session.Debug.IsDebugging ? session.Debug.Session?.State : null) { Tab = (group, file) };

    private static MenuEntry[] Items(params string?[] ids) => [.. ids.Select(id => new MenuEntry(id))];
}
