using System.Text.Encodings.Web;
using System.Text.Json;
using Passenger.App.Run;
using Passenger.Core;
using Passenger.Terminal;

namespace Passenger.App.Mcp;

/// <summary>How an agent is given this copy of Passenger as its MCP server, as Settings' Agents page shows it: each
/// agent's command or configuration, naming this executable by its real path (inside the app bundle on macOS) with
/// --mcp-attach, the folder to work in after it where the agent starts its servers in no folder of the person's (Claude
/// Desktop) or says which (Grok Build's project file), and a call's time limit raised where the agent's own would cut off
/// a long build or test run. The commands run in a terminal are written for the shell they are run in (<see cref="Shell"/>).</summary>
[VerbatimWords("command lines and configuration files, as each agent and shell reads them")]
public sealed record AgentSetup(string Executable, string? Folder, ShellKind Shell)
{
    /// <summary>What Claude Desktop's configuration names when no folder is open: the person's to fill in.</summary>
    public const string FolderPlaceholder = "FOLDER";

    private static readonly JsonSerializerOptions Strings = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The running copy's setup, with the window's folder, its commands written for the Terminal's shell
    /// (<see cref="ShellOf"/>).</summary>
    public static AgentSetup Here(string? folder, string? terminalShell) => new(Product.Program, folder, ShellOf(terminalShell));

    /// <summary>The kind of the Terminal's shell: the program the command line Settings give it (<paramref
    /// name="terminalShell"/>) starts, else the system's.</summary>
    public static ShellKind ShellOf(string? terminalShell) =>
        ShellKinds.Of(CommandLine.Split(terminalShell) is [{ Length: > 0 } program, ..] ? program : TerminalSession.DefaultShell().App);

    /// <summary>Where Settings' notes say to run the commands: the shell they are written for, by its name, or null for a
    /// terminal of sh or a shell that quotes as it does.</summary>
    public string? RunIn => Shell switch
    {
        ShellKind.PowerShell => "PowerShell",
        ShellKind.Cmd => "cmd",
        ShellKind.Fish => "fish",
        ShellKind.Nushell => "Nushell",
        _ => null,
    };

    /// <summary>Claude Code's command, run in a terminal's <see cref="Shell"/>.</summary>
    public string ClaudeCode => $"claude mcp add passenger -- {ShellWords.Quoted(Executable, Shell)} --mcp-attach";

    /// <summary>A repository's .mcp.json, which Claude Code and GitHub Copilot read for everyone working there.</summary>
    public string McpJson => Json(["--mcp-attach"]);

    /// <summary>Codex's command, run in a terminal's <see cref="Shell"/>.</summary>
    public string Codex => $"codex mcp add passenger -- {ShellWords.Quoted(Executable, Shell)} --mcp-attach";

    /// <summary>How long Codex lets a call run, in seconds: it counts a call's whole time whatever its progress, and its
    /// own limit (a minute, by its documentation) would cut off a long build or test run.</summary>
    public const int CodexToolTimeout = 1800;

    /// <summary>Codex's ~/.codex/config.toml entry, which its CLI, the ChatGPT desktop app and its IDE extension share,
    /// with its time limit for a call.</summary>
    public string CodexToml =>
        $"[mcp_servers.passenger]\ncommand = {Quoted(Executable)}\nargs = [\"--mcp-attach\"]\ntool_timeout_sec = {CodexToolTimeout}";

    /// <summary>The command the ChatGPT desktop app's Add server takes for an STDIO server: this executable as it stands,
    /// --mcp-attach given there as its argument.</summary>
    public string ChatGptDesktop => Executable;

    /// <summary>GitHub Copilot's time limit for a call, in milliseconds, which a call telling its progress may run ten
    /// times: 10 minutes, and 100 for a long build or test run, its own 30 s cutting off a build.</summary>
    public const int CopilotTimeout = 600_000;

    /// <summary>GitHub Copilot's ~/.copilot/mcp-config.json entry, which its CLI and VS Code's Copilot both read, every
    /// tool offered.</summary>
    public string Copilot => Json(["--mcp-attach"], "stdio", "\"tools\": [\"*\"]", $"\"timeout\": {CopilotTimeout}");

    /// <summary>The Copilot CLI's command, run in a terminal's <see cref="Shell"/>, writing that same entry.</summary>
    public string CopilotCli => $"copilot mcp add --timeout {CopilotTimeout} passenger -- {ShellWords.Quoted(Executable, Shell)} --mcp-attach";

    /// <summary>How long Antigravity lets a call run, and a server connect, in seconds: its own call limit is 3 minutes.</summary>
    public const int AntigravityTimeout = 1800;

    /// <summary>Antigravity's ~/.gemini/config/mcp_config.json entry, which its app, IDE and CLI read.</summary>
    public string Antigravity => Json(["--mcp-attach"], null, $"\"timeoutSeconds\": {AntigravityTimeout}");

    /// <summary>What Grok Build's project file names the project's folder by: the folder holding .cursor/mcp.json.</summary>
    public const string WorkspaceFolder = "${workspaceFolder}";

    /// <summary>Grok Build's project .cursor/mcp.json entry, the folder to work in its project's, which its app reads.</summary>
    public string GrokBuild => Json(["--mcp-attach", WorkspaceFolder], "stdio");

    /// <summary>Grok Build's terminal command, run in a terminal's <see cref="Shell"/>.</summary>
    public string GrokBuildTerminal => $"grok mcp add passenger -- {ShellWords.Quoted(Executable, Shell)} --mcp-attach";

    /// <summary>Pi's command, run in a terminal's <see cref="Shell"/>: its tools declared to the model, so Pi calls them
    /// itself rather than from codemode's scripts, each call running on while Passenger reports its progress.</summary>
    public string Pi => $"pi mcp add passenger --exposure direct -- {ShellWords.Quoted(Executable, Shell)} --mcp-attach";

    /// <summary>T3 Code's settings.json entry, which it gives every agent it runs but Pi.</summary>
    public string T3Code => Json(["--mcp-attach"]);

    /// <summary>Claude Desktop's claude_desktop_config.json entry, with the folder to work in.</summary>
    public string ClaudeDesktop => Json(["--mcp-attach", Folder ?? FolderPlaceholder]);

    /// <summary>OpenCode 1's timeout for a call it hears nothing of: past the person's two questions (2 minutes each at
    /// most), and progress every 10 s starts it over, so a long build never reaches it.</summary>
    public const int OpenCodeTimeout = 600_000;

    /// <summary>How long OpenCode 2 lets a call take in all, which progress does not start over: past a long build or test
    /// run, yet a call that never came back would fail in half an hour rather than its 12 hours.</summary>
    public const int OpenCode2Timeout = 1_800_000;

    /// <summary>OpenCode 1's opencode.json entry: a local server, its command one list, its one timeout every request's.</summary>
    public string OpenCode =>
        "{\n  \"mcp\": {\n    \"passenger\": {\n" +
        "      \"type\": \"local\",\n" +
        $"      \"command\": [{Quoted(Executable)}, \"--mcp-attach\"],\n" +
        "      \"enabled\": true,\n" +
        $"      \"timeout\": {OpenCodeTimeout}\n" +
        "    }\n  }\n}";

    /// <summary>OpenCode 2's: under mcp.servers, Code Mode off, so the agent calls Passenger's tools itself (Code Mode's
    /// permission prompts can leave a call waiting), and a tool call's execution timeout.</summary>
    public string OpenCode2 =>
        "{\n  \"mcp\": {\n    \"servers\": {\n      \"passenger\": {\n" +
        "        \"type\": \"local\",\n" +
        $"        \"command\": [{Quoted(Executable)}, \"--mcp-attach\"],\n" +
        "        \"codemode\": false,\n" +
        $"        \"timeout\": {{ \"execution\": {OpenCode2Timeout} }}\n" +
        "      }\n    }\n  }\n}";

    /// <summary>An mcpServers entry, as most agents read one: its transport's type where the agent asks for it, the
    /// command and its arguments, then the agent's own members (each written as JSON).</summary>
    private string Json(IReadOnlyList<string> arguments, string? type = null, params string[] more) =>
        "{\n  \"mcpServers\": {\n    \"passenger\": {\n" +
        (type is null ? string.Empty : $"      \"type\": {Quoted(type)},\n") +
        $"      \"command\": {Quoted(Executable)},\n" +
        $"      \"args\": [{string.Join(", ", arguments.Select(Quoted))}]" +
        string.Concat(more.Select(member => $",\n      {member}")) +
        "\n    }\n  }\n}";

    /// <summary>A string as JSON and TOML both write one: in double quotes, a backslash or quote escaped.</summary>
    private static string Quoted(string text) => JsonSerializer.Serialize(text, Strings);
}
