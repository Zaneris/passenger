using System.Text;

namespace Passenger.Text;

/// <summary>A message another program wrote across lines (a compiler's diagnostic), as a person reads it in a card: a line
/// break inside a sentence (its line ending in no full stop, colon, semicolon, exclamation or question mark) is a space,
/// the words either side kept and the white space round the break dropped; a break after a sentence's end stays, with
/// the next line's indent, which may say how it nests under the one before.</summary>
public static class MessageFlow
{
    /// <summary>The message flowed; one of a line comes back as it is.</summary>
    public static string Of(string message)
    {
        if (message.IndexOfAny(['\r', '\n']) < 0)
        {
            return message;
        }
        StringBuilder flowed = new(message.Length);
        foreach (string line in message.Replace("\r\n", "\n", StringComparison.Ordinal).Split(['\n', '\r']))
        {
            string words = line.TrimEnd();
            if (words.Length == 0)
            {
                continue;
            }
            if (flowed.Length == 0)
            {
                flowed.Append(words);
            }
            else if (EndsSentence(flowed[^1]))
            {
                flowed.Append('\n').Append(words);
            }
            else
            {
                flowed.Append(' ').Append(words.TrimStart());
            }
        }
        return flowed.ToString();
    }

    private static bool EndsSentence(char last) => last is '.' or ':' or ';' or '!' or '?';
}
