using System.Text;
using System.Text.Json;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Terminal;
using Passenger.UnitTests.Core;

namespace Passenger.UnitTests.Mcp;

/// <summary>The agents' setups Settings give for adding Passenger: each command, written for the Terminal's shell, reaches
/// the agent's CLI as the same words, Passenger's path one of them whatever it holds (R&amp;D, O'Brien, a space, $, ^ or %),
/// in PowerShell, cmd and sh alike; each configuration reads as its agent's JSON or TOML, naming that path, its arguments
/// and the time limit its setup gives a call.</summary>
public sealed class AgentSetupTests
{
    /// <summary>Where Passenger may be installed: folders holding what each shell reads as more than a name.</summary>
    private static readonly string[] Paths =
    [
        "C:\\Users\\O'Brien\\R&D\\Passenger.exe",
        "C:\\Program Files\\R&D (x86)\\Passenger\\Passenger.exe",
        "C:\\Users\\a$b\\5^2 100%\\Passenger.exe",
        "/opt/my apps/$(touch ran);`x`|y/Passenger",
    ];

    [Fact]
    public void The_commands_reach_the_agents_CLI_as_the_same_words_in_the_shell_the_Terminal_starts() => Cases.All(
        ("the commands are written for the shell the Terminal's command line starts", () =>
        {
            Assert.Equal(ShellKind.PowerShell, AgentSetup.ShellOf("pwsh -NoLogo"));
            Assert.Equal(ShellKind.PowerShell, AgentSetup.ShellOf("\"C:\\Program Files\\PowerShell\\7\\pwsh.exe\" -NoLogo"));
            Assert.Equal(ShellKind.Cmd, AgentSetup.ShellOf("C:\\WINDOWS\\system32\\cmd.exe"));
            Assert.Equal(ShellKind.Zsh, AgentSetup.ShellOf("/bin/zsh -l"));
            Assert.Equal(ShellKind.Fish, AgentSetup.ShellOf("/opt/homebrew/bin/fish"));
        }),
        ("PowerShell runs the commands with Passenger's path as one word", () => Cases.Each(Paths, path => Check(path, ShellKind.PowerShell, PowerShellReads))),
        ("cmd runs the commands with Passenger's path as one word", () => Cases.Each(Paths, path => Check(path, ShellKind.Cmd, CmdReads))),
        ("sh runs the commands with Passenger's path as one word", () => Cases.Each(Paths, path => Check(path, ShellKind.Posix, ShReads))));

    /// <summary>Every command, read by <paramref name="shell"/>'s rules, gives the words it was made of.</summary>
    private static void Check(string path, ShellKind shell, Func<string, List<string>?> reads)
    {
        AgentSetup setup = new(path, null, shell);
        string[] server = ["--", path, "--mcp-attach"];
        foreach ((string command, string[] meant) in new (string, string[])[]
        {
            (setup.ClaudeCode, ["claude", "mcp", "add", "passenger", .. server]),
            (setup.Codex, ["codex", "mcp", "add", "passenger", .. server]),
            (setup.CopilotCli, ["copilot", "mcp", "add", "--timeout", "600000", "passenger", .. server]),
            (setup.GrokBuildTerminal, ["grok", "mcp", "add", "passenger", .. server]),
            (setup.Pi, ["pi", "mcp", "add", "passenger", "--exposure", "direct", .. server]),
        })
        {
            List<string>? read = reads(command);
            Assert.True(read is not null && read.SequenceEqual(meant),
                $"{shell} runs {command} as {(read is null ? "something else: a character in the path runs, expands or ends the line" : $"[{string.Join(", ", read)}]")}, "
                + $"so {meant[0]} adds no Passenger at {path}");
        }
    }

    [Fact]
    public void Each_configuration_reads_as_its_agents_and_names_Passenger_its_arguments_and_a_calls_time() => Cases.Each(
        Paths.Append("/home/o\"neil/back\\slash/Passenger"), path =>
        {
            AgentSetup setup = new(path, "/Users/me/src/shop", ShellKind.Posix);
            JsonElement Server(string agent, string text, params string[] at)
            {
                JsonElement element;
                try
                {
                    element = JsonDocument.Parse(text).RootElement;
                }
                catch (JsonException e)
                {
                    throw new Xunit.Sdk.XunitException($"{agent}'s configuration is no JSON it reads ({e.Message}), so it starts no Passenger at {path}:\n{text}");
                }
                foreach (string name in at)
                {
                    Assert.True(element.TryGetProperty(name, out element), $"{agent}'s configuration has no {string.Join(".", at)}, where it looks for its servers:\n{text}");
                }
                return element;
            }
            void Starts(string agent, JsonElement server, params string[] arguments) =>
                Assert.True(server.GetProperty("command").GetString() == path && server.GetProperty("args").EnumerateArray().Select(a => a.GetString()).SequenceEqual(arguments),
                    $"{agent} starts {server}, not Passenger at {path} with {string.Join(" ", arguments)}");

            foreach ((string agent, string text) in new[] { ("Claude Code", setup.McpJson), ("T3 Code", setup.T3Code) })
            {
                Starts(agent, Server(agent, text, "mcpServers", "passenger"), "--mcp-attach");
            }
            Starts("Claude Desktop", Server("Claude Desktop", setup.ClaudeDesktop, "mcpServers", "passenger"), "--mcp-attach", "/Users/me/src/shop");
            Starts("Grok Build", Server("Grok Build", setup.GrokBuild, "mcpServers", "passenger"), "--mcp-attach", "${workspaceFolder}");
            JsonElement copilot = Server("GitHub Copilot", setup.Copilot, "mcpServers", "passenger");
            Starts("GitHub Copilot", copilot, "--mcp-attach");
            Assert.Equal(("stdio", "*", 600_000), (copilot.GetProperty("type").GetString(), copilot.GetProperty("tools")[0].GetString(), copilot.GetProperty("timeout").GetInt32()));
            JsonElement antigravity = Server("Antigravity", setup.Antigravity, "mcpServers", "passenger");
            Starts("Antigravity", antigravity, "--mcp-attach");
            Assert.Equal(1800, antigravity.GetProperty("timeoutSeconds").GetInt32());
            foreach ((string agent, JsonElement server) in new[]
            {
                ("OpenCode", Server("OpenCode", setup.OpenCode, "mcp", "passenger")),
                ("OpenCode 2", Server("OpenCode 2", setup.OpenCode2, "mcp", "servers", "passenger")),
            })
            {
                Assert.True(server.GetProperty("type").GetString() == "local" && server.GetProperty("command").EnumerateArray().Select(a => a.GetString()).SequenceEqual([path, "--mcp-attach"]),
                    $"{agent} starts {server}, not Passenger at {path} with --mcp-attach");
            }

            Dictionary<string, JsonElement> codex = TomlTable(setup.CodexToml, "mcp_servers.passenger");
            Assert.True(codex["command"].GetString() == path && codex["args"].EnumerateArray().Select(a => a.GetString()).SequenceEqual(["--mcp-attach"]),
                $"Codex starts {codex["command"]} {codex["args"]}, not Passenger at {path} with --mcp-attach:\n{setup.CodexToml}");
            Assert.Equal(1800, codex["tool_timeout_sec"].GetInt32());
            Assert.True(setup.ChatGptDesktop == path, $"The ChatGPT desktop app's Add server is given {setup.ChatGptDesktop} as its command, not Passenger at {path} as it stands");
        }, path => path);

    /// <summary>A TOML table's keys and values as the setup writes them: a [table] header, then key = value lines, each
    /// value a string, an array or an integer, which TOML writes as JSON does.</summary>
    private static Dictionary<string, JsonElement> TomlTable(string toml, string table)
    {
        string[] lines = toml.Split('\n');
        Assert.True(lines[0] == $"[{table}]", $"Codex finds no [{table}] in:\n{toml}");
        Dictionary<string, JsonElement> values = new(StringComparer.Ordinal);
        foreach (string line in lines[1..])
        {
            int equals = line.IndexOf(" = ", StringComparison.Ordinal);
            Assert.True(equals > 0 && line[..equals].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'), $"Codex reads no key = value in {line}:\n{toml}");
            values.Add(line[..equals], JsonDocument.Parse(line[(equals + 3)..]).RootElement.Clone());
        }
        return values;
    }

    /// <summary>A line's words as sh reads them, or null where something in it would run, expand or redirect: single quotes
    /// keep all, a backslash outside them keeps the next character, double quotes all but $, ` and \.</summary>
    private static List<string>? ShReads(string line)
    {
        List<string> words = [];
        StringBuilder word = new();
        bool inWord = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c is ' ' or '\t')
            {
                if (inWord)
                {
                    words.Add(word.ToString());
                    word.Clear();
                    inWord = false;
                }
                continue;
            }
            inWord = true;
            if (c == '\'')
            {
                int end = line.IndexOf('\'', i + 1);
                if (end < 0)
                {
                    return null;
                }
                word.Append(line, i + 1, end - i - 1);
                i = end;
            }
            else if (c == '"')
            {
                for (i++; i < line.Length && line[i] != '"'; i++)
                {
                    if (line[i] is '$' or '`')
                    {
                        return null;
                    }
                    if (line[i] == '\\' && i + 1 < line.Length && line[i + 1] is '$' or '`' or '"' or '\\')
                    {
                        i++;
                    }
                    word.Append(line[i]);
                }
                if (i == line.Length)
                {
                    return null;
                }
            }
            else if (c == '\\')
            {
                if (++i == line.Length)
                {
                    return null;
                }
                word.Append(line[i]);
            }
            else if ("&;|<>()$`*?[]{}~#!".Contains(c, StringComparison.Ordinal))
            {
                return null;
            }
            else
            {
                word.Append(c);
            }
        }
        if (inWord)
        {
            words.Add(word.ToString());
        }
        return words;
    }

    /// <summary>The quotes PowerShell reads as a single quote: the ASCII one and the typographic ones.</summary>
    private const string PowerShellQuotes = "'\u2018\u2019\u201A\u201B";

    /// <summary>A line's words as PowerShell hands them to a program it runs, or null where something in it would run,
    /// expand or end the line: in single quotes all is kept, two quotes one; bare, its operators and sigils are not.</summary>
    private static List<string>? PowerShellReads(string line)
    {
        List<string> words = [];
        StringBuilder word = new();
        bool inWord = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c is ' ' or '\t')
            {
                if (inWord)
                {
                    words.Add(word.ToString());
                    word.Clear();
                    inWord = false;
                }
                continue;
            }
            inWord = true;
            if (PowerShellQuotes.Contains(c, StringComparison.Ordinal))
            {
                for (i++; ; i++)
                {
                    if (i == line.Length)
                    {
                        return null;
                    }
                    if (PowerShellQuotes.Contains(line[i], StringComparison.Ordinal))
                    {
                        if (i + 1 < line.Length && PowerShellQuotes.Contains(line[i + 1], StringComparison.Ordinal))
                        {
                            word.Append(line[++i]);
                            continue;
                        }
                        break;
                    }
                    word.Append(line[i]);
                }
            }
            else if ("\"`$@&|;(){}<>,#".Contains(c, StringComparison.Ordinal))
            {
                return null;
            }
            else
            {
                word.Append(c);
            }
        }
        if (inWord)
        {
            words.Add(word.ToString());
        }
        return words;
    }

    /// <summary>A line's words as cmd runs it, or null where something in it would expand or end the command: a %NAME% is
    /// expanded inside quotes or out, outside them a caret keeps the next character and &amp;, |, &lt; and &gt; are
    /// operators; the program then splits what is left by the C runtime's rules.</summary>
    private static List<string>? CmdReads(string line)
    {
        int open = -1;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] != '%')
            {
                continue;
            }
            if (open >= 0 && i > open + 1 && line[(open + 1)..i].All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '(' or ')' or ' '))
            {
                return null;
            }
            open = i;
        }
        StringBuilder run = new();
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                quoted = !quoted;
            }
            else if (!quoted && c == '^')
            {
                if (++i == line.Length)
                {
                    return null;
                }
                c = line[i];
            }
            else if (!quoted && c is '&' or '|' or '<' or '>')
            {
                return null;
            }
            run.Append(c);
        }
        return WindowsCommandLineTests.Split(run.ToString());
    }
}
