using Avalonia.Controls;
using Avalonia.Layout;
using Passenger.AgentMode.Issues;

namespace Passenger.App.AgentMode;

/// <summary>The one thing that waits for the person elsewhere, over the workspace's middle pane: an agent's ask, then a
/// plan or a change waiting, oldest first, with its button; hidden while nothing but the issue shown waits.</summary>
public sealed class NextForYou : UserControl
{
    private readonly TextBlock said = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
    private (int Issue, NextStep Step)? offered;

    public NextForYou()
    {
        TextBlock what = new() { Classes = { StyleClasses.Strong }, Text = "Next for you", VerticalAlignment = VerticalAlignment.Center };
        what.Bind(TextBlock.ForegroundProperty, what.GetResourceObservable(TokenKeys.Warning));
        GoButton.Classes.Add(StyleClasses.Primary);
        GoButton.Click += (_, _) =>
        {
            if (offered is { } next)
            {
                Requested?.Invoke(this, next);
            }
        };
        DockPanel.SetDock(what, Dock.Left);
        DockPanel.SetDock(GoButton, Dock.Right);
        said.Margin = new Avalonia.Thickness(Gaps.Wide, 0);
        Content = new Border { Classes = { StyleClasses.DecisionBar }, Child = new DockPanel { Children = { what, GoButton, said } } };
        IsVisible = false;
    }

    public Button GoButton { get; } = new() { Name = "NextForYou" };

    /// <summary>The issue and step the person asked for.</summary>
    public event EventHandler<(int Issue, NextStep Step)>? Requested;

    /// <summary>What the strip says, as drawn; empty while hidden.</summary>
    public string Said => IsVisible ? $"{said.Text} · {GoButton.Content}" : "";

    /// <summary>Shows the first thing waiting for the person but on <paramref name="shown"/>.</summary>
    public void Show(IssueBoard board, int? shown, IReadOnlyList<AgentAsk> asks)
    {
        IReadOnlyList<Issue> waiting = [.. BoardColumns.WaitingInTurn(board).Where(i => i.Id != shown)];
        AgentAsk? ask = asks.FirstOrDefault(a => a.Issue != shown);
        int more = waiting.Count + asks.Count(a => a.Issue != shown) - 1;
        string after = more > 0 ? $" · {more} more wait" : "";
        if (ask is not null)
        {
            Offer(ask.Issue, NextStep.None, $"#{ask.Issue}'s agent asks you something{after}", "Answer");
        }
        else if (waiting.FirstOrDefault() is { } stuck && Passenger.AgentMode.Agents.Dispatch.Needs(stuck))
        {
            Offer(stuck.Id, NextStep.None, $"#{stuck.Id} {stuck.Title}: the orchestrator stopped and needs you{after}", $"Answer #{stuck.Id}");
        }
        else if (waiting.FirstOrDefault() is { } issue)
        {
            bool plan = issue.State == IssueState.PlanWaiting;
            Offer(issue.Id, plan ? NextStep.ReviewPlan : NextStep.ReviewChange,
                $"#{issue.Id} {issue.Title}: its {(plan ? "plan" : "change")} is ready{after}", plan ? $"Review #{issue.Id}'s plan" : $"Review #{issue.Id}'s change");
        }
        else
        {
            offered = null;
            IsVisible = false;
        }
    }

    private void Offer(int issue, NextStep step, string words, string button)
    {
        offered = (issue, step);
        said.Text = words;
        GoButton.Content = button;
        IsVisible = true;
    }
}
