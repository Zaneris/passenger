using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.ToolWindows;

/// <summary>Every menu's items, made one way wherever a menu opens (a list's right-click menu, a widget's, a gutter mark's):
/// an item shows only the keys the keymap in force gives its action (<see cref="Keyed"/>) or those its list's row does it
/// by (<see cref="Open"/>, <see cref="Source"/>, <see cref="Edit"/>, <see cref="Remove"/>, through <see cref="ListKeys"/>),
/// never keys written beside it; one greyed says why in its tip (<see cref="Grey"/>); a group's heading and words in place
/// of items are words, never a command (<see cref="Heading"/>, <see cref="Notice"/>). A list's menu is made again for the
/// row chosen as the choice moves (<see cref="Attach"/>).</summary>
public static class ListMenus
{
    /// <summary>F4's item in every list: what goes to the row's place in the code or the file.</summary>
    public static Words GoToSource => SharedWords.GoToSource;

    /// <summary>Gives a list a right-click menu for its chosen row, so a right-click or the menu key finds it ready, and none
    /// with nothing to offer. One open stays as it opened while the list is read again (its rows made anew, the same one
    /// chosen), and is made again as it closes. A list's ends in what can be done with the files
    /// its rows name, then Copy of what the rows chosen name, with its keys (<see cref="ListKeys.Copied"/>), the one place each is offered.</summary>
    /// <returns>What makes it again, for a list whose chosen row comes to stand for another with no change of its choice.</returns>
    public static Action Attach(SelectingItemsControl list, Func<IReadOnlyList<Control>> items)
    {
        Own(list);
        void Make()
        {
            if (list.ContextMenu is { IsOpen: true })
            {
                return;
            }
            IReadOnlyList<Control> made = WithCopy(list, WithFile(list, items()));
            ContextMenu? menu = made.Count == 0 ? null : new ContextMenu { ItemsSource = made };
            if (menu is not null)
            {
                menu.Closed += (_, _) => Make();
            }
            list.ContextMenu = menu;
        }
        list.SelectionChanged += (_, _) => Make();
        // A row chosen before the list was shown had no window to ask what can be done with its file.
        list.AttachedToVisualTree += (_, _) => Make();
        Make();
        return Make;
    }

    /// <summary>The lists whose menu is given, by <see cref="Attach"/> or by their owner (<see cref="Own"/>).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SelectingItemsControl, object> owned = [];

    /// <summary>Says that a list's menu is its owner's to open, which offers Copy itself.</summary>
    public static void Own(SelectingItemsControl list) => owned.AddOrUpdate(list, list);

    /// <summary>Gives a list with no menu of its own one with Copy alone.</summary>
    internal static void AttachWhereNone(ListBox list)
    {
        if (list.ContextMenu is null && !owned.TryGetValue(list, out _))
        {
            Attach(list, () => []);
        }
    }

    /// <summary>A list's own items, then what can be done with the files its chosen rows name (<see cref="ListActs.Files"/>) but for what
    /// stands among its own.</summary>
    private static IReadOnlyList<Control> WithFile(SelectingItemsControl list, IReadOnlyList<Control> items) =>
        list is not ListBox rows || ListKeys.FilesOf(rows) is not { } files || MainWindow.FileItems(rows, files, ActionsOf(items)) is not { Count: > 0 } file ? items
        : [.. items, .. items.Count > 0 ? (Control[])[new Separator()] : [], .. file];

    private static IReadOnlyList<Control> WithCopy(SelectingItemsControl list, IReadOnlyList<Control> items) =>
        list is not ListBox { SelectedIndex: >= 0 } rows || (ListKeys.CopyTitle(rows) == SharedWords.CopyPath && ListKeys.FilesOf(rows) is { Count: > 0 }) ? items
        : [.. items, .. items.Count > 0 ? (Control[])[new Separator()] : [], Keyed(ListKeys.CopyTitle(rows), EditorActions.Copy, () => ListKeys.Copy(rows))];

    /// <summary>Places a menu the menu key (Shift+F10) opens under what has the keys (a list's chosen row), where one a
    /// right-click opens stands at the pointer. Gives what puts it back where it stood, run as it closes too.</summary>
    public static Action PlaceForKeys(ContextMenu menu, Control at)
    {
        (PlacementMode Placement, Control? Target) was = (menu.Placement, menu.PlacementTarget);
        bool back = false;
        menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
        menu.PlacementTarget = at;
        menu.Closed += Closed;
        return Back;

        void Closed(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Back();

        void Back()
        {
            if (!back)
            {
                back = true;
                menu.Closed -= Closed;
                (menu.Placement, menu.PlacementTarget) = was;
            }
        }
    }

    /// <summary>An item, greyed while <paramref name="whyNot"/> says why it cannot run, which its tip says; with
    /// <paramref name="icon"/> (a key of <see cref="IconKeys"/>), that icon before its words.</summary>
    public static MenuItem Item(Words header, Action run, Words? whyNot = null, string? icon = null)
    {
        MenuItem item = new() { [ShownWords.HeaderProperty] = header };
        if (icon is not null)
        {
            item.Icon = Glyph(icon);
        }
        Grey(item, whyNot);
        item.Click += (_, _) => run();
        return item;
    }

    /// <summary>The action of the editor's or the window's an item does, by its id, however its place words or runs it; none for an item
    /// of its place's alone. What says that no command stands twice in one menu.</summary>
    private static readonly AttachedProperty<string?> ActionProperty = AvaloniaProperty.RegisterAttached<MenuItem, string?>("Action", typeof(ListMenus));

    public static string? ActionOf(MenuItem item) => item.GetValue(ActionProperty);

    /// <summary>Says which action an item does (<see cref="ActionOf"/>).</summary>
    public static MenuItem Does(MenuItem item, string action)
    {
        item.SetValue(ActionProperty, action);
        return item;
    }

    /// <summary>The actions a menu's items do, its submenus' as far as they are made.</summary>
    public static IReadOnlyList<string> ActionsOf(IEnumerable<object?> items) =>
        [.. items.OfType<MenuItem>().SelectMany(item => (IEnumerable<string?>)[ActionOf(item), .. ActionsOf(item.Items)]).OfType<string>()];

    /// <summary>An item that runs an action of the editor's or the window's its place's own way, with the keys the keymap in
    /// force gives that action.</summary>
    public static MenuItem Keyed(Words header, string action, Action run, Words? whyNot = null) => KeysOf(Item(header, run, whyNot), action);

    /// <summary>What Enter and a double click do on a list's row (<see cref="ListActs.Open"/>), in the list's words for it, or an action's
    /// (<paramref name="action"/>).</summary>
    public static MenuItem Open(Words header, Action run, Words? whyNot = null, string? action = null)
    {
        MenuItem item = Act(header, ListKeys.OpenKey, run, whyNot);
        return action is null ? item : Does(item, action);
    }

    /// <summary>What F4 does on a list's row (<see cref="ListActs.Source"/>): <see cref="GoToSource"/> in every list.</summary>
    public static MenuItem Source(Action run, Words? whyNot = null) => Act(GoToSource, ListKeys.SourceKey, run, whyNot);

    /// <summary>What F2 does on a list's row (<see cref="ListActs.Edit"/>), in the list's words for it.</summary>
    public static MenuItem Edit(Words header, Action run, Words? whyNot = null) => Act(header, ListKeys.EditKey, run, whyNot);

    /// <summary>What Delete does on a list's row (<see cref="ListActs.Remove"/>), in the list's words for it.</summary>
    public static MenuItem Remove(Words header, Action run, Words? whyNot = null) => Act(header, ListKeys.RemoveKey, run, whyNot);

    private static MenuItem Act(Words header, Key key, Action run, Words? whyNot) => OnKey(Item(header, run, whyNot), key);

    /// <summary>Shows on an item made elsewhere (an action's) the list's key that does what it does on the chosen row: Enter
    /// (<see cref="ListKeys.OpenKey"/>), F2 or Delete.</summary>
    public static MenuItem OnKey(MenuItem item, Key key)
    {
        item.InputGesture = new KeyGesture(key);
        return item;
    }

    /// <summary>An item turning something on or off, ticked while it is on, greyed as <see cref="Item"/> is; with
    /// <paramref name="icon"/>, that icon before its words; with <paramref name="action"/>, the keys the keymap gives the
    /// action it runs, as <see cref="Keyed"/>'s.</summary>
    public static MenuItem Toggle(Words header, bool on, Action<bool> turn, Words? whyNot = null, string? icon = null, string? action = null)
    {
        MenuItem item = Item(header, () => turn(!on), whyNot, icon);
        item.ToggleType = MenuItemToggleType.CheckBox;
        item.IsChecked = on;
        return action is null ? item : KeysOf(item, action);
    }

    /// <summary>A submenu of items.</summary>
    public static MenuItem Sub(Words header, params IEnumerable<Control> items) => new() { [ShownWords.HeaderProperty] = header, ItemsSource = items.ToArray() };

    /// <summary>A submenu whose items are made as it first opens (<see cref="MadeOnOpen"/>): a remote's branches.</summary>
    public static MenuItem Sub(Words header, Func<IReadOnlyList<Control>> made) => MadeOnOpen(new MenuItem { [ShownWords.HeaderProperty] = header }, made);

    /// <summary>Gives <paramref name="item"/> a submenu whose items are made as it first opens, so one whose submenu stays shut
    /// costs nothing: a stand-in until then shows it opens one, which a click or Enter opens.</summary>
    public static MenuItem MadeOnOpen(MenuItem item, Func<IReadOnlyList<Control>> items)
    {
        item.ItemsSource = (Control[])[new Separator()];
        bool made = false;
        item.SubmenuOpened += (_, e) =>
        {
            if (e.Source == item && !made)
            {
                made = true;
                item.ItemsSource = items();
            }
        };
        return item;
    }

    /// <summary>The heading over a group of a menu's items (a list of branches, of solutions): words at the caption's step,
    /// muted, which the keys and the pointer pass over, and a screen reader hears as a heading.</summary>
    public static MenuItem Heading(Words words)
    {
        MenuItem item = new() { [ShownWords.HeaderProperty] = words, IsEnabled = false, Classes = { StyleClasses.MenuHeading, StyleClasses.Caption } };
        AutomationProperties.SetHeadingLevel(item, 1);
        return item;
    }

    /// <summary>Words a menu says in place of the items it has none of, or of what they lack (Git is not installed, no
    /// executable projects): muted, wrapping in the menu's width as every wrapping words do, which the keys and the pointer
    /// pass over, named by its words to a screen reader.</summary>
    public static MenuItem Notice(Words words) => new()
    {
        Header = new WrappingWords { [ShownWords.TextProperty] = words },
        [ShownWords.NameProperty] = words,
        IsEnabled = false,
        Classes = { StyleClasses.MenuNotice },
    };

    /// <summary>Greys an item while it cannot run, its tip saying why (<paramref name="whyNot"/>); null enables it again.</summary>
    public static void Grey(MenuItem item, Words? whyNot)
    {
        item.IsEnabled = whyNot is null;
        ShownWords.Set(item, ToolTip.TipProperty, whyNot);
    }

    private static MenuItem KeysOf(MenuItem item, string action)
    {
        ActionRegistry.ShowKeys(item, AppActions.Keymap(), AppActions.KeysIn(action));
        return Does(item, action);
    }

    private static PathIcon Glyph(string icon)
    {
        PathIcon glyph = new();
        glyph.Bind(PathIcon.DataProperty, glyph.GetResourceObservable(icon));
        return glyph;
    }
}
