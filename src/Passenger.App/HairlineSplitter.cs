using Avalonia;
using Avalonia.Controls;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A splitter that shares a panel with the hairline drawn under it and resizes the grid that panel stands in,
/// where a GridSplitter looks only to its own parent; a stop of Tab which the arrows move, named so to a screen reader.</summary>
public sealed class HairlineSplitter : GridSplitter
{
    public HairlineSplitter() => ShownWords.SetName(this, SharedWords.Divider);

    protected override Type StyleKeyOverride => typeof(GridSplitter);

    protected override Grid? GetParentGrid() => Holder() is { Parent: Grid grid } ? grid : base.GetParentGrid();

    protected override StyledElement GetPropertiesValueSource() => Holder() is { Parent: Grid } panel ? panel : base.GetPropertiesValueSource();

    private Panel? Holder() => Parent is Panel panel and not Grid ? panel : null;
}

/// <summary>The divider between two panes of a grid, in a 1 px row or column of its own: the hairline, and a splitter
/// reaching a tight step past it on either side. It stands above the panes, since the one after it would otherwise take
/// the pointer on that side of the line. Between panes of two grounds (a tool window beside the editor) it draws no line,
/// the shades telling them apart, and is only the splitter.</summary>
public sealed class HairlineDivider : Panel
{
    private readonly Border line = new() { IsHitTestVisible = false };
    private readonly bool drawn;

    public HairlineDivider(GridResizeDirection direction, bool drawn = true)
    {
        ZIndex = 1;
        this.drawn = drawn;
        line.Bind(Border.BackgroundProperty, line.GetResourceObservable(TokenKeys.Divider));
        line.IsVisible = drawn;
        Splitter = new HairlineSplitter { Classes = { direction == GridResizeDirection.Columns ? StyleClasses.Hairline : StyleClasses.HairlineRows }, ResizeDirection = direction };
        Children.Add(line);
        Children.Add(Splitter);
    }

    public HairlineSplitter Splitter { get; }

    /// <summary>Whether it stands between two panels (<see cref="Panels"/>): where the theme stands them apart, the frame shows
    /// in the room between them, with no line.</summary>
    public bool BetweenPanels { get; init; }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == Panels.GapProperty && BetweenPanels)
        {
            line.IsVisible = drawn && Panels.GetGap(this) == 0;
        }
    }

    /// <summary>Whether the line is drawn: only between two panes of one ground.</summary>
    public bool Drawn => line.IsVisible;

    /// <summary>A divider under what stands between two panes in a column or row of its own (a diff's strip), no line of
    /// its own drawn and the whole of it the splitter: a drag on what stands over it, anywhere that takes no press of its
    /// own, moves the panes either side.</summary>
    public static HairlineDivider Under(GridResizeDirection direction)
    {
        HairlineDivider divider = new(direction, drawn: false) { ZIndex = -1 };
        divider.Splitter.Width = divider.Splitter.Height = double.NaN;
        divider.Splitter.Margin = default;
        return divider;
    }
}
