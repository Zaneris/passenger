namespace Passenger.Core;

/// <summary>A type's names as a person reads them: C#'s keyword for it (<see cref="PrimitiveTypes"/>), and its own name
/// without its namespace or the types it is nested in.</summary>
public static class TypeNames
{
    /// <summary>The full name a C# keyword names, or null.</summary>
    public static string? FromKeyword(string keyword) => PrimitiveTypes.OfKeyword(keyword)?.SystemName;

    /// <summary>The C# keyword for a full name, or null.</summary>
    public static string? Keyword(string fullName) => PrimitiveTypes.Named(fullName)?.Keyword;

    /// <summary>A type's own name from its full name, in C#'s or metadata's spelling: "Shop.Steps+Basket" and
    /// "Shop.Steps.Basket" are both "Basket". Each name of a constructed type is its own ("List&lt;Transfer&gt;[]"), and a
    /// type nested in a generic one keeps that one, which holds its type arguments
    /// ("Dictionary&lt;string, Account&gt;.ValueCollection").</summary>
    public static string Short(string fullName)
    {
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

    /// <summary>What stands between the names of a constructed type: its type arguments' brackets and commas, an array's or a
    /// tuple's, a pointer's and a nullable's marks.</summary>
    private static readonly char[] Apart = ['<', '>', ',', ' ', '[', ']', '(', ')', '*', '?', '&'];
}
