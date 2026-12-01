using System.Globalization;
using System.Text;
using Passenger.Text;

namespace Passenger.Workspace;

/// <summary>The name an object of a Unity asset takes from the asset's file, which Unity gives it anew as it renames or copies
/// the file: a native asset's main object (a .asset's, .anim's or .renderTexture's), the one its .meta names
/// (<c>mainObjectFileID</c>), and a prefab's root GameObject, the one whose transform has no parent. Each is a document of
/// the YAML Unity writes a text-serialized asset in, its m_Name a scalar as Unity writes it: plain, single-quoted where a
/// plain one would read otherwise, and double-quoted with escapes where it holds any but printable ASCII.</summary>
public static class UnityAssetNames
{
    private const string MainObject = "mainObjectFileID:";
    private const string Prefab = "PrefabImporter:";
    private const string Document = "--- !u!";
    private const string Name = "  m_Name:";

    /// <summary>How a text-serialized asset's file begins.</summary>
    public static ReadOnlySpan<byte> TextStart => "%YAML"u8;

    /// <summary>Whether an asset whose .meta's text this is takes an object's name from its file: a native asset, a prefab.</summary>
    public static bool NamesAnObject(string meta) => MainObjectOf(meta) is not null || meta.Contains(Prefab, StringComparison.Ordinal);

    /// <summary>The edit giving the object an asset's file names (<see cref="NamesAnObject"/>) a name: its m_Name written anew;
    /// null where it has that name already, or the text holds no such object or no name of it.</summary>
    public static TextEdit? Named(string meta, string asset, string name) =>
        (MainObjectOf(meta) ?? (meta.Contains(Prefab, StringComparison.Ordinal) ? RootOf(asset) : null)) is long id ? NamedIn(asset, id, name) : null;

    /// <summary>The id of the main object a .meta's text names, or null for an asset whose importer names none.</summary>
    public static long? MainObjectOf(string meta)
    {
        foreach ((string line, _, _) in Lines(meta))
        {
            string trimmed = line.Trim();
            if (trimmed.StartsWith(MainObject, StringComparison.Ordinal)
                && long.TryParse(trimmed[MainObject.Length..].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id) && id != 0)
            {
                return id;
            }
        }
        return null;
    }

    /// <summary>A prefab's root GameObject: the one its transform (a Transform's or RectTransform's document, not one stripped
    /// from a prefab it instances) names, the transform with no parent; null for none, as a prefab variant's.</summary>
    private static long? RootOf(string asset)
    {
        bool transform = false;
        long? owner = null;
        foreach ((string line, _, _) in Lines(asset))
        {
            if (line.StartsWith("---", StringComparison.Ordinal))
            {
                transform = (line.StartsWith("--- !u!4 ", StringComparison.Ordinal) || line.StartsWith("--- !u!224 ", StringComparison.Ordinal)) && !line.EndsWith(" stripped", StringComparison.Ordinal);
                owner = null;
                continue;
            }
            if (!transform)
            {
                continue;
            }
            if (line.StartsWith("  m_GameObject: {fileID: ", StringComparison.Ordinal)
                && long.TryParse(line["  m_GameObject: {fileID: ".Length..].TrimEnd('}', ' '), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id))
            {
                owner = id;
            }
            else if (line == "  m_Father: {fileID: 0}" && owner is long root)
            {
                return root;
            }
        }
        return null;
    }

    /// <summary>The edit naming the object of an id in an asset's text; null where it has the name, or holds none.</summary>
    private static TextEdit? NamedIn(string asset, long id, string name)
    {
        string anchor = $"&{id.ToString(CultureInfo.InvariantCulture)}";
        bool inside = false;
        foreach ((string line, int start, int end) in Lines(asset))
        {
            if (line.StartsWith("---", StringComparison.Ordinal))
            {
                inside = line.StartsWith(Document, StringComparison.Ordinal) && line.Split(' ').Contains(anchor, StringComparer.Ordinal);
                continue;
            }
            if (!inside || !line.StartsWith(Name, StringComparison.Ordinal))
            {
                continue;
            }
            int value = start + Name.Length;
            while (value < end && asset[value] == ' ')
            {
                value++;
            }
            return Read(asset[value..end]) == name ? null : new TextEdit(value, end - value, Written(name));
        }
        return null;
    }

    /// <summary>A text's lines with where each starts and ends.</summary>
    private static IEnumerable<(string Line, int Start, int End)> Lines(string text)
    {
        for (int start = 0; start < text.Length; start = TextNavigation.NextLineStart(text, start))
        {
            int end = TextNavigation.LineEnd(text, start);
            yield return (text[start..end], start, end);
        }
    }

    /// <summary>A name as Unity writes it: double-quoted with escapes where it holds any but printable ASCII, plain where YAML
    /// reads it back as written, else single-quoted, a quote doubled.</summary>
    public static string Written(string name)
    {
        if (name.Any(c => c is < ' ' or > '~'))
        {
            StringBuilder quoted = new("\"");
            foreach (Rune rune in name.EnumerateRunes())
            {
                quoted.Append(rune.Value switch
                {
                    '"' => "\\\"",
                    '\\' => "\\\\",
                    '\t' => "\\t",
                    '\n' => "\\n",
                    '\r' => "\\r",
                    >= ' ' and <= '~' => rune.ToString(),
                    <= 0xFF => $"\\x{rune.Value:X2}",
                    <= 0xFFFF => $"\\u{rune.Value:X4}",
                    _ => $"\\U{rune.Value:X8}",
                });
            }
            return quoted.Append('"').ToString();
        }
        return Plain(name) ? name : $"'{name.Replace("'", "''", StringComparison.Ordinal)}'";
    }

    /// <summary>A scalar's value as YAML reads it: a single-quoted one's quotes doubled undone, a double-quoted one's escapes
    /// read, a plain one trimmed.</summary>
    public static string Read(string scalar)
    {
        string trimmed = scalar.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '\'' && trimmed[^1] == '\'')
        {
            return trimmed[1..^1].Replace("''", "'", StringComparison.Ordinal);
        }
        if (trimmed.Length < 2 || trimmed[0] != '"' || trimmed[^1] != '"')
        {
            return trimmed;
        }
        StringBuilder read = new();
        for (int at = 1; at < trimmed.Length - 1; at++)
        {
            if (trimmed[at] != '\\' || at + 1 >= trimmed.Length - 1)
            {
                read.Append(trimmed[at]);
                continue;
            }
            char escape = trimmed[++at];
            int digits = escape switch { 'x' => 2, 'u' => 4, 'U' => 8, _ => 0 };
            if (digits > 0 && at + digits < trimmed.Length - 1
                && int.TryParse(trimmed.AsSpan(at + 1, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code) && Rune.IsValid(code))
            {
                read.Append(new Rune(code).ToString());
                at += digits;
                continue;
            }
            read.Append(escape switch { 't' => '\t', 'n' => '\n', 'r' => '\r', '0' => '\0', _ => escape });
        }
        return read.ToString();
    }

    /// <summary>Whether a name reads back as itself as a plain scalar: none empty or padded, starting with a character YAML
    /// gives a meaning there, or holding ": ", " #" or a quote or bracket after its first character, which Unity quotes too.</summary>
    private static bool Plain(string name) =>
        name.Length > 0 && name.Trim() == name && "?:,[]{}#&*!|>'\"%@`".IndexOf(name[0], StringComparison.Ordinal) < 0
        && !(name[0] == '-' && (name.Length == 1 || name[1] == ' '))
        && !name.Contains(": ", StringComparison.Ordinal) && !name.Contains(" #", StringComparison.Ordinal) && !name.EndsWith(':')
        && !name.Contains(" '", StringComparison.Ordinal) && !name.Contains('[', StringComparison.Ordinal);
}
