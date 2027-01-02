using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A list whose row is its container's own template, made once with the container and handed each item the list
/// shows there as its DataContext, so scrolling makes no row again: a list clears an item template's row from its
/// container as the item scrolls away and builds another for the next. A row given here shows whatever its DataContext
/// is, follows its item's changes only while it is shown (<see cref="Showing{T}"/>), and is heard by a screen reader by
/// the words it shows (<see cref="Holder"/>).</summary>
public static class ReusedRows
{
    public static void Use(ListBox list, Func<Control> row) => Contain<ListBoxItem>(list, row, foreground: false);

    /// <summary>A drop-down's choices as a list's rows, and its choice shown closed in one more row from <paramref
    /// name="row"/>, kept for the box and handed each choice made; the box shows nothing while none is chosen.</summary>
    public static void Use(ComboBox box, Func<Control> row)
    {
        Contain<ComboBoxItem>(box, row, foreground: true);
        box.SelectionBoxItemTemplate = new Chosen(row);
    }

    /// <summary>A strip of tabs, or any items control whose items stand in plain presenters: each item's row is made once,
    /// the first time a presenter shows it, and handed it as its DataContext.</summary>
    public static void Use(ItemsControl strip, Func<Control> tab)
    {
        strip.ItemTemplate = new Kept(tab);
        FollowLanguage(strip);
    }

    /// <summary>What has a row show its item again (<see cref="Showing{T}"/>).</summary>
    private static readonly AttachedProperty<Action?> ShowsAgainProperty = AvaloniaProperty.RegisterAttached<Control, Action?>("ShowsAgain", typeof(ReusedRows));

    /// <summary>A list's rows, a drop-down's closed one too, show their items again as the language in force changes: what a
    /// row writes of its item's words is a string of its own. Heard by the list alone, so a row scrolled into it hears of
    /// nothing.</summary>
    private static void FollowLanguage(ItemsControl list) => ShownWords.Follow(list, () => ShowAgain(list));

    /// <summary>Has a list's rows in view show their items again, after what they say of them beside the items came or
    /// changed (a changed file's lines, counted after its name shows).</summary>
    public static void ShowAgain(ItemsControl list)
    {
        foreach (Control row in list.GetVisualDescendants().OfType<Control>().ToList())
        {
            row.GetValue(ShowsAgainProperty)?.Invoke();
        }
    }

    /// <summary>A list's containers given a template of the list's own whose presenter holds a row made once (<see
    /// cref="Holder"/>), the theme's template with its chosen mark (<see cref="ChosenMark.Template"/>; the drop-down's binding
    /// its foreground too, as the theme's does).</summary>
    private static void Contain<TContainer>(ItemsControl list, Func<Control> row, bool foreground)
        where TContainer : ContentControl
    {
        Style style = new(x => x.OfType<TContainer>());
        style.Setters.Add(new Setter(TemplatedControl.TemplateProperty, ChosenMark.Template(() => new Holder(row()), foreground)));
        list.Styles.Add(style);
        FollowLanguage(list);
    }

    /// <summary>Whether a list's row is one made here, held in its container's presenter (<see cref="Holder"/>).</summary>
    public static bool Holds(Control row) => row.GetVisualParent() is Holder;

    /// <summary>Whether a row's words name it where they show, before the words it shows first: a row whose first words are
    /// no name (a usage's line number, a commit's branches, a call's share of the time) marks its name (<see cref="Names"/>).</summary>
    public static readonly AttachedProperty<bool> NamesRowProperty = AvaloniaProperty.RegisterAttached<TextBlock, bool>("NamesRow", typeof(ReusedRows));

    /// <summary>Marks the words that name their row while they show (<see cref="NamesRowProperty"/>).</summary>
    public static TextBlock Names(TextBlock words)
    {
        words.SetValue(NamesRowProperty, true);
        return words;
    }

    /// <summary>The words a screen reader names a row by: those it marks as its name where they show (<see cref="Names"/>),
    /// else those it shows first as they are read, the top line's from its start; null where it shows none. Words are
    /// shown where they say something a reader hears (a kind's letter on a badge is no words), each part holding them in
    /// the row visible, and they take room.</summary>
    public static string? WordsShown(Control row)
    {
        (TextBlock Words, Rect At)? first = null;
        foreach (TextBlock words in row.GetLogicalDescendants().OfType<TextBlock>())
        {
            if (Said(words) is not { } said || !ShownIn(words, row) || words.TranslatePoint(default, row) is not { } at)
            {
                continue;
            }
            if (words.GetValue(NamesRowProperty))
            {
                return said;
            }
            Rect place = new(at, words.Bounds.Size);
            if (first is not { } before || ReadBefore(place, before.At))
            {
                first = (words, place);
            }
        }
        return first is { Words: { } named } ? Said(named) : null;
    }

    /// <summary>What the tips a row shows say, from its own to those of its parts, each on a line of its own and none that
    /// what is before it or the row's words hold; a button's in it stay the button's; null where they say nothing.</summary>
    public static string? TipsShown(Control row)
    {
        string named = WordsShown(row) ?? string.Empty;
        string said = string.Empty;
        foreach (Control part in row.GetLogicalDescendants().OfType<Control>().Prepend(row))
        {
            if (ToolTip.GetTip(part) is string { Length: > 0 } tip && part is not Button or CheckBox && ShownIn(part, row)
                && !named.Contains(tip, StringComparison.Ordinal) && !said.Contains(tip, StringComparison.Ordinal))
            {
                said += said.Length == 0 ? tip : "\n" + tip;
            }
        }
        return said.Length == 0 ? null : said;
    }

    /// <summary>What a row's words say to a reader: their text, or their runs' where they are runs; null where they say
    /// nothing or a reader hears nothing of them.</summary>
    private static string? Said(TextBlock words)
    {
        string? text = words.Inlines is { Count: > 0 } runs ? runs.Text : words.Text;
        return string.IsNullOrWhiteSpace(text) || AutomationProperties.GetAccessibilityView(words) == AccessibilityView.Raw ? null : text;
    }

    /// <summary>Whether words placed at <paramref name="place"/> are read before those at <paramref name="other"/>: on a
    /// line above them, or further to its start on theirs.</summary>
    private static bool ReadBefore(Rect place, Rect other) =>
        place.Bottom <= other.Top || (place.Top < other.Bottom && other.Top < place.Bottom && place.X < other.X);

    /// <summary>Whether a part of a row is shown in it: it and each part between it and the row visible, and, once the row is
    /// laid out, given room.</summary>
    public static bool ShownIn(Visual part, Visual row)
    {
        if (row.Bounds.Width > 0 && part.Bounds.Width <= 0)
        {
            return false;
        }
        for (Visual? at = part; at is not null; at = at.GetVisualParent())
        {
            if (!at.IsVisible)
            {
                return false;
            }
            if (at == row)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>A container's presenter holding its row, which a screen reader names the row by where the row names itself
    /// in no words of its own (its name, or the words it labels itself with): the words it shows (<see cref="WordsShown"/>),
    /// read as the reader asks, so neither a line it hides for an item, nor one left empty, nor its item's type, which its
    /// list's container would say, ever names it.</summary>
    private sealed class Holder : ContentPresenter
    {
        public Holder(Control row)
        {
            Content = row;
            if (row is not TextBlock && AutomationProperties.GetLabeledBy(row) is null && AutomationProperties.GetName(row) is null)
            {
                AutomationProperties.SetLabeledBy(row, this);
            }
        }

        protected override Type StyleKeyOverride => typeof(ContentPresenter);

        protected override AutomationPeer OnCreateAutomationPeer() => new HolderPeer(this);
    }

    private sealed class HolderPeer(Holder owner) : ControlAutomationPeer(owner)
    {
        protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } own ? own
            : Owner is ContentPresenter { Content: Control row } ? WordsShown(row) : null;
    }

    /// <summary>Has a row made once show each item its list hands it: <paramref name="show"/> is given the item as it
    /// becomes the row's DataContext, as the row comes back into view after its item changed unseen, at each change the
    /// item tells of while the row is shown, so a row the list let go of holds nothing it showed, and as the language in
    /// force changes.</summary>
    public static Control Showing<T>(this Control row, Action<T> show)
        where T : class
    {
        _ = new Shown<T>(row, show);
        return row;
    }

    /// <summary>Binds a row's property to the theme's resource of a key, anew only when the key is not the one it holds
    /// (<paramref name="bound"/>), so a row handed another item makes no binding for the same key; a null key clears it.
    /// The binding before is let go of, or it would set its colour again as the recycled row is attached anew.</summary>
    public static void Resource(this Control control, AvaloniaProperty property, ref string? bound, string? key)
    {
        if (key == bound)
        {
            return;
        }
        bound = key;
        Dictionary<AvaloniaProperty, IDisposable> held = resourcesBound.GetOrCreateValue(control);
        if (held.Remove(property, out IDisposable? before))
        {
            before.Dispose();
        }
        if (key is null)
        {
            control.ClearValue(property);
        }
        else
        {
            held[property] = control.Bind(property, control.GetResourceObservable(key));
        }
    }

    /// <summary>The bindings <see cref="Resource"/> made, by control and property, kept no longer than the control.</summary>
    private static readonly ConditionalWeakTable<Control, Dictionary<AvaloniaProperty, IDisposable>> resourcesBound = [];

    /// <summary>A strip's rows, one made for each item the first time a presenter shows it and handed back each time
    /// after, a presenter attached again among them (which asks for its row anew).</summary>
    private sealed class Kept(Func<Control> make) : IRecyclingDataTemplate
    {
        private readonly ConditionalWeakTable<object, Control> rows = [];

        public Control? Build(object? param) => Build(param, null);

        public Control? Build(object? data, Control? existing)
        {
            if (existing is not null || data is null)
            {
                return existing;
            }
            if (!rows.TryGetValue(data, out Control? row) || !Free(row, data))
            {
                row = make();
                rows.AddOrUpdate(data, row);
            }
            return row;
        }

        public bool Match(object? data) => data is not null;
    }

    /// <summary>A drop-down's closed box: one row kept for it, made again only once the box's template is made anew, and
    /// none while nothing is chosen.</summary>
    private sealed class Chosen(Func<Control> make) : IRecyclingDataTemplate
    {
        private Control? row;

        public Control? Build(object? param) => Build(param, null);

        public Control? Build(object? data, Control? existing) => existing ?? (row is not null && Free(row, data) ? row : row = make());

        public bool Match(object? data) => data is not null;
    }

    /// <summary>Whether a row kept can be handed to the presenter asking for it to show an item: it is in no presenter, or
    /// in one in the tree showing that item, which is the one asking.</summary>
    private static bool Free(Control row, object? data) =>
        row.GetVisualParent() is not { } parent || (parent is ContentPresenter { Content: { } shown } && ((ILogical)parent).IsAttachedToLogicalTree && Equals(shown, data));

    private sealed class Shown<T>
        where T : class
    {
        private readonly Control row;
        private readonly Action<T> show;
        private INotifyPropertyChanged? followed;
        private bool attached;
        private bool stale = true;

        public Shown(Control row, Action<T> show)
        {
            this.row = row;
            this.show = show;
            row.SetValue(ShowsAgainProperty, row.GetValue(ShowsAgainProperty) + Show);
            row.DataContextChanged += (_, _) => Show();
            row.AttachedToVisualTree += (_, _) =>
            {
                attached = true;
                if (stale)
                {
                    Show();
                }
                Follow();
            };
            row.DetachedFromVisualTree += (_, _) =>
            {
                attached = false;
                stale = true;
                Follow();
            };
        }

        private void Show()
        {
            if (row.DataContext is T item)
            {
                stale = false;
                show(item);
            }
            Follow();
        }

        private void Follow()
        {
            INotifyPropertyChanged? following = attached ? row.DataContext as INotifyPropertyChanged : null;
            if (following == followed)
            {
                return;
            }
            if (followed is not null)
            {
                followed.PropertyChanged -= OnChanged;
            }
            followed = following;
            if (following is not null)
            {
                following.PropertyChanged += OnChanged;
            }
        }

        private void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (row.DataContext is T item)
            {
                show(item);
            }
        }
    }
}
