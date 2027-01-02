using System.Globalization;
using System.Text.RegularExpressions;

namespace Passenger.Workspace;

/// <summary>One thing the native AOT compiler found in a whole program that may not work once published: its code (IL3050),
/// the member it is in as the compiler writes it ("Dapper.SqlMapper.Query(IDbConnection)"), what it says, and the line
/// it is at where its assembly's symbols name one.</summary>
public sealed record AotFinding(string Code, string? Member, string Message, string? File, int Line);

/// <summary>What the compiler wrote read into findings, each once.</summary>
public static partial class AotFindings
{
    /// <summary>A line of the compiler's as a finding; null for any other.</summary>
    public static AotFinding? Read(string line)
    {
        if (Finding().Match(line) is not { Success: true } match)
        {
            return null;
        }
        string said = match.Groups["said"].Value;
        // A member ends at the first ": " outside its brackets, whose parameters' types hold none.
        int end = said.IndexOf(": ", StringComparison.Ordinal);
        bool placed = match.Groups["line"].Success;
        return new AotFinding(match.Groups["code"].Value, end > 0 ? said[..end] : null, end > 0 ? said[(end + 2)..] : said,
            placed ? match.Groups["file"].Value : null, placed ? int.Parse(match.Groups["line"].Value, CultureInfo.InvariantCulture) : 0);
    }

    [GeneratedRegex(@"^(?<file>.+?)(?:\((?<line>\d+)(?:,\d+)?\))?: (?:Trim analysis |AOT analysis )?(?:warning|error) (?<code>IL\d{4}): (?<said>.+)$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Finding();
}
