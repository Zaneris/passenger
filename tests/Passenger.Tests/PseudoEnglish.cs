using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;

namespace Passenger.Tests;

/// <summary>English a window shows in the pseudo-locale, where every word of Passenger's reads accented and bracketed: a
/// word outside brackets, of plain letters, that Passenger's own English says somewhere (a word of a .resx under src/), in
/// what a window shows (a text, a tip, a field's placeholder, an accessible name, a list's items) and what a screen reader
/// hears of it (each control's name, help and status, a tree's row's among them; what the window tells), but for code (an editor's, or words in the code's font), what a person typed, a path, a file's
/// name, an identifier, a word in capitals (an acronym, initials, a placeholder) and names given as names (a folder's, its
/// Git history's, a product's), each taken out before the words are read wherever it stands whole, never inside a longer
/// word or number.</summary>
internal sealed partial class PseudoEnglish
{
    private static readonly Lazy<HashSet<string>> Dictionary = new(ReadDictionary);

    private readonly List<string> names = [];
    private readonly HashSet<string> told = new(StringComparer.Ordinal);

    /// <summary>What was found, each naming where it showed, what shows it and the English it holds.</summary>
    public List<string> Found { get; } = [];

    /// <summary>Takes <paramref name="name"/> as a name wherever it shows whole: its words are no English there.</summary>
    public void Name(string name)
    {
        if (name.Trim().Length > 1 && !names.Contains(name.Trim()))
        {
            names.Add(name.Trim());
            names.Sort((a, b) => b.Length.CompareTo(a.Length));
        }
    }

    /// <summary>Reads everything <paramref name="within"/> shows, each finding named by <paramref name="where"/>, the names of
    /// <paramref name="here"/> taken as names there alone.</summary>
    public void Read(string where, Visual within, params IEnumerable<string> here)
    {
        string[] apart = [.. here];
        foreach ((Control control, string what, string text) in Shown(within))
        {
            if (English(apart.Aggregate(text, WithoutWhole)) is { Length: > 0 } english && told.Add(text))
            {
                Found.Add($"{where}: {control.GetType().Name} {control.Name} {what} \"{text}\" ({english})");
            }
        }
    }

    /// <summary>Reads words a screen reader was told (<see cref="Passenger.App.Announcer"/>), which no window shows.</summary>
    public void Hear(IEnumerable<string> words)
    {
        foreach (string text in words)
        {
            if (English(text) is { Length: > 0 } english && told.Add(text))
            {
                Found.Add($"Told a screen reader: \"{text}\" ({english})");
            }
        }
    }

    /// <summary>The English words outside brackets in <paramref name="text"/>, apart by spaces; empty for none.</summary>
    public string English(string text)
    {
        string outside = Outside(text);
        foreach (string name in names)
        {
            outside = WithoutWhole(outside, name);
        }
        List<string> english = [];
        foreach (string token in outside.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            string word = token.Trim(Punctuation);
            // Names: a path, code or a moment (a/b, a_b, 12:30), a word in capitals, words run together (EndOfFileToken), a hash.
            if (word.IndexOfAny(Named) >= 0 || word.Length > 1 && word.All(c => !char.IsLower(c)) || Joined().IsMatch(word) || Hash().IsMatch(word))
            {
                continue;
            }
            english.AddRange(Parts(word).Where(p => p.Length > 1 && Dictionary.Value.Contains(p)));
        }
        return string.Join(' ', english);
    }

    private static readonly char[] Punctuation = ['.', ',', ';', ':', '!', '?', '…', '"', '\'', '(', ')', '“', '”', '‘', '’', '·', '-', '–', '—', '|', '›'];

    private static readonly char[] Named = ['.', '/', '\\', '_', '@', ':', '=', '<', '>', '{', '}', '$', '#', '`', '[', ']', '(', ')'];

    /// <summary>The text with each place a name stands whole, no word's character beside it, put out as a space: "index"
    /// is no name inside ".noindex", nor "85" inside "85581".</summary>
    private static string WithoutWhole(string text, string name)
    {
        System.Text.StringBuilder? kept = null;
        int from = 0;
        for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            int end = at + name.Length;
            if (at < from || at > 0 && Passenger.Text.WordCharacters.IsWord(text[at - 1]) || end < text.Length && Passenger.Text.WordCharacters.IsWord(text[end]))
            {
                continue;
            }
            kept ??= new System.Text.StringBuilder(text.Length);
            kept.Append(text, from, at - from).Append(' ');
            from = end;
        }
        return kept is null ? text : kept.Append(text, from, text.Length - from).ToString();
    }

    /// <summary>What a window shows that a person reads, but the code an editor draws and what a person typed.</summary>
    private static IEnumerable<(Control Control, string What, string Text)> Shown(Visual within)
    {
        foreach (Control control in within.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0))
        {
            if (control.FindAncestorOfType<Passenger.Editor.CodeEditor>(includeSelf: true) is not null || IsCode(control))
            {
                continue;
            }
            if (control is TextBlock { Text: { Length: > 0 } text } && control.FindAncestorOfType<TextBox>() is null)
            {
                yield return (control, "text", text);
            }
            if (control is TextBox { PlaceholderText: { Length: > 0 } placeholder })
            {
                yield return (control, "placeholder", placeholder);
            }
            if (ToolTip.GetTip(control) is string { Length: > 0 } tip)
            {
                yield return (control, "tip", tip);
            }
            if (AutomationProperties.GetName(control) is { Length: > 0 } name)
            {
                yield return (control, "name", name);
            }
            Avalonia.Automation.Peers.AutomationPeer peer = Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(control);
            foreach ((string what, string? heard) in ((string, string?)[])[("name", peer.GetName()), ("help", peer.GetHelpText()), ("status", peer.GetItemStatus())])
            {
                if (heard is { Length: > 0 })
                {
                    // A row is heard by all it shows, its code among them (a live template's abbreviation), as is its box by it.
                    yield return (control, $"{what} as a reader hears it", (AutomationProperties.GetLabeledBy(control) as Visual ?? control).GetVisualDescendants().OfType<TextBlock>().Where(IsCode)
                        .Aggregate(heard, (rest, code) => code.Text is { Length: > 0 } written ? WithoutWhole(rest, written) : rest));
                }
            }
            if (control is ItemsControl { ItemsSource: IEnumerable<string> items })
            {
                foreach (string item in items)
                {
                    yield return (control, "item", item);
                }
            }
        }
    }

    /// <summary>Whether a control draws its text in the code's font.</summary>
    private static bool IsCode(Control control) =>
        control.TryFindResource(Passenger.Editor.CodeFonts.Key, out object? code) && Equals(code, Avalonia.Controls.Documents.TextElement.GetFontFamily(control));

    /// <summary>Text outside the brackets the pseudo-locale says Passenger's words in, nested ones counted.</summary>
    private static string Outside(string text)
    {
        System.Text.StringBuilder outside = new(text.Length);
        int depth = 0;
        foreach (char c in text)
        {
            depth = c == '[' ? depth + 1 : c == ']' ? Math.Max(0, depth - 1) : depth;
            outside.Append(depth == 0 && c != ']' ? c : ' ');
        }
        return outside.ToString();
    }

    /// <summary>A word's plain-letter parts, lower case, apart where a lower-case letter meets an upper-case one (NotRun).</summary>
    private static IEnumerable<string> Parts(string word) => LetterRuns().Matches(word).Select(m => m.Value.ToLowerInvariant());

    /// <summary>Every word Passenger's English says: the letters of each value of a neutral .resx under src/.</summary>
    private static HashSet<string> ReadDictionary()
    {
        HashSet<string> words = new(StringComparer.Ordinal);
        string src = Path.Combine(Passenger.Tests.Debugging.Helpers.Debuggees.Root, "src");
        foreach (string resx in Directory.EnumerateFiles(src, "*.resx", SearchOption.AllDirectories).Where(p => Path.GetFileName(p).Count(c => c == '.') == 1))
        {
            foreach (XElement value in XDocument.Load(resx).Descendants("data").Select(d => d.Element("value")).OfType<XElement>())
            {
                words.UnionWith(Parts(value.Value));
            }
        }
        return words;
    }

    [GeneratedRegex("[A-Z]?[a-z]+|[A-Z]+(?![a-z])")]
    private static partial Regex LetterRuns();

    [GeneratedRegex("^[A-Za-z]*[a-z][A-Z][A-Za-z]*$")]
    private static partial Regex Joined();

    /// <summary>A commit's hash as a window shortens it, hexadecimal with a digit among its letters (778759ef).</summary>
    [GeneratedRegex("^(?=[0-9a-f]*[0-9])[0-9a-f]{7,40}$")]
    private static partial Regex Hash();
}
