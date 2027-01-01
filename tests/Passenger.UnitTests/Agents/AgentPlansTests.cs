using Passenger.App.Agents;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Terminal;

namespace Passenger.UnitTests.Agents;

/// <summary>What connecting and disconnecting an agent would do (<see cref="AgentPlans"/>), over stand-in homes alone: an
/// agent's own command where it has one and its command is there, with the words its maker documents; else its file, which
/// gains Passenger's entry as Settings › Agents writes it and keeps every other character, and loses that entry alone on
/// Disconnect; a file that doesn't read, or one whose shape can't be told, left as it is, saying why; a Passenger that is
/// gone taken out before this one goes in; and an agent whose version decides its entry asked it only by the plan a click
/// runs.</summary>
public sealed class AgentPlansTests : IDisposable
{
    private readonly string home = PathNames.Canonical(Directory.CreateTempSubdirectory("passenger-unit-").FullName);

    public void Dispose() => Directory.Delete(home, recursive: true);

    private static AgentSurface Agent(string id) => AgentSurface.All.Single(a => a.Id == id);

    private AgentMachine Machine(params string[] commands) =>
        new(AgentSystem.Linux, home, _ => null, name => commands.Contains(name) ? Path.Combine(home, "bin", name) : null);

    private string Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private AgentSetup Setup(string? folder = null) => new(StandInProgram.Write(Path.Combine(home, "apps", "Passenger")), folder, ShellKind.Posix);

    /// <summary>The plan that connects an agent for every folder, as found on the machine now.</summary>
    private (AgentPlan? Plan, Words? Refused) Connect(string id, AgentMachine machine, AgentSetup setup, AgentScope scope = AgentScope.Everywhere, string? folder = null,
        AgentVersion? told = null) => AgentPlans.Connect(AgentStates.Of(Agent(id), machine, folder), machine, setup, scope, folder, told);

    /// <summary>A path in the test's home as a person is shown it, from ~.</summary>
    private string Shown(string path) => "~" + path[home.Length..];

    [Fact]
    public void Connecting_an_agent_runs_its_own_command_or_changes_its_file_and_only_Passengers_entry() => Cases.AllApart(() => new AgentPlansTests(),
        ("an agent with a command of its own that writes the whole setup is connected by it, run in the home", test =>
        {
            AgentSetup setup = test.Setup();
            string[] serving = ["--", setup.Executable, "--mcp-attach"];
            foreach ((string id, string command, string[] words) in new (string, string, string[])[]
            {
                ("claude-code", "claude", ["mcp", "add", "--scope", "user", "passenger", .. serving]),
                ("copilot", "copilot", ["mcp", "add", "--timeout", "600000", "passenger", .. serving]),
                ("grok-build-terminal", "grok", ["mcp", "add", "passenger", .. serving]),
                ("pi", "pi", ["mcp", "add", "passenger", "--exposure", "direct", .. serving]),
            })
            {
                AgentPlan? plan = test.Connect(id, test.Machine(command), setup).Plan;
                Assert.True(plan is { File: null, Commands: [[..] ran] } && plan.Folder == test.home && ran.SequenceEqual([Path.Combine(test.home, "bin", command), .. words]),
                    $"Connect runs [{string.Join("] [", plan?.Commands.Select(c => string.Join(' ', c)) ?? [])}] for {id}, not {command} {string.Join(' ', words)} as its maker documents");
            }
            AgentSetup plain = new("/opt/Passenger", null, ShellKind.Posix);
            foreach ((string id, string line) in new[] { ("claude-code", plain.ClaudeCode), ("copilot", plain.CopilotCli), ("grok-build-terminal", plain.GrokBuildTerminal), ("pi", plain.Pi) })
            {
                string[] run = [Agent(id).Command!, .. Agent(id).Adds!(plain).Where(word => word is not ("--scope" or "user"))];
                Assert.True(line.Split(' ').SequenceEqual(run), $"Connect runs {string.Join(' ', run)} for {id}, another command than Settings › Agents gives to copy: {line}");
            }
        }),
        ("a file gains Passenger's entry as Settings › Agents gives it, keeps every other line, and loses that entry alone again", test =>
        {
            AgentSetup setup = test.Setup("/work/shop");
            AgentMachine machine = test.Machine();
            foreach ((string id, string had, string? left) in new (string, string, string?)[]
            {
                ("claude-desktop", "{\n    // my servers\n    \"mcpServers\": {\n        \"docs\": { \"command\": \"npx\", \"args\": [\"-y\", \"docs\"] }\n    },\n    \"theme\": \"dark\"\n}\n", null),
                ("copilot", "{\r\n  \"mcpServers\": {\r\n    \"a\": { \"type\": \"http\", \"url\": \"https://a\" },\r\n  },\r\n}\r\n", null),
                ("antigravity", "{ \"mcpServers\": {} }", null),
                ("t3-code", "{\n  \"theme\": \"dark\"\n}\n", "{\n  \"theme\": \"dark\",\n  \"mcpServers\": {}\n}\n"),
                ("codex", "model = \"gpt\"\n\n[mcp_servers.docs]\ncommand = \"npx\" # docs\n\n[features]\nfast = true\n", null),
                ("opencode", "{\n  \"$schema\": \"https://opencode.ai/config.json\",\n  \"mcp\": {\n    \"servers\": {\n      \"docs\": { \"type\": \"remote\", \"url\": \"https://d\" },\n    },\n  },\n}\n", null),
                ("opencode", "{\n  \"mcp\": {\n    \"docs\": { \"type\": \"remote\", \"url\": \"https://d\", \"enabled\": true }\n  }\n}\n", null),
            })
            {
                AgentSurface agent = Agent(id);
                string file = test.Write(agent.Everywhere[0].Path(machine), had);
                (AgentPlan? plan, Words? refused) = test.Connect(id, machine, setup);
                if (plan is not { Commands.Count: 0, Text: { } text, Change: { } change } || plan.File != file)
                {
                    Assert.Fail($"{id} is not connected by its file {file}: {refused?.English}");
                    return;
                }
                Assert.Equal(text, change(had).Text);
                File.WriteAllText(file, text);
                AgentState state = AgentStates.Of(agent, machine, null);
                Assert.True(state is { Connected: true, Unread.Count: 0, Everywhere: { } link } && link.Program == setup.Executable,
                    $"{id}'s file after Connect doesn't name this Passenger, so the agent starts none:\n{text}");
                Assert.True(Lines(had).Length == 1 || Lines(had).All(line => text.Contains(line.TrimEnd(), StringComparison.Ordinal)),
                    $"Connect changed a line of {id}'s file that is not Passenger's entry:\n{had}\nbecame\n{text}");
                string? leave = AgentPlans.Disconnect(state, machine, AgentScope.Everywhere, null).Plan?.Text;
                Assert.True(leave == (left ?? had), $"Disconnect leaves {id}'s file other than it was before Connect:\n{leave}\nwas\n{had}");
            }
        }),
        ("a project's file is made with the setup itself, and an entry there is written over", test =>
        {
            AgentSetup setup = test.Setup();
            AgentMachine machine = test.Machine();
            string folder = Directory.CreateDirectory(Path.Combine(test.home, "src", "shop")).FullName;
            foreach ((string id, string file, string text) in new[]
            {
                ("claude-code", ".mcp.json", setup.McpJson), ("grok-build", Path.Combine(".cursor", "mcp.json"), setup.GrokBuild),
                ("antigravity", Path.Combine(".agents", "mcp_config.json"), setup.Antigravity), ("codex", Path.Combine(".codex", "config.toml"), setup.CodexToml),
            })
            {
                AgentPlan? plan = test.Connect(id, machine, setup, AgentScope.Project, folder).Plan;
                Assert.True(plan is { InProject: true } && plan.File == Path.Combine(folder, file) && plan.Text == text + "\n", $"{id}'s project file is not made as Settings › Agents gives it:\n{plan?.Text}");
            }
            AgentSetup moved = new(Path.Combine(test.home, "old", "Passenger"), null, ShellKind.Posix);
            test.Write(Path.Combine(folder, ".mcp.json"), moved.McpJson + "\n");
            Assert.True(AgentStates.Of(Agent("copilot"), machine, folder) is { Connected: false, Stale.Count: 1 });
            test.Write(Path.Combine(folder, ".mcp.json"), test.Connect("copilot", machine, setup, AgentScope.Project, folder).Plan?.Text ?? string.Empty);
            Assert.True(AgentStates.Of(Agent("copilot"), machine, folder) is { Connected: true, Stale.Count: 0, Project: { } fixedLink } && fixedLink.Program == setup.Executable,
                "A project's file naming a Passenger that is gone is not written over with this one");
            Assert.True(test.Connect("pi", machine, setup, AgentScope.Project, folder) is (null, null) && !AgentPlans.Project(Agent("pi")) && !AgentPlans.Everywhere(Agent("grok-build")));
        }),
        ("a Passenger that is gone is taken out by the agent's own command before this one is added", test =>
        {
            AgentSetup setup = test.Setup();
            AgentMachine machine = test.Machine("claude");
            test.Write(Path.Combine(test.home, ".claude.json"), "{ \"mcpServers\": { \"passenger\": { \"command\": \"/old/Passenger\", \"args\": [\"--mcp-attach\"] } } }");
            AgentPlan? plan = test.Connect("claude-code", machine, setup).Plan;
            Assert.True(plan is { Commands: [[_, "mcp", "remove", "passenger"], [_, "mcp", "add", ..]] },
                "claude mcp add fails where a server of the name is there, so a Passenger that moved is never fixed");
            AgentPlan? leave = AgentPlans.Disconnect(AgentStates.Of(Agent("claude-code"), machine, null), machine, AgentScope.Everywhere, null).Plan;
            Assert.True(leave is { File: null, Commands: [[_, "mcp", "remove", "passenger"]] });
            Assert.True(AgentPlans.Disconnect(AgentStates.Of(Agent("claude-code"), test.Machine(), null), test.Machine(), AgentScope.Everywhere, null) is (null, { }),
                "Without its command, Claude Code's own file is changed in place, which only Claude Code writes");
        }),
        ("a file that doesn't read, a shape that can't be told and an agent that never ran are refused, the file as it was", test =>
        {
            AgentSetup setup = test.Setup();
            AgentMachine machine = test.Machine("codex", "pi");
            Assert.Equal("Codex hasn't made its settings folder yet: start it once, then connect it", test.Connect("codex", machine, setup).Refused?.English);
            string broken = test.Write(Path.Combine(test.home, ".gemini", "config", "mcp_config.json"), "{ \"mcpServers\": [");
            Assert.StartsWith($"{test.Shown(broken)} is left as it is: it does not read as JSON", test.Connect("antigravity", machine, setup).Refused?.English);
            string inline = test.Write(Path.Combine(test.home, ".codex", "config.toml"), "[mcp_servers]\npassenger = { command = \"/x\" }\n");
            Assert.Equal($"{test.Shown(inline)} is left as it is: it names Passenger in an inline table or by dotted keys, which Passenger doesn't change", test.Connect("codex", machine, setup).Refused?.English);
            string untold = test.Write(Path.Combine(test.home, ".config", "opencode", "opencode.json"), "{ \"model\": \"m\" }");
            Assert.Equal($"Passenger can't tell which version of OpenCode reads {test.Shown(untold)}: copy the setup for your version below", test.Connect("opencode", machine, setup).Refused?.English);
            Assert.Equal("Claude Desktop works in one folder at a time: open the folder first", test.Connect("claude-desktop", machine, setup).Refused?.English);
            Assert.Equal("Only Pi's own command changes its settings, and pi isn't on the PATH", test.Connect("pi", test.Machine(), setup).Refused?.English);
        }),
        ("an agent whose version decides its entry is asked it only by the plan a click runs, and written as that version reads", test =>
        {
            AgentSetup setup = test.Setup();
            AgentMachine machine = test.Machine("opencode");
            string had = "{ \"model\": \"m\" }";
            string file = test.Write(Path.Combine(test.home, ".config", "opencode", "opencode.json"), had);
            (AgentPlan? asks, Words? refused) = test.Connect("opencode", machine, setup);
            if (asks is not { Text: null, Change: null, Commands.Count: 0, Told: { } told, Asks: [{ } program, "--version"] } || asks.File != file || asks.FileShown != test.Shown(file))
            {
                Assert.Fail($"OpenCode found by its command, its file telling no version, is not connected by asking opencode --version at the click: {refused?.English}");
                return;
            }
            Assert.True(program == Path.Combine(test.home, "bin", "opencode") && asks.Folder == test.home, $"The version is asked of {program} in {asks.Folder}, not the command found, in the home");
            foreach ((int major, string entry) in new[] { (0, setup.OpenCode), (1, setup.OpenCode), (2, setup.OpenCode2), (3, setup.OpenCode2) })
            {
                AgentPlan? plan = told(new(major)).Plan;
                Assert.True(plan is { Asks: null, Shown: { } shown } && shown == entry && plan.Text == AgentConfigs.With(had, EntryShape.OpenCode, entry).Text,
                    $"OpenCode {major} is not written the entry Settings › Agents gives for it:\n{plan?.Text}");
                Assert.True(test.Connect("opencode", machine, setup, told: new(major)).Plan is { Asks: null } after && after.Text == plan?.Text, "A listing after the answer asks the version again");
            }
            string untold = $"Passenger can't tell which version of OpenCode reads {test.Shown(file)}: copy the setup for your version below";
            Assert.Equal(untold, told(new(null)).Refused?.English);
            Assert.Equal(untold, test.Connect("opencode", machine, setup, told: new(null)).Refused?.English);
            string folder = Directory.CreateDirectory(Path.Combine(test.home, "src", "shop")).FullName;
            Assert.True(test.Connect("opencode", machine, setup, AgentScope.Project, folder).Plan is { Asks: [_, "--version"], InProject: true, FileShown: "opencode.json" },
                "A project's opencode.json, not there yet, is made without asking which version reads it");
            test.Write(file, "{\n  \"mcp\": {\n    \"servers\": {\n      \"docs\": { \"type\": \"remote\", \"url\": \"https://d\" },\n    },\n  },\n}\n");
            Assert.True(test.Connect("opencode", machine, setup).Plan is { Asks: null, Shown: { } later } && later == setup.OpenCode2, "A file that shows its version's shape still asks the command");
            foreach ((string said, int? major) in new (string, int?)[]
            {
                ("1.14.3\n", 1), ("opencode v2.0.1", 2), ("0.15.2", 0), ("v10.0.0-beta.1\r\n", 10), ("unknown", null), (string.Empty, null), ("build 20261208", null), ("2", null),
            })
            {
                Assert.True(AgentPlans.MajorIn(said) == major, $"\"{said}\" reads as version {AgentPlans.MajorIn(said)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}");
            }
        }),
        ("a path is shown from the open folder, from ~ in the person's home, and anywhere else whole", test =>
        {
            string home = OperatingSystem.IsWindows() ? "C:\\Users\\ada" : "/Users/ada";
            AgentMachine machine = new(AgentSystem.MacOS, home, _ => null, _ => null);
            string folder = Path.Combine(home, "src", "shop");
            string outside = OperatingSystem.IsWindows() ? "D:\\Apps\\Passenger\\Passenger.exe" : "/Applications/Passenger.app/Contents/MacOS/Passenger";
            Assert.Equal(Path.Combine("~", ".codex", "config.toml"), machine.Shown(Agent("codex").Everywhere[0].Path(machine), folder));
            Assert.Equal(Path.Combine("~", "Library", "Application Support", "Claude", "claude_desktop_config.json"), machine.Shown(Agent("claude-desktop").Everywhere[0].Path(machine), null));
            Assert.Equal(".mcp.json", machine.Shown(Path.Combine(folder, ".mcp.json"), folder));
            Assert.Equal(Path.Combine("~", "src", "shop", ".mcp.json"), machine.Shown(Path.Combine(folder, ".mcp.json"), null));
            Assert.Equal(outside, machine.Shown(outside, folder));
        }),
        ("a Windows path is written as JSON and TOML escape it and read back whole", test =>
        {
            AgentSetup setup = new("C:\\Users\\O'Brien\\R&D \"x\"\\Passenger.exe", "C:\\src\\shop", ShellKind.PowerShell);
            foreach (AgentSurface agent in AgentSurface.All.Where(a => a.Everywhere[0].Entry is not null))
            {
                AgentFile file = agent.Everywhere[0];
                string? text = AgentConfigs.With(file.Shape == EntryShape.Toml ? "[a]\nb = 1\n" : "{ \"a\": 1 }", file.Shape, (file.Later ?? file.Entry!)(setup)).Text;
                string path = test.Write(file.Path(test.Machine()), text ?? string.Empty);
                Assert.True(AgentStates.Of(agent, test.Machine(), null).Everywhere?.Program == setup.Executable, $"{agent.Id} reads another program than {setup.Executable} from\n{text}");
                File.Delete(path);
            }
        }));

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Passenger's table in a TOML file is changed or taken out alone: an array of tables behind it, and the comment over the next table, are the person's (#4162).</summary>
    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public void A_TOML_files_other_tables_and_comments_stand_as_the_entry_is_changed_or_taken_out(string eol)
    {
        const string Before = "model = \"x\"\n\n", Own = "[mcp_servers.passenger]\ncommand = \"/old/Passenger\"\nargs = [\"--mcp-attach\"]\n\n[mcp_servers.passenger.env]\n# of ours\nK = \"v\"\n",
            Skills = "[[skills.config]]\npath = \"/home/me/SKILL.md\"\nenabled = false\n", Next = "\n# The staging database, needs the VPN\n[mcp_servers.db]\ncommand = \"db-mcp\"\n", Last = "\n# the end\n";
        foreach (string after in new[] { Skills, Skills + Next, Next[1..], Next[1..] + Last, Last[1..], Next[1..] + "\n" + Skills })
        {
            string text = (Before + Own + "\n" + after).ReplaceLineEndings(eol);
            (string? without, _) = AgentConfigs.Without(text, EntryShape.Toml);
            Assert.Equal((Before + after).ReplaceLineEndings(eol), without);
            (string? with, _) = AgentConfigs.With(text, EntryShape.Toml, "[mcp_servers.passenger]\ncommand = \"/new/Passenger\"");
            Assert.Equal((Before + "[mcp_servers.passenger]\ncommand = \"/new/Passenger\"\n\n" + after).ReplaceLineEndings(eol), with);
        }
        Assert.Equal(Before.TrimEnd().ReplaceLineEndings(eol) + eol, AgentConfigs.Without((Before + Own).ReplaceLineEndings(eol), EntryShape.Toml).Text);
    }
}
