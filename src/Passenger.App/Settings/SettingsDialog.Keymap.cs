using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>Settings' Keymap page: the keymap chosen at its top (Visual Studio's, VS Code's, IntelliJ IDEA's or Emacs's), Import
/// Keymap… for a Rider or IntelliJ IDEA keymap, then every action a list's row, its name cut short before its shortcuts,
/// which stand in a column of their own at every width, each in a box (a chord as "⌘K, ⌘C"), an action the person changed
/// in the modified colour, its mouse shortcuts after its keys ("⌥Click"). An action's Edit Shortcuts menu (a double click,
/// Enter, a right-click or its button) has Add Keyboard Shortcut, Add Mouse Shortcut, a Remove for each shortcut and Reset
/// Shortcuts; Find Actions by Shortcut keeps only the actions a keystroke or chord pressed into it starts.</summary>
public sealed partial class SettingsDialog
{
    /// <summary>What the keymap in force does with a keystroke, as Settings names it beside Vim mode's Ctrl keys: the
    /// action's title, the chords it begins, or nothing.</summary>
    public static Words KeymapDoes(ActionRegistry actions, Keystroke stroke) =>
        actions.Keymap.ActionFor(new Shortcut(stroke)) is { } id ? actions[id]?.Title ?? Words.Verbatim(id)
            : actions.Keymap.StartsChord(stroke) ? SettingsWords.KeymapChordsItBegins : SettingsWords.KeymapNothing;

    /// <summary>Each action the Keymap page lists, by its id.</summary>
    private readonly Dictionary<string, KeymapAction> keymapActions = [];
    private readonly DockPanel keymapHeader = new() { Margin = new Thickness(0, 0, 0, Gaps.Wide) };
    private readonly TextBlock keymapNote = new WrappingWords { IsVisible = false, Classes = { StyleClasses.Muted } };

    /// <summary>What the page is for, first under its heading, above the keymap's choice and the find that stay put as the
    /// actions scroll.</summary>
    private readonly TextBlock keymapAbout = MutedText.Wrapped(SettingsWords.KeymapPageAbout);
    private readonly ShortcutPanel filterKeys = new(SettingsWords.SecondStroke);
    private readonly FilterChip filterChip = new(SettingsWords.ClearFiltering);
    private readonly Popup findPopup = new() { Placement = PlacementMode.BottomEdgeAlignedRight, IsLightDismissEnabled = true };
    private readonly Dictionary<KeymapPreset, Keymap> defaults = [];
    private Shortcut? shortcutFilter;

    /// <summary>The keymaps Settings offers, in its order.</summary>
    public static readonly KeymapPreset[] KeymapChoices = [KeymapPreset.VisualStudio, KeymapPreset.VSCode, KeymapPreset.IntelliJ, KeymapPreset.Emacs];

    /// <summary>The actions' list's columns, over its rows' words: each action's name, and its
    /// shortcuts (room for three side by side, more wrapping under them) with its Edit Shortcuts at the column's end.</summary>
    private readonly ColumnTitles keymapTitles = ColumnTitles.Of("*,232", [SettingsWords.ActionColumn, SettingsWords.ShortcutsColumn], ColumnTitles.OverList, cell: 0);

    /// <summary>The actions a search keeps, in the page's order, as tall as its rows: the page scrolls it with its settings.</summary>
    private readonly ListBox keymapList = new() { Name = "KeymapActions", Classes = { StyleClasses.Tree } };

    /// <summary>How many rows the actions' list has made, those in sight alone.</summary>
    private int keymapRowsMade;

    /// <summary>The actions' list, its titles over its rows, after the page's settings.</summary>
    private readonly StackPanel keymapTable = new();

    /// <summary>The keymap drop-down at the Keymap page's top: the keymap the person's keys follow, their own shortcuts
    /// kept over each apart.</summary>
    public ComboBox KeymapChoice { get; } = new FormDropDown { Name = "KeymapChoice" };

    /// <summary>Find Actions by Shortcut, the magnifier over a keyboard at the Keymap page's top.</summary>
    public Button FindByShortcut { get; } = ToolButtons.Give(new Button(), KeyboardSearch(), SettingsWords.FindActionsByShortcut, keys: true);

    /// <summary>Import Keymap… at the Keymap page's top: a Rider or IntelliJ IDEA keymap, previewed, then put over the
    /// working copy until OK or Apply.</summary>
    public Button ImportKeymap { get; } = new() { Name = "ImportKeymap", [ShownWords.ContentProperty] = ImportWords.ImportKeymap };

    /// <summary>Find Actions by Shortcut's popup: the keystrokes the page is narrowed to.</summary>
    public ShortcutPanel FindShortcut => filterKeys;

    /// <summary>The x on the shortcut the page is narrowed to (Clear Filtering).</summary>
    public Button ClearFiltering => filterChip.Clear;

    /// <summary>The shortcut the Keymap page is narrowed to, or null while it lists every action.</summary>
    public Shortcut? ShortcutFilter => shortcutFilter;

    /// <summary>The chosen keymap with nothing of the person's: what Reset Shortcuts gives back.</summary>
    private Keymap Defaults => defaults.TryGetValue(Working.Keymap, out Keymap? made) ? made
        : defaults[Working.Keymap] = AppActions.Keymap(Working.Keymap, new Dictionary<string, string[]>());

    /// <summary>The chosen keymap with the person's shortcuts over it, as the options now stand, made once for each.</summary>
    private Keymap Current => keymapNow is { } made && ReferenceEquals(made.Of, Working) ? made.Keymap : (keymapNow = (Working, AppActions.Keymap(Working))).Value.Keymap;

    private (AppSettings Of, Keymap Keymap)? keymapNow;

    /// <summary>The list of the page's actions, whose menu is its chosen action's Edit Shortcuts.</summary>
    public ListBox KeymapList => keymapList;

    /// <summary>An action's row as the Keymap page lists it, scrolled into view.</summary>
    public ListBoxItem KeymapRow(string action)
    {
        keymapList.ScrollIntoView(keymapActions[action]);
        keymapList.UpdateLayout();
        return keymapList.ContainerFromItem(keymapActions[action]) as ListBoxItem ?? throw new InvalidOperationException(action);
    }

    /// <summary>The shortcuts an action's row shows, as it writes them; out of sight, those it would.</summary>
    public IReadOnlyList<string> ShortcutsShown(string action) => RowInSight(action) is { } row
        ? [.. KeysOf(row).Children.OfType<Border>().Select(b => ((TextBlock)b.Child!).Text ?? string.Empty)] : [.. keymapActions[action].Shown.Select(w => w.Shown)];

    /// <summary>Whether an action's row shows it in the colour of one whose shortcuts the person changed, or would, out of
    /// sight.</summary>
    public bool ShowsChanged(string action) => RowInSight(action) is { } row ? row.Children[0].Classes.Contains(StyleClasses.Changed) : IsChanged(action, Current);

    private Panel? RowInSight(string action) => (keymapList.ContainerFromItem(keymapActions[action]) as ListBoxItem)?.Presenter?.Child as Panel;

    /// <summary>A row's shortcuts, beside its button in its second column.</summary>
    private static WrapPanel KeysOf(Panel row) => ((Panel)row.Children[1]).Children.OfType<WrapPanel>().Single();

    /// <summary>Gives an action exactly these shortcuts and mouse shortcuts (keymap notation, "meta shift K", "alt button1");
    /// none unbinds it. Each other action's shortcut one clashes with (<see cref="Keymap.Conflicts"/>,
    /// <see cref="Keymap.Conflict"/>) is taken from it, and the page says so.</summary>
    public void Rebind(string action, params string[] shortcuts)
    {
        Dictionary<string, string[]> next = Taken(Current, action, [.. shortcuts.Where(s => !MouseShortcut.IsMouse(s)).Select(Shortcut.Parse)],
            [.. shortcuts.Where(MouseShortcut.IsMouse).Select(MouseShortcut.Parse)], keepDefaults: false, out List<Words> taken);
        next[action] = shortcuts;
        Working = Working.WithOwnShortcuts(next);
        ShowShortcuts();
        Say(taken);
    }

    /// <summary>Reset Shortcuts: an action's shortcuts back as the keymap has them, each taken back from an action the
    /// person gave it to.</summary>
    public void ResetShortcuts(string action)
    {
        Dictionary<string, string[]> next = Taken(Current, action, Defaults.ShortcutsFor(action), Defaults.MouseShortcutsFor(action), keepDefaults: true, out List<Words> taken);
        next.Remove(action);
        Working = Working.WithOwnShortcuts(next);
        ShowShortcuts();
        Say(taken);
    }

    /// <summary>Add Keyboard Shortcut: the Keyboard Shortcut dialog, then, when the shortcut is already assigned to
    /// other actions, its warning, whose Remove takes it from them and whose Cancel keeps the keymap as it was. It
    /// offers no Keep: a shortcut here runs one action, and a chord's first key bound alone would run before
    /// it.</summary>
    public async Task AddKeyboardShortcut(string action)
    {
        Keymap current = Current;
        KeyboardShortcutDialog dialog = new(TitleOf(action), Where(action), shortcut =>
            [.. current.Conflicts(action, shortcut).Select(c => c.Action).Distinct().Select(id => (TitleOf(id), Where(id)))]);
        if (await dialog.ShowDialog<Shortcut?>(this) is not { } chosen)
        {
            return;
        }
        if (current.ShortcutsFor(action).Contains(chosen))
        {
            return;
        }
        if (current.Conflicts(action, chosen).Count > 0 && !await new ConfirmDialog(SettingsWords.Warning, SettingsWords.ShortcutConflict, SettingsWords.Remove) { Lasting = false }.ShowDialog<bool>(this))
        {
            return;
        }
        Rebind(action, [.. Own(current, action), chosen.Notation()]);
    }

    /// <summary>Add Mouse Shortcut: the Mouse Shortcut dialog, then, when the gesture runs another action, the warning
    /// a key's conflict has, whose Remove takes it from that action and whose Cancel keeps the keymap as it was.</summary>
    public async Task AddMouseShortcut(string action)
    {
        Keymap current = Current;
        MouseShortcutDialog dialog = new(TitleOf(action), Where(action), gesture =>
            current.Conflict(action, gesture) is { } other ? [(TitleOf(other), Where(other))] : []);
        if (await dialog.ShowDialog<MouseShortcut?>(this) is not { } chosen)
        {
            return;
        }
        if (current.MouseShortcutsFor(action).Contains(chosen))
        {
            return;
        }
        if (current.Conflict(action, chosen) is not null && !await new ConfirmDialog(SettingsWords.Warning, SettingsWords.ShortcutConflict, SettingsWords.Remove) { Lasting = false }.ShowDialog<bool>(this))
        {
            return;
        }
        Rebind(action, [.. Own(current, action), chosen.Notation()]);
    }

    /// <summary>An action's shortcuts and mouse shortcuts in a keymap, as the person's keymap keeps them.</summary>
    private static IEnumerable<string> Own(Keymap keymap, string action) =>
        [.. keymap.ShortcutsFor(action).Select(s => s.Notation()), .. keymap.MouseShortcutsFor(action).Select(g => g.Notation())];

    /// <summary>What an action's row shows of it: its shortcuts, then its mouse shortcuts.</summary>
    private static Words[] ShownOf(Keymap keymap, string action) =>
        [.. keymap.ShortcutsFor(action).Select(KeyWords.Of), .. keymap.MouseShortcutsFor(action).Select(KeyWords.Of)];

    /// <summary>An action's name as the page and its dialogs say it: the IDE's, else the editor's for its mouse's own.</summary>
    private Words TitleOf(string id) => actions[id]?.Title ?? EditorActions.Gestures.FirstOrDefault(g => g.Id == id).Title ?? Words.Verbatim(id);

    /// <summary>The Keymap page: its header (the keymap, Find Actions by Shortcut) and every action in its list, each found by a
    /// search from its words.</summary>
    private void AddKeymap()
    {
        AddKeymapHeader();
        Keymap current = Current;
        foreach (IdeAction action in actions.All.OrderBy(a => a.Title.Shown, Collation.Shown))
        {
            Words[] shown = ShownOf(current, action.Id);
            keymapActions[action.Id] = new KeymapAction(action, AddListed(action.Title, RowWords(action, shown), action.Id), shown);
        }
        ReusedRows.Use(keymapList, KeymapRowView);
        ListKeys.Act(keymapList, new ListActs { Open = () => MenuKeys.Open(keymapList.ContainerFromIndex(keymapList.SelectedIndex)) });
        ContextMenu menu = new();
        menu.Opening += (_, e) =>
        {
            if (keymapList.SelectedItem is KeymapAction chosen)
            {
                FillEditShortcuts(chosen.Action.Id, menu);
            }
            else
            {
                e.Cancel = true;
            }
        };
        keymapList.ContextMenu = menu;
        // Tab gives the keys to a row without choosing it, where every key here is the chosen row's.
        keymapList.GotFocus += (_, e) =>
        {
            if (keymapList.SelectedItem is null && e.Source is ListBoxItem row)
            {
                keymapList.SelectedItem = keymapList.ItemFromContainer(row);
            }
        };
        ShownWords.Follow(this, SortKeymap);
    }

    /// <summary>An action's row: its name, then its shortcuts, each in its box, with Edit Shortcuts at their column's end.</summary>
    private Control KeymapRowView()
    {
        keymapRowsMade++;
        TextBlock title = new() { Margin = new Thickness(0, 0, Gaps.Normal, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        WrapPanel keys = new() { VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetLabeledBy(keys, title);
        // A glyph's button inside the row it acts on, so the row stands a list's row high.
        Button edit = ToolButtons.Small(IconKeys.More, SettingsWords.EditShortcuts);
        edit.Focusable = false;
        edit.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(edit, Dock.Right);
        Grid row = keymapTitles.Growing(title, new DockPanel { HorizontalSpacing = Gaps.Normal, Children = { edit, keys } });
        edit.Click += (_, _) =>
        {
            keymapList.SelectedItem = row.DataContext;
            OpenEditShortcuts(edit);
        };
        return row.Showing<KeymapAction>(listed =>
        {
            ShownWords.Set(title, TextBlock.TextProperty, listed.Action.Title);
            title.Classes.Set(StyleClasses.Changed, IsChanged(listed.Action.Id, Current));
            keys.Children.Clear();
            keys.Children.AddRange(listed.Shown.Select(KeyBox));
            // Each shortcut a clause of its own, as a chord's keys have a comma between them.
            ShownWords.Set(row, AutomationProperties.NameProperty, listed.Shown.Length == 0 ? null : Clauses.Beside(listed.Action.Title, listed.Shown.Aggregate(Clauses.Then)));
        });
    }

    /// <summary>Lists the actions kept, the one chosen staying chosen where it is among them; whether there is any.</summary>
    private bool ListActions(IReadOnlyList<string> kept)
    {
        KeymapAction[] listed = [.. kept.Select(id => keymapActions[id])];
        if (listed.Length > 0 && !(keymapList.ItemsSource as KeymapAction[] ?? []).SequenceEqual(listed))
        {
            object? chosen = keymapList.SelectedItem;
            keymapList.ItemsSource = listed;
            keymapList.SelectedItem = listed.FirstOrDefault(l => l == chosen);
        }
        return listed.Length > 0;
    }

    /// <summary>The search over the pages says what it finds: on the Keymap page an action, by its name or a shortcut.</summary>
    private void SaySearch()
    {
        Words finds = Page == KeymapPage ? SettingsWords.SearchKeymap : SettingsWords.SearchSettings;
        ShownWords.Set(search, TextBox.PlaceholderTextProperty, finds);
        ShownWords.SetName(search, finds);
    }

    /// <summary>The actions' rows put in their names' order in the language now in force, on the page where it shows.</summary>
    private void SortKeymap()
    {
        Option[] sorted = [.. options.Where(o => o.Action is not null).OrderBy(o => TitleOf(o.Action!).Shown, Collation.Shown)];
        int next = 0;
        for (int i = 0; i < options.Count; i++)
        {
            if (options[i].Action is not null)
            {
                options[i] = sorted[next++];
            }
        }
        if (Page == KeymapPage)
        {
            ShowPage();
        }
    }

    /// <summary>Import Keymap…: a found or picked Rider or IntelliJ IDEA keymap, previewed, then put over the working
    /// copy. Cancel leaves the working copy as it was.</summary>
    public async Task ImportKeymapAsync()
    {
        if (await KeymapImportAsk.AskAsync(this, TitleOf) is not { } plan)
        {
            return;
        }
        Change(s => KeymapImport.Applied(s, plan));
        KeymapChoice.SelectedIndex = Array.IndexOf(KeymapChoices, Working.Keymap);
        ShowShortcuts();
        Filter();
    }

    /// <summary>The keymap drop-down: another keymap shows its own shortcuts with the person's kept over it, and Reset
    /// Shortcuts gives back its own; what the person set over the one left stays, for when it is chosen
    /// again.</summary>
    private void ChooseKeymap(KeymapPreset chosen)
    {
        if (chosen == Working.Keymap)
        {
            return;
        }
        Change(s => s with { Keymap = chosen });
        Say([]);
        ShowShortcuts();
        if (shortcutFilter is null)
        {
            // The search runs again over the new keymap's shortcuts.
            Filter();
        }
    }

    /// <summary>A shortcut as the Keymap page shows it, in a box of its own, which the first start's keymaps show too.</summary>
    public static Border KeyBox(Words keys)
    {
        Border box = new()
        {
            Classes = { StyleClasses.Box },
            Padding = new Thickness(Gaps.Small, 0),
            Margin = new Thickness(0, Gaps.Hair, Gaps.Tight, Gaps.Hair),
            // Wrapped after a chord's first key where a narrow place has no room for both.
            Child = new WrappingWords { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = keys, VerticalAlignment = VerticalAlignment.Center },
        };
        box.Bind(Border.BackgroundProperty, box.GetResourceObservable(TokenKeys.Selected));
        return box;
    }

    /// <summary>Whether a search's words find the keymap's choice at the Keymap page's top.</summary>
    private static bool FindsKeymapChoice(string[] words) => words.Length > 0
        && words.All(w => WordsMatch.Finds(SettingsWords.KeymapWords.English, w) || WordsMatch.Finds(SettingsWords.KeymapWords.Shown, w)
            || WordsMatch.Finds(ImportWords.ImportKeymap.English, w) || WordsMatch.Finds(ImportWords.ImportKeymap.Shown, w)
            || KeymapChoices.Any(k => WordsMatch.Finds(DefaultKeymaps.NameOf(k), w)));

    /// <summary>What a search finds an action's row by beside its title: its group and shortcuts as shown.</summary>
    private static Words RowWords(IdeAction action, IReadOnlyList<Words> shown) => SettingsWords.KeymapRowWords(action.Group, Words.Joined(" ", shown));

    private void AddKeymapHeader()
    {
        keymapTable.Children.AddRange([keymapTitles, keymapList]);
        KeymapChoice.ItemsSource = KeymapChoices.Select(DefaultKeymaps.NameOf).ToArray();
        KeymapChoice.SelectedIndex = Array.IndexOf(KeymapChoices, Working.Keymap);
        ShownWords.SetName(KeymapChoice, SettingsWords.KeymapPage);
        KeymapChoice.HorizontalAlignment = HorizontalAlignment.Left;
        KeymapChoice.SelectionChanged += (_, _) => ChooseKeymap(KeymapChoices[Math.Max(0, KeymapChoice.SelectedIndex)]);

        FindByShortcut.Click += (_, _) => findPopup.IsOpen = true;
        ImportKeymap.Click += (_, _) => IdeErrors.Observe(ImportKeymapAsync());
        filterChip.Cleared += (_, _) => ClearShortcutFilter();

        TextBlock title = new() { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = SettingsWords.FindShortcut };
        Border popup = new()
        {
            Width = PopupFrame.Narrow,
            Padding = PopupFrame.Inset,
            Classes = { StyleClasses.Popup },
            Child = new StackPanel { Spacing = Gaps.Normal, Children = { title, filterKeys } },
        };
        PopupFrame.HoldKeys(popup);
        popup.AddHandler(KeyDownEvent, (_, e) =>
        {
            // Escape, and Enter once a keystroke is in, close it; the shortcut stays the filter.
            if (e.KeyModifiers == KeyModifiers.None && e.Key is Key.Escape or Key.Enter)
            {
                findPopup.IsOpen = false;
                e.Handled = true;
            }
        });
        findPopup.Child = popup;
        findPopup.PlacementTarget = FindByShortcut;
        findPopup.Opened += (_, _) => Dispatcher.UIThread.Post(() => filterKeys.First.Focus(), DispatcherPriority.Loaded);
        filterKeys.Changed += (_, _) => FilterByShortcut(filterKeys.Shortcut);

        ShrinkingRow.SetKeepsWidth(FindByShortcut, true);
        ShrinkingRow.SetKeepsWidth(ImportKeymap, true);
        ShrinkingRow tools = new() { Spacing = Gaps.Small, VerticalAlignment = VerticalAlignment.Top, Children = { filterChip, ImportKeymap, FindByShortcut } };
        StackPanel named = new()
        {
            Spacing = Gaps.Tight,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { KeymapChoice, keymapNote },
        };
        DockPanel.SetDock(tools, Dock.Right);
        DockPanel.SetDock(findPopup, Dock.Right);
        DockPanel.SetDock(keymapAbout, Dock.Top);
        keymapAbout.Margin = new Thickness(0, 0, 0, Gaps.Wide);
        keymapHeader.Children.Add(keymapAbout);
        keymapHeader.Children.Add(findPopup);
        keymapHeader.Children.Add(tools);
        keymapHeader.Children.Add(named);
    }

    /// <summary>Edit Shortcuts: Add Keyboard Shortcut and Add Mouse Shortcut, a Remove for each shortcut and mouse shortcut
    /// (and Remove All Shortcuts past two), and Reset Shortcuts once they differ from the keymap's. The keymap binds keys
    /// and gestures alone, so it offers no abbreviation.</summary>
    private void FillEditShortcuts(string action, ContextMenu menu)
    {
        Keymap current = Current;
        List<(Words Shown, string Notation)> own = [.. current.ShortcutsFor(action).Select(s => (KeyWords.Of(s), s.Notation())),
            .. current.MouseShortcutsFor(action).Select(g => (KeyWords.Of(g), g.Notation()))];
        List<Control> items =
        [
            ToolWindows.ListMenus.Item(SettingsWords.AddKeyboardShortcut, () => IdeErrors.Observe(AddKeyboardShortcut(action))),
            ToolWindows.ListMenus.Item(SettingsWords.AddMouseShortcut, () => IdeErrors.Observe(AddMouseShortcut(action))),
        ];
        if (own.Count > 0)
        {
            items.Add(new Separator());
            items.AddRange(own.Select(shortcut => ToolWindows.ListMenus.Item(SettingsWords.RemoveShortcut(shortcut.Shown), () => Rebind(action, [.. own.Where(o => o != shortcut).Select(o => o.Notation)]))));
        }
        if (own.Count > 2)
        {
            items.Add(new Separator());
            items.Add(ToolWindows.ListMenus.Item(SettingsWords.RemoveAllShortcuts, () => Rebind(action)));
        }
        if (IsChanged(action, current))
        {
            items.Add(new Separator());
            items.Add(ToolWindows.ListMenus.Item(SettingsWords.ResetShortcuts, () => ResetShortcuts(action)));
        }
        menu.ItemsSource = items;
    }

    /// <summary>The chosen action's Edit Shortcuts menu, under its row's ⋮ until it closes, as a menu opens only on the control
    /// it belongs to, the list.</summary>
    private void OpenEditShortcuts(Control at)
    {
        ContextMenu menu = keymapList.ContextMenu!;
        FillEditShortcuts(((KeymapAction)keymapList.SelectedItem!).Action.Id, menu);
        ToolWindows.ListMenus.PlaceForKeys(menu, at);
        menu.Open(keymapList);
    }

    /// <summary>The shortcuts a change gives the other actions: each one's list without the shortcuts and mouse
    /// shortcuts that clash with these, or, keeping defaults, without only those the person gave it. What was taken is
    /// said in words.</summary>
    private Dictionary<string, string[]> Taken(Keymap from, string action, IEnumerable<Shortcut> shortcuts, IEnumerable<MouseShortcut> gestures, bool keepDefaults,
        out List<Words> taken)
    {
        Dictionary<string, (List<Shortcut> Keys, List<MouseShortcut> Gestures)> left = [];
        List<Words> said = [];
        foreach (Shortcut shortcut in shortcuts)
        {
            foreach ((string other, Shortcut theirs) in from.Conflicts(action, shortcut))
            {
                if ((!keepDefaults || !Defaults.ShortcutsFor(other).Contains(theirs)) && Left(other).Keys.Remove(theirs))
                {
                    said.Add(SettingsWords.ShortcutWasOthers(KeyWords.Of(theirs), TitleOf(other)));
                }
            }
        }
        foreach (MouseShortcut gesture in gestures)
        {
            if (from.Conflict(action, gesture) is { } other && (!keepDefaults || !Defaults.MouseShortcutsFor(other).Contains(gesture)) && Left(other).Gestures.Remove(gesture))
            {
                said.Add(SettingsWords.ShortcutWasOthers(KeyWords.Of(gesture), TitleOf(other)));
            }
        }
        taken = said;
        Dictionary<string, string[]> next = new(Working.OwnShortcuts());
        foreach ((string other, (List<Shortcut> keys, List<MouseShortcut> kept)) in left)
        {
            next[other] = [.. keys.Select(s => s.Notation()), .. kept.Select(g => g.Notation())];
        }
        return next;

        (List<Shortcut> Keys, List<MouseShortcut> Gestures) Left(string other)
        {
            if (!left.TryGetValue(other, out (List<Shortcut> Keys, List<MouseShortcut> Gestures) keep))
            {
                left[other] = keep = ([.. from.ShortcutsFor(other)], [.. from.MouseShortcutsFor(other)]);
            }
            return keep;
        }
    }

    private void Say(List<Words> taken)
    {
        ShownWords.Set(keymapNote, TextBlock.TextProperty, taken.Count > 0 ? SettingsWords.ShortcutsTaken(taken.Aggregate(SettingsWords.TakenThen)) : null);
        keymapNote.IsVisible = taken.Count > 0;
    }

    private bool IsChanged(string action, Keymap current) => !current.ShortcutsFor(action).ToHashSet().SetEquals(Defaults.ShortcutsFor(action))
        || !current.MouseShortcutsFor(action).ToHashSet().SetEquals(Defaults.MouseShortcutsFor(action));

    /// <summary>Each row's shortcuts as the chosen keymap and the person's own over it have them, which a search then
    /// finds the row by.</summary>
    private void ShowShortcuts()
    {
        Keymap current = Current;
        foreach (KeymapAction listed in keymapActions.Values)
        {
            Words[] shown = ShownOf(current, listed.Action.Id);
            if (!shown.SequenceEqual(listed.Shown))
            {
                listed.Option.Words = [RowWords(listed.Action, shown)];
            }
            listed.Show(shown);
        }
        if (shortcutFilter is not null)
        {
            Filter();
        }
    }

    /// <summary>Narrows the Keymap page to the actions a shortcut starts (Find Actions by Shortcut), or lists them all
    /// again for null.</summary>
    private void FilterByShortcut(Shortcut? shortcut)
    {
        shortcutFilter = shortcut;
        filterChip.Words = shortcut is null ? null : KeyWords.Of(shortcut);
        Filter();
        if (shortcut is not null)
        {
            Page = KeymapPage;
        }
    }

    private void ClearShortcutFilter()
    {
        findPopup.IsOpen = false;
        filterKeys.SecondStroke.IsChecked = false;
        filterKeys.Second.Stroke = null;
        filterKeys.First.Stroke = null;
        FilterByShortcut(null);
    }

    /// <summary>Which options a shortcut filter keeps: every one but the Keymap page's actions it does not start and its own
    /// settings, which no keystroke starts.</summary>
    private Func<Option, bool> ShortcutFiltered()
    {
        if (shortcutFilter is not { } filter)
        {
            return _ => true;
        }
        Keymap current = Current;
        return option => option.Action is null ? option.Page != KeymapPage : current.ShortcutsFor(option.Action).Any(s => s.StartsWith(filter));
    }

    /// <summary>Where an action is listed: its main menu's path, Editor Actions for the editor's own (its mouse's too),
    /// else Other.</summary>
    private Words Where(string id) => actions[id] switch
    {
        { Menus.Count: > 0 } placed => PlacePath.Of(SettingsWords.MainMenu, [.. placed.Menus[0].Path.Split('/').Select(MainMenu.TitleOf)]),
        { InEditor: true } => SettingsWords.EditorActions,
        null when EditorActions.Gestures.Any(g => g.Id == id) => SettingsWords.EditorActions,
        _ => SettingsWords.OtherActions,
    };

    /// <summary>Find Actions by Shortcut's mark: a keyboard, a glyph's magnifier at its foot.</summary>
    private static Control KeyboardSearch()
    {
        PathIcon keyboard = new();
        keyboard.Bind(PathIcon.DataProperty, keyboard.GetResourceObservable(IconKeys.Keyboard));
        PathIcon magnifier = new() { Classes = { StyleClasses.Small }, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        magnifier.Bind(PathIcon.DataProperty, magnifier.GetResourceObservable(IconKeys.Search));
        return new Grid { Width = 18, Height = 18, Children = { keyboard, magnifier } };
    }

    /// <summary>An action the Keymap page lists: its option, by which a search finds it, and the shortcuts its row shows.</summary>
    private sealed class KeymapAction(IdeAction action, Option option, Words[] shown) : Observable
    {
        public IdeAction Action { get; } = action;

        public Option Option { get; } = option;

        public Words[] Shown { get; private set; } = shown;

        /// <summary>Has its row show these shortcuts, and whether they are the person's own.</summary>
        public void Show(Words[] now)
        {
            Shown = now;
            Raise(nameof(Shown));
        }
    }
}
