using System.Diagnostics.CodeAnalysis;
using Passenger.Lsp;

namespace Passenger.App.CSharp;

/// <summary>A language's own completion list, each item with what describes it on the list's card, as the list last opened
/// gave them.</summary>
internal sealed class DescribedItems<TSaid>(CodeCompletion completion)
{
    private readonly Dictionary<CompletionItem, TSaid> described = [];

    /// <summary>Opens the list <paramref name="list"/> makes of the items, each described as given; closes it where there
    /// are none.</summary>
    public void Show(IReadOnlyList<(CompletionItem Item, TSaid Said)> items, Func<IReadOnlyList<CompletionItem>, CodeCompletion.Completion> list)
    {
        if (items.Count == 0)
        {
            completion.Close();
            return;
        }
        described.Clear();
        foreach ((CompletionItem item, TSaid said) in items)
        {
            described[item] = said;
        }
        completion.Open(list([.. items.Select(i => i.Item)]));
    }

    /// <summary>What describes an item of the list last opened.</summary>
    public bool TryGet(CompletionItem item, [MaybeNullWhen(false)] out TSaid said) => described.TryGetValue(item, out said);
}
