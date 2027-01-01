using System.Text.RegularExpressions;

namespace Passenger.Win32;

/// <summary>The addresses in a text a person can press: a web page's, a file's, one to write to.</summary>
internal static partial class RichLinks
{
    [GeneratedRegex(@"(?:(?:https?|ftp|file|gopher|nntp|telnet|news|wais|prospero|callto|outlook)://?|mailto:|www\.|ftp\.)[^\s<>""{}|\\^\[\]`]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex Address();

    /// <summary>What a field says that is a link, and where in that its address stands, between quotes; null where it is no link, and no place where it says none.</summary>
    public static (int From, int To)? AddressIn(string field)
    {
        if (!field.StartsWith("HYPERLINK", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        int from = field.IndexOf('"') + 1, to = from > 0 ? field.IndexOf('"', from) : -1;
        return to > from ? (from, to) : (0, 0);
    }

    public static List<(int From, int To)> In(ReadOnlySpan<char> text)
    {
        List<(int, int)> found = [];
        foreach (ValueMatch match in Address().EnumerateMatches(text))
        {
            // What ends the sentence is none of it.
            int length = text.Slice(match.Index, match.Length).TrimEnd(".,;:!?'\")").Length;
            // One in the middle of a word is no address.
            if (match.Index == 0 || !(char.IsLetterOrDigit(text[match.Index - 1]) || text[match.Index - 1] == '@'))
            {
                found.Add((match.Index, match.Index + length));
            }
        }
        return found;
    }
}
