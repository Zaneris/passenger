using Avalonia.Controls;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Agents;

/// <summary>How the person answered the question offering to connect the agents found.</summary>
public enum AgentsAnswer
{
    Connect,
    NotNow,
    Never,
}

/// <summary>The question a window asks once when it finds agents installed that Passenger is not connected to: what an
/// agent gains, each agent found by its own name, ticked, with Everywhere or This project where it has both, what the
/// two mean, and Connect, Not Now or Don't Ask Again. Exactly what Connect would run or write for those ticked, and the
/// Passenger an agent's settings name where that one is gone, are folded under What Connect changes, which opens and
/// closes. It comes on its own, so no key answers Connect: Enter is no answer, Escape and closing are Not Now; and only
/// the person answers it, never an agent's input (<see cref="AgentConnector.PersonsAlone"/>).</summary>
public sealed class AgentsFoundDialog : IdeWindow
{
    private readonly List<(AgentOffer Offer, CheckBox Box, FormDropDown? Scope)> rows = [];

    public AgentsFoundDialog(IReadOnlyList<AgentOffer> offers)
    {
        Connect = new() { [ShownWords.ContentProperty] = AgentWords.Connect, Classes = { StyleClasses.Primary } };
        Connect.Click += (_, _) => Answer(AgentsAnswer.Connect);
        NotNow = DialogFooter.Cancel(() => Answer(AgentsAnswer.NotNow), SettingsWords.NotNow);
        Never = new() { [ShownWords.ContentProperty] = AgentWords.DontAskAgainAnswer };
        Never.Click += (_, _) => Answer(AgentsAnswer.Never);

        StackPanel agents = new() { Spacing = Gaps.Small };
        foreach (AgentOffer offer in offers)
        {
            CheckBox box = new() { [ShownWords.ContentProperty] = offer.State.Surface.Name, IsChecked = true };
            box.IsCheckedChanged += (_, _) => ShowChanges();
            FormDropDown? scope = offer is { Everywhere.Plan: not null, Project.Plan: not null }
                ? new() { ItemsSource = DropDown.Choices([AgentWords.ScopeEverywhere, AgentWords.ScopeProject]), SelectedIndex = 0 } : null;
            DockPanel row = new();
            if (scope is not null)
            {
                scope.SelectionChanged += (_, _) => ShowChanges();
                DockPanel.SetDock(scope, Dock.Right);
                row.Children.Add(scope);
            }
            row.Children.Add(box);
            agents.Children.Add(row);
            rows.Add((offer, box, scope));
        }
        Changes.Rows.Spacing = Gaps.Tight;
        ShowChanges();
        List<Control> said = [DialogFooter.Paragraph(AgentWords.AgentsFoundSays), agents];
        if (rows.Any(row => row.Scope is not null))
        {
            said.Add(MutedText.Wrapped(AgentWords.AgentsFoundScopes));
        }
        said.Add(new StackPanel { Spacing = Gaps.Tight, Children = { Changes.Opener, Changes.Rows } });
        DialogFooter.Question(this, AgentWords.AgentsFoundTitle, said, DialogFooter.Answers(Connect, NotNow, Never));
    }

    /// <summary>What Connect changes: for each agent ticked the command it runs or the file it writes, under it the
    /// Passenger its settings name where that one is gone, then where to connect and disconnect them later; shown while
    /// it is open.</summary>
    public FormFold Changes { get; } = new() { Said = AgentWords.AgentsFoundChanges };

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

    /// <summary>What Connect would do now, a line an agent ticked, in from the link that opens them.</summary>
    private void ShowChanges()
    {
        Changes.Rows.Children.Clear();
        foreach ((AgentOffer offer, CheckBox box, FormDropDown? scope) in rows)
        {
            if (box.IsChecked != true)
            {
                continue;
            }
            AgentPlan plan = PlanOf(offer, scope);
            Words agent = plan.Surface.Name;
            Add(plan.Commands.Count > 0 ? AgentWords.PlanRuns(agent, Words.Code(AgentConnector.Shown(plan))) : AgentWords.PlanWrites(agent, plan.FileShown ?? string.Empty), 1);
            if (offer.State.Stale is [{ } stale, ..])
            {
                Add(AgentWords.AgentStale(offer.Machine.Shown(stale.Program, null)), 2);
            }
        }
        Add(AgentWords.AgentsFoundLater(SettingsDialog.PlaceOf(SettingsDialog.AgentsPage)), 1);

        void Add(Words line, int depth)
        {
            TextBlock said = MutedText.Wrapped(line);
            said.Margin = ListRow.Indent(depth);
            Changes.Rows.Children.Add(said);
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
