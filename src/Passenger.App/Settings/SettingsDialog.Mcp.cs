using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Mcp;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Settings;

/// <summary>The Agents page: Enable MCP Server, the folders agents join unasked (each Always for this folder the
/// window's question kept, each taken back by its row's ×, <see cref="ListTable"/>), and how to set up each agent with this
/// copy of Passenger, its own path in every command and configuration, each with a Copy button, a search for an
/// agent's name keeping that agent's setups alone.</summary>
public sealed partial class SettingsDialog
{
    /// <summary>The agents' setups the page shows, by their headings, in its order.</summary>
    public IReadOnlyList<(string Heading, string Text)> AgentSetups { get; private set; } = [];

    /// <summary>The folders agents join unasked, as the page's table shows them, each with its ×.</summary>
    public ListTable AgentFolders { get; } = new(SettingsWords.FolderColumn, SettingsWords.Remove, SettingsWords.NoAgentFolders);

    /// <summary>Each setup's Copy button, by its heading.</summary>
    public IReadOnlyDictionary<string, CopyButton> CopyButtons => copyButtons;

    private readonly Dictionary<string, CopyButton> copyButtons = new(StringComparer.Ordinal);

    /// <summary>The setups' Copy buttons together, only the last to copy saying Copied.</summary>
    private readonly List<CopyButton> setupCopies = [];

    private void AddAgents(AgentSetup setup)
    {
        Add(Declared.McpServer);

        AgentFolders.Set([], Working.AgentFolders);
        AgentFolders.Changed += (_, _) => Change(s => s with { AgentFolders = [.. AgentFolders.Names] });
        ShownWords.Set(AgentFolders, Avalonia.Automation.AutomationProperties.NameProperty, SettingsWords.AgentFoldersLabel);
        Add(AgentsPage, SettingsWords.AgentFoldersLabel, new StackPanel { MaxWidth = OptionRow.EditorWidth, Children = { AgentFolders } },
            SettingsWords.AgentFoldersWords(SettingsWords.McpWords), SettingsWords.AgentFoldersNote);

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
        Setup(SettingsWords.GrokBuildTerminalTitle, setup.GrokBuildTerminal, SettingsWords.GrokBuildTerminalNote(runIn), SettingsWords.GrokBuildTerminalWords);
        Setup(Words.Verbatim("OpenCode"), setup.OpenCode, SettingsWords.OpenCodeNote, SettingsWords.OpenCodeWords);
        Setup(Words.Verbatim("OpenCode 2"), setup.OpenCode2, SettingsWords.OpenCode2Note, SettingsWords.OpenCode2Words);
        Setup(Words.Verbatim("Pi"), setup.Pi, SettingsWords.PiNote(runIn), SettingsWords.PiWords);
        Setup(Words.Verbatim("T3 Code"), setup.T3Code, SettingsWords.T3CodeNote, SettingsWords.T3CodeWords);
        // The heading shows over whichever setups a search keeps: an agent's name finds its own, the words they share all.
        setUp.Words = found;
        AgentSetups = setups;
    }

    /// <summary>One agent's setup: its heading with Copy at the right, what to do with it, and the text to copy as code.</summary>
    private Control SetupBlock(Words title, string text, Words note)
    {
        CopyButton copy = new(SharedWords.Copy, setupCopies) { Text = text };
        copyButtons[title.English] = copy;
        DockPanel head = new();
        DockPanel.SetDock(copy, Dock.Right);
        head.Children.Add(copy);
        head.Children.Add(new TextBlock { Classes = { StyleClasses.PaneTitle }, [ShownWords.TextProperty] = title, VerticalAlignment = VerticalAlignment.Center });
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
