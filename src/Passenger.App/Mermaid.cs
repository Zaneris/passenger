using System.Globalization;
using System.Text;

namespace Passenger.App;

/// <summary>Mermaid's text for the diagrams Passenger draws (Aspire's graph a flowchart, a schema's diagram an
/// entity-relationship diagram), copied to put in a document where Markdown renders it: each node an id of its own, shown
/// by its label in Mermaid's quotes, and a name or type an attribute writes as a word Mermaid reads, so every diagram
/// writes them alike.</summary>
public static class Mermaid
{
    /// <summary>Words in Mermaid's quotes, a quote among them written as Mermaid's own #quot;.</summary>
    public static string Label(string words) => $"\"{words.Replace("\"", "#quot;", StringComparison.Ordinal)}\"";

    /// <summary>The id of a diagram's <paramref name="at"/>th node of a kind, by its letter (r a resource, e an entity).</summary>
    public static string Id(char kind, int at) => kind + at.ToString(CultureInfo.InvariantCulture);

    /// <summary>A name or a type as an entity's attribute writes one: a letter, a digit, _, -, a bracket or a parenthesis
    /// each, any other character an _, beginning with a letter or _.</summary>
    public static string Word(string text)
    {
        StringBuilder word = new(text.Length + 1);
        foreach (char c in text)
        {
            word.Append(char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '[' or ']' or '(' or ')' ? c : '_');
        }
        if (word.Length == 0 || !(char.IsAsciiLetter(word[0]) || word[0] == '_'))
        {
            word.Insert(0, '_');
        }
        return word.ToString();
    }
}
