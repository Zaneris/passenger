using System.Globalization;
using System.Text.RegularExpressions;

namespace Passenger.AgentMode.Agents;

/// <summary>How a test run went, as a test answer's "Counts: 44 passed, 4 failed" line says it; the failing tests named
/// after it ("Failed: ReceiptTests.ZeroRatedLine").</summary>
public sealed record TestCounts(int Passed, int Failed, IReadOnlyList<string> Failing)
{
    public const string CountsLabel = "Counts:";
    public const string FailedLabel = "Failed:";

    /// <summary>What an answer's lines say of its run, or null where it says no counts.</summary>
    public static TestCounts? Of(string answer)
    {
        int? passed = null;
        int failed = 0;
        List<string> failing = [];
        foreach (string raw in answer.ReplaceLineEndings("\n").Split('\n'))
        {
            string line = raw.Trim().TrimStart('-', '*', ' ').Trim();
            if (line.StartsWith(CountsLabel, StringComparison.OrdinalIgnoreCase))
            {
                foreach (Match counted in Counted.Matches(line))
                {
                    int n = int.Parse(counted.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (counted.Groups[2].Value.Equals("passed", StringComparison.OrdinalIgnoreCase))
                    {
                        passed = n;
                    }
                    else
                    {
                        failed = n;
                    }
                }
            }
            else if (line.StartsWith(FailedLabel, StringComparison.OrdinalIgnoreCase) && line[FailedLabel.Length..].Trim() is { Length: > 0 } name)
            {
                failing.Add(name);
            }
        }
        return passed is { } p ? new TestCounts(p, failed, failing) : null;
    }

    /// <summary>The counts as a History line says them, read back by <see cref="OfHistory"/>.</summary>
    public string Said(int run) => $"Tests, try {run}: {Passed} passed, {Failed} failed" + (Failing.Count > 0 ? " · " + string.Join(", ", Failing.Take(3)) : "");

    /// <summary>Each try's counts an issue's History lines tell, oldest first.</summary>
    public static IReadOnlyList<(int Run, TestCounts Counts)> OfHistory(IEnumerable<string> history)
    {
        List<(int, TestCounts)> tries = [];
        foreach (string line in history)
        {
            if (Tried.Match(line) is { Success: true } tried)
            {
                string[] names = tried.Groups[4].Success ? [.. tried.Groups[4].Value.Split(", ")] : [];
                tries.Add((int.Parse(tried.Groups[1].Value, CultureInfo.InvariantCulture),
                    new TestCounts(int.Parse(tried.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(tried.Groups[3].Value, CultureInfo.InvariantCulture), names)));
            }
        }
        return tries;
    }

    private static readonly Regex Counted = new(@"(\d+)\s+(passed|failed)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    private static readonly Regex Tried = new(@"Tests, try (\d+): (\d+) passed, (\d+) failed(?: · (.+))?$", RegexOptions.NonBacktracking);
}
