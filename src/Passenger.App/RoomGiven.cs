using Avalonia;
using Avalonia.Controls;

namespace Passenger.App;

/// <summary>How a row of parts (<see cref="ShrinkingRow"/>, <see cref="ToolWindows.ToolFlow"/>, two places' titled tabs)
/// measures a part again once it has given it its room, every such row's one way: a part given all it asked is measured
/// with no bound, so growing (words coming to it, a count gaining a digit, a tab more) it asks more and the row is laid out
/// again, where held to what it asked before its growth would go unheard and it would be drawn past its room, or its tabs
/// hidden beside room to spare; a part given less is measured in that room.</summary>
public static class RoomGiven
{
    /// <summary>Measures a part in <paramref name="room"/> along its row, <paramref name="across"/> the other way, its row
    /// having measured it with no bound before giving it that.</summary>
    /// <param name="down">Whether the row runs down.</param>
    public static void Measure(Control part, double room, double across, bool down = false)
    {
        double along = room >= (down ? part.DesiredSize.Height : part.DesiredSize.Width) ? double.PositiveInfinity : room;
        part.Measure(down ? new Size(across, along) : new Size(along, across));
    }
}
