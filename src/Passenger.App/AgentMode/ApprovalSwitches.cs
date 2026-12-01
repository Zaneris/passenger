using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.AgentMode.Gates;

namespace Passenger.App.AgentMode;

/// <summary>How much the orchestrator asks first, as two switches in the box the person writes in: "Ask me before
/// building" (each plan waits for the person) and "Ask me before landing" (each change waits for them). Both off is Auto;
/// landing only is Review before landing; building takes landing with it, Full control. Only the person flips them.</summary>
public sealed class ApprovalSwitches : UserControl
{
    private bool showing;

    public ApprovalSwitches()
    {
        Building.Content = "Ask me before building";
        Landing.Content = "Ask me before landing";
        ToolTip.SetTip(Building, "Each plan waits for your approval before an agent builds it");
        ToolTip.SetTip(Landing, "Each change waits for your Land; the orchestrator still reviews it first");
        foreach (CheckBox box in (ReadOnlySpan<CheckBox>)[Building, Landing])
        {
            box.VerticalAlignment = VerticalAlignment.Center;
            box.IsCheckedChanged += (_, _) =>
            {
                if (!showing)
                {
                    Picked?.Invoke(this, LevelOf(Building.IsChecked == true, Landing.IsChecked == true));
                }
            };
        }
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Gaps.Wide, Children = { Building, Landing } };
    }

    public CheckBox Building { get; } = new() { Name = "AskBeforeBuilding" };

    public CheckBox Landing { get; } = new() { Name = "AskBeforeLanding" };

    /// <summary>The level the switches now say.</summary>
    public event EventHandler<ControlLevel>? Picked;

    /// <summary>The level as the switches say it: building asked takes landing with it.</summary>
    public static ControlLevel LevelOf(bool building, bool landing) =>
        building ? ControlLevel.Full : landing ? ControlLevel.Review : ControlLevel.Auto;

    /// <summary>Shows a level: Full control both on (landing fixed on), Review before landing landing alone, Auto neither.</summary>
    public void Show(ControlLevel level)
    {
        showing = true;
        Building.IsChecked = level == ControlLevel.Full;
        Landing.IsChecked = level != ControlLevel.Auto;
        Landing.IsEnabled = level != ControlLevel.Full;
        showing = false;
    }
}
