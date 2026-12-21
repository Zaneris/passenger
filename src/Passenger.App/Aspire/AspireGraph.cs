using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Aspire;

/// <summary>An edge of the AppHost's graph: a resource that waits for or references another, by their names as the AppHost
/// gives them, and the kind (WaitFor, Reference).</summary>
public sealed record AspireEdge(string From, string To, string Type);

/// <summary>The AppHost as a whole, a graph's picture as every graph is (<see cref="GraphPicture{TNode}"/>: it pans and
/// zooms, its arrows choose a resource, its edges run the one router): its resources as nodes in columns by their waits and
/// references (each right of all it waits for or references), an arrow for each wait and a dashed line for each
/// reference, from the snapshot's relationships alone; each node a button choosing its resource's row, as Enter does on
/// the node chosen. Laid out again only as the resources or their relationships change, fitted whole in view then.</summary>
public sealed class AspireGraph : GraphPicture<string>
{
    private const double NodeWidth = 170;

    /// <summary>A node's height, a button's (Passenger.ControlHeight).</summary>
    private const double NodeHeight = 28;
    private const double ColumnGap = 70;
    private const double RowGap = 14;
    private const double Inset = 16;

    /// <summary>How far a wait's line and a reference's stand from the middle of their nodes, either side.</summary>
    private const double Apart = 3;

    private readonly Action<string> choose;
    private readonly Dictionary<string, Button> nodes = new(StringComparer.Ordinal);
    /// <summary>Each resource shown as the AppHost last told it, which its tip says the state of.</summary>
    private readonly Dictionary<string, AspireResource> told = new(StringComparer.Ordinal);
    private readonly Canvas canvas = new();
    private readonly Lines lines;
    private readonly Ring ring;
    private string? shown;

    /// <summary>Each edge's way as the nodes stand, laid with them.</summary>
    private IReadOnlyList<(AspireEdge Edge, EdgeWay Way)> ways = [];

    public AspireGraph(Action<string> choose)
    {
        this.choose = choose;
        lines = new Lines(this);
        ring = new Ring(this);
        View.Offset = new Vector(Gaps.Wide, Gaps.Wide);
        Layer.Children.Add(canvas);
    }

    protected override IEnumerable<(string Node, Rect Box)> Placed =>
        nodes.Select(node => (node.Key, new Rect(Canvas.GetLeft(node.Value), Canvas.GetTop(node.Value), NodeWidth, NodeHeight)));

    /// <summary>The nodes and what their edges reach, which Fit shows whole.</summary>
    protected override Rect Drawn => ways.Aggregate(new Rect(0, 0, canvas.Width is double width && double.IsFinite(width) ? width : 0,
        canvas.Height is double height && double.IsFinite(height) ? height : 0), (all, laid) => all.Union(laid.Way.Bounds));

    protected override Words NameOf(string node) => Words.Verbatim(drawn.FirstOrDefault(r => r.Name == node).Shown ?? node);

    /// <summary>A resource's name and its state as it stands now, which the layout's key leaves out, else that its state is
    /// unknown, then what a click does.</summary>
    protected override Words? TipOf(string node) => told.TryGetValue(node, out AspireResource? resource)
        ? resource.State is { Length: > 0 } state ? AspireWords.GraphNodeTip(resource.DisplayName, AspireStates.Said(state)) : AspireWords.GraphNodeTipUnknown(resource.DisplayName)
        : null;

    /// <summary>The graph opens fitted, but its nodes' words no smaller than the window's at its least display scale
    /// (<see cref="Settings.Declared.LeastDisplayScale"/>, the smallest the person may make them), its first node in view.</summary>
    protected override double FitsNoSmallerThan => Settings.Declared.LeastDisplayScale;

    /// <summary>The node chosen is ringed on the layer, so the picture's own bounds clip it; the picture keeps the keys, its
    /// Enter choosing the node's row as a click on it does.</summary>
    protected override void OnChosen() => ring.InvalidateVisual();

    protected override void Open(string node) => choose(node);

    /// <summary>Its edges as laid out, each between two resources it shows.</summary>
    public IReadOnlyList<AspireEdge> Edges { get; private set; } = [];

    /// <summary>Its nodes' buttons, by their resources' names.</summary>
    public IReadOnlyDictionary<string, Button> Nodes => nodes;

    /// <summary>The resources it shows, by their names and the names they show, in the AppHost's order.</summary>
    private IReadOnlyList<(string Name, string Shown)> drawn = [];

    /// <summary>The graph as it is drawn, as a Mermaid flowchart to put in a document (<see cref="Passenger.App.Mermaid"/>):
    /// each resource a node by the name it shows, those it waits for or references to its left, a solid arrow for each wait
    /// and a dashed line for each reference; none where it shows no resource.</summary>
    public override string? Mermaid()
    {
        if (drawn.Count == 0)
        {
            return null;
        }
        Dictionary<string, string> ids = new(StringComparer.Ordinal);
        System.Text.StringBuilder flowchart = new("flowchart RL\n");
        foreach ((string name, string shown) in drawn)
        {
            ids[name] = Passenger.App.Mermaid.Id('r', ids.Count);
            flowchart.Append(CultureInfo.InvariantCulture, $"    {ids[name]}[{Passenger.App.Mermaid.Label(shown)}]\n");
        }
        foreach (AspireEdge edge in Edges)
        {
            flowchart.Append(CultureInfo.InvariantCulture, $"    {ids[edge.From]} {(edge.Type == "WaitFor" ? "-->" : "-.-")} {ids[edge.To]}\n");
        }
        return flowchart.ToString();
    }

    /// <summary>Lays the resources out, unless their names and relationships are those shown already, keeping what each is
    /// now for its tip.</summary>
    public void Show(IReadOnlyList<AspireResource> resources)
    {
        UiThread.Check();
        AspireResource[] listed = [.. resources.Where(r => !r.IsHidden)];
        told.Clear();
        foreach (AspireResource resource in listed)
        {
            told[resource.Name] = resource;
        }
        List<AspireEdge> edges = [];
        foreach (AspireResource resource in listed)
        {
            foreach ((string name, string type) in AspireDetailsPane.Relations(resource))
            {
                if (type is "WaitFor" or "Reference" && listed.FirstOrDefault(r => r.IsNamed(name) && r.Name != resource.Name) is { } other)
                {
                    edges.Add(new AspireEdge(resource.Name, other.Name, type));
                }
            }
        }
        edges = [.. edges.Distinct()];
        string key = string.Join('\n', listed.Select(r => $"{r.Name}\t{r.DisplayName}")) + "\n\n" + string.Join('\n', edges.Select(e => $"{e.From}\t{e.To}\t{e.Type}"));
        if (key == shown)
        {
            return;
        }
        shown = key;
        Edges = edges;
        drawn = [.. listed.Select(r => (r.Name, r.DisplayName))];
        Lay(listed, edges);
    }

    /// <summary>Each resource's column, one past the deepest of those it waits for or references (a loop stopping where it
    /// comes round), its row its place in the column in the AppHost's order.</summary>
    private void Lay(AspireResource[] listed, List<AspireEdge> edges)
    {
        canvas.Children.Clear();
        nodes.Clear();
        canvas.Children.Add(lines);
        Dictionary<string, int> columns = new(StringComparer.Ordinal);
        foreach (AspireResource resource in listed)
        {
            Column(resource.Name, []);
        }
        Dictionary<int, int> rows = [];
        foreach (AspireResource resource in listed)
        {
            int column = columns[resource.Name];
            int row = rows.GetValueOrDefault(column);
            rows[column] = row + 1;
            // The picture takes the keys for its nodes, so a node draws no focus of its own outside the picture.
            Button node = new() { Content = resource.DisplayName, Width = NodeWidth, Height = NodeHeight, Name = "aspireGraphNode", Focusable = false };
            AutomationProperties.SetName(node, resource.DisplayName);
            string name = resource.Name;
            node.Click += (_, _) =>
            {
                Focus();
                Chosen = name;
                choose(name);
            };
            Canvas.SetLeft(node, Inset + (column * (NodeWidth + ColumnGap)));
            Canvas.SetTop(node, Inset + (row * (NodeHeight + RowGap)));
            canvas.Children.Add(node);
            nodes[resource.Name] = node;
        }
        canvas.Children.Add(ring);
        canvas.Width = (Inset * 2) + (rows.Count == 0 ? 0 : ((rows.Keys.Max() + 1) * (NodeWidth + ColumnGap)) - ColumnGap);
        canvas.Height = (Inset * 2) + (rows.Count == 0 ? 0 : (rows.Values.Max() * (NodeHeight + RowGap)) - RowGap);
        lines.Width = ring.Width = canvas.Width;
        lines.Height = ring.Height = canvas.Height;
        ways = Ways(edges);
        lines.InvalidateVisual();
        InvalidateMeasure();
        FitWhenArranged();

        int Column(string name, HashSet<string> under)
        {
            if (columns.TryGetValue(name, out int known))
            {
                return known;
            }
            if (!under.Add(name))
            {
                return 0;
            }
            int deepest = edges.Where(e => e.From == name).Select(e => Column(e.To, under) + 1).DefaultIfEmpty(0).Max();
            under.Remove(name);
            columns[name] = deepest;
            return deepest;
        }
    }

    /// <summary>Each edge's way (<see cref="GraphEdges.WayOf"/>): from a resource's side to the side of the one it waits for
    /// or references, past the nodes in its way, a wait's a little above and a reference's below (<see cref="GraphEdges.Beside"/>),
    /// so a resource that both waits for and references another shows both.</summary>
    private IReadOnlyList<(AspireEdge Edge, EdgeWay Way)> Ways(IReadOnlyList<AspireEdge> edges)
    {
        Dictionary<string, Rect> boxes = Placed.ToDictionary(placed => placed.Node, placed => placed.Box, StringComparer.Ordinal);
        List<AspireEdge> drawn = [];
        List<EdgeWay> laid = [];
        foreach (AspireEdge edge in edges)
        {
            if (boxes.TryGetValue(edge.From, out Rect from) && boxes.TryGetValue(edge.To, out Rect to))
            {
                drawn.Add(edge);
                laid.Add(GraphEdges.WayOf(from, to, from.Center.Y, to.Center.Y, fromRow: true, roundSides: false,
                    boxes.Where(box => box.Key != edge.From && box.Key != edge.To).Select(box => box.Value)));
            }
        }
        return [.. drawn.Zip(GraphEdges.Spread(laid, [.. boxes.Values]), (edge, way) => (edge, GraphEdges.Beside(way, edge.Type == "WaitFor" ? -Apart : Apart)))];
    }

    /// <summary>The chosen node's ring over the nodes, as the map rings its own, in the theme's focus colour.</summary>
    private sealed class Ring : Control
    {
        private readonly AspireGraph graph;

        public Ring(AspireGraph graph)
        {
            this.graph = graph;
            IsHitTestVisible = false;
            Tokens.Follow(this, InvalidateVisual);
        }

        public override void Render(DrawingContext context)
        {
            if (graph.Chosen is { } name && graph.Placed.FirstOrDefault(placed => placed.Node == name) is { Node: not null } chosen)
            {
                double radius = this.TryFindResource(TokenKeys.ControlRadius, ActualThemeVariant, out object? found) && found is CornerRadius corner ? corner.TopLeft : 0;
                context.DrawRectangle(null, new Pen(Tokens.Brush(this, TokenKeys.Focus), 2), chosen.Box.Inflate(1), radius, radius);
            }
        }
    }

    /// <summary>The edges under the nodes along their ways: an arrow for a wait and a dashed line for a reference, in the
    /// theme's link and muted colours.</summary>
    private sealed class Lines : Control
    {
        private readonly AspireGraph graph;

        public Lines(AspireGraph graph)
        {
            this.graph = graph;
            Tokens.Follow(this, InvalidateVisual);
        }

        public override void Render(DrawingContext context)
        {
            IBrush? waits = Tokens.Find(this, TokenKeys.Link);
            IBrush? references = Tokens.Find(this, TokenKeys.TextMuted);
            foreach ((AspireEdge edge, EdgeWay way) in graph.ways)
            {
                bool wait = edge.Type == "WaitFor";
                Pen pen = new(wait ? waits : references, 1.5, wait ? null : new DashStyle([4, 3], 0));
                GraphEdges.Draw(context, pen, way);
                if (wait)
                {
                    GraphEdges.Open(context, pen, way.Before, way.End);
                }
            }
        }
    }
}
