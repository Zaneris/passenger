using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Passenger.App.ToolWindows;

namespace Passenger.App;

/// <summary>A rule of the toolbar's row with, before it, a button that comes and goes with what runs (Apply Hot Reload
/// Changes): there where the row has room left, else not at all, before a name or a button gives way, so nothing before it
/// moves as a program starts or ends. Its action's keys and the Run and Debug windows' own button do the same.</summary>
public sealed class PassingTool : Panel, IGivesWayFirst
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
                before.ClearValue(KeyboardNavigation.IsTabStopProperty);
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
        if (Button is { } button)
        {
            KeyboardNavigation.SetIsTabStop(button, fits);
        }
        return new Size(LeastWidth + (fits ? Before : 0), Children.Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // With no room for it the button stands out of the place, which clips it.
        double at = finalSize.Width >= Before + LeastWidth ? 0 : -Before - LeastWidth;
        Button?.Arrange(new Rect(at, 0, Button.DesiredSize.Width, finalSize.Height));
        rule.Arrange(new Rect(Math.Max(0, finalSize.Width - LeastWidth), 0, LeastWidth, finalSize.Height));
        return finalSize;
    }
}
