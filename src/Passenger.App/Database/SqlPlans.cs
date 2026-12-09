using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>A step of a statement's plan: what the database does (a scan, a join, a sort, as it names it, or Passenger's
/// words for what it says), what it does it to, what it expects it to cost (with the steps under it, in the database's own
/// units) and how many rows it expects, and the steps it takes their rows from.</summary>
public sealed record PlanStep(Words Operation, IReadOnlyList<PlanPart> Detail, double? Cost, double? Rows, IReadOnlyList<PlanStep> Steps)
{
    /// <summary>What the step costs alone: its cost less its steps'.</summary>
    public double? Own => Cost is { } cost ? Math.Max(0, cost - Steps.Sum(s => s.Cost ?? 0)) : null;

    /// <summary>What it does it to, each part after the one before, <paramref name="masked"/> applied to the database's
    /// own text in each (no secret said); nothing where it says nothing.</summary>
    public Words DetailSaid(Func<string, string>? masked = null) =>
        Detail.Count == 0 ? Words.Verbatim(string.Empty) : Detail.Select(p => p.Said(masked ?? (text => text))).Aggregate(DatabaseWords.PlanDetail);
}

/// <summary>How a part of a plan step's detail is said: the database's own words as written, the table it reads (on), the
/// index it reads it by (using), or the condition it keeps rows by (filter).</summary>
public enum PlanPartKind
{
    Written,
    On,
    Using,
    Filter,
}

/// <summary>A part of a plan step's detail: the database's own text, said as its kind says it.</summary>
public readonly record struct PlanPart(PlanPartKind Kind, string Text)
{
    /// <summary>Its words, <paramref name="masked"/> applied to the database's text in them.</summary>
    public Words Said(Func<string, string> masked) => Kind switch
    {
        PlanPartKind.On => DatabaseWords.PlanOn(masked(Text)),
        PlanPartKind.Using => DatabaseWords.PlanUsing(masked(Text)),
        PlanPartKind.Filter => DatabaseWords.PlanFilter(masked(Text)),
        _ => Words.Verbatim(masked(Text)),
    };

    /// <summary>The parts given, those with no text left out.</summary>
    public static IReadOnlyList<PlanPart> Of(params PlanPart?[] parts) => [.. parts.OfType<PlanPart>().Where(p => p.Text.Length > 0)];
}

/// <summary>A statement's plan as each database explains it without running it: PostgreSQL's EXPLAIN (FORMAT JSON), MySQL's
/// and MariaDB's EXPLAIN FORMAT=JSON, SQL Server's SHOWPLAN_XML, SQLite's EXPLAIN QUERY PLAN (which says no cost or rows),
/// DuckDB's EXPLAIN (FORMAT json), ClickHouse's EXPLAIN json = 1 (PostgreSQL's shape), Snowflake's EXPLAIN USING JSON and
/// Redshift's EXPLAIN, whose plan is text alone, and Netezza's EXPLAIN, whose plan its driver sends as a notice,
/// each read into one tree of steps.</summary>
public static class SqlPlans
{
    /// <summary>What a database is asked to explain a statement: the statement read and planned, never run.</summary>
    public static string Asked(string statement, DatabaseKind kind) => kind switch
    {
        DatabaseKind.Postgres => $"EXPLAIN (FORMAT JSON) {statement}",
        DatabaseKind.MySql => $"EXPLAIN FORMAT=JSON {statement}",
        DatabaseKind.Sqlite => $"EXPLAIN QUERY PLAN {statement}",
        DatabaseKind.DuckDb => $"EXPLAIN (FORMAT json) {statement}",
        DatabaseKind.ClickHouse => $"EXPLAIN json = 1, description = 1 {statement}",
        DatabaseKind.Snowflake => $"EXPLAIN USING JSON {statement}",
        DatabaseKind.Redshift => $"EXPLAIN {statement}",
        DatabaseKind.Netezza => $"EXPLAIN {statement}",
        _ => statement,
    };

    /// <summary>Whether a statement has a plan to ask for: a query or a change of rows, never an EXPLAIN already.</summary>
    public static bool Explains(string statement, DatabaseKind kind)
    {
        List<SqlText.Token> tokens = SqlText.Tokens(statement, kind);
        string first = tokens.Count == 0 || tokens[0].Quoted ? string.Empty : tokens[0].Word;
        return first is "SELECT" or "WITH" or "INSERT" or "UPDATE" or "DELETE" or "MERGE" or "VALUES" or "TABLE" or "REPLACE" or "(";
    }

    /// <summary>PostgreSQL's plan: its JSON's Plan, each step's Plans under it.</summary>
    public static PlanStep FromPostgres(string json)
    {
        using JsonDocument read = JsonDocument.Parse(json);
        JsonElement plan = read.RootElement.ValueKind == JsonValueKind.Array && read.RootElement.GetArrayLength() > 0 ? read.RootElement[0] : read.RootElement;
        return Postgres(JsonMembers.Value(plan, "Plan") ?? plan);

        static PlanStep Postgres(JsonElement step)
        {
            string operation = Text(step, "Node Type");
            string join = Text(step, "Join Type");
            string strategy = Text(step, "Strategy");
            string relation = Text(step, "Relation Name");
            IReadOnlyList<PlanPart> detail = PlanPart.Of(
                new PlanPart(PlanPartKind.On, relation.Length > 0 && Text(step, "Alias") is { Length: > 0 } alias && alias != relation ? relation + " " + alias : relation),
                new PlanPart(PlanPartKind.Using, Text(step, "Index Name")),
                new PlanPart(PlanPartKind.Written, Text(step, "Hash Cond") is { Length: > 0 } hash ? hash : Text(step, "Index Cond")),
                new PlanPart(PlanPartKind.Filter, Text(step, "Filter")));
            List<PlanStep> steps = JsonMembers.Value(step, "Plans") is { ValueKind: JsonValueKind.Array } plans ? [.. plans.EnumerateArray().Select(Postgres)] : [];
            return new PlanStep(Words.Verbatim(string.Join(" ", new[] { strategy is "Sorted" or "Hashed" or "Plain" && operation == "Aggregate" ? strategy : string.Empty, join is { Length: > 0 } && operation.Contains("Join", StringComparison.Ordinal) || operation is "Nested Loop" ? join : string.Empty, operation }.Where(w => w.Length > 0))),
                detail, Number(step, "Total Cost"), Number(step, "Plan Rows"), steps);
        }
    }

    /// <summary>MySQL's and MariaDB's plan: each query block, the tables it reads (their access, rows and cost) and the
    /// operations over them (a nested loop, an ordering, a grouping, a subquery); or, in the second JSON format MySQL 9
    /// writes by default, its iterators' tree.</summary>
    public static PlanStep FromMySql(string json)
    {
        using JsonDocument read = JsonDocument.Parse(json);
        if (JsonMembers.Value(read.RootElement, "query_plan") is { ValueKind: JsonValueKind.Object } iterators)
        {
            return Iterator(iterators);
        }
        return MySql("query_block", JsonMembers.Value(read.RootElement, "query_block") ?? read.RootElement);

        // An iterator: a table's access, else MySQL's operation before its details, the iterators it reads under it.
        static PlanStep Iterator(JsonElement step)
        {
            string table = Text(step, "table_name");
            string alias = Text(step, "alias");
            string operation = Text(step, "operation");
            IReadOnlyList<PlanPart> detail = PlanPart.Of(new PlanPart(PlanPartKind.On, alias.Length > 0 && alias != table ? table + " " + alias : table),
                new PlanPart(PlanPartKind.Using, Text(step, "index_name")), new PlanPart(PlanPartKind.Filter, Text(step, "condition")));
            Words said = table.Length > 0 ? Text(step, "access_type") switch
                {
                    "table" => DatabaseWords.PlanFullScan,
                    "index" => DatabaseWords.PlanIndexScan,
                    "index_range_scan" => DatabaseWords.PlanRangeScan,
                    "index_lookup" => DatabaseWords.PlanKeyLookup,
                    _ => Words.Verbatim(operation),
                }
                : Words.Verbatim(operation.IndexOf(": ", StringComparison.Ordinal) is var colon and > 0 ? operation[..colon] : operation);
            List<PlanStep> steps = JsonMembers.Value(step, "inputs") is { ValueKind: JsonValueKind.Array } inputs
                ? [.. inputs.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object).Select(Iterator)] : [];
            return new PlanStep(said, detail, Number(step, "estimated_total_cost"), Number(step, "estimated_rows"), steps);
        }

        static PlanStep MySql(string name, JsonElement step)
        {
            List<PlanStep> steps = [];
            foreach (JsonProperty part in step.EnumerateObject())
            {
                if (part.Value.ValueKind == JsonValueKind.Object && part.Name is not ("cost_info" or "used_columns" or "possible_keys" or "attached_condition"))
                {
                    steps.Add(MySql(part.Name, part.Value));
                }
                else if (part.Value.ValueKind == JsonValueKind.Array && part.Value.EnumerateArray().All(e => e.ValueKind == JsonValueKind.Object))
                {
                    steps.AddRange(part.Value.EnumerateArray().Select(e => e.EnumerateObject().ToList() is [var only] && only.Value.ValueKind == JsonValueKind.Object
                        ? MySql(only.Name, only.Value) : MySql(part.Name, e)));
                }
            }
            // A table's step stands for the table itself, as its access and keys say.
            string table = Text(step, "table_name");
            IReadOnlyList<PlanPart> detail = PlanPart.Of(new PlanPart(PlanPartKind.On, table), new PlanPart(PlanPartKind.Using, Text(step, "key")),
                new PlanPart(PlanPartKind.Filter, Text(step, "attached_condition")));
            double? cost = Number(step, "cost") ?? (JsonMembers.Value(step, "cost_info") is { ValueKind: JsonValueKind.Object } info
                ? Number(info, "query_cost") ?? Number(info, "prefix_cost") ?? Number(info, "read_cost") : null);
            double? rows = Number(step, "rows") ?? Number(step, "rows_produced_per_join") ?? Number(step, "rows_examined_per_scan");
            Words operation = table.Length > 0 ? Text(step, "access_type") switch
                {
                    "ALL" => DatabaseWords.PlanFullScan,
                    "index" => DatabaseWords.PlanIndexScan,
                    "range" => DatabaseWords.PlanRangeScan,
                    "ref" or "eq_ref" => DatabaseWords.PlanKeyLookup,
                    "const" or "system" => DatabaseWords.PlanOneRow,
                    var other => Words.Verbatim(other),
                }
                : Words.Verbatim(name.Replace('_', ' '));
            return new PlanStep(operation, detail, cost, rows, steps);
        }
    }

    /// <summary>SQL Server's plan: each RelOp of its showplan, its physical and logical operation, estimated subtree cost
    /// and rows, the RelOps nearest under it its steps.</summary>
    public static PlanStep FromSqlServer(string xml)
    {
        XDocument plan = XDocument.Parse(xml);
        XElement? top = plan.Descendants().FirstOrDefault(e => e.Name.LocalName == "RelOp");
        if (top is null)
        {
            XElement? statement = plan.Descendants().FirstOrDefault(e => e.Name.LocalName == "StmtSimple");
            return new PlanStep(statement?.Attribute("StatementType")?.Value is { } type ? Words.Verbatim(type) : DatabaseWords.PlanStatement, [],
                Number(statement?.Attribute("StatementSubTreeCost")?.Value), null, []);
        }
        return SqlServer(top);

        static PlanStep SqlServer(XElement step)
        {
            string physical = step.Attribute("PhysicalOp")?.Value ?? string.Empty;
            string logical = step.Attribute("LogicalOp")?.Value ?? string.Empty;
            XElement? obj = step.Elements().SelectMany(e => e.Elements()).FirstOrDefault(e => e.Name.LocalName == "Object");
            IReadOnlyList<PlanPart> detail = PlanPart.Of(
                new PlanPart(PlanPartKind.Written, logical.Length > 0 && logical != physical ? logical.ToLowerInvariant() : string.Empty),
                new PlanPart(PlanPartKind.On, obj?.Attribute("Table")?.Value.Trim('[', ']') ?? string.Empty),
                new PlanPart(PlanPartKind.Using, obj?.Attribute("Index")?.Value.Trim('[', ']') ?? string.Empty));
            return new PlanStep(Words.Verbatim(physical), detail, Number(step.Attribute("EstimatedTotalSubtreeCost")?.Value), Number(step.Attribute("EstimateRows")?.Value),
                [.. Nearest(step).Select(SqlServer)]);
        }

        static IEnumerable<XElement> Nearest(XElement step)
        {
            foreach (XElement child in step.Elements())
            {
                if (child.Name.LocalName == "RelOp")
                {
                    yield return child;
                }
                else
                {
                    foreach (XElement under in Nearest(child))
                    {
                        yield return under;
                    }
                }
            }
        }
    }

    /// <summary>A plan as PostgreSQL's text says it, as Redshift gives its own: a step a line ("XN Seq Scan on orders
    /// (cost=0.00..0.03 rows=3 width=36)"), each after the first written "->" under the step it is indented below, its
    /// cost the total after "..", the lines between steps ("Sort Key: id") its detail.</summary>
    public static PlanStep FromText(IReadOnlyList<string> lines)
    {
        List<(int Indent, string Operation, List<string> Detail, double? Cost, double? Rows, List<int> Steps)> made = [];
        List<int> open = [];
        foreach (string line in lines.SelectMany(l => l.Split('\n')).Where(l => l.Trim().Length > 0))
        {
            string trimmed = line.TrimStart();
            int indent = line.Length - trimmed.Length;
            if (made.Count > 0 && !trimmed.StartsWith("->", StringComparison.Ordinal))
            {
                made[open[^1]].Detail.Add(trimmed);
                continue;
            }
            string step = trimmed.TrimStart('-', '>', ' ');
            int costs = step.IndexOf("  (cost=", StringComparison.Ordinal);
            string said = costs >= 0 ? step[(costs + 8)..].TrimEnd(')') : string.Empty;
            double? Of(string name) => said.Split(' ').FirstOrDefault(w => w.StartsWith(name, StringComparison.Ordinal)) is { } word
                && double.TryParse(word[name.Length..].Split("..")[^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : null;
            while (open.Count > 0 && made[open[^1]].Indent >= indent)
            {
                open.RemoveAt(open.Count - 1);
            }
            made.Add((indent, costs >= 0 ? step[..costs] : step, [], costs >= 0 ? Of(string.Empty) : null, Of("rows="), []));
            if (open.Count > 0)
            {
                made[open[^1]].Steps.Add(made.Count - 1);
            }
            open.Add(made.Count - 1);
        }
        return made.Count == 0 ? new PlanStep(DatabaseWords.QueryPlan, [], null, null, []) : Step(0);

        PlanStep Step(int at) => new(Words.Verbatim(made[at].Operation), PlanPart.Of(new PlanPart(PlanPartKind.Written, string.Join("; ", made[at].Detail))), made[at].Cost,
            made[at].Rows, [.. made[at].Steps.Select(Step)]);
    }

    /// <summary>Netezza's plan: its driver sends it as a notice, the QUERY PLANTEXT after its marker, each step a line
    /// ("Sort (cost=55.6..55.6 rows=365 width=12 conf=0)") indented under the step above it, a child marked
    /// "l:" where its indent stands.</summary>
    public static PlanStep FromNetezza(IReadOnlyList<string> notices)
    {
        string? text = notices.LastOrDefault(n => n.Contains("QUERY PLANTEXT:", StringComparison.Ordinal));
        List<(int Indent, string Operation, double? Cost, double? Rows, List<int> Steps)> made = [];
        List<int> open = [];
        if (text is not null)
        {
            foreach (string line in text[(text.IndexOf("QUERY PLANTEXT:", StringComparison.Ordinal) + "QUERY PLANTEXT:".Length)..].Split('\n'))
            {
                string trimmed = line.TrimStart();
                if (trimmed.Length == 0)
                {
                    continue;
                }
                int indent = line.Length - trimmed.Length;
                string step = trimmed.StartsWith("l:", StringComparison.Ordinal) ? trimmed[2..].TrimStart() : trimmed;
                int costs = step.IndexOf(" (cost=", StringComparison.Ordinal);
                string said = costs >= 0 ? step[(costs + 8)..].TrimEnd(')') : string.Empty;
                double? Of(string name) => said.Split(' ').FirstOrDefault(w => w.StartsWith(name, StringComparison.Ordinal)) is { } word
                    && double.TryParse(word[name.Length..].Split("..")[^1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : null;
                while (open.Count > 0 && made[open[^1]].Indent >= indent)
                {
                    open.RemoveAt(open.Count - 1);
                }
                made.Add((indent, costs >= 0 ? step[..costs] : step, costs >= 0 ? Of(string.Empty) : null, Of("rows="), []));
                if (open.Count > 0)
                {
                    made[open[^1]].Steps.Add(made.Count - 1);
                }
                open.Add(made.Count - 1);
            }
        }
        return made.Count == 0 ? new PlanStep(DatabaseWords.QueryPlan, [], null, null, []) : Step(0);

        PlanStep Step(int at) => new(Words.Verbatim(made[at].Operation), [], made[at].Cost, made[at].Rows, [.. made[at].Steps.Select(Step)]);
    }

    /// <summary>SQLite's plan: its rows' details, each under the row its parent names.</summary>
    public static PlanStep FromSqlite(IReadOnlyList<(long Id, long Parent, string Detail)> rows)
    {
        return new PlanStep(DatabaseWords.QueryPlan, [], null, null, Under(0));

        List<PlanStep> Under(long parent) => [.. rows.Where(r => r.Parent == parent && r.Id != parent).Select(r => new PlanStep(Words.Verbatim(r.Detail), [], null, null, Under(r.Id)))];
    }

    /// <summary>DuckDB's plan: its JSON's operators, each with its children, its extra information said in its detail and
    /// its estimated cardinality as its rows.</summary>
    public static PlanStep FromDuckDb(string json)
    {
        using JsonDocument read = JsonDocument.Parse(json);
        JsonElement[] roots = read.RootElement.ValueKind == JsonValueKind.Array ? [.. read.RootElement.EnumerateArray()] : [read.RootElement];
        return roots.Length == 1 ? DuckDb(roots[0]) : new PlanStep(DatabaseWords.QueryPlan, [], null, null, [.. roots.Select(DuckDb)]);

        static PlanStep DuckDb(JsonElement step)
        {
            JsonElement? extra = JsonMembers.Value(step, "extra_info");
            List<(string Name, string Value)> said = extra is { ValueKind: JsonValueKind.Object } info
                ? [.. info.EnumerateObject().Select(p => (p.Name, p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? string.Empty : p.Value.ToString()))] : [];
            double? rows = said.Where(p => p.Name == "Estimated Cardinality").Select(p => Number(p.Value.TrimStart('~'))).FirstOrDefault();
            string detail = string.Join(" · ", said.Where(p => p.Name != "Estimated Cardinality").Select(p => $"{p.Name}: {p.Value.ReplaceLineEndings(" ").Trim()}"));
            List<PlanStep> steps = JsonMembers.Value(step, "children") is { ValueKind: JsonValueKind.Array } children ? [.. children.EnumerateArray().Select(DuckDb)] : [];
            return new PlanStep(Words.Verbatim(Text(step, "name").Trim()), PlanPart.Of(new PlanPart(PlanPartKind.Written, detail)), null, rows, steps);
        }
    }

    /// <summary>Snowflake's plan: its JSON's operations, each under the one its parent operators name, its objects and
    /// expressions said in its detail.</summary>
    public static PlanStep FromSnowflake(string json)
    {
        using JsonDocument read = JsonDocument.Parse(json);
        List<(long Id, string Operation, string Detail, double? Rows, long[] Parents)> operations = [];
        if (JsonMembers.Value(read.RootElement, "Operations") is { ValueKind: JsonValueKind.Array } plans)
        {
            foreach (JsonElement operation in plans.EnumerateArray().SelectMany(p => p.ValueKind == JsonValueKind.Array ? p.EnumerateArray() : Enumerable.Repeat(p, 1)))
            {
                string detail = string.Join(" · ", new[] { "objects", "expressions" }.Select(n => JsonMembers.Value(operation, n))
                    .Where(v => v is { ValueKind: JsonValueKind.Array }).SelectMany(v => v!.Value.EnumerateArray().Select(e => e.ToString())));
                long[] parents = JsonMembers.Value(operation, "parentOperators") is { ValueKind: JsonValueKind.Array } up
                    ? [.. up.EnumerateArray().Where(p => p.ValueKind == JsonValueKind.Number).Select(p => p.GetInt64())] : [];
                operations.Add((JsonMembers.Value(operation, "id") is { ValueKind: JsonValueKind.Number } id ? id.GetInt64() : operations.Count,
                    Text(operation, "operation"), detail, Number(operation, "rows"), parents));
            }
        }
        return new PlanStep(DatabaseWords.QueryPlan, [], null, null, Under(null));

        List<PlanStep> Under(long? parent) => [.. operations.Where(o => parent is { } p ? o.Parents.Contains(p) : o.Parents.Length == 0)
            .Select(o => new PlanStep(Words.Verbatim(o.Operation), PlanPart.Of(new PlanPart(PlanPartKind.Written, o.Detail)), null, o.Rows, Under(o.Id)))];
    }

    /// <summary>The step that costs the most alone, where the plan says costs; null where it says none.</summary>
    public static PlanStep? Costliest(PlanStep plan) => Each(plan).Where(s => s.Own is not null).MaxBy(s => s.Own);

    /// <summary>Every step of a plan, each before those under it.</summary>
    public static IEnumerable<PlanStep> Each(PlanStep plan) => [plan, .. plan.Steps.SelectMany(Each)];

    private static string Text(JsonElement step, string name) => JsonMembers.Value(step, name) is { ValueKind: JsonValueKind.String } text ? text.GetString() ?? string.Empty : string.Empty;

    private static double? Number(JsonElement step, string name) => JsonMembers.Value(step, name) switch
    {
        { ValueKind: JsonValueKind.Number } number => number.GetDouble(),
        { ValueKind: JsonValueKind.String } text => Number(text.GetString()),
        _ => null,
    };

    private static double? Number(string? text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
}
