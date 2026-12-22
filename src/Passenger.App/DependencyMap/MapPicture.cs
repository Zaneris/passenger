using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Passenger.App.Profiling;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;

namespace Passenger.App.DependencyMap;

/// <summary>The dependency map drawn: each closed node a box with its name, each open one a frame around its level under its
/// name, and an arrow for each edge shown from the node that uses to the node used, the chosen node's edges drawn over the
/// rest. It is drawn once for what it shows and then moved and zoomed as a whole (its layer's transform), so panning and
/// zooming draw nothing again; choosing redraws only the layer of the chosen node's marks. The wheel pans, with the command
/// key it zooms about the pointer, and a drag pans; a click chooses a node, a click on its chevron opens or closes it, and a
/// double click goes to its code, as Enter does on the node chosen. A class diagram (<see cref="MapDiagram"/>) is drawn the
/// same way, each type a box at its file's place listing its members by compartment, which a drag, or Alt with an arrow,
/// moves, Alt with an arrow taken ahead of the IDE's keymap. A graph's picture as every graph is (<see cref="GraphPicture{TNode}"/>):
/// Up and Down, and Left and Right where a node neither opens nor closes, choose the nearest node that way, its edges run the
/// one router, and it copies as Mermaid's text.</summary>
public sealed class MapPicture : GraphPicture<MapNode>, IOwnKeys
{
    /// <summary>A closed node's height and its least and most widths.</summary>
    public const double NodeHeight = 28;
    private const double LeastWidth = 72;
    private const double MostWidth = 280;

    /// <summary>How far in from a node's left its name stands, past its chevron's column, as a tree row's.</summary>
    private const double Inset = RowExpander.Column;

    private readonly Drawing drawing;
    private readonly Marks marks;

    private MapGraph? graph;
    private IReadOnlyList<MapEdge> edges = [];
    private IReadOnlyDictionary<MapNode, MapBox> boxes = new Dictionary<MapNode, MapBox>();
    private readonly Dictionary<MapNode, Label> labels = [];

    /// <summary>The language its nodes' names were laid out in, a compartment's name being words.</summary>
    private UiLanguage? namedIn;

    /// <summary>The words a diagram's rows draw beside its names (a member's type, its access, a kind's badge), by their
    /// words and token.</summary>
    private readonly Dictionary<(string Words, string Brush), Label> texts = [];
    private Size content;

    /// <summary>Each edge's way as the boxes stand, laid once for them (<see cref="WayOf"/>).</summary>
    private readonly Dictionary<MapEdge, EdgeWay?> ways = [];

    /// <summary>What the edges reach as laid out, which Fit shows with the boxes.</summary>
    private Rect edgesReach;

    /// <summary>The class diagram shown; none while the map is.</summary>
    private MapDiagram? diagram;

    /// <summary>A diagram's type pressed, which a drag moves, and its box as it was pressed.</summary>
    private (MapNode Type, MapBox Box)? carried;

    /// <summary>A diagram's type held where it was dragged until the diagram is read again from its file.</summary>
    private (MapNode Type, double X, double Y)? moving;

    /// <summary>A diagram's type lifted off the drawing as it is dragged, drawn with its lines by the carrier alone until
    /// the diagram is laid out again, so a move draws that type again and nothing else.</summary>
    private MapNode? lifted;

    private readonly Carrier carrier;

    public MapPicture()
    {
        ShownWords.SetName(this, ToolWindowTitles.DependencyMap);
        drawing = new Drawing(this);
        carrier = new Carrier(this);
        marks = new Marks(this);
        Layer.Children.Add(drawing);
        Layer.Children.Add(carrier);
        Layer.Children.Add(marks);
        Tokens.Follow(this, Restyle);
    }

    /// <summary>Its nodes named again in the language put in force, while it is shown or as it comes back to the window.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UiLanguage.Changed += FollowLanguage;
        FollowLanguage(this, EventArgs.Empty);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UiLanguage.Changed -= FollowLanguage;
        base.OnDetachedFromVisualTree(e);
    }

    private void FollowLanguage(object? sender, EventArgs e)
    {
        if (graph is not null && namedIn != UiLanguage.InForce)
        {
            Lay(graph, edges, broken);
        }
    }

    /// <summary>A node chosen in the picture.</summary>
    public event EventHandler<MapNode>? Chose;

    /// <summary>A node whose chevron was pressed, to open or close.</summary>
    public event EventHandler<MapNode>? Toggled;

    /// <summary>A node double clicked, whose code to go to.</summary>
    public event EventHandler<MapNode>? Opened;

    /// <summary>A class diagram's type moved by hand: its node, and its box's top left in the map's units.</summary>
    public event EventHandler<(MapNode Type, double X, double Y)>? Moved;

    /// <summary>The node chosen, whose edges are drawn over the rest: its marks drawn again.</summary>
    protected override void OnChosen() => marks.InvalidateVisual();

    /// <summary>A node chosen by a click or the keys is told its view, which chooses it.</summary>
    protected override void Choose(MapNode node) => Chose?.Invoke(this, node);

    protected override void Open(MapNode node) => Opened?.Invoke(this, node);

    protected override IEnumerable<(MapNode Node, Rect Box)> Placed => boxes.Select(placed => (placed.Key, new Rect(placed.Value.X, placed.Value.Y, placed.Value.Width, placed.Value.Height)));

    protected override Rect Drawn => new Rect(content).Union(edgesReach);

    protected override Words NameOf(MapNode node) => MapWords.NameOf(node);

    protected override bool Within(MapNode inner, MapNode outer)
    {
        for (MapNode? above = inner.Parent; above is not null; above = above.Parent)
        {
            if (above == outer)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>An open node, or a diagram's type or section, by its title's row, where its name stands.</summary>
    protected override Rect KeyedBy(MapNode node, Rect box) =>
        node.IsOpen || (diagram is not null && node.Children is { Count: > 0 }) ? new Rect(box.X, box.Y, box.Width, Math.Min(box.Height, TitleOf(node))) : box;

    /// <summary>A diagram's types step among types, its sections among sections and its members among members; the
    /// map's nodes among all.</summary>
    protected override bool StepsBetween(MapNode from, MapNode to) => diagram is null || Depth(from) == Depth(to);

    private static int Depth(MapNode node)
    {
        int depth = 0;
        for (MapNode? above = node.Parent; above is not null; above = above.Parent)
        {
            depth++;
        }
        return depth;
    }

    /// <summary>The map as it is drawn, as a Mermaid flowchart: each node shown a node by its name, an open one a subgraph
    /// around those shown in it, and an arrow for each edge shown from what uses to what it uses; a class diagram's types
    /// alone, an arrow from a type to each it uses. None where it shows nothing.</summary>
    public override string? Mermaid()
    {
        if (boxes.Count == 0)
        {
            return null;
        }
        Dictionary<MapNode, string> ids = [];
        System.Text.StringBuilder flowchart = new("flowchart LR\n");
        IEnumerable<MapNode> shown = diagram is null ? boxes.Keys : boxes.Keys.Where(node => node.Parent is null);
        foreach (MapNode root in shown.Where(node => node.Parent is null || !boxes.ContainsKey(node.Parent)))
        {
            Write(root, 1);
        }
        foreach ((string from, string to) in edges.Select(edge => diagram is null ? (edge.From, edge.To) : (MapDiagram.TypeOf(edge.From), MapDiagram.TypeOf(edge.To)))
            .Where(edge => ids.ContainsKey(edge.Item1) && ids.ContainsKey(edge.Item2) && edge.Item1 != edge.Item2)
            .Select(edge => (ids[edge.Item1], ids[edge.Item2])).Distinct())
        {
            flowchart.Append(CultureInfo.InvariantCulture, $"    {from} --> {to}\n");
        }
        return flowchart.ToString();

        void Write(MapNode node, int depth)
        {
            string id = ids[node] = Passenger.App.Mermaid.Id('n', ids.Count);
            string indent = new(' ', depth * 4);
            string label = Passenger.App.Mermaid.Label(MapWords.NameOf(node).Shown);
            MapNode[] inside = diagram is null && node.IsOpen ? [.. boxes.Keys.Where(child => child.Parent == node)] : [];
            if (inside.Length == 0)
            {
                flowchart.Append(CultureInfo.InvariantCulture, $"{indent}{id}[{label}]\n");
                return;
            }
            flowchart.Append(CultureInfo.InvariantCulture, $"{indent}subgraph {id}[{label}]\n");
            foreach (MapNode child in inside)
            {
                Write(child, depth + 1);
            }
            flowchart.Append(CultureInfo.InvariantCulture, $"{indent}end\n");
        }
    }

    /// <summary>Each node shown and its box, in the map's units.</summary>
    public IReadOnlyDictionary<MapNode, MapBox> Boxes => boxes;

    /// <summary>The edges drawn.</summary>
    public IReadOnlyList<MapEdge> Edges => edges;

    /// <summary>The map's size in its own units.</summary>
    public Size Content => content;

    /// <summary>The edges drawn that break the folder's layer rules, in the error's colour.</summary>
    public IReadOnlySet<MapEdge> Broken => broken;

    private IReadOnlySet<MapEdge> broken = new HashSet<MapEdge>();

    /// <summary>Lays the map out again for what it shows and draws it, keeping the zoom and the chosen node where it stood
    /// (else the place shown), however the layout moved it, those of its edges <paramref name="breaking"/> the layer rules
    /// in the error's colour.</summary>
    public void Show(MapGraph shown, IReadOnlyList<MapEdge> drawn, IReadOnlySet<MapEdge>? breaking = null)
    {
        UiThread.Check();
        diagram = null;
        moving = null;
        Lay(shown, drawn, breaking);
    }

    /// <summary>A class diagram laid out and drawn, each type where its file places it.</summary>
    public void ShowDiagram(MapDiagram shown, IReadOnlyList<MapEdge> drawn)
    {
        UiThread.Check();
        diagram = shown;
        moving = null;
        Lay(shown.Graph, drawn, null);
    }

    /// <summary>The class diagram drawn; none while the map is.</summary>
    public MapDiagram? Diagram => diagram;

    private void Lay(MapGraph shown, IReadOnlyList<MapEdge> drawn, IReadOnlySet<MapEdge>? breaking)
    {
        Point? stood = Chosen is { } before && Shown(before) is { } was ? was.TopLeft : null;
        graph = shown;
        edges = drawn;
        broken = breaking ?? new HashSet<MapEdge>();
        Palette palette = Colours();
        if (namedIn != UiLanguage.InForce)
        {
            foreach (Label said in labels.Values)
            {
                said.Forget();
            }
            labels.Clear();
            namedIn = UiLanguage.InForce;
        }
        foreach (MapNode gone in labels.Keys.Where(n => shown[n.Id] != n).ToList())
        {
            labels.Remove(gone);
        }
        (IReadOnlyDictionary<MapNode, MapBox> laid, double width, double height) = diagram is { } laying
            ? ClassDiagramLayout.Of(laying, node => WidthOf(laying, node, palette), moving)
            : MapLayout.Of(shown.Roots, drawn, node => SizeOf(node, palette), NodeHeight);
        boxes = laid;
        lifted = null;
        content = new Size(width, height);
        ways.Clear();
        // Laid together, so routes sharing a line take lanes of their own.
        List<(MapEdge Edge, EdgeWay Way)> laidOut = [];
        foreach (MapEdge edge in edges)
        {
            if (Laid(edge) is { } way)
            {
                laidOut.Add((edge, way));
            }
        }
        // Lanes keep off the standing boxes and an open node's frame, each side of it a line.
        Rect[] standing = [.. boxes.Where(placed => Standing(placed.Key)).Select(placed => RectOf(placed.Value)),
            .. boxes.Where(placed => diagram is null && placed.Key.IsOpen).Select(placed => RectOf(placed.Value))
                .SelectMany(rim => (Rect[])[new(rim.TopLeft, rim.TopRight), new(rim.BottomLeft, rim.BottomRight), new(rim.TopLeft, rim.BottomLeft), new(rim.TopRight, rim.BottomRight)])];
        foreach (((MapEdge edge, _), EdgeWay spread) in laidOut.Zip(GraphEdges.Spread([.. laidOut.Select(laid => laid.Way)], standing)))
        {
            ways[edge] = spread;
        }
        edgesReach = ways.Values.OfType<EdgeWay>().Select(way => way.Bounds).Aggregate(new Rect(content), (all, reach) => all.Union(reach));
        foreach (Control part in (ReadOnlySpan<Control>)[drawing, carrier, marks])
        {
            part.Width = width;
            part.Height = height;
            part.InvalidateVisual();
        }
        if (stood is { } at && Chosen is { } kept && boxes.TryGetValue(kept, out MapBox box))
        {
            View.Offset = new Vector(at.X - (box.X * View.Zoom), at.Y - (box.Y * View.Zoom));
        }
        View.Place();
    }

    /// <summary>A diagram's type dragged to a place: lifted off the drawing at its first move, which draws the rest once
    /// without it, then its boxes moved there and the carrier and the marks drawn again.</summary>
    private void Carry(MapNode type, double x, double y)
    {
        if (lifted != type)
        {
            lifted = type;
            boxes = new Dictionary<MapNode, MapBox>(boxes);
            drawing.InvalidateVisual();
        }
        if (boxes is not Dictionary<MapNode, MapBox> placed || !placed.TryGetValue(type, out MapBox was))
        {
            return;
        }
        foreach (MapNode part in Trees.DepthFirst<MapNode>([type], node => node.Children ?? []))
        {
            if (placed.TryGetValue(part, out MapBox box))
            {
                placed[part] = box with { X = box.X + x - was.X, Y = box.Y + y - was.Y };
            }
        }
        ways.Clear();
        carrier.InvalidateVisual();
        marks.InvalidateVisual();
    }

    /// <summary>Whether a diagram's line reaches the type lifted, from it or one of its members, or to it.</summary>
    private bool Lifted(MapEdge edge) => lifted is { } type && (MapDiagram.TypeOf(edge.From) == type || MapDiagram.TypeOf(edge.To) == type);

    /// <summary>A closed node's size: its name's width past its chevron, between the least and the most.</summary>
    private (double Width, double Height) SizeOf(MapNode node, Palette palette) =>
        (Math.Clamp(LabelOf(node, palette).Width + Inset + Gaps.Normal, LeastWidth, MostWidth), NodeHeight);

    private Label LabelOf(MapNode node, Palette palette)
    {
        if (!labels.TryGetValue(node, out Label? label))
        {
            labels[node] = label = new Label(MapWords.NameOf(node).Shown, node.Kind == MapDiagram.CompartmentKind ? TokenKeys.TextMuted : TokenKeys.Text);
        }
        return label.For(palette);
    }

    /// <summary>The pane given another size keeps the chosen node in view.</summary>
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (Chosen is { } kept)
        {
            Reveal(kept);
        }
    }

    protected override Rect LayerBox => new(content);

    /// <summary>The node at a point of the map: the deepest whose box holds it, a closed node before the frame around it.</summary>
    protected override MapNode? NodeAt(Point on)
    {
        MapNode? found = null;
        foreach ((MapNode node, MapBox box) in boxes)
        {
            if (box.Contains(on.X, on.Y) && (found is null || found.Holds(node)))
            {
                found = node;
            }
        }
        return found;
    }

    /// <summary>The words a node's box draws for its name, as last laid out; none for a node not drawn yet.</summary>
    public string? NameDrawn(MapNode node) => labels.TryGetValue(node, out Label? label) ? label.Said : null;

    /// <summary>Whether a point of the control is on a node's chevron: the column left of its name, on its title's row.</summary>
    private bool OnChevron(MapNode node, Point at) =>
        node.Expands && Shown(node) is { } box && at.X - box.X < Inset * View.Zoom && at.Y - box.Y < TitleOf(node) * View.Zoom;

    /// <summary>How tall a node's title row stands: a diagram's compartment's a row's.</summary>
    private double TitleOf(MapNode node) => diagram is not null && node.Parent is not null ? ClassDiagramLayout.Row : NodeHeight;

    /// <summary>A double click on a node goes to its code, but on its chevron, which a click opens or closes.</summary>
    protected override bool OpensOnDoubleClick(MapNode node, Point at) => !OnChevron(node, at);

    /// <summary>A diagram's type pressed, but at its chevron, is picked up, so a drag moves it.</summary>
    protected override void Pressed(MapNode node, Point at) =>
        carried = diagram is not null && !OnChevron(node, at) && boxes.TryGetValue(MapDiagram.TypeOf(node), out MapBox held) ? (MapDiagram.TypeOf(node), held) : null;

    protected override bool Dragged(MapNode node, Vector moved)
    {
        if (carried is not { } type)
        {
            return false;
        }
        moving = (type.Type, type.Box.X + (moved.X / View.Zoom), type.Box.Y + (moved.Y / View.Zoom));
        Carry(type.Type, moving.Value.X, moving.Value.Y);
        return true;
    }

    /// <summary>A type carried is left where it was dragged; a node clicked is chosen, its chevron opening or closing it.</summary>
    protected override void Released(MapNode node, Point at, bool wasDragged)
    {
        (MapNode Type, MapBox Box)? was = carried;
        carried = null;
        if (wasDragged && was is not null && moving is { } left)
        {
            Moved?.Invoke(this, left);
            return;
        }
        if (wasDragged)
        {
            return;
        }
        if (OnChevron(node, at))
        {
            Toggled?.Invoke(this, node);
        }
        Choose(node);
    }

    /// <summary>Alt with an arrow, which moves a class diagram's chosen type, whatever the keymap gives it elsewhere.</summary>
    bool IOwnKeys.TakesKey(KeyEventArgs e) => e.KeyModifiers == KeyModifiers.Alt && diagram is not null && Chosen is not null && Step(e.Key) is not null;

    /// <summary>The keys a tree row takes, on the node chosen: Right opens it, Left closes it or, closed, chooses the nearest
    /// node beside it in its row of the node it stands in, else that node; the rest as every graph's picture takes them (Enter or F4
    /// goes to its code).</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!e.Handled && ((IOwnKeys)this).TakesKey(e) && boxes.TryGetValue(MapDiagram.TypeOf(Chosen!), out MapBox at) && Step(e.Key) is (double x, double y))
        {
            Moved?.Invoke(this, (MapDiagram.TypeOf(Chosen!), at.X + x, at.Y + y));
            e.Handled = true;
        }
        else if (!e.Handled && e.KeyModifiers == KeyModifiers.None && Chosen is { } node)
        {
            switch (e.Key)
            {
                case Key.Right when node.Expands && !node.IsOpen:
                case Key.Left when node.IsOpen:
                    Toggled?.Invoke(this, node);
                    e.Handled = true;
                    break;
                case Key.Left when node.Parent is { } above:
                    // The nearest node beside it in its row of the node it stands in, else that node.
                    (MapNode Node, GraphBox Box)[] row = [.. Placed.Where(placed => placed.Node == node || placed.Node.Parent == above)
                        .Select(placed => (placed.Node, Keyed: KeyedBy(placed.Node, placed.Box)))
                        .Select(placed => (placed.Node, new GraphBox(placed.Keyed.X, placed.Keyed.Y, placed.Keyed.Width, placed.Keyed.Height)))];
                    GraphBox own = row.First(placed => placed.Node == node).Box;
                    MapNode next = GraphNodes.Toward([.. row.Where(placed => placed.Box.Y < own.Y + own.Height && own.Y < placed.Box.Y + placed.Box.Height)], node, -1, 0) ?? above;
                    Choose(next);
                    Reveal(next);
                    e.Handled = true;
                    break;
            }
        }
        base.OnKeyDown(e);
    }

    /// <summary>What a node's tip says: its name and kind, and what it uses and what uses it, counted; a class diagram's
    /// member's or missing type's as its row's.</summary>
    protected override Words? TipOf(MapNode node)
    {
        if (MapWords.DiagramTip(diagram, node) is { } tip)
        {
            return tip;
        }
        (IReadOnlyList<MapEdge> uses, IReadOnlyList<MapEdge> used) = MapGraph.Crossing(node, edges);
        return MapWords.NodeTip(MapWords.NameOf(node), MapWords.NodeKind(node.Kind), uses.Count, used.Count);
    }

    private void Restyle()
    {
        palette = null;
        foreach (Label label in labels.Values.Concat(texts.Values))
        {
            label.Forget();
        }
        if (graph is not null)
        {
            Lay(graph, edges, broken);
        }
    }

    private Palette? palette;

    private Palette Colours() => palette ??= Palette.From(this);

    /// <summary>What moves and zooms the drawing and its marks together.</summary>

    /// <summary>The theme's brushes and pens the map draws with, and its words' face.</summary>
    private sealed class Palette
    {
        public required IBrush Text { get; init; }
        public required IBrush Muted { get; init; }
        public required IBrush Box { get; init; }
        public required IBrush Frame { get; init; }
        public required Pen Border { get; init; }
        public required Pen Edge { get; init; }
        public required IBrush EdgeHead { get; init; }
        public required Pen BrokenEdge { get; init; }
        public required IBrush BrokenHead { get; init; }
        public required Pen ChosenEdge { get; init; }
        public required Pen ChosenBroken { get; init; }
        public required IBrush ChosenHead { get; init; }
        public required Pen Chosen { get; init; }
        public required double Radius { get; init; }
        public required Typeface Face { get; init; }
        public required Pen Missing { get; init; }
        public required Pen Implemented { get; init; }
        public required Pen ChosenImplemented { get; init; }
        public required Func<string, IBrush> Token { get; init; }

        public static Palette From(Control control)
        {
            IBrush muted = Tokens.Brush(control, TokenKeys.TextMuted);
            IBrush link = Tokens.Brush(control, TokenKeys.Link);
            IBrush error = Tokens.Brush(control, TokenKeys.Error);
            double radius = control.TryFindResource(TokenKeys.ControlRadius, control.ActualThemeVariant, out object? found) && found is CornerRadius corner ? corner.TopLeft : 0;
            return new Palette
            {
                Text = Tokens.Brush(control, TokenKeys.Text),
                Muted = muted,
                Box = Tokens.Brush(control, TokenKeys.Field),
                Frame = Tokens.Brush(control, TokenKeys.Panel),
                Border = new Pen(Tokens.Brush(control, TokenKeys.FieldBorder), 1),
                Edge = new Pen(muted, 1),
                EdgeHead = muted,
                BrokenEdge = new Pen(error, 1.5),
                BrokenHead = error,
                ChosenEdge = new Pen(link, 2),
                ChosenBroken = new Pen(error, 2.5),
                ChosenHead = link,
                Chosen = new Pen(Tokens.Brush(control, TokenKeys.Focus), 2),
                Radius = radius,
                Face = new Typeface(TextElement.GetFontFamily(control)),
                Missing = new Pen(error, 1.5, new DashStyle([4, 3], 0)),
                Implemented = new Pen(muted, 1, new DashStyle([4, 3], 0)),
                ChosenImplemented = new Pen(link, 2, new DashStyle([4, 3], 0)),
                Token = key => Tokens.Brush(control, key),
            };
        }
    }

    /// <summary>Words laid out once for the face they are drawn in, in a token's colour, as wide as they are.</summary>
    private sealed class Label(string words, string brush = TokenKeys.Text)
    {
        private TextLayout? text;
        private Palette? laidFor;

        public string Said => words;

        public double Width => text?.WidthIncludingTrailingWhitespace ?? 0;

        public Label For(Palette palette)
        {
            if (laidFor != palette)
            {
                text?.Dispose();
                text = Labels.Of(words, palette.Face, TypeRamp.Dense, palette.Token(brush), null);
                laidFor = palette;
            }
            return this;
        }

        /// <summary>The name drawn from a point, cut to a room where it is wider.</summary>
        public void Draw(DrawingContext context, Point at, double room)
        {
            if (text is null)
            {
                return;
            }
            using (context.PushClip(new Rect(at.X, at.Y, Math.Max(0, room), text.Height)))
            {
                text.Draw(context, at);
            }
        }

        public double Height => text?.Height ?? 0;

        public void Forget()
        {
            text?.Dispose();
            text = null;
            laidFor = null;
        }
    }

    /// <summary>The nodes and edges, drawn once for what the map shows.</summary>
    private sealed class Drawing(MapPicture map) : Control
    {
        public override void Render(DrawingContext context)
        {
            Palette palette = map.Colours();
            if (map.diagram is { } shown)
            {
                map.DrawDiagram(context, palette, shown);
                return;
            }
            // Frames first, the outer under the inner, then the edges, then the closed nodes over them.
            foreach ((MapNode node, MapBox box) in map.boxes.Where(b => b.Key.IsOpen).OrderBy(b => b.Key.Level))
            {
                Rect frame = new(box.X, box.Y, box.Width, box.Height);
                context.DrawRectangle(palette.Frame, palette.Border, frame, palette.Radius, palette.Radius);
                Title(context, palette, node, box);
            }
            foreach (MapEdge edge in map.edges)
            {
                bool broken = map.broken.Contains(edge);
                map.DrawEdge(context, edge, broken ? palette.BrokenEdge : palette.Edge, broken ? palette.BrokenHead : palette.EdgeHead);
            }
            foreach ((MapNode node, MapBox box) in map.boxes.Where(b => !b.Key.IsOpen))
            {
                context.DrawRectangle(palette.Box, palette.Border, new Rect(box.X, box.Y, box.Width, box.Height), palette.Radius, palette.Radius);
                Title(context, palette, node, box);
            }
        }

        /// <summary>A node's chevron and name along its top.</summary>
        private void Title(DrawingContext context, Palette palette, MapNode node, MapBox box)
        {
            Label label = map.LabelOf(node, palette);
            double y = box.Y + ((NodeHeight - label.Height) / 2);
            label.Draw(context, new Point(box.X + Inset, y), box.Width - Inset - Gaps.Small);
            if (node.Expands)
            {
                Chevron(context, palette, new Point(box.X + (Inset / 2), box.Y + (NodeHeight / 2)), node.IsOpen);
            }
        }
    }

    /// <summary>A diagram's type being dragged and its lines, over the drawing, drawn again at each move.</summary>
    private sealed class Carrier(MapPicture map) : Control
    {
        public override void Render(DrawingContext context)
        {
            if (map.diagram is not { } shown || map.lifted is not { } type || !map.boxes.TryGetValue(type, out MapBox box))
            {
                return;
            }
            Palette palette = map.Colours();
            foreach (MapEdge edge in map.edges.Where(map.Lifted))
            {
                map.DrawLine(context, palette, shown, edge, chosen: false);
            }
            map.DrawType(context, palette, shown, type, box);
        }
    }

    /// <summary>The chosen node's ring and its edges, over the drawing, drawn again as the choice changes.</summary>
    private sealed class Marks(MapPicture map) : Control
    {
        public override void Render(DrawingContext context)
        {
            if (map.Chosen is not { } node || !map.boxes.TryGetValue(node, out MapBox box))
            {
                return;
            }
            Palette palette = map.Colours();
            (IReadOnlyList<MapEdge> leaving, IReadOnlyList<MapEdge> coming) = MapGraph.Crossing(node, map.edges);
            foreach (MapEdge edge in leaving.Concat(coming))
            {
                bool broken = map.broken.Contains(edge);
                if (map.diagram is { } shown)
                {
                    map.DrawLine(context, palette, shown, edge, chosen: true);
                    continue;
                }
                map.DrawEdge(context, edge, broken ? palette.ChosenBroken : palette.ChosenEdge, broken ? palette.BrokenHead : palette.ChosenHead);
            }
            double tall = map.diagram is null ? node.IsOpen ? box.Height : NodeHeight : node.Parent is null ? box.Height : ClassDiagramLayout.Row;
            context.DrawRectangle(null, palette.Chosen, new Rect(box.X - 1, box.Y - 1, box.Width + 2, tall + 2), palette.Radius, palette.Radius);
        }
    }

    /// <summary>An edge of the map along its way, its head at the node used, filled.</summary>
    private void DrawEdge(DrawingContext context, MapEdge edge, Pen pen, IBrush head)
    {
        if (WayOf(edge) is { } way)
        {
            GraphEdges.Draw(context, pen, way);
            GraphEdges.Filled(context, head, way.Before, way.End);
        }
    }

    /// <summary>The way an edge runs as the boxes stand (<see cref="GraphEdges.WayOf"/>), laid once for them: from the side of
    /// what uses facing what it uses (a diagram's member out of its box's side at its row) to that side of what it uses, an
    /// open node's edges meeting its title; past the map's closed nodes or a diagram's types in the way, in a diagram round
    /// the side of two boxes one over the other.</summary>
    public EdgeWay? WayOf(MapEdge edge)
    {
        if (ways.TryGetValue(edge, out EdgeWay? laid))
        {
            return laid;
        }
        return ways[edge] = Laid(edge);
    }

    private EdgeWay? Laid(MapEdge edge)
    {
        MapNode user = diagram is null ? edge.From : MapDiagram.TypeOf(edge.From);
        if (!boxes.TryGetValue(user, out MapBox from) || !boxes.TryGetValue(edge.From, out MapBox row) || !boxes.TryGetValue(edge.To, out MapBox to))
        {
            return null;
        }
        // An open node's edges meet its title, where its name stands; a diagram's box is whole.
        double fromBottom = diagram is null && edge.From.IsOpen ? from.Y + NodeHeight : from.Bottom;
        double toBottom = diagram is null && edge.To.IsOpen ? to.Y + NodeHeight : to.Bottom;
        return GraphEdges.WayOf(new Rect(from.X, from.Y, from.Width, fromBottom - from.Y), new Rect(to.X, to.Y, to.Width, toBottom - to.Y),
            row.Y + (TitleOf(edge.From) / 2), to.Y + (NodeHeight / 2), user != edge.From, diagram is not null,
            boxes.Where(placed => Standing(placed.Key) && placed.Key != user && placed.Key != edge.To).Select(placed => RectOf(placed.Value)),
            diagram is null ? boxes.Where(placed => placed.Key.IsOpen).Select(placed => RectOf(placed.Value)) : null);
    }

    /// <summary>Whether a node's box stands in an edge's way: the map's closed nodes, a diagram's types.</summary>
    private bool Standing(MapNode node) => diagram is null ? !node.IsOpen : node.Parent is null;

    private static Rect RectOf(MapBox box) => new(box.X, box.Y, box.Width, box.Height);

    /// <summary>A node's chevron about a point, pointing down while it is open.</summary>
    private static void Chevron(DrawingContext context, Palette palette, Point middle, bool open)
    {
        StreamGeometry chevron = new();
        using (StreamGeometryContext draw = chevron.Open())
        {
            if (open)
            {
                draw.BeginFigure(middle + new Vector(-4, -2), false);
                draw.LineTo(middle + new Vector(0, 2));
                draw.LineTo(middle + new Vector(4, -2));
            }
            else
            {
                draw.BeginFigure(middle + new Vector(-2, -4), false);
                draw.LineTo(middle + new Vector(2, 0));
                draw.LineTo(middle + new Vector(-2, 4));
            }
            draw.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(palette.Muted, 1.5), chevron);
    }

    /// <summary>How far Alt with an arrow moves a diagram's type: a quarter of an inch, Class Designer's grid.</summary>
    private static (double X, double Y)? Step(Key key) => key switch
    {
        Key.Left => (-ClassDiagramFile.Inch / 4, 0),
        Key.Right => (ClassDiagramFile.Inch / 4, 0),
        Key.Up => (0, -ClassDiagramFile.Inch / 4),
        Key.Down => (0, ClassDiagramFile.Inch / 4),
        _ => null,
    };

    /// <summary>Room left of a diagram row's name for its access and its kind's badge.</summary>
    private const double AccessRoom = 12;
    private const double BadgeRoom = 14;

    /// <summary>The words laid out in a token's colour, once.</summary>
    private Label TextOf(string words, string brush, Palette palette)
    {
        if (!texts.TryGetValue((words, brush), out Label? label))
        {
            texts[(words, brush)] = label = new Label(words, brush);
        }
        return label.For(palette);
    }

    /// <summary>How wide a diagram's type stands where its file says nothing: room for its name and every member's row, from
    /// Class Designer's inch and a half to four inches, on its quarter-inch grid.</summary>
    private double WidthOf(MapDiagram shown, MapNode type, Palette palette) => shown.FoundOf(type) is { } found ? WidthFor(found, palette)
        : Fitted(Inset + BadgeRoom + LabelOf(type, palette).Width + Gaps.Normal);

    /// <summary>How wide a type's box is laid out in a diagram, in the map's units, as <see cref="WidthOf"/> measures it.</summary>
    public double WidthFor(DiagramType type) => WidthFor(type, Colours());

    private double WidthFor(DiagramType type, Palette palette)
    {
        double widest = Inset + BadgeRoom + TextOf(type.Shown, TokenKeys.Text, palette).Width;
        foreach (DiagramMember member in type.Members)
        {
            widest = Math.Max(widest, Inset + AccessRoom + BadgeRoom + TextOf(member.Shown, TokenKeys.Text, palette).Width
                + (member.Type is { } typed ? TextOf(": " + typed, TokenKeys.TextMuted, palette).Width : 0));
        }
        return Fitted(widest + Gaps.Normal);
    }

    private static double Fitted(double width) =>
        Math.Ceiling(Math.Clamp(width, 1.5 * ClassDiagramFile.Inch, 4 * ClassDiagramFile.Inch) / (ClassDiagramFile.Inch / 4)) * (ClassDiagramFile.Inch / 4);

    /// <summary>A class diagram: its lines, then each type's box over them, but the type lifted and its lines, which the
    /// carrier draws.</summary>
    private void DrawDiagram(DrawingContext context, Palette palette, MapDiagram shown)
    {
        foreach (MapEdge edge in edges)
        {
            if (!Lifted(edge))
            {
                DrawLine(context, palette, shown, edge, chosen: false);
            }
        }
        foreach (MapNode type in shown.Graph.Roots)
        {
            if (type != lifted && boxes.TryGetValue(type, out MapBox box))
            {
                DrawType(context, palette, shown, type, box);
            }
        }
    }

    /// <summary>A type's box: its kind's badge and name along its top, a type the code no longer declares edged in the
    /// error's colour, dashed; open, each compartment's row and, open, its members' rows, each with its access as UML
    /// writes it, its kind's badge, its name and its type.</summary>
    private void DrawType(DrawingContext context, Palette palette, MapDiagram shown, MapNode type, MapBox box)
    {
        Rect whole = new(box.X, box.Y, box.Width, box.Height);
        context.DrawRectangle(palette.Box, null, whole, palette.Radius, palette.Radius);
        using (context.PushClip(new RoundedRect(whole, palette.Radius)))
        {
            context.FillRectangle(palette.Frame, new Rect(box.X, box.Y, box.Width, ClassDiagramLayout.Title));
        }
        context.DrawRectangle(null, shown.IsMissing(type) ? palette.Missing : palette.Border, whole, palette.Radius, palette.Radius);
        RowWords(context, palette, type, box.X + Inset, box.Y, ClassDiagramLayout.Title, box.Right);
        if (type.Expands)
        {
            Chevron(context, palette, new Point(box.X + (Inset / 2), box.Y + (ClassDiagramLayout.Title / 2)), type.IsOpen);
        }
        foreach (MapNode compartment in type.IsOpen ? type.Children ?? [] : [])
        {
            if (!boxes.TryGetValue(compartment, out MapBox held))
            {
                continue;
            }
            context.DrawLine(palette.Border, new Point(box.X, held.Y), new Point(box.Right, held.Y));
            Chevron(context, palette, new Point(box.X + (Inset / 2), held.Y + (ClassDiagramLayout.Row / 2)), compartment.IsOpen);
            Label named = LabelOf(compartment, palette);
            named.Draw(context, new Point(box.X + Inset, held.Y + ((ClassDiagramLayout.Row - named.Height) / 2)), box.Width - Inset - Gaps.Small);
            foreach (MapNode member in compartment.IsOpen ? compartment.Children ?? [] : [])
            {
                if (boxes.TryGetValue(member, out MapBox row) && shown.MemberOf(member) is { } listed)
                {
                    Label access = TextOf(AccessSign(listed.Access), TokenKeys.TextMuted, palette);
                    access.Draw(context, new Point(box.X + Inset, row.Y + ((ClassDiagramLayout.Row - access.Height) / 2)), AccessRoom);
                    RowWords(context, palette, member, box.X + Inset + AccessRoom, row.Y, ClassDiagramLayout.Row, box.Right, listed.Type);
                }
            }
        }
    }

    /// <summary>A row's kind's badge, then its name, then, muted, its type, each cut where the box ends.</summary>
    private void RowWords(DrawingContext context, Palette palette, MapNode node, double x, double y, double tall, double right, string? typed = null)
    {
        if (KindBadges.Of(node.Kind) is { } kind)
        {
            (string letter, string brush) = KindBadges.Of(kind);
            Label badge = TextOf(letter, brush, palette);
            badge.Draw(context, new Point(x, y + ((tall - badge.Height) / 2)), BadgeRoom);
        }
        Label name = LabelOf(node, palette);
        double at = x + BadgeRoom;
        name.Draw(context, new Point(at, y + ((tall - name.Height) / 2)), right - at - Gaps.Small);
        if (typed is not null)
        {
            Label type = TextOf(": " + typed, TokenKeys.TextMuted, palette);
            double after = at + name.Width;
            type.Draw(context, new Point(after, y + ((tall - type.Height) / 2)), right - after - Gaps.Small);
        }
    }

    /// <summary>An access as UML writes it: + public, # protected, ~ internal, - private.</summary>
    private static string AccessSign(string access) => access switch
    {
        "public" => "+",
        "protected" => "#",
        "internal" => "~",
        "protected internal" => "#~",
        "private protected" => "-#",
        _ => "-",
    };

    /// <summary>A diagram's line along the map's way: inheritance and implementation ending in a hollow triangle, an
    /// implementation's dashed, an association in an open arrow, doubled for a collection's.</summary>
    private void DrawLine(DrawingContext context, Palette palette, MapDiagram shown, MapEdge edge, bool chosen)
    {
        if (WayOf(edge) is not { } way)
        {
            return;
        }
        bool inherits = edge.Kinds.ContainsKey(DependencyKinds.Inherits);
        bool implements = !inherits && edge.Kinds.ContainsKey(DependencyKinds.Implements);
        Pen pen = chosen ? palette.ChosenEdge : palette.Edge;
        GraphEdges.Draw(context, implements ? chosen ? palette.ChosenImplemented : palette.Implemented : pen, way);
        if (inherits || implements)
        {
            GraphEdges.Hollow(context, palette.Box, pen, way.Before, way.End);
        }
        else
        {
            GraphEdges.Open(context, pen, way.Before, way.End, doubled: shown.Many(edge));
        }
    }

    /// <summary>An edge's kinds in words, the most first ("calls 3, uses 1").</summary>
    public static Words KindsOf(MapEdge edge) => edge.Kinds.Count == 0 ? Words.Verbatim(string.Empty) :
        edge.Kinds.OrderByDescending(k => k.Value).ThenBy(k => DependencyKinds.All.ToList().IndexOf(k.Key)).Select(k => MapWords.KindCounted(MapWords.Kind(k.Key), k.Value))
            .Aggregate(MapWords.KindsListed);
}
