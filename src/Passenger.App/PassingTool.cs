using Avalonia;
using Avalonia.Controls;
using Passenger.App.ToolWindows;

namespace Passenger.App;

/// <summary>The place on the toolbar of a button that comes and goes with what runs (Apply Hot Reload Changes), where its
/// coming moves nothing, so what is under the pointer as a program starts stays under it: on the title bar the first of the
/// group at the right, its room kept free while it is away (<see cref="Kept"/>); in the toolbar's row the last, after a rule
/// of its own, their room kept free where the row has it, so the search field after them stands still, else not there at all,
/// before a name or a button gives way. Its action's keys and the Run and Debug windows' own button do the same.</summary>
public sealed class PassingTool : PartsRow, IGivesWayFirst
{
    private readonly Control rule = ToolBars.Rule();

    public PassingTool()
    {
        ClipToBounds = true;
        Children.Add(rule);
    }

    /// <summary>Whether the button's room is kept while it is away, with no rule beside it.</summary>
    public bool Kept { get; set; }

    /// <summary>The button, given its place here and taken out of it with null.</summary>
    public Button? Button
    {
        get;
        set
        {
            if (field is { } before)
            {
                Children.Remove(before);
                Show(before, true);
            }
            field = value;
            if (value is not null)
            {
                Children.Add(value);
            }
        }
    }

    public double LeastWidth => Kept ? Room : 0;

    public double LeavesFree => 0;

    /// <summary>What the button takes, shown or not.</summary>
    private double Room => Button is { Width: > 0 and var width } ? width : 0;

    /// <summary>What it takes, shown or not, with the rule before it, as far from it as the row's buttons stand from each other.</summary>
    private double WithRule => Button is not null ? rule.DesiredSize.Width + Gaps.Hair + Room : 0;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (Control child in Children)
        {
            child.Measure(availableSize.WithWidth(double.PositiveInfinity));
        }
        return new Size(Kept ? Room : availableSize.Width >= WithRule ? WithRule : 0, Children.Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // With no room for them, or no button, the rule and the button stand out of the place, which clips it.
        bool fits = Kept || (Button is { IsVisible: true } && finalSize.Width >= WithRule);
        double left = fits ? 0 : -WithRule - rule.DesiredSize.Width;
        rule.Arrange(new Rect(Kept ? -rule.DesiredSize.Width : left, 0, rule.DesiredSize.Width, finalSize.Height));
        if (Button is { } button)
        {
            Show(button, fits);
            button.Arrange(new Rect(Kept ? 0 : left + rule.DesiredSize.Width + Gaps.Hair, 0, Room, finalSize.Height));
        }
        return finalSize;
    }
}
