using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What Passenger makes of the list Razor's server offers in markup.</summary>
internal static class RazorCompletion
{
    /// <summary>Whether a place may be among a start tag's attributes: a tag begun before it and not ended.</summary>
    public static bool IsInTag(TextSnapshot text, int caret)
    {
        for (int at = Math.Min(caret, text.Length) - 1; at >= 0; at--)
        {
            if (text[at] is '<' or '>')
            {
                return text[at] == '<' || at > 0 && text[at - 1] == '=';
            }
        }
        return false;
    }

    /// <summary>A list in a component's tag less what its class would refuse as the page runs: HTML's attributes and events,
    /// where it takes its own parameters alone, and those the tag has already. Any other list as it is.</summary>
    public static IReadOnlyList<CompletionItem> Taken(IReadOnlyList<CompletionItem> items, ComponentTaken taken)
    {
        if (!taken.Known)
        {
            return items;
        }
        HashSet<string> open = new(taken.Parameters.Except(taken.Given, StringComparer.Ordinal), StringComparer.Ordinal);
        return [.. items.Where(i => i.Label is ['@', ..] ? !i.Label.StartsWith("@on", StringComparison.Ordinal) : open.Contains(i.Label))];
    }
}
