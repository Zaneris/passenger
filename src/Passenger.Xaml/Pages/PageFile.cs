using Passenger.Text;

namespace Passenger.Xaml.Pages;

/// <summary>An attribute of a page's tag or directive: its name and where it stands, and its value as written, where that
/// stands and whether code gives any of it; no value where none is written.</summary>
public sealed record PageAttribute(string Name, int NameStart, string? Value, int ValueStart, bool HasCode)
{
    public int NameEnd => NameStart + Name.Length;

    public int ValueEnd => ValueStart + (Value?.Length ?? 0);
}

/// <summary>A page's directive (<c>&lt;%@ Register … %&gt;</c>), its marks with it: <paramref name="Inside"/> is where they are past, before
/// any name is written.</summary>
public sealed record PageDirective(string Name, int NameStart, int Start, int Inside, int End, IReadOnlyList<PageAttribute> Attributes)
{
    /// <summary>An attribute's value by its name, in any case; null for one not written.</summary>
    public string? this[string name] => Attributes.FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}

/// <summary>A start tag of a page's markup: the elements it stands in from <see cref="Parent"/> on, and where it ends, at the
/// next tag's start where it isn't <paramref name="Ended"/> yet.</summary>
public sealed record PageTag(string Name, int Start, int End, bool Ended, bool Closed, IReadOnlyList<PageAttribute> Attributes, PageTag? Parent)
{
    public int NameStart => Start + 1;

    public int NameEnd => NameStart + Name.Length;

    /// <summary>The tag's prefix (<c>asp</c>); null for an element with none.</summary>
    public string? Prefix => Name.IndexOf(':') is var colon and > 0 ? Name[..colon] : null;

    /// <summary>The tag's name after its prefix.</summary>
    public string LocalName => Name[(Name.IndexOf(':') + 1)..];

    /// <summary>Where the name stands in the tag that ends it; null for one closed at once, or not ended.</summary>
    public int? EndName { get; internal set; }

    /// <summary>Whether the server makes it: what a browser is sent as written otherwise.</summary>
    public bool RunsAtServer => Attributes.Any(a => a.Name.Equals("runat", StringComparison.OrdinalIgnoreCase) && string.Equals(a.Value?.Trim(), "server", StringComparison.OrdinalIgnoreCase));
}

/// <summary>A Web Forms page read as it stands, however unfinished: its directives, and its markup's tags with its code blanked out
/// (<see cref="PageCode"/>). What an HTML comment holds, a script or a style is none of its tags.</summary>
public sealed class PageFile
{
    private static readonly string[] Raw = ["script", "style"];

    private PageFile(string text, IReadOnlyList<PageDirective> directives, IReadOnlyList<PageTag> tags, IReadOnlyList<PagePiece> code)
    {
        Text = text;
        Directives = directives;
        Tags = tags;
        Code = code;
    }

    public string Text { get; }

    public IReadOnlyList<PageDirective> Directives { get; }

    public IReadOnlyList<PageTag> Tags { get; }

    public IReadOnlyList<PagePiece> Code { get; }

    /// <summary>What the page is of: its Page, Control, Master, Application or handler's directive; null before one is written.</summary>
    public PageDirective? Main => Directives.FirstOrDefault(d => PageDirectives.IsMain(d.Name));

    /// <summary>The start tag whose name or attributes hold a place; null for one in none, or in code.</summary>
    public PageTag? TagAt(int offset) => InCode(offset) ? null : Tags.LastOrDefault(t => t.Start < offset && (offset < t.End || offset == t.End && !t.Ended));

    /// <summary>The directive that holds a place, its marks left out.</summary>
    public PageDirective? DirectiveAt(int offset) =>
        Directives.FirstOrDefault(d => offset >= d.Inside && (offset <= d.End - 2 || offset <= d.End && !Text.AsSpan(d.Start, d.End - d.Start).EndsWith("%>")));

    private bool InCode(int offset) => Code.Any(p => p.Start < offset && offset < p.End);

    public static PageFile Read(string text)
    {
        List<PageDirective> directives = [];
        List<PagePiece> code = [];
        for (int at = 0; PageCode.Next(text, at) is { } piece; at = piece.End)
        {
            code.Add(piece);
            if (piece.Kind == PagePieceKind.Directive)
            {
                directives.Add(Directive(text, piece));
            }
        }
        char[] markup = text.ToCharArray();
        PageCode.Blank(markup);
        return new PageFile(text, directives, TagsOf(text, new string(markup)), code);
    }

    private static PageDirective Directive(string text, PagePiece piece)
    {
        int inside = text.IndexOf('@', piece.Start) + 1;
        int end = text.AsSpan(piece.Start, piece.End - piece.Start).EndsWith("%>") ? piece.End - 2 : piece.End;
        int at = Past(text, inside, end, char.IsWhiteSpace);
        int named = Past(text, at, end, IsName);
        // A directive may leave its name out, which is then the page's own.
        bool unnamed = Past(text, named, end, char.IsWhiteSpace) is var next && next < end && text[next] == '=';
        return new PageDirective(unnamed ? string.Empty : text[at..named], at, piece.Start, inside, piece.End, Attributes(text, text, unnamed ? at : named, end, out _));
    }

    private static List<PageTag> TagsOf(string text, string markup)
    {
        List<PageTag> tags = [];
        Stack<PageTag> open = [];
        for (int at = 0; markup.IndexOf('<', at) is var start and >= 0;)
        {
            if (markup.AsSpan(start).StartsWith("<!--"))
            {
                at = markup.IndexOf("-->", start, StringComparison.Ordinal) is var closes and >= 0 ? closes + 3 : markup.Length;
                continue;
            }
            bool ends = start + 1 < markup.Length && markup[start + 1] == '/';
            int named = start + (ends ? 2 : 1);
            int nameEnd = Past(markup, named, markup.Length, IsName);
            string name = markup[named..nameEnd];
            if (ends)
            {
                Close(open, name, named);
                at = nameEnd;
                continue;
            }
            // A tag just begun, with no name yet, is one all the same: its name is what is asked for.
            if (name.Length > 0 ? !char.IsAsciiLetter(name[0]) : named < markup.Length && !char.IsWhiteSpace(markup[named]) && markup[named] != '<')
            {
                at = named;
                continue;
            }
            IReadOnlyList<PageAttribute> attributes = name.Length == 0 ? [] : Attributes(text, markup, nameEnd, markup.Length, out nameEnd);
            bool closed = nameEnd < markup.Length && markup[nameEnd] == '/';
            bool ended = nameEnd < markup.Length && markup[nameEnd] != '<' && name.Length > 0;
            int end = ended ? nameEnd + (closed ? 2 : 1) : nameEnd;
            PageTag tag = new(name, start, end, ended, closed, attributes, open.TryPeek(out PageTag? parent) ? parent : null);
            tags.Add(tag);
            at = Math.Max(end, start + 1);
            if (closed || name.Length == 0 || MarkupNames.IsVoid(name))
            {
                continue;
            }
            if (Raw.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                at = markup.IndexOf($"</{name}", at, StringComparison.OrdinalIgnoreCase) is var closes and >= 0 ? closes : markup.Length;
                continue;
            }
            open.Push(tag);
        }
        return tags;
    }

    /// <summary>An end tag's element ended, those left open in it with it; one that ends none passed over.</summary>
    private static void Close(Stack<PageTag> open, string name, int at)
    {
        if (open.Any(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            PageTag closed = open.Pop();
            while (!closed.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                closed = open.Pop();
            }
            closed.EndName = at;
        }
    }

    /// <summary>The attributes from a place on, to the '&gt;' or "/&gt;" that ends their tag, the next tag's '&lt;' where none does, or
    /// <paramref name="limit"/>: their names and values read of <paramref name="markup"/>, whose code is blanked, and written as
    /// <paramref name="text"/> has them.</summary>
    private static List<PageAttribute> Attributes(string text, string markup, int from, int limit, out int end)
    {
        List<PageAttribute> found = [];
        int at = from;
        while (true)
        {
            at = Past(markup, at, limit, char.IsWhiteSpace);
            if (at >= limit || markup[at] is '>' or '<' || markup[at] == '/' && at + 1 < limit && markup[at + 1] == '>')
            {
                end = at;
                return found;
            }
            int named = Past(markup, at, limit, c => !char.IsWhiteSpace(c) && c is not ('=' or '>' or '<' or '/' or '"' or '\''));
            if (named == at)
            {
                at++;
                continue;
            }
            string name = text[at..named];
            int start = at;
            at = Past(markup, named, limit, char.IsWhiteSpace);
            if (at >= limit || markup[at] != '=')
            {
                if (name == markup[start..named])
                {
                    found.Add(new PageAttribute(name, start, null, named, false));
                }
                at = named;
                continue;
            }
            at = Past(markup, at + 1, limit, char.IsWhiteSpace);
            char quote = at < limit && markup[at] is '"' or '\'' ? markup[at] : '\0';
            int valued = quote == '\0' ? at : at + 1;
            int closes = quote == '\0' ? Past(markup, at, limit, c => !char.IsWhiteSpace(c) && c is not ('>' or '<'))
                : markup.AsSpan(valued, limit - valued).IndexOf(quote) is var found2 and >= 0 ? valued + found2 : limit;
            string value = text[valued..closes];
            found.Add(new PageAttribute(name, start, value, valued, value != markup[valued..closes]));
            at = quote == '\0' ? closes : Math.Min(limit, closes + 1);
        }
    }

    private static int Past(string text, int at, int limit, Func<char, bool> passes)
    {
        while (at < limit && passes(text[at]))
        {
            at++;
        }
        return at;
    }

    private static bool IsName(char c) => MarkupNames.IsNameChar(c);
}
