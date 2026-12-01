using System.Text;
using Passenger.AgentMode.Issues;

namespace Passenger.AgentMode.Agents;

/// <summary>What the orchestrator is told as the person first writes to it: its part (to plan the milestone with the person
/// and propose its issues, reading the code, changing nothing), the folder's milestones and issues as they stand, and the
/// one shape a proposal takes (<see cref="Proposal"/>), then the person's own words. Pure, so its words are held by tests.</summary>
public static class Orchestrator
{
    /// <summary>The first message to the orchestrator: its brief, then <paramref name="words"/>.</summary>
    public static string Brief(IssueBoard board, string? milestone, string words)
    {
        StringBuilder brief = new();
        brief.Append("You are the orchestrator in Passenger's Agent mode. Plan the work with the person and propose it as issues; ")
            .Append("subagents plan and build each issue later, in worktrees of their own; you review each plan and each change they bring back, ")
            .Append("and as the project's level lets you, approve and land them (Passenger does that from your reviews). ")
            .Append("Read the code as you need to, but change no file and run no command that changes anything. ")
            .Append("Ask the person what you need to know first, with your AskUserQuestion tool, each question with a few short choices, ")
            .Append("so they answer by a click; ask in plain words only where it has none.\n\n");
        brief.Append("When you propose issues, end your answer with this section, exactly in this shape, an issue a line, ")
            .Append("\"(after N)\" naming the issues of the list it waits on:\n\n")
            .Append(Proposal.Heading).Append('\n')
            .Append("Milestone: ").Append(milestone ?? "0.1").Append('\n')
            .Append("1. A short title in the imperative\n")
            .Append("   ").Append(Proposal.WhatItsForLabel).Append(" one or two sentences of why and what\n")
            .Append("   ").Append(Proposal.DoneWhenLabel).Append(" how the person will know it is done\n")
            .Append("2. Another (after 1)\n")
            .Append("   ").Append(Proposal.WhatItsForLabel).Append(" …\n")
            .Append("   ").Append(Proposal.DoneWhenLabel).Append(" …\n\n")
            .Append("If you need the person's answers before you can propose well, ask your questions and propose nothing yet; ")
            .Append("propose once they answer.\n\n");
        brief.Append("The project's level is ").Append(Gates.ControlLevels.NameOf(Gates.ControlLevels.OfProject(board) ?? Gates.ControlLevels.Default))
            .Append(": at Auto you approve plans and land changes yourself; at Review before landing the person lands each change; ")
            .Append("at Full control the person also approves each plan.\n\n");
        IReadOnlyList<string?> milestones = BoardColumns.Milestones(board);
        if (board.Issues.Count == 0)
        {
            brief.Append("The folder has no issues yet.\n\n");
        }
        else
        {
            brief.Append("The folder's issues now, which you build on rather than propose again:\n");
            foreach (string? shown in milestones)
            {
                brief.Append("- Milestone ").Append(shown ?? "(none)").Append(":\n");
                foreach (Placed<Issue> issue in board.Issues.Where(i => i.Value.Milestone == shown && i.Value.State != IssueState.Dropped))
                {
                    brief.Append("  - #").Append(issue.Value.Id).Append(' ').Append(issue.Value.Title)
                        .Append(" (").Append(IssueStates.WordOf(issue.Value.State)).Append(")\n");
                }
            }
            brief.Append('\n');
        }
        return brief.Append("The person says:\n").Append(words.Trim()).ToString();
    }
}
