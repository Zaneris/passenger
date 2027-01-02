using Avalonia;
using Avalonia.Controls;
using Passenger.App.ToolWindows;

namespace Passenger.App;

/// <summary>The place on the toolbar of the buttons that come and go with what runs (Apply Hot Reload Changes, and Pause while
/// a program is debugged), where their coming moves nothing, each other neither, so what is under the pointer as a program
/// starts stays under it: on the title bar the first of the group at the right, their room kept free while they are away
/// (<see cref="Kept"/>); in the toolbar's row the last, after a rule of its own. There Pause's room is kept at every width, as
/// it is wanted at each stop, and Hot Reload's, before it, where the row has it to spare, else it is not there at all,
/// before a name or a button gives way: its action's keys and the Run and Debug windows' own button do the same.</summary>
public sealed class PassingTool : PartsRow, IGivesWayFirst
{
    private readonly Control rule = ToolBars.Rule();

    public PassingTool()
    {
        ClipToBounds = true;
        Children.Add(rule);
    }

    /// <summary>Whether the buttons' room is kept while they are away, with no rule beside it.</summary>
    public bool Kept { get; set; }

    /// <summary>Apply Hot Reload Changes, given its place here and taken out of it with null.</summary>
    public Button? HotReload
    {
        get;
        set => field = Put(field, value);
    }

    /// <summary>Pause, Resume while the program is paused, given its place here and taken out of it with null.</summary>
    public Button? Pause
    {
        get;
        set => field = Put(field, value);
    }

    /// <summary>Its buttons as they stand, from the left.</summary>
    public IReadOnlyList<Button> Buttons => [.. (Kept ? (Button?[])[Pause, HotReload] : [HotReload, Pause]).OfType<Button>()];

    /// <summary>What it takes with no more than Pause.</summary>
    public double LeastWidth => Kept ? Whole : Before + Room(Pause);

    public double LeavesFree => 0;

    /// <summary>The rule in the row, as far from the buttons as they stand from each other.</summary>
    private double Before => Kept ? 0 : rule.DesiredSize.Width + Gaps.Hair;

    /// <summary>What it takes with both, shown or not.</summary>
    private double Whole => Before + Room(HotReload) + Gaps.Hair + Room(Pause);

    private Button? Put(Button? before, Button? value)
    {
        if (before is not null)
        {
            Children.Remove(before);
            Show(before, true);
        }
        if (value is not null)
        {
            Children.Add(value);
        }
        return value;
    }

    private static double Room(Button? button) => button is { Width: > 0 and var width } ? width : 0;

    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (Control child in Children)
        {
            child.Measure(availableSize.WithWidth(double.PositiveInfinity));
        }
        return new Size(Buttons.Count == 0 ? 0 : availableSize.Width >= Whole ? Whole : LeastWidth, Children.Max(c => c.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // What has no room stands out of the place, which clips it.
        double away = -Whole - rule.DesiredSize.Width;
        bool both = finalSize.Width >= Whole;
        double left = Before;
        double? first = null;
        foreach (Button button in Buttons)
        {
            bool fits = both || button == Pause;
            Show(button, fits);
            button.Arrange(new Rect(fits ? left : away, 0, Room(button), finalSize.Height));
            first ??= fits && button.IsVisible ? left : null;
            left += fits ? Room(button) + Gaps.Hair : 0;
        }
        // Right before the first there is.
        rule.Arrange(new Rect(!Kept && first is { } at ? at - Before : away, 0, rule.DesiredSize.Width, finalSize.Height));
        return finalSize;
    }
}
