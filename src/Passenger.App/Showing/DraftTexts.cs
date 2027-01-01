using System.Text.RegularExpressions;
using Passenger.Core;
using Passenger.Text;
using Passenger.Xaml.Features;

namespace Passenger.App.Showing;

/// <summary>Files' texts as several changes leave them, each made on the one before, while none is written: a design over them
/// draws what the changes come to, and they are then written at once, or let go of. A UI-thread object.</summary>
/// <param name="texts">A file's text as the window has it; null for one not there.</param>
internal sealed class DraftTexts(Func<string, TextSnapshot?> texts)
{
    private readonly Dictionary<string, TextSnapshot> drafted = new(PathNames.Comparer);

    /// <summary>A file's text in the draft, else the window's.</summary>
    public TextSnapshot? Of(string path) => drafted.GetValueOrDefault(path) ?? texts(path);

    /// <summary>Takes a change's edits of each file; none is ever refused, as nobody else changes a draft.</summary>
    public void Take(IReadOnlyList<XamlFileChange> changes)
    {
        foreach (XamlFileChange change in changes)
        {
            string now = Of(change.Path)?.ToString() ?? string.Empty;
            drafted[change.Path] = TextSnapshot.From(change.Made ?? TextEdit.Applied(now, change.Edits?.Invoke(now) ?? []));
        }
    }

    /// <summary>Gives a name a change made up another, in every file it changed.</summary>
    public void Rename(string made, string name)
    {
        Regex whole = new($@"\b{Regex.Escape(made)}\b", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        foreach ((string path, TextSnapshot text) in drafted.ToList())
        {
            drafted[path] = TextSnapshot.From(whole.Replace(text.ToString(), name));
        }
    }

    /// <summary>What the draft comes to, a change a file, each made only where the file still has the text it began from.</summary>
    public IReadOnlyList<XamlFileChange> Changes() =>
    [
        .. drafted.Select(file => (file.Key, Before: texts(file.Key)?.ToString(), After: file.Value.ToString())).Where(file => file.Before != file.After)
            .Select(file => file.Before is { } before
                ? new XamlFileChange(file.Key, now => now == before ? [TextEdit.Between(before, file.After)] : [])
                : new XamlFileChange(file.Key, null, file.After)),
    ];

    public void LetGo() => drafted.Clear();
}
