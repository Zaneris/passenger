using Passenger.Text;
using Passenger.Xaml.Syntax;

namespace Passenger.Xaml.Features;

/// <summary>What a XAML file takes as a type of its project's C# moves to another namespace (#4112): a prefix that stands for
/// the moved type alone is declared for the new namespace, a use whose prefix others need takes the new namespace's, declared on the
/// root where it isn't, and the class a file is the markup of takes its new full name.</summary>
public static class XamlTypeMoves
{
    /// <summary>The edits of a file whose <paramref name="uses"/> name the type (by one of <paramref name="names"/>, a markup
    /// extension's short one among them), and the uses they can't follow. <paramref name="read"/> are those in an x:Code block
    /// or a MAUI page's C# expressions, where a name alone is found as C# finds it. <paramref name="assembly"/> is the type's, null for the
    /// file's own project's.</summary>
    public static (IReadOnlyList<TextEdit> Edits, IReadOnlyList<TextRange> Left) Followed(XamlFile file, IReadOnlyList<TextRange> uses, IReadOnlyList<TextRange> read,
        IReadOnlyList<string> names, string from, string to, string? assembly)
    {
        string text = file.Text;
        if (file.Tree.Stopped is not null || file.Tree.Root is not { } root)
        {
            return ([], [new TextRange(0, 0)]);
        }
        List<TextEdit> edits = [];
        List<TextRange> left = [];
        List<(int At, string Prefix, string Uri)> prefixed = [];
        XmlAttribute? made = XamlFile.ClassAttribute(file.Tree);
        HashSet<int> seen = [];
        foreach ((TextRange use, bool inCode) in uses.Select(u => (u, false)).Concat(read.Select(u => (u, true))).Concat(Written(file, names, from).Select(u => (u, false))))
        {
            if (NameIn(text, use, names) is not int at)
            {
                left.Add(use);
                continue;
            }
            if (!seen.Add(at))
            {
                continue;
            }
            int whole = at - from.Length - 1;
            if (made is not null && at >= made.ValueStart && at < made.ValueEnd)
            {
                edits.Add(new TextEdit(made.ValueStart, at - made.ValueStart, to + "."));
                continue;
            }
            if (at > 0 && text[at - 1] == '.')
            {
                if (whole >= 0 && string.CompareOrdinal(text, whole, from, 0, from.Length) == 0)
                {
                    edits.Add(new TextEdit(whole, from.Length, to));
                }
                else
                {
                    left.Add(use);
                }
                continue;
            }
            string prefix = PrefixBefore(text, at);
            if ((prefix.Length == 0 && inCode) || file.UriOf(file.Tree.ElementAt(at), prefix) is not { } uri)
            {
                left.Add(use);
            }
            else if (!file.Types.ClrNamespacesOf(uri).Contains(to))
            {
                prefixed.Add((at, prefix, uri));
            }
        }

        List<TextEdit> declared = [];
        foreach (IGrouping<(string Prefix, string Uri), (int At, string Prefix, string Uri)> of in prefixed.GroupBy(p => (p.Prefix, p.Uri)))
        {
            string uri = UriFor(file, of.Key.Uri, to, assembly);
            if (of.Key.Prefix.Length > 0 && root.Attribute("xmlns:" + of.Key.Prefix) is { } declaration && declaration.Value == of.Key.Uri
                && file.PrefixOf(root, uri) is null && NamesAfter(text, of.Key.Prefix).Count() == of.Count())
            {
                edits.Add(new TextEdit(declaration.ValueStart, declaration.ValueEnd - declaration.ValueStart, uri));
                continue;
            }
            string prefix = XamlRefactorings.Prefix(text, file.Tree, uri, Wanted(to), declared);
            foreach ((int at, string old, _) in of)
            {
                char separator = old.Length > 0 ? text[at - 1] : InSelector(file, at) ? '|' : ':';
                int start = old.Length > 0 ? at - old.Length - 1 : at;
                edits.Add(new TextEdit(start, at - start, XamlRefactorings.Qualified(prefix, string.Empty, separator)));
            }
        }
        return ([.. edits.Concat(declared).OrderBy(e => e.Start)], left);
    }

    /// <summary>The names a file writes after a prefix of the namespace itself, which lead to the type whatever else reads them.</summary>
    private static IEnumerable<TextRange> Written(XamlFile file, IReadOnlyList<string> names, string from) => file.PrefixesAt(file.Tree.Root)
        .Where(p => p.Prefix.Length > 0 && file.Types.ClrNamespacesOf(p.Uri) is [var only] && only == from)
        .SelectMany(p => NamesAfter(file.Text, p.Prefix)).Where(range => names.Contains(file.Text.Substring(range.Start, range.Length)));

    /// <summary>Each name written after a prefix.</summary>
    private static IEnumerable<TextRange> NamesAfter(string text, string prefix)
    {
        for (int at = text.IndexOf(prefix, StringComparison.Ordinal); at >= 0; at = text.IndexOf(prefix, at + 1, StringComparison.Ordinal))
        {
            int start = at + prefix.Length + 1;
            if (start >= text.Length || text[start - 1] is not (':' or '|') || (at > 0 && (IsWord(text[at - 1]) || text[at - 1] is '.' or ':' or '-')))
            {
                continue;
            }
            int end = start;
            while (end < text.Length && IsWord(text[end]))
            {
                end++;
            }
            if (end > start)
            {
                yield return TextRange.FromBounds(start, end);
            }
        }
    }

    /// <summary>Where a use writes the type's own name, past a prefix, a namespace or white space; null where it doesn't.</summary>
    private static int? NameIn(string text, TextRange use, IReadOnlyList<string> names)
    {
        foreach (string name in names.OrderByDescending(n => n.Length))
        {
            for (int at = text.IndexOf(name, use.Start, use.Length, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, use.End - at - 1, StringComparison.Ordinal))
            {
                if ((at == 0 || !IsWord(text[at - 1])) && (at + name.Length >= text.Length || !IsWord(text[at + name.Length])))
                {
                    return at;
                }
            }
        }
        return null;
    }

    private static bool IsWord(char c) => Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsIdentifierPartCharacter(c);

    /// <summary>The prefix written before a name, empty for none.</summary>
    private static string PrefixBefore(string text, int at)
    {
        if (at == 0 || text[at - 1] is not (':' or '|'))
        {
            return string.Empty;
        }
        int start = at - 1;
        while (start > 0 && (IsWord(text[start - 1]) || text[start - 1] is '.' or '-'))
        {
            start--;
        }
        return text[start..(at - 1)];
    }

    /// <summary>The new namespace's URI, written as the one before it is, its assembly too.</summary>
    private static string UriFor(XamlFile file, string before, string to, string? assembly)
    {
        const string Using = "using:";
        const string Clr = "clr-namespace:";
        return before.StartsWith(Using, StringComparison.Ordinal) ? Using + to
            : before.StartsWith(Clr, StringComparison.Ordinal) ? Clr + to + (before.IndexOf(';') is var rest and >= 0 ? before[rest..] : string.Empty)
            : file.Dialect.ClrNamespaceUri(to, assembly);
    }

    private static string Wanted(string space)
    {
        string last = space[(space.LastIndexOf('.') + 1)..];
        return last == "ViewModels" ? "vm" : last.ToLowerInvariant();
    }

    private static bool InSelector(XamlFile file, int at) => file.Tree.ElementAt(at) is { LocalName: "Style" } style
        && style.Attribute("Selector") is { HasValue: true } selector && at >= selector.ValueStart && at < selector.ValueEnd;
}
