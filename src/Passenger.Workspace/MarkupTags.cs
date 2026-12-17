using Passenger.Core;

namespace Passenger.Workspace;

/// <summary>An attribute of a start tag: its name, and its value's place between its quotes (none for one without a value).</summary>
public readonly record struct MarkupAttribute(string Name, int NameStart, int ValueStart, int ValueEnd);

/// <summary>A start tag: its name, where its '&lt;' is and where it ends, past its '>' where it has one, and its attributes
/// in the order written.</summary>
public sealed record MarkupTag(string Name, int Start, int End, IReadOnlyList<MarkupAttribute> Attributes)
{
    public MarkupAttribute? Attribute(string name) =>
        Attributes.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Name.Length: > 0 } found ? found : null;
}

/// <summary>A class a markup file writes where a class is written, and where its name is.</summary>
public readonly record struct WrittenClass(string Name, int Start);

/// <summary>The start tags of HTML, a Razor component or a Razor page or view, read without a parser: comments, a script's
/// and a style's text and Razor's <c>@code</c> blocks passed over; a Razor value's expressions (<c>@x</c>,
/// <c>@(…)</c>, <c>@Assets["…"]</c>) read whole, their strings' quotes inside the value's. What a tag's class attributes
/// write (<see cref="Classes"/>): <c>class</c>'s words, a component's <c>Class</c> or <c>CssClass</c>, and in Razor the
/// words of an expression's string literals, a word that runs into an expression being none it names. Pure.</summary>
public static class MarkupTags
{
    /// <summary>The attributes whose value is a list of classes.</summary>
    private static readonly HashSet<string> ClassAttributes = new(StringComparer.OrdinalIgnoreCase) { "class", "CssClass" };

    /// <summary>The attributes whose value is an id, or a list of them: an element's own, and those naming another's.</summary>
    private static readonly HashSet<string> IdAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "id", "for", "form", "list", "headers", "itemref", "popovertarget", "commandfor", "aria-activedescendant", "aria-controls", "aria-describedby", "aria-details", "aria-errormessage",
        "aria-flowto", "aria-labelledby", "aria-owns",
    };

    /// <summary>Elements whose text is not markup.</summary>
    private static readonly string[] RawText = ["script", "style"];

    /// <summary>What stands in markup a script writes for what it puts into it.</summary>
    internal const string Hole = "${}";

    /// <summary>Every start tag of the text, its blocks of code told to <paramref name="blocks"/>.</summary>
    public static IReadOnlyList<MarkupTag> Read(string text, bool razor, StyleReading? reading = null, List<(int Start, int End)>? blocks = null)
    {
        List<MarkupTag> tags = [];
        int i = 0;
        while (i < text.Length)
        {
            int lt = text.AsSpan(i).IndexOfAny('<', razor ? '@' : '<') is var length and >= 0 ? i + length : -1;
            reading?.Over((lt < 0 ? text.Length : lt) - i);
            if (lt < 0 || lt + 1 >= text.Length)
            {
                break;
            }
            if (text[lt] == '@')
            {
                i = RazorSkip(text, lt, reading);
                if (blocks is not null && i > lt + 1 && text[i - 1] == '}')
                {
                    blocks.Add((lt, i));
                }
                continue;
            }
            if (text.AsSpan(lt).StartsWith("<!--"))
            {
                int end = text.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 3;
                reading?.Over(i - lt);
                continue;
            }
            if (!StartsTag(text[lt + 1], razor))
            {
                i = lt + 1;
                continue;
            }
            MarkupTag tag = Tag(text, lt, razor, reading);
            tags.Add(tag);
            i = tag.End;
            if (RawText.Contains(tag.Name, StringComparer.OrdinalIgnoreCase))
            {
                int close = text.IndexOf("</" + tag.Name, i, StringComparison.OrdinalIgnoreCase);
                close = close < 0 ? text.Length : close;
                reading?.Over(close - i);
                i = close;
            }
        }
        return tags;
    }

    /// <summary>The start tag the place is in, read up to there: null outside every tag.</summary>
    public static MarkupTag? At(string text, int offset, bool razor)
    {
        // A tag that holds the place begins at a '<' and a letter before it, as no '<' between can.
        for (int lt = text.LastIndexOf('<', Math.Max(0, Math.Min(offset, text.Length) - 1)); lt >= 0 && offset - lt < 64 * 1024; lt = lt == 0 ? -1 : text.LastIndexOf('<', lt - 1))
        {
            if (lt + 1 < text.Length && StartsTag(text[lt + 1], razor))
            {
                MarkupTag tag = Tag(text, lt, razor);
                return offset > lt && (offset < tag.End || tag.End >= text.Length) ? tag : null;
            }
        }
        return null;
    }

    /// <summary>Every class the tags' class attributes write.</summary>
    public static IReadOnlyList<WrittenClass> Classes(string text, bool razor)
    {
        List<WrittenClass> found = [];
        foreach (MarkupTag tag in Read(text, razor))
        {
            foreach (MarkupAttribute attribute in tag.Attributes)
            {
                if (ClassAttributes.Contains(attribute.Name) && attribute.ValueEnd > attribute.ValueStart)
                {
                    Words(text, attribute.ValueStart, attribute.ValueEnd, razor, found);
                }
            }
        }
        return found;
    }

    /// <summary>What the tags name of classes and ids: the words of their class attributes and of those that take ids, a
    /// selector of one name (<c>href="#top"</c>, <c>data-target=".panel"</c>) and an SVG's <c>url(#name)</c>; and where a
    /// name may be given beside them, a word that runs into a Razor expression and another page's anchor.</summary>
    public static StyleNaming Naming(string text, bool razor, StyleReading? reading = null)
    {
        List<StyleName> names = [];
        List<StyleGuess> guesses = [];
        foreach (MarkupTag tag in Read(text, razor, reading))
        {
            foreach (MarkupAttribute attribute in tag.Attributes.Where(a => a.ValueEnd > a.ValueStart))
            {
                Named(text, attribute, razor, IdAttributes.Contains(attribute.Name) ? true : ClassAttributes.Contains(attribute.Name) ? false : null, names, guesses, reading);
            }
        }
        return new StyleNaming(names, guesses);
    }

    /// <summary>What markup in a script's string names, as <see cref="Naming"/> reads a page's, JSX's own attributes too
    /// (<c>className</c>, <c>htmlFor</c>); a word that holds a <see cref="Hole"/> may give a name.</summary>
    internal static StyleNaming InScript(string text, StyleReading reading)
    {
        List<StyleName> names = [];
        List<StyleGuess> guesses = [];
        foreach (MarkupTag tag in Read(text, razor: false, reading))
        {
            foreach (MarkupAttribute attribute in tag.Attributes.Where(a => a.ValueEnd > a.ValueStart))
            {
                bool? id = attribute.Name == "htmlFor" || IdAttributes.Contains(attribute.Name) ? true : attribute.Name == "className" || ClassAttributes.Contains(attribute.Name) ? false : null;
                Named(text, attribute, razor: false, id, names, guesses, reading);
            }
        }
        return new StyleNaming(names, guesses);
    }

    /// <summary>What one attribute names: the words of one that takes ids or classes (<paramref name="id"/>), else the selector
    /// another holds.</summary>
    private static void Named(string text, MarkupAttribute attribute, bool razor, bool? id, List<StyleName> names, List<StyleGuess> guesses, StyleReading? reading)
    {
        reading?.Over(attribute.ValueEnd - attribute.ValueStart);
        if (id is not { } ids)
        {
            Selected(text, attribute, names, guesses);
            return;
        }
        List<WrittenClass> written = [];
        Words(text, attribute.ValueStart, attribute.ValueEnd, razor, written, (begins, ends, at, length) => guesses.Add(new StyleGuess(begins, ends, at, length, Id: ids)), reading);
        names.AddRange(written.Select(w => new StyleName(w.Name, ids, w.Start, w.Name.Length, StyleWriting.Plain)));
    }

    /// <summary>The class or id an attribute of another kind names.</summary>
    private static void Selected(string text, MarkupAttribute attribute, List<StyleName> names, List<StyleGuess> guesses)
    {
        ReadOnlySpan<char> value = text.AsSpan(attribute.ValueStart, attribute.ValueEnd - attribute.ValueStart);
        bool link = attribute.Name.Equals("href", StringComparison.OrdinalIgnoreCase) || attribute.Name.Equals("xlink:href", StringComparison.OrdinalIgnoreCase);
        bool data = attribute.Name.StartsWith("data-", StringComparison.OrdinalIgnoreCase);
        for (int hash = value.IndexOf("url(#", StringComparison.Ordinal); hash >= 0;)
        {
            int from = attribute.ValueStart + hash + 5;
            (string name, int end) = CssRules.Name(text, from, attribute.ValueEnd);
            if (name.Length > 0)
            {
                names.Add(new StyleName(name, true, from, end - from));
            }
            int next = text.AsSpan(end, attribute.ValueEnd - end).IndexOf("url(#", StringComparison.Ordinal);
            hash = next < 0 ? -1 : end - attribute.ValueStart + next;
        }
        if (!link && !data)
        {
            return;
        }
        int mark = link ? value.IndexOf('#') : 0;
        if (mark < 0 || value[mark] is not ('#' or '.') || (link && value[mark] != '#'))
        {
            return;
        }
        int start = attribute.ValueStart + mark + 1;
        // A link's anchor is the id as it is, where a target is a selector.
        string named = link ? text[start..attribute.ValueEnd] : CssRules.Name(text, start, attribute.ValueEnd) is ({ Length: > 0 } selected, int after) && after == attribute.ValueEnd ? selected : string.Empty;
        if (named.Length == 0 || named.AsSpan().IndexOfAny('@', ' ', '{') >= 0)
        {
            return;
        }
        if (mark == 0)
        {
            names.Add(new StyleName(named, value[0] == '#', start, attribute.ValueEnd - start, link ? StyleWriting.Plain : StyleWriting.Selector));
        }
        else
        {
            guesses.Add(new StyleGuess(named, string.Empty, start, attribute.ValueEnd - start, named, true));
        }
    }

    /// <summary>The stretches of a Razor file that are C#: its <c>@code</c>, <c>@functions</c> and <c>@{…}</c> blocks.</summary>
    public static IReadOnlyList<(int Start, int End)> CodeBlocks(string text, StyleReading? reading = null)
    {
        List<(int Start, int End)> blocks = [];
        Read(text, razor: true, reading, blocks);
        return blocks;
    }

    /// <summary>Where the class written at a place begins and ends, the place inside a class attribute's value (on a
    /// word, after one, or where one would begin); null elsewhere, or inside an expression but its strings.</summary>
    public static (int Start, int End)? ClassAt(string text, int offset, bool razor)
    {
        if (At(text, offset, razor) is not { } tag
            || tag.Attributes.FirstOrDefault(a => ClassAttributes.Contains(a.Name) && a.ValueStart <= offset && offset <= a.ValueEnd && a.ValueEnd > 0) is not { Name.Length: > 0 } value)
        {
            return null;
        }
        List<(int Start, int End)> places = [];
        if (!Spans(text, value.ValueStart, value.ValueEnd, razor, places))
        {
            return null;
        }
        foreach ((int start, int end) in places)
        {
            if (offset < start || offset > end)
            {
                continue;
            }
            int from = offset;
            while (from > start && !char.IsWhiteSpace(text[from - 1]))
            {
                from--;
            }
            int to = offset;
            while (to < end && !char.IsWhiteSpace(text[to]))
            {
                to++;
            }
            return text.AsSpan(from, to - from).Contains('@') ? null : (from, to);
        }
        return null;
    }

    /// <summary>Whether a tag's name starts with a character after its '&lt;': in Razor a component's, a C# name, too.</summary>
    private static bool StartsTag(char c, bool razor) => char.IsAsciiLetter(c) || (razor && CSharpNames.Starts(c));

    /// <summary>A tag from its '&lt;' read to its '>', and its attributes.</summary>
    private static MarkupTag Tag(string text, int lt, bool razor, StyleReading? reading = null)
    {
        int i = lt + 1;
        while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] is '-' or ':' or '.' or '_' || (razor && CSharpNames.Continues(text[i]))))
        {
            i++;
        }
        string name = text[(lt + 1)..i];
        List<MarkupAttribute> attributes = [];
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '>')
            {
                return Ended(i + 1);
            }
            if (c == '<')
            {
                return Ended(i);
            }
            if (char.IsWhiteSpace(c) || c == '/')
            {
                i++;
                continue;
            }
            int nameStart = i;
            if (razor && c == '@' && i + 1 < text.Length && text[i + 1] is '(' or '{')
            {
                i = RazorSkip(text, i, reading);
                continue;
            }
            while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('=' or '>' or '"' or '\'' or '<') && !(text[i] == '/' && i + 1 < text.Length && text[i + 1] == '>'))
            {
                i++;
            }
            string attribute = text[nameStart..i];
            int at = i;
            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }
            if (at >= text.Length || text[at] != '=')
            {
                attributes.Add(new MarkupAttribute(attribute, nameStart, 0, 0));
                i = Math.Max(i, nameStart + 1);
                continue;
            }
            at++;
            while (at < text.Length && char.IsWhiteSpace(text[at]))
            {
                at++;
            }
            if (at < text.Length && text[at] is '"' or '\'')
            {
                int end = ValueEnd(text, at + 1, text[at], razor, reading);
                attributes.Add(new MarkupAttribute(attribute, nameStart, at + 1, end));
                i = Math.Min(text.Length, end + 1);
            }
            else
            {
                int end = at;
                while (end < text.Length && !char.IsWhiteSpace(text[end]) && text[end] != '>')
                {
                    end = razor && text[end] == '@' ? RazorSkip(text, end, reading) : end + 1;
                }
                attributes.Add(new MarkupAttribute(attribute, nameStart, at, end));
                i = Math.Max(end, at + 1);
            }
        }
        return Ended(text.Length);

        MarkupTag Ended(int end)
        {
            reading?.Over(end - lt);
            return new MarkupTag(name, lt, end, attributes);
        }
    }

    /// <summary>Where a quoted value from <paramref name="from"/> ends: at its closing quote, a Razor expression's own
    /// quotes passed over; the text's end where it has none.</summary>
    private static int ValueEnd(string text, int from, char quote, bool razor, StyleReading? reading)
    {
        int i = from;
        while (i < text.Length && text[i] != quote)
        {
            i = razor && text[i] == '@' ? RazorSkip(text, i, reading) : i + 1;
        }
        return Math.Min(i, text.Length);
    }

    /// <summary>Where a Razor transition at <paramref name="at"/> ends: an escaped '@', a comment, a code block whole, an
    /// expression in brackets, or a name and what it reaches through dots, calls and indexers.</summary>
    private static int RazorSkip(string text, int at, StyleReading? reading)
    {
        int end = RazorEnd(text, at);
        reading?.Over(end - at);
        return end;
    }

    private static int RazorEnd(string text, int at)
    {
        int i = at + 1;
        if (i >= text.Length)
        {
            return i;
        }
        char next = text[i];
        if (next == '@')
        {
            return i + 1;
        }
        if (next == '*')
        {
            int end = text.IndexOf("*@", i + 1, StringComparison.Ordinal);
            return end < 0 ? text.Length : end + 2;
        }
        if (next is '(' or '{')
        {
            return Balanced(text, i);
        }
        if (!CSharpNames.Starts(next))
        {
            return i;
        }
        int start = i;
        while (i < text.Length && CSharpNames.Continues(text[i]))
        {
            i++;
        }
        string keyword = text[start..i];
        if (keyword is "code" or "functions")
        {
            int brace = i;
            while (brace < text.Length && char.IsWhiteSpace(text[brace]))
            {
                brace++;
            }
            return brace < text.Length && text[brace] == '{' ? Balanced(text, brace) : i;
        }
        while (i < text.Length)
        {
            if (text[i] is '(' or '[')
            {
                i = Balanced(text, i);
            }
            else if (text[i] == '.' && i + 1 < text.Length && CSharpNames.Starts(text[i + 1]))
            {
                i++;
                while (i < text.Length && CSharpNames.Continues(text[i]))
                {
                    i++;
                }
            }
            else
            {
                break;
            }
        }
        return i;
    }

    /// <summary>Past the bracket that closes the one at <paramref name="open"/>, C#'s strings and characters passed over.</summary>
    private static int Balanced(string text, int open)
    {
        int depth = 0;
        int i = open;
        while (i < text.Length)
        {
            char c = text[i];
            if (c is '"' or '\'')
            {
                i = CSharpStringEnd(text, i);
                continue;
            }
            if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}' && --depth == 0)
            {
                return i + 1;
            }
            i++;
        }
        return text.Length;
    }

    /// <summary>Past a C# string or character literal that opens at <paramref name="at"/>, verbatim (<c>@"…"</c>) where an
    /// '@' comes before it.</summary>
    private static int CSharpStringEnd(string text, int at)
    {
        char quote = text[at];
        bool verbatim = quote == '"' && at > 0 && (text[at - 1] == '@' || (at > 1 && text[at - 1] == '$' && text[at - 2] == '@'));
        int i = at + 1;
        while (i < text.Length)
        {
            char c = text[i];
            if (!verbatim && c == '\\')
            {
                i += 2;
                continue;
            }
            if (c == quote)
            {
                if (verbatim && i + 1 < text.Length && text[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }
                return i + 1;
            }
            if (!verbatim && c == '\n')
            {
                return i;
            }
            i++;
        }
        return text.Length;
    }

    /// <summary>The class words of a value from <paramref name="start"/> to <paramref name="end"/>; a word that runs into an
    /// expression told to <paramref name="partly"/>, by what it begins and ends with.</summary>
    private static void Words(string text, int start, int end, bool razor, List<WrittenClass> found, Action<string, string, int, int>? partly = null, StyleReading? reading = null)
    {
        List<(int Start, int End)> places = [];
        Spans(text, start, end, razor, places, partly, reading);
        foreach ((int from, int to) in places)
        {
            int i = from;
            while (i < to)
            {
                while (i < to && char.IsWhiteSpace(text[i]))
                {
                    i++;
                }
                int word = i;
                while (i < to && !char.IsWhiteSpace(text[i]))
                {
                    i++;
                }
                ReadOnlySpan<char> written = text.AsSpan(word, i - word);
                if (i > word && written.IndexOfAny('@', '{', '}') < 0)
                {
                    found.Add(new WrittenClass(text[word..i], word));
                }
                else if (!razor && partly is not null && written.IndexOf(Hole) is var put and >= 0)
                {
                    string begins = written[..put].ToString();
                    string ends = written[(written.LastIndexOf(Hole) + Hole.Length)..].ToString();
                    if (StringNames.PutTogether(begins, ends))
                    {
                        partly(begins, ends, word, i - word);
                    }
                }
            }
        }
    }

    /// <summary>The stretches of a value that are written classes: its text outside expressions, a word that touches one
    /// cut off, and in Razor the text of an explicit expression's plain and verbatim strings; whether the value could be read.</summary>
    private static bool Spans(string text, int start, int end, bool razor, List<(int Start, int End)> places, Action<string, string, int, int>? partly = null, StyleReading? reading = null)
    {
        int i = start;
        int from = start;
        while (i < end)
        {
            if (!razor || text[i] != '@' || (i + 1 < end && text[i + 1] == '@'))
            {
                i += razor && text[i] == '@' ? 2 : 1;
                continue;
            }
            // A word that runs into the expression is the expression's.
            int at = i;
            int cut = i;
            while (cut > from && !char.IsWhiteSpace(text[cut - 1]))
            {
                cut--;
            }
            places.Add((from, cut));
            int after = Math.Min(RazorSkip(text, i, reading), end);
            // An explicit expression's strings are what it may come to; an implicit one's are its arguments.
            if (i + 1 < end && text[i + 1] == '(')
            {
                Literals(text, i, after, places);
                reading?.Over(after - i);
            }
            i = after;
            // The word goes on through each expression in it: what it ends with comes after the last.
            int last = i;
            while (i < end && !char.IsWhiteSpace(text[i]))
            {
                if (text[i] != '@')
                {
                    i++;
                    continue;
                }
                last = i = Math.Min(RazorSkip(text, i, reading), end);
            }
            if (partly is not null && (cut < at || last < i))
            {
                partly(text[cut..at], text[last..i], cut, i - cut);
            }
            from = i;
        }
        places.Add((from, end));
        return true;
    }

    /// <summary>The text of the plain and verbatim strings of an expression from <paramref name="start"/> to <paramref name="end"/>.</summary>
    private static void Literals(string text, int start, int end, List<(int Start, int End)> places)
    {
        int i = start + 1;
        while (i < end)
        {
            char c = text[i];
            if (c == '\'')
            {
                i = CSharpStringEnd(text, i);
                continue;
            }
            if (c != '"')
            {
                i++;
                continue;
            }
            int close = Math.Min(CSharpStringEnd(text, i), end);
            bool interpolated = text[i - 1] == '$' || (i > 1 && text[i - 1] == '@' && text[i - 2] == '$');
            if (!interpolated && close - 1 > i + 1)
            {
                places.Add((i + 1, close - 1));
            }
            i = close;
        }
    }
}
