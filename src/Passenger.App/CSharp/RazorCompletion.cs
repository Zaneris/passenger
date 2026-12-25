using Passenger.Core;
using Passenger.Lsp;
using Passenger.Roslyn.Extension;
using Passenger.Text;

namespace Passenger.App.CSharp;

/// <summary>What Passenger makes of the list Razor's server offers in markup.</summary>
internal static class RazorCompletion
{
    /// <summary>The events most handlers are of, the first of them first; the rest follow by name.</summary>
    private static readonly string[] Usual = ["@onclick", "@onchange", "@oninput", "@onsubmit"];

    /// <summary>A list as a person looks for things in it: the events people handle first, and after a tag's <c>&lt;</c> each
    /// component by its own name, its namespace and whether its required parameters come with it said at the row's end, found
    /// by its words' beginnings alone.</summary>
    public static IReadOnlyList<CompletionItem> Fitted(IReadOnlyList<CompletionItem> items, TextSnapshot text, int caret)
    {
        string[] events = [.. items.Select(static i => i.Label).Where(IsEvent).Distinct(StringComparer.Ordinal).OrderBy(static e => Array.IndexOf(Usual, e) is >= 0 and int usual ? usual : Usual.Length)
            .ThenBy(static e => e, StringComparer.Ordinal)];
        // Below the rest, which what is typed finds as well.
        Dictionary<string, int> places = events.Select(static (label, i) => (label, i)).ToDictionary(static e => e.label, static e => -1 - e.i, StringComparer.Ordinal);
        foreach (CompletionItem item in items)
        {
            item.MatchPriority = places.GetValueOrDefault(item.Label);
        }
        return NamesTag(text, caret) ? [.. items.Select(Named)] : items;

        static bool IsEvent(string label) => label.StartsWith("@on", StringComparison.Ordinal);
    }

    /// <summary>Whether a place is in a start tag's name, or where one begins.</summary>
    private static bool NamesTag(TextSnapshot text, int caret)
    {
        int at = Math.Min(caret, text.Length);
        while (at > 0 && (char.IsLetterOrDigit(text[at - 1]) || text[at - 1] is '.' or '-' or '_' or ':'))
        {
            at--;
        }
        return at > 0 && text[at - 1] == '<';
    }

    /// <summary>An item of a tag's list shown by its name alone: "Shop.Forms.Label (and req'd attributes...)" as Label, what is
    /// around it at the row's end. It goes in, and is asked about, as the server gave it.</summary>
    private static CompletionItem Named(CompletionItem item)
    {
        int end = item.Label.IndexOf(' ', StringComparison.Ordinal) is > 0 and int space ? space : item.Label.Length;
        int start = item.Label.LastIndexOf('.', end - 1) + 1;
        string holder = item.Label[..Math.Max(0, start - 1)];
        Words? said = end < item.Label.Length ? holder.Length > 0 ? AssistWords.ComponentRequiredIn(Words.Code(holder)) : AssistWords.ComponentRequired
            : holder.Length > 0 ? Words.Code(holder) : null;
        return new CompletionItem
        {
            Label = item.Label[start..end],
            LabelDetails = said is null ? item.LabelDetails : new CompletionItemLabelDetails(null, said.Shown),
            Kind = item.Kind,
            Documentation = item.Documentation,
            SortText = item.SortText,
            InsertText = item.InsertText ?? item.Label,
            InsertTextFormat = item.InsertTextFormat,
            TextEdit = item.TextEdit,
            TextEditText = item.TextEditText,
            AdditionalTextEdits = item.AdditionalTextEdits,
            CommitCharacters = item.CommitCharacters,
            Preselect = item.Preselect,
            Command = item.Command,
            Data = item.Data,
            ByWords = true,
            Given = item,
        };
    }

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
