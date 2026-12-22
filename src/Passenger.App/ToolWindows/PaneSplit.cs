using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Passenger.App.ToolWindows;

/// <summary>Two panes, a tool window's or an editor's and its file's own (a preview): side by side, and in a place narrow
/// and tall, as a side dock or the editors beside it are, the first over the second, where side by side would leave
/// neither room for its words; or either way whatever the shape, as its user sets them (<see cref="SetPresentation"/>).
/// Each way keeps its own shares, which its divider moves; one over the other, each may hold a least height whatever the
/// divider says (<see cref="FirstLeastHigh"/>, <see cref="SecondLeastHigh"/>) and keep one the other gives way to until the
/// person moves the divider (<see cref="FirstKeptHigh"/>, <see cref="SecondKeptHigh"/>). With no second pane the first takes
/// it all, no divider of its own standing in the tree; either may stand alone too, the other hidden.</summary>
public sealed class PaneSplit : Grid
{
    private readonly Control first;
    private Control? second;
    private readonly string across;
    private readonly string down;
    private readonly HairlineDivider beside = new(GridResizeDirection.Columns) { [ColumnProperty] = 1, [RowSpanProperty] = 3 };
    private readonly HairlineDivider under = new(GridResizeDirection.Rows) { [RowProperty] = 1, [ColumnSpanProperty] = 3, IsVisible = false };
    private bool stacked;

    /// <summary>One over the other (true) or side by side (false) whatever the place's shape; null as the shape stands them.</summary>
    private bool? stackedOverride;

    /// <summary>Whether the second pane, while there is one, stands alone over every cell, the first hidden.</summary>
    private bool secondOnly;

    /// <summary>Whether the first pane stands alone over every cell, the second hidden.</summary>
    private bool firstOnly;

    /// <summary>Whether the first pane is hidden by <see cref="secondOnly"/>.</summary>
    private bool firstHidden;

    /// <summary>Whether the second pane is hidden by <see cref="firstOnly"/>.</summary>
    private bool secondHidden;

    /// <summary>Whether the person moved the divider one over the other since the shares were laid.</summary>
    private bool moved;

    /// <param name="first">The left pane, or the upper.</param>
    /// <param name="second">The right pane, or the lower; null for none yet.</param>
    /// <param name="across">Their columns side by side, the divider's between them ("2*,1,3*").</param>
    /// <param name="down">Their rows one over the other; those of <paramref name="across"/> by default.</param>
    public PaneSplit(Control first, Control? second, string across, string? down = null)
    {
        this.first = first;
        this.across = across;
        this.down = down ?? across;
        ColumnDefinitions = new ColumnDefinitions(across);
        RowDefinitions = new RowDefinitions(this.down);
        this.second = second;
        Children.AddRange(second is null ? [first] : [first, beside, under, second]);
        under.Splitter.DragStarted += (_, _) =>
        {
            moved = true;
            Lay();
        };
        Lay();
    }

    /// <summary>Whether the first pane is a side panel beside the second, which holds the view's own work (the Git window's
    /// branches beside its log): what is given the view's keys, and Find's, is the second's before it (<see cref="MainFirst"/>).</summary>
    public bool FirstAside { get; init; }

    /// <summary>Whether a part of a view with no split stands before its own work as a side panel does (the Commit window's
    /// files over its message): first in Tab's order, and after the rest in <see cref="MainFirst"/>'s.</summary>
    public static readonly AttachedProperty<bool> AsideProperty = AvaloniaProperty.RegisterAttached<PaneSplit, Control, bool>("Aside");

    /// <summary>Controls in their order, those of a side panel (<see cref="FirstAside"/>, <see cref="AsideProperty"/>) after
    /// the rest, so a view's keys and Find's go to its own work before a panel beside it.</summary>
    public static IEnumerable<T> MainFirst<T>(IEnumerable<T> controls) where T : Visual =>
        controls.OrderBy(control => control.GetVisualAncestors().Any(above => above is PaneSplit { FirstAside: true } split ? split.first.IsVisualAncestorOf(control) : above.GetValue(AsideProperty)));

    /// <summary>The least height the first pane takes while the panes stand one over the other, whatever the divider says:
    /// the part of it that must stay in reach (a bar).</summary>
    public double FirstLeastHigh
    {
        get;
        set
        {
            if (value != field)
            {
                field = value;
                Lay();
            }
        }
    }

    /// <summary>The least height the second pane takes while the panes stand one over the other, whatever the divider says.</summary>
    public double SecondLeastHigh
    {
        get;
        set
        {
            if (value != field)
            {
                field = value;
                Lay();
            }
        }
    }

    /// <summary>The height the first pane keeps while the panes stand one over the other, the second giving way to it down
    /// to its own least, until the person moves the divider: from then on their split stands, whatever room it leaves.</summary>
    public double FirstKeptHigh
    {
        get;
        set
        {
            if (value != field)
            {
                field = value;
                Lay();
            }
        }
    }

    /// <summary>The height the second pane keeps while the panes stand one over the other, the first giving way to it down
    /// to its own least, until the person moves the divider: from then on their split stands, whatever room it leaves.</summary>
    public double SecondKeptHigh
    {
        get;
        set
        {
            if (value != field)
            {
                field = value;
                Lay();
            }
        }
    }

    /// <summary>The right pane, or the lower; null while the first stands alone. One coming where none was takes the first
    /// shares again; one in another's place keeps the shares its divider moved.</summary>
    public Control? Second
    {
        get => second;
        set
        {
            if (value == second)
            {
                return;
            }
            if (second is not null)
            {
                // A pane going takes back what this split's own hiding did to it.
                second.IsVisible = second.IsVisible || secondHidden;
                secondHidden = false;
                Children.Remove(second);
            }
            else
            {
                ColumnDefinitions = new ColumnDefinitions(across);
                RowDefinitions = new RowDefinitions(down);
                moved = false;
                Children.AddRange([beside, under]);
            }
            second = value;
            if (value is not null)
            {
                Children.Add(value);
            }
            else
            {
                Children.RemoveAll([beside, under]);
            }
            Lay();
        }
    }

    /// <summary>Whether the panes stand one over the other.</summary>
    public bool IsStacked => stacked;

    /// <summary>The divider between the panes as they stand.</summary>
    public HairlineDivider Divider => stacked ? under : beside;

    /// <summary>The panes turned, one over the other or side by side.</summary>
    internal event EventHandler? DirectionChanged;

    /// <summary>The panes stand as <paramref name="stack"/> says whatever the place's shape (null: as the shape stands
    /// them), and with <paramref name="onlySecond"/> the second alone while there is one, with <paramref name="onlyFirst"/>
    /// the first alone.</summary>
    internal void SetPresentation(bool? stack, bool onlySecond = false, bool onlyFirst = false)
    {
        if (stackedOverride == stack && secondOnly == onlySecond && firstOnly == onlyFirst)
        {
            return;
        }
        stackedOverride = stack;
        secondOnly = onlySecond;
        firstOnly = onlyFirst;
        Lay();
        InvalidateMeasure();
    }

    /// <summary>The way to stand the panes turned from how they stand: one over the other (true) or side by side (false),
    /// null where that is how the place's shape stands them.</summary>
    internal bool? Turned => !stacked == ToolLayout.Stacks(Bounds.Width, Bounds.Height) ? null : !stacked;

    protected override Size MeasureOverride(Size availableSize)
    {
        if ((stackedOverride ?? ToolLayout.Stacks(availableSize.Width, availableSize.Height)) != stacked)
        {
            stacked = !stacked;
            Lay();
            DirectionChanged?.Invoke(this, EventArgs.Empty);
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>Each pane and divider held within the split: the grid rounds each share to whole pixels apart, so two
    /// halves of an odd width (131.5 each) come to a pixel more than the split has, and a pane laid over both, or the second
    /// beside the first, ran a pixel past its edge.</summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        Size arranged = base.ArrangeOverride(finalSize);
        foreach (Control child in Children)
        {
            Rect slot = child.Bounds.Inflate(child.Margin);
            if (child.IsVisible && (slot.Right > arranged.Width || slot.Bottom > arranged.Height))
            {
                child.Arrange(new Rect(slot.X, slot.Y, Math.Max(0, Math.Min(slot.Width, arranged.Width - slot.X)), Math.Max(0, Math.Min(slot.Height, arranged.Height - slot.Y))));
            }
        }
        return arranged;
    }

    /// <summary>Each pane in its place and the divider between them as they stand, or either alone over every cell.</summary>
    private void Lay()
    {
        bool alone = secondOnly && second is not null;
        bool firstAlone = firstOnly && !alone && second is not null;
        beside.IsVisible = second is not null && !alone && !firstAlone && !stacked;
        under.IsVisible = second is not null && !alone && !firstAlone && stacked;
        if (alone != firstHidden)
        {
            // Only this split's own hiding is undone, never the first pane's own (a log's branches turned off).
            firstHidden = alone;
            first.IsVisible = !alone;
        }
        if (second is not null && firstAlone != secondHidden)
        {
            secondHidden = firstAlone;
            second.IsVisible = !firstAlone;
        }
        Place(first, 0, second is null || firstAlone);
        if (second is not null)
        {
            Place(second, 2, alone);
        }
        if (RowDefinitions.Count == 3)
        {
            bool both = second is not null && !alone && !firstAlone && stacked;
            RowDefinitions[0].MinHeight = both ? Math.Max(FirstLeastHigh, moved ? 0 : FirstKeptHigh) : 0;
            RowDefinitions[2].MinHeight = both ? Math.Max(SecondLeastHigh, moved ? 0 : SecondKeptHigh) : 0;
        }
    }

    /// <summary>A pane in its column and every row, or its row and every column; alone, in every one.</summary>
    private void Place(Control pane, int at, bool alone)
    {
        bool rows = stacked || alone;
        bool columns = !stacked || alone;
        SetColumn(pane, rows ? 0 : at);
        SetColumnSpan(pane, rows ? 3 : 1);
        SetRow(pane, columns ? 0 : at);
        SetRowSpan(pane, columns ? 3 : 1);
    }
}
