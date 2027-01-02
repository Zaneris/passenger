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

    /// <summary>Each file's text as the draft first read it, null for one not there; none while there is no draft.</summary>
    private Dictionary<string, TextSnapshot?>? began;

    /// <summary>A draft begins: from now on a file reads as it first did, whatever is typed in it meanwhile, so every change is
    /// of one text and <see cref="Changes"/> knows the one it began from.</summary>
    public void Begin()
    {
        LetGo();
        began = new Dictionary<string, TextSnapshot?>(PathNames.Comparer);
    }

    /// <summary>A file's text in the draft, else as the draft began, else the window's.</summary>
    public TextSnapshot? Of(string path)
    {
        if (drafted.GetValueOrDefault(path) is { } changed)
        {
            return changed;
        }
        if (began is null)
        {
            return texts(path);
        }
        if (!began.TryGetValue(path, out TextSnapshot? first))
        {
            began[path] = first = texts(path);
        }
        return first;
    }

    /// <summary>Takes a change's edits of each file, and whether any is another text for it; none is ever refused, as nobody else changes a draft.</summary>
    public bool Take(IReadOnlyList<XamlFileChange> changes)
    {
        bool changed = false;
        foreach (XamlFileChange change in changes)
        {
            string now = Of(change.Path)?.ToString() ?? string.Empty;
            string taken = change.Made ?? TextEdit.Applied(now, change.Edits?.Invoke(now) ?? []);
            changed |= taken != now;
            drafted[change.Path] = TextSnapshot.From(taken);
        }
        return changed;
    }

    /// <summary>What the draft comes to, a change a file, each made only where the file still has the text the draft began from: one changed
    /// since is refused as it is written, and the others with it, never written over.</summary>
    public IReadOnlyList<XamlFileChange> Changes() =>
    [
        .. drafted.Select(file => (file.Key, Before: began?.GetValueOrDefault(file.Key)?.ToString(), After: file.Value.ToString())).Where(file => file.Before != file.After)
            .Select(file => file.Before is { } before
                ? new XamlFileChange(file.Key, now => now == before ? [TextEdit.Between(before, file.After)] : [])
                : new XamlFileChange(file.Key, null, file.After)),
    ];

    public void LetGo()
    {
        drafted.Clear();
        began = null;
    }
}
