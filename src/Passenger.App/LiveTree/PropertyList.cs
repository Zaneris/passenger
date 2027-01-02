using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.LiveTree;

/// <summary>What a property's row offers in its menu and by its keys (<see cref="PropertyList{T}"/>): its value's words to
/// copy, where it is set, its value edited or put back to its default where the list writes it, a breakpoint on its changes
/// where a running app gives one, and what else the list's rows offer of their own (an event's handler).</summary>
public sealed record PropertyActs
{
    /// <summary>The value's words, which Copy Value copies.</summary>
    public string Value { get; init; } = string.Empty;

    /// <summary>Goes to where the value is set (Go to Source, F4); null where it is set nowhere to go to.</summary>
    public Action? GoToSource { get; init; }

    /// <summary>Makes the value a box to type in, or opens its own editor (Enter, F2); null where it is not written here.</summary>
    public Action? Edit { get; init; }

    /// <summary>Puts the value back to its default (Reset); null where the list writes no value.</summary>
    public Action? Reset { get; init; }

    /// <summary>Why Reset cannot run (the value at its default, read-only); null where it can.</summary>
    public Words? WhyNotReset { get; init; }

    /// <summary>Break When Value Changes, where a running app gives it: whether it is on, and its turn.</summary>
    public PropertyBreak? Break { get; init; }

    /// <summary>What the list's rows offer of their own, after the rest.</summary>
    public IReadOnlyList<Control> More { get; init; } = [];
}

/// <summary>A property's breakpoint as its row's menu offers it: on or off, turned by <see cref="Turn"/>, greyed while
/// <see cref="WhyNot"/> says why.</summary>
public sealed record PropertyBreak(bool On, Action Turn, Words? WhyNot);

/// <summary>A list of properties as the window holding it knows it: its name column, whose widest name it is never narrower
/// than (<see cref="PropertyColumns.Least"/>).</summary>
public interface IPropertyList
{
    PropertyColumns Columns { get; }

    /// <summary>The least it stands in with no word of what it says in place of rows cut; 0 while it lists rows.</summary>
    double WordsLeast { get; }
}

/// <summary>A list of properties as every one shows it, the Live Visual Tree's running element's, a form's component's, a
/// Godot scene's node's and a XAML element's: its title, then a filter by name and, where it holds values at their defaults,
/// the Defaults toggle, on the title's line where the window is wide and on a line of their own where it is narrow
/// (<see cref="FilterIn"/>); its rows <see cref="PropertyRow"/>s laid out by its <see cref="Columns"/>; one menu of a row
/// (<see cref="PropertyActs"/>: Copy Value, Go to Source, Reset where the list writes the value, Break When Value Changes
/// where a running app gives it) and one set of its keys: Enter and F2 edit the value where it is written here, Enter else
/// going where it is set, as F4 does; a double click edits it too, and does nothing to one only read here. The list's owner hands it every row (<see cref="Show"/>), which it narrows.</summary>
public sealed class PropertyList<T> : DockPanel, IPropertyList where T : class
{
    private readonly TextBlock title = new() { Classes = { StyleClasses.PaneTitle }, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox filter;
    private readonly ToggleButton defaults;
    private readonly EmptyState placeholder = new();
    private readonly Func<T, string> nameOf;
    private readonly Func<T, string> shownOf;
    private readonly Func<T, bool> atDefault;
    private readonly Func<T, double> before;
    private readonly Func<T, PropertyActs> acts;
    private readonly Func<T, int> depthOf;
    private IReadOnlyList<T> all = [];
    private Func<T, T, bool> alike = (_, _) => false;
    private Words? said;

    /// <summary>Whether the row open stands only as it is open: the rows handed in since have another, or none, of its name, or what
    /// is filtered by leaves it out.</summary>
    private bool outstays;

    /// <summary>Whether the list says whose properties it shows, over them.</summary>
    private readonly bool titled;

    /// <summary>The filter, what leaves the rest of its line to the Defaults toggle, and the toggle.</summary>
    private readonly Control[] filtering;

    /// <summary>A list of rows in <paramref name="list"/> (a <see cref="TreeList"/> where a value opens to its parts, a row
    /// <paramref name="depthOf"/> deep), each known by <paramref name="nameOf"/>, shown as <paramref name="shownOf"/> says;
    /// <paramref name="atDefault"/> the rows Defaults hides, <paramref name="before"/> the width before a row's name, <paramref name="acts"/>
    /// what a row offers, <paramref name="titled"/> where the list says whose properties it shows, <paramref name="steady"/> the name
    /// its width is held to (<see cref="PropertyColumns.Steady"/>).</summary>
    public PropertyList(ListBox list, Func<T, string> nameOf, Func<T, bool> atDefault, Func<T, double> before, Func<T, PropertyActs> acts, bool titled = true,
        Func<T, string>? shownOf = null, Func<T, int>? depthOf = null, string? steady = null)
    {
        List = list;
        this.nameOf = nameOf;
        this.shownOf = shownOf ?? nameOf;
        this.atDefault = atDefault;
        this.before = before;
        this.acts = acts;
        this.depthOf = depthOf ?? (_ => 0);
        Columns = new PropertyColumns(list) { Steady = steady is null ? null : (steady, ListRow.Indent(0).Left + RowExpander.Column) };
        list.Classes.Add(StyleClasses.Tree);
        list.ItemsSource = Rows;
        this.titled = titled;
        title.IsVisible = titled;
        // In a narrow window what follows the title goes under it rather than cut it short.
        Top = ToolBars.Flow(Gaps.Small, title, ToolFlow.Spring());
        Top[DockProperty] = Dock.Top;
        // A title's line, set a step under the window's header.
        Top.Margin = new Thickness(Gaps.Normal, Gaps.Small, Gaps.Normal, Gaps.Hair);
        Children.Add(Top);
        filter = SearchBox.Finding(LiveTreeWords.FilterProperties);
        // Under the title in a narrow window however short the title, so the rows stand still from one element to the next.
        ToolFlow.SetBreaksUnder(filter, ToolLayout.Narrow);
        TypedText.Hear(filter, () => Narrow());
        defaults = Segments.Toggle(LiveTreeWords.Defaults);
        defaults[ShownWords.TipProperty] = LiveTreeWords.DefaultsTip;
        defaults.IsVisible = false;
        defaults.Click += (_, _) => Narrow();
        filtering = [filter, ToolFlow.Spring(), defaults];
        FilterIn(Top);
        ListFilter.Over(filter, list);
        Keys = new ListActs
        {
            Open = () => Chosen(a => a.Edit?.Invoke()),
            Enter = () => Chosen(a => (a.Edit ?? a.GoToSource)?.Invoke()),
            Source = () => Chosen(a => a.GoToSource?.Invoke()),
            Edit = () => Chosen(a => a.Edit?.Invoke()),
            Copied = row => row is T own ? acts(own).Value : null,
            CopyTitle = WinForms.FormWords.CopyValue,
        };
        // A tree's keys are its rows' too, which its owner gives it with these (TreeKeys.Attach).
        if (list is not TreeList)
        {
            ListKeys.Act(list, Keys);
        }
        ListMenus.Attach(list, Menu);
        Body = new Panel { Children = { list, placeholder } };
        Children.Add(Body);
        this.Bind(BackgroundProperty, this.GetResourceObservable(TokenKeys.Panel));
    }

    /// <summary>The list the rows show in.</summary>
    public ListBox List { get; }

    /// <summary>What the chosen row does by the keys and a double click, as every property list's does.</summary>
    public ListActs Keys { get; }

    /// <summary>Puts what the list says of its rows under them (where the rest of an element's values show).</summary>
    public void Below(Control under)
    {
        SetDock(under, Dock.Bottom);
        Children.Insert(Children.IndexOf(Body), under);
    }

    /// <summary>The rows whose names widen a list held to a steady name's width; null for none.</summary>
    public Func<T, bool>? Widens { get; init; }

    /// <summary>The name column every row lays out by.</summary>
    public PropertyColumns Columns { get; }

    /// <summary>The rows shown: those the filter and the Defaults toggle leave of the rows handed in.</summary>
    public ObservableCollection<T> Rows { get; } = [];

    /// <summary>The line of the title, which takes what the list puts beside it (<see cref="UnderTitle"/>) and, unless its
    /// owner puts them elsewhere, the filter and the Defaults toggle.</summary>
    public ToolFlow Top { get; }

    /// <summary>Puts a part on a line under the title, however short that is, ahead of the filter (a form's Properties and
    /// Events), so the rows stand still from one title to the next.</summary>
    public void UnderTitle(Control part)
    {
        ToolFlow.SetBreaksUnder(part, double.PositiveInfinity);
        // The title has its line alone: what filled the rest of it would take one of its own under a title as wide as the list.
        Top.Children.RemoveAt(1);
        int at = Top.Children.IndexOf(filter);
        Top.Children.Insert(at < 0 ? Top.Children.Count : at, part);
    }

    /// <summary>Puts the filter and the Defaults toggle at the end of <paramref name="line"/>, a <see cref="ToolFlow"/> of
    /// the list's owner, which heads the rows (a running element's heading, its pages' tabs), or back on the title's own.</summary>
    public void FilterIn(Panel line)
    {
        foreach (Control part in filtering)
        {
            (part.Parent as Panel)?.Children.Remove(part);
            line.Children.Add(part);
        }
        Top.IsVisible = titled || line == Top;
    }

    /// <summary>Whether the filter and the Defaults toggle show, where the owner's line heads more than the rows (a page of
    /// styles).</summary>
    public bool Filtering
    {
        get => filter.IsVisible;
        set
        {
            filter.IsVisible = value;
            defaults.IsVisible = value && all.Any(atDefault);
        }
    }

    /// <summary>The rows and what the list says in their place.</summary>
    public Panel Body { get; }

    /// <summary>The box the rows are filtered in by their names.</summary>
    public TextBox Filter => filter;

    /// <summary>The Defaults toggle, shown where the list holds values at their defaults.</summary>
    public ToggleButton DefaultsToggle => defaults;

    /// <summary>Whether the values at their defaults are shown too; the list's own until the person turns it.</summary>
    public bool ShowsDefaults
    {
        get => defaults.IsChecked == true;
        set
        {
            defaults.IsChecked = value;
            Narrow();
        }
    }

    /// <summary>What the list says in place of rows; null while it lists some.</summary>
    public string? Said => placeholder.IsVisible ? placeholder.Text : null;

    public double WordsLeast => placeholder.IsVisible ? placeholder.Least : 0;

    /// <summary>The name of the row open to be typed in, null for none: whatever is shown meanwhile, that row stays the one it is,
    /// its field never taken from under what is typed (#4334).</summary>
    public Func<string?> Open { get; init; } = () => null;

    /// <summary>A row let go of shows as the rows handed in have it, or goes where they have none of its name.</summary>
    public void LetGo()
    {
        if (outstays && Open() is null)
        {
            Narrow();
        }
    }

    /// <summary>The row chosen, or null.</summary>
    public T? Chosen() => List.SelectedItem as T;

    /// <summary>Whose properties the list shows, over them; null for none.</summary>
    public void Title(Words? whose) => ShownWords.Set(title, TextBlock.TextProperty, whose);

    /// <summary>The rows to show, narrowed by the filter and the Defaults toggle. Where the same properties stay in the same order
    /// their rows are kept, only a row <paramref name="same"/> finds changed handed its new value, so a read again never takes an
    /// editor from under a press; the chosen row stays chosen, and the one open (<see cref="Open"/>) open. True where the rows were kept so.</summary>
    /// <param name="instead">What the list says in place of rows (nothing chosen, why none show), or null.</param>
    public bool Show(IReadOnlyList<T> rows, Func<T, T, bool> same, Words? instead = null)
    {
        all = rows;
        alike = same;
        said = instead;
        defaults.IsVisible = Filtering && rows.Any(atDefault);
        return Narrow();
    }

    /// <summary>Every row shown, nothing filtered by.</summary>
    public void ShowAll()
    {
        TypedText.Set(filter, string.Empty);
        ShowsDefaults = true;
    }

    /// <summary>The rows handed in, narrowed as the filter and the Defaults toggle say.</summary>
    private bool Narrow()
    {
        string typed = filter.Text?.Trim() ?? string.Empty;
        bool all = ShowsDefaults;
        T? open = Open() is { } name ? Rows.FirstOrDefault(r => nameOf(r) == name) : null;
        outstays = false;
        List<T> shown = [];
        int? matched = null;
        foreach (T row in typed.Length == 0 ? this.all : Ranked(typed))
        {
            // The parts of a value whose own name matches show with it.
            matched = matched < depthOf(row) ? matched : TypedWords.Of(typed).Fit(shownOf(row)) ? depthOf(row) : null;
            bool passes = matched is not null && (all || !atDefault(row));
            if (passes || open is not null && nameOf(row) == nameOf(open))
            {
                shown.Add(row);
                outstays |= !passes;
            }
        }
        int at = open is null ? -1 : shown.FindIndex(row => nameOf(row) == nameOf(open));
        outstays |= open is not null && (at < 0 || !alike(open, shown[at]));
        if (open is not null && at < 0)
        {
            at = Math.Min(Rows.IndexOf(open), shown.Count);
            shown.Insert(at, open);
        }
        Columns.Fit(shown.Select(row => (shownOf(row), before(row))), Widens is null ? null : shown.Where(Widens).Select(row => (shownOf(row), before(row))));
        string? chosen = Chosen() is { } was ? nameOf(was) : null;
        Control? field = open is null ? null : List.ContainerFromItem(open);
        bool kept = shown.Count == Rows.Count && shown.Select(nameOf).SequenceEqual(Rows.Select(nameOf), StringComparer.Ordinal);
        bool lost = false;
        if (kept)
        {
            object? held = List.IsKeyboardFocusWithin ? (TopLevel.GetTopLevel(List)?.FocusManager?.GetFocusedElement() as Control)?.DataContext : null;
            for (int i = 0; i < shown.Count; i++)
            {
                if (i != at && !ReferenceEquals(shown[i], Rows[i]) && !alike(Rows[i], shown[i]))
                {
                    lost |= ReferenceEquals(held, Rows[i]);
                    Rows[i] = shown[i];
                }
            }
        }
        else
        {
            if (open is null)
            {
                Rows.Clear();
            }
            for (int i = Rows.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(Rows[i], open))
                {
                    Rows.RemoveAt(i);
                }
            }
            for (int i = 0; i < shown.Count; i++)
            {
                if (i != at)
                {
                    Rows.Insert(i, shown[i]);
                }
            }
        }
        if (chosen is not null && (Chosen() is not { } now || nameOf(now) != chosen) && Rows.FirstOrDefault(r => nameOf(r) == chosen) is { } again)
        {
            List.SelectedItem = again;
        }
        if (field is not null)
        {
            // Far from where it stood, its row is kept by the list's panel only as the list's tab stop, which the rows gone took with them.
            KeyboardNavigation.SetTabOnceActiveElement(List, field);
        }
        if (lost)
        {
            // Handed its new value, the row the keys were in is another: it has them still, so the next key goes on from there.
            ListKeys.Hold(List);
        }
        // Words in the rows' place would take the field from under what is typed: they wait until it is let go of.
        outstays |= open is not null && said is not null;
        placeholder.Say(open is not null ? null : said ?? (Rows.Count == 0 && this.all.Count > 0 ? SharedWords.NothingMatches : null));
        placeholder.IsVisible = placeholder.Text is { Length: > 0 };
        List.IsVisible = !placeholder.IsVisible;
        return kept;
    }

    /// <summary>The rows with those the filter's words name nearest first (<see cref="ListFilter.Rank"/>), a value's parts with it.</summary>
    private IEnumerable<T> Ranked(string typed)
    {
        List<(T Row, int Rank)> ranked = [];
        int rank = 0;
        foreach (T row in all)
        {
            rank = depthOf(row) == 0 ? ListFilter.Rank(shownOf(row), typed) : rank;
            ranked.Add((row, rank));
        }
        return ranked.OrderBy(r => r.Rank).Select(r => r.Row);
    }

    private void Chosen(Action<PropertyActs> run)
    {
        if (Chosen() is { } row)
        {
            run(acts(row));
        }
    }

    /// <summary>The chosen row's menu, before its Copy Value: Go to Source where the value is set somewhere to go, Reset where the list
    /// writes it, Break When Value Changes where a running app gives it, and the list's own.</summary>
    private IReadOnlyList<Control> Menu()
    {
        if (Chosen() is not { } row)
        {
            return [];
        }
        PropertyActs offered = acts(row);
        List<Control> items = [];
        if (offered.GoToSource is { } go)
        {
            items.Add(ListMenus.Source(go));
        }
        if (offered.Reset is { } reset)
        {
            items.Add(ListMenus.Item(WinForms.FormWords.Reset, reset, offered.WhyNotReset));
        }
        if (offered.Break is { } watch)
        {
            MenuItem toggle = ListMenus.Toggle(LiveTreeWords.BreakWhenValueChanges, watch.On, _ => watch.Turn(), watch.WhyNot);
            if (watch.WhyNot is null)
            {
                toggle[ShownWords.TipProperty] = LiveTreeWords.BreakWhenValueChangesTip;
            }
            items.Add(toggle);
        }
        items.AddRange(offered.More);
        return items;
    }
}
