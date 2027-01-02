using Passenger.App.Database;
using Passenger.App.DependencyMap;
using Passenger.Core;
using Passenger.Roslyn.Extension;

namespace Passenger.App.Showing;

/// <summary>A graph drawn whole as its own view draws it: a class diagram's types with their members, a solution's projects
/// and what each uses, a schema's tables with their columns; each node with its place and where it is declared, and what
/// goes from one to another in words.</summary>
internal static class ShownGraph
{
    /// <param name="lineOf">The line, from 1, of a place the server gave in a file.</param>
    [VerbatimWords(ShownViews.AgentsWords)]
    public static ShownPicture OfClasses(MapDiagram diagram, ShownAs how, Func<string, Place, int> lineOf)
    {
        MapPicture picture = new();
        IReadOnlyList<MapEdge> edges = diagram.Graph.Shown(_ => true);
        return Drawn(picture, diagram.Path!, how, () => picture.ShowDiagram(diagram, edges), box =>
        {
            List<ShownPart> parts = [];
            foreach (MapNode type in diagram.Graph.Roots)
            {
                int holder = parts.Count;
                Add(parts, type, null, null, box, lineOf);
                foreach (MapNode member in (type.Children ?? []).SelectMany(c => c.Children ?? []))
                {
                    DiagramMember? listed = diagram.MemberOf(member);
                    Add(parts, member, listed?.Type is { } typed ? $"{listed.Access} {typed}" : listed?.Access, holder, box, lineOf);
                }
            }
            return parts;
        }) with
        {
            Lines = [.. diagram.Lines.Select(l => $"{NameOf(l.From)} -> {NameOf(l.To)}: {(l.Many ? "holds many" : l.Kind == DependencyKinds.FieldType ? "holds" : l.Kind)}")],
            Mistakes = [.. diagram.Missing.Select(name => $"No type {name} is in the solution's code, so its box is empty")],
        };

        string NameOf(string id) => diagram.Graph[id] is not { } node ? id : node.Parent is null ? node.Name : $"{MapDiagram.TypeOf(node).Name}.{node.Name}";
    }

    /// <summary>A solution's projects as the dependency map first shows them.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    public static ShownPicture OfProjects(string solution, DependenciesFound found, ShownAs how, Func<string, Place, int> lineOf)
    {
        MapGraph graph = new();
        graph.Take(null, found);
        IReadOnlyList<MapEdge> edges = graph.Shown(_ => true);
        MapPicture picture = new();
        return Drawn(picture, solution, how, () => picture.Show(graph, edges, edges.Where(e => e.Broken).ToHashSet()), box =>
        {
            List<ShownPart> parts = [];
            foreach (MapNode project in graph.Roots)
            {
                Add(parts, project, null, null, box, lineOf);
            }
            return parts;
        }) with
        {
            Lines = [.. edges.Select(e => $"{e.From.Name} -> {e.To.Name}{(e.Broken ? ", which passenger-layers.json forbids" : string.Empty)}")],
            Notes = found.Nodes.Count == 0 ? ["The solution holds no C# project"] : [],
        };
    }

    /// <summary>A schema's tables, each column at its row, the boxes where the person left them.</summary>
    [VerbatimWords(ShownViews.AgentsWords)]
    public static ShownPicture OfSchema(string named, SchemaShape schema, IReadOnlyDictionary<string, (double X, double Y)> places, ShownAs how)
    {
        DiagramCanvas picture = new(schema, places);
        return Drawn(picture, named, how, () => { }, box =>
        {
            List<ShownPart> parts = [];
            foreach (TableShape table in schema.Tables)
            {
                if (box(table.Name) is not { } at)
                {
                    continue;
                }
                int holder = parts.Count;
                parts.Add(new ShownPart("Table", at) { Name = table.Name, Look = new ElementLook { Used = true } });
                double row = at.Y + DiagramLayout.Edge + DiagramLayout.RowHeight;
                foreach (ColumnShape column in table.Columns)
                {
                    string kind = $"{column.Type}{(table.PrimaryKey.Contains(column.Name) ? ", primary key" : column.Nullable ? string.Empty : ", not null")}";
                    parts.Add(new ShownPart("Column", new LookBox(at.X, row, at.Width, DiagramLayout.RowHeight)) { Name = column.Name, Text = kind, Holder = holder });
                    row += DiagramLayout.RowHeight;
                }
            }
            return parts;
        }) with
        {
            Lines = [.. schema.Tables.SelectMany(t => t.ForeignKeys.Select(k =>
                $"{t.Name}({string.Join(", ", k.Columns)}) -> {(k.ToSchema.Length > 0 && k.ToSchema != schema.Schema ? k.ToSchema + "." : string.Empty)}{k.Table}({string.Join(", ", k.To)})"))],
            Notes = schema.Tables.Count == 0 ? ["The schema holds no table"] : [],
        };
    }

    /// <summary>A graph's picture filled, laid out as large as it is and drawn, and its parts told by where its nodes stand.</summary>
    private static ShownPicture Drawn<TNode>(GraphPicture<TNode> picture, string file, ShownAs how, Action fill, Func<Func<TNode, LookBox?>, IReadOnlyList<ShownPart>> parts)
        where TNode : notnull
    {
        using UnseenRoot seen = new(picture, how);
        // Filled once it is in the root, so its names are measured in the look it is drawn in.
        fill();
        seen.Lay(picture.Whole);
        // A schema's boxes are placed by their measure, so its whole is known only now.
        seen.Lay(picture.Whole);
        picture.Fit();
        return new ShownPicture(file)
        {
            Pixels = seen.Draw(),
            Width = seen.Size.Width,
            Height = seen.Size.Height,
            Parts = parts(node => picture.Shown(node) is { } box ? new LookBox(box.X, box.Y, box.Width, box.Height) : null),
        };
    }

    /// <summary>A node as a part, where it is drawn: one of a box folded is not.</summary>
    private static void Add(List<ShownPart> parts, MapNode node, string? says, int? holder, Func<MapNode, LookBox?> box, Func<string, Place, int> lineOf)
    {
        if (box(node) is { } at)
        {
            parts.Add(new ShownPart(node.Kind, at)
            {
                Name = node.Name,
                Text = says,
                Holder = holder,
                File = node.Given.Path,
                Line = node.Given is { Path: { } path, At: { } place } ? lineOf(path, place) : null,
                Look = new ElementLook { Used = holder is null ? true : null },
            });
        }
    }
}
