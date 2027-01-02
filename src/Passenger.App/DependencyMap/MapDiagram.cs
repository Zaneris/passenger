using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.DependencyMap;

/// <summary>A class diagram: a view of the map showing the types a .cd chooses, each a box listing its members by kind
/// (compartments, each folded or open, as the file says), joined by the map's lines: inheritance and implementation, and an
/// association for each field or property holding another type shown, a collection's marked. Its text is the whole of its
/// state, the file's where it has one: every change is made to the text (<see cref="ClassDiagramFile"/>) and the diagram
/// read again from it. Pure: the window reads the types from the extension and hands them in.</summary>
public sealed class MapDiagram
{
    /// <summary>The kind of a compartment's node, its name the one a .cd writes.</summary>
    public const string CompartmentKind = "compartment";

    /// <summary>The compartments a type's members are listed in, by kind, as Class Designer names them.</summary>
    public const string Fields = "Fields";
    public const string Properties = "Properties";
    public const string Methods = "Methods";
    public const string Events = "Events";

    private static readonly string[] Compartments = [Fields, Properties, Methods, Events];

    private readonly Dictionary<string, DiagramMember> members = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DiagramShape> shapeOf = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> indexOf = new(StringComparer.Ordinal);
    private readonly HashSet<(string, string)> many = [];

    /// <summary>A diagram of a .cd's text; throws <see cref="System.Xml.XmlException"/> where it is none.</summary>
    public MapDiagram(string? path, string text)
    {
        Path = path;
        File = ClassDiagramFile.Read(text);
        Found = [.. File.Shapes.Select(_ => (DiagramType?)null)];
        Build();
    }

    /// <summary>Its .cd file, as it is named now; none until it is saved.</summary>
    public string? Path { get; internal set; }

    /// <summary>Its text as read.</summary>
    public ClassDiagramFile File { get; }

    public string Text => File.Text;

    /// <summary>What the code declares of each type the file shows, in its order; none where it declares none.</summary>
    public IReadOnlyList<DiagramType?> Found { get; private set; }

    /// <summary>Whether the code has been asked of its types.</summary>
    public bool Read { get; private set; }

    /// <summary>The map's nodes of its types, their compartments and members, and its lines.</summary>
    public MapGraph Graph { get; private set; } = new();

    /// <summary>Its lines, each from the node it starts at to the type it reaches: a type's inheritance or implementation, a
    /// member's association (<see cref="DependencyKinds.FieldType"/>), several held where it holds a collection.</summary>
    public IReadOnlyList<DiagramLine> Lines { get; private set; } = [];

    /// <summary>The types asked of the code: each by its name and the file it names.</summary>
    public IReadOnlyList<DiagramTypeAsked> Asked => [.. File.Shapes.Select(s => new DiagramTypeAsked(s.Name, s.FileName))];

    /// <summary>The types the code no longer declares, by their names as the file writes them, once it has been asked.</summary>
    public IReadOnlyList<string> Missing => Read ? [.. File.Shapes.Where((_, i) => Found[i] is null).Select(s => s.Name)] : [];

    /// <summary>The changes that write the names the code gives now of the types it renamed or moved, and the files they are
    /// in now.</summary>
    public IReadOnlyList<DiagramChange> Followed => [.. File.Shapes.Select((s, i) => (Shape: s, Found: Found[i]))
        .Where(f => f.Found is { } now && (now.Name != f.Shape.Name || (now.File is { } file && f.Shape.FileName is { } was && was != file)))
        .Select(f => new DiagramChange.Rename(f.Shape.Name, f.Found!.Name, f.Found.File))];

    /// <summary>The node id of a type the file shows, by its name there.</summary>
    public static string IdOf(string name) => "d|" + name;

    /// <summary>The file a type added to a diagram of <paramref name="project"/> names, as Class Designer writes it: its
    /// own, from the project's folder, for a type of that project; none (an empty TypeIdentifier) for another project's;
    /// its own for every type of a diagram of no project.</summary>
    public static string? FileNamed(DiagramType type, string? project) =>
        project is null || DependencyIds.Read(type.Id)?.Project is not { } own || PathNames.Same(own, project) ? type.File : null;

    /// <summary>The type a node of the diagram is, or is in: a type's own, a compartment's or a member's.</summary>
    public static MapNode TypeOf(MapNode node)
    {
        MapNode at = node;
        while (at.Parent is { } above)
        {
            at = above;
        }
        return at;
    }

    /// <summary>The shape a type's node shows.</summary>
    public DiagramShape? ShapeOf(MapNode node) => shapeOf.GetValueOrDefault(TypeOf(node).Id);

    /// <summary>What the code declares of the type a node is or is in; none where it no longer does.</summary>
    public DiagramType? FoundOf(MapNode node) => indexOf.TryGetValue(TypeOf(node).Id, out int at) ? Found[at] : null;

    /// <summary>The member a node lists; none for a type's or a compartment's.</summary>
    public DiagramMember? MemberOf(MapNode node) => members.GetValueOrDefault(node.Id);

    /// <summary>Whether a node of a diagram is what a refactoring run on it acts on: a type's or a member's (never a
    /// compartment's), a type's, a member's, a method's (a constructor's, a delegate's), or a field's.</summary>
    public static bool Takes(DiagramTarget target, MapNode node) => target switch
    {
        DiagramTarget.TypeOrMember => node.Kind != CompartmentKind,
        DiagramTarget.Type => node.Parent is null,
        DiagramTarget.Member => node.Parent is not null && node.Kind != CompartmentKind,
        DiagramTarget.Method => node.Kind is "method" or "constructor" or "delegate",
        _ => node.Kind == "field",
    };

    /// <summary>Whether a line stands for a field or property holding several of what it joins.</summary>
    public bool Many(MapEdge edge) => many.Contains((edge.From.Id, edge.To.Id));

    /// <summary>Whether a node is a type the code no longer declares.</summary>
    public bool IsMissing(MapNode node) => node.Parent is null && Read && FoundOf(node) is null;

    /// <summary>The code's answer for each type, in the file's order, the diagram's nodes and lines built again from it.</summary>
    public void Take(IReadOnlyList<DiagramType?> found)
    {
        Found = [.. File.Shapes.Select((_, i) => i < found.Count ? found[i] : null)];
        Read = true;
        Build();
    }

    /// <summary>The compartment a member of a kind is listed in.</summary>
    public static string CompartmentOf(string kind) => kind switch
    {
        "field" or "constant" or "enum member" => Fields,
        "property" => Properties,
        "event" => Events,
        _ => Methods,
    };

    private void Build()
    {
        members.Clear();
        shapeOf.Clear();
        indexOf.Clear();
        many.Clear();
        MapGraph graph = new();
        IReadOnlyList<DiagramShape> shapes = File.Shapes;
        // The types shown, by their names as the code gives them now, so a line reaches one renamed.
        Dictionary<string, (DiagramShape Shape, DiagramType Type)> shown = new(StringComparer.Ordinal);
        for (int i = 0; i < shapes.Count; i++)
        {
            shapeOf[IdOf(shapes[i].Name)] = shapes[i];
            indexOf.TryAdd(IdOf(shapes[i].Name), i);
            if (Found[i] is { } type)
            {
                shown.TryAdd(type.Name, (shapes[i], type));
            }
        }
        List<DependencyNode> types = [];
        List<DependencyEdge> lines = [];
        List<DiagramLine> drawn = [];
        Dictionary<string, List<DependencyEdge>> typeLevels = new(StringComparer.Ordinal);
        Dictionary<string, List<DependencyEdge>> compartmentLevels = new(StringComparer.Ordinal);
        for (int i = 0; i < shapes.Count; i++)
        {
            DiagramShape shape = shapes[i];
            DiagramType? type = Found[i];
            string id = IdOf(shape.Name);
            IReadOnlyList<DiagramMember> listed = type is null ? [] : [.. type.Members.Where(m => !shape.Hidden.Contains(m.Name))];
            types.Add(new DependencyNode(id, type?.Shown ?? Short(shape.Name), type?.Kind ?? shape.Element.ToLowerInvariant(), type?.Path, type?.At, listed.Count > 0));
            List<DependencyEdge> own = typeLevels[id] = [];
            if (type is null)
            {
                continue;
            }
            foreach (string basis in type.Bases)
            {
                if (shown.TryGetValue(basis, out (DiagramShape Shape, DiagramType Type) other) && other.Shape != shape)
                {
                    string kind = other.Type.Kind == "interface" && type.Kind != "interface" ? DependencyKinds.Implements : DependencyKinds.Inherits;
                    DependencyEdge line = new(id, [IdOf(other.Shape.Name)], new Dictionary<string, int> { [kind] = 1 });
                    lines.Add(line);
                    own.Add(line);
                    drawn.Add(new DiagramLine(id, IdOf(other.Shape.Name), kind, Many: false));
                }
            }
            foreach (DiagramMember member in listed)
            {
                members[member.Id] = member;
                string compartment = CompartmentIdOf(shape.Name, CompartmentOf(member.Kind));
                if (member.Holds is not { } held || !shown.TryGetValue(held, out (DiagramShape Shape, DiagramType Type) other) || other.Shape == shape)
                {
                    continue;
                }
                string to = IdOf(other.Shape.Name);
                Dictionary<string, int> kinds = new() { [DependencyKinds.FieldType] = 1 };
                lines.Add(new DependencyEdge(id, [to], kinds));
                own.Add(new DependencyEdge(compartment, [to], kinds));
                if (!compartmentLevels.TryGetValue(compartment, out List<DependencyEdge>? inside))
                {
                    compartmentLevels[compartment] = inside = [];
                }
                inside.Add(new DependencyEdge(member.Id, [to], kinds));
                drawn.Add(new DiagramLine(member.Id, to, DependencyKinds.FieldType, member.Many));
                if (member.Many)
                {
                    many.Add((id, to));
                    many.Add((compartment, to));
                    many.Add((member.Id, to));
                }
            }
        }
        graph.Take(null, new DependenciesFound(types, Joined(lines)));
        for (int i = 0; i < shapes.Count; i++)
        {
            DiagramShape shape = shapes[i];
            if (Found[i] is not { } type || graph[IdOf(shape.Name)] is not { } node)
            {
                continue;
            }
            List<DiagramMember> listed = [.. type.Members.Where(m => !shape.Hidden.Contains(m.Name))];
            List<DependencyNode> held = [.. Compartments.Where(c => listed.Any(m => CompartmentOf(m.Kind) == c))
                .Select(c => new DependencyNode(CompartmentIdOf(shape.Name, c), c, CompartmentKind, type.Path, type.At, Expands: true))];
            graph.Take(node, new DependenciesFound(held, Joined(typeLevels[node.Id])));
            foreach (MapNode compartment in node.Children ?? [])
            {
                graph.Take(compartment, new DependenciesFound([.. listed.Where(m => CompartmentOf(m.Kind) == compartment.Name)
                    .Select(m => new DependencyNode(m.Id, m.Shown, m.Kind, m.Path, m.At, Expands: false))], compartmentLevels.GetValueOrDefault(compartment.Id) ?? []));
                graph.SetOpen(compartment, !shape.Folded.Contains(compartment.Name));
            }
            graph.SetOpen(node, !shape.Collapsed);
        }
        Graph = graph;
        Lines = drawn;
    }

    private static string CompartmentIdOf(string type, string compartment) => $"{IdOf(type)}|{compartment}";

    /// <summary>Lines between the same two nodes made one, their kinds counted together.</summary>
    private static List<DependencyEdge> Joined(IEnumerable<DependencyEdge> lines) => [.. lines.GroupBy(l => (l.From, l.To[^1]))
        .Select(g => new DependencyEdge(g.Key.From, g.First().To, g.SelectMany(l => l.Kinds).GroupBy(k => k.Key).ToDictionary(k => k.Key, k => k.Sum(c => c.Value))))];

    /// <summary>A name without its namespace: the part after the last dot outside its type parameters.</summary>
    public static string Short(string name)
    {
        int depth = 0;
        for (int i = name.Length - 1; i >= 0; i--)
        {
            depth += name[i] switch
            {
                '>' => 1,
                '<' => -1,
                _ => 0,
            };
            if (depth == 0 && name[i] == '.')
            {
                return name[(i + 1)..];
            }
        }
        return name;
    }
}

/// <summary>A class diagram's line: from a type's or member's node to a type's, of a kind of the map's, and whether it
/// stands for a collection.</summary>
public sealed record DiagramLine(string From, string To, string Kind, bool Many);

/// <summary>Where a diagram's nodes stand, in the map's units: each type at its file's place (an inch is
/// <see cref="ClassDiagramFile.Inch"/> units), as wide as the file says, its name along its top and, open, its compartments
/// under it, each a row with its members' rows under it while it is open; a type the file places nowhere laid out with
/// the others placed nowhere under those placed, as the map lays a level. Pure: the picture measures a type's width.</summary>
public static class ClassDiagramLayout
{
    /// <summary>A member's or a compartment's row's height.</summary>
    public const double Row = 22;

    /// <summary>A type's name's row's height.</summary>
    public const double Title = 28;

    /// <summary>The room around the diagram.</summary>
    public const double Margin = MapLayout.Margin;

    /// <summary>Each shown node's box, and the whole diagram's size.</summary>
    /// <param name="diagram">The diagram laid out.</param>
    /// <param name="width">A type's width where its file gives none.</param>
    /// <param name="moved">A type held elsewhere as it is dragged, by its node, where it is now in the map's units.</param>
    public static (IReadOnlyDictionary<MapNode, MapBox> Boxes, double Width, double Height) Of(MapDiagram diagram, Func<MapNode, double> width,
        (MapNode Type, double X, double Y)? moved = null)
    {
        Dictionary<MapNode, MapBox> boxes = [];
        Dictionary<MapNode, (double X, double Y, double Width)> placed = [];
        List<MapNode> unplaced = [];
        foreach (MapNode type in diagram.Graph.Roots)
        {
            DiagramShape? shape = diagram.ShapeOf(type);
            double wide = shape?.Place?.Width is { } inches ? inches * ClassDiagramFile.Inch : width(type);
            if (moved is { } held && held.Type.Id == type.Id)
            {
                placed[type] = (held.X, held.Y, wide);
            }
            else if (shape?.Place is { } place)
            {
                placed[type] = (Margin + (place.X * ClassDiagramFile.Inch), Margin + (place.Y * ClassDiagramFile.Inch), wide);
            }
            else
            {
                unplaced.Add(type);
            }
        }
        double bottom = placed.Count == 0 ? Margin : placed.Max(p => p.Value.Y + HeightOf(p.Key)) + MapLayout.LayerGap;
        if (unplaced.Count > 0)
        {
            // Laid out as the map lays a level, under every type placed.
            IReadOnlyList<MapEdge> lines = diagram.Graph.Shown(_ => true);
            double y = bottom;
            foreach (List<MapNode> layer in MapLayout.Layers(unplaced, null, lines))
            {
                double x = Margin;
                foreach (MapNode type in layer)
                {
                    placed[type] = (x, y, width(type));
                    x += width(type) + MapLayout.Gap;
                }
                y += layer.Max(HeightOf) + MapLayout.LayerGap;
            }
        }
        foreach ((MapNode type, (double x, double y, double wide)) in placed)
        {
            boxes[type] = new MapBox(x, y, wide, HeightOf(type));
            double row = y + Title;
            foreach (MapNode compartment in type.IsOpen ? type.Children ?? [] : [])
            {
                double rows = compartment.IsOpen ? (compartment.Children?.Count ?? 0) * Row : 0;
                boxes[compartment] = new MapBox(x, row, wide, Row + rows);
                row += Row;
                foreach (MapNode member in compartment.IsOpen ? compartment.Children ?? [] : [])
                {
                    boxes[member] = new MapBox(x, row, wide, Row);
                    row += Row;
                }
            }
        }
        double right = boxes.Count == 0 ? 0 : boxes.Values.Max(b => b.Right);
        double lowest = boxes.Count == 0 ? 0 : boxes.Values.Max(b => b.Bottom);
        return (boxes, right + Margin, lowest + Margin);
    }

    /// <summary>A type's box's height: its name, and while it is open each compartment's row and its open members' rows.</summary>
    public static double HeightOf(MapNode type) => Title + (type.IsOpen ? (type.Children ?? []).Sum(c => Row + (c.IsOpen ? (c.Children?.Count ?? 0) * Row : 0)) : 0)
        + (type.IsOpen && type.Children is { Count: > 0 } ? Gaps.Tight : 0);

    /// <summary>Where types added beside the box <paramref name="from"/> stand, in inches: in a row from its left, above it
    /// (types using it, as the map lays what uses above what it uses) or under it, clear of every one of <paramref name="boxes"/>
    /// (the map's units, as each of <paramref name="widths"/> is); with none beside, at the diagram's first place.</summary>
    public static IReadOnlyList<(double X, double Y)> PlacesBeside(IReadOnlyCollection<MapBox> boxes, MapBox? from, IReadOnlyList<double> widths, bool above)
    {
        const double tall = Title + (Row * 6);
        double step = tall + MapLayout.LayerGap;
        // A new diagram's first type stands half an inch in, as Class Designer places it.
        double startX = from?.X ?? Margin + (ClassDiagramFile.Inch / 2);
        double y = from is { } beside ? above ? beside.Y - step : beside.Bottom + MapLayout.LayerGap : Margin + (ClassDiagramFile.Inch / 2);
        for (int tries = 0; tries < 100; tries++)
        {
            List<MapBox> row = [];
            double x = startX;
            foreach (double wide in widths)
            {
                row.Add(new MapBox(x, Math.Max(Margin, y), wide, tall));
                x += wide + MapLayout.Gap;
            }
            if (!row.Any(r => boxes.Any(b => Overlaps(r, b))))
            {
                return [.. row.Select(r => (Inches(r.X - Margin), Inches(r.Y - Margin)))];
            }
            y = above && y - step >= Margin ? y - step : Math.Max(y, Margin) + step;
            above &= y - step >= Margin;
        }
        return [.. widths.Select((_, i) => (Inches(startX - Margin + (i * 2 * ClassDiagramFile.Inch)), Inches(y)))];
    }

    private static bool Overlaps(MapBox a, MapBox b) => a.X < b.Right + MapLayout.Gap && b.X < a.Right + MapLayout.Gap && a.Y < b.Bottom + MapLayout.Gap && b.Y < a.Bottom + MapLayout.Gap;

    /// <summary>The map's units in inches, on Class Designer's quarter-inch grid.</summary>
    public static double Inches(double units) => Math.Round(units / ClassDiagramFile.Inch * 4) / 4;
}

/// <summary>What a refactoring a class diagram runs on its chosen node acts on.</summary>
public enum DiagramTarget
{
    TypeOrMember,
    Type,
    Member,
    Method,
    Field,
}
