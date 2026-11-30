namespace Passenger.App.Database;

/// <summary>A table's box in a schema's diagram: where it stands and how big it is, its title row then a row a column.</summary>
public sealed record DiagramBox(TableShape Table, double X, double Y, double Width, double Height)
{
    public bool Contains(double x, double y) => x >= X && x <= X + Width && y >= Y && y <= Y + Height;
}

/// <summary>A foreign key's line in a schema's diagram, from the referring column's row to the referred one's, as points.</summary>
public sealed record DiagramLine(string From, string To, IReadOnlyList<(double X, double Y)> Points);

/// <summary>A schema's tables laid out as a diagram: each in a column by how far its foreign keys reach (a table referring
/// to none first, then each table right of every table it refers to, a cycle broken where it closes), stacked in name order
/// within its column, unless the person moved it, where it stands where they left it; and each foreign key a line from the
/// side of the referring column's row facing the referred table, across a gap, to the referred column's row: below the
/// boxes standing between them, and one between boxes side by side looping round their right. Lines running through one
/// gap each take a lane of their own in it, so their ends stay apart.</summary>
public static class DiagramLayout
{
    public const double RowHeight = 24;

    /// <summary>A box's edge, a framed border's, above its title row and below its last.</summary>
    public const double Edge = 1;

    public const double Across = 56;
    public const double Down = 24;

    /// <summary>The room between two lanes running through one gap.</summary>
    public const double Lane = 6;

    /// <summary>A schema's diagram as Mermaid's entity-relationship diagram (<see cref="Mermaid"/>): each table an entity
    /// shown by its name, its columns with their types, the primary key's marked PK and a foreign key's FK, one not null
    /// said so, a name or type Mermaid cannot read as written said in its comment as written; and each foreign key a line
    /// from the table it refers to, exactly one (or none, where its columns take null) to any, named by the key.</summary>
    public static string MermaidOf(SchemaShape schema)
    {
        System.Text.StringBuilder text = new("erDiagram\n");
        Dictionary<string, string> ids = new(StringComparer.Ordinal);
        foreach (TableShape table in schema.Tables)
        {
            string id = ids[table.Name] = Mermaid.Id('e', ids.Count);
            text.Append($"    {id}[{Mermaid.Label(table.Name)}]");
            if (table.Columns.Count == 0)
            {
                text.Append('\n');
                continue;
            }
            text.Append(" {\n");
            HashSet<string> referring = [.. table.ForeignKeys.SelectMany(k => k.Columns)];
            foreach (ColumnShape column in table.Columns)
            {
                bool primary = table.PrimaryKey.Contains(column.Name);
                string keys = string.Join(", ", new[] { primary ? "PK" : null, referring.Contains(column.Name) ? "FK" : null }.OfType<string>());
                (string type, string name) = (Mermaid.Word(column.Type), Mermaid.Word(column.Name));
                string said = string.Join(", ", new[] { name != column.Name ? column.Name : null, type != column.Type ? column.Type : null,
                    !column.Nullable && !primary ? "not null" : null }.OfType<string>());
                text.Append($"        {type} {name}{(keys.Length > 0 ? " " + keys : string.Empty)}{(said.Length > 0 ? " " + Mermaid.Label(said) : string.Empty)}\n");
            }
            text.Append("    }\n");
        }
        foreach (TableShape table in schema.Tables)
        {
            foreach (ForeignKeyShape key in table.ForeignKeys.Where(k => k.ToSchema.Length == 0 || k.ToSchema == schema.Schema))
            {
                if (ids.TryGetValue(key.Table, out string? to))
                {
                    bool optional = key.Columns.Any(c => table.Columns.FirstOrDefault(column => column.Name == c) is not { Nullable: false });
                    text.Append($"    {to} {(optional ? "|o" : "||")}--o{{ {ids[table.Name]} : {Mermaid.Label(key.Name)}\n");
                }
            }
        }
        return text.ToString();
    }

    /// <summary>The box an arrow key goes to from <paramref name="from"/>: of those whose middles stand that way
    /// (<paramref name="across"/> and <paramref name="down"/> each -1, 0 or 1), the nearest, a step aside weighing twice a
    /// step ahead; with none chosen, the first in reading order. Null where none stands that way.</summary>
    public static DiagramBox? Toward(IReadOnlyList<DiagramBox> boxes, DiagramBox? from, int across, int down)
    {
        if (from is null)
        {
            return boxes.OrderBy(b => b.Y).ThenBy(b => b.X).FirstOrDefault();
        }
        (double x, double y) = Middle(from);
        DiagramBox? best = null;
        double nearest = double.MaxValue;
        foreach (DiagramBox box in boxes)
        {
            (double bx, double by) = Middle(box);
            double ahead = (bx - x) * across + (by - y) * down;
            double aside = Math.Abs(across != 0 ? by - y : bx - x);
            if (box == from || ahead <= 0 || ahead + 2 * aside >= nearest)
            {
                continue;
            }
            best = box;
            nearest = ahead + 2 * aside;
        }
        return best;

        static (double X, double Y) Middle(DiagramBox box) => (box.X + box.Width / 2, box.Y + box.Height / 2);
    }

    public static (IReadOnlyList<DiagramBox> Boxes, IReadOnlyList<DiagramLine> Lines) Place(SchemaShape schema, Func<TableShape, double> width,
        IReadOnlyDictionary<string, (double X, double Y)>? moved = null)
    {
        Dictionary<string, TableShape> tables = schema.Tables.ToDictionary(t => t.Name, StringComparer.Ordinal);
        Dictionary<string, int> levels = new(StringComparer.Ordinal);
        foreach (TableShape table in schema.Tables)
        {
            Level(table.Name, []);
        }
        List<DiagramBox> boxes = [];
        double x = 0;
        foreach (IGrouping<int, TableShape> column in schema.Tables.GroupBy(t => levels[t.Name]).OrderBy(g => g.Key))
        {
            double widest = column.Max(width);
            double y = 0;
            foreach (TableShape table in column.OrderBy(t => t.Name, StringComparer.Ordinal))
            {
                double height = (table.Columns.Count + 1) * RowHeight + 2 * Edge;
                (double X, double Y) at = moved is not null && moved.TryGetValue(table.Name, out (double X, double Y) left) ? left : (x, y);
                boxes.Add(new DiagramBox(table, at.X, at.Y, widest, height));
                y += height + Down;
            }
            x += widest + Across;
        }
        Dictionary<string, DiagramBox> placed = boxes.ToDictionary(b => b.Table.Name, StringComparer.Ordinal);
        List<List<(double X, double Y)>> routes = [];
        List<DiagramLine> lines = [];
        int lanes = 0;
        foreach (DiagramBox from in boxes)
        {
            foreach (ForeignKeyShape key in from.Table.ForeignKeys)
            {
                if (key.ToSchema.Length > 0 || !placed.TryGetValue(key.Table, out DiagramBox? to))
                {
                    continue;
                }
                double y1 = RowOf(from, key.Columns.FirstOrDefault());
                double y2 = RowOf(to, key.To.FirstOrDefault());
                bool left = to.X + to.Width < from.X;
                bool right = from.X + from.Width < to.X;
                List<(double X, double Y)> points;
                if (left || right)
                {
                    // The near sides facing each other, and the gaps just beside them.
                    double start = left ? from.X : from.X + from.Width;
                    double end = left ? to.X + to.Width : to.X;
                    double nearFrom = left ? from.X - Across / 2 : from.X + from.Width + Across / 2;
                    double nearTo = left ? to.X + to.Width + Across / 2 : to.X - Across / 2;
                    double low = Math.Min(nearFrom, nearTo);
                    double high = Math.Max(nearFrom, nearTo);
                    List<DiagramBox> between = [.. boxes.Where(b => b != from && b != to && b.X + b.Width > low && b.X < high)];
                    if (between.Count > 0)
                    {
                        double below = between.Max(b => b.Y + b.Height) + Down / 2 + lanes++ * Lane;
                        points = [(start, y1), (nearFrom, y1), (nearFrom, below), (nearTo, below), (nearTo, y2), (end, y2)];
                    }
                    else
                    {
                        points = [(start, y1), (nearTo, y1), (nearTo, y2), (end, y2)];
                    }
                }
                else
                {
                    double round = Math.Max(from.X + from.Width, to.X + to.Width) + Across / 3;
                    points = [(from.X + from.Width, y1), (round, y1), (round, y2), (to.X + to.Width, y2)];
                }
                routes.Add(points);
                lines.Add(new DiagramLine(from.Table.Name, to.Table.Name, points));
            }
        }
        Spread(routes);
        return (boxes, lines);

        int Level(string name, HashSet<string> visiting)
        {
            if (levels.TryGetValue(name, out int known))
            {
                return known;
            }
            if (!tables.TryGetValue(name, out TableShape? table) || !visiting.Add(name))
            {
                return -1;
            }
            int level = table.ForeignKeys.Where(k => k.Table != name && k.ToSchema.Length == 0).Select(k => Level(k.Table, visiting)).DefaultIfEmpty(-1).Max() + 1;
            visiting.Remove(name);
            levels[name] = level;
            return level;
        }
    }

    /// <summary>Each run down a gap (a route's vertical segment) moved into a lane of its own among the runs through the same
    /// gap, spread about its middle, so lines sharing a gap stay apart to their ends.</summary>
    private static void Spread(List<List<(double X, double Y)>> routes)
    {
        List<(List<(double X, double Y)> Route, int At)> runs = [];
        foreach (List<(double X, double Y)> route in routes)
        {
            for (int i = 1; i + 1 < route.Count; i++)
            {
                if (route[i].X == route[i + 1].X)
                {
                    runs.Add((route, i));
                }
            }
        }
        foreach (IGrouping<double, (List<(double X, double Y)> Route, int At)> gap in runs.GroupBy(r => Math.Round(r.Route[r.At].X)))
        {
            int count = gap.Count();
            int index = 0;
            foreach ((List<(double X, double Y)> route, int at) in gap)
            {
                double shift = (index++ - (count - 1) / 2.0) * Lane;
                route[at] = (route[at].X + shift, route[at].Y);
                route[at + 1] = (route[at + 1].X + shift, route[at + 1].Y);
            }
        }
    }

    /// <summary>The middle of a column's row in a box, the title's where it has no such column.</summary>
    private static double RowOf(DiagramBox box, string? column)
    {
        int at = column is null ? -1 : box.Table.Columns.ToList().FindIndex(c => c.Name == column);
        return box.Y + Edge + (at + 1) * RowHeight + RowHeight / 2;
    }
}
