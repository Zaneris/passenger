using System.Diagnostics;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The main menu: macOS's menu bar, or the toolbar's menu button elsewhere, built from the actions' places
/// (<see cref="MainMenu"/>). Each item shows the shortcut the keymap gives its action now and is disabled where the action
/// cannot run. On macOS a menu item's shortcut reaches the menu before the window, so an item chosen runs where its keys
/// would have gone: a key the terminal takes back to the terminal, an editing action to the text box or editor with the
/// focus.</summary>
public partial class MainWindow
{
    private NativeMenu? menuBar;

    /// <summary>The menu bar's menus, as macOS shows them.</summary>
    public NativeMenu MenuBar => menuBar!;

    /// <summary>Whether the system shows the main menu in a menu bar of its own (macOS's), so the toolbar has neither
    /// the menu button nor the bar; read as a window is made.</summary>
    public static bool SystemMenuBar { get; set; } = OperatingSystem.IsMacOS();

    private void AddMainMenu()
    {
        BuildMenuBar();
        MainMenuPlace.IsVisible = !SystemMenuBar;
        EventHandler follow = (_, _) => FollowLanguage();
        UiLanguage.Changed += follow;
        Closed += (_, _) => UiLanguage.Changed -= follow;
    }

    /// <summary>The menu bar, the system's lists of Passenger, the action buttons' tips, the signposts and Git's annotations said
    /// again in the language put in force, as Settings previews or applies it.</summary>
    private void FollowLanguage()
    {
        if (menuBar is not null)
        {
            BuildMenuBar();
        }
        if (keepsWorkspace)
        {
            Passenger.App.Welcome.RecentShortcuts.Follow(this);
        }
        signposts?.FollowLanguage();
        session.Vcs.FollowLanguage();
        foreach (Visual within in (Visual[])[this, .. OwnedWindows])
        {
            ActionTips.Follow(within);
        }
    }

    /// <summary>The main menu as a bar on the toolbar or behind its button, as Settings or the theme says; its titles made
    /// once, each menu built from the actions as it opens.</summary>
    private void FollowMainMenu(AppSettings next)
    {
        MainMenuPlace.ShowsBar = next.MainMenuAs() == MainMenuLook.MenuBar && !SystemMenuBar;
        if (MainMenuPlace.ShowsBar && MainMenuPlace.Children.Count == 1)
        {
            foreach (string menu in MainMenu.Titles)
            {
                Button title = new() { [ShownWords.ContentProperty] = MainMenu.TitleOf(menu), Tag = menu, Classes = { StyleClasses.Widget, StyleClasses.MenuBarItem } };
                title.Click += (_, _) => OnBarTitleClicked(title);
                MainMenuPlace.Children.Add(title);
            }
            AddHandler(PointerPressedEvent, NoteBarPress, RoutingStrategies.Tunnel, handledEventsToo: true);
            AddHandler(KeyDownEvent, OnBarKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
            AddHandler(KeyUpEvent, OnBarKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
    }

    /// <summary>What has the keys before the bar took them (Alt, or a press on a title), given them back as the bar lets go.</summary>
    private IInputElement? barReturn;

    /// <summary>The context the bar's keys were taken in, which a menu they open runs its items in.</summary>
    private ActionContext? barKeysContext;

    /// <summary>Whether Alt went down alone and nothing else has come since: its release takes the bar.</summary>
    private bool altAlone;

    /// <summary>Whether Alt is held: Windows repeats a held Alt's press, which keeps what a press or another key since its
    /// first made of it, so Alt released after an Alt-drag never takes the bar.</summary>
    private bool altHeld;

    /// <summary>Whether the keys lead in the bar's menus: from the key that opens one, or a key in it, until the pointer moves.</summary>
    private bool barKeysLead;

    /// <summary>Where on the screen the pointer rests while one of the bar's menus is open, as it was last told; null as
    /// the keys open the first of them, until it is told.</summary>
    private PixelPoint? barPointer;

    /// <summary>The bar's titles and button a key moves among, as shown, in order.</summary>
    private List<Button> BarStops() =>
        [.. MainMenuPlace.Children.OfType<Button>().Where(b => b.Tag is string && b.IsHitTestVisible), .. MenuButton.IsHitTestVisible ? [MenuButton] : Array.Empty<Button>()];

    private bool IsBarStop(object? focused) => focused is Button button && MainMenuPlace.ShowsBar && BarStops().Contains(button);

    /// <summary>Alt tapped alone takes the bar's first title (its menus then opened by the keys), or gives the keys
    /// back when the bar has them. F10 stays Step Over, as the Visual Studio keymap has it.</summary>
    private void OnBarKeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftAlt or Key.RightAlt)
        {
            altHeld = false;
        }
        if (e.Key is not (Key.LeftAlt or Key.RightAlt) || !altAlone || !MainMenuPlace.ShowsBar)
        {
            return;
        }
        altAlone = false;
        e.Handled = true;
        if (barMenu is { IsOpen: true } || IsBarStop(FocusManager?.GetFocusedElement()))
        {
            LeaveBar();
            return;
        }
        barReturn = FocusManager?.GetFocusedElement();
        barKeysContext = actions!.Context();
        BarStops().FirstOrDefault()?.Focus(NavigationMethod.Tab);
    }

    /// <summary>The bar's keys: Left and Right move among its titles, or with a menu open open the next one's; Down, Enter
    /// or Space open the title's menu; Escape gives the keys back to what had them.</summary>
    private void OnBarKeyDown(object? sender, KeyEventArgs e)
    {
        bool alt = e.Key is Key.LeftAlt or Key.RightAlt;
        altAlone = alt && (e.KeyModifiers & ~KeyModifiers.Alt) == KeyModifiers.None && (!altHeld || altAlone);
        altHeld = alt || altHeld && (e.KeyModifiers & KeyModifiers.Alt) != 0;
        if (!MainMenuPlace.ShowsBar || e.Handled && barMenu is not { IsOpen: true })
        {
            return;
        }
        object? focused = FocusManager?.GetFocusedElement();
        if (barMenu is { IsOpen: true } && barMenuFrom is { } from)
        {
            barKeysLead = true;
            // Heard by the window and the item both where the menu stands in the window's own tree: once.
            if (e.Handled || focused is not MenuItem item)
            {
                return;
            }
            bool atTop = item.Parent is not MenuItem;
            if (e.Key == Key.Left && atTop || e.Key == Key.Right && item.ItemCount == 0)
            {
                e.Handled = true;
                Button next = Beside(from, e.Key == Key.Left ? -1 : 1);
                Avalonia.Threading.Dispatcher.UIThread.Post(() => OpenByKeys(next));
            }
            else if (e.Key == Key.Escape && atTop)
            {
                e.Handled = true;
                LeaveBar();
            }
            return;
        }
        if (!IsBarStop(focused))
        {
            return;
        }
        Button title = (Button)focused!;
        switch (e.Key)
        {
            case Key.Left or Key.Right:
                Beside(title, e.Key == Key.Left ? -1 : 1).Focus(NavigationMethod.Directional);
                e.Handled = true;
                break;
            case Key.Down or Key.Enter or Key.Space:
                OpenByKeys(title);
                e.Handled = true;
                break;
            case Key.Escape:
                LeaveBar();
                e.Handled = true;
                break;
        }
    }

    /// <summary>The title (or button) a step to one side of another, round from one end to the other.</summary>
    private Button Beside(Button title, int step)
    {
        List<Button> stops = BarStops();
        int at = stops.IndexOf(title);
        return at < 0 ? title : stops[(at + step + stops.Count) % stops.Count];
    }

    /// <summary>A title's menu (the button's, those it holds) opened from the keys, its first item taking them.</summary>
    private void OpenByKeys(Button title)
    {
        barKeysLead = true;
        barPointer = barMenu is { IsOpen: true } ? barPointer : null;
        if (title == MenuButton)
        {
            barMenu?.Hide();
            OnMenuClicked(MenuButton, new RoutedEventArgs());
            return;
        }
        OpenBarMenu(title);
        if (barMenu is { } flyout)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => MenuKeys.TakeFirst(flyout.Items));
        }
    }

    /// <summary>The bar lets go: its menu closed and the keys back with what had them before (the editor when nothing did).</summary>
    private void LeaveBar()
    {
        IInputElement? back = barReturn;
        (barReturn, barKeysContext) = (null, null);
        barMenu?.Hide();
        if (back is Visual visual && TopLevel.GetTopLevel(visual) is not null && back.Focus())
        {
            return;
        }
        if (Editors.Active is not null)
        {
            Editors.CodeEditor.Focus();
        }
    }

    /// <summary>A title clicked opens its menu, or closes it when that menu was open as the press came: the press closed
    /// it, passing through to the title, which would open it again.</summary>
    private void OnBarTitleClicked(Button title)
    {
        if (barPressedOpen == title)
        {
            barPressedOpen = null;
            return;
        }
        OpenBarMenu(title);
    }

    /// <summary>Which open menu's title a press came on, before the menu's light dismiss closes it, and what had the keys
    /// before a press on a title took them.</summary>
    private void NoteBarPress(object? sender, PointerPressedEventArgs e)
    {
        altAlone = false;
        barKeysLead = false;
        barPointer = this.PointToScreen(e.GetPosition(this));
        Button? title = BarTitleAt(this, e);
        barPressedOpen = barMenu is { IsOpen: true } && title is not null && title == barMenuFrom ? title : null;
        if (title is not null && FocusManager?.GetFocusedElement() is { } focused && !IsBarStop(focused) && focused is not MenuItem)
        {
            barReturn = focused;
        }
    }

    /// <summary>The bar's title shown under the pointer, an event of the window's or of a menu's own popup turned into the
    /// window's place through the screen.</summary>
    private Button? BarTitleAt(Visual root, PointerEventArgs e)
    {
        Point at = this.PointToClient(root.PointToScreen(e.GetPosition(root)));
        return MainMenuPlace.Children.OfType<Button>().FirstOrDefault(t => t.Tag is string && t.IsHitTestVisible
            && t.TranslatePoint(default, this) is { } corner && new Rect(corner, t.Bounds.Size).Contains(at));
    }

    /// <summary>Whether the pointer moved since the bar's menus were last told of it: a menu opening or closing tells of a
    /// move where the pointer rests, which is none, nor is a pixel's difference between two popups' places for one point.</summary>
    private bool BarPointerMoved(Visual root, PointerEventArgs e)
    {
        PixelPoint at = root.PointToScreen(e.GetPosition(root));
        if (barPointer is { } rests && Math.Abs(at.X - rests.X) <= 1 && Math.Abs(at.Y - rests.Y) <= 1)
        {
            return false;
        }
        bool moved = barPointer is not null;
        barPointer = at;
        return moved;
    }

    /// <summary>An item of the bar's menus come under the pointer, as its menu opened there, is not chosen while the keys lead.</summary>
    private void OnBarItemEntered(object? sender, RoutedEventArgs e) => e.Handled |= barKeysLead;

    /// <summary>While one of the bar's menus is open, the pointer moving over another title opens that one, and moving over
    /// an item takes the lead from the keys. The open menu holds the pointer, so its moves are followed from the menu's own
    /// popup as well as the window.</summary>
    private void FollowBarPointer(object? sender, PointerEventArgs e)
    {
        if (barMenu is not { IsOpen: true } || sender is not Visual root || !BarPointerMoved(root, e))
        {
            return;
        }
        if (barKeysLead)
        {
            barKeysLead = false;
            // The item it is over, passed over while the keys led, is chosen as the pointer coming over it chooses it.
            (e.Source as Visual)?.FindAncestorOfType<MenuItem>(includeSelf: true)?.RaiseEvent(new RoutedEventArgs(MenuItem.PointerEnteredItemEvent));
        }
        Button? over = BarTitleAt(root, e);
        if (over is not null && over != barMenuFrom)
        {
            // Not inside the event of the popup the switch closes.
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (barMenu is { IsOpen: true } && barMenuFrom != over)
                {
                    OpenBarMenu(over);
                }
            });
        }
    }

    private MenuFlyout? barMenu;
    private Button? barMenuFrom;
    private ActionContext? barMenuContext;
    private Button? barPressedOpen;

    /// <summary>One of the bar's menus opened under its title, built from the actions as it opens, in the context the first
    /// of them opened in (the focus is the menu's once one is open).</summary>
    private void OpenBarMenu(Button title)
    {
        ActionContext context = barMenu is { IsOpen: true } && barMenuContext is { } kept ? kept : barKeysContext ?? actions!.Context();
        barMenu?.Hide();
        MenuEntry entry = MainMenu.Of(actions!.All, (string)title.Tag!);
        MenuFlyout flyout = new() { Placement = PlacementMode.BottomEdgeAlignedLeft, OverlayDismissEventPassThrough = true };
        if (FlyoutEntry(entry, context) is MenuItem built)
        {
            foreach (object? item in built.Items.ToList())
            {
                built.Items.Remove(item);
                flyout.Items.Add(item);
            }
        }
        (barMenu, barMenuFrom, barMenuContext) = (flyout, title, context);
        title.Classes.Add(StyleClasses.Open);
        Action release = KeepKeys(title, () => flyout.IsOpen ? flyout.Items.OfType<Control>().FirstOrDefault()?.FindLogicalAncestorOfType<MenuBase>() : null);
        AddHandler(PointerMovedEvent, FollowBarPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        flyout.ShowAt(title);
        // A window of its own where the platform gives one, else a layer of this window's, no part of the window's route.
        Control? popup = flyout.Items.OfType<Control>().FirstOrDefault()?.GetVisualAncestors().OfType<Control>().FirstOrDefault(c => c is PopupRoot or OverlayPopupHost);
        popup?.AddHandler(PointerMovedEvent, FollowBarPointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Its items' keys, which reach them in a popup of its own (the window's tunnel never sees them there).
        foreach (MenuItem item in flyout.Items.OfType<MenuItem>())
        {
            item.AddHandler(KeyDownEvent, OnBarKeyDown, RoutingStrategies.Tunnel);
            item.AddHandler(MenuItem.PointerEnteredItemEvent, OnBarItemEntered);
        }
        flyout.Closed += (_, _) =>
        {
            release();
            title.Classes.Remove(StyleClasses.Open);
            popup?.RemoveHandler(PointerMovedEvent, FollowBarPointer);
            if (barMenu == flyout)
            {
                RemoveHandler(PointerMovedEvent, FollowBarPointer);
                (barMenu, barMenuFrom, barMenuContext) = (null, null, null);
                // Closed with an item chosen or by a click elsewhere: the keys go back, unless what ran took them.
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    if (barMenu is null && FocusManager?.GetFocusedElement() is var focused && (focused is null or MenuItem || IsBarStop(focused)))
                    {
                        LeaveBar();
                    }
                });
            }
        };
    }

    /// <summary>The menus again, with the shortcuts in force now (after Settings changed the keymap), the application
    /// menu's too, in the one menu bar the window keeps (<see cref="NativeMenus"/>).</summary>
    private void BuildMenuBar()
    {
        ActionContext context = actions!.Context();
        menuBar = NativeMenus.Fill(this, NativeMenu.MenuProperty, MainMenu.Build(actions.All).Select(menu => NativeEntry(menu, context)));
        FollowApplicationMenu();
    }

    private NativeMenuItemBase NativeEntry(MenuEntry entry, ActionContext context)
    {
        if (entry.IsSeparator)
        {
            return new NativeMenuItemSeparator();
        }
        if (entry.IsListed)
        {
            NativeMenu listed = new();
            listed.NeedsUpdate += (_, _) =>
            {
                listed.Items.Clear();
                foreach (NativeMenuItemBase item in Grouped<NativeMenuItemBase>(Listed(entry.Title!, actions!.Context()), NativeListed, () => new NativeMenuItemSeparator()))
                {
                    listed.Items.Add(item);
                }
                if (listed.Items.Count == 0)
                {
                    listed.Items.Add(new NativeMenuItem(NativeWords(MenuTitles.NothingYet.Shown)) { IsEnabled = false });
                }
            };
            return new NativeMenuItem(NativeWords(MainMenu.TitleOf(entry.Title!).Shown)) { Menu = listed };
        }
        if (entry.Items is { } items)
        {
            NativeMenu menu = new();
            List<InlineList> inline = [];
            foreach (MenuEntry item in items)
            {
                if (item is { IsListed: true, Inline: true })
                {
                    inline.Add(new InlineList(item.Title!, menu.Items.Count));
                    continue;
                }
                menu.Items.Add(NativeEntry(item, context));
            }
            FillInline(menu, inline);
            menu.NeedsUpdate += (_, _) =>
            {
                ActionContext now = actions!.Context();
                foreach (NativeMenuItem item in menu.Items.OfType<NativeMenuItem>().Where(i => i.CommandParameter is string))
                {
                    IdeAction listed = actions[(string)item.CommandParameter!]!;
                    item.IsEnabled = listed.CanRun(now);
                    item.Header = NativeWords(listed.TitleWhere(now).Shown);
                    item.IsChecked = listed.IsChecked?.Invoke(now) == true;
                }
                FillInline(menu, inline);
            };
            return new NativeMenuItem(NativeWords(MainMenu.TitleOf(entry.Title!).Shown)) { Menu = menu };
        }
        IdeAction action = actions![entry.Action!]!;
        NativeMenuItem actionItem = new(NativeWords(action.TitleWhere(context).Shown))
        {
            Command = new MenuCommand(() => RunFromMenu(action.Id)),
            CommandParameter = action.Id,
            IsEnabled = action.CanRun(context),
        };
        if (action.IsChecked is { } isChecked)
        {
            actionItem.ToggleType = MenuItemToggleType.CheckBox;
            actionItem.IsChecked = isChecked(context);
        }
        if (actions.MenuBarGesture(action.Id) is { } gesture)
        {
            actionItem.Gesture = gesture;
        }
        return actionItem;
    }

    /// <summary>The menu button's menu (Windows, Linux), the same menus as macOS's bar, built as it opens: those the bar
    /// has no room for while it shows.</summary>
    private void OnMenuClicked(object? sender, RoutedEventArgs e)
    {
        ActionContext context = barKeysContext ?? actions!.Context();
        MenuFlyout flyout = new();
        foreach (MenuEntry menu in MainMenu.Build(actions!.All).Skip(MainMenuPlace.ShowsBar ? MainMenuPlace.MenusShown : 0))
        {
            flyout.Items.Add(FlyoutEntry(menu, context));
        }
        Action release = KeepKeys(MenuButton, () => flyout.IsOpen ? flyout.Items.OfType<Control>().FirstOrDefault()?.FindLogicalAncestorOfType<MenuBase>() : null);
        flyout.Closed += (_, _) => release();
        flyout.Placement = PlacementMode.BottomEdgeAlignedLeft;
        flyout.ShowAt(MenuButton);
    }

    /// <summary>What a listed submenu holds as it opens where it opened: every tool window the open folder has, ticked
    /// while it is on the bar; the recent solutions, or, while they are not kept, that they aren't,
    /// greyed, saying where they are kept again; the solution windows open; the kinds Add's top makes where the Explorer's
    /// row is; or the frameworks of the project whose row it is.</summary>
    private IReadOnlyList<ListedItem> Listed(string submenu, ActionContext context) => submenu switch
    {
        MainMenu.ToolWindows => [.. Docking.ToolWindowRows.Of(Dock).Select(row => new ListedItem(row.Window.Title, row.Choose, row.OnBar) { Ticked = true, Keys = row.Window.Action })],
        MainMenu.RecentSolutions => RecentListedOnce is { } once ? [new ListedItem(Passenger.App.Welcome.WelcomeWords.RecentNotKeptTitle, () => { }) { WhyNot = once }]
            : [.. RecentListed().Select(RecentItem)],
        MainMenu.OpenSolutionWindows => SolutionWindows(),
        MainMenu.NewKinds => NewKinds(RowOf(context)),
        MainMenu.TargetFrameworks => RowFrameworks(RowOf(context)),
        _ => throw new UnreachableException($"No window lists a submenu called {submenu}"),
    };

    private NativeMenuItem NativeListed(ListedItem item) => new(NativeWords(item.Title.Shown))
    {
        // Its keys, which the system runs it by too, run its action wherever they are pressed.
        Command = new MenuCommand(item.Keys is { } keyed ? () => RunFromMenu(keyed) : item.Run),
        Gesture = item.Keys is { } keys ? actions!.MenuBarGesture(keys) : null,
        IsEnabled = item.WhyNot is null,
        ToolTip = (item.WhyNot ?? item.Tip)?.Shown,
        ToggleType = item.Toggles,
        IsChecked = item.Checked == true,
    };

    /// <summary>Words as a native menu's item shows them: the platform's menu (macOS's bar, a Linux desktop's global menu)
    /// takes a lone underscore for an access key's mark, so each of a name's is doubled to be shown.</summary>
    public static string NativeWords(string words) => words.Replace("_", "__", StringComparison.Ordinal);

    /// <summary>The lists that stand in a native menu's own place, filled again as it opens: what each held taken out, and
    /// what it holds now put in after a separator, those after it moving along.</summary>
    private void FillInline(NativeMenu menu, List<InlineList> lists)
    {
        int moved = 0;
        foreach (InlineList list in lists)
        {
            list.Start += moved;
            for (int i = 0; i < list.Count; i++)
            {
                menu.Items.RemoveAt(list.Start);
            }
            IReadOnlyList<ListedItem> items = Listed(list.Title, actions!.Context());
            List<NativeMenuItemBase> now = items.Count == 0 ? [] : [new NativeMenuItemSeparator(), .. Grouped<NativeMenuItemBase>(items, NativeListed, () => new NativeMenuItemSeparator())];
            for (int i = 0; i < now.Count; i++)
            {
                menu.Items.Insert(list.Start + i, now[i]);
            }
            moved += now.Count - list.Count;
            list.Count = now.Count;
        }
    }

    /// <summary>A menu item a list gives: its title, what choosing it does, and whether it is the one checked (null for a
    /// list that checks none).</summary>
    private sealed record ListedItem(Words Title, Action Run, bool? Checked = null)
    {
        /// <summary>Why it cannot be chosen, which greys it and is its tip; null where it can.</summary>
        public Words? WhyNot { get; init; }

        /// <summary>What its tip says while it can be chosen: where a recent solution is, its title telling it apart alone.</summary>
        public Words? Tip { get; init; }

        /// <summary>The action that does what choosing it does, whose keys it shows; null for one with none.</summary>
        public string? Keys { get; init; }

        /// <summary>Whether its check is a tick of its own, not the one in force among several.</summary>
        public bool Ticked { get; init; }

        public MenuItemToggleType Toggles => Checked is null ? MenuItemToggleType.None : Ticked ? MenuItemToggleType.CheckBox : MenuItemToggleType.Radio;

        /// <summary>What follows its title muted: what a .NET Framework target is chosen for.</summary>
        public Words? Detail { get; init; }

        /// <summary>Whether it begins a group of its own, a separator before it.</summary>
        public bool Apart { get; init; }
    }

    /// <summary>A list's items as a menu shows them, a separator before each that begins a group.</summary>
    private static IEnumerable<T> Grouped<T>(IReadOnlyList<ListedItem> items, Func<ListedItem, T> item, Func<T> separator)
    {
        foreach (ListedItem each in items)
        {
            if (each.Apart)
            {
                yield return separator();
            }
            yield return item(each);
        }
    }

    /// <summary>Where an inline list's items stand in their native menu, and how many there are.</summary>
    private sealed class InlineList(string title, int start)
    {
        public string Title { get; } = title;

        public int Start { get; set; } = start;

        public int Count { get; set; }
    }

    /// <summary>An entry of a menu in the window (the menu button's, a context menu): its action's title and one-key
    /// shortcut, or its chord where it has none, disabled where it cannot run in the context the menu opened in, and run
    /// there when chosen.</summary>
    private Control FlyoutEntry(MenuEntry entry, ActionContext context)
    {
        if (entry.IsSeparator)
        {
            return new Separator();
        }
        if (entry.IsListed)
        {
            MenuItem listed = new() { [ShownWords.HeaderProperty] = MainMenu.TitleOf(entry.Title!) };
            foreach (Control item in Grouped<Control>(Listed(entry.Title!, context), FlyoutListed, () => new Separator()))
            {
                listed.Items.Add(item);
            }
            ToolWindows.ListMenus.Grey(listed, listed.Items.Count > 0 ? null : WhyNoneListed(entry.Title!, context) ?? Refusals.NothingListed);
            return listed;
        }
        if (entry.Items is { } items)
        {
            MenuItem menu = new() { [ShownWords.HeaderProperty] = MainMenu.TitleOf(entry.Title!) };
            foreach (MenuEntry item in items)
            {
                if (item is { IsListed: true, Inline: true })
                {
                    IReadOnlyList<ListedItem> listed = Listed(item.Title!, context);
                    if (listed.Count > 0)
                    {
                        if (menu.Items.LastOrDefault() is not (null or Separator))
                        {
                            menu.Items.Add(new Separator());
                        }
                        foreach (Control each in Grouped<Control>(listed, FlyoutListed, () => new Separator()))
                        {
                            menu.Items.Add(each);
                        }
                    }
                    continue;
                }
                // A list that came to nothing leaves no line of its own.
                if (!item.IsSeparator || menu.Items.LastOrDefault() is not (null or Separator))
                {
                    menu.Items.Add(FlyoutEntry(item, context));
                }
            }
            return menu;
        }
        IdeAction action = actions![entry.Action!]!;
        MenuItem actionItem = ToolWindows.ListMenus.Does(new MenuItem { [ShownWords.HeaderProperty] = action.TitleWhere(context) }, action.Id);
        // Greyed, it says why on hover, as running it would (a library's Publish..., a project's tests).
        ToolWindows.ListMenus.Grey(actionItem, action.WhyNot(context));
        actions.ShowKeys(actionItem, action.Id);
        if (action.IsChecked is { } isChecked)
        {
            actionItem.ToggleType = MenuItemToggleType.CheckBox;
            actionItem.IsChecked = isChecked(context);
        }
        actionItem.Click += (_, _) => RunFromMenu(action.Id, context);
        return actionItem;
    }

    /// <summary>An item of a tool window's row menu (the Containers and Aspire windows'), its action's as the window's menus
    /// show it: its title there and keys, ticked while it is on, greyed with why while it cannot run, worked out each time
    /// the menu opens, and run there when chosen.</summary>
    private MenuItem RowMenuItem(string id) => RowMenuItem(id, null);

    /// <summary>The same for a window that asks its actions where it stands (DB Deck, on its chosen row), wherever the
    /// keys are as its menu opens.</summary>
    private MenuItem RowMenuItem(string id, Func<ActionContext>? where)
    {
        IdeAction action = actions![id]!;
        MenuItem item = new() { [ShownWords.HeaderProperty] = action.Title };
        actions.ShowKeys(item, action.Id);
        if (action.IsChecked is not null)
        {
            item.ToggleType = MenuItemToggleType.CheckBox;
        }
        item.AttachedToVisualTree += (_, _) =>
        {
            ActionContext context = where?.Invoke() ?? actions.Context();
            item[ShownWords.HeaderProperty] = action.TitleWhere(context);
            item.IsChecked = action.IsChecked?.Invoke(context) == true;
            ToolWindows.ListMenus.Grey(item, actions.WhyNot(action.Id, context));
        };
        item.Click += (_, _) => Request(action.Id, where?.Invoke());
        return item;
    }

    private MenuItem FlyoutListed(ListedItem listed)
    {
        MenuItem item = new()
        {
            [ShownWords.HeaderProperty] = listed.Title,
            ToggleType = listed.Toggles,
            IsChecked = listed.Checked == true,
        };
        if (listed.Detail is { } detail)
        {
            MenuChoice.Detailed(item, listed.Title, detail);
        }
        if (listed.Keys is { } keys)
        {
            actions!.ShowKeys(item, keys);
        }
        ToolWindows.ListMenus.Grey(item, listed.WhyNot);
        if (listed is { WhyNot: null, Tip: { } tip })
        {
            ShownWords.Set(item, ToolTip.TipProperty, tip);
        }
        item.Click += (_, _) => listed.Run();
        return item;
    }

    /// <summary>A menu item chosen: its action run where its keys would have gone, in the context its menu opened in when
    /// that is known. False when it cannot run there, which the status bar says. macOS's bar runs an item by its keys too, by
    /// which a tool window's hides it again; chosen there by hand it shows, whatever has the keys.</summary>
    public bool RunFromMenu(string action, ActionContext? context = null)
    {
        bool byKeys = context is null && !NativeMenus.ChosenByHand();
        context ??= actions!.Context();
        if (context is { InFileMenu: true, Focused: Visual at } && action != AppActions.CopyPath && Popups.Open is { } popup && popup.IsVisualAncestorOf(at))
        {
            // A file's menu in a popup's list: what it opens takes the popup's place.
            Popups.Close();
        }
        bool shows = !byKeys && Dock.Windows.Any(window => window.Action == action);
        if (!shows && context.Focused is Terminal.TerminalView terminal && actions!.MenuBarGesture(action) is { } keys
            && (!keys.KeyModifiers.HasFlag(KeyModifiers.Meta) || actions[action] is { InEditor: true }))
        {
            // The terminal takes every key but the IDE's Cmd ones; the menu only caught it on its way there.
            PressIn(terminal, keys);
            return true;
        }
        return Request(action, byKeys ? context.ForKeys() : context);
    }

    private static void PressIn(Terminal.TerminalView terminal, KeyGesture keys) =>
        terminal.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = keys.Key, KeyModifiers = keys.KeyModifiers, Source = terminal });

    /// <summary>The editing actions a text box with the keys (a search field, a dialog's) takes itself, as a native Edit menu
    /// sends them there.</summary>
    private static readonly Dictionary<string, Action<TextBox>> TextBoxEdits = new(StringComparer.Ordinal)
    {
        [EditorActions.Undo] = box => box.Undo(),
        [EditorActions.Redo] = box => box.Redo(),
        [EditorActions.Cut] = box => box.Cut(),
        [EditorActions.Copy] = box => box.Copy(),
        [EditorActions.Paste] = box => box.Paste(),
        [EditorActions.SelectAll] = box => box.SelectAll(),
    };

    /// <summary>The actions words to read and copy with the keys (a card's, a Markdown page's, a value in Details) take
    /// themselves: Copy their selection, and Select All.</summary>
    private static readonly Dictionary<string, Action<SelectableWords>> WordsEdits = new(StringComparer.Ordinal)
    {
        [EditorActions.Copy] = words => words.Copy(),
        [EditorActions.SelectAll] = words => words.SelectWhole(),
    };

    /// <summary>Why words with the keys refuse an action they take (<see cref="WordsEdits"/>): Copy with none selected.</summary>
    private static Words? WhyNotInWords(SelectableWords words, string action) =>
        action == EditorActions.Copy && string.IsNullOrEmpty(words.SelectedText) ? Refusals.NothingSelected : null;

    /// <summary>Runs an editing action on a text box, where it takes it (<see cref="TextBoxEdits"/>).</summary>
    private static bool Edit(TextBox box, string action)
    {
        if (!TextBoxEdits.TryGetValue(action, out Action<TextBox>? edit))
        {
            return false;
        }
        edit(box);
        return true;
    }

    /// <summary>A menu item's command: runs its action; whether it can is the item's IsEnabled, set as its menu opens.</summary>
    private sealed class MenuCommand(Action run) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run();
    }
}
