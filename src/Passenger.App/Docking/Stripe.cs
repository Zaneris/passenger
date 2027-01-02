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
/// button from one layout to the next, moved where its window went. More Tool Windows (⋮) at the left stripe's foot, and at
/// the right one's while it has no room for its buttons, lists every window to open (<see cref="ToolWindowRows"/>); a right
/// click lists them to put on the stripe or take off.</summary>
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
        PathIcon dots = new();
        dots.Bind(PathIcon.DataProperty, dots.GetResourceObservable(IconKeys.More));
        more = new ToggleButton { Classes = { StyleClasses.Stripe, left ? StyleClasses.Left : StyleClasses.Right }, Content = dots, IsVisible = left, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, Gaps.Tight, 0, 0), [DockPanel.DockProperty] = Dock.Bottom };
        ToolButtons.Tip(more, DockingWords.MoreToolWindows);
        more.Click += (_, _) => ShowMore(byKeys: false);
        StackPanel sides = new() { [DockPanel.DockProperty] = Dock.Top, Children = { groups[upper], gap, groups[lower] } };
        groups[bottom].VerticalAlignment = VerticalAlignment.Bottom;
        groups[bottom][DockPanel.DockProperty] = Dock.Bottom;
        Child = new Panel { Children = { new DockPanel { Margin = new Thickness(0, Gaps.Small), Children = { more, sides, groups[bottom] } }, new ThemeBackdrop(BackgroundPlaces.Frame) } };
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
        ShownWords.Set(button, ToolTip.TipProperty, SharedWords.Explained(ActionTips.Named(window.Title, shortcuts[window]), window.Purpose));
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

    /// <summary>Hides the last buttons while the stripe is too short for them all, reached through More then: worked out from the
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
        bool overflowing = Height(left) > room;
        // The bottom group's last buttons go first, then the lower side's, then the upper's, its first always kept.
        while (overflowing && Height(true) > room && (shown[2] > 0 || shown[1] > 0 || shown[0] > 1))
        {
            int from = shown[2] > 0 ? 2 : shown[1] > 0 ? 1 : 0;
            shown[from]--;
        }
        for (int g = 0; g < lists.Length; g++)
        {
            for (int i = 0; i < lists[g].Count; i++)
            {
                bool hidden = i >= shown[g];
                if (lists[g][i].IsVisible == hidden)
                {
                    lists[g][i].IsVisible = !hidden;
                }
            }
        }
        gap.IsVisible = shown[0] > 0 && shown[1] > 0;
        bool shows = left || overflowing;
        if (more.IsVisible != shows)
        {
            more.IsVisible = shows;
        }
    }

    /// <summary>A right click anywhere on the stripe, or the menu key on a button of it, lists the windows to put on it or take
    /// off, at the pointer, or beside the stripe for the menu key.</summary>
    private void OnContextRequested(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        host.ListWindows(this, e.TryGetPosition(this, out Point _) ? PlacementMode.Pointer : Beside, switches: true);
    }

    /// <summary>Where a menu opens beside the stripe, into the window.</summary>
    private PlacementMode Beside => left ? PlacementMode.RightEdgeAlignedBottom : PlacementMode.LeftEdgeAlignedBottom;

    /// <summary>Opens More's tip saying what is there (<see cref="DockHost.PointOutMore"/>), its own words back in it once it
    /// closes.</summary>
    public void PointOutMore(TopLevel top)
    {
        ShownWords.Set(more, ToolTip.TipProperty, DockingWords.MoreAreHere);
        ToolTip.SetIsOpen(more, true);
        top.AddHandler(PointerPressedEvent, Close, RoutingStrategies.Tunnel, handledEventsToo: true);
        top.AddHandler(KeyDownEvent, Close, RoutingStrategies.Tunnel, handledEventsToo: true);

        void Close(object? sender, RoutedEventArgs e)
        {
            top.RemoveHandler(PointerPressedEvent, Close);
            top.RemoveHandler(KeyDownEvent, Close);
            ToolTip.SetIsOpen(more, false);
            ToolButtons.Tip(more, DockingWords.MoreToolWindows);
        }
    }

    /// <summary>Whether More Tool Windows shows on it.</summary>
    public bool ShowsMore => IsVisible && more.IsVisible;

    /// <summary>More's menu, every tool window to open, beside the stripe and up from the button; opened from the keys, its first
    /// row has them.</summary>
    public void ShowMore(bool byKeys)
    {
        more.IsChecked = false;
        host.ListWindows(more, Beside, switches: false, byKeys);
    }
}
