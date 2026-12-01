using System.Globalization;
using Passenger.Text;

namespace Passenger.AgentMode.Agents;

/// <summary>One issue an orchestrator proposes: its title, the issues of the proposal it waits on by their place there
/// (from 1), and what it is for and when it is done, where the orchestrator said.</summary>
public sealed record ProposedIssue(string Title, IReadOnlyList<int> After, string? WhatItsFor = null, string? DoneWhen = null);

/// <summary>Issues the orchestrator proposes in an answer: a "## Proposed issues" section, an optional "Milestone: 0.5" line,
/// then a numbered line an issue, "2. Fix price rounding (after 1)" waiting on the first, each followed where it says by
/// indented "What it's for:" and "Done when:" lines. Only the person's Add makes them.</summary>
public sealed record Proposal(string? Milestone, IReadOnlyList<ProposedIssue> Issues)
{
    public const string Heading = "## Proposed issues";

    public const string WhatItsForLabel = "What it's for:";

    public const string DoneWhenLabel = "Done when:";

    /// <summary>The proposal an answer carries, or null where it carries none.</summary>
    public static Proposal? Of(string answer)
    {
        int start = answer.IndexOf(Heading, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }
        string? milestone = null;
        List<ProposedIssue> issues = [];
        for (int at = TextNavigation.NextLineStart(answer, start); at < answer.Length; at = TextNavigation.NextLineStart(answer, at))
        {
            string raw = answer[at..TextNavigation.LineEnd(answer, at)];
            string line = raw.Trim();
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                break;
            }
            if (line.StartsWith("Milestone:", StringComparison.OrdinalIgnoreCase))
            {
                milestone = line["Milestone:".Length..].Trim() is { Length: > 0 } named ? named : null;
                continue;
            }
            if (issues.Count > 0 && raw.Length > 0 && char.IsWhiteSpace(raw[0]))
            {
                string said = line.TrimStart('-', '*', ' ');
                if (said.StartsWith(WhatItsForLabel, StringComparison.OrdinalIgnoreCase))
                {
                    issues[^1] = issues[^1] with { WhatItsFor = said[WhatItsForLabel.Length..].Trim() };
                }
                else if (said.StartsWith(DoneWhenLabel, StringComparison.OrdinalIgnoreCase))
                {
                    issues[^1] = issues[^1] with { DoneWhen = said[DoneWhenLabel.Length..].Trim() };
                }
                continue;
            }
            int dot = line.IndexOf(". ", StringComparison.Ordinal);
            if (dot <= 0 || !int.TryParse(line.AsSpan(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                continue;
            }
            string title = line[(dot + 2)..].Trim();
            List<int> after = [];
            int open = title.LastIndexOf("(after ", StringComparison.Ordinal);
            if (open > 0 && title.EndsWith(')'))
            {
                foreach (string part in title[(open + 7)..^1].Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int place))
                    {
                        after.Add(place);
                    }
                }
                title = title[..open].Trim();
            }
            if (title.Length > 0)
            {
                issues.Add(new ProposedIssue(title, after));
            }
        }
        return issues.Count == 0 ? null : new Proposal(milestone, issues);
    }
}
