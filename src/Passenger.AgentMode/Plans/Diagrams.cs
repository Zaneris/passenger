using System.Text.RegularExpressions;

namespace Passenger.AgentMode.Plans;

/// <summary>A table of an ER diagram: its name and its fields, each as written ("decimal Price PK").</summary>
public sealed record Entity(string Name, IReadOnlyList<string> Fields);

/// <summary>A relation between two tables: each side's name and how many of it ("1", "0..1", "many", "1..many"), and
/// what the relation is called.</summary>
public sealed record Relation(string Left, string LeftHowMany, string Right, string RightHowMany, string Label);

/// <summary>A node of a flowchart: its id and its words.</summary>
public sealed record FlowNode(string Id, string Words);

/// <summary>An arrow of a flowchart: from a node to another, with its words where it has some.</summary>
public sealed record FlowEdge(string From, string To, string? Words);

/// <summary>A diagram a plan draws: an ER diagram's tables and relations, or a flowchart's nodes and arrows, and whether
/// the flowchart runs across (left to right) rather than down.</summary>
public sealed record Diagram(IReadOnlyList<Entity> Entities, IReadOnlyList<Relation> Relations, IReadOnlyList<FlowNode> Nodes, IReadOnlyList<FlowEdge> Edges, bool Across)
{
    public bool IsEr => Entities.Count > 0 || Relations.Count > 0;
}

/// <summary>Mermaid's two diagrams plans use most, read from a fenced block's text so Passenger draws them itself in the
/// theme's colours: erDiagram (tables, their fields, relations with their cardinality) and flowchart or graph (nodes and
/// arrows). Any other kind, or text that is neither, reads as null and stays code. Read through regular expressions on
/// <see cref="RegexOptions.NonBacktracking"/>, as the text is an agent's.</summary>
public static class Diagrams
{
    private static readonly Regex RelationLine = new(@"^\s*([\w-]+)\s*([|}o][|o])(--|\.\.)([|o][|{o])\s*([\w-]+)\s*:\s*""?([^""]*)""?\s*$", RegexOptions.NonBacktracking);
    private static readonly Regex EntityOpen = new(@"^\s*([\w-]+)\s*\{\s*$", RegexOptions.NonBacktracking);
    private static readonly Regex NodeText = new(@"^([\w-]+)\s*(?:\[\(?([^\]\)]*)\)?\]|\(\(?([^\)]*)\)?\)|\{([^\}]*)\}|>([^\]]*)\])?$", RegexOptions.NonBacktracking);

    /// <summary>The diagram a mermaid block's text draws; null for a kind Passenger does not draw, or none.</summary>
    public static Diagram? Read(string text)
    {
        string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        string first = lines.FirstOrDefault(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("%%", StringComparison.Ordinal))?.Trim() ?? "";
        if (first.StartsWith("erDiagram", StringComparison.Ordinal))
        {
            return ReadEr(lines);
        }
        if (first.StartsWith("flowchart", StringComparison.Ordinal) || first.StartsWith("graph", StringComparison.Ordinal))
        {
            string[] words = first.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool across = words.Length > 1 && words[1] is "LR" or "RL";
            return ReadFlow(lines.Skip(Array.IndexOf(lines, lines.First(l => l.Trim() == first)) + 1), across);
        }
        return null;
    }

    /// <summary>How many a side of a relation stands for, by mermaid's marks on that side.</summary>
    public static string HowMany(string marks) => marks switch
    {
        "||" => "1",
        "|o" or "o|" => "0..1",
        "}|" or "|{" => "1..many",
        _ => "many",
    };

    private static Diagram? ReadEr(string[] lines)
    {
        List<Entity> entities = [];
        List<Relation> relations = [];
        string? open = null;
        List<string> fields = [];
        foreach (string raw in lines.Skip(1))
        {
            string line = raw.Trim();
            if (open is not null)
            {
                if (line == "}")
                {
                    Add(entities, open, fields);
                    open = null;
                    fields = [];
                }
                else if (line.Length > 0)
                {
                    fields.Add(line);
                }
                continue;
            }
            if (EntityOpen.Match(line) is { Success: true } opened)
            {
                open = opened.Groups[1].Value;
            }
            else if (RelationLine.Match(line) is { Success: true } related)
            {
                string left = related.Groups[1].Value;
                string right = related.Groups[5].Value;
                relations.Add(new Relation(left, HowMany(related.Groups[2].Value), right, HowMany(related.Groups[4].Value), related.Groups[6].Value.Trim()));
                Add(entities, left, []);
                Add(entities, right, []);
            }
        }
        return entities.Count == 0 ? null : new Diagram(entities, relations, [], [], false);
    }

    /// <summary>A table added, or its fields given to one named before without them.</summary>
    private static void Add(List<Entity> entities, string name, List<string> fields)
    {
        int at = entities.FindIndex(e => e.Name == name);
        if (at < 0)
        {
            entities.Add(new Entity(name, fields));
        }
        else if (fields.Count > 0)
        {
            entities[at] = entities[at] with { Fields = fields };
        }
    }

    private static Diagram? ReadFlow(IEnumerable<string> lines, bool across)
    {
        List<FlowNode> nodes = [];
        List<FlowEdge> edges = [];
        foreach (string raw in lines)
        {
            string line = raw.Trim().TrimEnd(';');
            if (line.Length == 0 || line.StartsWith("%%", StringComparison.Ordinal) || line.StartsWith("classDef", StringComparison.Ordinal)
                || line.StartsWith("class ", StringComparison.Ordinal) || line.StartsWith("style ", StringComparison.Ordinal)
                || line.StartsWith("subgraph", StringComparison.Ordinal) || line == "end")
            {
                continue;
            }
            string[] parts = line.Split(["-->", "---", "-.->", "==>"], StringSplitOptions.None);
            string? from = null;
            foreach (string part in parts)
            {
                string piece = part.Trim();
                string? words = null;
                if (piece.StartsWith('|') && piece.IndexOf('|', 1) is > 0 and var close)
                {
                    words = piece[1..close].Trim();
                    piece = piece[(close + 1)..].Trim();
                }
                if (Node(piece) is not { } node)
                {
                    from = null;
                    continue;
                }
                int known = nodes.FindIndex(n => n.Id == node.Id);
                if (known < 0)
                {
                    nodes.Add(node);
                }
                else if (node.Words != node.Id)
                {
                    nodes[known] = node;
                }
                if (from is not null)
                {
                    edges.Add(new FlowEdge(from, node.Id, words));
                }
                from = node.Id;
            }
        }
        return nodes.Count == 0 ? null : new Diagram([], [], nodes, edges, across);
    }

    private static FlowNode? Node(string piece)
    {
        if (piece.Length == 0 || NodeText.Match(piece) is not { Success: true } read)
        {
            return null;
        }
        string id = read.Groups[1].Value;
        string words = new[] { read.Groups[2], read.Groups[3], read.Groups[4], read.Groups[5] }.FirstOrDefault(g => g.Success)?.Value.Trim('"', ' ') ?? id;
        return new FlowNode(id, words.Length == 0 ? id : words);
    }

    /// <summary>The flowchart's nodes by level: those no arrow reaches first, then each the step after the furthest node
    /// reaching it (a loop's node kept at the level it was first given).</summary>
    public static IReadOnlyList<IReadOnlyList<FlowNode>> Levels(Diagram diagram)
    {
        Dictionary<string, int> level = diagram.Nodes.ToDictionary(n => n.Id, _ => 0);
        for (int pass = 0; pass < diagram.Nodes.Count; pass++)
        {
            bool moved = false;
            foreach (FlowEdge edge in diagram.Edges)
            {
                if (edge.From != edge.To && level.TryGetValue(edge.From, out int from) && level.TryGetValue(edge.To, out int to) && to <= from && from + 1 < diagram.Nodes.Count)
                {
                    level[edge.To] = from + 1;
                    moved = true;
                }
            }
            if (!moved)
            {
                break;
            }
        }
        return [.. diagram.Nodes.GroupBy(n => level[n.Id]).OrderBy(g => g.Key).Select(g => (IReadOnlyList<FlowNode>)[.. g])];
    }
}
