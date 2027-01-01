using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Agents;

/// <summary>What the agents' rules about Passenger's tools are read against: the tool each name of before is called now; the names that
/// are a tool's still and whose tool took over others'; and those no agent was given for longer than one kept its others, which
/// no rule is asked to have named.</summary>
public sealed record AgentRenames(IReadOnlyDictionary<string, string> Now, IReadOnlySet<string> Both, IReadOnlySet<string> Retired);

/// <summary>A file an agent keeps rules in that name tools: how it holds them, and where it lies, for every folder or below a
/// project's.</summary>
public sealed record AgentRuleFile(RuleShape Shape, Func<AgentMachine, string>? Everywhere = null, string? Project = null);

/// <summary>How a file holds an agent's rules about single tools, as its maker documents it.</summary>
public enum RuleShape
{
    /// <summary>Claude Code's settings: <c>permissions</c>' <c>deny</c>, <c>ask</c> and <c>allow</c>, a tool as <c>mcp__passenger__NAME</c>.</summary>
    Claude,

    /// <summary>Antigravity's CLI's settings: as Claude Code's, a tool as <c>mcp(passenger/NAME)</c>.</summary>
    Antigravity,

    /// <summary>A server's entry under <c>mcpServers</c>: Antigravity's <c>disabledTools</c> and <c>enabledTools</c>, GitHub Copilot's
    /// list of <c>tools</c>, Pi's <c>toolExposure</c>, a tool by its name alone.</summary>
    Server,

    /// <summary>OpenCode's: <c>permission</c> and <c>tools</c> by version 1, <c>permissions</c> by version 2, each agent's own too, a tool
    /// as <c>passenger_NAME</c>.</summary>
    OpenCode,

    /// <summary>Codex's: the server's <c>disabled_tools</c> and <c>enabled_tools</c>, and its <c>tools.NAME</c> tables' <c>approval_mode</c>.</summary>
    Codex,

    /// <summary>Grok Build's terminal's: <c>[permission]</c>'s <c>deny</c>, <c>ask</c> and <c>allow</c>, a tool as
    /// <c>MCPTool(passenger__NAME)</c>, and its <c>rules</c>.</summary>
    Grok,
}

/// <summary>A rule by a name that is no tool's any more: as the file has it, the rules that do its work now, whether it blocks a tool,
/// or has the agent ask, rather than allows one, and the file's own name for what it stands in (<c>deny</c>).</summary>
public sealed record AgentRule(string Written, IReadOnlyList<string> Anew, bool Blocks, string List);

/// <summary>The rules a file holds by names that are no tool's any more, and the file.</summary>
public sealed record AgentRulesFound(AgentRuleFile File, string Path, bool InProject, IReadOnlyList<AgentRule> Rules);

/// <summary>An agent's own rules about Passenger's tools, found where they go by a tool's name of before, which blocks nothing any
/// more, and written anew (#4296). What blocks a tool blocks the whole tool that does its work now, never less than it did; what
/// allows one allows that tool only where each that became it was allowed, never more. A rule by a pattern that holds still, and
/// every other rule, comment and line, stays as it is.</summary>
public static partial class AgentRules
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>A file's text with its rules about Passenger's tools by the names they have now, and those that went by one of before;
    /// the text null with why where it does not read.</summary>
    public static (string? Text, IReadOnlyList<AgentRule> Found, Words? Problem) Anew(string text, RuleShape shape, AgentRenames renames)
    {
        List<AgentRule> found = [];
        if (shape is RuleShape.Codex or RuleShape.Grok)
        {
            return (shape == RuleShape.Codex ? Codex(text, renames, found) : Grok(text, renames, found), found, null);
        }
        if (string.IsNullOrWhiteSpace(text))
        {
            return (text, found, null);
        }
        string[][] places;
        try
        {
            using JsonDocument document = JsonDocument.Parse(text, Lenient);
            places = document.RootElement.ValueKind == JsonValueKind.Object ? [.. Places(document.RootElement, shape)] : [];
        }
        catch (JsonException)
        {
            return (null, found, AgentWords.FileNotRead);
        }
        Func<string, string> written = shape switch
        {
            RuleShape.Claude => tool => $"mcp__{AgentSurface.Server}__{tool}",
            RuleShape.Antigravity => tool => $"mcp({AgentSurface.Server}/{tool})",
            RuleShape.OpenCode => tool => $"{AgentSurface.Server}_{tool}",
            _ => tool => tool,
        };
        string? now = text;
        Words? problem = null;
        foreach (string[] place in places)
        {
            (now, problem) = now is null ? (null, problem) : InJson(now, place, written, renames, found);
        }
        return (now, now is null ? [] : found, problem);
    }

    /// <summary>The members of a file that hold rules about single tools, those it has.</summary>
    private static IEnumerable<string[]> Places(JsonElement root, RuleShape shape)
    {
        string[][] named = shape switch
        {
            RuleShape.Claude or RuleShape.Antigravity => [["permissions", "deny"], ["permissions", "ask"], ["permissions", "allow"]],
            RuleShape.Server => [.. ((string[])["disabledTools", "enabledTools", "tools", "toolExposure"]).Select(list => (string[])["mcpServers", AgentSurface.Server, list])],
            _ => [.. Owners(root).SelectMany(owner => (string[][])[[.. owner, "permission"], [.. owner, "tools"], [.. owner, "permissions"]])],
        };
        return named.Where(place => At(root, place) is { ValueKind: JsonValueKind.Array or JsonValueKind.Object });
    }

    /// <summary>What of OpenCode's file holds rules: the file, and each agent it makes.</summary>
    private static IEnumerable<string[]> Owners(JsonElement root) =>
        [[], .. ((string[])["agent", "agents", "mode"]).SelectMany(holder => JsonMembers.Properties(root, holder).Select(agent => (string[])[holder, agent.Name]))];

    private static JsonElement? At(JsonElement root, string[] path)
    {
        JsonElement? at = root;
        foreach (string name in path)
        {
            at = at is { } holder ? JsonMembers.Value(holder, name) : null;
        }
        return at;
    }

    /// <summary>A list or an object of rules in a JSON text written anew.</summary>
    private static (string? Text, Words? Problem) InJson(string text, string[] place, Func<string, string> written, AgentRenames renames, List<AgentRule> found)
    {
        using JsonDocument document = JsonDocument.Parse(text, Lenient);
        JsonElement rules = At(document.RootElement, place)!.Value;
        if (rules.ValueKind == JsonValueKind.Object)
        {
            return InMembers(text, place, rules, written, renames, found);
        }
        // OpenCode 2's are objects, one of them a rule; every other list is of the rules themselves.
        bool objects = rules.EnumerateArray().Any(rule => rule.ValueKind == JsonValueKind.Object);
        bool blocks = objects || place[^1] is "deny" or "ask" or "disabledTools";
        string[] names = objects ? [.. rules.EnumerateArray().Where(Denies).Select(rule => JsonMembers.Text(rule, "action")).OfType<string>()]
            : [.. rules.EnumerateArray().Where(rule => rule.ValueKind == JsonValueKind.String).Select(rule => rule.GetString()!)];
        (Dictionary<string, string?> changed, List<string> added) = Renamed(names, blocks, place[^1], written, renames, found);
        (string? now, Words? problem) = JsonText.ChangeItems(text, place, item => item switch
        {
            JsonValue value when !objects && value.TryGetValue(out string? rule) && changed.TryGetValue(rule, out string? anew) => anew is null ? null : JsonValue.Create(anew),
            JsonObject rule when objects && rule["action"] is JsonValue action && action.TryGetValue(out string? name) && IsBlocking(rule["effect"]) && changed.TryGetValue(name, out string? anew) =>
                anew is null ? null : With(rule, anew),
            _ => item,
        });
        foreach (string add in added)
        {
            JsonNode item = objects ? new JsonObject { ["action"] = add, ["resource"] = "*", ["effect"] = "deny" } : JsonValue.Create(add)!;
            (now, problem) = now is null ? (null, problem) : JsonText.AddToArray(now, place, item);
        }
        return (now, problem);
    }

    private static bool Denies(JsonElement rule) => rule.ValueKind == JsonValueKind.Object && JsonMembers.Text(rule, "effect") is "deny" or "ask";

    private static bool IsBlocking(JsonNode? effect) => effect is JsonValue value && value.TryGetValue(out string? said) && said is "deny" or "ask";

    private static JsonObject With(JsonObject rule, string action)
    {
        JsonObject now = (JsonObject)rule.DeepClone();
        now["action"] = action;
        return now;
    }

    /// <summary>An object whose members' names are tools and whose values say what a tool may (OpenCode 1's permissions, Pi's exposure):
    /// those that block one, each member after the others as the last that fits holds.</summary>
    private static (string? Text, Words? Problem) InMembers(string text, string[] place, JsonElement rules, Func<string, string> written, AgentRenames renames, List<AgentRule> found)
    {
        Dictionary<string, JsonNode?> blocking = [];
        foreach (JsonProperty rule in rules.EnumerateObject())
        {
            if (rule.Value.ValueKind == JsonValueKind.False || (rule.Value.ValueKind == JsonValueKind.String && rule.Value.GetString() is "deny" or "ask" or "hidden")
                || (rule.Value.ValueKind == JsonValueKind.Object && JsonMembers.Text(rule.Value, "*") is "deny" or "ask"))
            {
                blocking[rule.Name] = JsonNode.Parse(rule.Value.GetRawText(), documentOptions: Lenient);
            }
        }
        (Dictionary<string, string?> changed, List<string> added) = Renamed([.. blocking.Keys], blocks: true, place[^1], written, renames, found);
        string? now = text;
        Words? problem = null;
        foreach ((string was, string? anew) in changed)
        {
            (now, problem) = now is null ? (null, problem) : JsonText.SetMember(now, [.. place, was], null);
            (now, problem) = now is null || anew is null ? (now, problem) : JsonText.SetMember(now, [.. place, anew], blocking[was]);
        }
        foreach (string add in added)
        {
            (now, problem) = now is null ? (null, problem) : JsonText.SetMember(now, [.. place, add], blocking.Values.First());
        }
        return (now, problem);
    }

    /// <summary>What becomes of a list of rules: each that goes by a name of before with the one it is written as now, none where
    /// another already is that one; and those to add, for a pattern that no longer reaches a tool it did.</summary>
    private static (Dictionary<string, string?> Changed, List<string> Added) Renamed(IReadOnlyList<string> rules, bool blocks, string list, Func<string, string> written, AgentRenames renames, List<AgentRule> found)
    {
        Dictionary<string, string?> changed = new(StringComparer.Ordinal);
        List<string> added = [];
        HashSet<string> made = new(StringComparer.Ordinal);
        bool Reached(string tool) => rules.Any(rule => Reaches(rule, written(tool)));
        // A tool is allowed only where every one that became it was.
        bool Whole(string tool) => blocks || renames.Now.Where(was => was.Value == tool && !renames.Retired.Contains(was.Key)).Select(was => was.Key)
            .Concat(renames.Both.Contains(tool) ? [tool] : []).All(Reached);
        foreach (string rule in rules.Distinct(StringComparer.Ordinal))
        {
            string bare = blocks && rule.IndexOf('(', StringComparison.Ordinal) is int given and > 0 && written(string.Empty).IndexOf('(', StringComparison.Ordinal) < 0 ? rule[..given] : rule;
            if (renames.Now.Keys.FirstOrDefault(was => written(was) == bare) is not { } exact)
            {
                continue;
            }
            string tool = renames.Now[exact];
            if (Reached(tool) || !Whole(tool))
            {
                continue;
            }
            changed[rule] = made.Add(tool) ? written(tool) : null;
            found.Add(new AgentRule(rule, [written(tool)], blocks, list));
        }
        foreach (string pattern in rules.Where(rule => rule.Contains('*', StringComparison.Ordinal)).Distinct(StringComparer.Ordinal))
        {
            string[] lost = [.. renames.Now.Where(was => Reaches(pattern, written(was.Key))).Select(was => was.Value).Distinct(StringComparer.Ordinal)
                .Where(tool => !Reached(tool) && !made.Contains(tool) && Whole(tool))];
            if (lost.Length > 0)
            {
                made.UnionWith(lost);
                added.AddRange(lost.Select(written));
                found.Add(new AgentRule(pattern, [pattern, .. lost.Select(written)], blocks, list));
            }
        }
        return (changed, added);
    }

    /// <summary>Whether a rule as an agent writes it is about a tool's: by its name, by a pattern whose * stands for anything, or by
    /// Claude Code's name of the whole server.</summary>
    private static bool Reaches(string rule, string tool)
    {
        if (rule == tool || (rule == $"mcp__{AgentSurface.Server}" && tool.StartsWith(rule, StringComparison.Ordinal)))
        {
            return true;
        }
        string[] parts = rule.Split('*');
        if (parts.Length == 1 || !tool.StartsWith(parts[0], StringComparison.Ordinal) || tool.Length < parts[0].Length + parts[^1].Length || !tool.EndsWith(parts[^1], StringComparison.Ordinal))
        {
            return false;
        }
        int at = parts[0].Length;
        int end = tool.Length - parts[^1].Length;
        foreach (string part in parts[1..^1])
        {
            int next = tool.IndexOf(part, at, StringComparison.Ordinal);
            if (next < 0 || next + part.Length > end)
            {
                return false;
            }
            at = next + part.Length;
        }
        return true;
    }

    private static string Codex(string text, AgentRenames renames, List<AgentRule> found)
    {
        string[] server = ["mcp_servers", AgentSurface.Server];
        text = InToml(text, server, "disabled_tools", blocks: true, static tool => tool, renames, found);
        text = InToml(text, server, "enabled_tools", blocks: false, static tool => tool, renames, found);
        foreach ((string was, string tool) in renames.Now)
        {
            string[] table = [.. server, "tools", was];
            if (TomlTables.Find(text, table) is { } stands && TomlTables.Text(text[stands.Start..stands.End], "approval_mode") == "prompt" && TomlTables.Find(text, [.. server, "tools", tool]) is null)
            {
                int line = text.IndexOf('\n', stands.Start) is int end and >= 0 ? end : text.Length;
                int name = text.LastIndexOf(was, line - 1, line - stands.Start, StringComparison.Ordinal);
                found.Add(new AgentRule(text[stands.Start..line].Trim(), [(text[stands.Start..name] + tool + text[(name + was.Length)..line]).Trim()], Blocks: true, "approval_mode"));
                text = text[..name] + tool + text[(name + was.Length)..];
            }
        }
        return text;
    }

    private static string Grok(string text, AgentRenames renames, List<AgentRule> found)
    {
        static string Written(string tool) => $"MCPTool({AgentSurface.Server}__{tool})";
        foreach (string list in (string[])["deny", "ask", "allow"])
        {
            text = InToml(text, ["permission"], list, blocks: list != "allow", Written, renames, found);
        }
        // The longer form: a table for each rule, in a line or under a header of its own.
        return LongRule().Replace(text, rule =>
        {
            string was = rule.Groups["tool"].Value;
            if (!Blocking().IsMatch(rule.Value) || !renames.Now.TryGetValue(was, out string? tool))
            {
                return rule.Value;
            }
            string now = rule.Value.Replace($"{AgentSurface.Server}__{was}", $"{AgentSurface.Server}__{tool}", StringComparison.Ordinal);
            found.Add(new AgentRule($"{AgentSurface.Server}__{was}", [$"{AgentSurface.Server}__{tool}"], Blocks: true, "rules"));
            return now;
        });
    }

    /// <summary>A list of a TOML table's written anew.</summary>
    private static string InToml(string text, string[] table, string key, bool blocks, Func<string, string> written, AgentRenames renames, List<AgentRule> found)
    {
        if (TomlTables.Find(text, table) is not { } stands || TomlTables.Texts(text[stands.Start..stands.End], key) is not { Count: > 0 } rules)
        {
            return text;
        }
        (Dictionary<string, string?> changed, List<string> added) = Renamed(rules, blocks, key, written, renames, found);
        return changed.Count + added.Count == 0 ? text : text[..stands.Start] + TomlTables.WithTexts(text[stands.Start..stands.End], key, changed, added) + text[stands.End..];
    }

    [GeneratedRegex(@"(?:\{[^{}]*|\[\[permission\.rules\]\][^\[]*?)[""']" + AgentSurface.Server + @"__(?<tool>\w+)[""'](?:[^{}\[]*\}|[^\[]*)", RegexOptions.CultureInvariant)]
    private static partial Regex LongRule();

    [GeneratedRegex(@"\baction\s*=\s*[""'](?:deny|ask)[""']", RegexOptions.CultureInvariant)]
    private static partial Regex Blocking();
}
