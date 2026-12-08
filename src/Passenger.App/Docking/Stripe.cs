using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App.Docking;

/// <summary>A stripe of buttons down one edge: the side's upper and lower windows at its top (a gap between them), the
/// bottom area's half at its foot. A button shows or hides its window, and drags it elsewhere. Each window keeps its
/// button from one layout to the next, moved where its window went. A right click lists a place's windows to take off the
/// stripe or put back.</summary>
internal sealed class Stripe : Border
{
    private readonly DockHost host;
    private readonly Dictionary<ToolAnchor, StackPanel> groups;
    private readonly Dictionary<ToolWindow, ToggleButton> buttons = [];
    private readonly Dictionary<ToolWindow, Passenger.Core.Words?> shortcuts = [];
    private readonly ToolAnchor upper;
    private readonly ToolAnchor lower;
    private readonly ToolAnchor bottom;
    private readonly Rectangle gap;
    private readonly ToggleButton more;

    /// <summary>Whether the stripe stands on the window's left, its buttons' class saying which, by which their tips open
    /// beside it (Shell.axaml).</summary>
    private readonly bool left;

    /// <summary>The buttons the stripe has no room for, hidden behind More.</summary>
    private readonly List<ToggleButton> cut = [];

    /// <summary>The keymap the tips' shortcuts were read from: once the person's shortcuts change, they are read again.</summary>
    private Keymap? tipsFrom;

    public Stripe(DockHost host, ToolAnchor upper, ToolAnchor lower, ToolAnchor bottom)
    {
        this.host = host;
        this.upper = upper;
        this.lower = lower;
        this.bottom = bottom;
        left = upper == ToolAnchor.LeftTop;
        groups = new Dictionary<ToolAnchor, StackPanel>
        {
            [upper] = Group(),
            [lower] = Group(),
            [bottom] = Group(),
        };
        // Wide apart and drawn plainly, so the upper and lower windows read as two places, not one list.
        gap = new Rectangle { Height = 1, Width = 22, Margin = new Thickness(0, Gaps.Wide) };
        gap.Bind(Shape.FillProperty, gap.GetResourceObservable(TokenKeys.StripeSeparator));
        // A window too short for every button puts the last ones behind More.
        PathIcon dots = new();
        dots.Bind(PathIcon.DataProperty, dots.GetResourceObservable(IconKeys.More));
        more = new ToggleButton { Classes = { StyleClasses.Stripe, left ? StyleClasses.Left : StyleClasses.Right }, Content = dots, IsVisible = false, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, Gaps.Tight, 0, 0) };
        ToolButtons.Tip(more, DockingWords.MoreToolWindows);
        more.Click += (_, _) => ShowMore();
        StackPanel sides = new() { [DockPanel.DockProperty] = Dock.Top, Children = { groups[upper], gap, groups[lower], more } };
        groups[bottom].VerticalAlignment = VerticalAlignment.Bottom;
        groups[bottom][DockPanel.DockProperty] = Dock.Bottom;
        Child = new Panel { Children = { new DockPanel { Margin = new Thickness(0, Gaps.Small), Children = { sides, groups[bottom] } }, new ThemeBackdrop(BackgroundPlaces.Frame) } };
        SizeChanged += (_, _) => FitButtons();
        Classes.Add(StyleClasses.StripeBar);
        AddHandler(ContextRequestedEvent, OnContextRequested);
    }

    /// <summary>Styled as a Border of its own class (Shell.axaml's stripeBar), its look the theme's.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <summary>Puts each group's windows' buttons in their order, pressed as their windows are shown. A button leaves the
    /// group no longer holding it before any is placed, so one moving between two is in neither as it is added; one already
    /// in its place stays, never taken out and attached again, which styles it again: a window added or moved (every tool
    /// window as the IDE's window is built) attaches its own button alone.</summary>
    public void Fill(IReadOnlyList<ToolWindow> windows)
    {
        Keymap keymap = host.Actions?.Keymap ?? AppActions.Keymap();
        bool keysChanged = !ReferenceEquals(keymap, tipsFrom);
        tipsFrom = keymap;
        Dictionary<ToolAnchor, List<ToggleButton>> wanted = groups.Keys.ToDictionary(anchor => anchor, anchor =>
            windows.Where(w => w.Anchor == anchor).OrderBy(w => w.Order).Select(w => Button(w, keymap, keysChanged)).ToList());
        foreach ((ToolAnchor anchor, StackPanel group) in groups)
        {
            for (int i = group.Children.Count - 1; i >= 0; i--)
            {
                if (group.Children[i] is not ToggleButton held || !wanted[anchor].Contains(held))
                {
                    group.Children.RemoveAt(i);
                }
            }
        }
        foreach ((ToolAnchor anchor, StackPanel group) in groups)
        {
            List<ToggleButton> placed = wanted[anchor];
            for (int i = 0; i < placed.Count; i++)
            {
                if (i < group.Children.Count && group.Children[i] == placed[i])
                {
                    continue;
                }
                group.Children.Remove(placed[i]);
                group.Children.Insert(i, placed[i]);
            }
        }
        gap.IsVisible = groups[upper].Children.Count > 0 && groups[lower].Children.Count > 0;
        FitButtons();
    }

    /// <summary>Whether any window's icon stands on the stripe, shown or behind More.</summary>
    public bool HasIcons => groups.Values.Any(group => group.Children.Count > 0);

    /// <summary>Whether the windows of a place have their icons on this stripe and their checklist on its right click.</summary>
    public bool Lists(ToolAnchor place) => groups.ContainsKey(place);

    /// <summary>The group a point (in the stripe's coordinates) is over: the bottom group's at or below it, the
    /// lower side group's past the upper's end, else the upper's.</summary>
    public ToolAnchor AnchorAt(Point at)
    {
        Rect bottomBounds = Placed(groups[bottom]);
        double sidesEnd = Math.Min(bottomBounds.Top, Bounds.Height - 48) - 12;
        if (at.Y >= sidesEnd)
        {
            return bottom;
        }
        // A side lacking lower buttons splits the stripe; one lacking upper ones takes a drop above its first button.
        double boundary = groups[lower].Children.Count == 0 ? Math.Max(Placed(groups[upper]).Bottom + 6, sidesEnd / 2)
            : groups[upper].Children.Count == 0 && groups[lower].Children[0] is Control first ? Placed(first).Center.Y
            : Placed(groups[upper]).Bottom + 6;
        return at.Y > boundary ? lower : upper;
    }

    /// <summary>Where a window dropped at a point goes among the place's others (<see cref="DockHost.Move"/>'s index): just
    /// after the window of the last button shown above the point, however many off the stripe stand between, and never
    /// counting the window's own button.</summary>
    public int IndexAt(ToolAnchor anchor, Point at, ToolWindow moving)
    {
        List<ToolWindow> others = [.. host.Windows.Where(w => w.Anchor == anchor && w != moving).OrderBy(w => w.Order)];
        int index = 0;
        foreach (Control button in groups[anchor].Children.Where(b => b.IsVisible))
        {
            Point centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), this) ?? default;
            if (at.Y > centre.Y && buttons.FirstOrDefault(b => b.Value == button).Key is { } window && window != moving)
            {
                index = others.IndexOf(window) + 1;
            }
        }
        return index;
    }

    private Rect Placed(Control group) =>
        group.TranslatePoint(default, this) is { } origin ? new Rect(origin, group.Bounds.Size) : group.Bounds;

    /// <summary>A window's button, made the first time, pressed as its window is shown, its tip the window's name as it
    /// is now and the shortcut that shows it.</summary>
    private ToggleButton Button(ToolWindow window, Keymap keymap, bool keysChanged)
    {
        if (!buttons.TryGetValue(window, out ToggleButton? button))
        {
            button = NewButton(window);
            buttons[window] = button;
        }
        if (keysChanged || !shortcuts.ContainsKey(window))
        {
            shortcuts[window] = window.Action is { } action ? KeyWords.Of(keymap, action) : null;
        }
        button.IsChecked = window.IsShown;
        ShownWords.Set(button, ToolTip.TipProperty, ActionTips.Named(window.Title, shortcuts[window]));
        return button;
    }

    private ToggleButton NewButton(ToolWindow window)
    {
        PathIcon glyph = new();
        glyph.Bind(PathIcon.DataProperty, glyph.GetResourceObservable(window.Icon));
        ToggleButton button = new() { Classes = { StyleClasses.Stripe, left ? StyleClasses.Left : StyleClasses.Right }, Content = glyph, Tag = window.Id, [ShownWords.NameProperty] = window.Title };
        button.AddHandler(PointerPressedEvent, (_, e) => host.Drag.Begin(window, e), RoutingStrategies.Tunnel, handledEventsToo: true);
        button.AddHandler(PointerMovedEvent, (_, e) => host.Drag.Continue(e), RoutingStrategies.Tunnel, handledEventsToo: true);
        button.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (host.Drag.End(e))
            {
                // A drag is no click: the button keeps its state, and the move has laid the stripes out again.
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        button.Click += (_, _) =>
        {
            host.Toggle(window.Id);
            button.IsChecked = window.IsShown;
        };
        return button;
    }

    private static StackPanel Group() => new() { Spacing = Gaps.Tight, HorizontalAlignment = HorizontalAlignment.Center };

    /// <summary>The windows whose buttons the stripe has no room for, which More lists.</summary>
    public IReadOnlyList<ToolWindow> Overflowing => [.. cut.Select(button => buttons.First(b => b.Value == button).Key)];

    /// <summary>Hides the last buttons while the stripe is too short for them all, More in their place: worked out from the
    /// buttons' own sizes (every one a stripe button's), not from a layout, so hiding one never asks for another pass.</summary>
    private void FitButtons()
    {
        // The least room left between the sides' buttons and the bottom group's.
        const double Apart = 12;
        double button = more.Height;
        double spacing = groups[upper].Spacing;
        double room = Bounds.Height - Child!.Margin.Top - Child.Margin.Bottom - Apart;
        if (room <= 0 || double.IsNaN(button))
        {
            return;
        }
        List<ToggleButton>[] lists = [[.. groups[upper].Children.OfType<ToggleButton>()], [.. groups[lower].Children.OfType<ToggleButton>()],
            [.. groups[bottom].Children.OfType<ToggleButton>()]];
        int[] shown = [.. lists.Select(l => l.Count)];
        double Height(bool withMore) => shown.Sum(n => n == 0 ? 0 : (n * (button + spacing)) - spacing)
            + (shown[0] > 0 && shown[1] > 0 ? gap.Margin.Top + gap.Height + gap.Margin.Bottom : 0) + (withMore ? more.Margin.Top + button : 0);
        bool overflowing = Height(false) > room;
        // The bottom group's last buttons go first, then the lower side's, then the upper's, its first always kept.
        while (overflowing && Height(true) > room && (shown[2] > 0 || shown[1] > 0 || shown[0] > 1))
        {
            int from = shown[2] > 0 ? 2 : shown[1] > 0 ? 1 : 0;
            shown[from]--;
        }
        cut.Clear();
        for (int g = 0; g < lists.Length; g++)
        {
            for (int i = 0; i < lists[g].Count; i++)
            {
                bool hidden = i >= shown[g];
                if (hidden)
                {
                    cut.Add(lists[g][i]);
                }
                if (lists[g][i].IsVisible == hidden)
                {
                    lists[g][i].IsVisible = !hidden;
                }
            }
        }
        gap.IsVisible = shown[0] > 0 && shown[1] > 0;
        if (more.IsVisible != overflowing)
        {
            more.IsVisible = overflowing;
        }
    }

    /// <summary>A right click on a window's button, or the menu key on it, opens its place's checklist; one on the stripe's
    /// empty space, that of the place whose shown button is nearest the pointer (where none shows, the place a drop there
    /// would go to).</summary>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        bool pointed = e.TryGetPosition(this, out Point at);
        ToolAnchor anchor = (e.Source as Visual)?.FindAncestorOfType<ToggleButton>(includeSelf: true) is { Tag: string id } ? host[id].Anchor
            : pointed ? GroupNear(at) : upper;
        ShowChecklist(anchor, pointed);
    }

    /// <summary>The place a point on the stripe's empty space is nearest: that of the shown button whose centre is nearest it
    /// up or down, so each boundary lies halfway between two places' buttons; with none shown, <see cref="AnchorAt"/>'s.</summary>
    private ToolAnchor GroupNear(Point at)
    {
        ToolAnchor? nearest = null;
        double distance = double.PositiveInfinity;
        foreach ((ToolAnchor anchor, StackPanel group) in groups)
        {
            foreach (Control button in group.Children.Where(b => b.IsVisible))
            {
                double away = Math.Abs(Placed(button).Center.Y - at.Y);
                if (away < distance)
                {
                    (nearest, distance) = (anchor, away);
                }
            }
        }
        return nearest ?? AnchorAt(at);
    }

    /// <summary>A place's windows serving the open folder in their order, each checked while it is on the stripe: unchecked,
    /// it is taken off as a window closed off it is, open or not; checked, it is put back. After them, each other place of
    /// this stripe whose windows are all off it, so none is out of reach. Opened at the pointer, or beside the stripe for the
    /// menu key.</summary>
    private void ShowChecklist(ToolAnchor anchor, bool atPointer)
    {
        ContextMenu menu = new() { ItemsSource = Checklist(anchor) };
        List<ToolAnchor> emptied = [.. groups.Keys.Where(a => a != anchor && host.Served.Any(w => w.Anchor == a) && host.Served.Where(w => w.Anchor == a).All(w => w.IsClosed))];
        if (emptied.Count > 0)
        {
            menu.ItemsSource = (Control[])[.. Checklist(anchor), new Separator(), .. emptied.Select(a => ToolWindows.ListMenus.Sub(ToolWindow.Name(a), Checklist(a)))];
        }
        if (!atPointer)
        {
            bool left = upper == ToolAnchor.LeftTop;
            menu.Placement = left ? PlacementMode.RightEdgeAlignedTop : PlacementMode.LeftEdgeAlignedTop;
        }
        host.StripeMenu?.Close();
        host.StripeMenu = menu;
        menu.Closed += (_, _) => host.StripeMenu = host.StripeMenu == menu ? null : host.StripeMenu;
        menu.Open(this);
    }

    private List<Control> Checklist(ToolAnchor anchor) =>
        [.. host.Served.Where(w => w.Anchor == anchor).OrderBy(w => w.Order).Select(window =>
        {
            string id = window.Id;
            return (Control)ToolWindows.ListMenus.Toggle(window.Title, !window.IsClosed, on => host.SetOnStripe(id, on), icon: window.Icon);
        })];

    /// <summary>More's menu: the windows the stripe has no room for, each shown or hidden by a click as its button would.</summary>
    private void ShowMore()
    {
        more.IsChecked = false;
        // Beside the stripe, level with the button, opening into the window.
        bool left = upper == ToolAnchor.LeftTop;
        double at = more.TranslatePoint(default, this)?.X ?? 0;
        ContextMenu menu = new()
        {
            Placement = left ? PlacementMode.RightEdgeAlignedTop : PlacementMode.LeftEdgeAlignedTop,
            PlacementRect = left ? new Rect(0, 0, Bounds.Width - at, more.Bounds.Height) : new Rect(-at, 0, at + more.Bounds.Width, more.Bounds.Height),
        };
        foreach (ToolWindow window in Overflowing)
        {
            string id = window.Id;
            menu.Items.Add(ToolWindows.ListMenus.Toggle(window.Title, window.IsShown, _ => host.Toggle(id), icon: window.Icon));
        }
        menu.Open(more);
    }
}
