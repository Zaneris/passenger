using Avalonia;
using Avalonia.Controls;
using Passenger.App.ToolWindows;

namespace Passenger.App;

/// <summary>A rule of the toolbar's row with, before it, a button that comes and goes with what runs (Apply Hot Reload
/// Changes): there where the row has room left, else not at all, before a name or a button gives way, so nothing before it
/// moves as a program starts or ends. Its action's keys and the Run and Debug windows' own button do the same.</summary>
public sealed class PassingTool : PartsRow, IGivesWayFirst
{
    private readonly Control rule = ToolBars.Rule();

    public PassingTool()
    {
        ClipToBounds = true;
        Children.Add(rule);
    }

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
                Children.Insert(0, value);
            }
        }
    }

    /// <summary>The rule's width alone.</summary>
    public double LeastWidth => rule.DesiredSize.Width;

    public double LeavesFree => 0;

    /// <summary>What the button takes before the rule, as far from it as the row's buttons stand from each other.</summary>
    private double Before => Button is { IsVisible: true } button ? button.DesiredSize.Width + Gaps.Hair : 0;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (Control child in Children)
        {
            child.Measure(availableSize.WithWidth(double.PositiveInfinity));
        }
        bool fits = availableSize.Width >= Before + LeastWidth;
        return new Size(LeastWidth + (fits ? Before : 0), Children.Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // With no room for it the button stands out of the place, which clips it.
        bool fits = finalSize.Width >= Before + LeastWidth;
        if (Button is { } button)
        {
            Show(button, fits);
            button.Arrange(new Rect(fits ? 0 : -Before - LeastWidth, 0, button.DesiredSize.Width, finalSize.Height));
        }
        rule.Arrange(new Rect(Math.Max(0, finalSize.Width - LeastWidth), 0, LeastWidth, finalSize.Height));
        return finalSize;
    }
}
