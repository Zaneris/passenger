using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Passenger.AgentMode.Agents;
using Passenger.AgentMode.Issues;
using Passenger.AgentMode.Plans;
using Passenger.App;
using Passenger.App.AgentMode;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Agent mode as a person meets it from the toolbar: its page over the IDE, the IDE beneath it hidden but going
/// on, and the switch back bringing the file, its caret and the keys where they were; closing the folder leaves it. Its
/// files are written as the window writes its own: a new issue in the folder's line breaks, taken back by one Undo.</summary>
[SameOnEverySystem]
public sealed class AgentModeTests : IDisposable
{
    private readonly string folder = TestFolders.Create("agent-mode-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Agent mode's checks as one flow, each step the check one test made in an instance of its own; a later
    /// phase's check joins it as a step.</summary>
    [AvaloniaFact]
    public void Agent_mode_is_a_page_over_the_IDE_that_the_person_switches_to_and_back()
    {
        Flow.StepApart<AgentModeTests>("agent mode covers the IDE and the switch back finds the file and caret as they were", t => t.Agent_mode_covers_the_IDE_and_the_switch_back_finds_the_file_and_caret_as_they_were());
        Flow.StepApart<AgentModeTests>("a new issue lands in the folders line breaks with its milestone and one undo takes both back", t => t.A_new_issue_lands_in_the_folders_line_breaks_with_its_milestone_and_one_undo_takes_both_back());
        Flow.StepApart<AgentModeTests>("the board shows a milestones cards by state in its lists order follows a file changed on disk and opens a card by Enter", t => t.The_board_shows_a_milestones_cards_by_state_in_its_lists_order_follows_a_file_changed_on_disk_and_opens_a_card_by_Enter());
        Flow.StepApart<AgentModeTests>("issues are made renamed reordered and dropped from the board and undo takes a drop back", t => t.Issues_are_made_renamed_reordered_and_dropped_from_the_board_and_undo_takes_a_drop_back());
        Flow.StepApart<AgentModeTests>("a card dragged to another column lands before the card it is let go over and undo takes it back", t => t.A_card_dragged_to_another_column_lands_before_the_card_it_is_let_go_over_and_undo_takes_it_back());
        Flow.StepApart<AgentModeTests>("a plan waiting for the person is approved from its cards menu and its issue goes on to building", t => t.A_plan_waiting_for_the_person_is_approved_from_its_cards_menu_and_its_issue_goes_on_to_building());
        Flow.StepApart<AgentModeTests>("what should we build goes to the orchestrator whose proposal added makes the issues and the thread stays across modes", t => t.What_should_we_build_goes_to_the_orchestrator_whose_proposal_added_makes_the_issues_and_the_thread_stays_across_modes());
        Flow.StepApart<AgentModeTests>("three streaming agents are drawn in few redraws and each click meanwhile goes where it was asked", t => t.Three_streaming_agents_are_drawn_in_few_redraws_and_each_click_meanwhile_goes_where_it_was_asked());
        Flow.StepApart<AgentModeTests>("plan it hands an issue to an agent whose plan is approved full width then built in its worktree reviewed sent back and landed as one commit", t => t.Plan_it_hands_an_issue_to_an_agent_whose_plan_is_approved_full_width_then_built_in_its_worktree_reviewed_sent_back_and_landed_as_one_commit());
    }

    private void Agent_mode_covers_the_IDE_and_the_switch_back_finds_the_file_and_caret_as_they_were()
    {
        string notes = Path.Combine(PathNames.Canonical(folder), "notes.txt");
        File.WriteAllText(notes, "first line\nsecond line\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(notes);
        Ui.Settle();
        TextPosition caret = new(1, 4);
        window.EditorArea.CodeEditor.GoTo(caret);
        ToggleButton agent = window.FindControl<ToggleButton>("AgentModeButton")!;

        Ui.Click(agent);
        AgentModePage page = window.AgentModePage ?? throw new InvalidOperationException("The Agent switch showed no Agent mode page");
        Assert.True(page.IsEffectivelyVisible && page.IsKeyboardFocusWithin, "Agent mode's page is not shown with the keys, so the person's typing goes to the hidden editor");
        Assert.False(window.EditorArea.IsEffectivelyVisible, "The editors still show beside Agent mode's page");
        Assert.True(page.Start.IsVisible, "A folder with no issue does not open on What should we build?");
        Assert.True(agent.IsChecked == true, "The Agent switch is not on while Agent mode is in force");
        Assert.Equal(notes, window.EditorArea.Active?.Path);

        ToggleButton human = window.FindControl<ToggleButton>("HumanModeButton")!;
        Assert.True(human.IsChecked == false, "Human is still chosen while Agent mode is in force");
        Ui.Click(human);
        Assert.Null(window.AgentModePage);
        Assert.True(human.IsChecked == true, "Human is not chosen back in the IDE");
        Assert.True(window.EditorArea.IsEffectivelyVisible, "Leaving Agent mode did not show the editors again");
        Assert.Equal((notes, caret), (window.EditorArea.Active?.Path, window.EditorArea.CodeEditor.CaretPosition));
        Assert.True(window.EditorArea.CodeEditor.IsKeyboardFocusWithin, "Back in the IDE the editor does not have the keys, so typing goes nowhere");
        Assert.True(agent.IsChecked == false, "The Agent switch is still on after leaving Agent mode");

        Ui.Click(agent);
        Assert.Null(window.CloseSolution());
        Ui.Settle();
        Assert.True(window.AgentModePage is null && window.EditorArea.IsEffectivelyVisible, "Closing the folder left Agent mode's page over the Welcome screen");
        window.Close();
    }

    private void A_new_issue_lands_in_the_folders_line_breaks_with_its_milestone_and_one_undo_takes_both_back()
    {
        string root = PathNames.Canonical(folder);
        File.WriteAllText(Path.Combine(root, ".editorconfig"), "root = true\n\n[*]\nend_of_line = crlf\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        ToggleButton agent = window.FindControl<ToggleButton>("AgentModeButton")!;
        Ui.Click(agent);
        AgentModeFiles files = window.AgentModeFiles ?? throw new InvalidOperationException("Agent mode opened with no files of the folder's");

        string? refused = Ui.Await(files.ChangeAsync(board => IssueChanges.NewIssue(board, "Fix price rounding", "0.5")), "the new issue's write");
        Assert.Null(refused);
        string issue = Path.Combine(IssueFolder.IssuesOf(root), "1-fix-price-rounding.md");
        string milestone = Path.Combine(IssueFolder.MilestonesOf(root), "0.5.md");
        Assert.True(File.Exists(issue) && File.Exists(milestone), "A new issue wrote no issue file, or no milestone listing it");
        Assert.True(File.ReadAllText(issue).Contains("state: backlog\r\n", StringComparison.Ordinal), "A new issue's file is not in the folder's .editorconfig line breaks");
        Assert.True(File.ReadAllText(milestone).Contains("1. #1 Fix price rounding\r\n", StringComparison.Ordinal), "The milestone does not list the new issue");
        Assert.Equal<int>([1], files.Board.Issues.Select(i => i.Value.Id));

        // Undo moves what the command made to the Trash, which it asks the person first: agreed to here, as a person would.
        List<string> asked = Agreed(window);
        Ui.Click(window.FindControl<ToggleButton>("HumanModeButton")!);
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !File.Exists(issue) && !File.Exists(milestone), "one Undo to take back the new issue and the milestone it made");
        Assert.Equal<string>(["Undo"], asked);
        window.Close();
    }

    private void The_board_shows_a_milestones_cards_by_state_in_its_lists_order_follows_a_file_changed_on_disk_and_opens_a_card_by_Enter()
    {
        string root = PathNames.Canonical(folder);
        string issues = IssueFolder.IssuesOf(root);
        Directory.CreateDirectory(issues);
        Directory.CreateDirectory(IssueFolder.MilestonesOf(root));
        string Issue(int id, string state, string milestone) => $"---\nid: {id}\ntitle: Issue {id}\nstate: {state}\nmilestone: {milestone}\n---\n";
        File.WriteAllText(Path.Combine(issues, "15-a.md"), Issue(15, "building", "0.5"));
        File.WriteAllText(Path.Combine(issues, "16-b.md"), Issue(16, "plan-waiting", "0.5"));
        File.WriteAllText(Path.Combine(issues, "18-c.md"), Issue(18, "backlog", "0.5"));
        File.WriteAllText(Path.Combine(issues, "12-d.md"), Issue(12, "landed", "0.5"));
        File.WriteAllText(Path.Combine(issues, "20-e.md"), Issue(20, "dropped", "0.5"));
        File.WriteAllText(Path.Combine(issues, "7-f.md"), Issue(7, "backlog", ""));
        File.WriteAllText(Path.Combine(issues, "21-half-written.md"), "---\nid: 21\n");
        File.WriteAllText(Path.Combine(IssueFolder.MilestonesOf(root), "0.5.md"), "---\ntitle: 0.5\n---\n\n## Issues\n1. #18 Issue 18\n2. #16 Issue 16\n3. #15 Issue 15\n4. #12 Issue 12\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        BoardView board = BoardOf(window);
        Ui.WaitFor(() => board.IsEffectivelyVisible && board.CardsIn(BoardColumn.Landed).Count == 1, "the board to show the folder's issues");

        Assert.Equal("0.5", board.Milestone);
        Assert.Equal<int>([18], board.CardsIn(BoardColumn.Backlog).Select(c => c.Id));
        Assert.True(board.CardsIn(BoardColumn.Planning) is [{ Id: 16, Tag: "Plan waits for you", WaitsForPerson: true }], "Issue 16's plan waits for the person, and its card does not say so");
        Assert.Equal<int>([15], board.CardsIn(BoardColumn.Building).Select(c => c.Id));
        Assert.Empty(board.CardsIn(BoardColumn.Review));
        Assert.True(board.Unread?.Contains("21-half-written.md, line 2", StringComparison.Ordinal) == true, $"The file broken by hand is not named with its line: {board.Unread}");
        Assert.True(board.ListOf(BoardColumn.Backlog).IsKeyboardFocusWithin, $"The board's first card does not have the keys, so the arrows move nothing: {window.FocusManager?.GetFocusedElement()?.GetType().Name} has them");

        Ui.Press(window, "RIGHT");
        Assert.True(board.ListOf(BoardColumn.Planning) is { IsKeyboardFocusWithin: true, SelectedItem: BoardCard { Id: 16 } }, "Right did not take the keys to the Planning column's card");

        File.WriteAllText(Path.Combine(issues, "16-b.md"), Issue(16, "review-waiting", "0.5"));
        Ui.WaitFor(() => board.CardsIn(BoardColumn.Review) is [{ Id: 16 }], "the card of a file changed on disk to move to Review");

        Assert.True(ListKeys.Hold(board.ListOf(BoardColumn.Review), chooseFirst: true), "Review's card could not take the keys");
        Ui.Press(window, "ENTER");
        AgentModePage page = window.AgentModePage!;
        Assert.True(page.View == WorkspaceView.List && page.Thread.IsEffectivelyVisible && page.Thread.Issue?.Id == 16,
            $"Enter on a card did not show its issue's thread in the List view: {page.View}, #{page.Thread.Issue?.Id}");
        Assert.True(page.List.Entries.Select(e => e.Card?.Id).OfType<int>().SequenceEqual([16, 15, 18, 12]),
            $"The list does not group the issues as they wait, the person's first: {string.Join(", ", page.List.Entries.Select(e => e.Words))}");

        Ui.Click(page.Bar.Views[WorkspaceView.Board]);
        Ui.Click(board.ListOf(BoardColumn.Backlog).ContainerFromIndex(0)!);
        Assert.True(page.View == WorkspaceView.List && page.Thread.Issue?.Id == 18 && page.Thread.Next == NextStep.PlanIt,
            "A click on a card did not open its thread, offering Plan It for an issue in the backlog");

        Ui.Click(page.Bar.Views[WorkspaceView.Board]);
        Assert.True(ListKeys.Hold(board.ListOf(BoardColumn.Review), chooseFirst: true), "Review's card could not take the keys again");
        Ui.Press(window, "F4");
        Assert.True(window.AgentModePage is null && window.EditorArea.Active?.Path == Path.Combine(issues, "16-b.md"), "F4 on a card did not open its file in the editor");
        window.Close();
    }

    private void Issues_are_made_renamed_reordered_and_dropped_from_the_board_and_undo_takes_a_drop_back()
    {
        string root = PathNames.Canonical(folder);
        string issues = IssueFolder.IssuesOf(root);
        Directory.CreateDirectory(issues);
        Directory.CreateDirectory(IssueFolder.MilestonesOf(root));
        File.WriteAllText(Path.Combine(issues, "15-a.md"), "---\nid: 15\ntitle: Fix rounding\nstate: backlog\nmilestone: 0.5\n---\n");
        File.WriteAllText(Path.Combine(issues, "16-b.md"), "---\nid: 16\ntitle: Show tax\nstate: backlog\nmilestone: 0.5\n---\n");
        File.WriteAllText(Path.Combine(IssueFolder.MilestonesOf(root), "0.5.md"), "---\ntitle: 0.5\n---\n\n## Issues\n1. #15 Fix rounding\n2. #16 Show tax\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        BoardView board = BoardOf(window);
        Ui.WaitFor(() => board.CardsIn(BoardColumn.Backlog).Count == 2, "the board to show the two issues");
        int[] Backlog() => [.. board.CardsIn(BoardColumn.Backlog).Select(c => c.Id)];

        Ui.Click(window.AgentModePage!.Bar.NewIssueButton);
        Name(window, "Round once");
        Ui.WaitFor(() => Backlog().SequenceEqual([15, 16, 17]) && board.Chosen?.Id == 17, "the new issue's card to end the backlog, chosen");
        Assert.True(File.Exists(Path.Combine(issues, "17-round-once.md")), "New Issue… wrote no issue file named by its id and title");

        Ui.Press(window, AppActions.Keymap().ShortcutsFor(EditorActions.MoveLineUp).First(s => s.Second is null).Notation());
        Ui.WaitFor(() => Backlog().SequenceEqual([15, 17, 16]) && board.Chosen?.Id == 17, "Move Line Up's keys to move the chosen card a place up, still chosen");
        Assert.Contains("1. #15 Fix rounding\n2. #17 Round once\n3. #16 Show tax\n", File.ReadAllText(Path.Combine(IssueFolder.MilestonesOf(root), "0.5.md")), StringComparison.Ordinal);

        Ui.Press(window, "F2");
        Name(window, "Round in one place");
        Ui.WaitFor(() => board.CardsIn(BoardColumn.Backlog) is [_, { Id: 17, Title: "Round in one place" }, _], "F2 to rename the chosen card");

        Ui.Press(window, ListKeys.RemoveKey.ToString().ToUpperInvariant());
        Ui.WaitFor(() => Backlog().SequenceEqual([15, 16]), "the dropped card to leave the board");
        string dropped = Path.Combine(issues, "17-round-once.md");
        Assert.Contains("state: dropped", File.ReadAllText(dropped), StringComparison.Ordinal);

        // Undo of a change to files not open asks the person first, saying which: agreed to here, as a person would.
        List<string> asked = Agreed(window);
        Ui.Click(window.FindControl<ToggleButton>("HumanModeButton")!);
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(dropped).Contains("state: backlog", StringComparison.Ordinal), "one Undo to take the drop back, the issue in the backlog again");
        Assert.Equal<string>(["Undo"], asked);
        window.Close();
    }

    private void A_card_dragged_to_another_column_lands_before_the_card_it_is_let_go_over_and_undo_takes_it_back()
    {
        string root = PathNames.Canonical(folder);
        string issues = IssueFolder.IssuesOf(root);
        string milestone = Path.Combine(IssueFolder.MilestonesOf(root), "0.5.md");
        Directory.CreateDirectory(issues);
        Directory.CreateDirectory(IssueFolder.MilestonesOf(root));
        File.WriteAllText(Path.Combine(issues, "15-a.md"), "---\nid: 15\ntitle: Issue 15\nstate: backlog\nmilestone: 0.5\n---\n");
        File.WriteAllText(Path.Combine(issues, "16-b.md"), "---\nid: 16\ntitle: Issue 16\nstate: backlog\nmilestone: 0.5\n---\n");
        File.WriteAllText(Path.Combine(issues, "18-c.md"), "---\nid: 18\ntitle: Issue 18\nstate: building\nmilestone: 0.5\n---\n");
        File.WriteAllText(milestone, "---\ntitle: 0.5\n---\n\n## Issues\n1. #15 Issue 15\n2. #18 Issue 18\n3. #16 Issue 16\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        BoardView board = BoardOf(window);
        Ui.WaitFor(() => board.CardsIn(BoardColumn.Building).Count == 1 && board.CardsIn(BoardColumn.Backlog).Count == 2, "the board to show the three issues");

        // Card 16, the backlog's second, let go over the upper half of card 18, Building's first.
        Control from = board.ListOf(BoardColumn.Backlog).ContainerFromIndex(1)!;
        Control onto = board.ListOf(BoardColumn.Building).ContainerFromIndex(0)!;
        Point start = from.TranslatePoint(new Point(from.Bounds.Width / 2, from.Bounds.Height / 2), window)!.Value;
        Point end = onto.TranslatePoint(new Point(onto.Bounds.Width / 2, onto.Bounds.Height / 4), window)!.Value;
        Ui.Drag(window, start, end);
        Ui.WaitFor(() => board.CardsIn(BoardColumn.Building).Select(c => c.Id).SequenceEqual([16, 18]) && board.CardsIn(BoardColumn.Backlog) is [{ Id: 15 }],
            "the dragged card to land in Building before the card it was let go over");
        Assert.Contains("state: building", File.ReadAllText(Path.Combine(issues, "16-b.md")), StringComparison.Ordinal);
        Assert.Contains("1. #15 Issue 15\n2. #16 Issue 16\n3. #18 Issue 18\n", File.ReadAllText(milestone), StringComparison.Ordinal);

        List<string> asked = Agreed(window);
        Ui.Click(window.FindControl<ToggleButton>("HumanModeButton")!);
        Ui.Run(window, AppActions.FocusExplorer);
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(Path.Combine(issues, "16-b.md")).Contains("state: backlog", StringComparison.Ordinal)
            && File.ReadAllText(milestone).Contains("2. #18 Issue 18\n", StringComparison.Ordinal), "one Undo to take the drop back, its state and its place");
        Assert.Equal<string>(["Undo"], asked);
        window.Close();
    }
    private void A_plan_waiting_for_the_person_is_approved_from_its_cards_menu_and_its_issue_goes_on_to_building()
    {
        string root = PathNames.Canonical(folder);
        string issue = Path.Combine(IssueFolder.IssuesOf(root), "15-fix-rounding.md");
        string plan = PlanFile.PathOf(root, 15);
        Directory.CreateDirectory(IssueFolder.IssuesOf(root));
        Directory.CreateDirectory(IssueFolder.PlansOf(root));
        File.WriteAllText(issue, "---\nid: 15\ntitle: Fix rounding\nstate: plan-waiting\nmilestone:\n---\n");
        File.WriteAllText(plan, "---\nissue: 15\n---\n\n# Fix rounding\n\nRound once, in Money.Round.\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        BoardView board = BoardOf(window);
        Ui.WaitFor(() => board.CardsIn(BoardColumn.Planning) is [{ Id: 15, WaitsForPerson: true }], "the card waiting on its plan in Planning");

        // A list's menu is its own, made for its chosen row; a click would open the card's thread, so the keys choose it.
        ListBox planning = board.ListOf(BoardColumn.Planning);
        Control card = planning.ContainerFromIndex(0)!;
        Assert.True(ListKeys.Hold(planning, chooseFirst: true), "The waiting card could not take the keys");
        Ui.RightClick(card);
        ContextMenu menu = planning.ContextMenu ?? throw new InvalidOperationException("The waiting card has no menu");
        Ui.WaitFor(() => menu.IsOpen, "the card's menu");
        MenuItem approve = menu.Items.OfType<MenuItem>().FirstOrDefault(i => i.Header as string == "Approve Plan")
            ?? throw new InvalidOperationException($"The card's menu has no Approve Plan: [{string.Join(", ", menu.Items.OfType<MenuItem>().Select(i => i.Header))}]");
        Ui.Click(approve);
        Ui.WaitFor(() => board.CardsIn(BoardColumn.Building) is [{ Id: 15 }], "the approved plan's issue to go on to Building");
        Assert.Contains("state: building", File.ReadAllText(issue), StringComparison.Ordinal);
        Assert.Contains("approved: ", File.ReadAllText(plan), StringComparison.Ordinal);
        Assert.Contains("Round once, in Money.Round.", File.ReadAllText(plan), StringComparison.Ordinal);
        window.Close();
    }
    private void What_should_we_build_goes_to_the_orchestrator_whose_proposal_added_makes_the_issues_and_the_thread_stays_across_modes()
    {
        string root = PathNames.Canonical(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.Click(window.FindControl<ToggleButton>("AgentModeButton")!);
        AgentModePage page = window.AgentModePage!;
        Ui.WaitFor(() => page.Start.IsEffectivelyVisible, "Agent mode to open on What should we build?");

        page.Start.Box.Focus();
        window.KeyTextInput("Make checkout totals right");
        Ui.Press(window, "ENTER");
        OrchestratorView orchestrator = page.Orchestrator;
        Ui.WaitFor(() => orchestrator.IsEffectivelyVisible && orchestrator.Conversation is { Answering: false } && orchestrator.AddButtons.Count == 1,
            () => $"the orchestrator's proposal to show with Add: {orchestrator.Text}");
        Assert.True(orchestrator.Text.StartsWith("You: Make checkout totals right\nOrchestrator: ", StringComparison.Ordinal),
            $"The thread does not show the person's words, then the answer: {orchestrator.Text}");
        Assert.False(page.Start.IsVisible, "What should we build? still covers the workspace once asked");

        Ui.Click(orchestrator.AddButtons[0]);
        Ui.WaitFor(() => window.AgentModeFiles?.Board.Issues.Count == 3, "Add to make the proposal's three issues");
        Assert.Contains("after: #1", File.ReadAllText(Path.Combine(IssueFolder.IssuesOf(root), "2-make-the-change.md")), StringComparison.Ordinal);
        Ui.WaitFor(() => page.List.Entries.Count(e => e.Card is not null) == 3, "the list to show the three issues");
        Assert.True(orchestrator.AddButtons.Count == 0, "The proposal still offers Add once added");

        Ui.Click(window.FindControl<ToggleButton>("HumanModeButton")!);
        Ui.Click(window.FindControl<ToggleButton>("AgentModeButton")!);
        AgentModePage again = window.AgentModePage!;
        again.Choose(null);
        Assert.True(again.Orchestrator.Text.StartsWith("You: Make checkout totals right", StringComparison.Ordinal),
            $"Back in Agent mode the orchestrator's thread lost its words: {again.Orchestrator.Text}");
        window.Close();
    }

    private void Plan_it_hands_an_issue_to_an_agent_whose_plan_is_approved_full_width_then_built_in_its_worktree_reviewed_sent_back_and_landed_as_one_commit()
    {
        string root = PathNames.Canonical(folder);
        Directory.CreateDirectory(IssueFolder.IssuesOf(root));
        Directory.CreateDirectory(IssueFolder.MilestonesOf(root));
        File.WriteAllText(Path.Combine(IssueFolder.IssuesOf(root), "15-fix-rounding.md"), "---\nid: 15\ntitle: Fix rounding\nstate: backlog\nmilestone: 0.5\n---\n\n## Done when\n- Totals match\n");
        File.WriteAllText(Path.Combine(IssueFolder.MilestonesOf(root), "0.5.md"), "---\ntitle: 0.5\n---\n\n## Issues\n1. #15 Fix rounding\n");
        // Agents work on branches of their own, so the folder is a repository with a first commit.
        TestGit.Run(root, "init", "-q", "-b", "main");
        TestGit.Run(root, "add", "-A");
        TestGit.Run(root, "-c", "commit.gpgsign=false", "commit", "-q", "-m", "First");
        string worktree = Worktrees.PathOf(root, 15);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.Click(window.FindControl<ToggleButton>("AgentModeButton")!);
        AgentModePage page = window.AgentModePage!;
        // A test reaches no network and has no Claude Code account: the stand-ins answer in their set way.
        window.AgentPool!.Kind = AgentKind.StandIn;
        Ui.WaitFor(() => page.List.Choose(15), "the backlog's issue in the list");
        Assert.True(page.Bar.ProgressSaid == "0 of 1 issue landed · 0 under way" && page.Thread.Next == NextStep.PlanIt,
            $"The bar says '{page.Bar.ProgressSaid}', and the thread offers {page.Thread.Next}, of one issue in its backlog");

        Ui.Click(page.Thread.NextButton);
        Ui.WaitFor(() => window.AgentModeFiles?.Board.IssueOf(15)?.Value.State == IssueState.PlanWaiting && page.Thread.Next == NextStep.ReviewPlan,
            "the agent's plan to wait for the person, the thread offering Review Plan");
        Assert.True(window.FindControl<ToggleButton>("AgentModeButton")!.Content is "Agent · 1 needs you" && page.List.Entries.Any(e => e is { Group: IssueGroup.NeedsYou, Card.Id: 15 }),
            "The mode switch and the list do not count the plan waiting for the person");
        Assert.Equal("Backlog › Planned › YOUR APPROVAL › Building › Testing › Your review › Landed", page.Thread.Stages.Said);
        Ui.Hold(TimeSpan.FromMilliseconds(500), "the agents to stay still while the plan waits for the person");
        Assert.Equal(IssueState.PlanWaiting, window.AgentModeFiles!.Board.IssueOf(15)!.Value.State);

        Ui.Click(page.Thread.NextButton);
        PlanReviewPage review = page.PlanReview;
        Assert.True(review.IsEffectivelyVisible && review.ApproveButton.IsEffectivelyVisible && review.Text.Contains("A pretend plan for #15", StringComparison.Ordinal),
            $"Review Plan did not open the plan full width with Approve & Build: {review.Text}");
        Ui.Click(review.ApproveButton);
        Assert.False(review.IsVisible, "Approve & Build did not go back to the workspace");
        Ui.WaitFor(() => window.AgentModeFiles?.Board.IssueOf(15)?.Value.State == IssueState.ReviewWaiting, "the approved issue to be built, tested again and wait for review");
        string report = File.ReadAllText(Path.Combine(IssueFolder.ReviewsOf(root), "15.md"));
        Assert.True(report.Contains("Tests: failed", StringComparison.Ordinal) && report.Contains("Tests: passed", StringComparison.Ordinal),
            $"The report does not tell the failed test run and the passing one:\n{report}");
        Assert.True(Directory.Exists(worktree) && TestGit.Run(root, "log", "--format=%s", Worktrees.BranchOf(15)).Contains("#15 build 2", StringComparison.Ordinal),
            "The agent did not build in a worktree of its own, each build kept on its issue's branch");
        Assert.DoesNotContain("pretend", TestGit.Run(root, "ls-files"), StringComparison.Ordinal);

        Ui.WaitFor(() => page.List.Choose(15) && page.Thread.Next == NextStep.ReviewChange, "the thread to offer Review Change");
        Ui.Click(page.Thread.NextButton);
        ReviewModePage reviewing = page.ReviewMode;
        Ui.WaitFor(() => reviewing.IsEffectivelyVisible && reviewing.Listed.Count == 1 && reviewing.Listed[0].LookedAt,
            () => $"Review Change to list the change's one file, shown and looked at: {string.Join(", ", reviewing.Listed.Select(f => f.File.Path))}");
        Assert.True(reviewing.LandButton is { IsEffectivelyVisible: true, IsEnabled: true }, "Approve & Land is not offered for a change that lands cleanly");

        reviewing.NoteBox.Focus();
        window.KeyTextInput("Say why in the note");
        Ui.Click(reviewing.RequestButton);
        Ui.WaitFor(() => window.AgentModeFiles?.Board.IssueOf(15)?.Value.State == IssueState.ReviewWaiting
            && File.ReadAllText(Path.Combine(IssueFolder.ReviewsOf(root), "15.md")).Contains("Say why in the note", StringComparison.Ordinal)
            && TestGit.Run(root, "log", "--format=%s", Worktrees.BranchOf(15)).Contains("#15 build 3", StringComparison.Ordinal),
            "Request Changes to send the note back and the agent to build again on its branch, then wait for review again");

        Ui.WaitFor(() => page.List.Choose(15) && page.Thread.Next == NextStep.ReviewChange, "the thread to offer Review Change again");
        Ui.Click(page.Thread.NextButton);
        Ui.WaitFor(() => reviewing.IsEffectivelyVisible && reviewing.LandButton.IsEnabled, "Review mode to offer Approve & Land again");
        Ui.Click(reviewing.LandButton);
        Ui.WaitFor(() => window.AgentModeFiles?.Board.IssueOf(15)?.Value.State == IssueState.Landed, "Approve & Land to land the change");
        Assert.Equal("#15 Fix rounding", TestGit.Run(root, "log", "-1", "--format=%s").Trim());
        Assert.True(File.Exists(Path.Combine(root, IssueFolder.Kept, "pretend", "15.md")), "The landed commit did not bring the change's file onto the current branch");
        Ui.WaitFor(() => !Directory.Exists(worktree), "the landed issue's worktree to be taken out");

        Ui.Click(page.Side.AgentsCard);
        Ui.Click(page.Bar.Autoplan);
        Assert.True(window.AgentPool is { Autoplan: true }, "The bar's switch did not put Autoplan on");
        Ui.Click(page.Bar.PauseButton);
        Assert.True(window.AgentPool is { Paused: true, Autoplan: false } && page.Bar.StateSaid == "Paused",
            "Pause All did not pause the agents, put Autoplan off and say Paused in the settings' heading");
        Ui.WaitFor(() => page.Bar.PauseButton.Content as string == "Resume All Agents", "the button to offer Resume All Agents while paused");
        Ui.Click(page.Bar.PauseButton);
        Assert.True(window.AgentPool is { Paused: false }, "Resume All Agents did not let the agents take work again");
        window.Close();
    }

    public void Three_streaming_agents_are_drawn_in_few_redraws_and_each_click_meanwhile_goes_where_it_was_asked()
    {
        string root = PathNames.Canonical(folder);
        Directory.CreateDirectory(IssueFolder.IssuesOf(root));
        Directory.CreateDirectory(IssueFolder.MilestonesOf(root));
        // At Full control each plan waits for the person, so the agents stop there and the test counts one round of each.
        File.WriteAllText(IssueFolder.ProjectOf(root), "---\nlevel: full\n---\n");
        int[] ids = [21, 22, 23];
        foreach (int id in ids)
        {
            File.WriteAllText(Path.Combine(IssueFolder.IssuesOf(root), $"{id}-task-{id}.md"), $"---\nid: {id}\ntitle: Task {id}\nstate: backlog\nmilestone: 0.6\n---\n\n## Done when\n- It works\n");
        }
        File.WriteAllText(Path.Combine(IssueFolder.MilestonesOf(root), "0.6.md"), "---\ntitle: 0.6\n---\n\n## Issues\n1. #21 Task 21\n2. #22 Task 22\n3. #23 Task 23\n");
        TestGit.Run(root, "init", "-q", "-b", "main");
        TestGit.Run(root, "add", "-A");
        TestGit.Run(root, "-c", "commit.gpgsign=false", "commit", "-q", "-m", "First");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Ui.Click(window.FindControl<ToggleButton>("AgentModeButton")!);
        AgentModePage page = window.AgentModePage!;
        window.AgentPool!.Kind = AgentKind.StandIn;
        // Each agent streams 300 steps at every prompt, each told three times, as a busy real agent does.
        window.AgentPool.StandInStreams = 300;
        int updates = AgentModeLog.UpdatesHeard;
        int redraws = AgentModeLog.RedrawsDone;
        foreach (int id in ids)
        {
            Ui.WaitFor(() => page.List.Choose(id) && page.Thread.Next == NextStep.PlanIt, $"#{id}'s page to offer Plan It");
            Ui.Click(page.Thread.NextButton);
        }

        // While the three stream, the person goes from view to view and task to task: each click lands where it was asked.
        Button progress = page.Side.Views.Children.OfType<Button>().First(b => b.Name == "Side" + WorkspaceView.Orchestrator);
        Button board = page.Side.Views.Children.OfType<Button>().First(b => b.Name == "Side" + WorkspaceView.Board);
        Ui.Click(progress);
        Assert.Equal(WorkspaceView.Orchestrator, page.View);
        Ui.Click(board);
        Assert.Equal(WorkspaceView.Board, page.View);
        foreach (int id in ids)
        {
            Assert.True(page.List.Choose(id) && page.View == WorkspaceView.List && page.Thread.Issue?.Id == id,
                $"Choosing #{id} in the side's list while the agents streamed showed {page.View} and #{page.Thread.Issue?.Id}");
        }
        Ui.Click(progress);

        Ui.WaitFor(() => window.AgentModeFiles?.Board is { } read && ids.All(id => BoardColumns.WaitsForPerson(read, read.IssueOf(id)!.Value)),
            "the three plans, reviewed by the orchestrator, to wait for the person");
        int heard = AgentModeLog.UpdatesHeard - updates;
        int drawn = AgentModeLog.RedrawsDone - redraws;
        Assert.True(heard > 1500 && drawn * 4 < heard,
            $"The agents' {heard} updates took {drawn} redraws: each drawn alone, three streaming agents leave the window no time for the person's clicks");
        Assert.Contains("#21 Task 21", page.Progress.Text, StringComparison.Ordinal);

        Ui.Click(board);
        Assert.True(page.Board.AllCards.Count(c => ids.Contains(c.Id) && c.WaitsForPerson) == 3,
            "The board, hidden while the agents worked, did not show their plans waiting once opened");
        window.Close();
    }

    /// <summary>Opens Agent mode on its Board view, as a person does from the title bar and the bar's views.</summary>
    private static BoardView BoardOf(MainWindow window)
    {
        Ui.Click(window.FindControl<ToggleButton>("AgentModeButton")!);
        AgentModePage page = window.AgentModePage ?? throw new InvalidOperationException("The Agent switch showed no Agent mode page");
        Ui.Click(page.Bar.Views[WorkspaceView.Board]);
        return page.Board;
    }

    /// <summary>Agrees to every question the window asks from now on, as a person would, keeping their titles in order.</summary>
    private static List<string> Agreed(MainWindow window)
    {
        List<string> asked = [];
        window.Confirm = (title, _, _) =>
        {
            asked.Add(title);
            return Task.FromResult(true);
        };
        return asked;
    }

    /// <summary>Types a name into the name popup open and presses Enter, as a person does.</summary>
    private static void Name(MainWindow window, string name)
    {
        Ui.WaitFor(() => window.Popup is Passenger.App.Vcs.NamePopup, $"the name popup for {name}");
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER");
        Assert.False(window.IsPopupOpen, $"The name {name} was refused: {(window.Popup as Passenger.App.Vcs.NamePopup)?.Problem}");
    }
}
