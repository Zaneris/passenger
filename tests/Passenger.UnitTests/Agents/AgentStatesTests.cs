using Passenger.App.Agents;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Terminal;

namespace Passenger.UnitTests.Agents;

/// <summary>The agents found on a machine and what each holds of Passenger (<see cref="AgentStates"/>), over stand-in homes
/// alone: each agent's files lie where its maker says on each system, moved by its own variables; an agent is found by its
/// command, on the PATH or where its installer puts it, or its own folder, one saying nothing of another; the entry Settings › Agents gives reads back as connected, for
/// every folder or this one; a Passenger no longer there is told as stale; and a file that doesn't read is named.</summary>
public sealed class AgentStatesTests : IDisposable
{
    private readonly string home = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(home, recursive: true);

    private static AgentSurface Agent(string id) => AgentSurface.All.Single(a => a.Id == id);

    /// <summary>A machine of this home, of a system, with the variables and commands given.</summary>
    private AgentMachine Machine(AgentSystem system = AgentSystem.Linux, Dictionary<string, string>? variables = null, params string[] commands) =>
        new(system, home, name => variables?.GetValueOrDefault(name), name => commands.Contains(name) ? Path.Combine(home, "bin", name) : null);

    private string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>Antigravity found by its app's folder alone, and with its command there too.</summary>
    private (AgentState Folder, AgentState Command) Antigravity()
    {
        Directory.CreateDirectory(Path.Combine(home, ".gemini", "antigravity"));
        return (AgentStates.Of(Agent("antigravity"), Machine(), null), AgentStates.Of(Agent("antigravity"), Machine(AgentSystem.Linux, null, "agy"), null));
    }

    /// <summary>A Passenger that is there to run, and the setup Settings › Agents gives for it.</summary>
    private AgentSetup Setup(string? folder = null) => new(StandInProgram.Write(Path.Combine(home, "apps", "Passenger")), folder, ShellKind.Posix);

    [Fact]
    public void Each_agents_files_lie_where_its_maker_says_on_each_system() => Cases.Each(new (AgentSystem System, string Id, string[] Variable, string[] Expected)[]
    {
        (AgentSystem.MacOS, "claude-code", [], ["~", ".claude.json"]),
        (AgentSystem.Linux, "claude-code", ["CLAUDE_CONFIG_DIR", "/srv/claude"], ["/srv/claude", ".claude.json"]),
        (AgentSystem.MacOS, "claude-desktop", [], ["~", "Library", "Application Support", "Claude", "claude_desktop_config.json"]),
        (AgentSystem.Windows, "claude-desktop", [], ["~", "AppData", "Roaming", "Claude", "claude_desktop_config.json"]),
        (AgentSystem.Windows, "claude-desktop", ["APPDATA", "/profiles/me/Roaming"], ["/profiles/me/Roaming", "Claude", "claude_desktop_config.json"]),
        (AgentSystem.Linux, "claude-desktop", [], ["~", ".config", "Claude", "claude_desktop_config.json"]),
        (AgentSystem.Linux, "claude-desktop", ["XDG_CONFIG_HOME", "/xdg"], ["/xdg", "Claude", "claude_desktop_config.json"]),
        (AgentSystem.Windows, "codex", [], ["~", ".codex", "config.toml"]),
        (AgentSystem.Linux, "codex", ["CODEX_HOME", "/srv/codex"], ["/srv/codex", "config.toml"]),
        (AgentSystem.MacOS, "copilot", [], ["~", ".copilot", "mcp-config.json"]),
        (AgentSystem.Linux, "copilot", ["COPILOT_HOME", "/srv/copilot"], ["/srv/copilot", "mcp-config.json"]),
        (AgentSystem.MacOS, "antigravity", [], ["~", ".gemini", "config", "mcp_config.json"]),
        (AgentSystem.MacOS, "grok-build", [], ["~", ".cursor", "mcp.json"]),
        (AgentSystem.Windows, "grok-build-terminal", [], ["~", ".grok", "config.toml"]),
        (AgentSystem.Linux, "grok-build-terminal", ["GROK_HOME", "/srv/grok"], ["/srv/grok", "config.toml"]),
        (AgentSystem.Linux, "opencode", ["XDG_CONFIG_HOME", "/xdg"], ["~", ".config", "opencode", "opencode.json"]),
        (AgentSystem.MacOS, "pi", [], ["~", ".pi", "agent", "mcp.json"]),
        (AgentSystem.Linux, "pi", ["PI_CODING_AGENT_DIR", "/srv/pi"], ["/srv/pi", "mcp.json"]),
        (AgentSystem.Windows, "t3-code", [], ["~", ".t3", "userdata", "settings.json"]),
    }, row =>
    {
        AgentMachine machine = Machine(row.System, row.Variable is [string name, string value] ? new() { [name] = value } : null);
        string expected = Path.Combine([.. row.Expected.Select(part => part == "~" ? home : part)]);
        Assert.True(Agent(row.Id).Everywhere[0].Path(machine) == expected,
            $"{row.Id}'s file on {row.System} is looked for at {Agent(row.Id).Everywhere[0].Path(machine)}, not {expected} where its maker keeps it, so its state is read from nowhere");
    }, row => $"{row.Id} on {row.System}{(row.Variable.Length > 0 ? " with " + row.Variable[0] : string.Empty)}");

    [Fact]
    public void An_agent_is_found_by_its_command_or_its_own_folder_and_what_its_files_say_of_Passenger_is_read() => Cases.AllApart(() => new AgentStatesTests(),
        ("an agent is installed where its command is on the PATH or its own folder is there, one saying nothing of another", test =>
        {
            Directory.CreateDirectory(Path.Combine(test.home, ".codex"));
            Directory.CreateDirectory(Path.Combine(test.home, "Library", "Application Support", "Claude"));
            string[] found = [.. AgentStates.Read(test.Machine(AgentSystem.MacOS, null, "pi"), null).Where(a => a.Installed).Select(a => a.Surface.Id)];
            Assert.True(found.SequenceEqual(["claude-desktop", "codex", "pi"]),
                $"With Codex's folder, Claude Desktop's and Pi's command alone, the agents found are [{string.Join(", ", found)}]: an agent not installed is offered, or one installed is missed");
        }),
        ("an agent just installed is found where its maker's installer puts its command, though the PATH has none and it was never started", test =>
        {
            string ending = OperatingSystem.IsWindows() ? ".exe" : string.Empty;
            foreach ((string id, AgentSystem system, string[] at) in new (string, AgentSystem, string[])[]
            {
                ("antigravity", AgentSystem.Windows, ["AppData", "Local", "agy", "bin", "agy"]),
                ("antigravity", AgentSystem.MacOS, [".local", "bin", "agy"]),
                ("claude-code", AgentSystem.Windows, [".local", "bin", "claude"]),
                ("opencode", AgentSystem.Linux, [".opencode", "bin", "opencode"]),
            })
            {
                AgentMachine machine = test.Machine(system);
                string command = Path.Combine([test.home, .. at]) + ending;
                Directory.CreateDirectory(Path.GetDirectoryName(command)!);
                Assert.True(AgentStates.Of(Agent(id), machine, null) is { Installed: false }, $"{id} is said to be installed on {system} with its installer's folder empty");
                StandInProgram.Write(command);
                Assert.True(AgentStates.Of(Agent(id), machine, null) is { Installed: true } state && state.Program == command,
                    $"{id} on {system}, installed at {command} with a PATH that lacks its folder, isn't found, so a person who just installed it is never offered to connect it");
                File.Delete(command);
            }
        }),
        ("an agent's command on the PATH goes before the one in its installer's folder", test =>
        {
            StandInProgram.Write(Path.Combine(test.home, ".local", "bin", "claude" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)));
            Assert.Equal(Path.Combine(test.home, "bin", "claude"), AgentStates.Of(Agent("claude-code"), test.Machine(AgentSystem.MacOS, null, "claude"), null).Program);
        }),
        ("an agent offered while only its app's folder was there is offered once more as its command comes, and never again", test =>
        {
            (AgentState folder, AgentState command) = test.Antigravity();
            string[] offered = [AgentOffers.KeyOf(folder)];
            Assert.True(AgentOffers.Asks([], folder) && !AgentOffers.Asks(offered, folder), "Antigravity's app alone is offered not once");
            Assert.True(AgentOffers.Asks(offered, command), "agy just installed is not offered, as an offer named Antigravity's app before");
            offered = [.. offered, AgentOffers.KeyOf(command)];
            Assert.False(AgentOffers.Asks(offered, command) || AgentOffers.Asks(offered, folder), "agy, offered with its command, is offered again");
        }),
        ("an agent offered with its command from the start is not offered again, its command there or gone", test =>
        {
            (AgentState folder, AgentState command) = test.Antigravity();
            string[] offered = [AgentOffers.KeyOf(command)];
            Assert.True(!AgentOffers.Asks(offered, command) && !AgentOffers.Asks(offered, folder) && AgentOffers.Missing(offered, [folder]).Count == 0,
                "agy is offered again though its offer was answered");
        }),
        ("an offer kept by 0.5.12, by the id alone, stands where the command is there, and gives way to one that comes after a look without it", test =>
        {
            (AgentState folder, AgentState command) = test.Antigravity();
            string[] old = ["antigravity", "copilot"];
            Assert.True(!AgentOffers.Asks(old, command) && !AgentOffers.Asks(old, folder) && AgentOffers.Missing(old, [command]).Count == 0,
                "An update asks again of an agent the person has answered for");
            string[] looked = [.. old, .. AgentOffers.Missing(old, [folder])];
            Assert.True(AgentOffers.Asks(looked, command) && !AgentOffers.Asks(looked, folder), "agy, which came after a start that found Antigravity's app alone, is not offered");
            looked = [.. looked, AgentOffers.KeyOf(command)];
            Assert.True(!AgentOffers.Asks(looked, command) && AgentOffers.Missing(looked, [folder]).Count == 0, "agy, offered with its command, is offered again");
            test.Write(Path.Combine(test.home, ".copilot", "mcp-config.json"), new AgentSetup(Path.Combine(test.home, "old", "Passenger"), null, ShellKind.Posix).Copilot);
            Assert.True(AgentOffers.Asks(old, AgentStates.Of(Agent("copilot"), test.Machine(), null)), "An agent that starts a Passenger no longer there is not offered to be mended");
        }),
        ("the entry Settings › Agents gives each agent reads back as connected to this Passenger, for every folder", test =>
        {
            AgentSetup setup = test.Setup("/work/shop");
            AgentMachine machine = test.Machine(AgentSystem.MacOS);
            foreach (AgentSurface agent in AgentSurface.All)
            {
                foreach (Func<AgentSetup, string> entry in new[] { agent.Everywhere[0].Entry, agent.Everywhere[0].Later }.OfType<Func<AgentSetup, string>>())
                {
                    test.Write(agent.Everywhere[0].Path(machine), entry(setup));
                    AgentState state = AgentStates.Of(agent, machine, null);
                    Assert.True(state is { Connected: true, Unread.Count: 0, Everywhere: { Stands: true, Arguments: ["--mcp-attach", ..] } link } && link.Program == setup.Executable,
                        $"{agent.Id}'s file holding the setup Settings › Agents gives reads as {state.Everywhere}, so a connected {agent.Id} is offered again:\n{entry(setup)}");
                }
            }
            Assert.Equal("/work/shop", AgentStates.Of(Agent("claude-desktop"), machine, null).Everywhere?.Folder);
        }),
        ("an agent's own command's entry reads back: Claude Code's for every folder and its own for one folder alone, Codex's among other tables", test =>
        {
            AgentSetup setup = test.Setup();
            AgentMachine machine = test.Machine();
            string folder = Directory.CreateDirectory(Path.Combine(test.home, "src", "shop")).FullName;
            string served = $"{{ \"type\": \"stdio\", \"command\": {System.Text.Json.JsonSerializer.Serialize(setup.Executable)}, \"args\": [\"--mcp-attach\"], \"env\": {{}} }}";
            test.Write(Path.Combine(test.home, ".claude.json"), $"{{ \"numStartups\": 4, \"mcpServers\": {{ \"passenger\": {served} }}, \"projects\": {{}} }}");
            Assert.True(AgentStates.Of(Agent("claude-code"), machine, folder) is { Everywhere.Stands: true, Project: null });
            test.Write(Path.Combine(test.home, ".claude.json"),
                $"{{ \"projects\": {{ \"/elsewhere\": {{ \"mcpServers\": {{}} }}, {System.Text.Json.JsonSerializer.Serialize(folder)}: {{ \"mcpServers\": {{ \"passenger\": {served} }} }} }} }}");
            Assert.True(AgentStates.Of(Agent("claude-code"), machine, folder) is { Everywhere: null, Project.Stands: true, Connected: true },
                "Claude Code's entry for this folder alone, which claude mcp add writes by default, isn't read, so a person who ran Settings' command is asked to connect again");
            Assert.True(AgentStates.Of(Agent("claude-code"), machine, Path.Combine(test.home, "src", "other")) is { Connected: false });
            test.Write(Path.Combine(test.home, ".codex", "config.toml"),
                "model = \"gpt\"\n\n[mcp_servers.docs]\ncommand = \"npx\"\n\n[mcp_servers.\"passenger\"]\n# as codex mcp add wrote it\ncommand = '" + setup.Executable
                + "'\nargs = [\n  \"--mcp-attach\", # attach\n]\n\n[mcp_servers.passenger.env]\nA = \"b\"\n\n[features]\nx = true\n");
            Assert.True(AgentStates.Of(Agent("codex"), machine, null) is { Everywhere: { Stands: true, Arguments: ["--mcp-attach"] } });
        }),
        ("a project's own file connects the agents that read it for this folder alone", test =>
        {
            AgentSetup setup = test.Setup();
            AgentMachine machine = test.Machine();
            string folder = Directory.CreateDirectory(Path.Combine(test.home, "src", "shop")).FullName;
            test.Write(Path.Combine(folder, ".mcp.json"), setup.McpJson);
            test.Write(Path.Combine(folder, ".cursor", "mcp.json"), setup.GrokBuild);
            string[] connected = [.. AgentStates.Read(machine, folder).Where(a => a.Project is { Stands: true } && a.Everywhere is null).Select(a => a.Surface.Id)];
            Assert.True(connected.SequenceEqual(["claude-code", "copilot", "grok-build", "grok-build-terminal"]),
                $"A folder's .mcp.json and .cursor/mcp.json connect [{string.Join(", ", connected)}] for it, not the agents their makers say read them");
            Assert.DoesNotContain(AgentStates.Read(machine, Path.Combine(test.home, "src")), a => a.Connected);
        }),
        ("an entry naming a Passenger that is gone is stale, never connected", test =>
        {
            AgentSetup gone = new(Path.Combine(test.home, "old", "Passenger"), null, ShellKind.Posix);
            AgentMachine machine = test.Machine();
            test.Write(Path.Combine(test.home, ".copilot", "mcp-config.json"), gone.Copilot);
            AgentState state = AgentStates.Of(Agent("copilot"), machine, null);
            Assert.True(state is { Connected: false, Stale: [{ Stands: false } stale] } && stale.Program == gone.Executable,
                $"Copilot's entry naming a Passenger moved away reads as {state.Everywhere}, so the agent goes on starting a program that isn't there and no fix is offered");
        }),
        ("a file that doesn't read is named and nothing is said of it", test =>
        {
            AgentMachine machine = test.Machine();
            string json = test.Write(Path.Combine(test.home, ".copilot", "mcp-config.json"), "{ \"mcpServers\": { \"passenger\": ");
            string toml = test.Write(Path.Combine(test.home, ".codex", "config.toml"), "[mcp_servers]\npassenger = { command = \"/x/Passenger\" }\n");
            Assert.True(AgentStates.Of(Agent("copilot"), machine, null) is { Connected: false, Unread: [string unread] } && unread == json);
            Assert.True(AgentStates.Of(Agent("codex"), machine, null) is { Connected: false, Everywhere: null, Unread: [string inline] } && inline == toml,
                "Codex's entry written as an inline table, which Passenger doesn't change, isn't told as unread, so Connect would write a second entry beside it");
            test.Write(Path.Combine(test.home, ".config", "opencode", "opencode.jsonc"), "{\n  // servers\n  \"mcp\": { \"servers\": { \"docs\": { \"type\": \"remote\" }, }, },\n}\n");
            Assert.True(AgentStates.Of(Agent("opencode"), machine, null) is { Installed: true, Connected: false, Unread.Count: 0 },
                "OpenCode's JSONC, with its comments and trailing commas, is told as unread");
        }));

    [Fact]
    public void A_TOML_table_is_found_with_the_tables_under_it_and_its_strings_read() => Cases.All(
        ("a table runs from its header to the next that is no table under it", () =>
        {
            string text = "a = 1\n[mcp_servers.one]\ncommand = \"x\"\n[ mcp_servers . passenger ]\r\ncommand = \"C:\\\\Apps\\\\Passenger.exe\"\r\n[mcp_servers.passenger.env]\nK = \"v\"\n[other]\nb = 2\n";
            (int start, int end) = TomlTables.Find(text, "mcp_servers", "passenger") ?? default;
            Assert.Equal("[ mcp_servers . passenger ]\r\ncommand = \"C:\\\\Apps\\\\Passenger.exe\"\r\n[mcp_servers.passenger.env]\nK = \"v\"\n", text[start..end]);
            Assert.Equal("C:\\Apps\\Passenger.exe", TomlTables.Text(text[start..end], "command"));
            Assert.Null(TomlTables.Text(text[start..end], "K"));
            Assert.Null(TomlTables.Find(text, "mcp_servers", "pass"));
        }),
        ("a list's strings are read over its lines, a bracket in a string and a comment passed over", () =>
        {
            string table = "[t]\nargs = [\"--a]\", # one\n  'lit\\eral',\n]\ncommand = \"x\"\n";
            Assert.Equal(["--a]", "lit\\eral"], TomlTables.Texts(table, "args"));
            Assert.Null(TomlTables.Texts(table, "command"));
        }),
        ("an entry written inline or by dotted keys is told as written otherwise", () =>
        {
            Assert.True(TomlTables.WrittenOtherwise("[mcp_servers]\npassenger = { command = \"x\" }\n", "mcp_servers", "passenger"));
            Assert.True(TomlTables.WrittenOtherwise("mcp_servers.passenger.command = \"x\"\n[b]\n", "mcp_servers", "passenger"));
            Assert.False(TomlTables.WrittenOtherwise("[mcp_servers]\n[mcp_servers.passenger]\ncommand = \"x\"\n[mcp_servers.other]\npassenger = 1\n", "mcp_servers", "passenger"));
        }));
}
