using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.App.Docking;
using Passenger.App.History;
using Passenger.App.State;
using Passenger.App.Tables;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Lsp;
using Passenger.Text;

namespace Passenger.App.Editors;

/// <summary>A tab of an editor group: a file, whether it is the one its group shows, and whether it is pinned.</summary>
public sealed class EditorTab(OpenDocument document) : Observable
{
    private bool isActive;
    private bool isPinned;

    public OpenDocument Document { get; } = document;

    public bool IsActive
    {
        get => isActive;
        set => Set(ref isActive, value);
    }

    /// <summary>Pin Tab: it stands left of the unpinned tabs, and Close Others, Close All and closing by side leave it
    /// open.</summary>
    public bool IsPinned
    {
        get => isPinned;
        set => Set(ref isPinned, value);
    }
}

/// <summary>One editor of a split: its tabs (the pinned ones first), its navigation bar, its find bar and its editor,
/// which shows the active tab's file. A file may be open in two groups at once (Split Right on it), each with its own
/// carets and scroll over the one text.</summary>
public sealed class EditorGroup : DockPanel
{
    private readonly EditorArea area;
    private readonly ObservableCollection<EditorTab> tabs = [];

    /// <summary>The tabs this group has shown, the latest first, each once and only while it is on the strip: what the
    /// group goes back to as its tab shown closes.</summary>
    private readonly List<EditorTab> shownOrder = [];
    private readonly Dictionary<OpenDocument, (SelectionSet Selections, Vector Scroll)> views = [];
    private readonly Border tabBar;

    /// <summary>The layouts of a file with a pane of its own on the tab strip, shown while the group shows one.</summary>
    private readonly StackPanel layoutModes;
    private readonly ToggleButton editorOnly;
    private readonly ToggleButton editorAndPane;
    private readonly ToggleButton paneOnly;

    /// <summary>The mark of a file shown with its pane, Editor and Preview's, turned a quarter while the pane stands under
    /// the editor; the pane's own mark is Preview Only's.</summary>
    private readonly PathIcon splitMark = SplitMark();

    private readonly ItemsControl strip;
    private readonly ScrollViewer stripView;

    /// <summary>At the strip's end, shown while tabs are out of its sight: the list of them.</summary>
    private readonly Button hiddenTabs;

    /// <summary>The editor's place under the theme's picture and a pane of its file's own beside it, or under it in a narrow
    /// group: the group's own child, before which the bars over the body go. The picture is the editor's alone, so a preview
    /// beside it shows its file on the preview's own ground.</summary>
    private readonly ToolWindows.PaneSplit body;

    /// <summary>The editor and what shows over it in its stead: a diff, an asset, a table, a Godot project's page.</summary>
    private readonly Panel editorPlace;
    private readonly Banner banner = new();
    private readonly Button bannerLink;

    /// <summary>The banner's way to the merge window, while the file shown is in conflict.</summary>
    private readonly Button mergeLink;

    /// <summary>The banner's answers for a text typed in the file shown and never saved.</summary>
    private readonly Button putBackLink;
    private readonly Button compareLink;
    private readonly Button hideLink;
    private EditorTab? active;
    private EditorTabsPlace tabsPlace;

    /// <summary>The line of the page's edge the tabs across the top stand on, past the strip's inset.</summary>
    private readonly Border tabLine = Panels.Line(VerticalAlignment.Bottom);

    /// <summary>The table over the editor for a CSV or workbook, made as the group first shows one.</summary>
    private TableViewer? tables;

    /// <summary>The Godot project page over a project.godot's editor, made as the group first shows one.</summary>
    private Godot.GodotPageViewer? godotPage;

    /// <summary>This group's view of the active asset (its bitmap or face belongs to the document, not this control), of
    /// release notes the app carries, rendered, or of a diff's tab, in the editor's place.</summary>
    private Control? preview;

    /// <summary>What a group with no tab says in the editor's place, made as it first says something.</summary>
    private ToolWindows.EmptyState? said;

    /// <summary>Has the group say why it has no tab, while it has none (the files of a split it waits for).</summary>
    public void Say(Words words)
    {
        if (said is null)
        {
            said = new ToolWindows.EmptyState();
            editorPlace.Children.Add(said);
        }
        said.Say(words);
        FollowSaid();
    }

    /// <summary>What the group says in the editor's place, as it shows; null while it has a tab or nothing to say.</summary>
    public string? Said => said is { IsVisible: true } shown ? shown.Text : null;

    private void FollowSaid() => said?.IsVisible = tabs.Count == 0;

    public EditorGroup(EditorArea area)
    {
        this.area = area;
        tabs.CollectionChanged += (_, _) =>
        {
            FollowSaid();
            area.TabsChanged();
        };
        Editor = new CodeEditor { IsVisible = false };
        Gutter = new EditorGutter(Editor);
        Find = new FindBar { [DockProperty] = Dock.Top };
        strip = new ItemsControl
        {
            ItemsSource = tabs,
            ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Orientation = Orientation.Horizontal }),
        };
        ReusedRows.Use(strip, Tab);
        editorOnly = LayoutButton(ToolButtons.Toggle(IconKeys.DocumentText, ActionTitles.EditorOnly), PaneView.Editor);
        editorAndPane = LayoutButton(ToolButtons.Give(new ToggleButton(), splitMark, ActionTitles.EditorAndPreview), PaneView.Split);
        paneOnly = LayoutButton(ToolButtons.Toggle(IconKeys.Preview, ActionTitles.PreviewOnly), PaneView.Preview);
        layoutModes = new StackPanel
        {
            Orientation = Orientation.Horizontal, IsVisible = false, [DockProperty] = Dock.Right,
            Children = { editorOnly, editorAndPane, paneOnly },
        };
        stripView = TabStrips.ScrollingAcross(strip);
        // A narrower strip may leave the active tab out of sight.
        stripView.SizeChanged += (_, _) => RevealActive();
        hiddenTabs = ToolButtons.Of(IconKeys.ChevronDown, EditorWords.HiddenTabs, () => area.HiddenTabsAsked(this));
        hiddenTabs.Classes.Add(StyleClasses.TabStripTool);
        hiddenTabs.Name = "HiddenTabs";
        hiddenTabs.IsVisible = false;
        hiddenTabs[DockProperty] = Dock.Right;
        // Tabs come, go, widen or scroll: the list's button shows while some are out of sight.
        stripView.ScrollChanged += (_, _) => hiddenTabs.IsVisible = HiddenTabs.Count > 0;
        tabBar = new Border
        {
            Classes = { StyleClasses.TabStrip },
            [DockProperty] = Dock.Top,
            Child = new Panel
            {
                Children =
                {
                    tabLine,
                    new DockPanel { Children = { hiddenTabs, layoutModes, stripView } },
                    new ThemeBackdrop(BackgroundPlaces.Frame),
                },
            },
        };
        tabBar.Styles.Add(MarkedEdge());
        tabBar.SizeChanged += (_, _) => FollowEdge();
        hideLink = UnsavedLink(WindowWords.HideBanner, UnsavedAnswer.Hide, "HideUnsavedLink");
        compareLink = UnsavedLink(EditorWords.CompareUnsaved, UnsavedAnswer.Compare, "CompareUnsavedLink");
        putBackLink = UnsavedLink(EditorWords.PutUnsavedBack, UnsavedAnswer.PutBack, "PutUnsavedBackLink");
        bannerLink = banner.Link(null, () => active?.Document.NoticeAction?.Run());
        bannerLink.Name = "BannerLink";
        bannerLink.IsVisible = false;
        mergeLink = banner.Link(Vcs.VcsWords.MergeEllipsis, () =>
        {
            if (active?.Document is { InConflict: true } conflicted)
            {
                area.MergeAsked(conflicted);
            }
        });
        mergeLink.Name = "MergeLink";
        mergeLink.IsVisible = false;
        Navigation = new NavigationBar(area, this);
        Children.Add(tabBar);
        Children.Add(Navigation.Bar);
        Children.Add(banner);
        Children.Add(Find);
        editorPlace = new Panel { Children = { Editor } };
        // The picture over the editor's place, whatever it holds, in a panel of their own; never over the pane beside it.
        body = new ToolWindows.PaneSplit(new Panel { Children = { editorPlace, new ThemeBackdrop(BackgroundPlaces.Editor) } }, null, "*,1,*");
        body.DirectionChanged += (_, _) =>
        {
            splitMark.RenderTransform = body.IsStacked ? new RotateTransform(90) : null;
            FollowSplitWords();
        };
        Children.Add(body);
        // The group the person works in is the area's active one; while a table lies over the editor, the table takes its focus.
        Editor.GotFocus += (_, _) =>
        {
            area.SetActiveGroup(this);
            if (tables is { ShowsTable: true })
            {
                tables.TakeKeys();
            }
            else if (godotPage is { ShowsPage: true })
            {
                godotPage.Body.Focus();
            }
        };
        Editor.WentTo += (_, offset) =>
        {
            tables?.Reveal(offset);
            godotPage?.Reveal();
            if (previewAlone)
            {
                Markdown?.Reveal(offset);
            }
        };
        Editor.SelectionChanged += (_, _) =>
        {
            if (active is not null && Editor.Document == active.Document.Text)
            {
                active.Document.Selections = Editor.Selections;
            }
        };
        AddHandler(PointerPressedEvent, (_, _) => area.SetActiveGroup(this), RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>A link of the banner over a file with a text never saved, hidden until it has one.</summary>
    private Button UnsavedLink(Words text, UnsavedAnswer answer, string name)
    {
        Button link = banner.Link(text, () =>
        {
            if (active?.Document is { LeftUnsaved: not null } document)
            {
                area.AnswerUnsaved(document, answer);
            }
        });
        link.Name = name;
        link.IsVisible = false;
        return link;
    }

    /// <summary>A layout's button on the tab strip of a file with a pane of its own, asking for its kind's action as its keys
    /// do, pressed while its layout is in force.</summary>
    private ToggleButton LayoutButton(ToggleButton button, PaneView view)
    {
        button.Classes.Add(StyleClasses.TabStripTool);
        button.Click += (_, _) =>
        {
            area.Ask(this, PaneActions(view).Action);
            // It says what is in force once its action ran, or was refused.
            FollowLayouts();
        };
        return button;
    }

    /// <summary>The kind of pane the file shown has beside its editor, null while the group shows a file with none.</summary>
    internal PaneKind? ShownKind => active?.Document is { } shown && InEditor(shown) ? area.KindOf(shown) : null;

    /// <summary>How the file shown stands with its pane: its kind's layout, or its editor alone while another group holds
    /// the pane; null while the group shows a file with none.</summary>
    internal PaneView? ShownView => active?.Document is { } shown && ShownKind is { } kind
        ? PaneElsewhere ? PaneView.Editor : area.LayoutOf(shown, kind).View
        : null;

    /// <summary>A layout's action and title for the kind of file shown: a form's code and design, else a file's editor and
    /// preview.</summary>
    private (string Action, Words Title) PaneActions(PaneView view) => (ShownKind == PaneKind.Form, view) switch
    {
        (true, PaneView.Editor) => (AppActions.FormCodeOnly, EditorWords.CodeOnly),
        (true, PaneView.Split) => (AppActions.FormCodeAndDesign, EditorWords.CodeAndDesign),
        (true, _) => (AppActions.FormDesignOnly, EditorWords.DesignOnly),
        (false, PaneView.Editor) => (AppActions.EditorOnly, ActionTitles.EditorOnly),
        (false, PaneView.Split) => (AppActions.EditorAndPreview, ActionTitles.EditorAndPreview),
        _ => (AppActions.PreviewOnly, ActionTitles.PreviewOnly),
    };

    /// <summary>The layout buttons' words: what a press does, which for both shown is to turn them.</summary>
    private void FollowSplitWords()
    {
        PaneKind? kind = ShownKind;
        foreach ((ToggleButton button, PaneView view) in (ReadOnlySpan<(ToggleButton, PaneView)>)[(editorOnly, PaneView.Editor), (paneOnly, PaneView.Preview)])
        {
            (string action, Words title) = PaneActions(view);
            ActionTips.Set(button, action, title);
        }
        (string split, Words both) = PaneActions(PaneView.Split);
        ActionTips.Set(editorAndPane, split, kind is not { } of || ShownView != PaneView.Split ? both
            : of == PaneKind.Form ? SideUnder ? EditorWords.DesignBesideCode : EditorWords.DesignUnderCode
            : SideUnder ? EditorWords.PreviewBesideEditor : EditorWords.PreviewUnderEditor);
    }

    /// <summary>The way Editor and Preview pressed again stands the preview: under the editor (true) or beside it (false),
    /// null as the group's shape stands it.</summary>
    internal bool? TurnedSplit => body.Turned;

    /// <summary>Whether this is the group the person works in; the others mark their file quieter.</summary>
    public bool IsCurrent
    {
        get => isCurrent;
        set
        {
            isCurrent = value;
            CurrentChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool isCurrent = true;

    private event EventHandler? CurrentChanged;

    public CodeEditor Editor { get; }

    /// <summary>The bar over the editor naming where its caret is in the file's outline.</summary>
    public NavigationBar Navigation { get; }

    /// <summary>The columns of the editor's gutter, fed from the file it shows.</summary>
    public EditorGutter Gutter { get; }

    /// <summary>The pane of the file the editor shows (a XAML file's preview, a Markdown file's), half the group at first
    /// and resized by the hairline between them: beside the editor, or under it where the group is narrow and tall as
    /// a tool window's two panes stand (<see cref="ToolWindows.PaneSplit"/>), so each keeps a width to read; null for none.
    /// Another file's pane takes the place the last one was given; one another group holds comes only as
    /// <see cref="EditorArea.Hand"/> gives it.</summary>
    public Control? Side
    {
        get => body.Second;
        set
        {
            Control? given = value is null ? null : area.Hand(value, this);
            PaneElsewhere = given != value;
            body.Second = given;
        }
    }

    /// <summary>Whether the file shown has a pane of its own that another group holds, this one showing its editor alone.</summary>
    internal bool PaneElsewhere { get; private set; }

    /// <summary>The file's pane goes to another group showing the file, this one showing its editor alone meanwhile.</summary>
    internal void LetPaneGo()
    {
        body.Second = null;
        PaneElsewhere = true;
        FollowLayouts();
    }

    /// <summary>Whether the pane of the file's own stands under the editor rather than beside it.</summary>
    public bool SideUnder => body.IsStacked;

    /// <summary>The editor split with its preview, as the strip marks a file shown with it.</summary>
    private static PathIcon SplitMark()
    {
        PathIcon mark = new();
        mark.Bind(PathIcon.DataProperty, mark.GetResourceObservable(IconKeys.Diff));
        return mark;
    }

    public FindBar Find { get; }

    /// <summary>The group's own preview of its Markdown file, made as it first shows one.</summary>
    private MarkdownPreview? markdown;

    /// <summary>Whether the file's pane stands alone in its editor's place.</summary>
    private bool previewAlone;

    /// <summary>The group's own picture of its SVG file, made as it first shows one.</summary>
    private SvgPreview? svg;

    /// <summary>The group's own results of a SQL console, made as it first shows one.</summary>
    private Database.SqlConsoleView? consoleView;

    /// <summary>The group's own page of its HTML file, made as it first shows one.</summary>
    private HtmlPreview? html;

    /// <summary>The page beside the editor while it shows one of an HTML file, else null.</summary>
    public HtmlPreview? Html => Side as HtmlPreview;

    /// <summary>The preview beside the editor while it shows one of a Markdown file, else null.</summary>
    public MarkdownPreview? Markdown => Side as MarkdownPreview;

    /// <summary>The picture beside the editor while it shows one of an SVG file, else null.</summary>
    public SvgPreview? Svg => Side as SvgPreview;

    /// <summary>A file shown in the editor that has a pane of its own (<see cref="EditorArea.KindOf"/>) shows its editor, the
    /// pane or both as its kind's layout says, the keys going with what is left where they were in what went; a SQL console
    /// has its results under it; any other file has none.</summary>
    internal void FollowSidePreview()
    {
        OpenDocument? document = active?.Document is { } shown && InEditor(shown) ? shown : null;
        PaneKind? kind = document is null ? null : area.KindOf(document);
        PaneLayout layout = kind is { } of ? area.LayoutOf(document!, of) : default;
        Database.SqlConsole? console = document is not null && Database.SqlConsole.Speaks(document.Language) ? area.ConsoleOf?.Invoke(document) : null;
        Control? pane = kind is null || layout.View == PaneView.Editor ? null : kind switch
        {
            PaneKind.Markdown => markdown ??= area.Zooming(new MarkdownPreview(Editor, area)),
            PaneKind.Svg => svg ??= new SvgPreview(),
            PaneKind.Html => html ??= new HtmlPreview(area),
            PaneKind.Form => area.DesignOf?.Invoke(document!),
            _ => area.XamlPaneOf?.Invoke(document!),
        };
        if (console is not null && area.MakeConsoleView is { } make)
        {
            pane = consoleView ??= make();
        }
        bool editorKeys = Editor.IsKeyboardFocusWithin;
        bool sideKeys = Side is { IsKeyboardFocusWithin: true };
        Side = pane;
        pane = Side;
        FollowLayouts();
        bool previewOnly = kind is not null && pane is not null && layout.View == PaneView.Preview;
        bool moveKeys = previewOnly ? editorKeys : kind is not null && layout.View == PaneView.Editor && sideKeys;
        body.SetPresentation(kind is not null ? layout.Stacked : console is not null ? true : null, previewOnly);
        markdown?.Show(pane == markdown ? document : null);
        if (pane is MarkdownPreview page && previewAlone && !previewOnly)
        {
            page.EditorShown();
        }
        if (pane != markdown && area.LayoutOf(PaneKind.Markdown).View == PaneView.Editor)
        {
            markdown?.Forget();
        }
        svg?.Show(pane == svg ? document : null);
        html?.Show(pane == html ? document : null);
        consoleView?.Show(pane == consoleView ? console : null);
        previewAlone = previewOnly;
        if (moveKeys)
        {
            FocusShown();
        }
    }

    /// <summary>The results of the console the group shows, under its SQL, while it shows one.</summary>
    public Database.SqlConsoleView? Console => Side as Database.SqlConsoleView;

    /// <summary>The strip's layouts show for a file with a pane of its own, the one in force pressed, each tip naming the
    /// action it runs.</summary>
    internal void FollowLayouts()
    {
        PaneView? view = ShownView;
        layoutModes.IsVisible = view is not null;
        editorOnly.IsChecked = view == PaneView.Editor;
        editorAndPane.IsChecked = view == PaneView.Split;
        paneOnly.IsChecked = view == PaneView.Preview;
        FollowSplitWords();
    }

    public IReadOnlyList<EditorTab> Tabs => tabs;
    public OpenDocument? Active => active?.Document;
    public bool Has(OpenDocument document) => tabs.Any(t => t.Document == document);

    /// <summary>The tabs out of the strip's sight, wholly or in part, in its order.</summary>
    public IReadOnlyList<EditorTab> HiddenTabs
    {
        get
        {
            bool down = tabsPlace != EditorTabsPlace.Top;
            double from = down ? stripView.Offset.Y : stripView.Offset.X;
            double to = from + (down ? stripView.Viewport.Height : stripView.Viewport.Width);
            return [.. tabs.Where(tab => strip.ContainerFromItem(tab) is not Control shown
                || (down ? shown.Bounds.Y : shown.Bounds.X) < from - 0.5 || (down ? shown.Bounds.Bottom : shown.Bounds.Right) > to + 0.5)];
        }
    }

    /// <summary>Where its tabs stand: a row across its top that scrolls, or a column down its left or right side, each tab
    /// as wide as the column.</summary>
    public EditorTabsPlace TabsPlace
    {
        get => tabsPlace;
        set
        {
            if (value == tabsPlace)
            {
                return;
            }
            tabsPlace = value;
            bool down = value != EditorTabsPlace.Top;
            tabBar[DockProperty] = value switch { EditorTabsPlace.Left => Dock.Left, EditorTabsPlace.Right => Dock.Right, _ => Dock.Top };
            tabBar.Classes.Set(StyleClasses.SideTabs, down);
            strip.ItemsPanel = new FuncTemplate<Panel?>(() => new StackPanel { Orientation = down ? Orientation.Vertical : Orientation.Horizontal });
            stripView.HorizontalScrollBarVisibility = down ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;
            stripView.VerticalScrollBarVisibility = down ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            hiddenTabs[DockProperty] = down ? Dock.Bottom : Dock.Right;
            layoutModes[DockProperty] = down ? Dock.Top : Dock.Right;
            tabBar.Styles.Clear();
            tabBar.Styles.Add(down ? SideShadows(value) : MarkedEdge());
            FollowEdge();
            // Every tab made again for the new direction.
            ReusedRows.Use(strip, Tab);
            RevealActive();
        }
    }

    /// <summary>The line round the group's page (<see cref="Panels"/>), which its holder lays over it: under its tabs across the
    /// top, whose strip draws it along their foot, or beside those down a side.</summary>
    internal Border Edge { get; } = Panels.Edge();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == Panels.GapProperty)
        {
            FollowEdge();
        }
    }

    private void FollowEdge()
    {
        bool across = tabsPlace == EditorTabsPlace.Top;
        tabBar.Classes.Set(StyleClasses.Apart, Panels.GetGap(this) > 0);
        tabLine.IsVisible = across;
        tabLine.Margin = new Thickness(-tabBar.Padding.Left, 0, -tabBar.Padding.Right, 0);
        Edge.BorderThickness = across ? Hairlines.OpenAbove : Hairlines.Round;
        Edge.Margin = tabsPlace switch
        {
            EditorTabsPlace.Left => new Thickness(tabBar.Bounds.Width, 0, 0, 0),
            EditorTabsPlace.Right => new Thickness(0, 0, tabBar.Bounds.Width, 0),
            _ => new Thickness(0, Math.Max(0, tabBar.Bounds.Height - Hairlines.Width), 0, 0),
        };
    }

    /// <summary>The most of a group's width its tabs down a side take, so a narrow group (a small window's, a split's) keeps
    /// the rest for the code, the tabs' names ending sooner in their ellipsis.</summary>
    private const double SideTabsShare = 1.0 / 3;

    protected override Size MeasureOverride(Size availableSize)
    {
        // Set before the column is measured, so it is laid out once at its width.
        double most = tabsPlace == EditorTabsPlace.Top ? double.PositiveInfinity : availableSize.Width * SideTabsShare;
        if (!tabBar.MaxWidth.Equals(most))
        {
            tabBar.MaxWidth = most;
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>The open tab's chosen mark in a row across the top: along the edge the theme gives a breadth, its foot, or its
    /// top where the tab is joined to the editor under it.</summary>
    private Style MarkedEdge()
    {
        Style mark = new(x => x.OfType<Border>().Class(StyleClasses.Tab).Child().OfType<Panel>().Child().OfType<ChosenMark>());
        mark.Setters.Add(new Setter(ChosenMark.SideProperty, tabBar.GetResourceObservable(TokenKeys.TabMark, edges => edges is Thickness { Top: > 0 } ? Dock.Top : Dock.Bottom).ToBinding()));
        return mark;
    }

    /// <summary>The theme's open tab down a side: a line its shadow draws inside the tab along its top drawn along the
    /// side toward the editor instead, so the tab still reads as joined to it; a shadow cast outside it stays as it is.</summary>
    private Styles SideShadows(EditorTabsPlace place)
    {
        Style active = new(x => x.OfType<Border>().Class(StyleClasses.Tab).Class(StyleClasses.Active));
        active.Setters.Add(new Setter(Border.BoxShadowProperty, tabBar.GetResourceObservable(TokenKeys.TabShadow, shadow => shadow is BoxShadows shadows ? Turned(shadows) : shadow).ToBinding()));
        // A split the person is not working in draws its open tab plainly, as across the top.
        Style elsewhere = new(x => x.OfType<Border>().Class(StyleClasses.Tab).Class(StyleClasses.Active).Class(StyleClasses.Elsewhere));
        elsewhere.Setters.Add(new Setter(Border.BoxShadowProperty, new BoxShadows(default)));
        return [active, elsewhere];

        BoxShadows Turned(BoxShadows shadows)
        {
            BoxShadow[] each = [.. Enumerable.Range(0, shadows.Count).Select(i => shadows[i] is { IsInset: true } inset
                ? inset with { OffsetX = place == EditorTabsPlace.Left ? -inset.OffsetY : inset.OffsetY, OffsetY = place == EditorTabsPlace.Left ? inset.OffsetX : -inset.OffsetX }
                : shadows[i])];
            return each.Length == 0 ? shadows : new BoxShadows(each[0], each[1..]);
        }
    }

    /// <summary>The button at the strip's end that lists the tabs out of its sight, shown while there are some.</summary>
    public Button HiddenTabsButton => hiddenTabs;

    /// <summary>A tab gone to from the list of those hidden, as a click on it goes: this group the one worked in, its file
    /// shown and scrolled into the strip's sight, with the keys.</summary>
    public void GoTo(OpenDocument document)
    {
        area.SetActiveGroup(this);
        Show(document);
        area.Activated(this);
        FocusShown();
    }

    /// <summary>The strip of tabs, where a dragged tab drops to go into this group at a place.</summary>
    public Control TabStrip => tabBar;

    /// <summary>Adds a file's tab after the active one (or at an index), without showing it: among the pinned tabs if it
    /// is pinned, else after them.</summary>
    public void Add(OpenDocument document, int? index = null, bool pinned = false)
    {
        if (Has(document))
        {
            return;
        }
        int at = index ?? (active is null ? tabs.Count : tabs.IndexOf(active) + 1);
        int fence = tabs.Count(t => t.IsPinned);
        tabs.Insert(pinned ? Math.Clamp(at, 0, fence) : Math.Clamp(at, fence, tabs.Count), new EditorTab(document) { IsPinned = pinned });
        document.Text.Changed += OnTabTextChanged;
    }

    public bool IsPinned(OpenDocument document) => tabs.FirstOrDefault(t => t.Document == document)?.IsPinned == true;

    /// <summary>Pins a tab, which goes to the end of the pinned ones, or unpins it, which goes to just after them.</summary>
    public void Pin(OpenDocument document, bool pinned)
    {
        if (tabs.FirstOrDefault(t => t.Document == document) is not { } tab || tab.IsPinned == pinned)
        {
            return;
        }
        tab.IsPinned = pinned;
        tabs.Move(tabs.IndexOf(tab), tabs.Count(t => t.IsPinned && t != tab));
        // A pinned diff is one the person keeps, so it no longer follows the Commit window's choice.
        if (pinned)
        {
            document.Diff?.Keep();
        }
    }

    /// <summary>A hidden tab's kept carets follow what changes its text meanwhile (a reload, a rename), as the shown one's do;
    /// release notes shown are drawn again from their new text (a build that carries others).</summary>
    private void OnTabTextChanged(object? sender, DocumentChangedEventArgs e)
    {
        EditorTab? tab = null;
        for (int i = 0; i < tabs.Count && tab is null; i++)
        {
            tab = tabs[i].Document.Text == sender ? tabs[i] : null;
        }
        if (tab is null)
        {
            return;
        }
        if (tab == active && tab.Document.IsReleaseNotes && preview is not null)
        {
            ClearPreview();
            preview = PreviewOf(tab.Document);
            editorPlace.Children.Add(preview);
        }
        else if (tab != active && views.TryGetValue(tab.Document, out (SelectionSet Selections, Vector Scroll) view))
        {
            views[tab.Document] = (TextEditing.MapThrough(view.Selections, e.Edits).Clamp(e.After.Length), view.Scroll);
        }
    }

    /// <summary>What shows in the editor's place for a tab that is no text to edit: a diff, an asset's preview, or release
    /// notes rendered.</summary>
    private Control PreviewOf(OpenDocument document) =>
        document.DatabaseTab is { } database ? database.Make() : document.Tool is { } tool ? tool.Make() : document.Diff is { } diff ? diff.Make() : document.Asset is { } asset ? new AssetPreviewControl(asset) : area.Zooming(new ReleaseNotesView(document, area.Browse));

    /// <summary>The diff this group shows while it shows a diff's tab, else null.</summary>
    public Vcs.DiffView? Diff => preview as Vcs.DiffView;

    /// <summary>The active tab scrolled into the strip's sight once it is laid out, however many tabs crowd the strip.</summary>
    private void RevealActive() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (active is not null && strip.ContainerFromItem(active) is { } tab)
        {
            tab.BringIntoView();
        }
    }, Avalonia.Threading.DispatcherPriority.Loaded);

    /// <summary>The width Vim's gq wraps a file at where textwidth is not set: its .editorconfig's max_line_length, 0 for none.</summary>
    private static int LineLengthOf(OpenDocument document) => EditorConfig.Number(document.Conventions["max_line_length"]) ?? 0;

    /// <summary>The editor refusing changes while the file shown is read-only, Vim mode saying why in Refusals' words.</summary>
    private void FollowReadOnly(OpenDocument document)
    {
        Editor.IsReadOnly = document.IsReadOnly;
        Editor.ReadOnlyWhy = document.ReadOnlyWhy;
    }

    /// <summary>Whether the editor shows the file, rather than a view of its own in the editor's place.</summary>
    private static bool InEditor(OpenDocument document) => document.Asset is null && !document.IsReleaseNotes && !document.OfNoFile;

    /// <summary>Gives the keys to what shows the file: a diff's side that takes them, its preview or rendered notes, which its keys
    /// move through, else the editor; given them as by Tab (<paramref name="method"/>), it draws the ring round it. False
    /// where it could not take them.</summary>
    public bool FocusShown(NavigationMethod method = NavigationMethod.Unspecified) => preview switch
    {
        not null when active?.Document.DatabaseTable is not null && preview.GetVisualDescendants().OfType<CellGrid>().FirstOrDefault() is { } cells => cells.Focus(method),
        Vcs.DiffView diff => diff.Keyed.Focus(method),
        ToolTabView tool => tool.Window.TakeKeys(method),
        not null => preview.Focus(method),
        _ when previewAlone && Side is { } pane => pane.Focus(method),
        _ => Editor.Focus(method),
    };

    /// <summary>Shows a file's text, its asset preview or rendered release notes, or a diff, keeping the carets and scroll of the
    /// text it replaces. A preview detaches the hidden text editor so editing commands cannot change the previous file; a view
    /// in the editor's place that had the keys (a diff's side, a preview) gives them to what shows the file now.</summary>
    public void Show(OpenDocument document)
    {
        Add(document);
        if (active?.Document == document && (Editor.IsVisible || preview is not null))
        {
            return;
        }
        bool keys = preview?.IsKeyboardFocusWithin == true;
        MarkdownPreview? page = Markdown is { IsKeyboardFocusWithin: true } held ? held : null;
        ShowIn(document);
        // A Markdown preview that had the keys keeps them while it stays, showing the next file.
        if (keys || page is { IsKeyboardFocusWithin: false })
        {
            FocusShown();
        }
    }

    private void ShowIn(OpenDocument document)
    {
        Keep();
        if (active is not null)
        {
            active.IsActive = false;
            active.Document.PropertyChanged -= OnDocumentChanged;
        }
        active = tabs.First(t => t.Document == document);
        active.IsActive = true;
        shownOrder.Remove(active);
        shownOrder.Insert(0, active);
        RevealActive();
        document.PropertyChanged += OnDocumentChanged;
        ClearPreview();
        if (!InEditor(document))
        {
            Find.Detach();
            Editor.Detach();
            Gutter.Clear();
            Editor.IsReadOnly = true;
            Editor.IsVisible = false;
            Side = null;
            tables?.Hide();
            godotPage?.Hide();
            preview = PreviewOf(document);
            editorPlace.Children.Add(preview);
            ShowBanner(document);
            tabBar.IsVisible = true;
            Navigation.Show(null);
            FollowSidePreview();
            return;
        }
        (SelectionSet selections, Vector scroll) = views.TryGetValue(document, out (SelectionSet Selections, Vector Scroll) view) ? view : (document.Selections, document.Scroll);
        Editor.SetGuideSource(document.Language.Blocks, document.Conventions["max_line_length"]);
        ThemeLanguages.Follow(Editor, document.Language.Id);
        Editor.LineCommentPrefix = document.Language.LineComment;
        Editor.BlockComment = document.Language.BlockComment;
        Editor.Markup = document.Language.Markup;
        Editor.Indent = document.Indentation.Options;
        Editor.LineLength = LineLengthOf(document);
        Editor.ReindentsPaste = document.Language.ReindentsPaste;
        Editor.StringsOfPaste = document.StringsOfPaste;
        Editor.ShowWhitespaces = document.ShowWhitespaces;
        // Its decorations are the file's, which every editor showing it reads.
        Editor.Show(document.Text, selections, scroll, document.SoftWrap, document.Decorations);
        Editor.Highlighter = document.Highlighter;
        ShownWords.SetName(Editor, document.Titled);
        Gutter.Show(document);
        FollowReadOnly(document);
        ShowBanner(document);
        Editor.IsVisible = true;
        tabBar.IsVisible = true;
        Navigation.Show(document);
        ShowTable(document);
        ShowGodotPage(document);
        AttachFind();
        FollowSidePreview();
    }

    /// <summary>The find bar on the file shown: its text, or its table while one lies over it; a read-only file's replace row
    /// greyed, saying why.</summary>
    private void AttachFind() =>
        Find.Attach(Editor, Table, Active?.ReadOnlyWhy);

    /// <summary>The table of the file shown, while it is a CSV, a workbook or a resource, null otherwise.</summary>
    public CellGrid? Table => tables is { ShowsTable: true } ? tables.View : null;

    /// <summary>The bar and grid of a table file over the editor, or none for any other file.</summary>
    private void ShowTable(OpenDocument document)
    {
        if (TableFile.For(document) is not { } file)
        {
            tables?.Hide();
            return;
        }
        if (tables is null)
        {
            tables = new TableViewer();
            Children.Insert(Children.IndexOf(body), tables.Bar);
            // Over the editor in its place, so a XAML-like pane beside it is never covered.
            editorPlace.Children.Add(tables.Body);
            tables.Switched += (_, _) =>
            {
                AttachFind();
                if (tables.ShowsTable)
                {
                    tables.TakeKeys();
                }
                else
                {
                    Editor.Focus();
                }
            };
            tables.Body.GotFocus += (_, _) => area.SetActiveGroup(this);
            tables.Refused += (_, why) => area.Refuse(why);
        }
        tables.Show(file);
        ShownWords.SetName(tables.View, document.Titled);
    }

    /// <summary>The page of a Godot project over its project.godot's editor (its bar whichever shows), or none for any other file.</summary>
    private void ShowGodotPage(OpenDocument document)
    {
        if (area.GodotPages?.For(document) is not { } file)
        {
            godotPage?.Hide();
            return;
        }
        if (godotPage is null)
        {
            godotPage = new Godot.GodotPageViewer();
            Children.Insert(Children.IndexOf(body), godotPage.Bar);
            editorPlace.Children.Add(godotPage.Body);
            godotPage.Switched += (_, _) =>
            {
                if (godotPage.ShowsPage)
                {
                    godotPage.Body.Focus();
                }
                else
                {
                    Editor.Focus();
                }
            };
            godotPage.Body.GotFocus += (_, _) => area.SetActiveGroup(this);
        }
        godotPage.Show(file);
    }

    /// <summary>The Godot project page this group shows, null while it shows a project.godot's text or another file.</summary>
    public Godot.GodotPageViewer? GodotPage => godotPage is { ShowsPage: true } ? godotPage : null;

    /// <summary>The banner over the file: where a read-only file comes from, that Git has it in conflict, what its notice
    /// says, and what its next save does to how it is stored.</summary>
    private void ShowBanner(OpenDocument document)
    {
        // A diff's own bar says what it is, and a tool window is no file.
        bool file = !document.OfNoFile;
        bool conflicted = file && document.InConflict;
        UnsavedText? left = file ? document.LeftUnsaved : null;
        Words[] said = [.. new[] { document.IsReadOnly && file ? document.Origin : null, conflicted ? EditorWords.Conflicted : null,
            left is null ? null : EditorWords.UnsavedHere(Moments.Words(left.Time, MomentParts.InSentence)), document.Notice, document.EncodingWarning }.OfType<Words>()];
        // What a notice over release notes offers is read whole before it is taken.
        banner.Wraps = document is { IsReleaseNotes: true, Notice: not null };
        banner.Say(said.Length > 0 ? said.Skip(1).Aggregate(said[0], EditorWords.BannerApart) : null);
        bannerLink.IsVisible = document.NoticeAction is not null;
        ShownWords.Set(bannerLink, ContentControl.ContentProperty, document.NoticeAction?.Text);
        mergeLink.IsVisible = conflicted;
        // Over a file changed since, here or by another program, the text would take away what came after it.
        putBackLink.IsVisible = left is { AsTyped: true } && document is { IsModified: false, IsReadOnly: false };
        compareLink.IsVisible = hideLink.IsVisible = left is not null;
    }

    /// <summary>What the banner over the file shown says, null while it shows none.</summary>
    public string? BannerText => banner.Said;

    /// <summary>The link the banner offers after what it says, null while it offers none.</summary>
    public string? BannerLink => banner.IsVisible && bannerLink.IsVisible ? bannerLink.Content as string : null;

    /// <summary>The banner's link, for a click on it.</summary>
    public Control BannerLinkControl => bannerLink;

    /// <summary>The banner's Merge… over a file in conflict, shown while it is.</summary>
    public Button MergeLink => mergeLink;

    /// <summary>Takes a file's tab away. Where it was the tab shown, the group shows the one it showed before (the latest
    /// first), its neighbour where it showed no other, or nothing when it was the last.</summary>
    public void Remove(OpenDocument document)
    {
        if (tabs.FirstOrDefault(t => t.Document == document) is not { } tab)
        {
            return;
        }
        int index = tabs.IndexOf(tab);
        views.Remove(document);
        if (tables is not null && TableFile.For(document) is { } closed)
        {
            tables.Forget(closed);
        }
        tabs.Remove(tab);
        shownOrder.Remove(tab);
        document.Text.Changed -= OnTabTextChanged;
        markdown?.Forget(document);
        if (tab == active)
        {
            Control? held = Side;
            bool keys = preview?.IsKeyboardFocusWithin == true || Markdown?.IsKeyboardFocusWithin == true;
            ClearPreview();
            document.PropertyChanged -= OnDocumentChanged;
            active = null;
            if (tabs.Count > 0)
            {
                Show((shownOrder.Count > 0 ? shownOrder[0] : tabs[Math.Min(index, tabs.Count - 1)]).Document);
                if (keys)
                {
                    // The view in the editor's place that had the keys has gone: what shows the next tab takes them.
                    FocusShown();
                }
            }
            else
            {
                // A split left empty goes, and nothing of the file it showed may keep it.
                Find.Detach();
                Editor.Detach();
                Gutter.Clear();
                Editor.IsVisible = false;
                tabBar.IsVisible = false;
                banner.IsVisible = false;
                Navigation.Show(null);
                tables?.Hide();
                godotPage?.Hide();
                Side = null;
                FollowSidePreview();
            }
            if (held is not null && held != Side)
            {
                // The pane beside the file closed goes to a group still showing that file.
                area.HandBack(this);
            }
        }
    }

    /// <summary>Moves a tab along the strip, a pinned one among the pinned and another after them.</summary>
    public void Reorder(OpenDocument document, int index)
    {
        if (tabs.FirstOrDefault(t => t.Document == document) is { } tab)
        {
            int from = tabs.IndexOf(tab);
            int to = Math.Clamp(index > from ? index - 1 : index, 0, tabs.Count - 1);
            int fence = tabs.Count(t => t.IsPinned);
            tabs.Move(from, tab.IsPinned ? Math.Min(to, fence - 1) : Math.Max(to, fence));
        }
    }

    /// <summary>Where along the strip a point (in the strip's coordinates) falls, for a dropped tab.</summary>
    public int IndexAt(Point at)
    {
        int index = 0;
        bool down = tabsPlace != EditorTabsPlace.Top;
        foreach (Control tab in TabsShown())
        {
            Point centre = tab.TranslatePoint(new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2), tabBar) ?? default;
            if (down ? at.Y > centre.Y : at.X > centre.X)
            {
                index++;
            }
        }
        return index;
    }

    /// <summary>The line on the strip where a tab dragged from a group would go in at an index (<see cref="IndexAt"/>), in a
    /// surface's coordinates: a pinned tab among the pinned and another after them, as it is dropped (<see cref="Reorder"/>,
    /// <see cref="Add"/>); null where it stands there already.</summary>
    internal DropZone? LineAt(OpenDocument document, EditorGroup from, int index, Visual surface)
    {
        int fence = tabs.Count(t => t.IsPinned);
        index = from.IsPinned(document) ? Math.Clamp(index, 0, fence) : Math.Clamp(index, fence, tabs.Count);
        int stands = from == this ? tabs.IndexOf(tabs.First(t => t.Document == document)) : -1;
        if (from == this && (index == stands || index == stands + 1) || tabBar.TranslatePoint(default, surface) is not { } corner)
        {
            return null;
        }
        Rect strip = new(corner, tabBar.Bounds.Size);
        Control[] shown = [.. TabsShown()];
        Control? beside = index < shown.Length ? shown[index] : shown.LastOrDefault();
        bool down = tabsPlace != EditorTabsPlace.Top;
        Point edge = beside?.TranslatePoint(index < shown.Length ? default : new Point(beside.Bounds.Width, beside.Bounds.Height), surface) ?? corner;
        // Whole inside the strip at its ends too, where the window's edge or a panel would hide half of it.
        const double within = DropZone.Thick / 2;
        return DropZone.Between(strip, down ? Math.Clamp(edge.Y, strip.Y + within, strip.Bottom - within) : Math.Clamp(edge.X, strip.X + within, strip.Right - within), down);
    }

    /// <summary>The strip's tabs as they are drawn, in their order.</summary>
    private IEnumerable<Border> TabsShown() => tabBar.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains(StyleClasses.Tab));

    /// <summary>Where a tab's carets are in this group: the editor's for the one shown, else as it was left.</summary>
    public SelectionSet SelectionsOf(OpenDocument document) =>
        active?.Document == document && InEditor(document) ? Editor.Selections : views.TryGetValue(document, out (SelectionSet Selections, Vector Scroll) view) ? view.Selections : document.Selections;

    /// <summary>Where a tab's editor was scrolled in this group: the editor's for the one shown, else as it was left.</summary>
    public Vector ScrollOf(OpenDocument document) =>
        active?.Document == document && InEditor(document) ? Editor.ScrollOffset : views.TryGetValue(document, out (SelectionSet Selections, Vector Scroll) view) ? view.Scroll : document.Scroll;

    /// <summary>Puts a tab's carets (and scroll) where they were kept, for when it is shown.</summary>
    public void Remember(OpenDocument document, SelectionSet selections, Vector scroll = default) => views[document] = (selections, scroll);

    /// <summary>The carets and scroll of the text shown, kept for when its tab is shown again; an asset has no editor state.</summary>
    public void Keep()
    {
        if (active is not null && InEditor(active.Document))
        {
            views[active.Document] = (Editor.Selections, Editor.ScrollOffset);
            active.Document.Selections = Editor.Selections;
            active.Document.Scroll = Editor.ScrollOffset;
        }
    }

    public void Cycle(int step)
    {
        if (active is null || tabs.Count < 2)
        {
            return;
        }
        Show(tabs[(tabs.IndexOf(active) + step + tabs.Count) % tabs.Count].Document);
    }

    private void OnDocumentChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (active?.Document is not { } document || sender != document)
        {
            return;
        }
        switch (e.PropertyName)
        {
            case nameof(OpenDocument.Asset):
                // The decode landed: the picture takes the stand-in's place, and its focus.
                bool focused = preview?.IsKeyboardFocusWithin == true;
                ClearPreview();
                if (document.Asset is { } asset)
                {
                    preview = new AssetPreviewControl(asset);
                    editorPlace.Children.Add(preview);
                    if (focused)
                    {
                        preview.Focus();
                    }
                }
                break;
            case nameof(OpenDocument.Diff):
                bool keys = preview?.IsKeyboardFocusWithin == true;
                ClearPreview();
                preview = PreviewOf(document);
                editorPlace.Children.Add(preview);
                if (keys)
                {
                    FocusShown();
                }
                break;
            case nameof(OpenDocument.Highlighter):
                Editor.Highlighter = document.Highlighter;
                break;
            case nameof(OpenDocument.Notice) or nameof(OpenDocument.NoticeAction) or nameof(OpenDocument.EncodingWarning) or nameof(OpenDocument.InConflict)
                or nameof(OpenDocument.LeftUnsaved):
                ShowBanner(document);
                break;
            case nameof(OpenDocument.IsModified) when document.LeftUnsaved is not null:
                ShowBanner(document);
                break;
            case nameof(OpenDocument.IsReadOnly):
                FollowReadOnly(document);
                ShowBanner(document);
                break;
            case nameof(OpenDocument.Path):
                Editor.SetGuideSource(document.Language.Blocks, document.Conventions["max_line_length"]);
                ShowTable(document);
                FollowReadOnly(document);
                ShowBanner(document);
                AttachFind();
                Editor.LineCommentPrefix = document.Language.LineComment;
                Editor.BlockComment = document.Language.BlockComment;
                Editor.Markup = document.Language.Markup;
                Editor.ReindentsPaste = document.Language.ReindentsPaste;
                FollowSidePreview();
                break;
            case nameof(OpenDocument.Indentation):
                Editor.Indent = document.Indentation.Options;
                Editor.LineLength = LineLengthOf(document);
                Editor.SetGuideSource(document.Language.Blocks, document.Conventions["max_line_length"]);
                break;
            case nameof(OpenDocument.SoftWrap):
                Editor.SoftWrap = document.SoftWrap;
                break;
            case nameof(OpenDocument.ShowWhitespaces):
                Editor.ShowWhitespaces = document.ShowWhitespaces;
                break;
        }
    }

    /// <summary>Removes this group's view and its glyph runs, leaving the shared asset to its owning document.</summary>
    private void ClearPreview()
    {
        if (preview is not null)
        {
            editorPlace.Children.Remove(preview);
            (preview as IDisposable)?.Dispose();
            preview = null;
        }
    }

    /// <summary>A tab for whichever file the strip hands it: its icon, its name, a pin while pinned, and its × or, while
    /// changed, a dot; its menu, close, pin and presses act on the file it shows. It follows its file only while on the
    /// strip, so a tab closed or moved to another group is held by nothing it showed.</summary>
    private Control Tab()
    {
        RowIcon icon = new();
        TextBlock name = new() { Classes = { StyleClasses.TabName }, VerticalAlignment = VerticalAlignment.Center };
        // What tells it apart from another tab of its file's name, muted after the name.
        TextBlock told = new() { Classes = { StyleClasses.Muted }, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        Ellipse modified = new() { Classes = { StyleClasses.Modified }, Width = 7, Height = 7 };
        Button close = ToolButtons.Small(IconKeys.Close, ToolWindows.ToolTabs.CloseTip(SharedWords.Close));
        close.Classes.Add(StyleClasses.TabClose);
        Button pin = ToolButtons.Small(IconKeys.Pin, ActionTitles.UnpinTab);
        Border production = Tags.Said(Database.DatabaseWords.ProductionTag, TokenKeys.Error);
        Border readOnly = Tags.Said(Database.DatabaseWords.ReadOnlyTag);
        Panel ends = new() { Width = 16, Height = 16, Children = { modified, close } };
        bool down = tabsPlace != EditorTabsPlace.Top;
        foreach (Control kept in (Control[])[production, readOnly, pin])
        {
            ShrinkingRow.SetKeepsWidth(kept, true);
        }
        Border border = new() { Classes = { StyleClasses.Tab } };
        // Down a side, the name takes the column's width left over, its close at the column's edge.
        ChosenMark.Hold(border, down
            ? new DockPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Children =
                {
                    Docked(icon, Dock.Left, 0), Docked(ends, Dock.Right, 6), Docked(pin, Dock.Right, 6), Docked(production, Dock.Right, 6),
                    Docked(readOnly, Dock.Right, 6), Docked(told, Dock.Right, 6), Docked(name, Dock.Left, 6),
                },
            }
            : new ShrinkingRow
            {
                Spacing = Gaps.Small,
                VerticalAlignment = VerticalAlignment.Center,
                Children = { icon, name, told, production, readOnly, pin, ends },
            });
        OpenDocument? Shown() => (border.DataContext as EditorTab)?.Document;
        ToolWindows.ToolTabs.OnClose(close, () =>
        {
            if (Shown() is { } document)
            {
                area.CloseTab(this, document);
            }
        }, () =>
        {
            if (Shown() is { } document)
            {
                Show(document);
                area.Activated(this);
                area.RequestCloseOthers(this, document);
            }
        });
        pin.Click += (_, e) =>
        {
            if (Shown() is { } document)
            {
                Pin(document, false);
            }
            e.Handled = true;
        };
        void Paint(EditorTab tab)
        {
            OpenDocument document = tab.Document;
            ShownWords.Set(name, TextBlock.TextProperty, document.Titled);
            // A migration's says when it was made where its name alone tells it apart.
            Words? beside = area.ConnectionOf?.Invoke(document) ?? (area.ToldApart(document) is { } apart ? Words.Verbatim(apart) : document.Migration?.When);
            ShownWords.Set(told, TextBlock.TextProperty, beside);
            told.IsVisible = beside is not null;
            icon.DataKey = document.IconKey;
            icon.ForegroundKey = document.IconBrushKey;
            ShownWords.Set(border, ToolTip.TipProperty, document.Tool is not null || document.DatabaseTab is not null ? document.Titled
                : document.Follows ? EditorWords.FollowsCommitChoice(Words.Verbatim(document.Path)) : Words.Verbatim(document.Path));
            border.Classes.Set(StyleClasses.Follows, document.Follows);
            border.Classes.Set(StyleClasses.Modified, document.IsModified || document.HasPending);
            Database.DatabaseMark mark = area.MarkOf?.Invoke(document) ?? Database.DatabaseMark.None;
            production.IsVisible = mark == Database.DatabaseMark.Production;
            readOnly.IsVisible = mark == Database.DatabaseMark.ReadOnly;
            border.Classes.Set(StyleClasses.Active, tab.IsActive);
            border.Classes.Set(StyleClasses.Elsewhere, !IsCurrent);
            pin.IsVisible = tab.IsPinned;
        }
        void OnCurrentChanged(object? sender, EventArgs e) => border.Classes.Set(StyleClasses.Elsewhere, !IsCurrent);
        void OnNamesChanged(object? sender, EventArgs e)
        {
            if (border.DataContext is EditorTab tab)
            {
                Paint(tab);
            }
        }
        void OnFileChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (border.DataContext is not EditorTab tab)
            {
                return;
            }
            if (e.PropertyName is nameof(OpenDocument.IsModified) or nameof(OpenDocument.HasPending))
            {
                border.Classes.Set(StyleClasses.Modified, tab.Document.IsModified || tab.Document.HasPending);
            }
            else if (e.PropertyName is nameof(OpenDocument.Path) or nameof(OpenDocument.Diff) or nameof(OpenDocument.Follows) or nameof(OpenDocument.Title))
            {
                Paint(tab);
            }
        }
        bool onStrip = false;
        OpenDocument? followed = null;
        void Follow()
        {
            OpenDocument? following = onStrip ? Shown() : null;
            if (following == followed)
            {
                return;
            }
            if (followed is not null)
            {
                followed.PropertyChanged -= OnFileChanged;
            }
            followed = following;
            if (following is not null)
            {
                following.PropertyChanged += OnFileChanged;
            }
        }
        border.DataContextChanged += (_, _) => Follow();
        border.AttachedToVisualTree += (_, _) =>
        {
            onStrip = true;
            CurrentChanged += OnCurrentChanged;
            area.NamesChanged += OnNamesChanged;
            Follow();
            border.Classes.Set(StyleClasses.Elsewhere, !IsCurrent);
        };
        border.DetachedFromVisualTree += (_, _) =>
        {
            onStrip = false;
            CurrentChanged -= OnCurrentChanged;
            area.NamesChanged -= OnNamesChanged;
            Follow();
        };
        ContextMenu menu = new();
        menu.Opening += (_, _) =>
        {
            if (Shown() is { } document)
            {
                area.OpenTabMenu(this, document, menu);
            }
        };
        border.ContextMenu = menu;
        border.PointerPressed += (_, e) =>
        {
            if (Shown() is not { } document)
            {
                return;
            }
            PointerPointProperties pressed = e.GetCurrentPoint(this).Properties;
            if (pressed.IsMiddleButtonPressed)
            {
                area.CloseTab(this, document);
                e.Handled = true;
            }
            // Each second press of a run of clicks, so double-clicks in quick turn each toggle.
            else if (pressed.IsLeftButtonPressed && e.ClickCount % 2 == 0)
            {
                area.RequestMaximize();
                e.Handled = true;
            }
            else if (pressed.IsLeftButtonPressed)
            {
                area.SetActiveGroup(this);
                Show(document);
                area.Activated(this);
                area.TabDragOf(this)?.Begin((this, document), e, border);
                e.Handled = true;
            }
        };
        border.PointerMoved += (_, e) => area.TabDragOf(this)?.Continue(e);
        border.PointerReleased += (_, e) => area.TabDragOf(this)?.End(e);
        if (!down)
        {
            return border.Showing<EditorTab>(Paint);
        }
        // Each tab of a column as high as the strip is across the top, its margins inside it as there.
        Panel slot = new() { Children = { border } };
        slot.Bind(HeightProperty, slot.GetResourceObservable(TokenKeys.TabStripHeight));
        return slot.Showing<EditorTab>(Paint);

        static Control Docked(Control part, Dock side, double apart)
        {
            part[DockProperty] = side;
            part.Margin = new Thickness(apart, 0, 0, 0);
            return part;
        }
    }
}
