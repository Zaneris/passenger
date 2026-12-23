using System.Text;

namespace Passenger.App.Editors;

/// <summary>A block of Markdown's words as a page draws them: their text whole, each stretch of one look (strong, emphasis,
/// code, a link's, an image's words in its place) and each link's stretch and address. Read from the block's inlines once,
/// whether its words are drawn as one block of runs (<see cref="MarkdownText"/>) or, long, in parts of whole lines
/// (<see cref="LongMarkdownText"/>).</summary>
internal sealed class MarkdownWords
{
    /// <summary>How a stretch of the words is drawn, beside the block's own look.</summary>
    [Flags]
    internal enum Look
    {
        None = 0,
        Bold = 1,
        Italic = 2,
        Code = 4,
        Muted = 8,
        Underline = 16,
    }

    /// <summary>A stretch of the words of one look, and the address it links to, null for none.</summary>
    internal readonly record struct Piece(int Start, int Length, Look Look, Uri? Link)
    {
        public int End => Start + Length;
    }

    private readonly StringBuilder shown = new();
    private readonly List<Piece> pieces = [];
    private readonly List<WordsLink> links = [];
    private readonly MarkdownPage page;

    /// <summary>Whether the line being put has a word yet (<see cref="Wrapping"/>).</summary>
    private bool worded;

    private string? text;

    private MarkdownWords(MarkdownPage page) => this.page = page;

    /// <summary>The words as drawn.</summary>
    public string Text => text ??= shown.ToString();

    /// <summary>Its stretches in order, every character in one.</summary>
    public IReadOnlyList<Piece> Pieces => pieces;

    /// <summary>Each link's stretch and address.</summary>
    public IReadOnlyList<WordsLink> Links => links;

    public static MarkdownWords Of(IReadOnlyList<Markdown.Inline> parts, MarkdownPage page)
    {
        MarkdownWords words = new(page);
        words.Add(parts, Look.None, link: null);
        return words;
    }

    /// <summary>The index of the stretch a character of the words is in.</summary>
    public int PieceAt(int at) => Math.Max(0, Passenger.Core.Sorted.FirstAfter<Piece, int>(pieces, static p => p.Start, at) - 1);

    /// <summary>How many characters these words and <paramref name="before"/> begin and end with alike, in their text, look
    /// and links, the two never overlapping.</summary>
    public (int Prefix, int Suffix) AlikeWith(MarkdownWords before)
    {
        string now = Text, was = before.Text;
        int most = Math.Min(now.Length, was.Length);
        int prefix = now.AsSpan().CommonPrefixLength(was);
        prefix = AlikeTo(before, prefix, fromEnd: false);
        int suffix = 0;
        while (suffix < most - prefix && now[^(suffix + 1)] == was[^(suffix + 1)])
        {
            suffix++;
        }
        return (prefix, AlikeTo(before, suffix, fromEnd: true));
    }

    /// <summary>How far of a stretch alike in text, from the start or the end, is drawn alike too.</summary>
    private int AlikeTo(MarkdownWords before, int alike, bool fromEnd)
    {
        int at = 0;
        while (at < alike)
        {
            Piece mine = pieces[PieceAt(fromEnd ? Text.Length - 1 - at : at)];
            Piece theirs = before.pieces[before.PieceAt(fromEnd ? before.Text.Length - 1 - at : at)];
            if (mine.Look != theirs.Look || !Equals(mine.Link, theirs.Link))
            {
                return at;
            }
            // On to the nearer end of the two stretches.
            at = fromEnd
                ? Math.Min(Text.Length - mine.Start, before.Text.Length - theirs.Start)
                : Math.Min(mine.End, theirs.End);
        }
        return alike;
    }

    private void Add(IReadOnlyList<Markdown.Inline> parts, Look look, Uri? link)
    {
        foreach (Markdown.Inline part in parts)
        {
            switch (part)
            {
                case Markdown.Words words:
                    Put(words.Text, look, link);
                    break;
                case Markdown.CodeSpan code:
                    Put(code.Text, look | Look.Code, link);
                    break;
                case Markdown.Strong strong:
                    Add(strong.Parts, look | Look.Bold, link);
                    break;
                case Markdown.Emphasis emphasis:
                    Add(emphasis.Parts, look | Look.Italic, link);
                    break;
                case Markdown.Underline underlined:
                    Add(underlined.Parts, look | Look.Underline, link);
                    break;
                case Markdown.Link linked when page.LinkOf(linked.Target) is { } target:
                    int start = shown.Length;
                    Add(linked.Parts, look, target);
                    links.Add(new WordsLink(start, shown.Length, target));
                    break;
                case Markdown.Link unlinked:
                    // A link the page opens nothing of (the notes' to a file) is its words.
                    Add(unlinked.Parts, look, link);
                    break;
                case Markdown.Image image when page.ImageFile is not null:
                    // An image not drawn (a web one, one outside the folder) is the words it was given to stand for it.
                    Put(image.Alt, (look & ~Look.Code) | Look.Italic | (link is null ? Look.Muted : Look.None), link);
                    break;
                case Markdown.Break:
                    Put("\n", look & ~Look.Code, link);
                    break;
            }
        }
    }

    private void Put(string said, Look look, Uri? link)
    {
        if (page.WrapsAtEverySpace)
        {
            said = Wrapping(said, (look & Look.Code) != 0);
        }
        pieces.Add(new Piece(shown.Length, said.Length, look, link));
        shown.Append(said);
    }

    /// <summary>The words put next, but code, with each no-break space past their line's first word a plain one, which the
    /// line wraps at.</summary>
    private string Wrapping(string said, bool code) => string.Concat(said.Select(c =>
    {
        worded = c != '\n' && (worded || !char.IsWhiteSpace(c));
        return c == ' ' && worded && !code ? ' ' : c;
    }));
}
