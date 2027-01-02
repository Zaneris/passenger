using System.Buffers;
using System.Text;

namespace Passenger.Workspace;

/// <summary>A C# string literal read as its text says it, plain or verbatim, quotes and all: where a place in its text falls in
/// the value it says, and a value written the way it writes one. Pure.</summary>
public static class CSharpLiterals
{
    /// <summary>How many characters of a literal's value lie before an offset in its text.</summary>
    public static int ValueOffset(string literal, int offset)
    {
        bool verbatim = literal.StartsWith('@');
        int at = verbatim ? 2 : 1;
        int value = 0;
        int last = literal.Length - 1;
        while (at < offset && at < last)
        {
            (int written, int said) = verbatim ? (literal[at] == '"' ? 2 : 1, 1) : literal[at] == '\\' ? Escape(literal, at, last) : (1, 1);
            at += written;
            value += said;
        }
        return value;
    }

    /// <summary>Whether a literal's text says a value of that many characters: what a place read earlier in it can be held to.</summary>
    public static bool Says(string literal, string value) =>
        literal.Length >= 2 && literal[^1] == '"' && literal[0] is '"' or '@' && ValueOffset(literal, literal.Length - 1) == value.Length;

    /// <summary>Whether a character of a text is one half of a pair without its other, which no file can hold.</summary>
    public static bool IsHalf(string text, int at) => char.IsSurrogate(text[at])
        && !(char.IsHighSurrogate(text[at]) ? at + 1 < text.Length && char.IsLowSurrogate(text[at + 1]) : at > 0 && char.IsHighSurrogate(text[at - 1]));

    /// <summary>A value as a plain literal between <paramref name="quote"/>s writes it among its characters: a backslash, the quote, a tab, a null and each character that ends a
    /// line escaped, any other control character and half of a pair by its code, the rest as they are.</summary>
    public static string Escaped(string value, char quote = '"')
    {
        if (value.AsSpan().IndexOfAny(Escapes) < 0)
        {
            return value;
        }
        StringBuilder written = new(value.Length + 8);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            string? escape = c switch
            {
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\0' => "\\0",
                _ when c == quote => $"\\{quote}",
                _ when char.IsControl(c) || c is '\u2028' or '\u2029' || IsHalf(value, i) => $"\\u{(int)c:X4}",
                _ => null,
            };
            if (escape is null)
            {
                written.Append(c);
            }
            else
            {
                written.Append(escape);
            }
        }
        return written.ToString();
    }

    /// <summary>A value as a plain string literal writes it, quotes and all.</summary>
    public static string Quoted(string value) => Quoted(value, '"');

    /// <summary>A value as a plain literal between <paramref name="quote"/>s writes it, quotes and all: a string's between
    /// double quotes, a character's between single ones.</summary>
    public static string Quoted(string value, char quote) => $"{quote}{Escaped(value, quote)}{quote}";

    /// <summary>A value as a literal of <paramref name="like"/>'s kind writes it, quotes and all.</summary>
    public static string Written(string value, string like) =>
        like.StartsWith('@') ? $"@\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"" : Quoted(value);

    /// <summary>The characters a literal may escape: a backslash, either quote, the control characters, those that end a line and halves of pairs.</summary>
    private static readonly SearchValues<char> Escapes = SearchValues.Create(
        "\\\"'\u2028\u2029" + string.Concat(Enumerable.Range(0, 0xA0).Select(c => (char)c).Where(char.IsControl))
            + string.Concat(Enumerable.Range('\uD800', '\uE000' - '\uD800').Select(c => (char)c)));

    /// <summary>How many characters of a literal an escape takes up, and how many of its value it says.</summary>
    private static (int Written, int Said) Escape(string literal, int at, int last)
    {
        char kind = at + 1 < last ? literal[at + 1] : '\0';
        if (kind == 'x')
        {
            int digits = 0;
            while (digits < 4 && at + 2 + digits < last && char.IsAsciiHexDigit(literal[at + 2 + digits]))
            {
                digits++;
            }
            return (2 + digits, 1);
        }
        return kind == 'u' ? (6, 1) : kind == 'U' ? (10, literal.AsSpan(at + 2).StartsWith("0000") ? 1 : 2) : (2, 1);
    }
}
