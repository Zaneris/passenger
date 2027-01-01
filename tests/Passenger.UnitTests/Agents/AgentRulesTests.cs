using Passenger.App.Agents;

namespace Passenger.UnitTests.Agents;

/// <summary>An agent's own rules about Passenger's tools by the names those had before (<see cref="AgentRules"/>), in each shape an
/// agent keeps them in: what blocked a tool blocks the one that does its work now, what allowed one allows no more than it did,
/// and a pattern that holds still, a rule about something else and every comment and line stay as they are.</summary>
public sealed class AgentRulesTests
{
    private static readonly AgentRenames Renames = new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["rename"] = "code_rename",
        ["vcs_commit"] = "git_commit",
        ["app_click"] = "ui_use",
        ["app_type"] = "ui_use",
        ["container_action"] = "container_act",
        ["container_exec"] = "container_act",
        ["debug_attach"] = "debug_start",
        ["app_windows"] = "ui_use",
    }, new HashSet<string>(StringComparer.Ordinal) { "debug_start" }, new HashSet<string>(StringComparer.Ordinal) { "app_windows" });

    [Theory]
    // Claude Code's: blocked and asked about by the new name, another's rule and a comment left.
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger__rename", "Bash(rm *)"], "ask": [ "mcp__passenger__vcs_commit" ] } }""",
        """{ "permissions": { "deny": ["mcp__passenger__code_rename", "Bash(rm *)"], "ask": [ "mcp__passenger__git_commit" ] } }""", "mcp__passenger__rename mcp__passenger__vcs_commit")]
    // Two that are one tool now are one rule.
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger__app_click", "mcp__passenger__app_type", "Read(.env)"] } }""",
        """{ "permissions": { "deny": ["mcp__passenger__ui_use", "Read(.env)"] } }""", "mcp__passenger__app_click mcp__passenger__app_type")]
    // A rule of the whole server holds still, as does one written by both names.
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger__*", "mcp__passenger__rename"] } }""", null, "")]
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger", "mcp__passenger__rename"] } }""", null, "")]
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger__code_rename", "mcp__passenger__rename"] } }""", null, "")]
    // A pattern of some tools stays, and those it no longer reaches are added.
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger__vcs_*"] } }""", """{ "permissions": { "deny": ["mcp__passenger__vcs_*", "mcp__passenger__git_commit"] } }""", "mcp__passenger__vcs_*")]
    // A rule about one value of a parameter blocks the whole tool, never less.
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger__rename(name:x*)"] } }""", """{ "permissions": { "deny": ["mcp__passenger__code_rename"] } }""", "mcp__passenger__rename(name:x*)")]
    // Allowed only where each that became the tool was, and nothing anew where the tool is allowed already.
    [InlineData(RuleShape.Claude, """{ "permissions": { "allow": ["mcp__passenger__app_click", "mcp__passenger__rename"] } }""",
        """{ "permissions": { "allow": ["mcp__passenger__app_click", "mcp__passenger__code_rename"] } }""", "mcp__passenger__rename")]
    [InlineData(RuleShape.Claude, """{ "permissions": { "allow": ["mcp__passenger__app_click", "mcp__passenger__app_type"] } }""",
        """{ "permissions": { "allow": ["mcp__passenger__ui_use"] } }""", "mcp__passenger__app_click mcp__passenger__app_type")]
    [InlineData(RuleShape.Claude, """{ "permissions": { "allow": ["mcp__passenger__debug_attach"] } }""", null, "")]
    [InlineData(RuleShape.Claude, """{ "permissions": { "deny": ["mcp__passenger__debug_attach"] } }""", """{ "permissions": { "deny": ["mcp__passenger__debug_start"] } }""", "mcp__passenger__debug_attach")]
    [InlineData(RuleShape.Antigravity, """{ "permissions": { "deny": ["mcp(passenger/rename)", "mcp(other/rename)"] } }""", """{ "permissions": { "deny": ["mcp(passenger/code_rename)", "mcp(other/rename)"] } }""", "mcp(passenger/rename)")]
    // A server's own lists: Antigravity's, Copilot's and Pi's; another server's are none of Passenger's.
    [InlineData(RuleShape.Server, """{ "mcpServers": { "passenger": { "command": "p", "disabledTools": ["container_exec"] }, "docs": { "disabledTools": ["rename"] } } }""",
        """{ "mcpServers": { "passenger": { "command": "p", "disabledTools": ["container_act"] }, "docs": { "disabledTools": ["rename"] } } }""", "container_exec")]
    [InlineData(RuleShape.Server, """{ "mcpServers": { "passenger": { "tools": ["*"] } } }""", null, "")]
    [InlineData(RuleShape.Server, """{ "mcpServers": { "passenger": { "tools": ["rename", "container_exec"] } } }""", """{ "mcpServers": { "passenger": { "tools": ["code_rename", "container_exec"] } } }""", "rename")]
    [InlineData(RuleShape.Server, """{ "mcpServers": { "passenger": { "tools": { "rename": { "eager": true } } } } }""", null, "")]
    public void Rules_by_names_of_before_are_found_and_written_anew(RuleShape shape, string text, string? anew, string found) => Holds(shape, text, anew ?? text, found);

    [Fact]
    public void Rules_laid_over_lines_are_written_where_they_stand()
    {
        // Pi's exposure and OpenCode 1's permissions: names of an object, the last that fits holding, so those written stand last.
        Holds(RuleShape.Server, "{\n  \"mcpServers\": {\n    \"passenger\": {\n      \"toolExposure\": {\n        \"rename\": \"hidden\",\n        \"vcs_commit\": \"direct\"\n      }\n    }\n  }\n}\n",
            "{\n  \"mcpServers\": {\n    \"passenger\": {\n      \"toolExposure\": {\n        \"vcs_commit\": \"direct\",\n        \"code_rename\": \"hidden\"\n      }\n    }\n  }\n}\n", "rename");
        Holds(RuleShape.OpenCode, "{\n  // mine\n  \"permission\": {\n    \"passenger_rename\": \"deny\",\n    \"passenger_*\": \"allow\"\n  },\n  \"agent\": {\n    \"plan\": {\n      \"tools\": {\n        \"passenger_vcs_commit\": false\n      }\n    }\n  }\n}\n",
            "{\n  // mine\n  \"permission\": {\n    \"passenger_*\": \"allow\",\n    \"passenger_code_rename\": \"deny\"\n  },\n  \"agent\": {\n    \"plan\": {\n      \"tools\": {\n        \"passenger_git_commit\": false\n      }\n    }\n  }\n}\n",
            "passenger_rename passenger_vcs_commit");
        // OpenCode 2's: a list of rules, each an object.
        (string? text, IReadOnlyList<AgentRule> found, _) = AgentRules.Anew("""{ "permissions": [{ "action": "passenger_rename", "resource": "*", "effect": "deny" }, { "action": "passenger_vcs_commit", "resource": "*", "effect": "allow" }] }""", RuleShape.OpenCode, Renames);
        Assert.Equal("passenger_rename", Assert.Single(found).Written);
        Assert.True(text!.Contains("passenger_code_rename", StringComparison.Ordinal) && text.Contains("passenger_vcs_commit", StringComparison.Ordinal), $"OpenCode 2's rules were written as {text}");

        string codex = "[mcp_servers.passenger]\ncommand = \"p\"\nenabled_tools = [\"container_exec\"]\ndisabled_tools = [\n  \"container_exec\", # mine\n  'rename',\n]\n\n[mcp_servers.passenger.tools.vcs_commit]\napproval_mode = \"prompt\"\n\n[mcp_servers.docs]\ndisabled_tools = [\"rename\"]\n";
        Holds(RuleShape.Codex, codex, codex.Replace("  \"container_exec\", # mine\n  'rename'", "  \"container_act\", # mine\n  \"code_rename\"", StringComparison.Ordinal).Replace("tools.vcs_commit]", "tools.git_commit]", StringComparison.Ordinal),
            "container_exec rename [mcp_servers.passenger.tools.vcs_commit]");
        string grok = "[permission]\ndeny = [\"MCPTool(passenger__rename)\", \"MCPTool(passenger__app_*)\"]\nrules = [\n  { action = \"deny\", tool = \"mcp\", pattern = \"passenger__vcs_commit\" },\n  { action = \"allow\", tool = \"mcp\", pattern = \"passenger__rename\" },\n]\n";
        Holds(RuleShape.Grok, grok, grok.Replace("passenger__rename)\", \"MCPTool(passenger__app_*)\"", "passenger__code_rename)\", \"MCPTool(passenger__app_*)\", \"MCPTool(passenger__ui_use)\"", StringComparison.Ordinal)
            .Replace("passenger__vcs_commit", "passenger__git_commit", StringComparison.Ordinal), "MCPTool(passenger__rename) MCPTool(passenger__app_*) passenger__vcs_commit");
        string apart = "[[permission.rules]]\naction = \"ask\"\ntool = \"mcp\"\npattern = \"passenger__rename\"\n\n[[permission.rules]]\naction = \"allow\"\ntool = \"mcp\"\npattern = \"passenger__vcs_commit\"\n";
        Holds(RuleShape.Grok, apart, apart.Replace("passenger__rename", "passenger__code_rename", StringComparison.Ordinal), "passenger__rename");
    }

    [Fact]
    public void A_text_that_does_not_read_is_changed_nowhere() =>
        Assert.True(AgentRules.Anew("{ \"permissions\": ", RuleShape.Claude, Renames) is { Text: null, Found.Count: 0, Problem: not null });

    private static void Holds(RuleShape shape, string text, string anew, string found)
    {
        (string? now, IReadOnlyList<AgentRule> rules, _) = AgentRules.Anew(text, shape, Renames);
        Assert.Equal(anew, now);
        Assert.Equal(found, string.Join(' ', rules.Select(rule => rule.Written)));
        // Written anew, nothing of it is left to write.
        Assert.Empty(AgentRules.Anew(now!, shape, Renames).Found);
    }
}
