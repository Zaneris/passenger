namespace Passenger.App;

/// <summary>A graph's node's box in the graph's own units, as the arrow keys step between them (<see cref="GraphNodes"/>).</summary>
public readonly record struct GraphBox(double X, double Y, double Width, double Height)
{
    public double MiddleX => X + (Width / 2);

    public double MiddleY => Y + (Height / 2);
}

/// <summary>How the arrow keys step between a graph's nodes (<see cref="GraphPicture{TNode}"/>).</summary>
public static class GraphNodes
{
    /// <summary>The node an arrow steps to from <paramref name="from"/>: of those starting past its middle that way, the row
    /// (or column) of boxes nearest it across the gap between them, and in it the one most nearly in line; the first in
    /// reading order where none is chosen, none where none lies that way.</summary>
    public static TNode? Toward<TNode>(IReadOnlyList<(TNode Node, GraphBox Box)> placed, TNode? from, int across, int down)
        where TNode : notnull
    {
        int at = from is null ? -1 : placed.ToList().FindIndex(p => EqualityComparer<TNode>.Default.Equals(p.Node, from));
        if (at < 0)
        {
            return placed.OrderBy(p => p.Box.Y).ThenBy(p => p.Box.X).Select(p => p.Node).FirstOrDefault();
        }
        GraphBox start = placed[at].Box;
        List<(TNode Node, GraphBox Box)> ahead = [.. placed.Where(p => !EqualityComparer<TNode>.Default.Equals(p.Node, from) && Beyond(start, p.Box, across, down))];
        if (ahead.Count == 0)
        {
            return default;
        }
        (TNode Node, GraphBox Box) nearest = ahead.MinBy(p => (Gap(start, p.Box, across, down), Aside(start, p.Box, across)));
        return ahead.Where(p => across != 0 ? Overlap(p.Box.X, p.Box.Width, nearest.Box.X, nearest.Box.Width) : Overlap(p.Box.Y, p.Box.Height, nearest.Box.Y, nearest.Box.Height))
            .MinBy(p => Aside(start, p.Box, across)).Node;
    }

    /// <summary>Whether a box starts past the middle of another the way an arrow points, so a taller box beside it is none
    /// that lies below.</summary>
    private static bool Beyond(GraphBox from, GraphBox to, int across, int down) =>
        across > 0 ? to.X > from.MiddleX : across < 0 ? to.X + to.Width < from.MiddleX : down > 0 ? to.Y > from.MiddleY : to.Y + to.Height < from.MiddleY;

    /// <summary>The gap from one box to another the way an arrow points, less than none where they overlap.</summary>
    private static double Gap(GraphBox from, GraphBox to, int across, int down) =>
        across > 0 ? to.X - (from.X + from.Width) : across < 0 ? from.X - (to.X + to.Width) : down > 0 ? to.Y - (from.Y + from.Height) : from.Y - (to.Y + to.Height);

    /// <summary>How far a box's middle stands aside of another's, across the way an arrow points.</summary>
    private static double Aside(GraphBox from, GraphBox to, int across) => Math.Abs(across != 0 ? to.MiddleY - from.MiddleY : to.MiddleX - from.MiddleX);

    private static bool Overlap(double start, double length, double otherStart, double otherLength) => start < otherStart + otherLength && otherStart < start + length;
}
