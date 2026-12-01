namespace Passenger.AgentMode.Agents;

/// <summary>An agent's report on its change as Review mode shows it: its first paragraph as the summary, what it says
/// is worth the person's look (the lines under a "Worth a look" heading or label, which the test prompt asks for), and
/// the whole report without its file's own headings or the tests' verdict line.</summary>
public sealed record ChangeReport(string Summary, IReadOnlyList<string> WorthALook, string Whole)
{
    public const string WorthALookLabel = "Worth a look";

    private const string ReportHeading = "## The agent's report";

    /// <summary>The report a review file holds.</summary>
    public static ChangeReport Of(string text)
    {
        string body = text.ReplaceLineEndings("\n");
        int heading = body.IndexOf(ReportHeading, StringComparison.Ordinal);
        if (heading >= 0)
        {
            body = body[(heading + ReportHeading.Length)..];
        }
        List<string> kept = [];
        List<string> worth = [];
        bool inWorth = false;
        foreach (string line in body.Split('\n'))
        {
            string bare = line.Trim().TrimStart('#').Trim().Trim('*').Trim();
            if (line.Trim().Equals(IssueRun.TestsPassed, StringComparison.OrdinalIgnoreCase)
                || line.Trim().Equals(IssueRun.TestsFailed, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (bare.StartsWith(WorthALookLabel, StringComparison.OrdinalIgnoreCase))
            {
                inWorth = true;
                string rest = bare[WorthALookLabel.Length..].TrimStart(':', ' ').Trim();
                if (rest.Length > 0)
                {
                    worth.Add(rest);
                }
                continue;
            }
            if (inWorth)
            {
                if (line.TrimStart().StartsWith('#'))
                {
                    inWorth = false;
                }
                else
                {
                    if (line.TrimStart().TrimStart('-', '*', ' ').Trim() is { Length: > 0 } point)
                    {
                        worth.Add(point);
                    }
                    else if (worth.Count > 0)
                    {
                        inWorth = false;
                    }
                    continue;
                }
            }
            kept.Add(line);
        }
        string whole = string.Join('\n', kept).Trim('\n', ' ');
        return new ChangeReport(SummaryOf(whole), worth, whole);
    }

    /// <summary>The first paragraph that is words, not a heading, a list or code.</summary>
    private static string SummaryOf(string whole)
    {
        foreach (string paragraph in whole.Split("\n\n"))
        {
            string first = paragraph.TrimStart();
            if (first.Length > 0 && first[0] is not ('#' or '-' or '*' or '`' or '|' or '>'))
            {
                return paragraph.Trim().ReplaceLineEndings(" ");
            }
        }
        return "";
    }
}
