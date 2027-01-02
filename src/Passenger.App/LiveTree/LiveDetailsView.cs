using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Inspector;
using Passenger.App.ToolWindows;

namespace Passenger.App.LiveTree;


/// <summary>A value typed for a property of the element chosen.</summary>
public sealed record PropertySet(PropertyValue Value, string Text);

/// <summary>The details' three pages.</summary>
public enum LiveTreePage
{
    Properties,
    Styles,
    Layout,
}

/// <summary>The element chosen in the Live Visual Tree, as the Properties window shows it while a running app or game is
/// followed: its type, #name and its XAML (a link to it) on one line, then its .classes, why it has no XAML and its binding
/// failures, then its properties with each value's source, the styles that apply and those that do not with why, and its
/// layout's boxes; a game's node its properties alone, each value edited in place. The properties' filter stands beside the
/// pages' tabs, or, where there are no pages to choose, on the heading's first line, so the rows take the room. With nothing
/// chosen it says so alone, and asks no more height than those words. The view only shows; <see cref="LiveTreeController"/>
/// asks the app.</summary>
public sealed class LiveDetailsView : DockPanel, Docking.IWantsHeight
{
    private readonly StackPanel heading;

    /// <summary>The heading's first line: the element's type, #name and link to its XAML, then what ends the line (the
    /// filter, with no pages to choose).</summary>
    private readonly ToolFlow titleLine = ToolBars.Flow(Gaps.Small);

    /// <summary>What leaves the rest of the heading's first line to the filter.</summary>
    private readonly Control titleEnd = ToolFlow.Spring();

    private readonly ToolTabs.Strip<LiveTreePage> tabs = new();

    /// <summary>The pages' tabs and, while they show, the filter at the end of their line.</summary>
    private readonly ToolFlow pagesLine;
    private readonly ListBox properties = new();
    private readonly PropertyList<PropertyValue> listed;
    private readonly PropertyColumns columns;

    /// <summary>A breakpoint's dot before a property's name, across.</summary>
    private const double Dot = 8;
    private readonly StackPanel styles;
    private readonly StackPanel layout;
    private readonly Panel pages;

    public LiveDetailsView()
    {
        heading = new StackPanel { [DockProperty] = Dock.Top, Margin = new Thickness(ListRow.TextStart, Gaps.Normal, ListRow.TextStart, Gaps.Tight), Spacing = Gaps.Hair };
        foreach (LiveTreePage page in Enum.GetValues<LiveTreePage>())
        {
            tabs.Add(page, TitleOf(page));
        }
        tabs.Chosen += (_, page) => ShowPage(page);
        titleLine.Margin = default;
        titleLine.Children.Add(titleEnd);
        pagesLine = ToolBars.Flow(Gaps.Small, tabs, ToolFlow.Spring());
        pagesLine[DockProperty] = Dock.Top;
        pagesLine.Margin = new Thickness(Gaps.Small, Gaps.Hair, Gaps.Normal, Gaps.Tight);
        // A breakpoint's dot may stand before any name, so each is fitted with its room.
        listed = new PropertyList<PropertyValue>(properties, value => value.Name, value => value.Source.Key == ValueSources.Default, _ => Dot + Gaps.Small, value => new PropertyActs
        {
            Value = value.Value,
            GoToSource = value.Place is { } place ? () => GoToRequested?.Invoke(this, place) : null,
            Edit = value.Place is null ? () => EditChosen(value) : null,
            Break = new PropertyBreak(Watched?.Invoke(value) == true, () => BreakRequested?.Invoke(this, value), WhyNotBreak?.Invoke()),
        }, titled: false)
        {
            Open = () => editing,
        };
        columns = listed.Columns;
        ReusedRows.Use(properties, PropertyRow);
        styles = new StackPanel { Margin = new Thickness(ListRow.TextStart, Gaps.Tight, ListRow.TextStart, Gaps.Wide), Spacing = Gaps.Wide };
        layout = new StackPanel { Margin = new Thickness(ListRow.TextStart, Gaps.Tight, ListRow.TextStart, Gaps.Wide), Spacing = Gaps.Normal };
        pages = new Panel
        {
            Children =
            {
                new Panel { Tag = LiveTreePage.Properties, Children = { listed } },
                new ScrollViewer { Tag = LiveTreePage.Styles, Content = styles },
                new ScrollViewer { Tag = LiveTreePage.Layout, Content = layout },
            },
        };
        Children.Add(heading);
        Children.Add(pagesLine);
        Children.Add(pages);
        tabs.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                PlaceFilter();
            }
        };
        PlaceFilter();
        ShowPage(LiveTreePage.Properties);
        ShowDetails(null, null);
    }

    /// <summary>With nothing chosen, its words alone, read whole; else all its place has.</summary>
    public double HeightWanted { get; private set; } = double.PositiveInfinity;

    double Docking.IWantsHeight.HeightLeast => 0;

    /// <summary>With nothing chosen its words come whole or not at all.</summary>
    public bool WantedWhole => Details is null;

    public event EventHandler? HeightWantedChanged;

    protected override Size MeasureOverride(Size availableSize)
    {
        // Read whole first, as a short place's own measure cuts its words.
        heading.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        double wanted = Details is null ? heading.DesiredSize.Height : double.PositiveInfinity;
        if (wanted != HeightWanted && !(Math.Abs(wanted - HeightWanted) <= 0.5))
        {
            HeightWanted = wanted;
            HeightWantedChanged?.Invoke(this, EventArgs.Empty);
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>The filter beside the pages' tabs while they offer a choice, else on the heading's first line.</summary>
    private void PlaceFilter()
    {
        listed.FilterIn(tabs.IsVisible ? pagesLine : titleLine);
        pagesLine.IsVisible = tabs.IsVisible;
    }

    /// <summary>The property whose value is being typed, by its name, or null.</summary>
    private string? editing;

    /// <summary>The editors the source followed gives its values (a Godot game's), each row's made once from it; null for
    /// none, every value then shown as its text.</summary>
    public ILiveValueCells? Cells
    {
        get;
        set
        {
            field = value;
            PropertiesRefreshed?.Invoke();
        }
    }

    /// <summary>The rows shown again where they stand, each its editor and note anew, the list kept as it is (a value set
    /// as the pointer drags, a value kept).</summary>
    public void RefreshCells() => PropertiesRefreshed?.Invoke();

    private Button? headingLink;
    private Action? headingRun;

    /// <summary>A link after the chosen element's heading (Keep All), or none for null words.</summary>
    public void ShowHeadingLink(Words? words, Action? run)
    {
        headingRun = run;
        if (words is null)
        {
            if (headingLink is not null)
            {
                headingLink.IsVisible = false;
            }
            return;
        }
        if (headingLink is null)
        {
            headingLink = new Button { Classes = { StyleClasses.Link, StyleClasses.Caption }, HorizontalAlignment = HorizontalAlignment.Left };
            headingLink.Click += (_, _) => headingRun?.Invoke();
        }
        if (headingLink.Parent is null && Details is not null)
        {
            heading.Children.Add(headingLink);
        }
        headingLink[ShownWords.ContentProperty] = words;
        headingLink.IsVisible = Details is not null;
    }

    /// <summary>The link after the heading, while it shows.</summary>
    public Button? HeadingLink => headingLink is { IsVisible: true } shown ? shown : null;

    /// <summary>Why a property's value cannot be typed here, or null when it can (a Godot game's).</summary>
    public Func<PropertyValue, Words?>? WhyNotEdit { get; set; }

    /// <summary>A value typed for a property and taken with Enter.</summary>
    public event EventHandler<PropertySet>? ValueSet;

    /// <summary>Whether an element has properties alone, no styles, layout or defaults (a Godot game's node): the Properties
    /// page shown, the others' tabs and the Defaults toggle hidden.</summary>
    public bool PropertiesAlone
    {
        get;
        set
        {
            field = value;
            foreach (LiveTreePage page in tabs.Keys)
            {
                tabs[page].IsVisible = Details is not null && (!value || page == LiveTreePage.Properties);
            }
            if (value)
            {
                ShowPage(LiveTreePage.Properties);
            }
        }
    }

    /// <summary>A property's value made a box to type in, where it can be set; <see cref="NotEdited"/> says why where not.</summary>
    public void Edit(PropertyValue value)
    {
        if (WhyNotEdit?.Invoke(value) is { } why)
        {
            NotEdited?.Invoke(this, why);
            return;
        }
        editing = value.Name;
        PropertiesRefreshed?.Invoke();
    }

    /// <summary>The chosen property's value made a box to type in, unless one is being typed in already.</summary>
    private void EditChosen(PropertyValue value)
    {
        if (editing is null)
        {
            Edit(value);
        }
    }

    /// <summary>A property could not be edited, saying why.</summary>
    public event EventHandler<Words>? NotEdited;

    /// <summary>The box a property's value is being typed in, while one is.</summary>
    public TextBox? Editing { get; private set; }

    /// <summary>A link to XAML followed: a control's element, a style's selector, a setter.</summary>
    public event EventHandler<SourcePlace>? GoToRequested;

    /// <summary>Break When Value Changes chosen on a property of the chosen control: its breakpoint to set, or to take away.</summary>
    public event EventHandler<PropertyValue>? BreakRequested;

    /// <summary>Whether a property of the chosen control has a property breakpoint, which its row shows.</summary>
    public Func<PropertyValue, bool>? Watched { get; set; }

    /// <summary>Why no property breakpoint can be set now, or null when one can.</summary>
    public Func<Words?>? WhyNotBreak { get; set; }

    /// <summary>The Properties page's list, whose rows' menu offers Break When Value Changes.</summary>
    public ListBox PropertyList => properties;

    /// <summary>The box the Properties page's rows are filtered by, by name.</summary>
    public TextBox PropertyFilter => listed.Filter;

    /// <summary>The Properties page's list, with its filter, Defaults and menu.</summary>
    public PropertyList<PropertyValue> Listed => listed;

    /// <summary>A property's row as the list shows it, while it does.</summary>
    public Control? PropertyRowOf(string name) =>
        properties.GetRealizedContainers().FirstOrDefault(c => c.DataContext is PropertyValue value && value.Name == name);

    /// <summary>The Properties page's rows again, as their breakpoints changed.</summary>
    public void RefreshProperties()
    {
        PropertyValue? kept = properties.SelectedItem as PropertyValue;
        ShowProperties();
        PropertiesRefreshed?.Invoke();
        properties.SelectedItem = kept is null ? null : PropertyRows.FirstOrDefault(p => p.Name == kept.Name);
    }

    /// <summary>The properties' breakpoints changed: a row shows its dot anew, whether or not it is handed another property.</summary>
    private event Action? PropertiesRefreshed;

    /// <summary>The menu item's words.</summary>
    public static Words BreakWhenValueChanges => LiveTreeWords.BreakWhenValueChanges;

    /// <summary>The control chosen, as last shown, its places at the editor's lines (<see cref="AppPlaces"/>); null with none.</summary>
    public ElementDetails? Details { get; private set; }

    /// <summary>The chosen control's properties as the Properties page lists them (filtered, defaults as chosen).</summary>
    public ObservableCollection<PropertyValue> PropertyRows => listed.Rows;

    public LiveTreePage Page { get; private set; }

    /// <summary>Shows the chosen control's details, or why there are none, or nothing. The same details again (the tree asked
    /// again as the app's other controls come and go) leave what is shown as it is, so a link or row under the person's
    /// pointer is never swapped for its copy between press and release, which would lose the click.</summary>
    public void ShowDetails(ElementDetails? details, Words? problem)
    {
        if (details is not null && Details is not null && Same(details, Details))
        {
            Details = details;
            return;
        }
        // Read again as the app moves another value of it, the element is the one a value is typed for still.
        bool another = Details is null || details is null || Details.Id != details.Id;
        Details = details;
        // The first line stays while an element is shown, so the filter on it keeps the keys as the element is read again.
        foreach (Control line in heading.Children.Where(c => c != titleLine || details is null).ToList())
        {
            heading.Children.Remove(line);
        }
        styles.Children.Clear();
        layout.Children.Clear();
        if (details is null)
        {
            if (headingLink is not null)
            {
                headingLink.IsVisible = false;
            }
            heading.Children.Add(new WrappingWords { [ShownWords.TextProperty] = problem ?? LiveTreeWords.ChooseControl, Classes = { StyleClasses.Muted } });
            PropertyRows.Clear();
            pages.IsVisible = false;
            foreach (ToggleButton tab in tabs.Toggles)
            {
                tab.IsVisible = false;
            }
            return;
        }
        pages.IsVisible = true;
        editing = another ? null : editing;
        foreach (LiveTreePage page in tabs.Keys)
        {
            tabs[page].IsVisible = !PropertiesAlone || page == LiveTreePage.Properties;
        }
        foreach (Control said in titleLine.Children.TakeWhile(c => c != titleEnd).ToList())
        {
            titleLine.Children.Remove(said);
        }
        List<Control> title = [new TextBlock { Classes = { StyleClasses.PaneTitle }, Text = details.Type, VerticalAlignment = VerticalAlignment.Center }];
        if (details.Name is { Length: > 0 } name)
        {
            title.Add(Colored(new TextBlock { Classes = { StyleClasses.PaneTitle }, Text = $"#{name}", VerticalAlignment = VerticalAlignment.Center }, TokenKeys.Syntax_Field));
        }
        GoToSource = details.Source is { } source ? Link(Placed(source), source) : null;
        if (GoToSource is { } link)
        {
            // Set apart from the #name before it, whose colour is near a link's.
            link.Margin = new Thickness(Gaps.Small, 0, 0, 0);
            link.VerticalAlignment = VerticalAlignment.Center;
            title.Add(link);
        }
        titleLine.Children.InsertRange(0, title);
        if (heading.Children.Count == 0)
        {
            heading.Children.Add(titleLine);
        }
        string classes = string.Join(" ", details.Classes.Select(c => "." + c).Concat(details.PseudoClasses));
        if (classes.Length > 0)
        {
            heading.Children.Add(new WrappingWords { Text = classes, Classes = { StyleClasses.Muted, StyleClasses.Caption } });
        }
        if (details.TemplatedParent is { } parent)
        {
            heading.Children.Add(new TextBlock { [ShownWords.TextProperty] = LiveTreeWords.TemplatePart(parent), Classes = { StyleClasses.Muted, StyleClasses.Caption } });
        }
        if (details.Source is null && details.NoSource is { } why)
        {
            heading.Children.Add(new WrappingWords { [ShownWords.TextProperty] = why.Said, Classes = { StyleClasses.Muted, StyleClasses.Caption } });
        }
        if (headingLink is { } keep)
        {
            heading.Children.Add(keep);
        }
        heading.Children.Add(failures);
        heading.Children.Add(read);
        ShowProperties();
        foreach (StyleReport style in details.Styles)
        {
            styles.Children.Add(StyleBlock(style));
        }
        if (details.Styles.Count == 0)
        {
            styles.Children.Add(new TextBlock { [ShownWords.TextProperty] = LiveTreeWords.NoStyleApplies, Classes = { StyleClasses.Muted } });
        }
        ShowLayout(details.Layout);
    }

    /// <summary>The chosen control's binding failures, each in its own words.</summary>
    private readonly StackPanel failures = new() { Spacing = Gaps.Hair };

    /// <summary>The chosen control's binding failures, under its heading.</summary>
    public IReadOnlyList<string> FailuresShown => [.. failures.Children.OfType<TextBlock>().Select(t => t.Text ?? string.Empty)];

    /// <summary>Shows the binding failures of the control chosen, none for one with no failure.</summary>
    public void ShowFailures(IReadOnlyList<Words> failed)
    {
        if (FailuresShown.SequenceEqual(failed.Select(f => f.Shown)))
        {
            return;
        }
        failures.Children.Clear();
        foreach (Words message in failed)
        {
            failures.Children.Add(Colored(new WrappingWords { Classes = { StyleClasses.Caption }, [ShownWords.TextProperty] = message }, TokenKeys.Error));
        }
    }

    /// <summary>What reading the chosen node ran of the game's code, under its heading.</summary>
    private readonly TextBlock read = new WrappingWords { Classes = { StyleClasses.Muted, StyleClasses.Caption }, IsVisible = false };

    /// <summary>What reading the chosen node ran of the game's code as shown; null for none.</summary>
    public string? ReadShown => read.IsVisible ? read.Text : null;

    /// <summary>Says what reading the chosen node ran of the game's code; null for nothing.</summary>
    public void ShowRead(Words? ran)
    {
        ShownWords.Set(read, TextBlock.TextProperty, ran);
        read.IsVisible = ran is not null;
    }

    /// <summary>The chosen control's link to its XAML, while it has one.</summary>
    public Button? GoToSource { get; private set; }

    /// <summary>The Styles page's blocks, a style each, in the order Avalonia takes them.</summary>
    public IReadOnlyList<Control> StyleBlocks => [.. styles.Children];

    public void ShowPage(LiveTreePage page)
    {
        Page = page;
        tabs.Choice = page;
        listed.Filtering = page == LiveTreePage.Properties;
        foreach (Control content in pages.Children)
        {
            content.IsVisible = Equals(content.Tag, page);
        }
    }

    /// <summary>The chosen element's properties as the filter and Defaults choose them. The same properties in the same order
    /// keep their rows, only a changed value's row handed its new one, so a read again or a filter heard late never takes an
    /// editor from under a press, which would lose the click.</summary>
    private void ShowProperties() => listed.Show(Details?.Properties ?? [], (shown, now) => shown == now);

    /// <summary>A row for whichever property the list hands its container: its name (a breakpoint's dot before it where it
    /// stops the app), its value, and where the value comes from, a link to its place where it has one.</summary>
    private Control PropertyRow()
    {
        PropertyRow grid = new() { Columns = columns };
        TextBlock label = grid.Label;
        Avalonia.Controls.Shapes.Ellipse dot = new() { Width = Dot, Height = Dot, Margin = new Thickness(0, 0, Gaps.Small, 0), VerticalAlignment = VerticalAlignment.Center };
        dot.Bind(Avalonia.Controls.Shapes.Shape.FillProperty, dot.GetResourceObservable(TokenKeys.Editor_Breakpoint));
        DockPanel.SetDock(dot, Dock.Left);
        grid.Named.Children.Insert(0, dot);
        TextBlock shown = grid.Value;
        TextBox editor = grid.Box;
        (ILiveValueCells From, LiveValueCell Cell)? made = null;
        editor.KeyDown += (_, e) =>
        {
            if (grid.DataContext is not PropertyValue value || e.Key is not (Key.Enter or Key.Escape))
            {
                return;
            }
            e.Handled = true;
            editing = null;
            Editing = null;
            if (e.Key == Key.Enter)
            {
                ValueSet?.Invoke(this, new PropertySet(value, editor.Text ?? string.Empty));
            }
            Show(value);
            listed.LetGo();
            ListKeys.Hold(properties);
        };
        editor.LostFocus += (_, _) =>
        {
            if (grid.DataContext is PropertyValue value && editing == value.Name)
            {
                editing = null;
                Editing = null;
                Show(value);
                // Once the keys have gone where they go: the row may leave the list with them.
                UiThread.Post(listed.LetGo);
            }
        };
        PropertiesRefreshed += () =>
        {
            if (grid.DataContext is PropertyValue value)
            {
                Show(value);
            }
        };
        return grid.Showing<PropertyValue>(Show);

        void Show(PropertyValue value)
        {
            label.Text = value.Name;
            // A breakpoint's dot before a property that stops the app when it changes.
            dot.IsVisible = Watched?.Invoke(value) == true;
            dot[ShownWords.TipProperty] = dot.IsVisible ? LiveTreeWords.StopsWhereChanged(value.Name) : null;
            label[ShownWords.TipProperty] = LiveTreeWords.PropertyOf(value.Name, value.Type, value.Owner);
            shown.Text = value.Value;
            bool typing = editing == value.Name;
            if (typing && !editor.IsVisible)
            {
                editor.Text = value.Value;
                Editing = editor;
                Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                {
                    editor.Focus();
                    editor.SelectAll();
                });
            }
            (bool edits, bool notes) = (false, false);
            if (Cells is { } cells && Details is { } chosen)
            {
                if (made is not { } kept || kept.From != cells)
                {
                    if (made is { } old)
                    {
                        grid.Children.Remove(old.Cell.Editor);
                        grid.Children.Remove(old.Cell.Note);
                    }
                    LiveValueCell cell = cells.Make();
                    grid.InValue(cell.Editor);
                    grid.Under(cell.Note);
                    made = (cells, cell);
                }
                (edits, notes) = made.Value.Cell.Show(chosen.Id, value);
                edits &= !typing;
            }
            if (made is { } shownCell)
            {
                shownCell.Cell.Editor.IsVisible = edits;
                shownCell.Cell.Note.IsVisible = notes;
            }
            grid.SplitFor(editor: made is not null);
            editor.IsVisible = typing;
            shown.IsVisible = !typing && !edits;
            Words from = value.Detail is { } detail ? LiveTreeWords.PartsApart(value.Source.Said, detail.Said) : value.Source.Said;
            grid.ShowSource(notes ? null : from, value.Place is { } place ? PropertyPlace.Of(place.File, place.Line, () => GoToRequested?.Invoke(this, place)) : null);
        }
    }

    /// <summary>A page's tab, as the window names it.</summary>
    private static Words TitleOf(LiveTreePage page) => page switch
    {
        LiveTreePage.Styles => LiveTreeWords.StylesPage,
        LiveTreePage.Layout => LiveTreeWords.LayoutPage,
        _ => LiveTreeWords.PropertiesPage,
    };

    private Control StyleBlock(StyleReport style)
    {
        StackPanel block = new() { Spacing = Gaps.Hair };
        DockPanel top = new();
        if (style.Place is { } place)
        {
            Button link = Link(Placed(place), place);
            DockPanel.SetDock(link, Dock.Right);
            top.Children.Add(link);
        }
        TextBlock selector = new TextBlock { Classes = { StyleClasses.Code, StyleClasses.Strong }, Text = style.Selector, TextWrapping = TextWrapping.Wrap };
        top.Children.Add(selector);
        block.Children.Add(top);
        block.Children.Add(new WrappingWords { [ShownWords.TextProperty] = LiveTreeWords.PartsApart(style.Kind.Said, style.Origin.Said), Classes = { StyleClasses.Muted, StyleClasses.Caption } });
        TextBlock state = new WrappingWords
        {
            Classes = { StyleClasses.Caption },
            [ShownWords.TextProperty] = style.Applies ? LiveTreeWords.Applies : LiveTreeWords.DoesNotApply(style.WhyNot?.Said ?? Words.Verbatim(string.Empty)),
        };
        Colored(state, style.Applies ? TokenKeys.Test_Passed : TokenKeys.TextMuted);
        block.Children.Add(state);
        foreach (SetterReport setter in style.Setters)
        {
            block.Children.Add(Setter(setter));
        }
        ListRow.Dim(selector, !style.Applies);
        return block;
    }

    private Control Setter(SetterReport setter)
    {
        StackPanel line = new() { Margin = new Thickness(Gaps.Indent, 0, 0, 0) };
        TextBlock text = new TextBlock { Classes = { StyleClasses.Code }, Text = $"{setter.Property}: {setter.Value}", TextWrapping = TextWrapping.Wrap };
        switch (setter.State)
        {
            case SetterStates.Overridden:
                text.TextDecorations = TextDecorations.Strikethrough;
                text.Classes.Add(StyleClasses.Muted);
                break;
            case SetterStates.Inactive:
                text.Classes.Add(StyleClasses.Muted);
                break;
        }
        line.Children.Add(setter.Place is { } place ? Link(text, place) : text);
        if (AppPlaces.OverriddenBy(setter) is { } by)
        {
            line.Children.Add(new WrappingWords { [ShownWords.TextProperty] = LiveTreeWords.OverriddenBy(by), Classes = { StyleClasses.Muted, StyleClasses.Caption }, Margin = new Thickness(Gaps.Wide, 0, 0, Gaps.Hair) });
        }
        return line;
    }

    private void ShowLayout(LayoutInfo info)
    {
        // The content's box at the middle: the bounds less the border and padding.
        Edges inside = new((info.Border?.Left ?? 0) + (info.Padding?.Left ?? 0), (info.Border?.Top ?? 0) + (info.Padding?.Top ?? 0),
            (info.Border?.Right ?? 0) + (info.Padding?.Right ?? 0), (info.Border?.Bottom ?? 0) + (info.Padding?.Bottom ?? 0));
        double width = Math.Max(0, info.Bounds.Width - inside.Left - inside.Right);
        double height = Math.Max(0, info.Bounds.Height - inside.Top - inside.Bottom);
        Control content = Centered($"{Number(width)} × {Number(height)}");
        Control padded = info.Padding is { } padding ? Boxed(LiveTreeWords.Padding, padding, content) : content;
        Control bordered = info.Border is { } border ? Boxed(LiveTreeWords.Border, border, padded) : padded;
        layout.Children.Add(Boxed(LiveTreeWords.Margin, info.Margin, bordered));
        Box where = info.InWindow ?? info.Bounds;
        layout.Children.Add(Fact(LiveTreeWords.Size, $"{Number(info.Bounds.Width)} × {Number(info.Bounds.Height)}"));
        layout.Children.Add(Fact(LiveTreeWords.InItsWindow, $"{Number(where.X)}, {Number(where.Y)}"));
        layout.Children.Add(Fact(LiveTreeWords.InItsParent, $"{Number(info.Bounds.X)}, {Number(info.Bounds.Y)}"));
        layout.Children.Add(Fact(LiveTreeWords.DesiredSize, $"{Number(info.DesiredWidth)} × {Number(info.DesiredHeight)}"));
        layout.Children.Add(Fact(LiveTreeWords.Alignment, $"{info.HorizontalAlignment}, {info.VerticalAlignment}"));
    }

    /// <summary>One of the layout's boxes: its name in its corner, its four sides' sizes around what it holds.</summary>
    private static Control Boxed(Words label, Edges edges, Control inner)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        TextBlock name = new() { [ShownWords.TextProperty] = label, Classes = { StyleClasses.Muted, StyleClasses.Caption }, Margin = new Thickness(Gaps.Tight, Gaps.Hair) };
        grid.Children.Add(name);
        grid.Children.Add(Side(edges.Top, 0, 1));
        grid.Children.Add(Side(edges.Left, 1, 0));
        Grid.SetRow(inner, 1);
        Grid.SetColumn(inner, 1);
        grid.Children.Add(inner);
        grid.Children.Add(Side(edges.Right, 1, 2));
        grid.Children.Add(Side(edges.Bottom, 2, 1));
        Border box = new() { BorderThickness = Hairlines.Round, Padding = new Thickness(Gaps.Hair), Child = grid };
        box.Bind(Border.BorderBrushProperty, box.GetResourceObservable(TokenKeys.Divider));
        return box;
    }

    private static TextBlock Side(double size, int row, int column)
    {
        TextBlock side = new() { Classes = { StyleClasses.Caption }, Text = Number(size), Margin = new Thickness(Gaps.Small, Gaps.Hair), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(side, row);
        Grid.SetColumn(side, column);
        return side;
    }

    private static Control Centered(string text)
    {
        Border content = new()
        {
            Padding = new Thickness(Gaps.Wide, Gaps.Small),
            Child = new TextBlock { Classes = { StyleClasses.Code }, Text = text, HorizontalAlignment = HorizontalAlignment.Center },
        };
        content.Bind(Border.BackgroundProperty, content.GetResourceObservable(TokenKeys.Selected));
        return content;
    }

    private static Control Fact(Words name, string value)
    {
        Grid grid = new() { ColumnDefinitions = new ColumnDefinitions("140,*") };
        TextBlock label = new() { [ShownWords.TextProperty] = name, Classes = { StyleClasses.Muted } };
        TextBlock shown = new TextBlock { Classes = { StyleClasses.Code }, Text = value, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(shown, 1);
        grid.Children.Add(label);
        grid.Children.Add(shown);
        return grid;
    }

    private static string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Whether two looks at a control found the same: every value alike, their lists item by item (a record compares
    /// its lists by reference).</summary>
    private static bool Same(ElementDetails a, ElementDetails b) =>
        a with { Classes = b.Classes, PseudoClasses = b.PseudoClasses, Properties = b.Properties, Styles = b.Styles } == b
        && a.Classes.SequenceEqual(b.Classes)
        && a.PseudoClasses.SequenceEqual(b.PseudoClasses)
        && a.Properties.SequenceEqual(b.Properties)
        && a.Styles.Count == b.Styles.Count
        && a.Styles.Zip(b.Styles).All(s => s.First with { Setters = s.Second.Setters } == s.Second && s.First.Setters.SequenceEqual(s.Second.Setters));

    /// <summary>A place in XAML as the window writes it: the file's name and the line, or the file alone for its root.</summary>
    public static string Placed(SourcePlace place) =>
        place.Line > 0 ? string.Create(CultureInfo.InvariantCulture, $"{System.IO.Path.GetFileName(place.File)}:{place.Line}") : System.IO.Path.GetFileName(place.File);

    private Button Link(string text, SourcePlace place) =>
        Link(new TextBlock { Classes = { StyleClasses.Caption }, Text = text, TextTrimming = TextTrimming.CharacterEllipsis }, place);

    private Button Link(Control content, SourcePlace place)
    {
        Button link = new() { Classes = { StyleClasses.Link }, Content = content, HorizontalAlignment = HorizontalAlignment.Left };
        link[ShownWords.TipProperty] = LiveTreeWords.GoTo(place.Line > 0 ? string.Create(CultureInfo.InvariantCulture, $"{place.File}:{place.Line}") : place.File);
        link.Click += (_, _) => GoToRequested?.Invoke(this, place);
        return link;
    }

    private static T Colored<T>(T text, string token) where T : TextBlock
    {
        text.Bind(TextBlock.ForegroundProperty, text.GetResourceObservable(token));
        return text;
    }

}
