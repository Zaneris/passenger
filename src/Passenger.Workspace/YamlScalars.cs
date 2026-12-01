using System.Globalization;
using System.Text;

namespace Passenger.Workspace;

/// <summary>A YAML scalar's text, written and read: double-quoted, which reads back whole whatever a value holds (a <c> #</c>,
/// a <c>: </c>, a leading <c>*</c>), and read back from any of YAML's three spellings. Pure.</summary>
public static class YamlScalars
{
    /// <summary>A value as a double-quoted scalar: a quote, a backslash, a tab and a line's end escaped, any other control
    /// character by its code, and with <paramref name="asciiOnly"/> every character past printable ASCII by its code too, as
    /// Unity writes one.</summary>
    public static string DoubleQuoted(string value, bool asciiOnly = false)
    {
        StringBuilder quoted = new("\"");
        foreach (Rune rune in value.EnumerateRunes())
        {
            quoted.Append(rune.Value switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\t' => "\\t",
                '\n' => "\\n",
                '\r' => "\\r",
                _ when !(asciiOnly ? rune.Value is < ' ' or > '~' : Rune.IsControl(rune)) => rune.ToString(),
                <= 0xFF => $"\\x{rune.Value:X2}",
                <= 0xFFFF => $"\\u{rune.Value:X4}",
                _ => $"\\U{rune.Value:X8}",
            });
        }
        return quoted.Append('"').ToString();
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
}
