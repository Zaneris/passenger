namespace Passenger.Text;

/// <summary>What of a Web Forms page is no markup: its <c>&lt;% %&gt;</c> (directives, comments, statements, values) and the code
/// of a script the server runs. Blanked out, the rest is HTML, each character at the place it has in the page.</summary>
public static class PageCode
{
    private const string Opens = "<%";
    private const string Closes = "%>";
    private const string CommentOpens = "<%--";
    private const string CommentCloses = "--%>";
    private const string Script = "script";

    /// <summary>The page's text with its code blanked out (<see cref="Blank"/>).</summary>
    public static string Blanked(TextSnapshot page) => string.Create(page.Length, page, (text, from) =>
    {
        from.CopyTo(0, text);
        Blank(text);
    });

    /// <summary>Blanks out a page's code, its line breaks kept: a value it writes (<c>&lt;%= %&gt;</c>, <c>&lt;%# %&gt;</c>) becomes a
    /// word as long, as a script or a style it stands in is wrong without one, and everything else spaces.</summary>
    public static void Blank(Span<char> page)
    {
        for (int at = 0; Next(page, at) is { } piece; at = piece.End)
        {
            Cover(page[piece.Start..piece.End], piece.Kind == PagePieceKind.Value ? 'x' : ' ');
        }
    }

    /// <summary>The first of a page's pieces of code from a place on, one not ended going to the page's end; null for no more.</summary>
    public static PagePiece? Next(ReadOnlySpan<char> page, int from)
    {
        for (int at = from; page[at..].IndexOf('<') is var next and >= 0; at++)
        {
            at += next;
            ReadOnlySpan<char> rest = page[at..];
            if (rest.StartsWith(Opens))
            {
                PagePieceKind kind = rest.StartsWith(CommentOpens) ? PagePieceKind.Comment : rest[Opens.Length..].TrimStart() is ['@', ..] ? PagePieceKind.Directive
                    : rest.Length > Opens.Length && rest[Opens.Length] is '=' or ':' or '#' or '$' ? PagePieceKind.Value : PagePieceKind.Statements;
                string closes = kind == PagePieceKind.Comment ? CommentCloses : Closes;
                int inside = kind == PagePieceKind.Comment ? CommentOpens.Length : Opens.Length;
                return new PagePiece(kind, at, at + (rest[inside..].IndexOf(closes) is var end and >= 0 ? inside + end + closes.Length : rest.Length));
            }
            if (ServerCode(rest) is var (start, stop))
            {
                return new PagePiece(PagePieceKind.Script, at + start, at + stop);
            }
        }
        return null;
    }

    /// <summary>Where the code of a script the server runs begins and ends, <paramref name="tag"/> beginning at a tag; null for any
    /// other tag.</summary>
    private static (int Start, int Stop)? ServerCode(ReadOnlySpan<char> tag)
    {
        if (!tag[1..].StartsWith(Script, StringComparison.OrdinalIgnoreCase) || tag.Length <= Script.Length + 1 || !char.IsWhiteSpace(tag[Script.Length + 1])
            || tag.IndexOf('>') is var ends && (ends < 0 || tag[ends - 1] == '/') || !RunsAtServer(tag[..ends]))
        {
            return null;
        }
        int closing = tag[ends..].IndexOf("</" + Script, StringComparison.OrdinalIgnoreCase);
        return (ends + 1, closing < 0 ? tag.Length : ends + closing);
    }

    private static bool RunsAtServer(ReadOnlySpan<char> tag)
    {
        const string Attribute = "runat";
        if (tag.IndexOf(Attribute, StringComparison.OrdinalIgnoreCase) is var at && at < 0)
        {
            return false;
        }
        ReadOnlySpan<char> value = tag[(at + Attribute.Length)..].TrimStart();
        return value.StartsWith("=") && value[1..].TrimStart().TrimStart("\"'").StartsWith("server", StringComparison.OrdinalIgnoreCase);
    }

    private static void Cover(Span<char> code, char with)
    {
        foreach (ref char c in code)
        {
            if (c is not ('\r' or '\n' or '\u0085' or '\u2028' or '\u2029'))
            {
                c = with;
            }
        }
    }
}

/// <summary>What a piece of a page's code is.</summary>
public enum PagePieceKind
{
    Directive,
    Comment,
    Statements,
    Value,

    /// <summary>What a script the server runs holds, its tags left out.</summary>
    Script,
}

/// <summary>A piece of a page's code by where it stands, its own marks with it.</summary>
public readonly record struct PagePiece(PagePieceKind Kind, int Start, int End);
