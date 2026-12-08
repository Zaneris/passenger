using Avalonia.Controls;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Mcp;

/// <summary>How the person answered the question offering to connect the agents found.</summary>
public enum AgentsAnswer
{
    Connect,
    NotNow,
    Never,
}

/// <summary>The question a window asks once when it finds agents installed that Passenger is not connected to: what an
/// agent gains, each agent found by its own name, ticked, with Everywhere or This project where it has both (and the
/// Passenger its settings name where that one is gone), exactly what Connect would run or write for those ticked, and
/// Connect, Not Now or Don't Ask Again. It comes on its own, so no key
/// answers Connect: Enter is no answer, Escape and closing are Not Now; and only the person answers it, never an agent's
/// input (<see cref="AgentConnector.PersonsAlone"/>).</summary>
public sealed class AgentsFoundDialog : IdeWindow
{
    private readonly List<(AgentOffer Offer, CheckBox Box, FormDropDown? Scope)> rows = [];
    private readonly StackPanel changes = new() { Spacing = Gaps.Tight };
    private readonly Func<string, string> shown;

    /// <param name="shown">A file's path as the window shows it: from the open folder where it lies in it.</param>
    public AgentsFoundDialog(IReadOnlyList<AgentOffer> offers, Func<string, string> shown)
    {
        this.shown = shown;
        Connect = new() { [ShownWords.ContentProperty] = McpWords.Connect, Classes = { StyleClasses.Primary } };
        Connect.Click += (_, _) => Answer(AgentsAnswer.Connect);
        NotNow = DialogFooter.Cancel(() => Answer(AgentsAnswer.NotNow), SettingsWords.NotNow);
        Never = new() { [ShownWords.ContentProperty] = McpWords.DontAskAgainAnswer };
        Never.Click += (_, _) => Answer(AgentsAnswer.Never);

        StackPanel agents = new() { Spacing = Gaps.Small };
        foreach (AgentOffer offer in offers)
        {
            CheckBox box = new() { [ShownWords.ContentProperty] = offer.State.Surface.Name, IsChecked = true };
            box.IsCheckedChanged += (_, _) => ShowChanges();
            FormDropDown? scope = offer is { Everywhere.Plan: not null, Project.Plan: not null }
                ? new() { ItemsSource = DropDown.Choices([McpWords.ScopeEverywhere, McpWords.ScopeProject]), SelectedIndex = 0 } : null;
            DockPanel row = new();
            if (scope is not null)
            {
                scope.SelectionChanged += (_, _) => ShowChanges();
                DockPanel.SetDock(scope, Dock.Right);
                row.Children.Add(scope);
            }
            row.Children.Add(box);
            agents.Children.Add(row);
            if (offer.State.Stale is [{ } stale, ..])
            {
                agents.Children.Add(MutedText.Wrapped(McpWords.AgentStale(stale.Program)));
            }
            rows.Add((offer, box, scope));
        }
        ShowChanges();
        List<Control> said = [DialogFooter.Paragraph(McpWords.AgentsFoundSays), agents];
        if (rows.Any(row => row.Scope is not null))
        {
            said.Add(MutedText.Wrapped(McpWords.AgentsFoundScopes));
        }
        said.AddRange([MutedText.Wrapped(McpWords.AgentsFoundChanges), changes, MutedText.Wrapped(McpWords.AgentsFoundLater(SettingsDialog.PlaceOf(SettingsDialog.AgentsPage)))]);
        DialogFooter.Question(this, McpWords.AgentsFoundTitle, said, DialogFooter.Answers(Connect, NotNow, Never));
    }

    /// <summary>The answers, as a test presses them.</summary>
    public Button Connect { get; }

    public Button NotNow { get; }

    public Button Never { get; }

    /// <summary>Each agent's box, by its id, as a test ticks or clears it.</summary>
    public IReadOnlyDictionary<string, CheckBox> Boxes => rows.ToDictionary(row => row.Offer.State.Surface.Id, row => row.Box, StringComparer.Ordinal);

    /// <summary>The agents offered, by their ids, in the dialog's order.</summary>
    public IReadOnlyList<string> Offered => [.. rows.Select(row => row.Offer.State.Surface.Id)];

    /// <summary>The person's answer, once they gave one: what the window, which shows the question without waiting on it,
    /// reads as it closes; none where it was closed otherwise.</summary>
    public AgentsAnswer? Answered { get; private set; }

    /// <summary>The plans of the agents ticked, each as its row's scope says.</summary>
    public IReadOnlyList<AgentPlan> Chosen => [.. rows.Where(row => row.Box.IsChecked == true).Select(row => PlanOf(row.Offer, row.Scope))];

    private static AgentPlan PlanOf(AgentOffer offer, FormDropDown? scope) =>
        (scope?.SelectedIndex == 1 ? offer.Project.Plan : offer.Everywhere.Plan ?? offer.Project.Plan)!;

    /// <summary>What Connect would do now, a line an agent ticked.</summary>
    private void ShowChanges()
    {
        changes.Children.Clear();
        foreach (AgentPlan plan in Chosen)
        {
            Words agent = plan.Surface.Name;
            changes.Children.Add(MutedText.Wrapped(plan.Commands.Count > 0 ? McpWords.PlanRuns(agent, Words.Code(AgentConnector.Shown(plan)))
                : McpWords.PlanWrites(agent, shown(plan.File ?? string.Empty))));
        }
    }

    private void Answer(AgentsAnswer said)
    {
        if (AgentAsks.PersonsAlone(AgentConnector.PersonsAlone))
        {
            return;
        }
        Answered = said;
        Close(said);
    }
}
