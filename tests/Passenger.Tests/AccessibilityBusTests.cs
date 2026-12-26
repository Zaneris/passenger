using Passenger.App.AtSpi;

namespace Passenger.Tests;

/// <summary>What Orca is told of a text on Linux's accessibility bus in the place of Avalonia's own answers (<see cref="AccessibilityBus"/>): over the peers themselves, so
/// a move of Avalonia's version that has the bridge otherwise fails here and not at a person's screen reader.</summary>
public sealed class AccessibilityBusTests
{
    [Fact]
    public void Avalonias_bridge_to_the_accessibility_bus_is_as_ours_stand_on_it()
    {
        Assert.Null(AccessibilityBus.Install());
        Assert.True(AccessibilityBus.Stands, "Avalonia's own answers are asked still, so Orca hears nothing of the caret");
    }
}
