using System.Globalization;
using System.Text.RegularExpressions;

namespace System.Management;

/// <summary>A question of WQL as programs ask it: <c>SELECT * | names FROM class [WHERE condition]</c>, the condition of comparisons joined by AND, OR, NOT and
/// brackets. What it can't read is refused as Windows refuses it.</summary>
internal sealed partial class WqlSelect
{
    private readonly List<(string Kind, string Text)> words;
    private int at;

    private WqlSelect(List<(string, string)> words) => this.words = words;

    public string ClassName { get; private set; } = string.Empty;

    /// <summary>The properties asked for by name; none for all of them.</summary>
    public string[] Properties { get; private set; } = [];

    public string Condition { get; private set; } = string.Empty;

    /// <summary>Whether an object, by its properties, is one asked for.</summary>
    public Func<Func<string, object?>, bool> Holds { get; private set; } = _ => true;

    public static WqlSelect Read(string query)
    {
        List<(string, string)> words = [];
        int from = 0;
        for (Match word = Word().Match(query); from < query.Length; word = word.NextMatch())
        {
            if (!word.Success || word.Index != from)
            {
                throw Wrong(query);
            }
            from = word.Index + word.Length;
            Group kind = word.Groups.Cast<Group>().Skip(1).First(group => group.Success);
            if (kind.Name != "space")
            {
                words.Add((kind.Name, kind.Name == "text" ? Unescaped(kind.Value[1..^1]) : kind.Value));
            }
        }
        WqlSelect read = new(words);
        read.Take("select", query);
        if (!read.Is("*"))
        {
            List<string> names = [];
            do
            {
                names.Add(read.Name(query));
            }
            while (read.Is(","));
            read.Properties = [.. names];
        }
        read.Take("from", query);
        read.ClassName = read.Name(query);
        if (read.Is("where"))
        {
            read.Condition = query[(Regex.Match(query, @"\bwhere\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Index + "where".Length)..].Trim();
            read.Holds = read.Either(query);
        }
        return read.at == words.Count ? read : throw Wrong(query);
    }

    private static ManagementException Wrong(string query) => new(ManagementStatus.InvalidQuery, $"{query} is no question Windows Management takes.");

    private static string Unescaped(string text) => Escape().Replace(text, "$1");

    private bool Is(string word)
    {
        bool isIt = at < words.Count && words[at].Kind != "text" && words[at].Text.Equals(word, StringComparison.OrdinalIgnoreCase);
        at += isIt ? 1 : 0;
        return isIt;
    }

    private void Take(string word, string query)
    {
        if (!Is(word))
        {
            throw Wrong(query);
        }
    }

    private string Name(string query) => at < words.Count && words[at].Kind == "name" ? words[at++].Text : throw Wrong(query);

    private Func<Func<string, object?>, bool> Either(string query)
    {
        Func<Func<string, object?>, bool> one = Both(query);
        while (Is("or"))
        {
            (Func<Func<string, object?>, bool> before, Func<Func<string, object?>, bool> other) = (one, Both(query));
            one = of => before(of) || other(of);
        }
        return one;
    }

    private Func<Func<string, object?>, bool> Both(string query)
    {
        Func<Func<string, object?>, bool> one = One(query);
        while (Is("and"))
        {
            (Func<Func<string, object?>, bool> before, Func<Func<string, object?>, bool> other) = (one, One(query));
            one = of => before(of) && other(of);
        }
        return one;
    }

    private Func<Func<string, object?>, bool> One(string query)
    {
        if (Is("not"))
        {
            Func<Func<string, object?>, bool> not = One(query);
            return of => !not(of);
        }
        if (Is("("))
        {
            Func<Func<string, object?>, bool> inside = Either(query);
            Take(")", query);
            return inside;
        }
        (string kind, string text) = Next();
        string compares = Is("is") ? Is("not") ? "<>" : "=" : Is("like") ? "like" : Next() is ("sign", var sign) ? sign : throw Wrong(query);
        (string otherKind, string other) = Next();
        // A value may stand first, and the property behind it.
        (string name, string valueKind, string value) = kind == "name" && !IsWordValue(text) ? (text, otherKind, other) : (other, kind, text);
        if (name != text)
        {
            compares = compares switch { "<" => ">", ">" => "<", "<=" => ">=", ">=" => "<=", _ => compares };
        }
        return of => Compares(of(name), compares, valueKind, value);

        (string Kind, string Text) Next() => at < words.Count ? words[at++] : throw Wrong(query);
    }

    private static bool IsWordValue(string text) => text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("false", StringComparison.OrdinalIgnoreCase) || text.Equals("null", StringComparison.OrdinalIgnoreCase);

    private static bool Compares(object? held, string compares, string kind, string value)
    {
        if (kind == "name" && value.Equals("null", StringComparison.OrdinalIgnoreCase))
        {
            return held is null == (compares == "=");
        }
        if (held is null)
        {
            return false;
        }
        if (compares == "like")
        {
            // Any letters, any one, and one of some; nothing else means more than itself.
            string pattern = Wild().Replace(value, part => part.Value switch { "%" => ".*", "_" => ".", ['[', .. string of, ']'] => $"[{of.Replace(@"\", @"\\", StringComparison.Ordinal)}]", string other => Regex.Escape(other) });
            return Regex.IsMatch($"{held}", $"^(?:{pattern})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking);
        }
        int order = held switch
        {
            bool isIt => isIt.CompareTo(value.Equals("true", StringComparison.OrdinalIgnoreCase) || (kind == "number" && value != "0")),
            string text => string.Compare(text, value, StringComparison.OrdinalIgnoreCase),
            _ => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number) ? Convert.ToDecimal(held, CultureInfo.InvariantCulture).CompareTo(number) : string.Compare(Convert.ToString(held, CultureInfo.InvariantCulture), value, StringComparison.OrdinalIgnoreCase),
        };
        return compares switch { "=" => order == 0, "<>" or "!=" => order != 0, "<" => order < 0, ">" => order > 0, "<=" => order <= 0, _ => order >= 0 };
    }

    [GeneratedRegex("""\G(?:(?<space>\s+)|(?<text>'(?:\\.|[^'\\])*'|"(?:\\.|[^"\\])*")|(?<number>[+-]?\d+(?:\.\d+)?)|(?<name>[A-Za-z_]\w*)|(?<sign><=|>=|<>|!=|=|<|>)|(?<mark>[*,()]))""")]
    private static partial Regex Word();

    [GeneratedRegex(@"\\(.)", RegexOptions.Singleline)]
    private static partial Regex Escape();

    [GeneratedRegex(@"%|_|\[[^\]]+\]|[^%_\[]+|\[")]
    private static partial Regex Wild();
}
