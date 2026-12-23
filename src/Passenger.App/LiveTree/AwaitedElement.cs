using System.Globalization;
using System.Text.RegularExpressions;

namespace Passenger.App.LiveTree;

/// <summary>What a screenshot's <c>--wait-for</c> names in Passenger's windows: an element as an agent's app_tree finds one, or
/// words an editor shows; <c>no</c> before it for none in sight (<c>no EmptyState</c>), <c>{Property>=N}</c> after it for one
/// whose property has come to a number (<c>Sparkline{Count>=50}</c>, a chart of fifty readings).</summary>
public sealed partial record AwaitedElement(string Query, bool None, string? Property, double Least)
{
    /// <summary>Reads one, an <see cref="ArgumentException"/> saying why for what names nothing.</summary>
    public static AwaitedElement Read(string text)
    {
        Match read = Written().Match(text);
        string query = read.Groups["query"].Value;
        _ = AppQuery.WordsOf(query);
        return new AwaitedElement(query, read.Groups["no"].Success, read.Groups["property"] is { Success: true, Value: { } property } ? property : null,
            read.Groups["least"].Success ? double.Parse(read.Groups["least"].ValueSpan, CultureInfo.InvariantCulture) : 0);
    }

    [GeneratedRegex(@"^(?<no>no\s+)?(?<query>.*?)(?:\{(?<property>\w+)>=(?<least>[0-9]+)\})?$", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Written();
}
