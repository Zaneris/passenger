using System.Text;
using System.Text.RegularExpressions;

namespace Passenger.Text;

/// <summary>A compiler's message with its types written without their namespaces, as a person reads code: "cannot convert from
/// 'StringComparer' to 'IDictionary&lt;string, Order&gt;'" of names each written whole. Names two different things share keep as much
/// of their namespaces as tells them apart. What only looks like a type's name stays: a namespace itself, an assembly with its
/// version, a file, an address. Pure: which names are namespaces is the caller's to know.</summary>
public static partial class ShortNames
{
    /// <summary>The message with its names short; the very message where nothing in it is shortened.</summary>
    /// <param name="isNamespace">Whether a dotted name is a namespace the code it speaks of can name.</param>
    public static string Of(string message, Func<string, bool> isNamespace)
    {
        if (!message.Contains('.', StringComparison.Ordinal))
        {
            return message;
        }
        List<(int At, string Whole, int Own)> found = [];
        foreach (Match name in Dotted().Matches(message))
        {
            if (!IsElse(message, name.Index, name.Index + name.Length) && OwnFrom(name.Value, isNamespace) is int own and > 0)
            {
                found.Add((name.Index, name.Value, own));
            }
        }
        if (found.Count == 0)
        {
            return message;
        }
        Dictionary<string, string> said = Apart(found.Select(f => (f.Whole, f.Own)).Distinct().ToList(), Bare(message, found));
        StringBuilder told = new(message.Length);
        int from = 0;
        foreach ((int at, string whole, _) in found)
        {
            told.Append(message, from, at - from).Append(said[whole]);
            from = at + whole.Length;
        }
        return told.Append(message, from, message.Length - from).ToString();
    }

    /// <summary>Whether a message holds a name <see cref="Of"/> may shorten, whatever is known of namespaces.</summary>
    public static bool MayHold(string message) => message.Contains('.', StringComparison.Ordinal) && Dotted().IsMatch(message);

    /// <summary>Where a dotted name's own part begins, after the longest namespace it starts with; null where it starts with none, or is
    /// one whole.</summary>
    private static int? OwnFrom(string whole, Func<string, bool> isNamespace)
    {
        if (isNamespace(whole))
        {
            return null;
        }
        for (int dot = whole.LastIndexOf('.'); dot > 0; dot = whole.LastIndexOf('.', dot - 1))
        {
            if (isNamespace(whole[..dot]))
            {
                return dot + 1;
            }
        }
        return null;
    }

    /// <summary>What each name is said as: its own part, with as many of its namespace's words before it as no other name, nor one
    /// written alone in the message, is said as too.</summary>
    private static Dictionary<string, string> Apart(List<(string Whole, int Own)> names, HashSet<string> bare)
    {
        Dictionary<string, int> from = names.ToDictionary(n => n.Whole, n => n.Own, StringComparer.Ordinal);
        bool moved = true;
        while (moved)
        {
            moved = false;
            foreach (string[] alike in from.GroupBy(n => n.Key[n.Value..], n => n.Key, StringComparer.Ordinal).Where(g => g.Count() > 1 || bare.Contains(g.Key)).Select(g => g.ToArray()).ToArray())
            {
                foreach (string whole in alike.Where(w => from[w] > 0))
                {
                    from[whole] = from[whole] < 2 ? 0 : whole.LastIndexOf('.', from[whole] - 2) + 1;
                    moved = true;
                }
            }
        }
        return from.ToDictionary(n => n.Key, n => n.Key[n.Value..], StringComparer.Ordinal);
    }

    /// <summary>The names the message writes alone, in the places a type's stands (quoted, a type argument, a parameter), which one
    /// made short could be taken for.</summary>
    private static HashSet<string> Bare(string message, List<(int At, string Whole, int Own)> found)
    {
        HashSet<string> bare = new(StringComparer.Ordinal);
        foreach (Match word in Word().Matches(message))
        {
            if (!found.Any(f => word.Index >= f.At && word.Index < f.At + f.Whole.Length))
            {
                bare.Add(word.Value);
            }
        }
        return bare;
    }

    /// <summary>Whether what stands round a dotted name says that it is no type's: a path, an address, a file's name or an assembly's
    /// identity.</summary>
    private static bool IsElse(string message, int start, int end) =>
        (start > 0 && message[start - 1] is '/' or '\\' or '-' or ':' or '@' or '.' or '#')
        || (end < message.Length && message[end] is '/' or '\\' or '-' or '@')
        || message.AsSpan(end).StartsWith(", Version=", StringComparison.Ordinal);

    [GeneratedRegex(@"(?<![\w.])[\p{L}_]\w*(?:\.[\p{L}_]\w*)+", RegexOptions.CultureInvariant)]
    private static partial Regex Dotted();

    /// <summary>A name after a quote, a bracket or a comma: where a message writes a type.</summary>
    [GeneratedRegex(@"(?<=['""‘“„«<(\[]|, )[\p{L}_]\w*(?![\w.])", RegexOptions.CultureInvariant)]
    private static partial Regex Word();
}
