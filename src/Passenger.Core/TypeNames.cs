namespace Passenger.Core;

/// <summary>A type's names as a person reads them: C#'s keyword for it (<see cref="PrimitiveTypes"/>), and its own name
/// without its namespace or the types it is nested in, a value tuple's as C# writes it.</summary>
public static class TypeNames
{
    /// <summary>The full name a C# keyword names, or null.</summary>
    public static string? FromKeyword(string keyword) => PrimitiveTypes.OfKeyword(keyword)?.SystemName;

    /// <summary>The C# keyword for a full name, or null.</summary>
    public static string? Keyword(string fullName) => PrimitiveTypes.Named(fullName)?.Keyword;

    /// <summary>A type alone as a value's text shows it, for a value with nothing else to show: its own name in braces
    /// (<see cref="Short"/>), "{Catalog}" of "Shop.Catalog".</summary>
    public static string Braced(string fullName) => $"{{{Short(fullName)}}}";

    /// <summary>A type's own name from its full name, in C#'s or metadata's spelling: "Shop.Steps+Basket" and
    /// "Shop.Steps.Basket" are both "Basket". Each name of a constructed type is its own ("List&lt;Transfer&gt;[]"), a
    /// value tuple of two or more is written as C# writes it ("(int, Item)"), and a type nested in a generic one keeps that
    /// one, which holds its type arguments ("Dictionary&lt;string, Account&gt;.ValueCollection").</summary>
    public static string Short(string fullName)
    {
        fullName = Tupled(fullName);
        if (fullName.IndexOfAny(Apart) < 0)
        {
            return fullName[(fullName.LastIndexOfAny(['.', '+']) + 1)..];
        }
        System.Text.StringBuilder shown = new(fullName.Length);
        int start = 0;
        for (int at = 0; at <= fullName.Length; at++)
        {
            if (at < fullName.Length && Array.IndexOf(Apart, fullName[at]) < 0)
            {
                continue;
            }
            ReadOnlySpan<char> name = fullName.AsSpan(start, at - start);
            int last = name.LastIndexOfAny('.', '+');
            // A name after a constructed type's arguments is a type nested in it: its separator stays.
            shown.Append(name.Length > 0 && name[0] is '.' or '+' ? $"{name[0]}{name[(last + 1)..]}" : name[(last + 1)..]);
            if (at < fullName.Length)
            {
                shown.Append(fullName[at]);
            }
            start = at + 1;
        }
        return shown.ToString();
    }

    /// <summary>A type's name with each value tuple of two or more elements written as C# writes it, "(int, string)" for
    /// System.ValueTuple&lt;int, string&gt;, one of eight taking its last's elements as its own, as C# writes its Rest.</summary>
    private static string Tupled(string name)
    {
        if (!name.Contains(TupleName, StringComparison.Ordinal))
        {
            return name;
        }
        System.Text.StringBuilder written = new(name.Length);
        for (int at = 0; at < name.Length;)
        {
            if (TupleAt(name, at) is { } tuple)
            {
                written.Append(tuple.Written);
                at = tuple.End;
                continue;
            }
            written.Append(name[at++]);
        }
        return written.ToString();
    }

    /// <summary>The value tuple whose name begins at <paramref name="at"/>: as C# writes it, where its name ends, and its
    /// elements as C# writes them; null for none there.</summary>
    private static (string Written, int End, List<string> Elements)? TupleAt(string name, int at)
    {
        int named = name.AsSpan(at).StartsWith($"System.{TupleName}", StringComparison.Ordinal) ? at + "System.".Length
            : name.AsSpan(at).StartsWith(TupleName, StringComparison.Ordinal) ? at : -1;
        if (named < 0 || at > 0 && (char.IsLetterOrDigit(name[at - 1]) || name[at - 1] is '_' or '.' or '+' or '`'))
        {
            return null;
        }
        List<string> elements = [];
        int from = named + TupleName.Length;
        int depth = 0;
        for (int i = from; i < name.Length; i++)
        {
            switch (name[i])
            {
                case '<' or '(' or '[':
                    depth++;
                    break;
                case ')' or ']':
                    depth--;
                    break;
                case '>' when depth > 0:
                    depth--;
                    break;
                case ',' when depth == 0:
                    elements.Add(name[from..i].Trim());
                    from = i + 1;
                    break;
                case '>':
                    elements.Add(name[from..i].Trim());
                    return Written(name[at..named], elements, i + 1);
            }
        }
        return null;
    }

    /// <summary>A value tuple of <paramref name="elements"/> named after <paramref name="space"/> as C# writes it, ending at
    /// <paramref name="end"/>: its elements in brackets, an eighth tuple's elements its own; of one element, by its name.</summary>
    private static (string Written, int End, List<string> Elements) Written(string space, List<string> elements, int end)
    {
        List<string> written = [];
        for (int i = 0; i < elements.Count; i++)
        {
            if (i == 7 && elements.Count == 8 && TupleAt(elements[i], 0) is { } rest && rest.End == elements[i].Length)
            {
                written.AddRange(rest.Elements);
                continue;
            }
            written.Add(Tupled(elements[i]));
        }
        string joined = string.Join(", ", written);
        return (written.Count >= 2 ? $"({joined})" : $"{space}{TupleName}{joined}>", end, written);
    }

    /// <summary>A value tuple's name in metadata's spelling, before its type arguments.</summary>
    private const string TupleName = "ValueTuple<";

    /// <summary>What stands between the names of a constructed type: its type arguments' brackets and commas, an array's or a
    /// tuple's, a pointer's and a nullable's marks.</summary>
    private static readonly char[] Apart = ['<', '>', ',', ' ', '[', ']', '(', ')', '*', '?', '&'];
}
