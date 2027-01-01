using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.Core;

namespace Passenger.App.Docking;

/// <summary>How a tool window stands: in its place, in a window kept over the IDE's, in a window of its own the
/// system manages like any other, or as a tab among the editors.</summary>
public enum ToolMode
{
    Docked,
    Floating,
    Windowed,
    Editor,
}

/// <summary>A tool window (Explorer, Debug, Unit Tests): its content, its button on a stripe, and where it docks.
/// The person moves it by dragging its button or its header, or with Move to in its header's menu. One given how to
/// build its view builds it when first shown or asked for, so a window's start makes no view it hides (#233).</summary>
public sealed class ToolWindow([IdentifierOf(typeof(ToolWindowIds))] string id, Words title, string icon, Func<Control> build, ToolAnchor anchor) : Observable
{
    private ToolAnchor anchor = anchor;
    private bool isShown;
    private Words title = title;
    private Control? content;
    private Control? headerTools;

    /// <summary>What in its view last had the keys, which its action gives them back to.</summary>
    private Control? hadKeys;

    /// <summary>The list's row that last had the keys, where <see cref="hadKeys"/> was one.</summary>
    private RowWithKeys? hadRow;

    /// <summary>A tool window whose view is made already (the Explorer's, open at first).</summary>
    public ToolWindow(string id, Words title, string icon, Control content, ToolAnchor anchor) : this(id, title, icon, () => content, anchor)
    {
        this.content = content;
        FollowKeys(content);
    }

    [IdentifierOf(typeof(ToolWindowIds))]
    public string Id { get; } = id;

    /// <summary>Its name on its header and button, a count with it when it has one ("Problems 3"): ToolWindowTitles' words.</summary>
    public Words Title
    {
        get => title;
        set => Set(ref title, value);
    }

    /// <summary>The theme's icon resource for its stripe button.</summary>
    public string Icon { get; } = icon;

    /// <summary>Its view, built the first time it is asked for: as it is shown, or by what reads or acts on it.</summary>
    public Control Content
    {
        get
        {
            if (content is null)
            {
                content = build();
                FollowKeys(content);
                Built?.Invoke(this, EventArgs.Empty);
            }
            return content;
        }
    }

    /// <summary>Its view where it is built already; null until it is first shown.</summary>
    internal Control? Made => content;

    private void FollowKeys(Control view) =>
        view.AddHandler(InputElement.GotFocusEvent, (_, e) =>
        {
            hadKeys = e.Source as Control;
            hadRow = RowWithKeys.Of(hadKeys);
            GotKeys?.Invoke(this, EventArgs.Empty);
        }, RoutingStrategies.Bubble, handledEventsToo: true);

    /// <summary>Gives its view the keys, as its action does once it shows: back to what in it had them last, still shown (a
    /// list's row, or its item's row, still chosen: <see cref="ListKeys.Hold(RowWithKeys, NavigationMethod)"/>), else its first
    /// search box or list, a side panel's after the view's own (its chosen row, the first where none is), else the first text
    /// that takes them (a console), else the view itself until they leave it, so nothing typed goes to the file. Given them
    /// as by Tab (<paramref name="method"/>), what takes them draws the ring round it; false where nothing in it could.</summary>
    internal bool TakeKeys(NavigationMethod method = NavigationMethod.Unspecified)
    {
        Control view = Content;
        if (TopLevel.GetTopLevel(view) is null)
        {
            return false;
        }
        view.UpdateLayout();
        if (hadRow is { } row ? Shown(row.List) && ListKeys.Hold(row, method) : hadKeys is { } had && Shown(had) && had.Focus(method))
        {
            return true;
        }
        List<Control> shown = [.. ToolWindows.PaneSplit.MainFirst(view.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.IsEffectivelyEnabled))];
        foreach (Control each in shown)
        {
            switch (each)
            {
                case TextBox { IsReadOnly: false, Focusable: true } search when search.Focus(method):
                    return true;
                case ListBox { ItemCount: > 0 } list when ListKeys.Hold(list, chooseFirst: true, method):
                    return true;
            }
        }
        if (shown.FirstOrDefault(c => c.Focusable && c is not (Button or ComboBox or Thumb)) is { } text && text.Focus(method))
        {
            if (text is ListBox)
            {
                PassOnceFilled(text, method);
            }
            return true;
        }
        if (view.Focusable)
        {
            return view.Focus(method);
        }
        // Focusable only while it holds them, so a press on its toolbar never takes them from the editor.
        view.Focusable = true;
        view.LostFocus += LetGo;
        if (!view.Focus(method))
        {
            LetGo(view, new RoutedEventArgs());
            return false;
        }
        PassOnceFilled(view, method);
        return true;

        void LetGo(object? sender, RoutedEventArgs e)
        {
            view.LostFocus -= LetGo;
            view.Focusable = false;
        }

        bool Shown(Control control) => view.IsVisualAncestorOf(control) && control.IsEffectivelyVisible && control.IsEffectivelyEnabled;
    }

    /// <summary>A view shown before its list was filled holds the keys itself, or its empty list does: once a list in it shows
    /// rows they pass on to its chosen one (<see cref="TakeKeys"/>), unless the person has moved them elsewhere by then.</summary>
    private void PassOnceFilled(Control holder, NavigationMethod method)
    {
        Control view = Content;
        view.LayoutUpdated += Look;
        holder.LostFocus += Leave;

        void Leave(object? sender, RoutedEventArgs e)
        {
            view.LayoutUpdated -= Look;
            holder.LostFocus -= Leave;
        }

        void Look(object? sender, EventArgs e)
        {
            if (view.GetVisualDescendants().OfType<ListBox>().Any(list => list.ItemCount > 0 && list.IsEffectivelyVisible))
            {
                view.LayoutUpdated -= Look;
                // Raised within the layout pass, where nothing may be laid out: once it is done.
                UiThread.Post(() =>
                {
                    if (holder.IsFocused)
                    {
                        Leave(null, new RoutedEventArgs());
                        hadKeys = null;
                        hadRow = null;
                        TakeKeys(method);
                    }
                });
            }
        }
    }

    /// <summary>Whether its view has been built: what only looks among the views made (which one holds the keys) passes
    /// over one that has not.</summary>
    public bool IsBuilt => content is not null;

    /// <summary>Its view was built, as it was first shown or asked for.</summary>
    public event EventHandler? Built;

    /// <summary>Runs <paramref name="follow"/> as the window's view is built and each time the window comes to be seen or no
    /// longer is (<see cref="IsSeen"/>), for what follows the editor only while somebody sees it.</summary>
    public void FollowShown(Action follow)
    {
        Built += (_, _) => follow();
        PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(IsSeen))
            {
                follow();
            }
        };
    }

    /// <summary>Something in its view took the keys.</summary>
    public event EventHandler? GotKeys;

    /// <summary>Controls of its own for its header, after its title (the Explorer's view switch).</summary>
    public Control? HeaderTools
    {
        get => headerTools ??= Tools?.Invoke();
        init => headerTools = value;
    }

    /// <summary>The header's controls of a view built when first shown, asked for once its <see cref="Content"/> is.</summary>
    public Func<Control?>? Tools { get; init; }

    /// <summary>Menu items of its own atop its header's options (the Explorer's Appearance), made as the menu
    /// opens.</summary>
    public Func<IReadOnlyList<Control>>? Options { get; init; }

    /// <summary>The id of the action that shows it, if there is one (its shortcut is the button's tip): the dock adds it
    /// to the window's actions, to run from anywhere, the terminal too.</summary>
    public string? Action { get; init; }

    /// <summary>Its action's name in Find Action, where the window's own would be another action's ("Run Tool Window").</summary>
    public Words? ActionTitle { get; init; }

    /// <summary>Other names Find Action finds its action by, such as the window's older name (Database for DB Deck).</summary>
    public IReadOnlyList<string> ActionWords { get; init; } = [];

    /// <summary>The names of the tabs it always holds (the Git window's Log), by which Find Action finds its action too.</summary>
    public IReadOnlyList<Words> TabNames { get; init; } = [];

    /// <summary>Where the menus list its action, besides View's Tool Windows.</summary>
    public IReadOnlyList<MenuPlace> Menus { get; init; } = [];

    /// <summary>Whether its shortcut, pressed now, hides it rather than shows it: the terminal's does from inside. Chosen in a
    /// list or a menu, or by Find Action, it always shows, with the keys.</summary>
    public Func<bool>? KeysLeave { get; init; }

    /// <summary>Whether a show the person asks for (its stripe's button, its tab, a move) gives it the keys as its action
    /// does: the terminal's, shown to be typed into. A layout showing it, or an attached agent's call, never does.</summary>
    public bool TakesKeysAsShown { get; init; }

    /// <summary>What is chosen in it (its rows), for actions that run on them while it has the keys.</summary>
    public Func<object?>? Chosen { get; init; }

    /// <summary>What Rename does on what is chosen in it, by whichever keys and menu ask for it while it has the keys: null
    /// with nothing chosen it renames, or null itself for a window that renames nothing, where Rename greys.</summary>
    public Func<RowAct?>? Renames { get; init; }

    /// <summary>The symbol its list was asked for (a search's usages, a hierarchy), or the one its chosen row names, which Rename,
    /// Safe Delete, Move, Change Signature and Find Usages act on while it has the keys; null for a window that lists none's.</summary>
    public Func<ToolWindows.ListedSymbol?>? Symbol { get; init; }

    /// <summary>One of the window's actions its header carries as a button before Expand All, with the button's icon and
    /// the action's title for its tip (the Explorer's Select Opened File).</summary>
    public (string Action, string Icon, Words Title)? HeaderAction { get; init; }

    /// <summary>Opens every row of its tree, for Expand All, its button in the header; none declared for a window whose trees
    /// open whole by themselves (<see cref="TreeIn"/>).</summary>
    public Action? ExpandAll { get; init; }

    /// <summary>Closes every row of its tree but the top ones, for Collapse All, its button in the header.</summary>
    public Action? CollapseAll { get; init; }

    /// <summary>Whether Expand All and Collapse All are its Options' and its header's: it declares them, or a tree is in its view.</summary>
    public bool HasTree => CollapseAll is not null || content is not null && Trees().Any();

    /// <summary>The tree Expand All and Collapse All open and close whole where it declares neither: the one the keys are in, else the
    /// first shown with rows to open; null with none.</summary>
    public TreeList? TreeIn(Visual? keys)
    {
        TreeList[] shown = content is null ? [] : [.. Trees().Where(tree => tree.IsEffectivelyVisible && tree.Opens)];
        return shown.FirstOrDefault(tree => keys is not null && (tree == keys || tree.IsVisualAncestorOf(keys))) ?? shown.FirstOrDefault();
    }

    private IEnumerable<TreeList> Trees() => Content.GetVisualDescendants().Concat<object>(Content.GetLogicalDescendants()).OfType<TreeList>().Distinct();

    /// <summary>Whether a tree shows in it now, for a window that shows one on some of its pages alone (the profiler's):
    /// Expand All and Collapse All grey while none does, its header's buttons saying why (<see cref="FollowTree"/>). Null
    /// for a window whose tree always shows.</summary>
    public Func<bool>? TreeShown { get; init; }

    /// <summary>Says that whether a tree shows in it may have changed (another page shown), for its header's buttons.</summary>
    public void FollowTree() => Raise(nameof(TreeShown));

    /// <summary>Open in the layout the IDE starts with (the Explorer), and so after Restore Default Layout.</summary>
    public bool OpenAtFirst { get; init; }

    /// <summary>What it is for, in a few words: beside its name in every list of the windows, and under it in its stripe icon's
    /// tip.</summary>
    public required Words Purpose { get; init; }

    /// <summary>What it serves, declared as it is made: every folder, or kinds of project the open folder must hold one of
    /// for it to show (<see cref="Unserved"/>).</summary>
    public required ToolWindowServes Serves { get; init; }

    /// <summary>What brings it to its stripe, declared as it is made: there from the first, or once first used.</summary>
    public required ToolWindowComes Comes { get; init; }

    /// <summary>What becomes of what it shows of a folder as the window leaves it, declared as it is made.</summary>
    public required ToolWindowLeaves Leaves { get; init; }

    /// <summary>Whether it is there from the first in every folder, so the default layout gives it a place on its stripe that
    /// no other's coming or going moves.</summary>
    internal bool IsAlwaysThere => !Comes.Waits && Serves.Kinds == FolderHolds.None;

    /// <summary>Why it serves nothing in the open folder (<see cref="ToolWindowServes.WhyNot"/>), which keeps it off the
    /// stripes, its place and its tabs, its action greyed saying so, its place in the layout kept; null while it serves the
    /// folder, as a window of every folder always does.</summary>
    public Words? Unserved { get; internal set; }

    /// <summary>The action that shows it, as the dock adds it: an agent's shows it with the keys left where they are.</summary>
    internal IdeAction? ShowAction(DockHost dock) => Action is { } id
        ? new IdeAction(id, ActionTitle ?? Title, ActionGroups.ToolWindows, context =>
        {
            if (context.ByAgent)
            {
                dock.ShowForAgent(Id);
            }
            else if (context.ByKeys && KeysLeave?.Invoke() == true)
            {
                dock.Hide(Id);
            }
            else
            {
                dock.Activate(Id);
            }
        })
        {
            Menus = Menus,
            Words = ActionWords,
            Shows = TabNames,
            FromTerminal = true,
            WhyNot = _ => Unserved,
        }
        : null;

    public ToolAnchor Anchor
    {
        get => anchor;
        internal set => Set(ref anchor, value);
    }

    /// <summary>Docked, floating, windowed or an editor tab; its button stays on its anchor's stripe whatever the mode.</summary>
    public ToolMode Mode { get; internal set; }

    /// <summary>Where its own window last stood, floating or windowed, in screen pixels.</summary>
    public PixelRect? WindowBounds { get; internal set; }

    /// <summary>Its place among its anchor's buttons, from the top or the left.</summary>
    public int Order { get; internal set; }

    /// <summary>Open in its place: what its stripe button shows as pressed.</summary>
    public bool IsShown
    {
        get => isShown;
        internal set
        {
            // Hidden, its visit is over, whoever hid it.
            Visit = value ? Visit : null;
            bool seen = IsSeen;
            Set(ref isShown, value);
            TellSeen(seen);
        }
    }

    private bool isLookedAt;

    /// <summary>Whether an agent looks at it apart from the window (<see cref="Showing.UnseenRoot"/>), so its view reads what it
    /// shows as if it were shown; its place, its stripe, its marks and its visit know nothing of it.</summary>
    internal bool IsLookedAt
    {
        get => isLookedAt;
        set
        {
            bool seen = IsSeen;
            isLookedAt = value;
            TellSeen(seen);
        }
    }

    /// <summary>Whether somebody sees what its view shows, a person where it stands or an agent apart: what it reads only
    /// while it is seen goes by this, what is about its place in the window by <see cref="IsShown"/>.</summary>
    public bool IsSeen => isShown || isLookedAt;

    private void TellSeen(bool before)
    {
        if (before != IsSeen)
        {
            Raise(nameof(IsSeen));
        }
    }

    /// <summary>What it left as it came by itself (<see cref="DockHost.Come"/>), while the person did nothing in it nor with
    /// it: it goes back by itself, and no layout keeps it. Null for one the person has open.</summary>
    internal ToolVisit? Visit { get; set; }

    /// <summary>Off its stripe and its place's tabs, closed by its × while the dock takes closed windows off
    /// (<see cref="DockHost.ClosesOffStripe"/>) or unticked in More Tool Windows, until it is opened or ticked again; or
    /// waiting there for its first use (<see cref="Waits"/>).</summary>
    public bool IsClosed => KeptClosed && !(Waits && Held);

    /// <summary>Whether it is closed in the layout to keep: as <see cref="IsClosed"/>, but for one that stands by itself
    /// (<see cref="Held"/>), which the layout has waiting.</summary>
    internal bool KeptClosed
    {
        get;
        set
        {
            field = value;
            Came |= !value;
        }
    }

    /// <summary>Whether it has come to its stripe in this layout, so off it now, it was closed by the person and comes back
    /// only as they show it.</summary>
    public bool Came { get; internal set; }

    /// <summary>Whether it is off its stripe until its first use (<see cref="Comes"/>).</summary>
    internal bool Waits => Comes.Waits && KeptClosed && !Came;

    /// <summary>Whether what it stands for by itself is there now (<see cref="ToolWindowComes.Holds"/>).</summary>
    internal bool Held { get; set; }

    /// <summary>Whether it is on its stripe, or in its place's tabs: serving the open folder and not closed. Its place in the
    /// layout, open or not, is kept meanwhile.</summary>
    public bool IsOnStripe => Unserved is null && !IsClosed;

    /// <summary>Shown by itself as what it serves first came (<see cref="DockHost.Offer"/>), so in this layout it never
    /// is again, but where it went back by itself too (<see cref="DockHost.Go"/>).</summary>
    public bool Offered { get; internal set; }

    /// <summary>Whether it was put where it stands (its place, its order there, its View Mode) otherwise than by the default
    /// layout, which then moves it no more (<see cref="DockHost.UseDefault"/>); null where a layout an earlier version kept
    /// did not say.</summary>
    public bool? PlacedByHand { get; internal set; }

    /// <summary>Whether it was opened or hidden otherwise than the default layout has it; null as
    /// <see cref="PlacedByHand"/>.</summary>
    public bool? OpenedByHand { get; internal set; }

    /// <summary>Whether it was closed off its stripe, or put back on it, otherwise than the default layout has it; null as
    /// <see cref="PlacedByHand"/>.</summary>
    public bool? ClosedByHand { get; internal set; }

    /// <summary>Whether it showed and was closed off its stripe as the dock last told of a change.</summary>
    internal (bool Shown, bool Closed) Told { get; set; }

    /// <summary>The share of its side its half asks while it shares the side with another, one over the other: a split the
    /// person dragged for what it shows, which the window keeps; null leaves the split to the side, as the person last dragged
    /// it there, else by what each view needs (<see cref="IWantsHeight"/>). Each half's least is held whatever it asks.</summary>
    public double? Half
    {
        get;
        set => Set(ref field, value);
    }

    /// <summary>The person dragged the split between its half and the other's: its half's share of the side now.</summary>
    public event EventHandler<double>? HalfDragged;

    internal void DraggedHalf(double share) => HalfDragged?.Invoke(this, share);

    /// <summary>Restore Default Layout forgot every split the person dragged: what the window kept of them goes too, its
    /// <see cref="Half"/> already null.</summary>
    public event EventHandler? HalvesForgotten;

    internal void ForgetHalves()
    {
        Half = null;
        HalvesForgotten?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The name a menu gives a place: "Left Top", "Bottom Right".</summary>
    public static Words Name(ToolAnchor anchor) => anchor switch
    {
        ToolAnchor.LeftTop => DockingWords.LeftTop,
        ToolAnchor.LeftBottom => DockingWords.LeftBottom,
        ToolAnchor.RightTop => DockingWords.RightTop,
        ToolAnchor.RightBottom => DockingWords.RightBottom,
        ToolAnchor.BottomLeft => DockingWords.BottomLeft,
        _ => DockingWords.BottomRight,
    };
}

/// <summary>A window's coming by itself: the docked window whose place it took, if one stood there, and whether it was closed
/// off its stripe until then.</summary>
internal sealed record ToolVisit(ToolWindow? InPlaceOf, bool WasClosed);
