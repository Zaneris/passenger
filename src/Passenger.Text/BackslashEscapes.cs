using System.Globalization;
using System.Text;

namespace Passenger.Text;

/// <summary>A quoted text's backslash escapes as a language reads them: a letter numbering a character by the hex digits
/// after it (JSON's \uHHHH, redis-cli's \xHH), letters each standing for a character, and any other character after a
/// backslash standing for itself, as a backslash ending the text does.</summary>
public static class BackslashEscapes
{
    /// <summary>What <paramref name="written"/> reads as: <paramref name="numbered"/> and its <paramref name="digits"/> hex
    /// digits the character they number, a letter <paramref name="letters"/> gives the character it stands for (else
    /// itself), the text itself where it has no backslash.</summary>
    public static string Read(string written, char numbered, int digits, Func<char, char> letters)
    {
        if (!written.Contains('\\', StringComparison.Ordinal))
        {
            return written;
        }
        StringBuilder read = new(written.Length);
        for (int i = 0; i < written.Length; i++)
        {
            if (written[i] != '\\' || i + 1 == written.Length)
            {
                read.Append(written[i]);
                continue;
            }
            char escaped = written[++i];
            if (escaped == numbered && i + digits < written.Length
                && int.TryParse(written.AsSpan(i + 1, digits), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
            {
                read.Append((char)code);
                i += digits;
                continue;
            }
            read.Append(letters(escaped));
        }
        return read.ToString();
    }
}
