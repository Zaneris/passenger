using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Agents;
using Passenger.App.Mcp;
using Passenger.App.Settings;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Passenger connecting the agents installed on the machine, against a stand-in home of the test's own holding
/// each agent's folder, file or command, never the person's: Settings' Agents page lists those found with what each holds
/// of Passenger, Connect asks first showing what it writes or runs, writes Passenger's entry alone or runs the agent's own
/// command, and Disconnect takes the entry out; OpenCode, whose two versions read one file in two shapes, is asked its
/// version only at the click; a trusted folder with projects offers once the agents installed and not connected, what
/// Connect changes folded, which only the person answers, and Don't Ask Again holds for the state.</summary>
public sealed class AgentsConnectTests
{
    [AvaloniaFact]
    public void Passenger_finds_the_agents_installed_and_connects_them_as_the_person_says()
    {
        string? runs = Environment.GetEnvironmentVariable(AgentMachine.HomeVariable);
        try
        {
            Flow.Step(nameof(Settings_lists_the_agents_found_and_Connect_asks_first_then_writes_Passengers_entry_alone_or_runs_the_agents_own_command),
                Settings_lists_the_agents_found_and_Connect_asks_first_then_writes_Passengers_entry_alone_or_runs_the_agents_own_command);
            OpenWindows.CloseAll();
            Flow.Step(nameof(OpenCode_is_asked_its_version_only_at_the_click_and_connected_in_that_versions_shape),
                OpenCode_is_asked_its_version_only_at_the_click_and_connected_in_that_versions_shape);
            OpenWindows.CloseAll();
            Flow.Step(nameof(A_trusted_folder_with_projects_offers_once_the_agents_installed_and_not_connected_and_Dont_Ask_Again_holds),
                A_trusted_folder_with_projects_offers_once_the_agents_installed_and_not_connected_and_Dont_Ask_Again_holds);
            OpenWindows.CloseAll();
            Flow.Step(nameof(A_rule_in_an_agent_that_blocked_a_tool_by_its_name_of_before_is_named_and_written_anew_as_the_person_says),
                A_rule_in_an_agent_that_blocked_a_tool_by_its_name_of_before_is_named_and_written_anew_as_the_person_says);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AgentMachine.HomeVariable, runs);
        }
    }

    private void Settings_lists_the_agents_found_and_Connect_asks_first_then_writes_Passengers_entry_alone_or_runs_the_agents_own_command()
    {
        string home = Home();
        string had = "model = \"gpt\"\n\n[mcp_servers.docs]\ncommand = \"npx\" # the docs\n";
        string toml = TestFolders.Write(home, Path.Combine(".codex", "config.toml"), had);
        Directory.CreateDirectory(Path.Combine(home, ".copilot"));
        string ran = StandIn(home, "copilot");
        string folder = TestFolders.Create("agents-shop-");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        AgentSetup setup = AgentSetup.Here(window.Folder, window.Settings.TerminalShell);
        SettingsDialog dialog = DialogButtonsTests.Check(window.ShowSettings());
        try
        {
            dialog.Page = SettingsDialog.AgentsPage;
            Said(dialog, "codex", "Installed, not connected");
            Assert.Equal(["codex", "copilot"], dialog.AgentRows.Keys.Order(StringComparer.Ordinal));

            int listed = dialog.AgentsListed;
            Ui.Click(dialog.AgentRows["codex"].Connect!, settle: false);
            ConfirmDialog asked = Asked(dialog);
            Assert.True(Words(asked).Contains(Path.Combine("~", ".codex", "config.toml"), StringComparison.Ordinal) && Code(asked) == setup.CodexToml,
                $"Connect was to show the file it changes and the entry it writes before writing it; it asked: {Words(asked)}\n{Code(asked)}");
            Assert.Equal(AgentConnector.PersonsAlone.Shown, AgentAsks.Input(() => Ui.ClickButton(asked, "Connect")));
            Assert.True(File.ReadAllText(toml) == had, "An agent's own input into the question connected an agent");
            Ui.ClickButton(asked, "Connect");
            Listed(dialog, ref listed);
            Said(dialog, "codex", "Connected for every folder");
            Assert.Equal(had + "\n" + setup.CodexToml + "\n", File.ReadAllText(toml));

            Ui.Click(dialog.AgentRows["codex"].Disconnect!, settle: false);
            Ui.ClickButton(Asked(dialog), "Disconnect");
            Listed(dialog, ref listed);
            Said(dialog, "codex", "Installed, not connected");
            Assert.Equal(had, File.ReadAllText(toml));

            Ui.Click(dialog.AgentRows["copilot"].Connect!, settle: false);
            asked = Asked(dialog);
            Assert.Contains("mcp add --timeout 600000 passenger -- ", Code(asked), StringComparison.Ordinal);
            Ui.ClickButton(asked, "Connect");
            Listed(dialog, ref listed);
            Assert.True(File.Exists(ran), "Connect did not run GitHub Copilot's own command");
            Assert.Equal(["mcp", "add", "--timeout", "600000", "passenger", "--", setup.Executable, "--mcp-attach"], File.ReadAllLines(ran));

            Ui.Click(dialog.AgentRows["copilot"].ConnectForProject!, settle: false);
            asked = Asked(dialog);
            Assert.Contains(".mcp.json", Words(asked), StringComparison.Ordinal);
            Ui.ClickButton(asked, "Connect");
            Listed(dialog, ref listed);
            Said(dialog, "copilot", "Connected for this project");
            Assert.Equal(setup.McpJson, File.ReadAllText(Path.Combine(window.Folder!, ".mcp.json")).ReplaceLineEndings("\n").TrimEnd('\n'));
        }
        finally
        {
            dialog.Close();
            window.Close();
        }
    }

    private void OpenCode_is_asked_its_version_only_at_the_click_and_connected_in_that_versions_shape()
    {
        foreach ((string says, bool? later) in new (string, bool?)[] { ("1.14.3", false), ("opencode v2.0.1", true), ("no version said", null) })
        {
            string home = Home();
            string file = Path.Combine(Directory.CreateDirectory(Path.Combine(home, ".config", "opencode")).FullName, "opencode.json");
            string ran = StandIn(home, "opencode", says);
            MainWindow window = Ui.OpenFolder(TestFolders.Create("agents-shop-"), languageServer: false);
            AgentSetup setup = AgentSetup.Here(window.Folder, window.Settings.TerminalShell);
            SettingsDialog dialog = window.ShowSettings();
            try
            {
                dialog.Page = SettingsDialog.AgentsPage;
                Said(dialog, "opencode", "Installed, not connected");
                Assert.True(dialog.AgentRows["opencode"].Connect is { IsEffectivelyEnabled: true } && !File.Exists(ran),
                    $"Listing the agents {(File.Exists(ran) ? "ran OpenCode's command" : "left Connect greyed though OpenCode's command can say its version")} (it answers \"{says}\")");
                int listed = dialog.AgentsListed;
                Ui.Click(dialog.AgentRows["opencode"].Connect!, settle: false);
                if (later is { } newer)
                {
                    string entry = newer ? setup.OpenCode2 : setup.OpenCode;
                    ConfirmDialog asked = Asked(dialog);
                    Assert.True(File.ReadAllLines(ran) is ["--version"] && Code(asked) == entry,
                        $"OpenCode answering \"{says}\" was to be asked its version and shown that version's entry; it was run with [{string.Join(' ', File.ReadAllLines(ran))}] and shown\n{Code(asked)}");
                    Ui.ClickButton(asked, "Connect");
                    Listed(dialog, ref listed);
                    Said(dialog, "opencode", "Connected for every folder");
                    Assert.Equal(entry, File.ReadAllText(file).ReplaceLineEndings("\n").TrimEnd('\n'));
                    continue;
                }
                Listed(dialog, ref listed);
                string[] said = [.. dialog.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text ?? string.Empty).Where(t => t.StartsWith("OpenCode was not changed: ", StringComparison.Ordinal))];
                Assert.True(said is [{ } why] && why.Contains("--version didn't say which version of OpenCode is installed", StringComparison.Ordinal) && !File.Exists(file)
                    && dialog.AgentRows["opencode"].Connect is { IsEffectivelyEnabled: false } && !dialog.OwnedWindows.OfType<ConfirmDialog>().Any(),
                    $"An answer naming no version was to write nothing, say so and leave Connect greyed; Settings says [{string.Join(" | ", said)}]");
            }
            finally
            {
                dialog.Close();
                window.Close();
            }
        }
    }

    /// <summary>A rule of the person's own in an agent that blocked a tool by a name it no longer has blocks nothing (#4296): a bar
    /// names it as the window opens the folder, for every folder's settings and the project's alike, hidden by Hide in every
    /// window until another such rule comes, while Settings goes on saying it; written anew only as the person says, each
    /// file's change shown first, and a project's an Undo away.</summary>
    private void A_rule_in_an_agent_that_blocked_a_tool_by_its_name_of_before_is_named_and_written_anew_as_the_person_says()
    {
        string home = Home();
        string own = TestFolders.Write(home, Path.Combine(".claude", "settings.json"), "{\n  \"permissions\": {\n    \"deny\": [\n      \"Bash(rm *)\",\n      \"mcp__passenger__vcs_commit\"\n    ]\n  }\n}\n");
        string folder = TestFolders.Create("agents-rules-");
        string project = TestFolders.Write(folder, Path.Combine(".claude", "settings.json"), "{ \"permissions\": { \"deny\": [\"mcp__passenger__container_exec\"] } }\n");
        (string Own, string Project) had = (File.ReadAllText(own), File.ReadAllText(project));
        string state = TestFolders.Create("agents-rules-state-");

        MainWindow first = Kept(state, folder);
        string? said = Rules(first).Said;
        Assert.True(said is not null && said.Contains("mcp__passenger__vcs_commit", StringComparison.Ordinal) && said.Contains("mcp__passenger__container_exec", StringComparison.Ordinal)
            && !said.Contains("Bash", StringComparison.Ordinal), $"The bar over the rules that block nothing now says: {said}");
        Ui.ClickButton(Rules(first), WindowWords.HideBanner.Shown);
        Assert.Null(Rules(first).Said);
        first.Close();

        MainWindow second = Kept(state, folder);
        Assert.True(Rules(second).Said is null, "The bar, hidden, came back in another window");
        SettingsDialog dialog = DialogButtonsTests.Check(second.ShowSettings());
        dialog.Page = SettingsDialog.AgentsPage;
        Ui.WaitFor(() => dialog.AgentRows.ContainsKey("claude-code"), "Claude Code among the agents in Settings");
        int listed = dialog.AgentsListed;
        Ui.Click(dialog.AgentRows["claude-code"].WriteRules!, settle: false);
        ConfirmDialog asked = DialogButtonsTests.Check(Asked(dialog));
        string code = Words(asked).Replace($"{TrimmedTip.PartBreak}", string.Empty, StringComparison.Ordinal);
        Assert.True(code.Contains(Path.Combine("~", ".claude", "settings.json"), StringComparison.Ordinal) && code.Contains("- mcp__passenger__vcs_commit\n+ mcp__passenger__git_commit", StringComparison.Ordinal)
            && code.Contains("- mcp__passenger__container_exec\n+ mcp__passenger__container_act", StringComparison.Ordinal), $"The question shows the change as:\n{code}");
        Assert.Equal(AgentConnector.PersonsAlone.Shown, AgentAsks.Input(() => Ui.ClickButton(asked, AgentWords.WriteAnew.Shown)));
        Assert.Equal(had, (File.ReadAllText(own), File.ReadAllText(project)));
        Ui.ClickButton(asked, AgentWords.WriteAnew.Shown);
        Listed(dialog, ref listed);
        Assert.Equal((had.Own.Replace("vcs_commit", McpTools.GitCommit, StringComparison.Ordinal), had.Project.Replace("container_exec", McpTools.ContainerAct, StringComparison.Ordinal)),
            (File.ReadAllText(own), File.ReadAllText(project)));
        Assert.Null(dialog.AgentRows["claude-code"].WriteRules);
        dialog.Close();
        // Undo of files not open asks the person first.
        second.Confirm = (_, _, _) => Task.FromResult(true);
        Assert.True(second.Perform(Passenger.Editor.EditorActions.Undo), $"Undo did not run: {second.Status}");
        Ui.WaitFor(() => File.ReadAllText(project) == had.Project, "Undo to take back the project's rules written anew");

        // Another rule than the one hidden brings the bar back, which writes it anew itself.
        File.WriteAllText(own, had.Own.Replace("vcs_commit", "rename", StringComparison.Ordinal));
        MainWindow third = Kept(state, folder);
        Assert.Contains("mcp__passenger__rename", Rules(third).Said, StringComparison.Ordinal);
        Ui.ClickButton(Rules(third), AgentWords.WriteRulesAnew.Shown);
        Ui.WaitFor(() => third.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), "the question before the rules are written anew");
        Ui.ClickButton(third.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible), AgentWords.WriteAnew.Shown);
        Ui.WaitFor(() => Rules(third).Said is null, () => $"the bar to go once the rules are written anew: {Rules(third).Said}");
        Assert.Contains("mcp__passenger__code_rename", File.ReadAllText(own), StringComparison.Ordinal);

        static Banner Rules(MainWindow window)
        {
            Ui.WaitFor(() => window.AgentRulesRead.IsCompleted, "the window's look at the agents' rules");
            Ui.Settle();
            return window.FindControl<Banner>("AgentRulesBanner")!;
        }
    }

    private void A_trusted_folder_with_projects_offers_once_the_agents_installed_and_not_connected_and_Dont_Ask_Again_holds()
    {
        string home = Home();
        string toml = Path.Combine(Directory.CreateDirectory(Path.Combine(home, ".codex")).FullName, "config.toml");
        string t3 = TestFolders.Write(home, Path.Combine(".t3", "userdata", "settings.json"), "{\n  \"theme\": \"dark\"\n}\n");
        Directory.CreateDirectory(Path.Combine(home, ".gemini", "antigravity"));
        TestFolders.Write(home, Path.Combine(".gemini", "config", "mcp_config.json"), new AgentSetup(Product.Program, null, ShellKind.Posix).Antigravity);
        string ran = StandIn(home, "pi");
        string openCode = Path.Combine(Directory.CreateDirectory(Path.Combine(home, ".config", "opencode")).FullName, "opencode.json");
        string asksVersion = StandIn(home, "opencode", "2.0.1");
        string state = TestFolders.Create("agents-state-");

        MainWindow plain = Kept(state, TestFolders.Create("agents-notes-"));
        Assert.True(plain.AgentsOffered is null, "A folder with no project was offered agents to connect");
        plain.Close();

        MainWindow first = Kept(state, Project());
        AgentsFoundDialog asked = Offered(first);
        Assert.True(asked.Offered.SequenceEqual(["codex", "opencode", "pi", "t3-code"]) && !File.Exists(asksVersion),
            $"The offer names [{string.Join(", ", asked.Offered)}], not the agents installed and not connected: Codex, OpenCode, Pi and T3 Code, Antigravity being connected"
            + (File.Exists(asksVersion) ? "; and looking for them ran OpenCode's command" : string.Empty));
        Assert.False(asked.IsActive, "The offer took the keys from what the person was doing");
        Assert.DoesNotContain(asked.GetVisualDescendants().OfType<Button>(), b => b.IsDefault);
        Assert.Equal(AgentConnector.PersonsAlone.Shown, AgentAsks.Input(() => Ui.Click(asked.Connect)));
        Assert.True(first.AgentsOffered == asked && !File.Exists(toml), "An agent's own input into the offer connected the agents");
        Assert.False(asked.Changes.IsOpen, "The offer came with what Connect changes open, most of a screen tall");
        Ui.Click(asked.Changes.Opener);
        string[] changes = [.. asked.Changes.Rows.Children.OfType<TextBlock>().Select(line => line.Text ?? string.Empty)];
        Assert.True(asked.Changes.IsOpen && changes.Contains($"Codex: writes Passenger's entry into {Path.Combine("~", ".codex", "config.toml")}") && changes.Any(line => line.StartsWith("Pi: runs ", StringComparison.Ordinal)),
            $"What Connect changes, opened, was to say each agent's file from ~ or its command; it says:\n{string.Join("\n", changes)}");
        Ui.Click(asked.Boxes["pi"]);
        Ui.Click(asked.Connect);
        Ui.WaitFor(() => first.Status?.StartsWith("Connected Codex, OpenCode, T3 Code:", StringComparison.Ordinal) == true, () => $"the status to say Codex, OpenCode and T3 Code are connected; it says {first.Status}");
        Assert.True(File.ReadAllLines(asksVersion) is ["--version"] && File.ReadAllText(openCode).ReplaceLineEndings("\n").TrimEnd('\n') == AgentSetup.Here(first.Folder, first.Settings.TerminalShell).OpenCode2,
            $"OpenCode, answering 2.0.1 at Connect, was to be written version 2's entry; its file holds\n{(File.Exists(openCode) ? File.ReadAllText(openCode) : "(none)")}");
        Assert.True(AgentStates.Read(AgentMachine.Here(), null).Where(a => a.Connected).Select(a => a.Surface.Id).SequenceEqual(["codex", "antigravity", "opencode", "t3-code"]) && !File.Exists(ran),
            $"Connect left Codex's file as\n{(File.Exists(toml) ? File.ReadAllText(toml) : "(none)")}\nand T3 Code's as\n{File.ReadAllText(t3)}\n{(File.Exists(ran) ? "and ran Pi's command, which was not ticked" : string.Empty)}");
        Assert.StartsWith("{\n  \"theme\": \"dark\",\n  \"mcpServers\": {\n    \"passenger\": {", File.ReadAllText(t3), StringComparison.Ordinal);
        first.Close();

        MainWindow second = Kept(state, Project());
        Assert.True(second.AgentsOffered is null, "Pi, offered once and left, was offered again as another folder opened");
        second.Close();

        // Copilot by its editor's folder, then its command installed: offered at each, alone, as Pi was answered for.
        Directory.CreateDirectory(Path.Combine(home, ".copilot"));
        foreach (string found in new[] { "its folder come", "its command installed since" })
        {
            MainWindow later = Kept(state, Project());
            AgentsFoundDialog named = Offered(later);
            Assert.True(named.Offered.SequenceEqual(["copilot"]), $"With {found}, Copilot is to be offered alone, where the offer names [{string.Join(", ", named.Offered)}]");
            named.Close();
            Ui.Settle();
            later.Close();
            StandIn(home, "copilot");
        }
        MainWindow settled = Kept(state, Project());
        Assert.True(settled.AgentsOffered is null, "Copilot, offered with its command, was offered again");
        settled.Close();
        Directory.Delete(Path.Combine(home, ".copilot"), recursive: true);
        foreach (string command in Directory.EnumerateFiles(Path.Combine(home, AgentMachine.StandInCommands), "copilot*").ToArray())
        {
            File.Delete(command);
        }

        string other = TestFolders.Create("agents-state-");
        MainWindow third = Kept(other, Project());
        Ui.Click(Offered(third).Never);
        third.Close();
        Directory.CreateDirectory(Path.Combine(home, ".copilot"));
        StandIn(home, "copilot");
        MainWindow fourth = Kept(other, Project());
        Assert.True(fourth.AgentsOffered is null, "After Don't Ask Again, an agent installed since was offered");
        fourth.Close();
    }

    /// <summary>A home of the test's own that the agents are looked for in from now on.</summary>
    private static string Home()
    {
        string home = TestFolders.Create("agents-home-");
        Environment.SetEnvironmentVariable(AgentMachine.HomeVariable, home);
        return home;
    }

    /// <summary>A command of that name in the home's programs, which writes the words it is run with, a line each, into the
    /// file answered, then says <paramref name="says"/> where given.</summary>
    private static string StandIn(string home, string name, string? says = null)
    {
        string programs = Directory.CreateDirectory(Path.Combine(home, AgentMachine.StandInCommands)).FullName;
        string record = Path.Combine(home, name + ".ran");
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllText(Path.Combine(programs, name + ".cmd"),
                $"@echo off\r\n(for %%a in (%*) do echo %%~a) > \"{record}.new\"\r\nmove /y \"{record}.new\" \"{record}\" > nul\r\n{(says is null ? string.Empty : $"echo {says}\r\n")}");
            return record;
        }
        string program = Path.Combine(programs, name);
        File.WriteAllText(program, $"#!/bin/sh\nfor word in \"$@\"; do printf '%s\\n' \"$word\"; done > '{record}.new'\nmv '{record}.new' '{record}'\n{(says is null ? string.Empty : $"echo '{says}'\n")}");
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return record;
    }

    /// <summary>A folder holding one project.</summary>
    private static string Project()
    {
        string folder = TestFolders.Create("agents-app-");
        TestFolders.Write(folder, "App/App.csproj", TestProjects.Console());
        TestFolders.Write(folder, "App/Program.cs", "System.Console.WriteLine(1);\n");
        return folder;
    }

    /// <summary>A window the person sees that keeps its state in <paramref name="state"/>, on a folder, once its projects
    /// are read and it is quiet.</summary>
    private static MainWindow Kept(string state, string folder)
    {
        MainWindow window = new() { Width = 1000, Height = 700, StateFolder = state, StartsLanguageServer = false, Autosaves = false, Unseen = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        if (Directory.Exists(Path.Combine(folder, "App")))
        {
            Ui.WaitFor(() => window.Projects.Count == 1 && window.Projects.All(p => p.IsEvaluated), "the folder's project to be read");
            Ui.Settle();
        }
        Ui.WaitFor(() => window.AgentsLooked.IsCompleted, "the window's look for agents to offer");
        return window;
    }

    /// <summary>The window's offer to connect the agents found, once it shows.</summary>
    private static AgentsFoundDialog Offered(MainWindow window)
    {
        Ui.WaitFor(() => window.AgentsOffered is not null, () => $"the offer to connect the agents found, as the folder's projects are read ({window.Status})");
        return window.AgentsOffered!;
    }

    /// <summary>Waits until Settings has listed the agents again since <paramref name="listed"/>, as it does once a Connect
    /// or Disconnect is done.</summary>
    private static void Listed(SettingsDialog dialog, ref int listed)
    {
        int before = listed;
        Ui.WaitFor(() => dialog.AgentsListed > before, "Settings to list the agents again once the change is made");
        listed = dialog.AgentsListed;
    }

    /// <summary>Waits until an agent's row in Settings says its state in these words.</summary>
    private static void Said(SettingsDialog dialog, string agent, string words) =>
        Ui.WaitFor(() => dialog.AgentRows.TryGetValue(agent, out SettingsDialog.AgentRow? row) && Ui.WordsOf(row.State) == words,
            () => $"{agent}'s row in Settings to say \"{words}\"; it says \"{(dialog.AgentRows.TryGetValue(agent, out SettingsDialog.AgentRow? row) ? Ui.WordsOf(row.State) : "(no row)")}\"");

    /// <summary>The question Settings asks before it connects or disconnects an agent, once it shows.</summary>
    private static ConfirmDialog Asked(SettingsDialog dialog)
    {
        Ui.WaitFor(() => dialog.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), "the question before an agent's settings are changed");
        return dialog.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
    }

    private static string Words(Window asked) => string.Join(" ", asked.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));

    private static string Code(Window asked) => asked.GetVisualDescendants().OfType<ColouredCode>().Single().Code;
}
