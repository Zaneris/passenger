using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>One place's window: its header (title, its own action's button, a tree's Expand All and Collapse All, Move
/// to and Hide in a menu, a hide button) over its content. The header drags the window elsewhere. In a narrow one, it
/// gives way as it is read, from its end back: the tabs after the title go behind Hidden Tabs but the open one
/// (<see cref="ToolWindows.ToolTabs.Row"/>); then Close and Hide go, Options holding both (first, where Close stands beside
/// the pin); then the title narrows down to a few letters, then what follows it goes whole, then the window's own buttons go.
/// The name of the view shown (<see cref="NamesView"/>) is cut only once Close and Hide have gone and the title is at its
/// least. Nothing is drawn over another (<see cref="ToolbarRow"/>), nor the place narrower than all that
/// (<see cref="LeastWidth"/>).</summary>
internal sealed class ToolPane : DockPanel
{
    private readonly DockHost host;
    private readonly TextBlock title = new() { Classes = { StyleClasses.ToolTitle }, VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl body = new();
    // What the window puts after its title goes whole once the title is at its least and it at its own (a switch's few letters, the open tab and Hidden Tabs).
    private readonly ContentControl tools = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gaps.Normal, 0, 0, 0), [ShrinkingRow.GoesWholeProperty] = true };
    private readonly Border header;
    private readonly ToolbarRow headerRow;
    private readonly Button expandAll;
    private readonly Button collapseAll;

    /// <summary>The header's buttons, one apart from the next, as the main toolbar's are.</summary>
    private readonly ShrinkingRow buttons;

    /// <summary>The Options menu this pane opened, while it may be open, and whether the last press on Options came while it
    /// was: that press closed it, and its click opens nothing.</summary>
    private MenuFlyout? optionsMenu;
    private bool pressedOpen;

    /// <summary>The titled tabs along its foot of the windows docked in its place, while several are and the dock names them
    /// so (<see cref="ShowTabs"/>).</summary>
    private readonly Border tabStrip;
    private readonly FittingTabs tabRow;

    private readonly Dictionary<ToolWindow, Border> tabs = [];

    /// <summary>The band of the frame under the tabs, parting them from the window below, while no room between the panels
    /// does.</summary>
    private readonly Border band = new() { Classes = { StyleClasses.ToolFootBand }, [DockProperty] = Dock.Bottom };

    /// <summary>At the tabs' end, shown while some have no room: a menu of them.</summary>
    private readonly Button moreWindows;

    /// <summary>The header's ×, shown while a window closed leaves its stripe.</summary>
    private readonly Button close;

    /// <summary>The header's Dock, shown while the pane stands over the editors (<see cref="Peeking"/>): the pin lying
    /// down, as a window set to hide shows it.</summary>
    private readonly Button dock;

    /// <summary>The header's Hide, and the glyphs it shows: its own, or the pin standing up as Auto Hide
    /// (<see cref="AutoHides"/>).</summary>
    private readonly Button hide;
    private readonly PathIcon hideGlyph;
    private readonly PathIcon pinGlyph;

    /// <summary>The window's own action's button (<see cref="ToolWindow.HeaderAction"/>), made as the pane shows it.</summary>
    private Button? own;

    /// <param name="beside">At a foot of the bottom area, the tabs of the place beside it while that shows none, which then
    /// stand at its foot's end toward that place rather than in a row of the frame's edge of their own.</param>
    public ToolPane(DockHost host, HiddenPlace? beside = null)
    {
        this.host = host;
        Beside = beside;
        expandAll = ToolButtons.Of(AppActions.ExpandAll, IconKeys.ExpandAll, DockingWords.ExpandAll, Ask);
        collapseAll = ToolButtons.Of(AppActions.CollapseAll, IconKeys.CollapseAll, DockingWords.CollapseAll, Ask);
        Button options = HeaderButton(IconKeys.More, DockingWords.Options);
        hide = HeaderButton(IconKeys.Minimize, DockingWords.Hide);
        hideGlyph = (PathIcon)hide.Content!;
        pinGlyph = Pin(standing: true);
        close = HeaderButton(IconKeys.Close, DockingWords.Close);
        dock = HeaderButton(IconKeys.Pin, DockingWords.Dock);
        dock.Content = Pin(standing: false);
        dock.IsVisible = false;
        dock.Click += (_, _) =>
        {
            if (Window is { } window)
            {
                host.DockIn(window);
            }
        };
        close.Name = AppActions.CloseToolWindow;
        ActionTips.Set(close, AppActions.CloseToolWindow, DockingWords.Close);
        close.IsVisible = false;
        close.Click += (_, _) =>
        {
            if (Window is { } window)
            {
                host.Close(window.Id);
            }
        };
        hide.Name = AppActions.HideToolWindow;
        ActionTips.Set(hide, AppActions.HideToolWindow, DockingWords.Hide);
        // Read before the open menu's light dismiss closes it, which then passes the press on to Options.
        options.AddHandler(PointerPressedEvent, (_, _) => pressedOpen = optionsMenu is { IsOpen: true }, RoutingStrategies.Tunnel, handledEventsToo: true);
        options.AddHandler(PointerReleasedEvent, (_, _) => pressedOpen = false, handledEventsToo: true);
        options.Click += (_, _) =>
        {
            if (pressedOpen)
            {
                pressedOpen = false;
                return;
            }
            if (Window is not { } window)
            {
                return;
            }
            MenuFlyout menu = host.ShowOptions(window, options, atPointer: false);
            optionsMenu = menu;
            menu.Closed += (_, _) => optionsMenu = optionsMenu == menu ? null : optionsMenu;
        };
        hide.Click += (_, _) =>
        {
            if (Window is { } window)
            {
                host.Hide(window.Id);
            }
        };
        foreach (Button going in (Button[])[expandAll, collapseAll])
        {
            ShrinkingRow.SetGoesWhole(going, true);
        }
        // Options holds each, so each goes before the title gives a letter.
        foreach (Button held in (Button[])[dock, hide, close])
        {
            ShrinkingRow.SetHeldElsewhere(held, true);
        }
        // Down to a few letters and its ellipsis before what follows it goes, so a longer language keeps every tool.
        title[ShrinkingRow.LeastProperty] = 32;
        buttons = new ShrinkingRow
        {
            [DockProperty] = Dock.Right,
            Spacing = Gaps.Hair,
            Margin = new Thickness(Gaps.Normal, 0, Gaps.Small, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { expandAll, collapseAll, options, dock, hide, close },
        };
        headerRow = new ToolbarRow { Children = { buttons, new ShrinkingRow { VerticalAlignment = VerticalAlignment.Center, Children = { title, tools } } } };
        header = new Border
        {
            Classes = { StyleClasses.ToolHeader },
            [DockProperty] = Dock.Top,
        };
        // Marked while the window has the keys (Shell.axaml).
        ChosenMark.Hold(header, headerRow);
        header.PointerPressed += (_, e) =>
        {
            if (Window is not { } window || (e.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) is not null))
            {
                return;
            }
            if (e.ClickCount == 2 && Peeking)
            {
                host.DockIn(window);
                e.Handled = true;
            }
            else if (e.ClickCount == 2 && Floating is null)
            {
                host.ToggleMaximize(window);
                e.Handled = true;
            }
            else if (Floating is { } own)
            {
                own.BeginMoveDrag(e);
            }
            else
            {
                host.Drag.Begin(window, e, header);
            }
        };
        header.PointerMoved += (_, e) => host.Drag.Continue(e);
        header.PointerReleased += (_, e) => host.Drag.End(e);
        Children.Add(header);
        moreWindows = ToolButtons.Of(IconKeys.More, DockingWords.MoreToolWindows);
        moreWindows.Click += (_, _) => host.ListWindows(moreWindows, PlacementMode.TopEdgeAlignedRight, switches: false);
        // Unlike a toolbar's button, it takes the keys: it lists windows to go to, as the tabs beside it do.
        moreWindows.Focusable = true;
        moreWindows.VerticalAlignment = VerticalAlignment.Center;
        moreWindows.Margin = new Thickness(0, 0, Gaps.Small, 0);
        tabRow = new FittingTabs(moreWindows);
        tabStrip = new Border
        {
            Classes = { StyleClasses.TabStrip, StyleClasses.ToolTabStrip },
            [DockProperty] = Dock.Bottom,
            IsVisible = false,
            Child = new Panel
            {
                Children =
                {
                    Panels.Line(VerticalAlignment.Top),
                    // The bottom area's right place's tabs stand at its foot's end, its left place's from its start.
                    beside is null ? tabRow : beside.Place == ToolAnchor.BottomRight ? new TwoPlaces(tabRow, beside.Row, down: false)
                        : new TwoPlaces(beside.Row, tabRow, down: false) { SecondAtEnd = false },
                },
            },
        };
        tabStrip.Styles.Add(TurnedOver(tabStrip));
        tabStrip.SizeChanged += (_, _) => FollowEdge();
        Children.Add(band);
        // A right click on a tab opens its window's Options; beside the tabs it lists the windows to put in tabs or take out.
        tabStrip.AddHandler(ContextRequestedEvent, (_, e) =>
        {
            if (Window is not { } window)
            {
                return;
            }
            e.Handled = true;
            if (WindowTabs.TabAt(e.Source) is { Tag: string id } tab)
            {
                host.ShowOptions(host[id], tab, e.TryGetPosition(tab, out Point _));
            }
            else
            {
                host.ListWindows(tabStrip, e.TryGetPosition(tabStrip, out Point _) ? PlacementMode.Pointer : PlacementMode.TopEdgeAlignedLeft, switches: true);
            }
        });
        Children.Add(tabStrip);
        Children.Add(new Panel { Children = { body, new ThemeBackdrop(BackgroundPlaces.ToolWindows) } });
        Classes.Add(StyleClasses.ToolPane);
        IsVisible = false;
        AddHandler(KeyDownEvent, OnKeyDown);
        AddHandler(PointerPressedEvent, OnUsed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerWheelChangedEvent, OnUsed, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnUsed, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <summary>A press, a turn of the wheel or a key in the window: one that came by itself is the person's from then, but where
    /// it is on Stop, which ends what the window came for.</summary>
    private void OnUsed(object? sender, RoutedEventArgs e)
    {
        if (Window is { } window && !((e.Source as Visual)?.FindAncestorOfType<Button>(includeSelf: true) is { } button && ActionTips.ActionOf(button) is AppActions.Stop or AppActions.DebugWindowStop))
        {
            host.Took(window);
        }
    }

    /// <summary>Focus Editor's keys (Escape) that nothing in the window took for its own (a search's words, a rename, a
    /// menu) give the editor the keys, the window left shown.</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || Window is not { } window || host.Actions is not { } actions || !AppActions.Presses(AppActions.FocusEditor, e))
        {
            return;
        }
        ActionContext context = actions.Context().In(window);
        if (actions.WhyNot(AppActions.FocusEditor, context) is null)
        {
            e.Handled = host.Request?.Invoke(AppActions.FocusEditor, context) == true;
        }
    }

    /// <summary>Styled as a DockPanel of its own class (Shell.axaml's toolPane), its look the theme's.</summary>
    protected override Type StyleKeyOverride => typeof(DockPanel);

    /// <summary>The window of its own it stands in, floating or windowed, if any: its header then moves that window.</summary>
    public Window? Floating { get; init; }

    /// <summary>The least its header holds, Options and its title's few letters, every other part gone whole: known once it
    /// has been laid out.</summary>
    public double HeaderLeast => headerRow.LeastWidth + header.Padding.Left + header.Padding.Right;

    /// <summary>The least its header holds with its title whole, Options at its least: known once it has been laid out.</summary>
    public double HeaderWhole => headerRow.LeastFirstWhole + header.Padding.Left + header.Padding.Right;

    /// <summary>The least its place may be: its header's (<see cref="HeaderLeast"/>); for a view that wants a width of its
    /// own (<see cref="IWantsWidth"/>), that width with the header's title whole (<see cref="HeaderWhole"/>), kept only where
    /// the frame has the room (<see cref="DockHost"/>). In whole units, as the dock gives its places, so a least a screen of
    /// two pixels a point measures to a half is never given less.</summary>
    public double LeastWidth => Math.Ceiling(body.Content is IWantsWidth view ? Math.Max(HeaderWhole, view.WidthWanted) : HeaderLeast);

    /// <summary>Its <see cref="LeastWidth"/> as it was last told.</summary>
    private double toldLeast;

    /// <summary>Its <see cref="LeastWidth"/> changed as it was laid out (a theme's sizes), told once that layout is done, so
    /// its place is held to it.</summary>
    public event EventHandler? LeastChanged;

    /// <summary>What it takes above and below its window's view (its header, and its tabs where they show), however short
    /// its place: known once it has been laid out.</summary>
    public double HeaderHigh { get; private set; }

    /// <summary>The least height its place may be: its header's (<see cref="HeaderHigh"/>) and what its view keeps in reach
    /// where it says (<see cref="IWantsHeight"/>), held where the side has the room (<see cref="DockHost"/>).</summary>
    public double LeastHeight => HeaderHigh + (body.Content is IWantsHeight view ? view.HeightLeast : 0);

    /// <summary>The most height its place has anything to show in, its header with what its view says it shows
    /// (<see cref="IWantsHeight"/>); infinity where the view says nothing, showing all it is given.</summary>
    public double MostHeight => body.Content is IWantsHeight { HeightWanted: var wanted } && double.IsFinite(wanted) ? HeaderHigh + wanted : double.PositiveInfinity;

    /// <summary>Whether what its view shows past its least comes whole or not at all (<see cref="IWantsHeight.WantedWhole"/>).</summary>
    public bool MostWhole => body.Content is IWantsHeight { WantedWhole: true };

    /// <summary>Its <see cref="LeastHeight"/>, <see cref="MostHeight"/> and <see cref="MostWhole"/> as they were last told.</summary>
    private (double Least, double Most, bool Whole) toldHeights;

    /// <summary>Its <see cref="LeastHeight"/> or <see cref="MostHeight"/> changed as it was laid out, told once that layout
    /// is done, so its side shares its height again.</summary>
    public event EventHandler? HeightsChanged;

    protected override Size MeasureOverride(Size availableSize)
    {
        // Measured whole first, as a short place's own measure cuts what it reads of them.
        double around = 0;
        foreach (Control part in (Control[])[header, tabStrip, band])
        {
            part.Measure(new Size(availableSize.Width, double.PositiveInfinity));
            around += part.IsVisible ? part.DesiredSize.Height : 0;
        }
        HeaderHigh = around;
        Size measured = base.MeasureOverride(availableSize);
        if (Math.Abs(LeastWidth - toldLeast) > 0.5)
        {
            toldLeast = LeastWidth;
            UiThread.Post(() => LeastChanged?.Invoke(this, EventArgs.Empty));
        }
        if (Math.Abs(LeastHeight - toldHeights.Least) > 0.5 || !Alike(MostHeight, toldHeights.Most) || MostWhole != toldHeights.Whole)
        {
            toldHeights = (LeastHeight, MostHeight, MostWhole);
            UiThread.Post(() => HeightsChanged?.Invoke(this, EventArgs.Empty));
        }
        return measured;

        static bool Alike(double one, double other) => one == other || Math.Abs(one - other) <= 0.5;
    }

    /// <summary>Its view wants another width or height: measured again, its <see cref="LeastWidth"/> and heights are told.</summary>
    private void OnWanted(object? sender, EventArgs e) => InvalidateMeasure();

    public ToolWindow? Window { get; private set; }

    /// <summary>Whether its header offers Close beside Hide: a window closed leaves its stripe until opened again.</summary>
    public bool Closes
    {
        get => close.IsVisible;
        set
        {
            close.IsVisible = value;
            KeepStart();
        }
    }

    /// <summary>Whether what follows the title is a view chooser, one button naming the view shown (the Explorer's), which
    /// is read to know what the window shows; tabs with no room go behind Hidden Tabs instead.</summary>
    private bool NamesView => tools.Content is Button;

    /// <summary>What Options holds too goes before what follows the title gives a letter where that names the view shown, or
    /// where Close stands beside the pin; and the name of the view is cut last, once the title is at its least.</summary>
    private void KeepStart()
    {
        headerRow.KeepsStartWhole = NamesView || (Closes && AutoHides);
        ShrinkingRow.SetKeepsWidth(tools, NamesView);
        ShrinkingRow.SetLeast(tools, NamesView ? ((Button)tools.Content!).MinWidth : 0);
    }

    /// <summary>Whether it stands over the editors beside its edge (<see cref="DockHost.Peek"/>): its header then offers
    /// Dock, as its Options menu and a double click on it do, which puts the window in its place.</summary>
    public bool Peeking
    {
        get => dock.IsVisible;
        init
        {
            dock.IsVisible = value;
            hide.IsVisible = !value;
        }
    }

    /// <summary>The window it shows in that window's editor tab, while that shows it (<see cref="ToolMode.Editor"/>): its
    /// header offers Dock, as its Options menu does, which puts the window in its place; the tab's × closes it.</summary>
    public ToolWindow? InEditor
    {
        get;
        init
        {
            field = value;
            dock.IsVisible = value is not null;
            hide.IsVisible = value is null;
            // A tab's view comes and goes with its group's frame, taking the window's view each time it shows.
            AttachedToVisualTree += (_, _) => Show(value);
            DetachedFromVisualTree += (_, _) => Show(null);
        }
    }

    /// <summary>Whether its Hide is Auto Hide, under titled tabs: the pin standing up, which sends the place's windows to
    /// the window's edge as Hide does; else Hide's own glyph.</summary>
    public bool AutoHides
    {
        get => hide.Content == pinGlyph;
        set
        {
            if (value != AutoHides)
            {
                hide.Content = value ? pinGlyph : hideGlyph;
                ActionTips.Set(hide, AppActions.HideToolWindow, value ? DockingWords.AutoHide : DockingWords.Hide);
                KeepStart();
            }
        }
    }

    /// <summary>The pin a header shows, standing up (the window docked, Auto Hide) or lying down (over the editors, Dock).</summary>
    private static PathIcon Pin(bool standing)
    {
        PathIcon glyph = new() { Classes = { StyleClasses.Small }, RenderTransform = new RotateTransform(standing ? -45 : 45) };
        glyph.Bind(PathIcon.DataProperty, glyph.GetResourceObservable(IconKeys.Pin));
        return glyph;
    }

    public void Show(ToolWindow? window)
    {
        if (Window == window)
        {
            return;
        }
        if (Window is not null)
        {
            Window.PropertyChanged -= OnWindowChanged;
        }
        if (body.Content is IWantsWidth was)
        {
            was.WidthWantedChanged -= OnWanted;
        }
        if (body.Content is IWantsHeight wasHigh)
        {
            wasHigh.HeightWantedChanged -= OnWanted;
        }
        Window = window;
        body.Content = null;
        tools.Content = null;
        if (window is not null)
        {
            window.PropertyChanged += OnWindowChanged;
            // A content lives in one pane at a time, so it leaves its old one first.
            if (window.Content.Parent is ContentControl old)
            {
                old.Content = null;
            }
            body.Content = window.Content;
            if (window.Content is IWantsWidth wants)
            {
                wants.WidthWantedChanged += OnWanted;
            }
            if (window.Content is IWantsHeight wantsHigh)
            {
                wantsHigh.HeightWantedChanged += OnWanted;
            }
            ShownWords.Set(title, TextBlock.TextProperty, window.Title);
            if (window.HeaderTools?.Parent is ContentControl holder)
            {
                holder.Content = null;
            }
            tools.Content = window.HeaderTools;
        }
        tools.IsVisible = tools.Content is not null;
        KeepStart();
        if (own is not null)
        {
            buttons.Children.Remove(own);
            own = null;
        }
        if (window?.HeaderAction is { } asked)
        {
            own = ToolButtons.Of(asked.Action, asked.Icon, asked.Title, Ask);
            ShrinkingRow.SetGoesWhole(own, true);
            buttons.Children.Insert(0, own);
        }
        ShowTreeButtons();
        GreyTreeButtons();
        IsVisible = window is not null;
        FollowEdge();
    }

    /// <summary>The width from which a header has the buttons of a tree its window doesn't declare them for: beside the tabs of the
    /// Commit window as wide as it comes they would send Hide and Stashes away.</summary>
    private const double TreeButtonsFrom = 400;

    /// <summary>Expand All and Collapse All in the header where the window declares them, or shows a tree and is as wide as they
    /// take; its Options hold them at any width (<see cref="DockHost.OptionsOf"/>).</summary>
    private void ShowTreeButtons()
    {
        bool room = Window is { CollapseAll: null, HasTree: true } && Bounds.Width >= TreeButtonsFrom;
        expandAll.IsVisible = room || Window?.ExpandAll is not null;
        collapseAll.IsVisible = room || Window?.CollapseAll is not null;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        ShowTreeButtons();
    }

    /// <summary>Expand All and Collapse All greyed while the window shows no tree (a page of none), their tips saying why, as
    /// the actions grey.</summary>
    private void GreyTreeButtons()
    {
        bool none = Window is { TreeShown: { } shown } && !shown();
        ToolButtons.Grey(expandAll, none ? WindowWords.NoRowsTo(Window!.Title, "open") : null, ActionTips.Said(expandAll));
        ToolButtons.Grey(collapseAll, none ? WindowWords.NoRowsTo(Window!.Title, "close") : null, ActionTips.Said(collapseAll));
    }

    /// <summary>Titled tabs along its foot for the windows of its place, in their order, the one shown joined to it, those
    /// standing among the editors or floating too, those in sight as its place keeps them (<paramref name="sight"/>); none
    /// while fewer than two are of it. A tab opens its window as a click on its stripe icon does (in the place, or where it
    /// stands), and drags it; each takes the keys by Tab, Enter or Space opening its window, and is a button of its name to
    /// a screen reader.</summary>
    public void ShowTabs(IReadOnlyList<ToolWindow> docked, TabsInSight sight)
    {
        bool shown = docked.Count > 1;
        tabRow.IsVisible = shown;
        tabStrip.IsVisible = shown || Beside is { HasTabs: true };
        FollowEdge();
        tabRow.Hold(shown ? [.. docked.Select(w => (w, (Control)TabOf(w)))] : [], sight);
        foreach ((ToolWindow window, Border tab) in tabs)
        {
            tab.Classes.Set(StyleClasses.Active, window == Window);
        }
        // The open window's tab stays in the strip, however many crowd it.
        tabRow.Kept = Window is { } open && tabs.TryGetValue(open, out Border? shownTab) ? shownTab : null;
    }

    /// <summary>The line round the window's header and page (<see cref="Panels"/>), which the dock lays over its place: open
    /// below while tabs hang there, whose strip draws it along their top.</summary>
    internal Border Edge { get; } = Panels.Edge();

    private void FollowEdge()
    {
        bool tabbed = tabStrip.IsVisible;
        band.IsVisible = tabbed && Panels.GetGap(this) == 0;
        Edge.IsVisible = Window is not null;
        Edge.BorderThickness = tabbed ? Hairlines.OpenBelow : Hairlines.Round;
        Edge.Margin = new Thickness(0, 0, 0, tabbed ? Math.Max(0, tabStrip.Bounds.Height - Hairlines.Width) : 0);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == Panels.GapProperty)
        {
            FollowEdge();
        }
    }

    /// <summary>The tabs of the place beside it in the bottom area, named at its foot's end while that place shows none
    /// (<see cref="DockHost"/> fills them before its own); null for a side's place.</summary>
    public HiddenPlace? Beside { get; }

    /// <summary>The theme's tab turned over for a place's foot: the room and the corners it keeps at its top taken to its
    /// foot, and none at its top, so a tab that rises from the editor below it hangs here from the window above it, the
    /// open one joined to it.</summary>
    private static Style TurnedOver(Border strip)
    {
        Style tab = new(x => x.OfType<Border>().Class(StyleClasses.Tab));
        tab.Setters.Add(new Setter(MarginProperty, strip.GetResourceObservable(TokenKeys.TabMargin,
            margin => margin is Thickness given ? new Thickness(given.Left, 0, given.Right, given.Top) : margin).ToBinding()));
        tab.Setters.Add(new Setter(Border.CornerRadiusProperty, strip.GetResourceObservable(TokenKeys.TabRadius,
            radius => radius is CornerRadius given ? new CornerRadius(0, 0, given.TopRight, given.TopLeft) : radius).ToBinding()));
        return tab;
    }

    /// <summary>The rows of tabs at its foot, each with the place it names: its own, and that beside it.</summary>
    public IEnumerable<(FittingTabs Row, ToolAnchor Place)> Rows(ToolAnchor own) =>
        !tabStrip.IsVisible ? [] : Beside is { } beside ? [(tabRow, own), (beside.Row, beside.Place)] : [(tabRow, own)];

    /// <summary>A window's tab, made the first time.</summary>
    private Border TabOf(ToolWindow window)
    {
        if (tabs.TryGetValue(window, out Border? made))
        {
            return made;
        }
        Border tab = WindowTabs.Of(window, down: false, () => host.ShowPressed(window.Id));
        tab.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed)
            {
                return;
            }
            if (Window != window)
            {
                host.ShowPressed(window.Id);
            }
            host.Drag.Begin(window, e, tab);
            e.Handled = true;
        };
        tab.PointerMoved += (_, e) => host.Drag.Continue(e);
        tab.PointerReleased += (_, e) => host.Drag.End(e);
        tabs[window] = tab;
        return tab;
    }

    /// <summary>A header button's action, run on the window the pane shows.</summary>
    private void Ask(string action)
    {
        if (Window is { } window)
        {
            host.Ask(window, action);
        }
    }

    private void OnWindowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ToolWindow.Title) && Window is { } window)
        {
            ShownWords.Set(title, TextBlock.TextProperty, window.Title);
        }
        else if (e.PropertyName == nameof(ToolWindow.TreeShown))
        {
            GreyTreeButtons();
        }
    }

    private static Button HeaderButton(string icon, Words tip) => ToolButtons.Glyph(icon, tip);
}

/// <summary>A tool window's view that would stand no narrower than a width of its own (the Properties window's widest
/// name), nor than its header with the window's title whole: its place keeps that width where the frame has the room beside
/// the editors and the other side, and lays the view out narrower where it has not, never past the window's edge (<see
/// cref="ToolPane.LeastWidth"/>).</summary>
public interface IWantsWidth
{
    /// <summary>The width it would stand no narrower than; 0 for none.</summary>
    double WidthWanted { get; }

    /// <summary>It wants another width now.</summary>
    event EventHandler? WidthWantedChanged;
}

/// <summary>A tool window's view whose height has bounds of its own while it shares its side with another, one over the
/// other: the least it keeps in reach (its bars and a few rows of what it shows), and the most it has anything to show in
/// (an empty state's words, a short tree's rows), past which the other place takes the room (<see cref="ToolPane.LeastHeight"/>,
/// <see cref="ToolPane.MostHeight"/>). Each is read as the view would stand whole, never as its place cut it.</summary>
public interface IWantsHeight
{
    /// <summary>The height it keeps in reach however short its side; 0 for none.</summary>
    double HeightLeast { get; }

    /// <summary>The height it has anything to show in; infinity where it shows all it is given.</summary>
    double HeightWanted { get; }

    /// <summary>Whether what it shows past its least comes whole or not at all (words a cut would halve), never in part.</summary>
    bool WantedWhole { get; }

    /// <summary>It wants another least or most now.</summary>
    event EventHandler? HeightWantedChanged;
}
