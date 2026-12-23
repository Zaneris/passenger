using System.Text;
using System.Xml;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.App.Settings;

/// <summary>One action of a Rider or IntelliJ IDEA keymap file: its id, and the shortcuts the file gives it, in Passenger's
/// keymap notation. An empty list unbinds the action.</summary>
public sealed record IntelliJKeymapAction(string Id, IReadOnlyList<string> Shortcuts);

/// <summary>A Rider or IntelliJ IDEA keymap as its file writes it: its name, the keymap it takes the rest from, the actions
/// it lists, and each shortcut the file wrote that Passenger has no notation for. <see cref="Effective"/> is those listed
/// actions over the built-in parent, where that parent could be read; <see cref="BuiltInParents"/> is each built-in
/// keymap's own parent, so a parent Passenger has no preset for can still name the closest one.</summary>
public sealed record IntelliJKeymap(
    string Name,
    string? Parent,
    IReadOnlyList<IntelliJKeymapAction> Actions,
    IReadOnlyList<string> Unreadable,
    IReadOnlyList<IntelliJKeymapAction>? Effective = null,
    IReadOnlyDictionary<string, string>? BuiltInParents = null);

/// <summary>A Rider or IntelliJ IDEA keymap file, read as the XML those IDEs write: a custom keymap holds only the actions
/// whose shortcuts differ from its parent's. Shortcuts come out in Passenger's notation, which is theirs.</summary>
public static class IntelliJKeymapFile
{
    /// <summary>The largest keymap file read: a custom one is a few kilobytes, a shipped one tens.</summary>
    public const int MostBytes = 1024 * 1024;

    private static readonly string[] ModifierOrder = ["meta", "control", "alt", "shift"];

    /// <summary>The keymap a file's text holds; a text that is none throws <see cref="MalformedException"/>. A later listing
    /// of the same action replaces the earlier one, as a shipped keymap writes it.</summary>
    public static IntelliJKeymap Read(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > MostBytes)
        {
            throw new MalformedException(ImportWords.KeymapFileTooLarge);
        }
        XDocument document;
        try
        {
            using XmlReader reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
            });
            document = XDocument.Load(reader);
        }
        catch (XmlException unread)
        {
            throw new MalformedException(ImportWords.KeymapFileUnread, unread);
        }
        if (document.Root is not { } root || root.Name.LocalName != "keymap")
        {
            throw new MalformedException(ImportWords.KeymapFileUnread);
        }
        string? name = (string?)root.Attribute("name");
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new MalformedException(ImportWords.KeymapFileNoName);
        }
        Dictionary<string, int> at = new(StringComparer.Ordinal);
        List<IntelliJKeymapAction> actions = [];
        List<string> unreadable = [];
        foreach (XElement action in root.Elements().Where(e => e.Name.LocalName == "action"))
        {
            if ((string?)action.Attribute("id") is not { Length: > 0 } id)
            {
                continue;
            }
            List<string> shortcuts = [];
            foreach (XElement shortcut in action.Elements())
            {
                if (Written(shortcut) is { } written)
                {
                    if (!shortcuts.Contains(written, StringComparer.Ordinal))
                    {
                        shortcuts.Add(written);
                    }
                }
                else if (shortcut.Name.LocalName.Contains("shortcut", StringComparison.Ordinal))
                {
                    unreadable.Add($"{id}: {shortcut}");
                }
            }
            IntelliJKeymapAction listed = new(id, shortcuts);
            if (at.TryGetValue(id, out int index))
            {
                actions[index] = listed;
            }
            else
            {
                at[id] = actions.Count;
                actions.Add(listed);
            }
        }
        return new IntelliJKeymap(name, (string?)root.Attribute("parent"), actions, unreadable);
    }

    /// <summary>A shortcut element as Passenger writes it, or null where it names none Passenger has a notation for.</summary>
    public static string? Written(XElement shortcut) => shortcut.Name.LocalName switch
    {
        "keyboard-shortcut" when (string?)shortcut.Attribute("first-keystroke") is { Length: > 0 } first =>
            Chord(first, (string?)shortcut.Attribute("second-keystroke")),
        "keyboard-gesture-shortcut" when (string?)shortcut.Attribute("modifier") == "dblClick"
            && (string?)shortcut.Attribute("keystroke") is { Length: > 0 } tap => DoubleTap(tap),
        "mouse-shortcut" when (string?)shortcut.Attribute("keystroke") is { Length: > 0 } mouse => Mouse(mouse),
        _ => null,
    };

    /// <summary>A keystroke in Passenger's notation: modifiers in order, the key in capitals.</summary>
    public static string? Stroke(string text)
    {
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return null;
        }
        HashSet<string> modifiers = new(StringComparer.Ordinal);
        string? key = null;
        foreach (string part in parts)
        {
            if (Modifier(part) is { } modifier)
            {
                modifiers.Add(modifier);
            }
            else if (key is not null)
            {
                return null;
            }
            else
            {
                key = part.ToUpperInvariant();
            }
        }
        return key is null ? null : string.Join(' ', [.. ModifierOrder.Where(modifiers.Contains), key]);
    }

    private static string? Chord(string first, string? second)
    {
        if (Stroke(first) is not { } one)
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(second))
        {
            return one;
        }
        return Stroke(second) is { } two ? $"{one} , {two}" : null;
    }

    private static string? DoubleTap(string keystroke)
    {
        string[] parts = keystroke.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 0 && Modifier(parts[0]) is { } modifier ? $"{modifier} , {modifier}" : null;
    }

    private static string? Mouse(string text)
    {
        string[] parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        HashSet<string> modifiers = new(StringComparer.Ordinal);
        string? button = null;
        bool twice = false;
        foreach (string part in parts)
        {
            if (Modifier(part) is { } modifier)
            {
                modifiers.Add(modifier);
            }
            else if (part.Equals("doubleClick", StringComparison.OrdinalIgnoreCase))
            {
                twice = true;
            }
            else if (part.StartsWith("button", StringComparison.OrdinalIgnoreCase) && button is null)
            {
                button = part.ToLowerInvariant();
            }
            else
            {
                return null;
            }
        }
        return button is null ? null : string.Join(' ', [.. ModifierOrder.Where(modifiers.Contains), button, .. twice ? (string[])["doubleClick"] : []]);
    }

    private static string? Modifier(string word) => word.ToLowerInvariant() switch
    {
        "meta" or "cmd" or "command" or "win" or "super" => "meta",
        "control" or "ctrl" => "control",
        "alt" or "option" or "opt" => "alt",
        "shift" => "shift",
        _ => null,
    };
}
