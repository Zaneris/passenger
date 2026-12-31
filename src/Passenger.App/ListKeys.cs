using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>The keys of a list, one behaviour in every list. What its chosen row does by Enter, F4, F2, Delete and a double
/// click (<see cref="Act"/>) is heard ahead of its rows, which take Enter and Space for their choice. A search field over a
/// list gives it Up and Down, Page Up and Page Down (<see cref="Search"/>): the choice moves to the row above or below, or a
/// page of rows (those in sight, less one), stopping at the ends, kept in sight, a heading passed over; Left, Right, Home
/// and End stay the field's. A list given the keys has them on its chosen row (<see cref="Hold"/>).</summary>
public static class ListKeys
{
    /// <summary>The key of each act (<see cref="ListActs"/>), as <see cref="Act"/> hears it and a menu's item for the act
    /// shows it (<see cref="ToolWindows.ListMenus"/>).</summary>
    public const Key OpenKey = Key.Enter;

    /// <inheritdoc cref="OpenKey"/>
    public const Key SourceKey = Key.F4;

    /// <inheritdoc cref="OpenKey"/>
    public const Key EditKey = Key.F2;

    /// <summary>Each list's acts, as <see cref="Act"/> gave them.</summary>
    private static readonly ConditionalWeakTable<ListBox, ListActs> given = new();

    /// <summary>The key Remove is shown by: Delete, or on a Mac keyboard the Delete key over Return, which is Backspace.
    /// <see cref="Act"/> hears both.</summary>
    public static Key RemoveKey => OperatingSystem.IsMacOS() ? Key.Back : Key.Delete;

    /// <summary>Whether a key is the keymap's Delete, the one rule wherever a chosen row is removed: a list's, and a popup's
    /// (where nothing is searched for, the search's text taking Backspace): ⌦ and ⌘⌫ in a Mac's default keymap, Delete
    /// elsewhere, and keys the person gives Delete. A list hears a lone Backspace and Delete too (<see cref="Act"/>).</summary>
    public static bool Removes(KeyEventArgs e) => AppActions.Presses(EditorActions.Delete, e);

    /// <summary>The keys that remove a row (<see cref="Removes"/>) in words as the keymap in force has them, for words said
    /// once (a popup's hint); Delete's name while no key runs it.</summary>
    public static Words RemoveKeys => ActionTips.Keys(EditorActions.Delete) ?? EditorActionTitles.Delete;

    /// <summary>Gives a list what its chosen row does by the keys and a double click, the one way a list hears them, ahead
    /// of its rows: Enter and a double click on a row run <see cref="ListActs.Open"/> (Enter <see cref="ListActs.Enter"/>
    /// where the list gives one), F4 <see cref="ListActs.Source"/>, F2 <see cref="ListActs.Edit"/>, Delete and Backspace
    /// <see cref="ListActs.Remove"/>, each with no modifier held, as do the keymap's Delete keys (<see cref="Removes"/>), and
    /// <see cref="ListActs.Keys"/> any key first. A key or a double click in a field or box inside a row stays that control's.</summary>
    public static void Act(ListBox list, ListActs acts)
    {
        given.AddOrUpdate(list, acts);
        list.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (!ReferenceEquals(e.Source, list) && !(e.Source is Control row && ItemsControl.ItemsControlFromItemContainer(row) == list))
            {
                return;
            }
            if (acts.Keys?.Invoke(e) == true)
            {
                e.Handled = true;
                return;
            }
            Action? act = Removes(e) ? acts.Remove : e.KeyModifiers != KeyModifiers.None ? null : e.Key switch
            {
                OpenKey => acts.Enter ?? acts.Open,
                SourceKey => acts.Source,
                EditKey => acts.Edit,
                Key.Delete or Key.Back => acts.Remove,
                _ => null,
            };
            if (act is not null)
            {
                act();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        if (acts.Open is { } open)
        {
            list.AddHandler(InputElement.DoubleTappedEvent, (_, e) =>
            {
                if (OnRow(list, e.Source as Visual))
                {
                    open();
                    e.Handled = true;
                }
            });
        }
    }

    /// <summary>Gives every list Copy on a row, which copies what the rows chosen name (<see cref="Copied"/>): its key, and a
    /// menu with it where its owner gives none, as a row first takes the keys. Added once.</summary>
    public static void Install()
    {
        InputElement.KeyDownEvent.AddClassHandler<ListBox>((list, e) =>
        {
            if (WithKeys(e.Source) == list && AppActions.Presses(EditorActions.Copy, e))
            {
                Copy(list);
                e.Handled = true;
            }
        });
        InputElement.GotFocusEvent.AddClassHandler<ListBox>((list, e) =>
        {
            if (WithKeys(e.Source) == list)
            {
                ToolWindows.ListMenus.AttachWhereNone(list);
            }
        });
    }

    /// <summary>Whether a key on a list's row is one its menu shows for the row, F2 or F4, which the list hears ahead of the keymap,
    /// whatever action the keymap in force gives it (Rename's F2 in VS Code's).</summary>
    public static bool TakesKey(ListBox list, object? focused, KeyEventArgs e) =>
        e.KeyModifiers == KeyModifiers.None && e.Key is SourceKey or EditKey && WithKeys(focused) == list && given.TryGetValue(list, out ListActs? acts)
            && (e.Key == SourceKey ? acts.Source : acts.Edit) is not null;

    /// <summary>The list one of whose rows has the keys, or which has them itself; null where a field, words or an editor of a
    /// row's own has.</summary>
    public static ListBox? WithKeys(object? focused) =>
        focused is Visual inside and not (TextBox or SelectableWords or CodeEditor) ? inside.FindAncestorOfType<ListBox>(includeSelf: true) : null;

    /// <summary>What one of the editor's actions does on a list's chosen rows, however it is asked for: Copy and Select All in
    /// every list that can, Delete and Backspace as its Remove key (<see cref="ListActs.Remove"/>). Null for one no row takes.</summary>
    public static Action? Edits(ListBox list, string action) => action switch
    {
        EditorActions.Copy => () => Copy(list),
        EditorActions.SelectAll when list.SelectionMode.HasFlag(SelectionMode.Multiple) => list.SelectAll,
        EditorActions.Delete or EditorActions.Backspace when given.TryGetValue(list, out ListActs? acts) => acts.Remove,
        _ => null,
    };

    /// <summary>Why an action a list's rows take (<see cref="Edits"/>) greys: no row is chosen for it.</summary>
    public static Words? WhyNotEdits(ListBox list, string action) =>
        action != EditorActions.SelectAll && list.SelectedIndex < 0 ? Refusals.NoRowChosen : null;

    /// <summary>What Copy writes of a list's chosen rows, a line each in their order: what each names, as the list says
    /// (<see cref="ListActs.Copied"/>), else the first words its row shows. Null with none chosen.</summary>
    public static string? Copied(ListBox list)
    {
        Func<object, string?>? named = given.TryGetValue(list, out ListActs? acts) ? acts.Copied : null;
        string[] rows = [.. list.Selection.SelectedIndexes.Where(at => at < list.ItemCount && list.Items[at] is not null)
            .Select(at => named?.Invoke(list.Items[at]!) ?? Shown(list.ContainerFromIndex(at))).OfType<string>()];
        return rows.Length == 0 ? null : string.Join(Environment.NewLine, rows);
    }

    /// <summary>The files the chosen rows of the list with the keys name (<see cref="ListActs.Files"/>), each once; null where no
    /// list naming files has them.</summary>
    public static IReadOnlyList<string>? FilesNamed(object? focused) => WithKeys(focused) is { } list ? FilesOf(list) : null;

    /// <summary>The files a list's chosen rows name; null for a list whose rows name none.</summary>
    public static IReadOnlyList<string>? FilesOf(ListBox list) => given.TryGetValue(list, out ListActs? acts) && acts.Files is { } file
        ? [.. list.Selection.SelectedItems.OfType<object>().Select(file).OfType<string>().Distinct(PathNames.Comparer)] : null;

    private static string? Shown(Control? row) => row?.GetVisualDescendants().OfType<TextBlock>().Where(words => words.IsEffectivelyVisible)
        .Select(words => words.Inlines is { Count: > 0 } inlines ? inlines.Text : words.Text).FirstOrDefault(words => !string.IsNullOrWhiteSpace(words));

    /// <summary>What Copy is called on a list's rows: its own words for what it copies, else Copy.</summary>
    public static Words CopyTitle(ListBox list) => (given.TryGetValue(list, out ListActs? acts) ? acts.CopyTitle : null) ?? SharedWords.Copy;

    /// <summary>Copies what a list's chosen rows name (<see cref="Copied"/>).</summary>
    public static void Copy(ListBox list)
    {
        if (Copied(list) is { } copied)
        {
            IdeErrors.Observe(ClipboardText.CopyAsync(list, copied));
        }
    }

    /// <summary>Enter in a filter acts on the chosen row as the list's Enter does, unless the filter has its own action.</summary>
    public static void EnterFromFilter(ListBox list)
    {
        if (list.SelectedItem is not null && given.TryGetValue(list, out ListActs? acts))
        {
            (acts.FilterEnter ?? acts.Enter ?? acts.Open)?.Invoke();
        }
    }

    /// <summary>Whether what was pressed is one of the list's rows, or lies in one but not in a field or box of its own.</summary>
    private static bool OnRow(ListBox list, Visual? pressed)
    {
        for (Visual? at = pressed; at is not null && at != list; at = at.GetVisualParent())
        {
            if (at is ListBoxItem item)
            {
                return ItemsControl.ItemsControlFromItemContainer(item) == list;
            }
            if (at is TextBox or ToggleButton or Button)
            {
                return false;
            }
        }
        return false;
    }

    /// <summary>Gives a list's chosen row the keys, as a click on it does (the first chosen where none is and
    /// <paramref name="chooseFirst"/> asks): the row a Shift range runs from, else the first chosen. False where the list has
    /// no row chosen to give them to.</summary>
    public static bool Hold(ListBox list, bool chooseFirst = false, NavigationMethod method = NavigationMethod.Unspecified) => Hold(list, null, chooseFirst, method);

    /// <summary>Gives the keys back to the row of a list that had them, where it is still shown and chosen, else to the row
    /// of the item it showed, where that is chosen, else as <see cref="Hold(ListBox, bool, NavigationMethod)"/> does: so the next key goes on
    /// from where the person was, a Shift range's end rather than its start.</summary>
    public static bool Hold(RowWithKeys had, NavigationMethod method = NavigationMethod.Unspecified) => Hold(had.List, had, chooseFirst: false, method);

    /// <summary>Gives a list that has the keys other rows (<paramref name="change"/>), as letters typed on it narrow it: the
    /// first of them chosen with the keys, the list itself holding them for as long as it shows none, so what is typed next
    /// is still heard on it.</summary>
    public static void Change(ListBox list, Action change)
    {
        // A list takes no keys itself but here, its rows holding them.
        list.Focusable = true;
        list.Focus();
        change();
        list.SelectedIndex = -1;
        list.Focusable = !Hold(list, chooseFirst: true);
    }

    /// <summary>A row out of sight has no container to take the keys until it is brought into view; given them as by Tab
    /// (<paramref name="method"/>), the row draws the ring round it.</summary>
    private static bool Hold(ListBox list, RowWithKeys? had, bool chooseFirst, NavigationMethod method)
    {
        if (list.SelectedIndex < 0 && chooseFirst && list.ItemCount > 0)
        {
            list.SelectedIndex = 0;
        }
        int index = Chosen(list, had?.Index) ?? Chosen(list, had?.Item is { } item ? list.ItemsView.IndexOf(item) : null)
            ?? Chosen(list, list.Selection.AnchorIndex) ?? list.SelectedIndex;
        if (index < 0 || index >= list.ItemCount)
        {
            return false;
        }
        if (list.ContainerFromIndex(index) is null)
        {
            list.ScrollIntoView(index);
            list.UpdateLayout();
        }
        return list.ContainerFromIndex(index)?.Focus(method) == true;

        static int? Chosen(ListBox list, int? index) => index is int at && at >= 0 && at < list.ItemCount && list.Selection.IsSelected(at) ? at : null;
    }

    /// <summary>Gives a search field the keys of the list under it, ahead of the field's own: Up, Down, Page Up and Page Down
    /// move the list's choice (<see cref="Move"/>, past what <paramref name="choosable"/> refuses), Escape clears a search
    /// before it cancels, and Enter runs <paramref name="enter"/> where one is given.</summary>
    public static void Search(TextBox search, ListBox list, Action? enter = null, Func<int, bool>? choosable = null) => search.AddHandler(InputElement.KeyDownEvent, (_, e) =>
    {
        if (e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Up or Key.Down or Key.PageUp or Key.PageDown when Move(list, e, choosable):
                e.Handled = true;
                break;
            case Key.Enter when enter is not null:
                enter();
                e.Handled = true;
                break;
            case Key.Escape when search.Text is { Length: > 0 }:
                search.Text = string.Empty;
                e.Handled = true;
                break;
        }
    }, RoutingStrategies.Tunnel);

    /// <summary>What a screen reader hears of a list's choice while its field keeps the keys: the row's words and which it is
    /// of those <paramref name="choosable"/> (no heading among them), as completion's choice is said; a tree's row by its
    /// own words, which say its place. Null with none chosen or shown.</summary>
    public static Words? ChosenSaid(ListBox list, Func<int, bool>? choosable = null)
    {
        if (list.SelectedIndex < 0 || list.ContainerFromIndex(list.SelectedIndex) is not { } row)
        {
            return null;
        }
        list.UpdateLayout();
        Words words = Words.Verbatim(ControlAutomationPeer.CreatePeerForElement(row).GetName());
        int Counted(int before) => choosable is null ? before : Enumerable.Range(0, before).Count(choosable);
        return words.IsEmpty || list is TreeList ? words : CSharp.PopupPlacement.Chosen(words, null, Counted(list.SelectedIndex), Counted(list.ItemCount));
    }

    /// <summary>Moves the list's choice for a key pressed in its field, with no modifier held; true when the key was the
    /// list's, which the caller marks handled.</summary>
    public static bool Move(ListBox list, KeyEventArgs e, Func<int, bool>? choosable = null)
    {
        if (e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Up or Key.Down or Key.PageUp or Key.PageDown))
        {
            return false;
        }
        int count = list.ItemCount;
        if (count == 0)
        {
            return true;
        }
        int step = e.Key is Key.Up or Key.PageUp ? -1 : 1;
        int by = e.Key is Key.PageUp or Key.PageDown ? Page(list) : 1;
        int from = list.SelectedIndex;
        int to = Math.Clamp(from < 0 && step > 0 ? by - 1 : from + step * by, 0, count - 1);
        // A heading is passed over the way the key goes, else the nearest row back towards where the choice was.
        int chosen = Choosable(to, step) ?? Choosable(to, -step) ?? from;
        if (chosen >= 0 && chosen != from)
        {
            list.SelectedIndex = chosen;
        }
        if (list.SelectedIndex >= 0)
        {
            list.ScrollIntoView(list.SelectedIndex);
            // A list with the keys is heard by the row that takes them.
            if (!list.IsKeyboardFocusWithin)
            {
                Announcer.Of(TopLevel.GetTopLevel(list))?.Tell(ChosenSaid(list, choosable), Urgency.Assertive, list);
            }
        }
        return true;

        int? Choosable(int at, int way)
        {
            for (int i = at; i >= 0 && i < count; i += way)
            {
                if (choosable?.Invoke(i) != false)
                {
                    return i;
                }
            }
            return null;
        }
    }

    /// <summary>How many rows a page is: those the list shows at once, less one, by the height of a row drawn.</summary>
    private static int Page(ListBox list)
    {
        double seen = list.Scroll?.Viewport.Height is > 0 and var viewport ? viewport : list.Bounds.Height;
        double row = list.GetRealizedContainers().Select(c => c.Bounds.Height).FirstOrDefault(h => h > 0);
        if (row <= 0)
        {
            row = ListRow.Height;
        }
        return Math.Max(1, (int)Math.Floor(seen / row) - 1);
    }
}

/// <summary>A list's row as it had the keys: its container and the item it showed then, which the list may show in another
/// container since (its rows made again, or scrolled out of sight and back).</summary>
public sealed record RowWithKeys(ListBox List, Control Row, object? Item)
{
    /// <summary>The list's row <paramref name="had"/> is, with the item it shows now; null where it is no list's row.</summary>
    public static RowWithKeys? Of(Control? had) =>
        had is not null && ItemsControl.ItemsControlFromItemContainer(had) is ListBox list ? new(list, had, list.ItemFromContainer(had)) : null;

    /// <summary>The row's index, where it is still shown and shows the same item; else null.</summary>
    public int? Index => Row.IsEffectivelyVisible && List.IndexFromContainer(Row) is int at and >= 0 && Equals(List.ItemFromContainer(Row), Item) ? at : null;
}

/// <summary>A row found that names a file, whose popup's menu then has what can be done with it (<see cref="ListActs.Files"/>).</summary>
public interface INamesFile
{
    /// <summary>The file's path; null for a row of none (a tool window's).</summary>
    string? NamedFile { get; }
}

/// <summary>What a list's chosen row does by the keys and a double click (<see cref="ListKeys.Act"/>), each null where its
/// rows do nothing by it; each runs on the list's chosen row.</summary>
public sealed record ListActs
{
    /// <summary>A double click on a row, and Enter: what the row is for (opens it, goes to it, runs it).</summary>
    public Action? Open { get; init; }

    /// <summary>Enter, where it does what a stray double click must never do (sends a request, writes into a file): the
    /// double click goes on doing <see cref="Open"/>.</summary>
    public Action? Enter { get; init; }

    /// <summary>Enter while typing a filter, where acting on the first match needs a different choice than on the list.</summary>
    public Action? FilterEnter { get; init; }

    /// <summary>F4: goes to what the row stands for in the code or the file.</summary>
    public Action? Source { get; init; }

    /// <summary>F2: edits the row's value in place.</summary>
    public Action? Edit { get; init; }

    /// <summary>Delete, and Backspace (a Mac keyboard's Delete), and the keymap's Delete keys: takes the chosen row out.</summary>
    public Action? Remove { get; init; }

    /// <summary>What Copy writes of a row (a file's path, a commit's hash, a problem's message), null for one the list has no
    /// words of its own for; a list choosing several rows gives it, as those out of sight show none.</summary>
    public Func<object, string?>? Copied { get; init; }

    /// <summary>The file a row names, null for a row of none (a group's): where given, the list's menu has what can be done with
    /// a file (<see cref="MainWindow.FileItems"/>), and the keys of an action on a file act on the rows chosen.</summary>
    public Func<object, string?>? Files { get; init; }

    /// <summary>What the menu calls Copy where its words say what it copies (Copy Path); Copy where none.</summary>
    public Words? CopyTitle { get; init; }

    /// <summary>Any key, modifiers held or not, before the others: true where it was the list's (Space flipping a row's
    /// box, an action's keys).</summary>
    public Func<KeyEventArgs, bool>? Keys { get; init; }
}
