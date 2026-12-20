using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Agents;
using Passenger.App.Mcp;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>The tools the window's folder lets any agent use unasked (Allow Always), as Settings shows them and what takes
/// back those it no longer lists: the tools as kept, and <see cref="Apply"/> given those Settings showed and those it lists
/// now, answering those kept then.</summary>
public sealed record AllowedAgentTools(AgentToolsAllowedState Kept, Func<AgentToolsAllowedState, AgentToolsAllowedState, AgentToolsAllowedState> Apply);

/// <summary>The Agents page: the agents on this computer, each with whether it is connected and its Connect and Disconnect
/// (<see cref="AgentConnector"/>), which show what they change and ask first; Enable MCP Server and the folders agents
/// join unasked (each Always for this folder the window's question kept, each taken back by its row's ×,
/// <see cref="ListTable"/>), and the open folder's tools allowed always likewise; and how to set up each agent by hand with
/// this copy of Passenger, each with a Copy button, a search for an agent's name keeping that agent's setups alone.</summary>
public sealed partial class SettingsDialog
{
    /// <summary>The agents' setups the page shows, by their headings, in its order.</summary>
    public IReadOnlyList<(string Heading, string Text)> AgentSetups { get; private set; } = [];

    /// <summary>The folders agents join unasked, as the page's table shows them, each with its ×.</summary>
    public ListTable AgentFolders { get; } = new(SettingsWords.FolderColumn, SettingsWords.Remove, SettingsWords.NoAgentFolders);

    /// <summary>The tools the open folder lets any agent use unasked, each with its ×, every tool at once named as its question names it.</summary>
    public ListTable AllowedTools { get; } = new(SettingsWords.ToolColumn, SettingsWords.Remove, SettingsWords.NoAllowedTools);

    /// <summary>What the window's folder keeps of the tools allowed always and takes them back; null where it keeps none.</summary>
    private readonly AllowedAgentTools? allowedTools;

    /// <summary>The tools allowed always as the dialog opened on them or last applied them.</summary>
    private AgentToolsAllowedState allowedApplied = new();

    /// <summary>Each setup's Copy button, by its heading.</summary>
    public IReadOnlyDictionary<string, CopyButton> CopyButtons => copyButtons;

    private readonly Dictionary<string, CopyButton> copyButtons = new(StringComparer.Ordinal);

    /// <summary>The setups' Copy buttons together, only the last to copy saying Copied.</summary>
    private readonly List<CopyButton> setupCopies = [];

    /// <summary>An agent's row among those on this computer: its state as said, and the buttons it offers now.</summary>
    public sealed record AgentRow(AgentOffer Offer, TextBlock State, Button? Connect, Button? ConnectForProject, Button? Disconnect);

    /// <summary>The agents on this computer as the page lists them, by their ids, once read; those not installed have no row.</summary>
    public IReadOnlyDictionary<string, AgentRow> AgentRows => agentRows;

    private readonly Dictionary<string, AgentRow> agentRows = new(StringComparer.Ordinal);

    /// <summary>The window's connecting of agents; none for a dialog made apart from a window.</summary>
    private readonly AgentConnector? connector;

    /// <summary>The rows of the agents found, under their heading.</summary>
    private readonly StackPanel agentsHere = new() { Spacing = Gaps.Wide };

    /// <summary>Why the last Connect or Disconnect failed, said over the rows until the next.</summary>
    private readonly Decorator agentsSaid = new();

    /// <summary>Counts the reads of the agents, so one overtaken by the next lists nothing.</summary>
    private int agentsRead;

    /// <summary>Whether a row's button is at work, an agent's version asked or its question open: a second press waits.</summary>
    private bool agentActing;

    /// <summary>How many times the agents were listed, which a test waits on after a Connect or Disconnect.</summary>
    public int AgentsListed { get; private set; }

    private void AddAgents(AgentSetup setup)
    {
        AddAgentsHere();
        Add(Declared.McpServer);

        AgentFolders.Set([], Working.AgentFolders);
        AgentFolders.Changed += (_, _) => Change(s => s with { AgentFolders = [.. AgentFolders.Names] });
        ShownWords.Set(AgentFolders, Avalonia.Automation.AutomationProperties.NameProperty, SettingsWords.AgentFoldersLabel);
        Add(AgentsPage, SettingsWords.AgentFoldersLabel, new StackPanel { MaxWidth = OptionRow.EditorWidth, Children = { AgentFolders } },
            SettingsWords.AgentFoldersWords(SettingsWords.McpWords), SettingsWords.AgentFoldersNote);
        if (allowedTools is not null)
        {
            allowedApplied = allowedTools.Kept;
            ListAllowedTools();
            ShownWords.Set(AllowedTools, Avalonia.Automation.AutomationProperties.NameProperty, SettingsWords.AllowedToolsLabel);
            Add(AgentsPage, SettingsWords.AllowedToolsLabel, new StackPanel { MaxWidth = OptionRow.EditorWidth, Children = { AllowedTools } },
                SettingsWords.AllowedToolsWords(SettingsWords.McpWords), SettingsWords.AllowedToolsNote);
        }

        Control heading = Column(new StackPanel
        {
            Spacing = Gaps.Tight,
            Margin = new Thickness(0, Gaps.Wide, 0, 0),
            Children =
            {
                new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = SettingsWords.SetUpAnAgent },
                MutedText.Wrapped(SettingsWords.SetUpAnAgentSays),
                MutedText.Wrapped(SettingsWords.SetUpAnAgentAlone),
            },
        });
        Words setupWords = SettingsWords.SetupWords(SettingsWords.McpWords);
        Option setUp = new(AgentsPage, SettingsWords.SetUpAnAgent, () => heading, [setupWords]);
        options.Add(setUp);
        List<(string, string)> setups = [];
        List<Words> found = [setupWords];
        void Setup(Words title, string text, Words note, Words words)
        {
            setups.Add((title.English, text));
            found.AddRange([title, words]);
            Control block = SetupBlock(title, text, note);
            options.Add(new Option(AgentsPage, title, () => block, [setupWords, words]));
        }
        Words runIn = setup.RunIn is { } shell ? Words.Verbatim(shell) : SettingsWords.RunInTerminal;
        Setup(Words.Verbatim("Claude Code"), setup.ClaudeCode, SettingsWords.ClaudeCodeNote(runIn), SettingsWords.ClaudeCodeWords);
        Setup(SettingsWords.McpJsonTitle, setup.McpJson, SettingsWords.McpJsonNote, SettingsWords.McpJsonWords);
        Setup(Words.Verbatim("Claude Desktop"), setup.ClaudeDesktop,
            setup.Folder is null ? SettingsWords.ClaudeDesktopNoteNoFolder(AgentSetup.FolderPlaceholder) : SettingsWords.ClaudeDesktopNote,
            SettingsWords.ClaudeDesktopWords);
        Setup(Words.Verbatim("Codex"), setup.Codex, SettingsWords.CodexNote(runIn), SettingsWords.CodexWords);
        Setup(SettingsWords.CodexTomlTitle, setup.CodexToml, SettingsWords.CodexTomlNote, SettingsWords.CodexTomlWords);
        Setup(SettingsWords.ChatGptDesktopTitle, setup.ChatGptDesktop, SettingsWords.ChatGptDesktopNote, SettingsWords.ChatGptDesktopWords);
        Setup(Words.Verbatim("GitHub Copilot"), setup.Copilot, SettingsWords.CopilotNote, SettingsWords.CopilotWords);
        Setup(Words.Verbatim("GitHub Copilot CLI"), setup.CopilotCli, SettingsWords.CopilotCliNote(runIn), SettingsWords.CopilotCliWords);
        Setup(Words.Verbatim("Antigravity"), setup.Antigravity, SettingsWords.AntigravityNote, SettingsWords.AntigravityWords);
        Setup(Words.Verbatim("Grok Build"), setup.GrokBuild, SettingsWords.GrokBuildNote(AgentSetup.WorkspaceFolder), SettingsWords.GrokBuildWords);
        Setup(AgentWords.GrokBuildTerminal, setup.GrokBuildTerminal, SettingsWords.GrokBuildTerminalNote(runIn), SettingsWords.GrokBuildTerminalWords);
        Setup(Words.Verbatim("OpenCode"), setup.OpenCode, SettingsWords.OpenCodeNote, SettingsWords.OpenCodeWords);
        Setup(Words.Verbatim("OpenCode 2"), setup.OpenCode2, SettingsWords.OpenCode2Note, SettingsWords.OpenCode2Words);
        Setup(Words.Verbatim("Pi"), setup.Pi, SettingsWords.PiNote(runIn), SettingsWords.PiWords);
        Setup(Words.Verbatim("T3 Code"), setup.T3Code, SettingsWords.T3CodeNote, SettingsWords.T3CodeWords);
        // The heading shows over whichever setups a search keeps: an agent's name finds its own, the words they share all.
        setUp.Words = found;
        AgentSetups = setups;
    }

    /// <summary>The tools allowed always as last applied, each by what it does in the person's words, every tool at once by
    /// the words its question uses.</summary>
    private void ListAllowedTools() =>
        AllowedTools.Set([], [.. allowedApplied.Allowed.OrderBy(key => ToolShown(key)?.Shown ?? key, Collation.Shown)], ToolShown);

    /// <summary>A tool's row as the person reads it, which the rows sort by; null for a tool Passenger no longer has.</summary>
    private static Words? ToolShown(string key) => key == McpTools.RequestFullAccess ? SettingsWords.EveryTool : ToolsInWords.Does(key)?.Capitalized();

    /// <summary>The tools taken off the table taken back, the table then listing what the folder keeps.</summary>
    private void ApplyAllowedTools()
    {
        if (allowedTools is null)
        {
            return;
        }
        HashSet<string> listed = new(AllowedTools.Names, StringComparer.Ordinal);
        if (allowedApplied.Allowed.All(listed.Contains))
        {
            return;
        }
        allowedApplied = allowedTools.Apply(allowedApplied, new AgentToolsAllowedState { Allowed = [.. allowedApplied.Allowed.Where(listed.Contains)] });
        ListAllowedTools();
    }

    /// <summary>The agents on this computer, where the window connects agents, listed while Offer to connect installed
    /// agents, the row under them, is on.</summary>
    private void AddAgentsHere()
    {
        if (connector is not null)
        {
            Control block = Column(new StackPanel
            {
                Spacing = Gaps.Small,
                Children =
                {
                    new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = AgentWords.AgentsHere },
                    MutedText.Wrapped(AgentWords.AgentsHereSays),
                    agentsSaid,
                    agentsHere,
                },
            });
            options.Add(new Option(AgentsPage, AgentWords.AgentsHere, () => block, [SettingsWords.McpWords]));
            ListAgents();
        }
        Add(Declared.OfferAgents, () => Declared.OfferAgents.Editor(Working, change =>
        {
            Change(change);
            ListAgents();
        }));
    }

    /// <summary>Reads the agents again and lists them; none while Offer to connect installed agents is off.</summary>
    private void ListAgents()
    {
        int reading = ++agentsRead;
        agentRows.Clear();
        agentsHere.Children.Clear();
        if (connector is null || !Working.OfferAgents)
        {
            return;
        }
        agentsHere.Children.Add(MutedText.Wrapped(AgentWords.AgentsLooking));
        IdeErrors.Observe(ListAsync());

        async Task ListAsync()
        {
            IReadOnlyList<AgentOffer> offers = await connector.ReadAsync();
            if (reading != agentsRead)
            {
                return;
            }
            agentsHere.Children.Clear();
            foreach (AgentOffer offer in offers.Where(o => o.State.Installed))
            {
                agentsHere.Children.Add(AgentBlock(offer));
            }
            if (offers.Where(o => !o.State.Installed).Select(o => o.State.Surface.Name).ToArray() is { Length: > 0 } missing)
            {
                agentsHere.Children.Add(MutedText.Wrapped(AgentWords.AgentsNotFound(Words.Joined(", ", missing))));
            }
            AgentsListed++;
        }
    }

    /// <summary>The least room an agent's name keeps on its buttons' row before they go to a row of their own.</summary>
    private const double NameLeast = 120;

    /// <summary>One agent found: its name with its buttons at the row's end, on rows of their own where the page is too
    /// narrow for one, and under them what its settings say of Passenger.</summary>
    private Control AgentBlock(AgentOffer offer)
    {
        AgentState state = offer.State;
        // Where nothing can be done for an agent found, its line says why rather than only that it is not connected.
        Words? stuck = state is { Connected: false, Stale.Count: 0 } && offer is { Everywhere.Plan: null, Project.Plan: null } ? offer.Everywhere.Refused ?? offer.Project.Refused : null;
        TextBlock said = MutedText.Wrapped(stuck ?? StateOf(offer));
        TextBlock name = new() { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = state.Surface.Name, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        ToolFlow.SetFills(name, new ToolLayout.Fills(NameLeast));
        ToolFlow head = new() { Spacing = Gaps.Small, Children = { name } };
        Button? Does(Words words, (AgentPlan? Plan, Words? Refused) way, bool connects)
        {
            if (way is (null, null))
            {
                return null;
            }
            Button button = new() { [ShownWords.ContentProperty] = words };
            ToolTip.SetShowOnDisabled(button, true);
            ToolButtons.Grey(button, way.Refused);
            button.Click += (_, _) => IdeErrors.Observe(ActAsync());
            head.Children.Add(button);
            return button;

            async Task ActAsync()
            {
                if (way.Plan is not { } plan || connector is null || agentActing)
                {
                    return;
                }
                agentActing = true;
                try
                {
                    Words? failed = await (connects ? connector.ConnectAsync(offer, plan, this) : connector.DisconnectAsync(offer, plan, this));
                    agentsSaid.Child = failed is null ? null : MutedText.Wrapped(AgentWords.AgentNotChanged(state.Surface.Name, failed));
                }
                finally
                {
                    agentActing = false;
                }
                ListAgents();
            }
        }
        bool stale = state.Stale.Count > 0;
        Button? connect = state.Everywhere is { Stands: true } ? null : Does(stale && state.Everywhere is not null ? AgentWords.FixConnection : AgentWords.Connect, offer.Everywhere, connects: true);
        Button? project = state.Project is { Stands: true } ? null : Does(state.Project is null ? AgentWords.ConnectForProject : AgentWords.FixConnection, offer.Project, connects: true);
        Button? disconnect = Does(AgentWords.Disconnect, state.Everywhere is not null ? offer.LeaveEverywhere : offer.LeaveProject, connects: false);
        agentRows[state.Surface.Id] = new(offer, said, connect, project, disconnect);
        return new StackPanel { Spacing = Gaps.Tight, Children = { head, said } };
    }

    /// <summary>What an agent's settings say of Passenger: gone, unread, connected for every folder, one folder or this
    /// project, or not at all.</summary>
    private static Words StateOf(AgentOffer offer) =>
        offer.State.Stale is [{ } stale, ..] ? AgentWords.AgentStale(offer.Machine.Shown(stale.Program, null))
        : offer.State.Unread is [{ } unread, ..] && !offer.State.Connected ? AgentWords.AgentFileUnread(offer.Machine.Shown(unread, null), AgentWords.FileNotRead)
        : offer.State.Everywhere is { Folder: { } folder } && offer.State.Surface.NamesFolder ? AgentWords.AgentOneFolder(offer.Machine.Shown(folder, null))
        : offer.State.Everywhere is not null ? AgentWords.AgentEverywhere
        : offer.State.Project is not null ? AgentWords.AgentThisProject
        : AgentWords.AgentFound;

    /// <summary>One agent's setup: its heading with Copy at the right, what to do with it, and the text to copy as code.</summary>
    private Control SetupBlock(Words title, string text, Words note)
    {
        CopyButton copy = new(SharedWords.Copy, setupCopies) { Text = text };
        copyButtons[title.English] = copy;
        DockPanel head = new();
        DockPanel.SetDock(copy, Dock.Right);
        head.Children.Add(copy);
        head.Children.Add(new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
        return Column(new StackPanel
        {
            Spacing = Gaps.Small,
            Margin = new Thickness(0, Gaps.Normal, 0, 0),
            Children = { head, MutedText.Wrapped(note), ColouredCode.Plain(text) },
        });
    }

    /// <summary>The setup's one column, as wide as an option's row: every block as wide as the others, Copy buttons in a
    /// line, narrowing with the dialog.</summary>
    private static Grid Column(Control block)
    {
        Grid column = new() { ColumnDefinitions = { new ColumnDefinition(GridLength.Star) { MaxWidth = OptionRow.LabelWidth + OptionRow.EditorWidth } } };
        column.Children.Add(block);
        return column;
    }

}
