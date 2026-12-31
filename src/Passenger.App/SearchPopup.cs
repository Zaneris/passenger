using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A popup that ends with an answer: what was chosen, or what it says when given up. Shown by
/// <see cref="PopupHost.Show{T}(IAnswers{T}, Action{T}, Point?)"/>, which closes it as it answers.</summary>
public interface IAnswers<T>
{
    event EventHandler<T>? Done;
}

/// <summary>Every search popup's one frame (Find Action, Go to File, Go to Symbol and its kin, Recent Locations, a Git
/// choice): its title, a switch at its right when it has one, the query (its text chosen as the popup opens), the rows
/// found under it, a group's heading among them never chosen (<see cref="IsHeading"/>), the words for none, and its keys:
/// Up, Down, Page Up and Page Down move, Enter or a double-click chooses, Escape gives up, and the keymap's Delete, with
/// nothing searched for, removes the row chosen where the popup removes rows (<see cref="Remove"/>). A popup of it says what a query finds and draws its rows. The list's items are places kept
/// from query to query, each handed the row found for it, so a key shows other rows in the rows standing: a list given
/// new items takes every row out of the window and puts it back, styled anew.</summary>
public abstract class SearchPopup<T> : UserControl, IAnswers<T?>, IOwnKeys
    where T : class
{
    /// <summary>How tall the list grows before it scrolls: fifteen rows.</summary>
    public const double ListHeight = ListRow.Height * 15;

    private readonly TextBlock title;
    private readonly TextBox query;
    private readonly ListBox results;
    private readonly TextBlock empty;
    private readonly TextBlock under;
    private readonly CheckBox? option;
    private readonly DockPanel heading = new();
    private readonly AvaloniaList<Place> places = [];
    private IReadOnlyList<T> found = [];
    private Words called;

    /// <summary>Makes the rows' menu again, where they name files; null for rows of anything else.</summary>
    private readonly Action? menuAgain;

    /// <param name="listHeight">How tall the list grows, for rows taller than a line (Recent Locations' code).</param>
    protected SearchPopup(Words title, Words placeholder, double width, string? initialQuery = null, (Words Label, bool Checked)? option = null,
        double listHeight = ListHeight)
    {
        Width = width;
        this.title = new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title, VerticalAlignment = VerticalAlignment.Center };
        called = title;
        query = SearchBox.InPopup(title, placeholder);
        query.Text = initialQuery ?? string.Empty;
        results = new RowList
        {
            Classes = { StyleClasses.Tree },
            MaxHeight = listHeight,
            Margin = new Thickness(0, 0, 0, Gaps.Normal),
        };
        results.ItemsSource = places;
        ReusedRows.Use(results, () => new Placed(Row(), IsHeading).Control);
        empty = new TextBlock { Classes = { StyleClasses.Muted }, Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Wide), IsVisible = false };
        bool files = typeof(INamesFile).IsAssignableFrom(typeof(T));
        ListKeys.Act(results, new ListActs { Open = Choose, Files = files ? row => ((row as Place)?.Item as INamesFile)?.NamedFile : null });
        if (files)
        {
            menuAgain = ToolWindows.ListMenus.Attach(results, () => []);
        }
        results.SelectionChanged += (_, _) => ChoiceMoved();
        TypedText.Hear(query, QueryChanged);
        query.AddHandler(KeyDownEvent, OnQueryKeyDown, RoutingStrategies.Tunnel);
        AddHandler(KeyDownEvent, OnPopupKeyDown, RoutingStrategies.Bubble);
        if (option is { } shown)
        {
            this.option = PopupFrame.Option(shown.Label, shown.Checked);
            this.option.IsCheckedChanged += (_, _) => OptionTurned();
            DockPanel.SetDock(this.option, Dock.Right);
            heading.Children.Add(this.option);
        }
        heading.Children.Add(this.title);
        StackPanel top = new() { Margin = new Thickness(Gaps.Wide, Gaps.Wide, Gaps.Wide, Gaps.Normal), Spacing = Gaps.Normal, Children = { heading, query } };
        DockPanel.SetDock(top, Dock.Top);
        DockPanel.SetDock(empty, Dock.Top);
        under = new WrappingWords { Classes = { StyleClasses.Error }, Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Wide), IsVisible = false };
        DockPanel.SetDock(under, Dock.Bottom);
        Content = new Border { Classes = { StyleClasses.Popup }, Child = new DockPanel { Children = { top, empty, under, results } } };
        Dispatcher.UIThread.Post(() =>
        {
            query.Focus();
            query.SelectAll();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>The row chosen, or null when the popup was given up.</summary>
    public event EventHandler<T?>? Done;

    /// <summary>What is listed now.</summary>
    public IReadOnlyList<T> Rows => found;

    public T? Selected
    {
        get => (results.SelectedItem as Place)?.Item;
        set
        {
            int at = -1;
            for (int i = 0; value is not null && at < 0 && i < found.Count; i++)
            {
                at = Equals(found[i], value) ? i : -1;
            }
            results.SelectedIndex = at;
        }
    }

    public string Query
    {
        get => query.Text ?? string.Empty;
        set => query.Text = value;
    }

    /// <summary>What the popup is called over its query, and the query's name.</summary>
    public Words Title
    {
        get => called;
        protected set
        {
            called = value;
            ShownWords.Set(title, TextBlock.TextProperty, value);
            ShownWords.Set(query, Avalonia.Automation.AutomationProperties.NameProperty, value);
        }
    }

    /// <summary>Whether the popup's switch is on; false for a popup without one.</summary>
    public bool IsOptionChecked
    {
        get => option?.IsChecked == true;
        set
        {
            if (option is not null)
            {
                option.IsChecked = value;
            }
        }
    }

    /// <summary>Takes the row chosen, as Enter does.</summary>
    public virtual void Choose()
    {
        if (Selected is { } row && !IsHeading(row))
        {
            Answer(row);
        }
    }

    /// <summary>Ends the popup with a row, as choosing it does.</summary>
    protected void Answer(T row) => Done?.Invoke(this, row);

    /// <summary>Whether a row is the heading over a group of those listed, which neither a click nor a key chooses.</summary>
    protected virtual bool IsHeading(T row) => false;

    /// <summary>A row made once for each of the list's containers, showing whichever found item the list hands it
    /// (<see cref="ReusedRows.Showing{T}"/>).</summary>
    protected abstract Control Row();

    /// <summary>The query changed: what it finds is listed again.</summary>
    protected abstract void QueryChanged();

    /// <summary>Puts something at the right of the title, beside the switch where there is one (a link).</summary>
    protected void AddToHeading(Control beside)
    {
        DockPanel.SetDock(beside, Dock.Right);
        heading.Children.Insert(0, beside);
    }

    /// <summary>The switch turned.</summary>
    protected virtual void OptionTurned() => QueryChanged();

    /// <summary>What of the query names a row, which its name shows bold (<see cref="FoundName"/>).</summary>
    protected virtual string Named => Query;

    /// <summary>A key of the popup's own in its query, beyond those every search popup has; whether it was taken.</summary>
    protected virtual bool TakesKey(KeyEventArgs e) => false;

    /// <summary>A key the popup takes ahead of the IDE's keymap (<see cref="IOwnKeys"/>), beyond Delete with nothing searched
    /// for, which every search popup holds.</summary>
    protected virtual bool OwnsKey(KeyEventArgs e) => false;

    /// <summary>Removes the row chosen, as the keymap's Delete asks with nothing searched for (<see cref="ListKeys.Removes"/>);
    /// nothing in a popup that removes no rows, or not this one. Backspace stays the search's.</summary>
    protected virtual void Remove(T chosen)
    {
    }

    bool IOwnKeys.TakesKey(KeyEventArgs e) => Removing(e) || OwnsKey(e);

    /// <summary>Whether a key removes the row chosen: the keymap's Delete while nothing is searched for, the text's own otherwise.</summary>
    private bool Removing(KeyEventArgs e) => Query.Length == 0 && ListKeys.Removes(e);

    /// <summary>The row chosen changed: by a key, a click, or what is listed.</summary>
    protected virtual void ChoiceMoved()
    {
    }

    /// <summary>Chooses the row at an index of those listed, brought into sight.</summary>
    protected void ChooseAt(int index)
    {
        results.SelectedIndex = index;
        results.ScrollIntoView(index);
    }

    /// <summary>Lists what a query found, <paramref name="chosen"/> chosen and in sight, or <paramref name="none"/> when it
    /// found nothing.</summary>
    protected void Show(IReadOnlyList<T> found, Words none, int chosen = 0)
    {
        this.found = found;
        FoundName.SetQuery(results, Named);
        int kept = Math.Min(places.Count, found.Count);
        for (int i = 0; i < kept; i++)
        {
            places[i].Show(found[i]);
        }
        if (found.Count > kept)
        {
            places.AddRange(found.Skip(kept).Select(row => new Place(row)));
        }
        else if (places.Count > kept)
        {
            places.RemoveRange(kept, places.Count - kept);
        }
        int index = found.Count > 0 ? Math.Clamp(chosen, 0, found.Count - 1) : -1;
        while (index >= 0 && index < found.Count && IsHeading(found[index]))
        {
            index = index + 1 < found.Count ? index + 1 : -1;
        }
        bool stays = results.SelectedIndex == index;
        results.SelectedIndex = index;
        if (index >= 0)
        {
            results.ScrollIntoView(index);
        }
        if (stays && index >= 0)
        {
            // The place chosen holds another row now, which no change of the list's choice tells.
            ChoiceMoved();
            menuAgain?.Invoke();
        }
        ShownWords.Set(empty, TextBlock.TextProperty, none);
        empty.IsVisible = found.Count == 0;
        TellFound();
    }

    /// <summary>Tells a screen reader what the query found once it has stood: what it says over the list, and the row chosen
    /// with how many there are, which the keys, left in the field, never reach.</summary>
    private void TellFound()
    {
        Announcer? announcer = Announcer.Of(TopLevel.GetTopLevel(this));
        announcer?.TellOnceStood(() => empty.IsVisible ? ShownWords.Of(empty, TextBlock.TextProperty) : null, empty);
        announcer?.TellOnceStood(() => ListKeys.ChosenSaid(results), results);
    }

    /// <summary>What it says in place of rows (nothing found, or why nothing could be listed), or null while it lists some.</summary>
    public string? Said => empty.IsVisible ? empty.Text : null;

    /// <summary>What it says under its rows, or null.</summary>
    public string? SaidUnder => under.IsVisible ? under.Text : null;

    /// <summary>Says something of what is listed, under the list, as what it went without; null takes it back.</summary>
    protected void NoteUnder(Words? note)
    {
        SayUnder(note);
        under.Classes.Set(StyleClasses.Error, false);
        under.Classes.Set(StyleClasses.Muted, true);
    }

    /// <summary>Says why something asked of a row did not come about, under the list; null takes it back.</summary>
    protected void SayUnder(Words? why)
    {
        under.Classes.Set(StyleClasses.Muted, false);
        under.Classes.Set(StyleClasses.Error, true);
        ShownWords.Set(under, TextBlock.TextProperty, why);
        under.IsVisible = why is not null;
    }

    /// <summary>Says why nothing could be listed (a search that failed), over the list.</summary>
    protected void Say(Words why)
    {
        ShownWords.Set(empty, TextBlock.TextProperty, why);
        empty.IsVisible = true;
        TellFound();
    }

    /// <summary>A place in the list, kept from query to query, and the row found that stands there now, said as that row is.</summary>
    private sealed class Place(T item)
    {
        public T Item { get; private set; } = item;

        public event Action? Changed;

        public void Show(T row)
        {
            if (!ReferenceEquals(Item, row))
            {
                Item = row;
                Changed?.Invoke();
            }
        }

        public override string? ToString() => Item.ToString();
    }

    /// <summary>A popup's row, made once with its container, handed the row found for the place the container shows: as the
    /// container is given another place, and as its place is given another row, the container never chosen while its row
    /// is a heading.</summary>
    private sealed class Placed
    {
        private readonly Func<T, bool> heading;
        private ListBoxItem? container;
        private Place? place;

        public Placed(Control row, Func<T, bool> heading)
        {
            Control = row;
            this.heading = heading;
            row.AttachedToVisualTree += (_, _) => Find();
        }

        public Control Control { get; }

        private void Find()
        {
            if (container is null && Control.FindAncestorOfType<ListBoxItem>() is { } found)
            {
                container = found;
                found.DataContextChanged += (_, _) => Follow();
                Follow();
            }
        }

        private void Follow()
        {
            if (place is not null)
            {
                place.Changed -= Show;
            }
            place = container?.DataContext as Place;
            if (place is not null)
            {
                place.Changed += Show;
            }
            Show();
        }

        private void Show()
        {
            Control.DataContext = place?.Item;
            if (container is not null)
            {
                container.IsEnabled = place?.Item is not { } item || !heading(item);
            }
        }
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        if (Removing(e))
        {
            if (Selected is { } chosen)
            {
                Remove(chosen);
            }
            e.Handled = true;
            return;
        }
        if (ListKeys.Move(results, e, at => at >= found.Count || !IsHeading(found[at])) || TakesKey(e))
        {
            e.Handled = true;
            return;
        }
        OnPopupKeyDown(sender, e);
    }

    /// <summary>Enter chooses and Escape gives up wherever the keys are in the popup (its query, its switch), where nothing
    /// there took the key itself.</summary>
    private void OnPopupKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter:
                Choose();
                e.Handled = true;
                break;
            case Key.Escape:
                Done?.Invoke(this, null);
                e.Handled = true;
                break;
        }
    }
}
