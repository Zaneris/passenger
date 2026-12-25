namespace Passenger.App.ToolWindows;

/// <summary>The rows of one list whose parts stand one way in all of them (<see cref="ToolFlow.Alike"/>): side by side where
/// every row has the room, and where one has not, each part of every row in a row of its own. A row is known by what it
/// shows, so one scrolled out of sight still counts, and scrolling changes nothing back.</summary>
public sealed class FlowsAlike
{
    private readonly Dictionary<object, double> asked = [];
    private readonly HashSet<ToolFlow> flows = [];
    private bool broken;

    /// <summary>Whether a flow's parts stand apart, given the width they ask side by side and the width it has.</summary>
    internal bool Breaks(ToolFlow flow, double needed, double room)
    {
        flows.Add(flow);
        asked[flow.DataContext ?? flow] = needed;
        bool now = asked.Values.Max() > room;
        if (now != broken)
        {
            broken = now;
            foreach (ToolFlow other in flows)
            {
                if (other != flow)
                {
                    other.InvalidateMeasure();
                }
            }
        }
        return now;
    }
}
