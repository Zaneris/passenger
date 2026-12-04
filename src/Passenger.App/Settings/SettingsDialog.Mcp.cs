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
/// window's question kept, each taken back by Remove), and how to set up each agent with this copy of Passenger, its
/// own path in every command and configuration, each with a Copy button.</summary>
public sealed partial class SettingsDialog
{
    /// <summary>The agents' setups the page shows, by their headings, in its order.</summary>
    public IReadOnlyList<(string Heading, string Text)> AgentSetups { get; private set; } = [];

    /// <summary>The folders agents join unasked, as the page's list shows them.</summary>
    public ListBox AgentFolderList { get; } = new() { Classes = { StyleClasses.Tree }, Height = 96 };

    /// <summary>Takes the folder chosen in <see cref="AgentFolderList"/> off it.</summary>
    public Button RemoveAgentFolderButton { get; } = new() { [ShownWords.ContentProperty] = SettingsWords.Remove };

    /// <summary>Each setup's Copy button, by its heading.</summary>
    public IReadOnlyDictionary<string, CopyButton> CopyButtons => copyButtons;

    private readonly Dictionary<string, CopyButton> copyButtons = new(StringComparer.Ordinal);

    /// <summary>The setups' Copy buttons together, only the last to copy saying Copied.</summary>
    private readonly List<CopyButton> setupCopies = [];

    private void AddAgents(AgentSetup setup)
    {
        Add(Declared.McpServer);

        EmptyState none = new(SettingsWords.NoAgentFolders);
        void List()
        {
            AgentFolderList.ItemsSource = Working.AgentFolders.ToArray();
            none.IsVisible = Working.AgentFolders.Count == 0;
            GreyRemoveFolder();
        }
        void GreyRemoveFolder() => ToolButtons.Grey(RemoveAgentFolderButton, AgentFolderList.SelectedItem is null ? Refusals.NoRowChosen : null);
        AgentFolderList.SelectionChanged += (_, _) => GreyRemoveFolder();
        RemoveAgentFolderButton.Click += (_, _) =>
        {
            if (AgentFolderList.SelectedItem is string folder)
            {
                Change(s => s with { AgentFolders = [.. s.AgentFolders.Where(f => f != folder)] });
                List();
            }
        };
        List();
        StackPanel folders = new()
        {
            Spacing = Gaps.Small,
            MaxWidth = OptionRow.EditorWidth,
            Children =
            {
                new Border { Classes = { StyleClasses.Framed }, Child = new Panel { Children = { AgentFolderList, none } } },
                RemoveAgentFolderButton,
            },
        };
        Add(AgentsPage, SettingsWords.AgentFoldersLabel, folders, SettingsWords.AgentFoldersWords(SettingsWords.McpWords), SettingsWords.AgentFoldersNote);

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
        options.Add(new Option(AgentsPage, SettingsWords.SetUpAnAgent, () => heading, [setupWords]));
        List<(string, string)> setups = [];
        void Setup(Words title, string text, Words note, Words words)
        {
            setups.Add((title.English, text));
            Control block = SetupBlock(title, text, note);
            options.Add(new Option(AgentsPage, title, () => block, [setupWords, words]));
        }
        Words runIn = setup.RunIn is { } shell ? Words.Verbatim(shell) : SettingsWords.RunInTerminal;
        Setup(Words.Verbatim("Claude Code"), setup.ClaudeCode, SettingsWords.ClaudeCodeNote(runIn), SettingsWords.ClaudeCodeWords);
        Setup(SettingsWords.McpJsonTitle, setup.McpJson, SettingsWords.McpJsonNote, SettingsWords.McpJsonWords);
        Setup(Words.Verbatim("Codex"), setup.Codex, SettingsWords.CodexNote(runIn), SettingsWords.CodexWords);
        Setup(SettingsWords.CodexTomlTitle, setup.CodexToml, SettingsWords.CodexTomlNote, SettingsWords.CodexTomlWords);
        Setup(Words.Verbatim("Claude Desktop"), setup.ClaudeDesktop,
            setup.Folder is null ? SettingsWords.ClaudeDesktopNoteNoFolder(AgentSetup.FolderPlaceholder) : SettingsWords.ClaudeDesktopNote,
            SettingsWords.ClaudeDesktopWords);
        Setup(Words.Verbatim("OpenCode"), setup.OpenCode, SettingsWords.OpenCodeNote, SettingsWords.OpenCodeWords);
        Setup(Words.Verbatim("OpenCode 2"), setup.OpenCode2, SettingsWords.OpenCode2Note, SettingsWords.OpenCode2Words);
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
